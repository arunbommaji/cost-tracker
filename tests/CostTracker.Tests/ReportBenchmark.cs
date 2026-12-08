using System.Diagnostics;
using System.Net.Http.Json;
using CostTracker.Api.Data;
using CostTracker.Api.Dtos;
using CostTracker.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;

namespace CostTracker.Tests;

/// <summary>
/// Opt-in benchmark (does nothing unless BENCH=1). Seeds ~100,000 time entries, then times the
/// budget-vs-actual endpoint with and without the covering index. Results are printed and written
/// to bench-results.md next to the test binary.
///
///   BENCH=1 dotnet test --filter Category=Benchmark --logger "console;verbosity=detailed"
/// </summary>
public class ReportBenchmark : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    private readonly ITestOutputHelper _out;

    public ReportBenchmark(ApiFactory factory, ITestOutputHelper output) { _factory = factory; _out = output; }

    [Fact]
    [Trait("Category", "Benchmark")]
    public async Task Budget_report_latency_with_and_without_covering_index()
    {
        if (Environment.GetEnvironmentVariable("BENCH") != "1") return;

        const int projectCount = 5, codesPerProject = 20, workerCount = 200, days = 500;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CostTrackerDb>();
        db.ChangeTracker.AutoDetectChangesEnabled = false;

        var projects = Enumerable.Range(1, projectCount).Select(i => new Project { Name = $"Bench {i}", Budget = 5_000_000m }).ToList();
        db.Projects.AddRange(projects);
        await db.SaveChangesAsync();

        var codes = projects.SelectMany(p => Enumerable.Range(1, codesPerProject)
            .Select(i => new CostCode { ProjectId = p.Id, Code = $"CC-{i:00}", Budget = 250_000m })).ToList();
        db.CostCodes.AddRange(codes);
        var workers = Enumerable.Range(1, workerCount).Select(i => new Worker { Name = $"W{i}", HourlyRate = 30m + i % 40 }).ToList();
        db.Workers.AddRange(workers);
        await db.SaveChangesAsync();

        var codesByProject = codes.GroupBy(c => c.ProjectId).ToDictionary(g => g.Key, g => g.Select(c => c.Id).ToList());
        var projectIds = projects.Select(p => p.Id).ToList();
        var workerIds = workers.Select(w => w.Id).ToList();
        db.ChangeTracker.Clear();

        var rng = new Random(42);
        var first = new DateOnly(2024, 1, 1);
        var batch = new List<TimeEntry>(5000);
        var total = 0;
        for (var wi = 0; wi < workerCount; wi++)
        {
            for (var d = 0; d < days; d++)
            {
                var projectId = projectIds[(wi + d) % projectCount];
                var t = new TimeEntry
                {
                    WorkerId = workerIds[wi], ProjectId = projectId,
                    CostCodeId = codesByProject[projectId][rng.Next(codesPerProject)],
                    Date = first.AddDays(d)
                };
                t.SetTimes(new TimeOnly(8, 0), new TimeOnly(8, 0).AddHours(4 + rng.Next(7)));
                batch.Add(t);
                total++;
                if (batch.Count == 5000)
                {
                    db.TimeEntries.AddRange(batch);
                    await db.SaveChangesAsync();
                    db.ChangeTracker.Clear();
                    batch.Clear();
                }
            }
        }
        if (batch.Count > 0) { db.TimeEntries.AddRange(batch); await db.SaveChangesAsync(); db.ChangeTracker.Clear(); }

        await db.Database.ExecuteSqlRawAsync("UPDATE STATISTICS TimeEntries");
        _out.WriteLine($"Seeded {total:N0} time entries.");

        var client = _factory.CreateClient();
        var target = projectIds[0];

        var withIndex = await Measure(client, target);

        await db.Database.ExecuteSqlRawAsync("DROP INDEX " + CostTrackerDb.ReportIndexName + " ON TimeEntries");
        var withoutIndex = await Measure(client, target);

        await db.Database.ExecuteSqlRawAsync(
            "CREATE INDEX " + CostTrackerDb.ReportIndexName + " ON TimeEntries (ProjectId, CostCodeId) INCLUDE (WorkerId, Hours)");

        var text =
            $"# Budget-vs-actual report latency ({total:N0} time entries, {projectCount} projects, {workerCount} workers)\n\n" +
            "| Configuration | p50 (ms) | p95 (ms) | max (ms) |\n|---|---|---|---|\n" +
            $"| With covering index | {withIndex.p50:F1} | {withIndex.p95:F1} | {withIndex.max:F1} |\n" +
            $"| Without covering index | {withoutIndex.p50:F1} | {withoutIndex.p95:F1} | {withoutIndex.max:F1} |\n\n" +
            "100 sequential requests per row after 5 warm-up requests; in-process test server against a local SQL Server container.\n";
        _out.WriteLine(text);
        var path = Path.Combine(AppContext.BaseDirectory, "bench-results.md");
        await File.WriteAllTextAsync(path, text);
        _out.WriteLine("Wrote " + path);
    }

    private static async Task<(double p50, double p95, double max)> Measure(HttpClient client, int projectId)
    {
        var url = $"/api/reports/budget-vs-actual?projectId={projectId}";
        for (var i = 0; i < 5; i++) (await client.GetAsync(url)).EnsureSuccessStatusCode();

        var samples = new List<double>();
        for (var i = 0; i < 100; i++)
        {
            var sw = Stopwatch.StartNew();
            var r = await client.GetAsync(url);
            sw.Stop();
            r.EnsureSuccessStatusCode();
            samples.Add(sw.Elapsed.TotalMilliseconds);
        }
        samples.Sort();
        return (samples[49], samples[94], samples[^1]);
    }
}
