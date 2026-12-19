using System.Text.Json;
using System.Text.Json.Serialization;

namespace Chaathan.Core;

/// <summary>Loads and saves <see cref="AppSettings"/> as readable JSON.</summary>
public sealed class SettingsStore(string folder)
{
    public static string DefaultFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Chaathan");

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public string Folder { get; } = folder;
    public string FilePath => Path.Combine(Folder, "settings.json");

    /// <summary>Returns saved settings, or defaults if the file is missing or broken.
    /// A broken file is kept as settings.broken.json so nothing is lost.</summary>
    public AppSettings Load()
    {
        if (!File.Exists(FilePath))
            return new AppSettings();

        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions)
                           ?? new AppSettings();
            settings.EnsureWater();
            settings.Meetings ??= new MeetingSettings(); // "Meetings": null in a hand-edited file
            settings.Dashboard ??= new DashboardSettings();
            settings.Notion ??= new NotionSettings();
            settings.Dashboard.Widgets = WidgetLayout.Normalize(settings.Dashboard.Widgets);
            settings.Dashboard.Hotkey ??= DashboardSettings.DefaultHotkey;
            settings.Dashboard.Theme ??= "glass";
            settings.Dashboard.Window ??= new DashboardWindowPlace();
            settings.DeviceId ??= "";
            return settings;
        }
        catch (JsonException)
        {
            File.Copy(FilePath, Path.Combine(Folder, "settings.broken.json"), overwrite: true);
            return new AppSettings();
        }
    }

    /// <summary>Writes to a temp file first so a crash never leaves half a file.</summary>
    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Folder);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(temp, FilePath, overwrite: true);
    }
}
