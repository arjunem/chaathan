using Chaathan.Core;
using Xunit;

namespace Chaathan.Tests;

public sealed class SoundTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("chaathan-sound").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Sound_is_on_unless_turned_off() => Assert.True(new AppSettings().Sound);

    [Fact]
    public void Finds_the_recording_for_a_moment_beside_the_character()
    {
        var character = Path.Combine(_folder, "Ammu.Character.xaml");
        var recording = Path.Combine(_folder, "Ammu.Yes.m4a");
        File.WriteAllBytes(recording, []);

        Assert.Equal(recording, CharacterRecordings.Find(character, SoundCue.Yes));
        Assert.Null(CharacterRecordings.Find(character, SoundCue.Skip));
    }

    [Fact]
    public void Built_in_effects_are_audible_wav_files()
    {
        foreach (var wav in new[]
                 {
                     SoundEffects.Drops(), SoundEffects.Cheer(), SoundEffects.Shazam(),
                     SoundEffects.Sad(), SoundEffects.Huff(),
                 })
        {
            Assert.Equal("RIFF"u8.ToArray(), wav[..4]);
            Assert.Equal(wav.Length - 8, BitConverter.ToInt32(wav, 4));
            var loudest = Enumerable.Range(0, (wav.Length - 44) / 2)
                .Max(i => Math.Abs((int)BitConverter.ToInt16(wav, 44 + 2 * i)));
            Assert.InRange(loudest, 3000, short.MaxValue - 1); // heard, and not clipped
        }
    }
}
