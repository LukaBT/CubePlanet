namespace CubePlanet;

/// <summary>
/// How far the mouse has gone while it turns the view. A window's pointer and the view share one mouse: on closing a window the pointer is taken to the
/// middle and its way there, with what it still did in the window, arrives as movement too. None of that may turn the view: one looks where one looked before.
/// </summary>
public static class MouseLook
{
    /// <summary>So long after the view has taken the mouse (ms, and at least so many frames) what comes belongs to the pointer.</summary>
    const double SettleMs = 50; const int SettleFrames = 2;
    static double x, y, until = -1e9; static int frames;
    /// <summary>The view takes the mouse, which is at (ax, ay) now.</summary>
    public static void Take(double ax, double ay, double now) { x = ax; y = ay; until = now + SettleMs; frames = SettleFrames; }
    public static void Frame() { if (frames > 0) frames--; }
    /// <summary>The mouse is at (ax, ay): how far that turns the view.</summary>
    public static (double dx, double dy) To(double ax, double ay, double now)
    {
        var d = (ax - x, ay - y); x = ax; y = ay; return now < until || frames > 0 ? (0, 0) : d;
    }
}
