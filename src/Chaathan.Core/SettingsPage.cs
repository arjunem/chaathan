using System.Text.Json;

namespace Chaathan.Core;

/// <summary>The choices the tray menu and the dashboard's Settings page both offer.</summary>
public static class SettingChoices
{
    /// <summary>Minutes between water reminders.</summary>
    public static readonly IReadOnlyList<int> Intervals = [30, 45, 60, 90];

    /// <summary>The battery alert's threshold in percent; 0 is off.</summary>
    public static readonly IReadOnlyList<int> BatteryAlerts = [0, 10, 15, 20, 30, 50];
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
}

public sealed record SettingChange(SettingKey Key, bool On = false, int Number = 0);

/// <summary>The Reminders group of the Settings page.</summary>
/// <param name="Status">"Next: Water at 14:55", "Paused until 15:30" or "On a call (Teams): I'll wait", as the tray says it.</param>
public sealed record RemindersSettingsView(bool Water, int Every, IReadOnlyList<int> Intervals, bool Paused, string Status,
    bool QuietDuringCalls, int BatteryAlert, IReadOnlyList<int> BatteryAlerts);

/// <summary>What the Settings page shows. Secrets, such as the Notion token, are never in it.</summary>
public sealed record SettingsView(RemindersSettingsView Reminders);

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
            _ => null,
        };
    }

    /// <summary>{"type":"setting.do","action":"pause"}: a button rather than a value.</summary>
    public static SettingChange? ReadDo(JsonElement m) => Str(m, "action") switch
    {
        "pause" => new SettingChange(SettingKey.Pause),
        "notionToken" => new SettingChange(SettingKey.NotionTokenFromClipboard),
        "notionForget" => new SettingChange(SettingKey.NotionForget),
        _ => null,
    };

    private static string? Str(JsonElement m, string name) =>
        m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool? Bool(JsonElement m) =>
        m.TryGetProperty("on", out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;

    private static int? Choice(JsonElement m, IReadOnlyList<int> choices) =>
        m.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) && choices.Contains(n) ? n : null;
}
