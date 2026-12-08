using CostTracker.Api.Data;
using CostTracker.Api.Dtos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CostTracker.Api.Controllers;

[Route("api/audit")]
public class AuditController(CostTrackerDb db) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? entity, [FromQuery] string? entityId,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        var (p, size) = Paging(page, pageSize);
        var q = db.AuditLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(entity)) q = q.Where(a => a.Entity == entity);
        if (!string.IsNullOrWhiteSpace(entityId)) q = q.Where(a => a.EntityId == entityId);

        var total = await q.CountAsync(ct);
        var items = await q.OrderBy(a => a.Id).Skip((p - 1) * size).Take(size).ToListAsync(ct);
        return Ok(new Page<AuditDto>(p, size, total,
            items.Select(a => new AuditDto(a.Id, a.Entity, a.EntityId, a.Action, a.Details, a.TimestampUtc)).ToList()));
    }
}
