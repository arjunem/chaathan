using System.IO;
using System.Media;
using System.Windows.Media;
using Chaathan.Core;

namespace Chaathan.App;

/// <summary>
/// Makes the noise for each moment: the character's own recording when it has one, otherwise
/// a built-in effect. One sound at a time. A sound that won't play is logged and otherwise
/// ignored; it must never stop an appearance.
/// </summary>
internal sealed class CompanionSound
{
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(8);

    private string? _characterFile;
    private SkipStyle _skipStyle;
    private SoundPlayer? _effect;
    private MediaPlayer? _recording;
    private TaskCompletionSource? _finished;
    private bool _enabled = true;

    public bool Enabled
    {
        get => _enabled;
        set
        {
            _enabled = value;
            if (!value) Stop();
        }
    }

    public void UseCharacter(string? characterFile, SkipStyle skipStyle)
    {
        Stop();
        _characterFile = characterFile;
        _skipStyle = skipStyle;
    }

    /// <param name="ownWords">False for moments a recording wouldn't fit, e.g. a greeting.</param>
    /// <returns>Completes when a recording has finished; at once for the short effects.</returns>
    public Task PlayAsync(SoundCue cue, bool ownWords = true)
    {
        if (!Enabled) return Task.CompletedTask;
        var recording = ownWords && _characterFile is not null
            ? CharacterRecordings.Find(_characterFile, cue)
            : null;
        try
        {
            if (recording is not null) return PlayRecording(recording);
            PlayEffect(cue);
        }
        catch (Exception ex)
        {
            App.Log($"Could not play the {cue} sound: {ex.Message}");
        }
        return Task.CompletedTask;
    }

    public void Stop()
    {
        _effect?.Stop();
        _effect = null;
        _recording?.Close();
        _recording = null;
        _finished?.TrySetResult();
        _finished = null;
    }

    private Task PlayRecording(string path)
    {
        Stop();
        var finished = new TaskCompletionSource();
        var player = new MediaPlayer { Volume = 1 };
        player.MediaEnded += (_, _) => finished.TrySetResult();
        player.MediaFailed += (_, e) =>
        {
            App.Log($"Could not play '{path}': {e.ErrorException.Message}");
            finished.TrySetResult();
        };
        player.Open(new Uri(Path.GetFullPath(path)));
        player.Play();
        _recording = player;
        _finished = finished;
        return Task.WhenAny(finished.Task, Task.Delay(LongestWait));
    }

    private void PlayEffect(SoundCue cue)
    {
        var wav = cue switch
        {
            SoundCue.Ask => SoundEffects.Drops(),
            SoundCue.Yes => SoundEffects.Cheer(),
            SoundCue.Shazam => SoundEffects.Shazam(),
            _ => _skipStyle == SkipStyle.Angry ? SoundEffects.Huff() : SoundEffects.Sad(),
        };
        // A recording may still be talking; the flash's whoosh plays over it.
        if (cue != SoundCue.Shazam) Stop();
        _effect = new SoundPlayer(new MemoryStream(wav));
        _effect.Play(); // returns straight away
    }
}
