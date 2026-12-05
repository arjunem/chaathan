using System.IO;
using System.Windows;
using System.Windows.Markup;
using Chaathan.Core;

namespace Chaathan.App;

public sealed record CharacterInfo(string Name, string FilePath);

/// <summary>
/// Characters are loose XAML files named "&lt;Name&gt;.Character.xaml". They are looked up in
/// the app's own Characters folder and in %AppData%\Chaathan\Characters (yours win on a clash).
/// </summary>
public static class CharacterLibrary
{
    public const string Suffix = ".Character.xaml";
    public const string FallbackName = AppSettings.DefaultCharacter;

    public static string BuiltInFolder => Path.Combine(AppContext.BaseDirectory, "Characters");
    public static string UserFolder => Path.Combine(SettingsStore.DefaultFolder, "Characters");

    public static IReadOnlyList<CharacterInfo> Discover()
    {
        var found = new Dictionary<string, CharacterInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in new[] { BuiltInFolder, UserFolder })
        {
            if (!Directory.Exists(folder))
                continue;
            foreach (var file in Directory.EnumerateFiles(folder, "*" + Suffix))
            {
                var name = Path.GetFileName(file)[..^Suffix.Length];
                found[name] = new CharacterInfo(name, file);
            }
        }
        return found.Values.OrderBy(c => c.Name).ToList();
    }

    public static CharacterInfo? Find(string name) =>
        Discover().FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Parses a character file. The root must be a visual element such as a Canvas.</summary>
    public static FrameworkElement Load(CharacterInfo info)
    {
        using var stream = File.OpenRead(info.FilePath);
        var context = new ParserContext { BaseUri = new Uri(info.FilePath) };
        var root = XamlReader.Load(stream, context);
        return root as FrameworkElement
               ?? throw new InvalidDataException(
                   $"{Path.GetFileName(info.FilePath)} must have a Canvas, Grid or Viewbox at the top, not {root.GetType().Name}.");
    }
}
