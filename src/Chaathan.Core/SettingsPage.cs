using System.Text.Json;

namespace Chaathan.Core;

/// <summary>The choices the tray menu and the dashboard's Settings page both offer.</summary>
public static class SettingChoices
{
    /// <summary>Minutes between water reminders.</summary>
    public static readonly IReadOnlyList<int> Intervals = [30, 45, 60, 90];

    /// <summary>The battery alert's threshold in percent; 0 is off.</summary>
    public static readonly IReadOnlyList<int> BatteryAlerts = [0, 10, 15, 20, 30, 50];

    /// <summary>How far from the edge Chaathan stops, in percent of the screen.</summary>
    public static readonly IReadOnlyList<int> StopPercents = [10, 15, 20];

    /// <summary>Minutes before a meeting to remind; 0 is off.</summary>
    public static readonly IReadOnlyList<int> MeetingLeads = [0, 1, 5, 10, 15];

    public static readonly IReadOnlyList<string> Sides = Enum.GetNames<ScreenSide>();
    public static readonly IReadOnlyList<string> Sizes = Enum.GetNames<CharacterSize>();
    public static readonly IReadOnlyList<string> BubbleThemes = Enum.GetNames<AppTheme>();

    /// <summary>The longest character name the page may send; the app also checks it is one it has.</summary>
    public const int MaxCharacterName = 100;
}

/// <summary>A setting the Settings page asked for. The app applies it the same way the tray menu does.</summary>
public enum SettingKey
{
    /// <summary>Water reminder on or off: <see cref="SettingChange.On"/>.</summary>
    Water,
    /// <summary>Minutes between water reminders: <see cref="SettingChange.Number"/>, one of <see cref="SettingChoices.Intervals"/>.</summary>
    WaterEvery,
    /// <summary>Pause the reminders for an hour, or resume them if paused.</summary>
    Pause,
    /// <summary>Wait while a call has the microphone: <see cref="SettingChange.On"/>.</summary>
    QuietDuringCalls,
    /// <summary>Battery alert threshold: <see cref="SettingChange.Number"/>, one of <see cref="SettingChoices.BatteryAlerts"/>.</summary>
    BatteryAlert,
    /// <summary>Notion syncs on its own: <see cref="SettingChange.On"/>.</summary>
    NotionAuto,
    /// <summary>The app reads a Notion token from the clipboard itself; the page never holds it.</summary>
    NotionTokenFromClipboard,
    /// <summary>Delete the kept Notion token.</summary>
    NotionForget,

    /// <summary>Which character walks in: <see cref="SettingChange.Text"/>, a name the app must find among its characters.</summary>
    Character,
    /// <summary>The side he comes from: <see cref="SettingChange.Number"/> is a <see cref="ScreenSide"/>.</summary>
    ComeFrom,
    /// <summary>How far in he stops: <see cref="SettingChange.Number"/>, one of <see cref="SettingChoices.StopPercents"/>.</summary>
    StopAt,
    /// <summary><see cref="SettingChange.Number"/> is a <see cref="CharacterSize"/>.</summary>
    Size,
    Sound,
    VoiceAnswers,
    /// <summary>Listen (offline) for "Chaathan dashboard".</summary>
    WakeWord,
    HideFromScreenShare,
    OpenCharactersFolder,

    /// <summary>Minutes before a meeting: <see cref="SettingChange.Number"/>, one of <see cref="SettingChoices.MeetingLeads"/>.</summary>
    MeetingLead,
    MeetingNudge,
    MeetingToast,
    MeetingAgenda,
    /// <summary>Open the meetings window.</summary>
    ShowMeetings,
    /// <summary>Open the meetings window, and sign in to Google if signed out (as the tray does).</summary>
    MeetingsAccount,

    /// <summary>Speech bubble colours: <see cref="SettingChange.Number"/> is an <see cref="AppTheme"/>.</summary>
    BubbleTheme,
    StartWithWindows,
    Vitals,
    SideTab,
    ShowBluetooth,
    OpenSettingsFolder,
}

public sealed record SettingChange(SettingKey Key, bool On = false, int Number = 0, string? Text = null);

/// <summary>The Reminders group of the Settings page.</summary>
/// <param name="Status">"Next: Water at 14:55", "Paused until 15:30" or "On a call (Teams): I'll wait", as the tray says it.</param>
public sealed record RemindersSettingsView(bool Water, int Every, IReadOnlyList<int> Intervals, bool Paused, string Status,
    bool QuietDuringCalls, int BatteryAlert, IReadOnlyList<int> BatteryAlerts);

/// <summary>The Character group. The name you go by is in the snapshot's look (profileName).</summary>
/// <param name="Presenting">He is on screen now: a new character waits until he has walked off.</param>
public sealed record CharacterSettingsView(string Character, IReadOnlyList<string> Characters, bool Presenting,
    string ComeFrom, IReadOnlyList<string> Sides, int StopAt, IReadOnlyList<int> StopPercents,
    string Size, IReadOnlyList<string> Sizes, bool Sound, bool VoiceAnswers, bool WakeWord, bool HideFromScreenShare);

