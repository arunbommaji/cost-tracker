using CostTracker.Api.Data;
using CostTracker.Api.Dtos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CostTracker.Api.Controllers;

[Route("api/reports")]
public class ReportsController(CostTrackerDb db) : ApiControllerBase
{
    /// <summary>Budget vs actual (labor + expenses) for one project, with a per-cost-code breakdown.</summary>
    [HttpGet("budget-vs-actual")]
    public async Task<IActionResult> BudgetVsActual([FromQuery] int projectId, CancellationToken ct)
    {
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId, ct);
        if (project is null) return Missing("Project");

        var lines = await BuildLinesAsync(projectId, ct);
        var labor = lines.Sum(l => l.LaborCost);
        var expenses = lines.Sum(l => l.ExpenseCost);
        var actual = labor + expenses;

        return Ok(new BudgetVsActualReport(project.Id, project.Name, project.Budget, labor, expenses,
            actual, project.Budget - actual, actual > project.Budget, lines));
    }

    /// <summary>Cost codes whose actual spend exceeds their budget (optionally for one project).</summary>
    [HttpGet("overruns")]
    public async Task<IActionResult> Overruns([FromQuery] int? projectId, CancellationToken ct)
    {
        var lines = await BuildLinesAsync(projectId, ct);
        return Ok(lines.Where(l => l.OverBudget).OrderBy(l => l.Remaining).ToList());
    }

    /// <summary>Hours per worker, with a weekly (Monday-start) breakdown.</summary>
    [HttpGet("labor-hours")]
    public async Task<IActionResult> LaborHours(
        [FromQuery] int? projectId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
    {
        var q = db.TimeEntries.AsNoTracking().AsQueryable();
        if (projectId is not null) q = q.Where(t => t.ProjectId == projectId);
        if (from is not null) q = q.Where(t => t.Date >= from);
        if (to is not null) q = q.Where(t => t.Date <= to);

        var perDay = await (from t in q
                            join w in db.Workers on t.WorkerId equals w.Id
                            group t by new { t.WorkerId, w.Name, t.Date } into g
                            select new { g.Key.WorkerId, g.Key.Name, g.Key.Date, Hours = g.Sum(x => x.Hours) })
            .ToListAsync(ct);

        var result = perDay
            .GroupBy(x => new { x.WorkerId, x.Name })
            .Select(g => new WorkerHours(
                g.Key.WorkerId, g.Key.Name, g.Sum(x => x.Hours),
                g.GroupBy(x => WeekStart(x.Date))
                    .OrderBy(w => w.Key)
                    .Select(w => new WeeklyHours(w.Key, w.Sum(x => x.Hours)))
                    .ToList()))
            .OrderBy(w => w.WorkerId)
            .ToList();

        return Ok(result);
    }

    private static DateOnly WeekStart(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    private async Task<List<CostCodeLine>> BuildLinesAsync(int? projectId, CancellationToken ct)
    {
        var codesQ = db.CostCodes.AsNoTracking().AsQueryable();
        var laborQ = db.TimeEntries.AsNoTracking().AsQueryable();
        var expQ = db.Expenses.AsNoTracking().AsQueryable();
        if (projectId is not null)
        {
            codesQ = codesQ.Where(c => c.ProjectId == projectId);
            laborQ = laborQ.Where(t => t.ProjectId == projectId);
            expQ = expQ.Where(e => e.ProjectId == projectId);
        }

        var codes = await codesQ.OrderBy(c => c.ProjectId).ThenBy(c => c.Code).ToListAsync(ct);

        var labor = await (from t in laborQ
                           join w in db.Workers on t.WorkerId equals w.Id
                           group new { t, w } by t.CostCodeId into g
                           select new
                           {
                               CostCodeId = g.Key,
                               Hours = g.Sum(x => x.t.Hours),
                               Cost = g.Sum(x => x.t.Hours * x.w.HourlyRate)
                           }).ToDictionaryAsync(x => x.CostCodeId, ct);

        var expenses = await expQ.GroupBy(e => e.CostCodeId)
            .Select(g => new { CostCodeId = g.Key, Total = g.Sum(e => e.Amount) })
            .ToDictionaryAsync(x => x.CostCodeId, x => x.Total, ct);

        return codes.Select(c =>
        {
            var hours = labor.TryGetValue(c.Id, out var l) ? l.Hours : 0m;
            var laborCost = l?.Cost ?? 0m;
            var exp = expenses.TryGetValue(c.Id, out var e) ? e : 0m;
            var actual = laborCost + exp;
            return new CostCodeLine(c.Id, c.Code, c.ProjectId, c.Budget, hours, laborCost, exp, actual, c.Budget - actual, actual > c.Budget);
        }).ToList();
    }
}
