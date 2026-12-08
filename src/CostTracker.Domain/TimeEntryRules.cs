namespace CostTracker.Domain;

/// <summary>
/// Business rules for time entries. Pure logic (no database) so it is unit-testable.
/// </summary>
public static class TimeEntryRules
{
    public const decimal MaxHoursPerDay = 16m;

    public static decimal HoursBetween(TimeOnly start, TimeOnly end) =>
        end > start ? Math.Round((decimal)(end - start).TotalHours, 2) : 0m;

    /// <param name="candidate">The entry being created or changed.</param>
    /// <param name="sameWorkerSameDay">Entries already stored for that worker on that date.</param>
    /// <param name="periodApproved">True if the pay period containing the date is approved.</param>
    public static IReadOnlyList<string> Validate(
        TimeEntry candidate,
        IEnumerable<TimeEntry> sameWorkerSameDay,
        bool periodApproved)
    {
        var errors = new List<string>();

        if (periodApproved)
            errors.Add("The pay period is approved; time entries in it cannot be created or changed.");

        if (candidate.End <= candidate.Start)
        {
            errors.Add("End time must be after start time.");
            return errors;
        }

        var others = sameWorkerSameDay.Where(e => e.Id != candidate.Id).ToList();

        if (others.Any(e => candidate.Start < e.End && e.Start < candidate.End))
            errors.Add("Entry overlaps an existing entry for this worker.");

        var total = others.Sum(e => e.Hours) + HoursBetween(candidate.Start, candidate.End);
        if (total > MaxHoursPerDay)
            errors.Add($"A worker cannot log more than {MaxHoursPerDay} hours in one day (would be {total}).");

        return errors;
    }
}
