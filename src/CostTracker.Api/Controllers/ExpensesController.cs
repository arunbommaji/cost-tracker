using CostTracker.Api.Data;
using CostTracker.Api.Dtos;
using CostTracker.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CostTracker.Api.Controllers;

[Route("api/expenses")]
public class ExpensesController(CostTrackerDb db) : ApiControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create(CreateExpenseRequest req, CancellationToken ct)
    {
        if (!await db.CostCodes.AnyAsync(c => c.Id == req.CostCodeId && c.ProjectId == req.ProjectId, ct))
            return BusinessRuleViolation(new[] { "Cost code does not belong to the project." });

        var e = new Expense
        {
            ProjectId = req.ProjectId, CostCodeId = req.CostCodeId,
            Amount = req.Amount, Date = req.Date, Description = req.Description ?? ""
        };
        db.Expenses.Add(e);
        await db.SaveChangesAsync(ct);
        db.Audit("Expense", e.Id, "Created", $"{e.Amount} on cost code {e.CostCodeId}");
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Get), new { id = e.Id }, ExpenseDto.From(e));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct)
    {
        var e = await db.Expenses.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return e is null ? Missing("Expense") : Ok(ExpenseDto.From(e));
    }
}
