using System.Speech.Recognition;
using System.Windows.Threading;
using Chaathan.Core;

namespace Chaathan.App;

/// <summary>
/// Listens all the time for "Chaathan dashboard", only while the user has turned it on. Offline,
/// with a two-phrase grammar and a high confidence bar, so ordinary talk doesn't open it.
/// </summary>
internal sealed class DashboardListener : IDisposable
{
    private const float MinConfidence = 0.8f;

    private readonly Dispatcher _dispatcher;
    private readonly Action _heard;
    private SpeechRecognitionEngine? _engine;

    public DashboardListener(Dispatcher dispatcher, Action heard)
    {
        _dispatcher = dispatcher;
        _heard = heard;
    }

    public bool IsListening => _engine is not null;

    /// <summary>Opens the microphone; false when there is no recognizer or microphone.</summary>
    public bool Start()
    {
        if (_engine is not null) return true;
        try
        {
            if (VoiceAnswers.PickRecognizer() is not { } info)
            {
                App.Log("Dashboard voice: no Windows speech recognizer is installed.");
                return false;
            }
            var engine = new SpeechRecognitionEngine(info);
            engine.LoadGrammar(new Grammar(new GrammarBuilder(new Choices(VoiceCommands.WakePhrases)) { Culture = info.Culture }));
            engine.SetInputToDefaultAudioDevice();
            engine.SpeechRecognized += OnRecognized;
            engine.RecognizeAsync(RecognizeMode.Multiple);
            _engine = engine;
            App.Log("Dashboard voice: listening.");
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or PlatformNotSupportedException
                                       or System.Runtime.InteropServices.COMException)
        {
            App.Log($"Dashboard voice: can't listen ({ex.Message}).");
            Stop();
            return false;
        }
    }

    public void Stop()
    {
        if (_engine is not { } engine) return;
        _engine = null;
        engine.SpeechRecognized -= OnRecognized;
        try { engine.RecognizeAsyncCancel(); }
        catch (InvalidOperationException) { /* already stopped */ }
        engine.Dispose(); // lets go of the microphone
        App.Log("Dashboard voice: stopped.");
    }

    public void Dispose() => Stop();

    private void OnRecognized(object? sender, SpeechRecognizedEventArgs e)
    {
        if (e.Result.Confidence < MinConfidence) return;
        _dispatcher.BeginInvoke(() =>
        {
            App.Log($"Dashboard voice: heard \"{e.Result.Text}\" ({e.Result.Confidence:0.00}).");
            _heard();
        });
    }
}
