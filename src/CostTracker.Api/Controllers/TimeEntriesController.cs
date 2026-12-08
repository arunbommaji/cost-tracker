using System.Data;
using CostTracker.Api.Data;
using CostTracker.Api.Dtos;
using CostTracker.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CostTracker.Api.Controllers;

[Route("api/time-entries")]
public class TimeEntriesController(CostTrackerDb db) : ApiControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create(CreateTimeEntryRequest req, CancellationToken ct)
    {
        if (!await db.Workers.AnyAsync(w => w.Id == req.WorkerId, ct)) return Missing("Worker");
        if (!await db.CostCodes.AnyAsync(c => c.Id == req.CostCodeId && c.ProjectId == req.ProjectId, ct))
            return BusinessRuleViolation(new[] { "Cost code does not belong to the project." });

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Serialise writers for the same worker+day so two concurrent requests cannot both pass the overlap check.
        await LockWorkerDayAsync(req.WorkerId, req.Date, ct);

        var approved = await IsPeriodApprovedAsync(req.Date, ct);
        var sameDay = await db.TimeEntries.AsNoTracking()
            .Where(t => t.WorkerId == req.WorkerId && t.Date == req.Date).ToListAsync(ct);

        var entry = new TimeEntry { WorkerId = req.WorkerId, ProjectId = req.ProjectId, CostCodeId = req.CostCodeId, Date = req.Date };
        entry.SetTimes(req.Start, req.End);

        var errors = TimeEntryRules.Validate(entry, sameDay, approved);
        if (errors.Count > 0) return BusinessRuleViolation(errors); // tx disposed => rollback, lock released

        db.TimeEntries.Add(entry);
        await db.SaveChangesAsync(ct);
        db.Audit("TimeEntry", entry.Id, "Created", $"worker {entry.WorkerId} {entry.Date} {entry.Start}-{entry.End}");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return CreatedAtAction(nameof(Get), new { id = entry.Id }, TimeEntryDto.From(entry));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UpdateTimeEntryRequest req, CancellationToken ct)
    {
        byte[] clientVersion;
        try { clientVersion = Convert.FromBase64String(req.RowVersion); }
        catch (FormatException) { return BadRequest(new ProblemDetails { Status = 400, Detail = "RowVersion is not valid base64." }); }

        var current = await db.TimeEntries.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct);
        if (current is null) return Missing("Time entry");
        if (!await db.CostCodes.AnyAsync(c => c.Id == req.CostCodeId && c.ProjectId == current.ProjectId, ct))
            return BusinessRuleViolation(new[] { "Cost code does not belong to the project." });

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockWorkerDayAsync(current.WorkerId, current.Date, ct);

        var entry = await db.TimeEntries.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (entry is null) return Missing("Time entry");

        // Optimistic concurrency: the UPDATE only succeeds if the row is still at the version the client read.
        db.Entry(entry).Property(t => t.RowVersion).OriginalValue = clientVersion;

        var approved = await IsPeriodApprovedAsync(entry.Date, ct);
        var sameDay = await db.TimeEntries.AsNoTracking()
            .Where(t => t.WorkerId == entry.WorkerId && t.Date == entry.Date).ToListAsync(ct);

        entry.CostCodeId = req.CostCodeId;
        entry.SetTimes(req.Start, req.End);

        var errors = TimeEntryRules.Validate(entry, sameDay, approved);
        if (errors.Count > 0) return BusinessRuleViolation(errors);

        db.Audit("TimeEntry", entry.Id, "Updated", $"{entry.Start}-{entry.End}");
        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new ProblemDetails
            {
                Status = 409,
                Detail = "The time entry was changed by someone else. Reload it and try again."
            });
        }

        return Ok(TimeEntryDto.From(entry));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct)
    {
        var t = await db.TimeEntries.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return t is null ? Missing("Time entry") : Ok(TimeEntryDto.From(t));
    }

    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] int? workerId, [FromQuery] int? projectId,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        var (p, size) = Paging(page, pageSize);
        var q = db.TimeEntries.AsNoTracking().AsQueryable();
        if (workerId is not null) q = q.Where(t => t.WorkerId == workerId);
        if (projectId is not null) q = q.Where(t => t.ProjectId == projectId);

        var total = await q.CountAsync(ct);
        var items = await q.OrderBy(t => t.Date).ThenBy(t => t.Start).ThenBy(t => t.Id)
            .Skip((p - 1) * size).Take(size).ToListAsync(ct);
        return Ok(new Page<TimeEntryDto>(p, size, total, items.Select(TimeEntryDto.From).ToList()));
    }

    private async Task<bool> IsPeriodApprovedAsync(DateOnly date, CancellationToken ct) =>
        await db.PayPeriods.AsNoTracking().AnyAsync(p => p.StartDate <= date && p.EndDate >= date && p.IsApproved, ct);

    /// <summary>Transaction-scoped SQL Server application lock keyed by worker and day.</summary>
    private async Task LockWorkerDayAsync(int workerId, DateOnly date, CancellationToken ct)
    {
        var result = new SqlParameter("@result", SqlDbType.Int) { Direction = ParameterDirection.Output };
        var resource = new SqlParameter("@resource", $"timeentry:{workerId}:{date:yyyy-MM-dd}");
        await db.Database.ExecuteSqlRawAsync(
            "EXEC @result = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;",
            new object[] { result, resource }, ct);

        if (result.Value is int code && code < 0)
            throw new TimeoutException($"Could not obtain lock for worker {workerId} on {date} (code {code}).");
    }
}
