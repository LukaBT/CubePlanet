using System.Runtime.InteropServices;

namespace CubePlanet;

/// <summary>
/// The small window that is there at once when the game is started, till its start screen is (README): the title, what is being done, a bar that moves. It has nothing of the game's: that is what is being loaded
/// (Windows' own drawing, a thread of its own, so it goes on moving whatever the rest does). Elsewhere than on Windows: nothing.
/// </summary>
public static class Splash
{
    static volatile string text = "STARTING"; static volatile bool on, close; static IntPtr hwnd; static WndProcD proc; static long t0; static double part, want = .08;
    const int W = 640, H = 300;
    /// <summary>What is being done now, and how far that is (0..1).</summary>
    public static void Say(string t, double to) { text = t; want = to; }
    public static void Start()
    {
        if (!OperatingSystem.IsWindows()) return; on = true; t0 = Environment.TickCount64; var th = new Thread(() => { try { Run(); } catch (Exception e) { if (Environment.GetEnvironmentVariable("CP_MENU") != null) Console.WriteLine("START WINDOW: " + e.Message); } on = false; }) { IsBackground = true, Name = "start window" }; th.Start();
    }
    public static void End() { close = true; if (on && hwnd != IntPtr.Zero) PostMessage(hwnd, 0x10, 0, 0); }
    /// <summary>The nine letters of the title, five dots wide and seven high.</summary>
    static readonly Dictionary<char, string[]> dots = new()
    {
        ['C'] = new[] { "01110", "10001", "10000", "10000", "10000", "10001", "01110" }, ['U'] = new[] { "10001", "10001", "10001", "10001", "10001", "10001", "01110" }, ['B'] = new[] { "11110", "10001", "10001", "11110", "10001", "10001", "11110" },
        ['E'] = new[] { "11111", "10000", "10000", "11110", "10000", "10000", "11111" }, ['P'] = new[] { "11110", "10001", "10001", "11110", "10000", "10000", "10000" }, ['L'] = new[] { "10000", "10000", "10000", "10000", "10000", "10000", "11111" },
        ['A'] = new[] { "01110", "10001", "10001", "11111", "10001", "10001", "10001" }, ['N'] = new[] { "10001", "11001", "10101", "10011", "10001", "10001", "10001" }, ['T'] = new[] { "11111", "00100", "00100", "00100", "00100", "00100", "00100" },
    };
    static void Run()
    {
        SetProcessDPIAware(); var inst = GetModuleHandle(null); proc = Proc; var wc = new WndClass { size = Marshal.SizeOf<WndClass>(), proc = Marshal.GetFunctionPointerForDelegate(proc), inst = inst, name = "CubePlanetStart", cursor = LoadCursor(IntPtr.Zero, 32650) }; if (RegisterClassEx(ref wc) == 0) throw new InvalidOperationException("no class: " + Marshal.GetLastPInvokeError()); if (close) return;
        hwnd = CreateWindowEx(0x80, "CubePlanetStart", "Cube Planet", 0x80000000, (GetSystemMetrics(0) - W) / 2, (GetSystemMetrics(1) - H) / 2, W, H, IntPtr.Zero, IntPtr.Zero, inst, IntPtr.Zero); if (hwnd == IntPtr.Zero) throw new InvalidOperationException("no window: " + Marshal.GetLastPInvokeError()); ShowWindow(hwnd, 5); SetTimer(hwnd, 1, 25, IntPtr.Zero);
        while (!close && GetMessage(out var m, IntPtr.Zero, 0, 0) > 0) { TranslateMessage(ref m); DispatchMessage(ref m); } DestroyWindow(hwnd); hwnd = IntPtr.Zero;
    }
    static IntPtr Proc(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        switch (msg) { case 0x113: InvalidateRect(h, IntPtr.Zero, false); return IntPtr.Zero; case 0x14: return 1; case 0x0F: Paint(h); return IntPtr.Zero; case 0x10: close = true; PostQuitMessage(0); return IntPtr.Zero; } return DefWindowProc(h, msg, w, l);
    }
    static void Fill(IntPtr dc, double x, double y, double w, double h, int rgb) { var r = new Rc { l = (int)x, t = (int)y, r = (int)(x + w), b = (int)(y + h) }; var br = CreateSolidBrush((rgb & 255) << 16 | rgb & 0xFF00 | rgb >> 16 & 255); FillRect(dc, ref r, br); DeleteObject(br); }
    static void Paint(IntPtr h)
    {
        var dc = BeginPaint(h, out var ps); var mem = CreateCompatibleDC(dc); var bmp = CreateCompatibleBitmap(dc, W, H); var was = SelectObject(mem, bmp); double t = (Environment.TickCount64 - t0) / 1000.0; Fill(mem, 0, 0, W, H, 0x070B16);
        var rnd = new Random(5); for (int i = 0; i < 90; i++) { int s = rnd.Next(5) == 0 ? 2 : 1, a = 60 + rnd.Next(150); Fill(mem, rnd.Next(W), rnd.Next(H), s, s, a << 16 | a << 8 | Math.Min(255, a + 20)); }
        const int d = 7; const string title = "CUBE PLANET"; int x0 = (W - (title.Length * 6 - 1) * d) / 2; for (int i = 0; i < title.Length; i++) if (dots.TryGetValue(title[i], out var g)) for (int r = 0; r < 7; r++) for (int c = 0; c < 5; c++) if (g[r][c] == '1') Fill(mem, x0 + (i * 6 + c) * d, 84 + r * d, d, d, 0xFFFFFF);
        part += (want - part) * .06; Fill(mem, 120, 190, 400, 6, 0x1C2433); Fill(mem, 120, 190, 400 * part, 6, 0x5CADFF); double sh = t % 1.4 / 1.4 * 480 - 40; double a0 = Math.Max(0, sh), b0 = Math.Min(400 * part, sh + 40); if (b0 > a0) Fill(mem, 120 + a0, 190, b0 - a0, 6, 0xA8D4FF); Fill(mem, 0, 0, W, 2, 0x2A5C90);
        var font = CreateFont(17, 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 1, "Consolas"); var fw = SelectObject(mem, font); SetBkMode(mem, 1); SetTextColor(mem, 0xCCB29E); var rc = new Rc { l = 0, t = 214, r = W, b = 244 }; DrawText(mem, text, -1, ref rc, 1); SelectObject(mem, fw); DeleteObject(font);
        BitBlt(dc, 0, 0, W, H, mem, 0, 0, 0xCC0020); SelectObject(mem, was); DeleteObject(bmp); DeleteDC(mem); EndPaint(h, ref ps);
    }
    delegate IntPtr WndProcD(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] struct Rc { public int l, t, r, b; }
    [StructLayout(LayoutKind.Sequential)] struct Msg { public IntPtr h; public uint m; public IntPtr w, l; public uint time; public int x, y; }
    [StructLayout(LayoutKind.Sequential)] struct PaintS { public IntPtr dc; public int erase; public Rc rc; public int a, b; public long r0, r1, r2, r3; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WndClass { public int size, style; public IntPtr proc; public int ca, cb; public IntPtr inst, icon, cursor, back; public string menu, name; public IntPtr small; }
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] static extern ushort RegisterClassEx(ref WndClass c);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWindowEx(uint ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetMessage(out Msg m, IntPtr h, uint a, uint b);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr DispatchMessage(ref Msg m);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int DrawText(IntPtr dc, string t, int n, ref Rc r, uint f);
    [DllImport("user32")] static extern bool TranslateMessage(ref Msg m); [DllImport("user32")] static extern void PostQuitMessage(int c); [DllImport("user32")] static extern bool DestroyWindow(IntPtr h); [DllImport("user32")] static extern bool ShowWindow(IntPtr h, int c);
    [DllImport("user32")] static extern IntPtr SetTimer(IntPtr h, IntPtr id, uint ms, IntPtr f); [DllImport("user32")] static extern bool InvalidateRect(IntPtr h, IntPtr r, bool e); [DllImport("user32")] static extern IntPtr BeginPaint(IntPtr h, out PaintS p); [DllImport("user32")] static extern bool EndPaint(IntPtr h, ref PaintS p);
    [DllImport("user32")] static extern int FillRect(IntPtr dc, ref Rc r, IntPtr b); [DllImport("user32")] static extern int GetSystemMetrics(int i); [DllImport("user32")] static extern bool SetProcessDPIAware(); [DllImport("user32")] static extern IntPtr LoadCursor(IntPtr i, IntPtr n);
    [DllImport("gdi32")] static extern IntPtr CreateSolidBrush(int c); [DllImport("gdi32")] static extern bool DeleteObject(IntPtr o); [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc); [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc); [DllImport("gdi32")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o); [DllImport("gdi32")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint op); [DllImport("gdi32")] static extern int SetBkMode(IntPtr dc, int m); [DllImport("gdi32")] static extern int SetTextColor(IntPtr dc, int c);
    [DllImport("gdi32", CharSet = CharSet.Unicode)] static extern IntPtr CreateFont(int h, int w, int e, int o, int wt, uint i, uint u, uint s, uint cs, uint op, uint cp, uint q, uint pf, string n);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
}
