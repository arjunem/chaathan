using System.Text.Json;
using System.Text.Json.Serialization;

namespace Chaathan.Core;

/// <summary>How a character takes "no": sadly (the default) or in a cute huff.</summary>
public enum SkipStyle { Sad, Angry }

/// <summary>
/// A character's own words, read from "&lt;Name&gt;.Voice.json" beside its "&lt;Name&gt;.Character.xaml".
/// Anything left out keeps the standard line.
/// </summary>
public sealed class CharacterVoice
{
    /// <summary>The question asked for a water reminder.</summary>
    public string? Ask { get; set; }
    public string? YesButton { get; set; }
    public string? YesReply { get; set; }
    public string? SkipButton { get; set; }
    /// <summary>Said after "skip", and when nobody answers.</summary>
    public string? SkipReply { get; set; }
    public SkipStyle SkipStyle { get; set; } = SkipStyle.Sad;
    /// <summary>Extra things you can say for "yes" and for "skip", in any language, spelt the
    /// way they sound (e.g. "kudichu", "pinne").</summary>
    public List<string> YesWords { get; set; } = [];
    public List<string> SkipWords { get; set; } = [];

    private const string CharacterSuffix = ".Character.xaml";
    public const string Suffix = ".Voice.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>A character file's path without ".Character.xaml", for the files that go with it.</summary>
    public static string StemOf(string characterFile) =>
        characterFile.EndsWith(CharacterSuffix, StringComparison.OrdinalIgnoreCase)
            ? characterFile[..^CharacterSuffix.Length]
            : characterFile;

    /// <summary>The voice for a character file; the standard one if it has no voice file.
    /// Throws <see cref="JsonException"/> when the file can't be understood.</summary>
    public static CharacterVoice LoadFor(string characterFile)
    {
        var path = StemOf(characterFile) + Suffix;
        return File.Exists(path)
            ? JsonSerializer.Deserialize<CharacterVoice>(File.ReadAllText(path), Options) ?? new()
            : new();
    }
}
