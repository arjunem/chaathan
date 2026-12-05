namespace Chaathan.Core;

/// <summary>
/// Decides when each reminder is due. Pure logic with an injectable clock, so it can be
/// tested without waiting. The app calls <see cref="CollectDue"/> every few seconds.
/// </summary>
public sealed class ReminderEngine
{
    private readonly Func<DateTime> _now;
    private readonly List<ReminderDefinition> _reminders;
    private readonly Dictionary<string, DateTime> _next = new();
    private readonly HashSet<string> _snoozed = new();

    public ReminderEngine(IEnumerable<ReminderDefinition> reminders, Func<DateTime>? now = null)
    {
        _now = now ?? (() => DateTime.Now);
        _reminders = reminders.ToList();
        RescheduleAll();
    }

    public IReadOnlyList<ReminderDefinition> Reminders => _reminders;

    /// <summary>While set and in the future, nothing fires.</summary>
    public DateTime? PausedUntil { get; private set; }

    public bool IsPaused => PausedUntil is { } until && _now() < until;

    public void Pause(TimeSpan duration) => PausedUntil = _now() + duration;

    public void Resume() => PausedUntil = null;

    /// <summary>Starts every reminder's countdown again from now.</summary>
    public void RescheduleAll()
    {
        foreach (var r in _reminders)
            Reschedule(r.Id);
    }

    /// <summary>Restarts one reminder's countdown, e.g. after its interval changed.</summary>
    public void Reschedule(string id)
    {
        var r = Find(id);
        if (r is null)
            return;
        _next[id] = ComputeNext(r, _now());
        _snoozed.Remove(id);
    }

    /// <summary>Brings this reminder back after <paramref name="minutes"/>, even outside its hours.</summary>
    public void Snooze(string id, int minutes)
    {
        _next[id] = _now().AddMinutes(Math.Max(1, minutes));
        _snoozed.Add(id);
    }

    /// <summary>When the reminder will next fire, or null if it is off or has no active days.</summary>
    public DateTime? NextDue(string id)
    {
        var r = Find(id);
        if (r is null || !r.Enabled || !_next.TryGetValue(id, out var next) || next == DateTime.MaxValue)
            return null;
        return next;
    }

    /// <summary>The soonest upcoming reminder, for the tray menu.</summary>
    public (ReminderDefinition Reminder, DateTime At)? Soonest()
    {
        (ReminderDefinition, DateTime)? best = null;
        foreach (var r in _reminders)
        {
            if (NextDue(r.Id) is { } at && (best is null || at < best.Value.Item2))
                best = (r, at);
        }
        return best;
    }

    /// <summary>
    /// Returns the reminders that are due now and moves each one to its next time.
    /// If the PC slept through several slots, the reminder fires once, not many times.
    /// </summary>
    public IReadOnlyList<ReminderDefinition> CollectDue()
    {
        var now = _now();
        if (IsPaused)
            return [];
        if (PausedUntil is not null)
            PausedUntil = null; // the pause has run out

        var due = new List<ReminderDefinition>();
        foreach (var r in _reminders)
        {
            if (!r.Enabled)
                continue;
            if (!_next.TryGetValue(r.Id, out var next))
            {
                _next[r.Id] = ComputeNext(r, now);
                continue;
            }
            if (now < next)
                continue;

            // A snooze is a promise to come back, so it fires even just after hours.
            // A regular slot missed while the PC slept only fires if we are still in hours.
            if (_snoozed.Remove(r.Id) || IsActive(r, now))
                due.Add(r);
            _next[r.Id] = ComputeNext(r, now);
        }
        return due;
    }

    /// <summary>True when <paramref name="time"/> is on one of the reminder's days and within its hours.</summary>
    public static bool IsActive(ReminderDefinition r, DateTime time)
    {
        if (!r.Days.Contains(time.DayOfWeek))
            return false;
        var t = TimeOnly.FromDateTime(time);
        return t >= r.ActiveFrom && t <= r.ActiveUntil;
    }

    /// <summary>
    /// The next time after <paramref name="from"/> this reminder should fire:
    /// one interval later if that is still inside the active hours, otherwise one interval
    /// after the start of the next active window (9:00 start, 45 min → 9:45).
    /// Returns <see cref="DateTime.MaxValue"/> when the reminder has no days at all.
    /// </summary>
    public static DateTime ComputeNext(ReminderDefinition r, DateTime from)
    {
        var interval = TimeSpan.FromMinutes(Math.Max(1, r.IntervalMinutes));
        var candidate = from + interval;
        if (IsActive(r, candidate))
            return candidate;

        for (var day = 0; day <= 7; day++)
        {
            var date = from.Date.AddDays(day);
            if (!r.Days.Contains(date.DayOfWeek))
                continue;
            var windowStart = date + r.ActiveFrom.ToTimeSpan();
            var windowEnd = date + r.ActiveUntil.ToTimeSpan();
            if (windowStart <= from)
                continue;
            var first = windowStart + interval;
            // Interval longer than the window: fire once at the window start instead.
            return first <= windowEnd ? first : windowStart;
        }
        return DateTime.MaxValue;
    }

    private ReminderDefinition? Find(string id) => _reminders.FirstOrDefault(r => r.Id == id);
}
