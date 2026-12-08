using System.Net;
using System.Net.Http.Json;
using CostTracker.Api.Dtos;
using Xunit;
using Xunit.Sdk;

namespace CostTracker.Tests;

public class ApiTests : IClassFixture<ApiFactory>
{
    private readonly HttpClient _c;

    public ApiTests(ApiFactory factory) => _c = factory.CreateClient();

    // ---------- helpers ----------
    private static string Uniq() => Guid.NewGuid().ToString("N")[..8];

    private async Task<T> Post<T>(string url, object body, HttpStatusCode expected = HttpStatusCode.Created)
    {
        var r = await _c.PostAsJsonAsync(url, body);
        await Expect(r, expected);
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task Expect(HttpResponseMessage r, HttpStatusCode expected)
    {
        if (r.StatusCode != expected)
            throw new XunitException($"Expected {(int)expected} but got {(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
    }

    private async Task<(ProjectDto project, CostCodeDto code, WorkerDto worker)> Setup(
        decimal projectBudget = 10_000m, decimal codeBudget = 5_000m, decimal rate = 50m)
    {
        var p = await Post<ProjectDto>("/api/projects", new CreateProjectRequest($"Site {Uniq()}", projectBudget));
        var cc = await Post<CostCodeDto>($"/api/projects/{p.Id}/cost-codes", new CreateCostCodeRequest("LAB-100", "Labor", codeBudget));
        var w = await Post<WorkerDto>("/api/workers", new CreateWorkerRequest($"Worker {Uniq()}", rate));
        return (p, cc, w);
    }

    private Task<TimeEntryDto> NewEntry(ProjectDto p, CostCodeDto cc, WorkerDto w, DateOnly date, string start = "09:00", string end = "17:00") =>
        Post<TimeEntryDto>("/api/time-entries",
            new CreateTimeEntryRequest(w.Id, p.Id, cc.Id, date, TimeOnly.Parse(start), TimeOnly.Parse(end)));

    // ---------- time entries ----------
    [Fact]
    public async Task Creating_a_time_entry_returns_201_with_computed_hours()
    {
        var (p, cc, w) = await Setup();
        var e = await NewEntry(p, cc, w, new DateOnly(2030, 1, 7), "08:00", "16:30");
        Assert.Equal(8.5m, e.Hours);
        Assert.True(e.Id > 0);
    }

    [Fact]
    public async Task Overlapping_time_entry_is_rejected_with_422()
    {
        var (p, cc, w) = await Setup();
        await NewEntry(p, cc, w, new DateOnly(2030, 1, 8), "09:00", "12:00");
        var r = await _c.PostAsJsonAsync("/api/time-entries",
            new CreateTimeEntryRequest(w.Id, p.Id, cc.Id, new DateOnly(2030, 1, 8), new TimeOnly(11, 0), new TimeOnly(14, 0)));
        await Expect(r, HttpStatusCode.UnprocessableEntity);
        Assert.Contains("overlaps", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Cost_code_from_another_project_is_rejected()
    {
        var (p, _, w) = await Setup();
        var other = await Setup();
        var r = await _c.PostAsJsonAsync("/api/time-entries",
            new CreateTimeEntryRequest(w.Id, p.Id, other.code.Id, new DateOnly(2030, 1, 9), new TimeOnly(9, 0), new TimeOnly(10, 0)));
        await Expect(r, HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Entries_in_an_approved_pay_period_are_blocked_but_other_dates_are_not()
    {
        var (p, cc, w) = await Setup();
        var period = await Post<PayPeriodDto>("/api/pay-periods", new CreatePayPeriodRequest(new DateOnly(2031, 3, 1), new DateOnly(2031, 3, 14)));
        var approved = await Post<PayPeriodDto>($"/api/pay-periods/{period.Id}/approve", new { }, HttpStatusCode.OK);
        Assert.True(approved.IsApproved);

        var blocked = await _c.PostAsJsonAsync("/api/time-entries",
            new CreateTimeEntryRequest(w.Id, p.Id, cc.Id, new DateOnly(2031, 3, 5), new TimeOnly(9, 0), new TimeOnly(17, 0)));
        await Expect(blocked, HttpStatusCode.UnprocessableEntity);
        Assert.Contains("approved", await blocked.Content.ReadAsStringAsync());

        await NewEntry(p, cc, w, new DateOnly(2031, 3, 20)); // outside the approved period
    }

    [Fact]
    public async Task Overlapping_pay_period_is_rejected()
    {
        await Post<PayPeriodDto>("/api/pay-periods", new CreatePayPeriodRequest(new DateOnly(2032, 5, 1), new DateOnly(2032, 5, 14)));
        var r = await _c.PostAsJsonAsync("/api/pay-periods", new CreatePayPeriodRequest(new DateOnly(2032, 5, 10), new DateOnly(2032, 5, 24)));
        await Expect(r, HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Duplicate_cost_code_returns_409()
    {
        var (p, _, _) = await Setup();
        var r = await _c.PostAsJsonAsync($"/api/projects/{p.Id}/cost-codes", new CreateCostCodeRequest("lab-100", "dup", 1m));
        await Expect(r, HttpStatusCode.Conflict); // codes are case-insensitive (stored upper-case)
    }

    [Fact]
    public async Task Invalid_request_body_returns_400()
    {
        var r = await _c.PostAsJsonAsync("/api/projects", new { name = "", budget = -5 });
        await Expect(r, HttpStatusCode.BadRequest);
    }

    // ---------- concurrency ----------
    [Fact]
    public async Task Stale_row_version_update_returns_409()
    {
        var (p, cc, w) = await Setup();
        var e = await NewEntry(p, cc, w, new DateOnly(2030, 2, 11));

        var first = await _c.PutAsJsonAsync($"/api/time-entries/{e.Id}",
            new UpdateTimeEntryRequest(cc.Id, new TimeOnly(9, 0), new TimeOnly(15, 0), e.RowVersion));
        await Expect(first, HttpStatusCode.OK);

        var second = await _c.PutAsJsonAsync($"/api/time-entries/{e.Id}",
            new UpdateTimeEntryRequest(cc.Id, new TimeOnly(9, 0), new TimeOnly(16, 0), e.RowVersion)); // old version
        await Expect(second, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Concurrent_updates_from_the_same_version_let_exactly_one_win()
    {
        var (p, cc, w) = await Setup();
        var e = await NewEntry(p, cc, w, new DateOnly(2030, 2, 12));

        var tasks = Enumerable.Range(1, 8).Select(i => _c.PutAsJsonAsync($"/api/time-entries/{e.Id}",
            new UpdateTimeEntryRequest(cc.Id, new TimeOnly(9, 0), new TimeOnly(9 + i, 0), e.RowVersion))).ToArray();
        var responses = await Task.WhenAll(tasks);

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Concurrent_overlapping_creates_let_exactly_one_succeed()
    {
        var (p, cc, w) = await Setup();
        var date = new DateOnly(2030, 2, 13);

        var tasks = Enumerable.Range(0, 16).Select(_ => _c.PostAsJsonAsync("/api/time-entries",
            new CreateTimeEntryRequest(w.Id, p.Id, cc.Id, date, new TimeOnly(9, 0), new TimeOnly(17, 0)))).ToArray();
        var responses = await Task.WhenAll(tasks);

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(15, responses.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity));

        var list = await _c.GetFromJsonAsync<Page<TimeEntryDto>>($"/api/time-entries?workerId={w.Id}");
        Assert.Equal(1, list!.Total);
    }

    // ---------- reports ----------
    [Fact]
    public async Task Budget_vs_actual_matches_a_hand_calculation()
    {
        var (p, cc, w) = await Setup(projectBudget: 10_000m, codeBudget: 5_000m, rate: 50m);
        await NewEntry(p, cc, w, new DateOnly(2030, 2, 4)); // 8 h
        await NewEntry(p, cc, w, new DateOnly(2030, 2, 5)); // 8 h
        await Post<ExpenseDto>("/api/expenses", new CreateExpenseRequest(p.Id, cc.Id, 300m, new DateOnly(2030, 2, 5), "Rental"));

        var report = await _c.GetFromJsonAsync<BudgetVsActualReport>($"/api/reports/budget-vs-actual?projectId={p.Id}");

        Assert.Equal(800m, report!.LaborCost);   // 16 h x 50
        Assert.Equal(300m, report.ExpenseCost);
        Assert.Equal(1_100m, report.Actual);
        Assert.Equal(8_900m, report.Remaining);
        Assert.False(report.OverBudget);
        var line = Assert.Single(report.Lines);
        Assert.Equal(16m, line.Hours);
        Assert.Equal(3_900m, line.Remaining);
    }

    [Fact]
    public async Task Overruns_report_lists_only_cost_codes_over_budget()
    {
        var (p, cc, w) = await Setup(codeBudget: 5_000m);
        var small = await Post<CostCodeDto>($"/api/projects/{p.Id}/cost-codes", new CreateCostCodeRequest("EQP-200", "Equipment", 100m));
        await Post<ExpenseDto>("/api/expenses", new CreateExpenseRequest(p.Id, small.Id, 150m, new DateOnly(2030, 2, 6), "Crane"));

        var overruns = await _c.GetFromJsonAsync<List<CostCodeLine>>($"/api/reports/overruns?projectId={p.Id}");

        var line = Assert.Single(overruns!);
        Assert.Equal("EQP-200", line.Code);
        Assert.Equal(-50m, line.Remaining);
    }

    [Fact]
    public async Task Labor_hours_report_groups_hours_by_worker_and_week()
    {
        var (p, cc, w) = await Setup();
        await NewEntry(p, cc, w, new DateOnly(2030, 3, 4), "08:00", "16:00");  // Monday, 8 h
        await NewEntry(p, cc, w, new DateOnly(2030, 3, 5), "08:00", "12:00");  // Tuesday, 4 h
        await NewEntry(p, cc, w, new DateOnly(2030, 3, 11), "08:00", "10:00"); // next Monday, 2 h

        var report = await _c.GetFromJsonAsync<List<WorkerHours>>($"/api/reports/labor-hours?projectId={p.Id}");

        var row = Assert.Single(report!);
        Assert.Equal(14m, row.TotalHours);
        Assert.Equal(2, row.Weeks.Count);
        Assert.Equal(new DateOnly(2030, 3, 4), row.Weeks[0].WeekStart);
        Assert.Equal(12m, row.Weeks[0].Hours);
        Assert.Equal(2m, row.Weeks[1].Hours);
    }

    // ---------- audit ----------
    [Fact]
    public async Task Creating_and_updating_an_entry_is_recorded_in_the_audit_log()
    {
        var (p, cc, w) = await Setup();
        var e = await NewEntry(p, cc, w, new DateOnly(2030, 4, 1));
        var upd = await _c.PutAsJsonAsync($"/api/time-entries/{e.Id}",
            new UpdateTimeEntryRequest(cc.Id, new TimeOnly(9, 0), new TimeOnly(12, 0), e.RowVersion));
        await Expect(upd, HttpStatusCode.OK);

        var audit = await _c.GetFromJsonAsync<Page<AuditDto>>($"/api/audit?entity=TimeEntry&entityId={e.Id}");

        Assert.Equal(new[] { "Created", "Updated" }, audit!.Items.Select(a => a.Action).ToArray());
    }

    [Fact]
    public async Task Unknown_ids_return_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _c.GetAsync("/api/projects/99999999")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _c.GetAsync("/api/time-entries/99999999")).StatusCode);
    }
}
