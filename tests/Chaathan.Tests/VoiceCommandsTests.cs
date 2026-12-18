using Chaathan.Core;
using Xunit;

namespace Chaathan.Tests;

public class VoiceCommandsTests
{
    [Theory]
    [InlineData("yes", ReminderOutcome.Done)]
    [InlineData("Yes, I will", ReminderOutcome.Done)]
    [InlineData("accept", ReminderOutcome.Done)]
    [InlineData("skip", ReminderOutcome.NextTime)]
    [InlineData("Remind me next time", ReminderOutcome.NextTime)]
    public void Water_question_understands_yes_and_skip(string said, ReminderOutcome expected)
    {
        var phrases = VoiceCommands.For(canSkip: true, canJoin: false);

        Assert.Equal(expected, phrases[VoiceCommands.Clean(said)]);
    }

    [Fact]
    public void Join_is_only_heard_when_the_meeting_has_a_link()
    {
        Assert.DoesNotContain("join", VoiceCommands.For(canSkip: true, canJoin: false).Keys);
        Assert.Equal(ReminderOutcome.Join, VoiceCommands.For(canSkip: true, canJoin: true)["join"]);
    }

    [Fact]
    public void An_info_bubble_only_takes_okay()
    {
        var phrases = VoiceCommands.For(canSkip: false, canJoin: false);

        Assert.Equal(ReminderOutcome.Done, phrases["okay"]);
        Assert.DoesNotContain("skip", phrases.Keys);
    }

    [Fact]
    public void A_characters_own_button_labels_can_be_said()
    {
        var phrases = VoiceCommands.For(canSkip: true, canJoin: false, ["Drank it!"], ["Ugh, later"]);

        Assert.Equal(ReminderOutcome.Done, phrases["drank it"]);
        Assert.Equal(ReminderOutcome.NextTime, phrases["ugh later"]);
    }

    [Fact]
    public void A_custom_label_never_changes_a_standard_meaning()
    {
        var phrases = VoiceCommands.For(canSkip: true, canJoin: false, skipWords: ["Yes", "Sheri"]);

        Assert.Equal(ReminderOutcome.Done, phrases["yes"]);
        Assert.Equal(ReminderOutcome.Done, phrases["sheri"]);
    }

    [Theory]
    [InlineData("sheri", ReminderOutcome.Done)]
    [InlineData("kudichu", ReminderOutcome.Done)]
    [InlineData("venda", ReminderOutcome.NextTime)]
    [InlineData("pinne mathi", ReminderOutcome.NextTime)]
    [InlineData("adutha thavana", ReminderOutcome.NextTime)]
    public void Malayalam_answers_are_understood(string said, ReminderOutcome expected) =>
        Assert.Equal(expected, VoiceCommands.For(canSkip: true, canJoin: false)[said]);

    [Fact]
    public void Standard_phrases_never_mean_two_things()
    {
        var all = VoiceCommands.YesPhrases.Concat(VoiceCommands.SkipPhrases).Concat(VoiceCommands.JoinPhrases)
            .Select(VoiceCommands.Clean).ToList();

        Assert.Equal(all.Count, all.Distinct().Count());
    }

    [Theory]
    [InlineData("  Yes,  I   WILL! ", "yes i will")]
    [InlineData("Snooze 2 min", "snooze 2 min")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Clean_keeps_only_words(string? text, string expected) =>
        Assert.Equal(expected, VoiceCommands.Clean(text));
}
