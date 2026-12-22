using System.Globalization;
using System.Speech.Recognition;
using System.Windows.Threading;
using Chaathan.Core;

namespace Chaathan.App;

/// <summary>
/// Listens on the default microphone for one of a few fixed answers ("yes", "next time",
/// "join"...) while the speech bubble waits. Uses the Windows desktop speech recognizer with a
/// small grammar: offline, nothing is recorded or sent anywhere, and it is off between bubbles.
/// When there is no recognizer or no microphone it quietly does nothing.
/// </summary>
public sealed class VoiceAnswers : IDisposable
{
    /// <summary>Below this the recognizer was guessing; a cough shouldn't say "yes".</summary>
    private const float MinConfidence = 0.5f;

    private readonly Dispatcher _dispatcher;
    private SpeechRecognitionEngine? _engine;
    private bool _unavailable;
    private bool _named; // the recognizer is logged once, not every time it is loaded
    private IReadOnlyDictionary<string, ReminderOutcome> _phrases = new Dictionary<string, ReminderOutcome>();
    private Action<ReminderOutcome>? _heard;

    public VoiceAnswers(Dispatcher dispatcher) => _dispatcher = dispatcher;

    public bool Enabled { get; set; } = true;

    /// <summary>Starts listening for these phrases; <paramref name="heard"/> runs on the UI
    /// thread for the first one recognised. Returns false when voice can't be used.</summary>
    public bool Start(IReadOnlyDictionary<string, ReminderOutcome> phrases, Action<ReminderOutcome> heard)
    {
        Stop();
        if (!Enabled || phrases.Count == 0 || EnsureEngine() is not { } engine) return false;
        try
        {
            engine.UnloadAllGrammars();
            var builder = new GrammarBuilder(new Choices([.. phrases.Keys])) { Culture = engine.RecognizerInfo.Culture };
            engine.LoadGrammar(new Grammar(builder) { Name = "answers" });
            // The default device can change between bubbles (a headset plugged in), so pick it each time.
            engine.SetInputToDefaultAudioDevice();
            _phrases = phrases;
            _heard = heard;
            engine.RecognizeAsync(RecognizeMode.Multiple);
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or FormatException)
        {
            // Usually no microphone. Try again next bubble; one may be plugged in by then.
            App.Log($"Voice answers: can't listen ({ex.Message}).");
            _heard = null;
            return false;
        }
    }

    /// <summary>Stops listening and unloads the recognizer: it holds tens of MB and the
    /// microphone, and bubbles are half an hour or more apart, so the next one loads it again.</summary>
    public void Stop()
    {
        _heard = null;
        if (_engine is not { } engine) return;
        _engine = null;
        engine.SpeechRecognized -= OnRecognized;
        try
        {
            engine.RecognizeAsyncCancel();
        }
        catch (InvalidOperationException)
        {
            // already stopped
        }
        engine.Dispose();
    }

    public void Dispose() => Stop();

    private SpeechRecognitionEngine? EnsureEngine()
    {
        if (_engine is not null || _unavailable) return _engine;
        try
        {
            var info = PickRecognizer();
            if (info is null)
            {
                _unavailable = true;
                App.Log("Voice answers: no Windows speech recognizer is installed.");
                return null;
            }
            _engine = new SpeechRecognitionEngine(info);
            _engine.SpeechRecognized += OnRecognized;
            if (!_named) App.Log($"Voice answers: using the {info.Culture.Name} recognizer.");
            _named = true;
            return _engine;
        }
        catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException
                                       or System.Runtime.InteropServices.COMException)
        {
            _unavailable = true;
            App.Log($"Voice answers: speech recognition isn't available ({ex.Message}).");
            return null;
        }
    }

    /// <summary>The recognizer for the Windows display language, else any English one, else any.</summary>
    internal static RecognizerInfo? PickRecognizer()
    {
        var installed = SpeechRecognitionEngine.InstalledRecognizers();
        var ui = CultureInfo.CurrentUICulture;
        return installed.FirstOrDefault(r => r.Culture.Equals(ui))
            ?? installed.FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == ui.TwoLetterISOLanguageName)
            ?? installed.FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == "en")
            ?? installed.FirstOrDefault();
    }

    /// <summary>Runs on the recognizer's thread.</summary>
    private void OnRecognized(object? sender, SpeechRecognizedEventArgs e)
    {
        if (e.Result.Confidence < MinConfidence) return;
        var text = e.Result.Text;
        _dispatcher.BeginInvoke(() =>
        {
            if (_heard is not { } heard || !_phrases.TryGetValue(VoiceCommands.Clean(text), out var outcome)) return;
            App.Log($"Voice answers: heard \"{text}\" ({e.Result.Confidence:0.00}).");
            if (outcome != ReminderOutcome.Dashboard) Stop(); // "dashboard" isn't an answer: keep listening
            heard(outcome);
        });
    }
}
