using Chaathan.Core;

namespace Chaathan.Dashboard;

/// <summary>What the dashboard window needs from the app. Everything runs on the UI thread.</summary>
public interface IDashboardHost
{
    /// <summary>What the page shows now, with the given week (0 = this week) on the Week tab
    /// and, when <paramref name="day"/> is given, that day's details open.</summary>
    DashboardSnapshot Build(int weekOffset, DateOnly? day = null);

    /// <summary>Applies a message from the page (checked by <see cref="DashboardCommands"/>) and saves.</summary>
    CommandResult Handle(string message);

    /// <summary>Opens a meeting's call; only https links are opened.</summary>
    void Join(string meetingId);

    /// <summary>Opens a Notion page in the browser (the link is checked by <see cref="DashboardCommands"/>).</summary>
    void OpenLink(string url);

    /// <summary>Starts a Notion sync now; the page hears how it went through <see cref="Changed"/>.</summary>
    void SyncNotion();

    /// <summary>Reads that week's meetings (and the week before, for the change in hours).</summary>
    Task LoadWeekAsync(int weekOffset);

    /// <summary>Reads the meetings of the week holding <paramref name="day"/>.</summary>
    Task LoadDayAsync(DateOnly day);

    /// <summary>Something the page shows changed outside it, e.g. a glass counted from Chaathan's bubble.</summary>
    event Action? Changed;

    /// <summary>Full screen or floating, and the floating bounds, on this PC.</summary>
    DashboardWindowPlace Place { get; }

    /// <summary>Saves <see cref="Place"/> (it is part of the settings).</summary>
    void SavePlace();

    void Log(string line);
}
