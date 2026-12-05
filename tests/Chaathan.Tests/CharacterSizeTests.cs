using Chaathan.Core;
using Xunit;

namespace Chaathan.Tests;

public class CharacterSizeTests
{
    [Fact]
    public void Sizes_grow_from_small_to_large_with_medium_as_standard()
    {
        Assert.Equal(CharacterSize.Medium, new AppSettings().Size);
        Assert.Equal(1.0, AppSettings.ScaleFor(CharacterSize.Medium));
        Assert.True(AppSettings.ScaleFor(CharacterSize.Small) < 1);
        Assert.True(AppSettings.ScaleFor(CharacterSize.Large) > 1);
    }

    [Theory]
    [InlineData(ScreenSide.Left)]
    [InlineData(ScreenSide.Right)]
    public void A_large_character_hides_further_beyond_the_edge(ScreenSide side)
    {
        var medium = StagePlan.For(0, 1920, side, 15);
        var large = StagePlan.For(0, 1920, side, 15, 1.4);

        Assert.Equal(medium.StandX, large.StandX);
        Assert.True(Math.Abs(large.HiddenX - large.StandX) > Math.Abs(medium.HiddenX - medium.StandX));
    }
}
