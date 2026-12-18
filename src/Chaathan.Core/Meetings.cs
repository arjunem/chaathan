using System.Text.RegularExpressions;

namespace Chaathan.Core;

/// <summary>One calendar event, with its times in local time.</summary>
/// <param name="JoinUrl">The video call link, when there is one.</param>
/// <param name="Declined">You said no to it.</param>
/// <param name="IsFree">It is marked "free" (doesn't block time), e.g. a reminder or a holiday.</param>
public sealed record Meeting(
    string Id,
    string Subject,
    DateTime Start,
    DateTime End,
    bool IsAllDay = false,
    string? Location = null,
    string? JoinUrl = null,
    bool IsCancelled = false,
    bool Declined = false,
    bool IsFree = false)
{
    /// <summary>Worth walking in for: a timed meeting you are going to.</summary>
    public bool NeedsReminder => !IsAllDay && !IsCancelled && !Declined && !IsFree;

    /// <summary>"Meet", "Zoom", "Teams" or "Webex", from the join link.</summary>
    public string? Platform => MeetingLinks.PlatformOf(JoinUrl);
}

/// <summary>Where meetings come from (Google Calendar now; Microsoft 365 later).</summary>
public interface ICalendarSource
{
    string Name { get; }

    bool IsSignedIn { get; }

    /// <summary>The meetings that overlap <paramref name="from"/>..<paramref name="to"/>, by start time.</summary>
    /// <exception cref="CalendarSignInNeededException">The sign-in has expired or was revoked.</exception>
    Task<IReadOnlyList<Meeting>> GetAsync(DateTime from, DateTime to, CancellationToken ct = default);
}

/// <summary>The calendar needs you to sign in again (expired, revoked or never signed in).</summary>
public sealed class CalendarSignInNeededException(string message, Exception? inner = null)
    : Exception(message, inner);

/// <summary>Finds and checks video call links.</summary>
public static partial class MeetingLinks
{
    [GeneratedRegex(
        @"https://(?:meet\.google\.com/[a-z]{3}-[a-z]{4}-[a-z]{3}" +
        @"|[\w.-]*zoom\.us/(?:j|my|w)/[^\s<>""')\]]+" +
        @"|teams\.microsoft\.com/l/meetup-join/[^\s<>""')\]]+" +
        @"|teams\.live\.com/meet/[^\s<>""')\]]+" +
        @"|[\w.-]+\.webex\.com/[^\s<>""')\]]+)",
        RegexOptions.IgnoreCase)]
    private static partial Regex CallLink();

    /// <summary>The first video call link in a location or description, or null.</summary>
    public static string? Find(string? text) =>
        string.IsNullOrEmpty(text) ? null : CallLink().Match(text) is { Success: true } m ? m.Value : null;

    /// <summary>Only https links are ever opened.</summary>
    public static bool IsSafe(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    public static string? PlatformOf(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        var host = uri.Host.ToLowerInvariant();
        return host == "meet.google.com" ? "Meet"
            : host == "zoom.us" || host.EndsWith(".zoom.us") ? "Zoom"
            : host.StartsWith("teams.") ? "Teams"
            : host.EndsWith(".webex.com") ? "Webex"
            : null;
    }
}

public enum MeetingAlertKind { Soon, StartingNow }

public sealed record MeetingAlert(Meeting Meeting, MeetingAlertKind Kind);

/// <summary>
/// Decides when to tell you about a meeting: once a few minutes before it, and once more as it
/// starts unless you already joined or said OK. A meeting that moves is told about again at its
/// new time. Pure logic, called every few seconds with the current time.
/// </summary>
public sealed class MeetingAlerts
{
    /// <summary>How long after the start the "starting now" nudge may still come.</summary>
    public static readonly TimeSpan StartWindow = TimeSpan.FromMinutes(2);

    private readonly HashSet<(string Id, DateTime Start, MeetingAlertKind Kind)> _told = [];
    private readonly HashSet<(string Id, DateTime Start)> _handled = [];
    private readonly Dictionary<(string Id, DateTime Start), DateTime> _snoozed = [];

