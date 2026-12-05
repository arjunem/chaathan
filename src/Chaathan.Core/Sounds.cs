namespace Chaathan.Core;

/// <summary>The moments in an appearance that make a noise.</summary>
public enum SoundCue { Ask, Yes, Shazam, Skip }

/// <summary>
/// A character's own recordings, "&lt;Name&gt;.&lt;Cue&gt;.mp3" (or wav, m4a, wma) beside its
/// "&lt;Name&gt;.Character.xaml". A recording takes the place of the built-in effect for that moment.
/// </summary>
public static class CharacterRecordings
{
    public static readonly string[] Extensions = [".mp3", ".wav", ".m4a", ".wma"];

    /// <summary>The recording for a moment, or null when the character has none.</summary>
    public static string? Find(string characterFile, SoundCue cue)
    {
        var stem = CharacterVoice.StemOf(characterFile);
        return Extensions.Select(extension => $"{stem}.{cue}{extension}").FirstOrDefault(File.Exists);
    }
}

/// <summary>
/// The built-in effects, worked out sample by sample so there are no audio files to ship.
/// Each is returned as a complete 16-bit mono WAV file.
/// </summary>
public static class SoundEffects
{
    public const int SampleRate = 44100;

    /// <summary>Two water drops: "plip, plop".</summary>
    public static byte[] Drops()
    {
        var s = Silence(0.55);
        Tone(s, at: 0.00, length: 0.16, from: 620, to: 1500, volume: 0.45);
        Tone(s, at: 0.21, length: 0.24, from: 480, to: 1150, volume: 0.45);
        return Wav(s);
    }

    /// <summary>A happy little run up the scale.</summary>
    public static byte[] Cheer()
    {
        var s = Silence(0.7);
        double[] notes = [523.25, 659.25, 783.99, 1046.5];
        for (var i = 0; i < notes.Length; i++)
            Tone(s, at: i * 0.09, length: i == notes.Length - 1 ? 0.4 : 0.14, notes[i], notes[i] * 1.02,
                volume: 0.32, overtone: 0.3);
        return Wav(s);
    }

    /// <summary>"Shazam": a rising whoosh with sparkles on top.</summary>
    public static byte[] Shazam()
    {
        var s = Silence(0.9);
        Whoosh(s, at: 0, length: 0.55, volume: 0.5);
        Tone(s, at: 0.00, length: 0.45, from: 220, to: 1760, volume: 0.22, overtone: 0.4);
        double[] sparkles = [2093, 2637, 3136, 2349, 3520];
        for (var i = 0; i < sparkles.Length; i++)
            Tone(s, at: 0.2 + i * 0.1, length: 0.22, sparkles[i], sparkles[i], volume: 0.13);
        return Wav(s);
    }

    /// <summary>Falling "womp... womp" for a sad goodbye.</summary>
    public static byte[] Sad()
    {
        var s = Silence(1.35);
        Tone(s, at: 0.00, length: 0.45, from: 330, to: 294, volume: 0.35, overtone: 0.35, wobble: 0.015);
        Tone(s, at: 0.50, length: 0.80, from: 277, to: 196, volume: 0.35, overtone: 0.35, wobble: 0.03);
        return Wav(s);
    }

    /// <summary>Two foot stomps and a cross little "hmph".</summary>
    public static byte[] Huff()
    {
        var s = Silence(1.0);
        Tone(s, at: 0.00, length: 0.14, from: 150, to: 60, volume: 0.7);
        Tone(s, at: 0.26, length: 0.14, from: 150, to: 60, volume: 0.7);
        Tone(s, at: 0.55, length: 0.30, from: 520, to: 250, volume: 0.28, overtone: 0.5);
        Whoosh(s, at: 0.55, length: 0.3, volume: 0.18);
        return Wav(s);
    }

    private static double[] Silence(double seconds) => new double[(int)(seconds * SampleRate)];

    /// <summary>Adds a note that glides from one pitch to another and dies away.</summary>
    private static void Tone(double[] samples, double at, double length, double from, double to, double volume,
        double overtone = 0, double wobble = 0)
    {
        var start = (int)(at * SampleRate);
        var count = (int)(length * SampleRate);
        var phase = 0.0;
        for (var i = 0; i < count && start + i < samples.Length; i++)
        {
            var u = (double)i / count;
            var pitch = from * Math.Pow(to / from, u) * (1 + wobble * Math.Sin(2 * Math.PI * 7 * i / SampleRate));
            phase += 2 * Math.PI * pitch / SampleRate;
            var wave = (Math.Sin(phase) + overtone * Math.Sin(2 * phase)) / (1 + overtone);
            samples[start + i] += volume * Envelope(i, count) * wave;
        }
    }

    /// <summary>Adds a rush of air: noise that brightens as it goes.</summary>
    private static void Whoosh(double[] samples, double at, double length, double volume)
    {
        var noise = new Random(7); // the same sound every time
        var start = (int)(at * SampleRate);
        var count = (int)(length * SampleRate);
        var smoothed = 0.0;
        for (var i = 0; i < count && start + i < samples.Length; i++)
        {
            var u = (double)i / count;
            smoothed += (0.03 + 0.5 * u * u) * (noise.NextDouble() * 2 - 1 - smoothed);
            samples[start + i] += volume * Math.Sin(Math.PI * u) * smoothed;
        }
    }

    /// <summary>A quick fade in and a long fade out, so notes never click.</summary>
    private static double Envelope(int i, int count)
    {
        var attack = Math.Min(1, i / (0.008 * SampleRate));
        var u = (double)i / count;
        return attack * (1 - u) * (1 - u);
    }

    private static byte[] Wav(double[] samples)
    {
        var dataLength = samples.Length * 2;
        using var stream = new MemoryStream(44 + dataLength);
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + dataLength);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);             // format block size
        writer.Write((short)1);       // PCM
        writer.Write((short)1);       // mono
        writer.Write(SampleRate);
        writer.Write(SampleRate * 2); // bytes per second
        writer.Write((short)2);       // bytes per sample
        writer.Write((short)16);      // bits per sample
        writer.Write("data"u8);
        writer.Write(dataLength);
        foreach (var sample in samples)
            writer.Write((short)(Math.Clamp(sample, -1, 1) * short.MaxValue));
        writer.Flush();
        return stream.ToArray();
    }
}
