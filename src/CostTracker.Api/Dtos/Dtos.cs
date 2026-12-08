using System.ComponentModel.DataAnnotations;
using CostTracker.Domain;

namespace CostTracker.Api.Dtos;

// ---- requests ----
public record CreateProjectRequest([Required, StringLength(200)] string Name, [Range(0, 1_000_000_000)] decimal Budget);
public record CreateCostCodeRequest([Required, StringLength(50)] string Code, [StringLength(200)] string? Description, [Range(0, 1_000_000_000)] decimal Budget);
public record CreateWorkerRequest([Required, StringLength(200)] string Name, [Range(0.01, 10_000)] decimal HourlyRate);
public record CreatePayPeriodRequest(DateOnly StartDate, DateOnly EndDate);
public record CreateTimeEntryRequest(int WorkerId, int ProjectId, int CostCodeId, DateOnly Date, TimeOnly Start, TimeOnly End);
public record UpdateTimeEntryRequest(int CostCodeId, TimeOnly Start, TimeOnly End, [Required] string RowVersion);
public record CreateExpenseRequest(int ProjectId, int CostCodeId, [Range(0.01, 1_000_000_000)] decimal Amount, DateOnly Date, [StringLength(500)] string? Description);

// ---- responses ----
public record ProjectDto(int Id, string Name, decimal Budget)
{
    public static ProjectDto From(Project p) => new(p.Id, p.Name, p.Budget);
}
public record CostCodeDto(int Id, int ProjectId, string Code, string Description, decimal Budget)
{
    public static CostCodeDto From(CostCode c) => new(c.Id, c.ProjectId, c.Code, c.Description, c.Budget);
}
public record WorkerDto(int Id, string Name, decimal HourlyRate)
{
    public static WorkerDto From(Worker w) => new(w.Id, w.Name, w.HourlyRate);
}
public record PayPeriodDto(int Id, DateOnly StartDate, DateOnly EndDate, bool IsApproved)
{
    public static PayPeriodDto From(PayPeriod p) => new(p.Id, p.StartDate, p.EndDate, p.IsApproved);
}
public record TimeEntryDto(int Id, int WorkerId, int ProjectId, int CostCodeId, DateOnly Date, TimeOnly Start, TimeOnly End, decimal Hours, string RowVersion)
{
    public static TimeEntryDto From(TimeEntry t) =>
        new(t.Id, t.WorkerId, t.ProjectId, t.CostCodeId, t.Date, t.Start, t.End, t.Hours, Convert.ToBase64String(t.RowVersion));
}
public record ExpenseDto(int Id, int ProjectId, int CostCodeId, decimal Amount, DateOnly Date, string Description)
{
    public static ExpenseDto From(Expense e) => new(e.Id, e.ProjectId, e.CostCodeId, e.Amount, e.Date, e.Description);
}
public record AuditDto(long Id, string Entity, string EntityId, string Action, string Details, DateTime TimestampUtc);

public record Page<T>(int PageNumber, int PageSize, int Total, IReadOnlyList<T> Items);

// ---- reports ----
public record CostCodeLine(int CostCodeId, string Code, int ProjectId, decimal Budget, decimal Hours, decimal LaborCost, decimal ExpenseCost, decimal Actual, decimal Remaining, bool OverBudget);
public record BudgetVsActualReport(int ProjectId, string ProjectName, decimal Budget, decimal LaborCost, decimal ExpenseCost, decimal Actual, decimal Remaining, bool OverBudget, IReadOnlyList<CostCodeLine> Lines);
public record WeeklyHours(DateOnly WeekStart, decimal Hours);
public record WorkerHours(int WorkerId, string Name, decimal TotalHours, IReadOnlyList<WeeklyHours> Weeks);
