namespace Chaathan.Core;

/// <summary>Where a block sits in a day's column when blocks overlap: column <see cref="Column"/> of <see cref="Columns"/>.</summary>
public sealed record Placed<T>(T Item, int Column, int Columns);

public static class WeekLayout
{
    /// <summary>
    /// Puts overlapping blocks side by side. Blocks that overlap, directly or through others,
    /// share one width; each takes the first column free at its start.
    /// </summary>
    public static IReadOnlyList<Placed<T>> Arrange<T>(IEnumerable<T> items, Func<T, DateTime> start, Func<T, DateTime> end)
    {
        var sorted = items.OrderBy(start).ThenByDescending(end).ToList();
        var result = new List<Placed<T>>();
        var group = new List<(T Item, int Column)>();
        var columnEnds = new List<DateTime>();
        var groupEnd = DateTime.MinValue;

        foreach (var item in sorted)
        {
            if (group.Count > 0 && start(item) >= groupEnd) Flush();
            var column = columnEnds.FindIndex(e => e <= start(item));
            if (column < 0)
            {
                column = columnEnds.Count;
                columnEnds.Add(end(item));
            }
            else columnEnds[column] = end(item);
            group.Add((item, column));
            if (end(item) > groupEnd) groupEnd = end(item);
        }
        Flush();
        return result;

        void Flush()
        {
            foreach (var (item, column) in group)
                result.Add(new Placed<T>(item, column, columnEnds.Count));
            group.Clear();
            columnEnds.Clear();
            groupEnd = DateTime.MinValue;
        }
    }
}

/// <summary>A week's totals for "The week in numbers". Nulls are "nothing to average yet".</summary>
public sealed record WeekNumbers(
    double? WaterPerDay,
    double? SleepPerNight,
    int ReadingMinutes,
    int ReadingPages,
    int? HabitsPercent,
    double? MeetingHours,
    int NotesDone);

public static class WeekStats
{
    /// <summary>
    /// Totals for the week starting <paramref name="monday"/>, counting only the days up to
    /// <paramref name="today"/>. <paramref name="meetings"/> null means they weren't read.
    /// </summary>
    public static WeekNumbers For(Journal journal, DateOnly monday, DateOnly today, IEnumerable<Meeting>? meetings)
    {
        var last = monday.AddDays(6) < today ? monday.AddDays(6) : today;
        var days = new List<DateOnly>();
        for (var d = monday; d <= last; d = d.AddDays(1)) days.Add(d);

        var nights = days.Select(d => journal.SleepOn(d)?.Hours).OfType<double>().ToList();
        var habits = journal.LiveHabits.ToList();
        var weekFrom = monday.ToDateTime(TimeOnly.MinValue);
        var weekTo = weekFrom.AddDays(7);

        return new WeekNumbers(
            WaterPerDay: days.Count == 0 ? null : Math.Round(days.Average(d => (double)journal.Glasses(d)), 1),
            SleepPerNight: nights.Count == 0 ? null : Math.Round(nights.Average(), 1),
            ReadingMinutes: days.Sum(journal.ReadingMinutes),
            ReadingPages: days.Sum(journal.ReadingPages),
            HabitsPercent: days.Sum(d => habits.Count(h => Journal.IsDue(h, d))) is var due && due == 0 ? null
                : (int)Math.Round(100.0 * days.Sum(d => habits.Count(h => Journal.IsDue(h, d) && journal.IsDone(h, d))) / due),
            MeetingHours: meetings is null ? null : Math.Round(meetings
                .Where(m => m.NeedsReminder)
                .Sum(m => Math.Max(0, ((m.End < weekTo ? m.End : weekTo) - (m.Start > weekFrom ? m.Start : weekFrom)).TotalHours)), 1),
            NotesDone: journal.LiveNotes.Count(n => n.Done && n.DoneAt is { } at && at >= weekFrom && at < weekTo));
    }
}
