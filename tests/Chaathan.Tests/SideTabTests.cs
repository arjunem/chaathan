using System.Text.Json;
using Chaathan.Core;
using Xunit;

namespace Chaathan.Tests;

public sealed class SideTabTests
{
    // A free area 1040 high starting at 0, and a 68-high tab: 972 of room.
    private const double WorkTop = 0, WorkHeight = 1040, TabHeight = 68;

    [Fact]
    public void A_new_tab_sits_a_little_above_the_middle()
    {
        Assert.Equal(SideTab.DefaultPosition * 972, SideTab.TopFor(null, WorkTop, WorkHeight, TabHeight), 3);
    }

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(1.0, 972.0)]
    [InlineData(-3.0, 0.0)]   // a hand-edited file: kept on the screen
    [InlineData(7.0, 972.0)]
    public void The_tab_stays_inside_the_free_area(double position, double top)
    {
        Assert.Equal(top, SideTab.TopFor(position, WorkTop, WorkHeight, TabHeight), 3);
    }

    [Fact]
    public void A_broken_position_falls_back_to_the_usual_place()
    {
        Assert.Equal(SideTab.TopFor(null, WorkTop, WorkHeight, TabHeight), SideTab.TopFor(double.NaN, WorkTop, WorkHeight, TabHeight));
    }

    [Fact]
    public void The_place_follows_the_taskbar_and_a_second_screen_size()
    {
        // Saved half way down; the free area is then smaller and starts lower (taskbar at the top).
        var top = SideTab.TopFor(0.5, 48, 720, TabHeight);
        Assert.Equal(48 + 0.5 * (720 - 68), top, 3);
    }

    [Fact]
    public void A_dragged_tab_saves_how_far_down_it_is()
    {
        Assert.Equal(0.25, SideTab.PositionOf(243, WorkTop, WorkHeight, TabHeight), 3);
        Assert.Equal(1.0, SideTab.PositionOf(5000, WorkTop, WorkHeight, TabHeight), 3);
        Assert.Equal(SideTab.DefaultPosition, SideTab.PositionOf(10, 0, 40, TabHeight)); // no room at all
    }

    [Fact]
    public void Saving_and_placing_agree()
    {
        var position = SideTab.PositionOf(400, 30, 900, TabHeight);
        Assert.Equal(400, SideTab.TopFor(position, 30, 900, TabHeight), 3);
    }

    [Theory]
    [InlineData(2, true)]   // a full-screen app
    [InlineData(3, true)]   // a full-screen game
    [InlineData(4, true)]   // a presentation
    [InlineData(5, false)]  // the desktop as usual
    [InlineData(6, false)]  // quiet hours: nothing is in front
    [InlineData(1, false)]
    public void It_knows_when_something_is_full_screen(int state, bool fullScreen)
    {
        Assert.Equal(fullScreen, SideTab.IsFullScreen(state));
    }

    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, false)]
    [InlineData(false, false, false, false)]
    public void It_keeps_out_of_the_way(bool enabled, bool fullScreen, bool onCall, bool shown)
    {
        Assert.Equal(shown, SideTab.ShouldShow(enabled, fullScreen, onCall));
    }

    [Fact]
    public void It_is_on_unless_turned_off_and_saves_its_place()
    {
        var settings = new AppSettings();
        Assert.True(settings.ShowSideTab);
        Assert.Null(settings.SideTabPosition);

        settings.SideTabPosition = 0.7;
        var back = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;
        Assert.Equal(0.7, back.SideTabPosition);

        // A settings file from before the tab: it comes on.
        Assert.True(JsonSerializer.Deserialize<AppSettings>("{}")!.ShowSideTab);
    }

    [Fact]
    public void The_settings_page_sees_the_switch()
    {
        var view = new AppSettingsView("Light", ["Light"], false, false, "", null, SideTab: true);
        var json = JsonSerializer.Serialize(view, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Contains("\"sideTab\":true", json);
    }
}
