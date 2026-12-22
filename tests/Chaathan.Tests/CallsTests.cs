using Chaathan.Core;
using Xunit;

namespace Chaathan.Tests;

public class CallsTests
{
    [Theory]
    [InlineData("ms-teams", "Teams")]
    [InlineData("Teams", "Teams")]
    [InlineData("chrome", "a browser call")]
    [InlineData("MSEDGE.EXE", "a browser call")]
    [InlineData("Zoom", "Zoom")]
    public void A_call_app_on_the_microphone_is_a_call(string process, string app)
    {
        Assert.Equal(app, Calls.Find([process]));
    }

    [Fact]
    public void Other_apps_on_the_microphone_are_not_a_call()
    {
        Assert.Null(Calls.Find(["SoundRecorder", "NVIDIA Broadcast"]));
        Assert.Null(Calls.Find([]));
    }

    [Fact]
    public void A_call_app_is_found_among_others()
    {
        Assert.Equal("Teams", Calls.Find(["SoundRecorder", "ms-teams"]));
    }
}
