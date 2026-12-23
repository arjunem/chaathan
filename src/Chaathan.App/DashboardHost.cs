using Chaathan.Core;
using Chaathan.Dashboard;

namespace Chaathan.App;

/// <summary>
/// Joins the dashboard window to the app: the journal, the settings and the calendar. Keeps the
/// weeks of meetings the Week tab has read, for a few minutes.
/// </summary>
internal sealed class DashboardHost : IDashboardHost
{
    private static readonly TimeSpan WeekCacheAge = TimeSpan.FromMinutes(5);

    private readonly AppSettings _settings;
    private readonly Action _saveSettings;
    private readonly IJournalStore _store;
    private readonly MeetingsService _meetings;
    private readonly Action<Meeting> _join;
    private readonly Dictionary<int, (DateTime ReadAt, IReadOnlyList<Meeting> Meetings)> _weeks = [];

    public DashboardHost(AppSettings settings, Action saveSettings, IJournalStore store, Journal journal,
        MeetingsService meetings, Action<Meeting> join)
    {
        _settings = settings;
        _saveSettings = saveSettings;
        _store = store;
        Journal = journal;
        _meetings = meetings;
        _join = join;
        _meetings.Changed += () =>
        {
            _weeks.Clear(); // signed in or out, or a fresh read: read the weeks again when asked
            Changed?.Invoke();
        };
    }

    public Journal Journal { get; }

    /// <summary>The Notion sync's state for the page, set once the sync exists (it is made after this host).</summary>
    public Func<NotionView>? NotionState { get; set; }

    /// <summary>Starts a Notion sync, set with <see cref="NotionState"/>.</summary>
    public Action? SyncNotionNow { get; set; }

    public void SyncNotion() => SyncNotionNow?.Invoke();

    /// <summary>What the Settings page shows, set by the app (it owns the reminders and the sync).</summary>
    public Func<SettingsView>? SettingsState { get; set; }

    /// <summary>Applies a setting from the Settings page, the same way the tray menu does; saves.</summary>
    public Action<SettingChange>? ApplySetting { get; set; }

    /// <summary>Calls Chaathan in now, the tray's "Call Chaathan now"; set by the app.</summary>
    public Action? CallChaathan { get; set; }

    public event Action? Changed;

    public DashboardWindowPlace Place => _settings.Dashboard.Window;

    public void SavePlace() => _saveSettings();

    public Change Now() => new(_settings.DeviceId, DateTime.Now);

    /// <summary>A glass from Chaathan's water bubble.</summary>
    public void CountGlass()
    {
        Journal.AddWater(Now(), 1);
        SaveJournal();
        Changed?.Invoke();
    }

    /// <summary>"Yes" to a course session from Chaathan's bubble: today's session is done.</summary>
    public void MarkSessionDone(Guid courseId)
    {
        var now = Now();
        if (Journal.LiveCourse(courseId) is not { } course || Journal.SessionDone(course, now.Today)) return;
        Journal.ToggleSession(now, courseId, now.Today);
        SaveJournal();
        Changed?.Invoke();
    }

    public DashboardSnapshot Build(int weekOffset, DateOnly? day = null) =>
        DashboardSnapshot.Build(new DashboardInput(
            Journal, _settings.Dashboard, DateTime.Now, Info(), _meetings.Meetings,
            weekOffset, Week(weekOffset), Week(weekOffset - 1),
            day, day is { } d ? Week(OffsetOf(d)) : null, NotionState?.Invoke(), SettingsState?.Invoke()));

    public CommandResult Handle(string message)
    {
        var result = DashboardCommands.Apply(message, Journal, _settings.Dashboard, Now());
        switch (result.Effect)
        {
            case CommandEffect.Journal:
                SaveJournal();
                break;
            case CommandEffect.Layout:
            case CommandEffect.Look:
                _saveSettings();
                break;
            case CommandEffect.Setting when result.Setting is { } setting:
                ApplySetting?.Invoke(setting);
                break;
            case CommandEffect.CallChaathan:
                CallChaathan?.Invoke(); // he walks in over the dashboard: his window stays on top
                break;
        }
        return result;
    }

    public void Join(string meetingId)
    {
        var meeting = _meetings.Meetings.Concat(_weeks.Values.SelectMany(w => w.Meetings)).FirstOrDefault(m => m.Id == meetingId);
        if (meeting is not null) _join(meeting);
    }

    public void OpenLink(string url)
    {
        if (!url.StartsWith("https://www.notion.so/", StringComparison.Ordinal)) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            App.Log("Could not open " + url + ": " + ex.Message);
        }
    }

    public async Task LoadWeekAsync(int weekOffset)
    {
        await LoadOffsetAsync(weekOffset);
        await LoadOffsetAsync(weekOffset - 1);
    }

    public Task LoadDayAsync(DateOnly day) => LoadOffsetAsync(OffsetOf(day));

    private async Task LoadOffsetAsync(int offset)
    {
        if (_weeks.TryGetValue(offset, out var cached) && DateTime.Now - cached.ReadAt < WeekCacheAge) return;
        var monday = Core.Journal.WeekStart(DateOnly.FromDateTime(DateTime.Now)).AddDays(7 * offset).ToDateTime(TimeOnly.MinValue);
        if (await _meetings.FetchRangeAsync(monday, monday.AddDays(7)) is { } read)
            _weeks[offset] = (DateTime.Now, read);
    }

    /// <summary>Weeks from this one to the one holding <paramref name="day"/>.</summary>
    private static int OffsetOf(DateOnly day) =>
        (Core.Journal.WeekStart(day).DayNumber - Core.Journal.WeekStart(DateOnly.FromDateTime(DateTime.Now)).DayNumber) / 7;

    public void Log(string line) => App.Log(line);

    /// <summary>Raised after the journal was saved, so the Notion sync can follow.</summary>
    public event Action? Saved;

    /// <summary>Tells an open dashboard to redraw, after the journal changed behind its back.</summary>
    public void Refresh() => Changed?.Invoke();

    public void SaveJournal()
    {
        if (SaveJournalQuietly()) Saved?.Invoke();
    }

    /// <summary>Saves without telling the sync, for changes that came from the sync.</summary>
    public bool SaveJournalQuietly()
    {
        try
        {
            _store.Save(Journal);
            return true;
        }
        catch (Exception ex)
        {
            App.Log("Could not save the journal: " + ex.Message);
            return false;
        }
    }

    /// <summary>A week's meetings once read; null until then (the page says it is reading them).</summary>
    private IReadOnlyList<Meeting>? Week(int offset) =>
        _weeks.TryGetValue(offset, out var w) ? w.Meetings : null;

    private MeetingsInfo Info() => new(
        _meetings.Status switch
        {
            MeetingsStatus.SetupNeeded => "setup",
            MeetingsStatus.SignedOut => "signedOut",
            MeetingsStatus.SigningIn => "signingIn",
            MeetingsStatus.Loading => "loading",
            MeetingsStatus.Problem => "problem",
            _ => "ready",
        },
        _meetings.Problem, _meetings.Account, _meetings.UpdatedAt);
}
