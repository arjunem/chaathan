namespace Chaathan.Core;

/// <summary>A rectangle on the desktop, in screen pixels.</summary>
public readonly record struct ScreenRect(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;
    public int Bottom => Top + Height;

    public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;

    /// <summary>The area both share, or an empty rectangle.</summary>
    public ScreenRect Intersect(ScreenRect o)
    {
        int l = Math.Max(Left, o.Left), t = Math.Max(Top, o.Top), r = Math.Min(Right, o.Right), b = Math.Min(Bottom, o.Bottom);
        return r > l && b > t ? new ScreenRect(l, t, r - l, b - t) : default;
    }
}

/// <summary>One monitor: all of it, and the part the taskbar leaves free.</summary>
public readonly record struct ScreenArea(ScreenRect Bounds, ScreenRect Work);

/// <summary>
/// Where the dashboard goes: full screen on a monitor, or floating. Pure arithmetic, so the rules
/// are tested without real monitors.
/// </summary>
public static class WindowGeometry
{
    public const int MinWidth = 640, MinHeight = 420;
    /// <summary>How much of a floating window must stay on a screen for it to be found again.</summary>
    private const int MinVisibleWidth = 160, MinVisibleHeight = 64;

    /// <summary>Monitors left to right, then top to bottom: the order "next screen" follows.</summary>
    public static IReadOnlyList<ScreenArea> Ordered(IEnumerable<ScreenArea> screens) =>
        screens.OrderBy(s => s.Bounds.Left).ThenBy(s => s.Bounds.Top).ToList();

    /// <summary>The monitor holding most of the rectangle, or the first one.</summary>
    public static int ScreenOf(IReadOnlyList<ScreenArea> screens, ScreenRect r)
    {
        var best = 0;
        long most = -1;
        for (var i = 0; i < screens.Count; i++)
        {
            var o = screens[i].Bounds.Intersect(r);
            var area = (long)o.Width * o.Height;
            if (area > most) (best, most) = (i, area);
        }
        return best;
    }

    /// <summary>The monitor under a point, or the first one.</summary>
    public static int ScreenAt(IReadOnlyList<ScreenArea> screens, int x, int y)
    {
        for (var i = 0; i < screens.Count; i++)
            if (screens[i].Bounds.Contains(x, y)) return i;
        return 0;
    }

    /// <summary>A floating window's first size: three quarters of the free area, centred.</summary>
    public static ScreenRect Centered(ScreenRect work)
    {
        var w = Math.Max(Math.Min(MinWidth, work.Width), work.Width * 3 / 4);
        var h = Math.Max(Math.Min(MinHeight, work.Height), work.Height * 3 / 4);
        return new ScreenRect(work.Left + (work.Width - w) / 2, work.Top + (work.Height - h) / 2, w, h);
    }

    /// <summary>
    /// The saved floating bounds if enough of them is still on some screen (monitors come and go),
    /// shrunk to fit it; otherwise a fresh window on <paramref name="fallback"/>.
    /// </summary>
    public static ScreenRect Restore(ScreenRect? saved, IReadOnlyList<ScreenArea> screens, ScreenArea fallback)
    {
        if (saved is { } r && screens.Count > 0)
        {
            var screen = screens[ScreenOf(screens, r)];
            var seen = screen.Work.Intersect(r);
            if (seen.Width >= MinVisibleWidth && seen.Height >= MinVisibleHeight) return Fit(r, screen.Work);
        }
        return Centered(fallback.Work);
    }

    /// <summary>The same window moved to another monitor, at the same place relative to its free area.</summary>
    public static ScreenRect MoveTo(ScreenRect r, ScreenRect fromWork, ScreenRect toWork)
    {
        double fx = fromWork.Width > r.Width ? (double)(r.Left - fromWork.Left) / (fromWork.Width - r.Width) : 0.5;
        double fy = fromWork.Height > r.Height ? (double)(r.Top - fromWork.Top) / (fromWork.Height - r.Height) : 0.5;
        var w = Math.Min(r.Width, toWork.Width);
        var h = Math.Min(r.Height, toWork.Height);
        var left = toWork.Left + (int)Math.Round(Math.Clamp(fx, 0, 1) * (toWork.Width - w));
        var top = toWork.Top + (int)Math.Round(Math.Clamp(fy, 0, 1) * (toWork.Height - h));
        return new ScreenRect(left, top, w, h);
    }

    /// <summary>
    /// Pulling the full-screen dashboard off by its top bar: a floating window of the given size,
    /// placed so the pointer keeps its place along the bar, near the bar's top.
    /// </summary>
    public static ScreenRect PullOut(ScreenRect full, ScreenRect floating, int pointerX, int pointerY, int barGrip = 24)
    {
        var share = full.Width > 0 ? Math.Clamp((double)(pointerX - full.Left) / full.Width, 0, 1) : 0.5;
        var left = pointerX - (int)Math.Round(share * floating.Width);
        var top = Math.Max(full.Top, pointerY - barGrip);
        return new ScreenRect(left, top, floating.Width, floating.Height);
    }

    /// <summary>Kept inside the area: shrunk if too big, then moved in.</summary>
    public static ScreenRect Fit(ScreenRect r, ScreenRect work)
    {
        var w = Math.Clamp(r.Width, Math.Min(MinWidth, work.Width), work.Width);
        var h = Math.Clamp(r.Height, Math.Min(MinHeight, work.Height), work.Height);
        var left = Math.Clamp(r.Left, work.Left, work.Right - w);
        var top = Math.Clamp(r.Top, work.Top, work.Bottom - h);
        return new ScreenRect(left, top, w, h);
    }
}
