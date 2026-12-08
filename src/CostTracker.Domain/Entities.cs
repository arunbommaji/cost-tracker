namespace CostTracker.Domain;

public class Project
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public decimal Budget { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public List<CostCode> CostCodes { get; set; } = new();
}

public class CostCode
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public Project? Project { get; set; }
    public string Code { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Budget { get; set; }
}

public class Worker
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public decimal HourlyRate { get; set; }
}

public class PayPeriod
{
    public int Id { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public bool IsApproved { get; set; }
    public DateTime? ApprovedUtc { get; set; }
}

public class TimeEntry
{
    public int Id { get; set; }
    public int WorkerId { get; set; }
    public Worker? Worker { get; set; }
    public int ProjectId { get; set; }
    public int CostCodeId { get; set; }
    public DateOnly Date { get; set; }
    public TimeOnly Start { get; set; }
    public TimeOnly End { get; set; }
    public decimal Hours { get; set; }

    /// <summary>SQL Server rowversion; used for optimistic concurrency on updates.</summary>
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public void SetTimes(TimeOnly start, TimeOnly end)
    {
        Start = start;
        End = end;
        Hours = TimeEntryRules.HoursBetween(start, end);
    }
}

public class Expense
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public int CostCodeId { get; set; }
    public decimal Amount { get; set; }
    public DateOnly Date { get; set; }
    public string Description { get; set; } = "";
}

public class AuditLog
{
    public long Id { get; set; }
    public string Entity { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string Action { get; set; } = "";
    public string Details { get; set; } = "";
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
}
