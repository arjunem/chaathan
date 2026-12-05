using Chaathan.Core;
using Xunit;

namespace Chaathan.Tests;

public class CharacterVoiceTests
{
    [Fact]
    public void Character_without_a_voice_file_uses_the_standard_lines()
    {
        var voice = CharacterVoice.LoadFor(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".Character.xaml"));

        Assert.Null(voice.Ask);
        Assert.Equal(SkipStyle.Sad, voice.SkipStyle);
    }

    [Fact]
    public void Voice_file_beside_the_character_is_read()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "Test.Voice.json"),
                """{ "ask": "Water?", "skipStyle": "Angry" }""");

            var voice = CharacterVoice.LoadFor(Path.Combine(folder, "Test.Character.xaml"));

            Assert.Equal("Water?", voice.Ask);
            Assert.Equal(SkipStyle.Angry, voice.SkipStyle);
            Assert.Null(voice.YesReply);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