/// <param name="State">setup, signedOut, signingIn or ready, as <see cref="MeetingsInfo.State"/> says it.</param>
/// <param name="Account">The signed-in account, if any.</param>
public sealed record MeetingsSettingsView(string State, string? Account, int Lead, IReadOnlyList<int> Leads,
    bool Nudge, bool Toast, bool Agenda);

/// <param name="Hotkey">The dashboard's hotkey as text ("Ctrl+Alt+D"), or empty.</param>
/// <param name="HotkeyProblem">Why it could not be set, if it couldn't.</param>
/// <param name="SideTab">The tab on the screen's right edge is on.</param>
public sealed record AppSettingsView(string BubbleTheme, IReadOnlyList<string> BubbleThemes, bool StartWithWindows, bool Vitals,
    string Hotkey, string? HotkeyProblem, bool SideTab = false);

/// <summary>What the Settings page shows. Secrets, such as the Notion token, are never in it.</summary>
public sealed record SettingsView(RemindersSettingsView Reminders, CharacterSettingsView? Character = null,
    MeetingsSettingsView? Meetings = null, AppSettingsView? App = null);

/// <summary>Reads the Settings page's messages. Values outside the choices are refused.</summary>
public static class SettingsCommands
{
    /// <summary>{"type":"setting.set","key":"water","on":true} or {"type":"setting.set","key":"every","value":45}.</summary>
    public static SettingChange? ReadSet(JsonElement m)
    {
        var key = Str(m, "key");
        return key switch
        {
            "water" => Bool(m) is { } on ? new SettingChange(SettingKey.Water, On: on) : null,
            "every" => Choice(m, SettingChoices.Intervals) is { } every ? new SettingChange(SettingKey.WaterEvery, Number: every) : null,
            "calls" => Bool(m) is { } quiet ? new SettingChange(SettingKey.QuietDuringCalls, On: quiet) : null,
            "battery" => Choice(m, SettingChoices.BatteryAlerts) is { } percent ? new SettingChange(SettingKey.BatteryAlert, Number: percent) : null,
            "notionAuto" => Bool(m) is { } auto ? new SettingChange(SettingKey.NotionAuto, On: auto) : null,
            "character" => Str(m, "text") is { Length: > 0 and <= SettingChoices.MaxCharacterName } name ? new SettingChange(SettingKey.Character, Text: name) : null,
            "side" => Named<ScreenSide>(m) is { } side ? new SettingChange(SettingKey.ComeFrom, Number: side) : null,
            "stop" => Choice(m, SettingChoices.StopPercents) is { } stop ? new SettingChange(SettingKey.StopAt, Number: stop) : null,
            "size" => Named<CharacterSize>(m) is { } size ? new SettingChange(SettingKey.Size, Number: size) : null,
            "sound" => Switch(m, SettingKey.Sound),
            "voice" => Switch(m, SettingKey.VoiceAnswers),
            "wake" => Switch(m, SettingKey.WakeWord),
            "hideCapture" => Switch(m, SettingKey.HideFromScreenShare),
            "meetLead" => Choice(m, SettingChoices.MeetingLeads) is { } lead ? new SettingChange(SettingKey.MeetingLead, Number: lead) : null,
            "meetNudge" => Switch(m, SettingKey.MeetingNudge),
            "meetToast" => Switch(m, SettingKey.MeetingToast),
            "meetAgenda" => Switch(m, SettingKey.MeetingAgenda),
            "bubbles" => Named<AppTheme>(m) is { } theme ? new SettingChange(SettingKey.BubbleTheme, Number: theme) : null,
            "startup" => Switch(m, SettingKey.StartWithWindows),
            "vitals" => Switch(m, SettingKey.Vitals),
            "sideTab" => Switch(m, SettingKey.SideTab),
            _ => null,
        };
    }

    /// <summary>{"type":"setting.do","action":"pause"}: a button rather than a value.</summary>
    public static SettingChange? ReadDo(JsonElement m) => Str(m, "action") switch
    {
        "pause" => new SettingChange(SettingKey.Pause),
        "notionToken" => new SettingChange(SettingKey.NotionTokenFromClipboard),
        "notionForget" => new SettingChange(SettingKey.NotionForget),
        "charactersFolder" => new SettingChange(SettingKey.OpenCharactersFolder),
        "meetings" => new SettingChange(SettingKey.ShowMeetings),
        "meetingsAccount" => new SettingChange(SettingKey.MeetingsAccount),
        "bluetooth" => new SettingChange(SettingKey.ShowBluetooth),
        "settingsFolder" => new SettingChange(SettingKey.OpenSettingsFolder),
        _ => null,
    };

    private static SettingChange? Switch(JsonElement m, SettingKey key) => Bool(m) is { } on ? new SettingChange(key, On: on) : null;

    /// <summary>An enum value by its exact name ("Left", "Medium"); numbers and unknown names are refused.</summary>
    private static int? Named<T>(JsonElement m) where T : struct, Enum =>
        Str(m, "text") is { } text && Enum.GetNames<T>().Contains(text) ? Convert.ToInt32(Enum.Parse<T>(text)) : null;

    private static string? Str(JsonElement m, string name) =>
        m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool? Bool(JsonElement m) =>
        m.TryGetProperty("on", out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;

    private static int? Choice(JsonElement m, IReadOnlyList<int> choices) =>
        m.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) && choices.Contains(n) ? n : null;
}
