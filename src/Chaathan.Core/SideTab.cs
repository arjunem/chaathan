namespace Chaathan.Core;

/// <summary>
/// The side tab's rules: where on the right edge it sits, and when it keeps out of the way.
/// Pure arithmetic, so it is tested without a screen.
/// </summary>
public static class SideTab
{
    /// <summary>Where a new tab sits: this far down the free area (0 top, 1 bottom).</summary>
    public const double DefaultPosition = 0.4;

    /// <summary>The tab's top for a position down the free area, kept wholly inside it.</summary>
    public static double TopFor(double? position, double workTop, double workHeight, double tabHeight)
    {
        var room = Math.Max(0, workHeight - tabHeight);
        var p = position is { } v && double.IsFinite(v) ? Math.Clamp(v, 0, 1) : DefaultPosition;
        return workTop + p * room;
    }

    /// <summary>The position to save for a tab dragged to this top.</summary>
    public static double PositionOf(double top, double workTop, double workHeight, double tabHeight)
    {
        var room = workHeight - tabHeight;
        return room <= 0 ? DefaultPosition : Math.Clamp((top - workTop) / room, 0, 1);
    }

    /// <summary>
    /// Full screen in front, by Windows' "user notification state" (SHQueryUserNotificationState):
    /// 2 a full-screen app, 3 a full-screen game (Direct3D), 4 a presentation.
    /// </summary>
    public static bool IsFullScreen(int notificationState) => notificationState is 2 or 3 or 4;

    /// <summary>It hides while something is full screen and while you are on a call.</summary>
    public static bool ShouldShow(bool enabled, bool fullScreen, bool onCall) => enabled && !fullScreen && !onCall;
}
