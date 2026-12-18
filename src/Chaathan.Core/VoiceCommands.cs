namespace Chaathan.Core;

/// <summary>
/// The few things you can say to answer Chaathan instead of clicking. The recognizer listens
/// only for these phrases, so it never needs a dictation model or the internet.
/// </summary>
public static class VoiceCommands
{
    public static readonly string[] YesPhrases =
    [
        "yes", "yeah", "yep", "yes I will", "okay", "ok", "done", "accept", "sure", "will do",
        // Malayalam, spelt the way it sounds. The English recognizer guesses the pronunciation
        // from the spelling, so these are the spellings it hears best.
        "sheri", "sheri da","shari da", "athe", "kudichu", "kudikkam", "kudikkaam", "ippo kudikkam","kudichu da","shari shari","shari",
    ];

    public static readonly string[] SkipPhrases =
    [
        "no", "nope", "skip", "next time", "remind me next time", "later", "not now", "snooze",
        "venda", "illa", "pinne", "pinne mathi", "pinne varu", "adutha thavana", "ippo venda", "ippo illa","illeda",
    ];

    public static readonly string[] JoinPhrases =
        ["join", "join meeting", "join the meeting", "join cheyyam", "join cheyyu"];

    /// <summary>Open the dashboard while a bubble waits.</summary>
    public static readonly string[] DashboardPhrases = ["dashboard", "open dashboard", "show dashboard"];

    /// <summary>Open the dashboard at any time, when listening for it is turned on. Two words, so
    /// everyday talk doesn't open it.</summary>
    public static readonly string[] WakePhrases = ["chaathan dashboard", "open chaathan dashboard"];

    /// <summary>
    /// Every phrase that answers this bubble, and what it means. A character's own words count
    /// too (its button labels and its "yesWords" / "skipWords"), but never change a standard one.
    /// </summary>
    public static IReadOnlyDictionary<string, ReminderOutcome> For(bool canSkip, bool canJoin,
        IEnumerable<string?>? yesWords = null, IEnumerable<string?>? skipWords = null, bool canOpenDashboard = false)
    {
        var phrases = new Dictionary<string, ReminderOutcome>(StringComparer.OrdinalIgnoreCase);
        Add(YesPhrases, ReminderOutcome.Done);
        if (canSkip) Add(SkipPhrases, ReminderOutcome.NextTime);
        if (canJoin) Add(JoinPhrases, ReminderOutcome.Join);
        Add(yesWords ?? [], ReminderOutcome.Done);
        if (canSkip) Add(skipWords ?? [], ReminderOutcome.NextTime);
        if (canOpenDashboard) Add(DashboardPhrases, ReminderOutcome.Dashboard);
        return phrases;

        void Add(IEnumerable<string?> words, ReminderOutcome outcome)
        {
            foreach (var w in words)
                if (Clean(w) is { Length: > 0 } phrase)
                    phrases.TryAdd(phrase, outcome); // the first meaning wins
        }
    }

    /// <summary>A short line for the bubble saying what can be said, or null when nothing can.</summary>
    public static string Hint(bool canSkip, bool canJoin) =>
        (canSkip, canJoin) switch
        {
            (true, true) => "Say \"join\", \"sheri\" or \"pinne\"",
            (true, false) => "Say \"yes\" / \"sheri\" or \"next time\" / \"pinne\"",
            (false, true) => "Say \"join\" or \"sheri\"",
            _ => "Say \"okay\" or \"sheri\"",
        };

    /// <summary>Lower case, letters, digits and single spaces only: what a recognizer can match.</summary>
    public static string Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var chars = text.Select(c => char.IsLetterOrDigit(c) || c == '\'' ? char.ToLowerInvariant(c) : ' ');
        return string.Join(' ', new string([.. chars]).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