    /// <param name="leadMinutes">How long before the start to warn; 0 turns that warning off.</param>
    /// <param name="nudge">Whether to nudge again as the meeting starts.</param>
    public IReadOnlyList<MeetingAlert> Check(IEnumerable<Meeting> meetings, DateTime now, int leadMinutes, bool nudge)
    {
        Forget(now);
        var alerts = new List<MeetingAlert>();
        foreach (var m in meetings.Where(m => m.NeedsReminder && now < m.End).OrderBy(m => m.Start))
        {
            var key = (m.Id, m.Start);
            if (_handled.Contains(key)) continue;

            // A snooze is a promise to come back, whatever the windows below say.
            if (_snoozed.TryGetValue(key, out var until))
            {
                if (now < until) continue;
                _snoozed.Remove(key);
                var kind = now < m.Start ? MeetingAlertKind.Soon : MeetingAlertKind.StartingNow;
                _told.Add((m.Id, m.Start, kind));
                alerts.Add(new MeetingAlert(m, kind));
                continue;
            }

            if (leadMinutes > 0 && now < m.Start && now >= m.Start.AddMinutes(-leadMinutes)
                && _told.Add((m.Id, m.Start, MeetingAlertKind.Soon)))
                alerts.Add(new MeetingAlert(m, MeetingAlertKind.Soon));
            else if (nudge && now >= m.Start && now <= m.Start + StartWindow
                     && _told.Add((m.Id, m.Start, MeetingAlertKind.StartingNow)))
                alerts.Add(new MeetingAlert(m, MeetingAlertKind.StartingNow));
        }
        return alerts;
    }

    /// <summary>You joined or said OK: nothing more about this meeting.</summary>
    public void Handled(Meeting m)
    {
        _handled.Add((m.Id, m.Start));
        _snoozed.Remove((m.Id, m.Start));
    }

    /// <summary>Tell about this meeting again at <paramref name="until"/>.</summary>
    public void Snooze(Meeting m, DateTime until) => _snoozed[(m.Id, m.Start)] = until;

    /// <summary>Forgets everything, e.g. after signing out.</summary>
    public void Reset()
    {
        _told.Clear();
        _handled.Clear();
        _snoozed.Clear();
    }

    // Old entries can't matter any more; this keeps the sets small in an app that runs for weeks.
    private void Forget(DateTime now)
    {
        var cutoff = now.AddDays(-2);
        _told.RemoveWhere(t => t.Start < cutoff);
        _handled.RemoveWhere(t => t.Start < cutoff);
        foreach (var key in _snoozed.Keys.Where(k => k.Start < cutoff).ToList())
            _snoozed.Remove(key);
    }
}

/// <summary>The once-a-day summary of what's ahead.</summary>
public static class Agenda
{
    /// <summary>Today's meetings that haven't ended yet and that you are going to, by start time.</summary>
    public static IReadOnlyList<Meeting> Ahead(IEnumerable<Meeting> meetings, DateTime now) =>
        meetings
            .Where(m => m.NeedsReminder && m.Start.Date == now.Date && m.End > now)
            .OrderBy(m => m.Start)
            .ToList();

    /// <summary>"3 meetings today: 10:00 Standup, 13:30 Design review, 16:00 1:1."</summary>
    public static string Build(IReadOnlyList<Meeting> ahead, int max = 4)
    {
        if (ahead.Count == 0)
            return "No meetings today. A good day to get things done!";
        var shown = string.Join(", ", ahead.Take(max).Select(m => $"{m.Start:HH:mm} {Short(m.Subject)}"));
        var more = ahead.Count > max ? $", and {ahead.Count - max} more" : "";
        var count = ahead.Count == 1 ? "1 meeting" : $"{ahead.Count} meetings";
        return $"{count} today: {shown}{more}.";
    }

    /// <summary>True the first time it is past <paramref name="after"/> on a day it hasn't been said.</summary>
    public static bool IsDue(DateOnly? lastShown, DateTime now, TimeOnly after) =>
        lastShown != DateOnly.FromDateTime(now) && TimeOnly.FromDateTime(now) >= after;

    /// <summary>On a weekend with nothing on, stay quiet.</summary>
    public static bool WorthSaying(int meetingsAhead, DateTime now) =>
        meetingsAhead > 0 || now.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

    private static string Short(string subject) =>
        subject.Length <= 28 ? subject : subject[..27].TrimEnd() + "…";
}
