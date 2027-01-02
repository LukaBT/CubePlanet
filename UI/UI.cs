using Silk.NET.Vulkan;

namespace CubePlanet;

/// <summary>Minimal immediate-mode 2D layer: coloured quads, 5x7 bitmap text, block icons, plus the game's HUD / hotbar / palette / settings / compass.</summary>
public static partial class UI
{
    static Pipe pipe; static readonly List<float> vs = new();
    public static int W, H, S = 1; // screen size, integer UI scale

    // ---------- input state fed by the window ----------
    public static double mx, my, scroll; public static bool down, rdown, clicked, rclicked;
    /// <summary>The mouse turns the view this frame: its clicks are the world's (the one that opens a machine takes nothing out of it), and it points at nothing.</summary>
    public static void NoPointer() { clicked = rclicked = false; mx = my = -1e6; }
    public static bool settingsOpen, startScreen = true; public static string toast = ""; public static double toastT;
    public static string radiusStr = "1200", seedStr = "1337", planetStr = "earth", universeStr = "1"; public static int field;
    /// <summary>Radius the start screen offers for a new world (benches and tools use 1200 unless --radius is given).</summary>
    public const string NewWorldRadius = "300000";


    public static void Init()
    {
        pipe = Gpu.MakePipe("ui", Glsl.UI_VS, Glsl.UI_FS,
            new PipeCfg { layout = VL.UI, pass = RP.Final, depthTest = false, depthWrite = false, blend = BlendMode.Alpha });
        var px = new byte[GW * GN * GH];
        foreach (var kv in FONT)
        {
            int cell = kv.Key; if (cell >= GN) continue;
            for (int c = 0; c < 5; c++) for (int r = 0; r < 7; r++) if (((kv.Value[c] >> r) & 1) != 0) px[r * (GW * GN) + cell * GW + c] = 255;
        }
        Gpu.texFont = Gpu.MakeTexture(ImageType.Type2D, ImageViewType.Type2D, Format.R8Unorm, 1, GW * GN, GH, 1, 1, new[] { px }, Filter.Nearest, Filter.Nearest, SamplerMipmapMode.Nearest, SamplerAddressMode.ClampToEdge);
    }

    public static bool In(double x, double y, double w, double h) => mx >= x && mx < x + w && my >= y && my < y + h;

    public static void Begin(int w, int h) { W = w; H = h; S = Math.Max(1, (int)Math.Round(h / 600.0)); vs.Clear(); }
    public static void End()
    {
        if (vs.Count == 0) return;
        // drawn into the main render pass that Renderer.Render (or the start screen) opened
        Gpu.UboSet(60, W); Gpu.UboSet(61, H); Gpu.Bind(pipe); if (Dx.On) Dx.BindTiles();
        Gpu.DrawDynamic(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(vs), (uint)(vs.Count / 10));
    }

    // ---------- whole frame ----------
    public static string hud = "";
    public static bool underwater, underMethane;
    public static void Draw(double dt)
    {
        if (Loading.On) { DrawLoading(); return; }
        if (startScreen) { if (mapOpen) DrawMap(); else DrawStart(); return; }
        if (guideOpen) { DrawGuide(); DrawToast(dt, H - 16 * S); return; }
        if (structOpen) { DrawStructures(); if (structOpen) { DrawToast(dt, H - 16 * S, W * .75); return; } } // (beside the world: what will stand there is seen in it)
        if (mapOpen) { DrawMap(); DrawToast(dt, H - 34 * fs, gW / 2); return; }
        if (underwater) Rect(0, 0, W, H, !underMethane ? 31 / 255f : 70 / 255f, !underMethane ? 79 / 255f : 38 / 255f, !underMethane ? 168 / 255f : 14 / 255f, !underMethane ? .33f : .6f);
        if (Explosions.Flash > .01) Rect(0, 0, W, H, 1, .93f, .78f, (float)Explosions.Flash);
        if (settingsOpen) { DrawEsc(); return; } // (over the world, without what else stands on the screen)
        if (fcOpen) { DrawFlightComputer(); DrawToast(dt, H - 16 * S); return; } // (nothing shines through its pages)
        DrawNav(); DrawAir();
        // crosshair
        { double cx = W / 2.0, cy = H / 2.0, L = 8 * S; Rect(cx - L - 1, cy - 1.5, 2 * L + 2, 3, 0, 0, 0, .5f); Rect(cx - 1.5, cy - L - 1, 3, 2 * L + 2, 0, 0, 0, .5f); Rect(cx - L, cy - 1, 2 * L, 2, 1, 1, 1, 1); Rect(cx - 1, cy - L, 2, 2 * L, 1, 1, 1, 1); }
        DrawDigging();
        // the text at the top left: as wide as the compass leaves room for
        double hs = S > 1 ? S * .875 : S; int fit = Math.Max(24, (int)((W / 2.0 - 58 * Math.Min(4, W * .42 / 80) * S * .6 - 34) / (GW * hs))); var lines = hud.Split('\n').SelectMany(l => l.Length > fit ? Wrap(l, fit).Select((q, i) => i > 0 ? "  " + q : q) : new[] { l }.AsEnumerable()).Where(l => l.Length > 0).ToList();
        if (lines.Count > 0) { Rect(6, 6, lines.Max(l => l.Length) * GW * hs + 12, lines.Count * (GH + 1.5) * hs + 8, .02f, .035f, .055f, .45f); for (int i = 0; i < lines.Count; i++) Text(lines[i], 12, 10 + i * (GH + 1.5) * hs, hs); }
        double flight = DrawFlight(); DrawThrusters(); bool seat = Pilot.Seated && flight > 0 && screen == null; if (!seat && (GameMode.Hands() || Program.Bench > 0)) DrawHotbar(); // (in a seat its place is the flight display's; the free camera has no hands)
        DrawToast(dt, flight > 0 ? flight - 6 * S : H - 52 * S);
        DrawScreen();
        optOpen = false;
    }
    /// <summary>The note, over what stands at the bottom: in as many lines as it takes.</summary>
    static void DrawToast(double dt, double bottom, double middle = 0)
    {
        if (toastT > 0) toastT -= dt; if (toastT <= 0 || string.IsNullOrEmpty(toast)) return; double sc = toast.Length > 70 ? Ts : S; var ls = toast.Split('\n').SelectMany(l => Wrap(l, (int)(W * .6 / (GW * sc)))).ToList(); double lh1 = 10 * sc, w = ls.Max(l => TextW(l, sc)) + 14 * S, h = ls.Count * lh1 + 6 * S, y = bottom - h;
        if (middle <= 0) middle = W / 2.0; Rect(middle - w / 2, y, w, h, 0, 0, 0, .75f); for (int i = 0; i < ls.Count; i++) Say(ls[i], middle, y + 4 * S + i * lh1, cWhite, sc, 0);
    }
}
