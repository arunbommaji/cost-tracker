using CostTracker.Domain;
using Xunit;

namespace CostTracker.Tests;

public class TimeEntryRulesTests
{
    private static TimeEntry Entry(int id, string start, string end)
    {
        var e = new TimeEntry { Id = id, WorkerId = 1 };
        e.SetTimes(TimeOnly.Parse(start), TimeOnly.Parse(end));
        return e;
    }

    [Fact]
    public void Valid_entry_has_no_errors()
    {
        var errors = TimeEntryRules.Validate(Entry(0, "09:00", "17:00"), Array.Empty<TimeEntry>(), false);
        Assert.Empty(errors);
    }

    [Fact]
    public void Hours_are_computed_from_times()
    {
        Assert.Equal(7.5m, Entry(0, "09:00", "16:30").Hours);
    }

    [Fact]
    public void End_before_start_is_rejected()
    {
        var errors = TimeEntryRules.Validate(Entry(0, "17:00", "09:00"), Array.Empty<TimeEntry>(), false);
        Assert.Contains(errors, e => e.Contains("End time"));
    }

    [Fact]
    public void Zero_length_entry_is_rejected()
    {
        var errors = TimeEntryRules.Validate(Entry(0, "09:00", "09:00"), Array.Empty<TimeEntry>(), false);
        Assert.Contains(errors, e => e.Contains("End time"));
    }

    [Fact]
    public void Overlapping_entry_is_rejected()
    {
        var existing = new[] { Entry(1, "09:00", "12:00") };
        var errors = TimeEntryRules.Validate(Entry(0, "11:00", "14:00"), existing, false);
        Assert.Contains(errors, e => e.Contains("overlaps"));
    }

    [Fact]
    public void Entry_fully_inside_existing_entry_is_rejected()
    {
        var existing = new[] { Entry(1, "08:00", "17:00") };
        var errors = TimeEntryRules.Validate(Entry(0, "10:00", "11:00"), existing, false);
        Assert.Contains(errors, e => e.Contains("overlaps"));
    }

    [Fact]
    public void Back_to_back_entries_are_allowed()
    {
        var existing = new[] { Entry(1, "09:00", "12:00") };
        var errors = TimeEntryRules.Validate(Entry(0, "12:00", "15:00"), existing, false);
        Assert.Empty(errors);
    }

    [Fact]
    public void More_than_sixteen_hours_in_a_day_is_rejected()
    {
        var existing = new[] { Entry(1, "00:00", "10:00") };
        var errors = TimeEntryRules.Validate(Entry(0, "10:00", "17:00"), existing, false);
        Assert.Contains(errors, e => e.Contains("16"));
    }

    [Fact]
    public void Exactly_sixteen_hours_is_allowed()
    {
        var existing = new[] { Entry(1, "00:00", "08:00") };
        var errors = TimeEntryRules.Validate(Entry(0, "08:00", "16:00"), existing, false);
        Assert.Empty(errors);
    }

    [Fact]
    public void Approved_pay_period_blocks_changes()
    {
        var errors = TimeEntryRules.Validate(Entry(0, "09:00", "17:00"), Array.Empty<TimeEntry>(), true);
        Assert.Contains(errors, e => e.Contains("approved"));
    }

    [Fact]
    public void Updating_an_entry_does_not_conflict_with_itself()
    {
        var stored = Entry(5, "09:00", "12:00");
        var changed = Entry(5, "09:00", "13:00");
        var errors = TimeEntryRules.Validate(changed, new[] { stored }, false);
        Assert.Empty(errors);
    }
}
