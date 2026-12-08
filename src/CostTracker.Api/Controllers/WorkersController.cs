using CostTracker.Api.Data;
using CostTracker.Api.Dtos;
using CostTracker.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CostTracker.Api.Controllers;

[Route("api/workers")]
public class WorkersController(CostTrackerDb db) : ApiControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create(CreateWorkerRequest req, CancellationToken ct)
    {
        var w = new Worker { Name = req.Name.Trim(), HourlyRate = req.HourlyRate };
        db.Workers.Add(w);
        await db.SaveChangesAsync(ct);
        db.Audit("Worker", w.Id, "Created", $"Rate {w.HourlyRate}");
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Get), new { id = w.Id }, WorkerDto.From(w));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct)
    {
        var w = await db.Workers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return w is null ? Missing("Worker") : Ok(WorkerDto.From(w));
    }
}
