using CostTracker.Api.Data;
using CostTracker.Api.Dtos;
using CostTracker.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CostTracker.Api.Controllers;

[Route("api/pay-periods")]
public class PayPeriodsController(CostTrackerDb db) : ApiControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create(CreatePayPeriodRequest req, CancellationToken ct)
    {
        if (req.EndDate < req.StartDate)
            return BusinessRuleViolation(new[] { "End date must not be before start date." });

        if (await db.PayPeriods.AnyAsync(p => p.StartDate <= req.EndDate && req.StartDate <= p.EndDate, ct))
            return BusinessRuleViolation(new[] { "Pay period overlaps an existing pay period." });

        var period = new PayPeriod { StartDate = req.StartDate, EndDate = req.EndDate };
        db.PayPeriods.Add(period);
        await db.SaveChangesAsync(ct);
        db.Audit("PayPeriod", period.Id, "Created", $"{period.StartDate}..{period.EndDate}");
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Get), new { id = period.Id }, PayPeriodDto.From(period));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct)
    {
        var p = await db.PayPeriods.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return p is null ? Missing("Pay period") : Ok(PayPeriodDto.From(p));
    }

    [HttpPost("{id:int}/approve")]
    public async Task<IActionResult> Approve(int id, CancellationToken ct)
    {
        var p = await db.PayPeriods.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return Missing("Pay period");
        if (p.IsApproved) return Ok(PayPeriodDto.From(p));

        p.IsApproved = true;
        p.ApprovedUtc = DateTime.UtcNow;
        db.Audit("PayPeriod", p.Id, "Approved");
        await db.SaveChangesAsync(ct);
        return Ok(PayPeriodDto.From(p));
    }
}
