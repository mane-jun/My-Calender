namespace MyCalender;

internal sealed record CalendarEntry(Guid Id, string Title, DateOnly Start, DateOnly End,
    bool Important = false, bool Completed = false, TimeOnly? Time = null,
    TimeOnly? EndTime = null, bool HasEnd = false)
{
    public CalendarDate Schedule => new(Start, Time, HasEnd || End != Start ? End : null, EndTime);
}

internal sealed record CalendarDate(DateOnly Start, TimeOnly? StartTime, DateOnly? End, TimeOnly? EndTime)
{
    public bool IsValid => End is { } end
        ? end >= Start && StartTime.HasValue == EndTime.HasValue &&
            (end > Start || EndTime is null || EndTime >= StartTime)
        : EndTime is null;
}

internal sealed record CalendarChanges(string? Title = null, CalendarDate? Date = null,
    bool? Important = null, bool? Completed = null)
{
    public bool IsEmpty => Title is null && Date is null && Important is null && Completed is null;
}

internal sealed record CalendarDay(DateOnly Date, IReadOnlyList<CalendarEntry> Entries)
{
    public const int CellEntryLimit = 3;

    public IEnumerable<CalendarEntry> EntriesInCell(int availableLines) =>
        Entries.Take(Math.Min(CellEntryLimit, availableLines));
}

internal sealed class CalendarMonth
{
    public DateOnly First { get; }
    public IReadOnlyList<CalendarDay> Days { get; }

    public CalendarMonth(DateOnly month, IEnumerable<CalendarEntry> entries)
    {
        First = new DateOnly(month.Year, month.Month, 1);
        int offset = (int)First.DayOfWeek;
        int weeks = (offset + DateTime.DaysInMonth(month.Year, month.Month) + 6) / 7;
        var start = First.AddDays(-offset);
        var end = start.AddDays(weeks * 7 - 1);
        var visible = entries.Where(entry => entry.Start <= end && entry.End >= start)
            .OrderBy(entry => entry.Completed).ThenByDescending(entry => entry.Important)
            .ThenBy(entry => entry.Time).ThenBy(entry => entry.Title, StringComparer.CurrentCulture)
            .ToArray();
        Days = Enumerable.Range(0, weeks * 7).Select(start.AddDays)
            .Select(day => new CalendarDay(day, visible.Where(entry => entry.Start <= day && day <= entry.End).ToArray()))
            .ToArray();
    }
}
