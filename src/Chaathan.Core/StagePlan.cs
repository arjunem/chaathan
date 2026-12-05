namespace Chaathan.Core;

/// <summary>
/// Where Chaathan's window goes on one screen. The window never reaches past the screen's
/// edges, so nothing spills onto a neighbouring monitor; he slides in and out inside it.
/// All values are in the same units as the arguments (DIPs).
/// </summary>
/// <param name="WindowLeft">Left edge of the window on the desktop.</param>
/// <param name="WindowWidth">Width of the window.</param>
/// <param name="StandX">Offset of his column inside the window when he is standing.</param>
/// <param name="HiddenX">Offset that puts him just out of sight behind the screen edge.</param>
public readonly record struct StagePlan(double WindowLeft, double WindowWidth, double StandX, double HiddenX)
{
    /// <summary>Width of the column holding the speech bubble and the character.</summary>
    public const double ColumnWidth = 300;

    /// <summary>Half the widest the character is drawn, with a little to spare.</summary>
    private const double CharacterHalf = 80;

    /// <summary>Flush against the edge, for peeking round it.</summary>
    public static StagePlan AtEdge(double areaLeft, double areaWidth, ScreenSide side, double scale = 1) =>
        At(areaLeft, areaWidth, side, ColumnWidth / 2, scale);

    /// <param name="stopPercent">How far from the edge he stops, as a percentage of the
    /// screen width (kept within 10-20). On narrow screens he stops a little further in
    /// if the bubble would not fit otherwise.</param>
    public static StagePlan For(double areaLeft, double areaWidth, ScreenSide side, int stopPercent, double scale = 1)
    {
        var percent = Math.Clamp(stopPercent, AppSettings.MinStopPercent, AppSettings.MaxStopPercent);
        var centre = Math.Max(areaWidth * percent / 100, ColumnWidth / 2);
        return At(areaLeft, areaWidth, side, centre, scale);
    }

    /// <param name="centre">Distance from the edge to the middle of the standing column.</param>
    private static StagePlan At(double areaLeft, double areaWidth, ScreenSide side, double centre, double scale)
    {
        var half = ColumnWidth / 2;
        var width = centre + half;
        var hiddenCentre = -CharacterHalf * Math.Max(1, scale); // a bigger character hides further out // distance from the edge, negative = beyond it

        return side == ScreenSide.Left
            ? new StagePlan(areaLeft, width, centre - half, hiddenCentre - half)
            : new StagePlan(areaLeft + areaWidth - width, width, 0, width - hiddenCentre - half);
    }
}
