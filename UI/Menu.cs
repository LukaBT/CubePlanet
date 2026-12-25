using System.Globalization;

namespace CubePlanet;

/// <summary>
/// The start screen (README): one question a page. The first: go on, another world, a new one, the settings, the keys. The worlds: all of them, by when they were played, looked through by name, given another name, deleted
/// (and brought back). A new world: where it begins, in words, and what that place is like. Behind it all the planet it is about, turning among the stars; the loading screen has the same (<see cref="Loading"/>).
/// </summary>
public static partial class UI
{
    public enum Page { Home, Worlds, New, Keys }
    public static Page MenuPage; static string mnSay = ""; static long mnSayTill;
    /// <summary>What went wrong, or was done, over the bottom of the page.</summary>
    public static void MenuSay(string t, double secs = 9) { mnSay = t; mnSayTill = Environment.TickCount64 + (long)(secs * 1000); }
    public static void ToMenu() { startScreen = true; MenuPage = Page.Home; mnConfirm = null; mnRename = null; mnFind = ""; mnSel = null; }

    // ---------- its measures: laid out for 1280 x 720, a font of whole pixels ----------
    static int mF = 2, mSmall = 1; static double mk = 1, mox, moy;
    static double X(double x) => mox + x * mk; static double Y(double y) => moy + y * mk;
    static void MenuScale() { mF = Math.Max(1, (int)Math.Floor(Math.Min(H / 330.0, W / 610.0))); mk = mF / 2.0; mSmall = mF <= 2 ? mF : (int)Math.Ceiling(mF * .6); /* (the window it starts in is small: no smaller print there) */ mox = (W - 1280 * mk) / 2; moy = (H - 720 * mk) / 2; }
    static void MText(string t, double x, double y, Col c, int size = 0, int align = -1, double most = 1e9)
    {   // size: 0 the text, -1 small print, 1 a heading, 2 the title; most: cut to so wide (in the page's measure)
        int f = size switch { -1 => mSmall, 1 => mF + Math.Max(1, mF / 2), 2 => mF * 4, _ => mF }; int n = (int)(most * mk / (GW * f)); if (t.Length > n && n > 1) t = t[..Math.Max(1, n - 2)] + ".."; double w = TextW(t, f); Text(t, X(x) - (align < 0 ? 0 : align == 0 ? w / 2 : w), Y(y), f, c.R, c.G, c.B);
    }
    static double MWide(string t, int size = 0) => TextW(t, size switch { -1 => mSmall, 1 => mF + Math.Max(1, mF / 2), 2 => mF * 4, _ => mF }) / mk;
    static bool MIn(double x, double y, double w, double h) => In(X(x), Y(y), w * mk, h * mk);
    static void MRect(double x, double y, double w, double h, float r, float g, float b, float a) => Rect(X(x), Y(y), w * mk, h * mk, r, g, b, a);
    static readonly Col mnBlue = new(.36f, .68f, 1), mnGrey = new(.62f, .7f, .8f), mnGold = new(1, .84f, .42f), mnGreen = new(.5f, .95f, .6f), mnRed = new(1, .5f, .45f);
    /// <summary>A button: its name, what it does under it (or nothing), lit under the mouse. main: the one that is meant. on: chosen.</summary>
    static bool MBig(string t, string sub, double x, double y, double w, double h, bool main = false, bool on = false, Col? col = null)
    {
        bool hov = mnConfirm == null && MIn(x, y, w, h) || mnConfirm != null && mnAsking && MIn(x, y, w, h); if (FcPress != null && FcPress == t && (mnConfirm == null || mnAsking)) { FcPress = null; hov = clicked = true; }
        if (main || on) MRect(x, y, w, h, .13f, .36f + (hov ? .1f : 0), .58f + (hov ? .12f : 0), .95f); else MRect(x, y, w, h, .1f, .15f, .24f, hov ? .98f : .78f); var c = col ?? mnBlue; MRect(x, y, 4, h, c.R, c.G, c.B, hov || main || on ? 1 : .55f);
        double tall = GH * mF / mk, th = tall + (sub != null ? GH * mSmall / mk + 9 : 0), ty = y + (h - th) / 2; MText(t, x + 16, ty, hov || main || on ? cWhite : new Col(.88f, .92f, .97f), 0, -1, w - 24); if (sub != null) MText(sub, x + 16, ty + tall + 9, main || on ? new Col(.85f, .93f, 1) : mnGrey, -1, -1, w - 24);
        if (!hov || !clicked) return false; clicked = false; return true;
    }
    static bool MSmall(string t, double x, double y, double w, double h, Col c, bool on = false)
    {
        bool hov = (mnConfirm == null || mnAsking) && MIn(x, y, w, h); if (FcPress != null && FcPress == t && (mnConfirm == null || mnAsking)) { FcPress = null; hov = clicked = true; }
        if (on) MRect(x, y, w, h, .13f, .36f, .58f, .95f); else MRect(x, y, w, h, .12f + c.R * .1f, .16f + c.G * .08f, .22f + c.B * .1f, hov ? 1 : .8f); MText(t, x + w / 2, y + (h - GH * mF / mk) / 2 + 1, on || hov ? cWhite : c, 0, 0, w - 6); if (!hov || !clicked) return false; clicked = false; return true;
    }
    /// <summary>A line one types in.</summary>
    static void MField(string label, string val, string empty, bool on, double x, double y, double w, Action pick)
    {
        if (label != null) MText(label, x, y - 20, mnGrey, -1); bool hov = mnConfirm == null && MIn(x, y, w, 34); MRect(x, y, w, 34, .04f, .07f, .12f, .95f); MRect(x, y + 32, w, 2, mnBlue.R, mnBlue.G, mnBlue.B, on ? 1 : hov ? .6f : .25f);
        bool blink = on && Environment.TickCount64 / 500 % 2 == 0; string t = val.Length > 0 ? val : empty; int fit = (int)((w - 26) * mk / (GW * mF)); if (t.Length > fit) t = t[^fit..]; if (blink) MRect(x + 10 + (val.Length > 0 ? MWide(t) : 0), y + 8, 2, 18, 1, 1, 1, .9f); MText(t, x + 14, y + 10, val.Length > 0 ? cWhite : new Col(.45f, .52f, .62f)); if (hov && clicked) { clicked = false; pick(); }
    }

    // ---------- behind it: the stars, and the planet it is about ----------
    static (float x, float y, float s, float a, float t)[] mnStars; static PlanetDef mnShown, mnFor; static double mnFade, mnSpin; static long mnLast;
    /// <summary>The dark, its stars, and the planet d with its middle at (cx, cy), rad to its edge (the page's measure).</summary>
    static void DrawSpace(PlanetDef d, double cx, double cy, double rad)
    {
        long now = Environment.TickCount64; double dt = mnLast == 0 ? .016 : Math.Min(.1, (now - mnLast) / 1000.0); mnLast = now; mnSpin += dt * .06; MenuScale();
        for (int i = 0; i < 12; i++) { float q = i / 11f; Rect(0, H * i / 12.0, W, H / 12.0 + 1, .018f + .02f * q, .026f + .035f * q, .055f + .06f * q, 1); }
        if (mnStars == null) { var r = new Random(7); mnStars = new (float, float, float, float, float)[260]; for (int i = 0; i < mnStars.Length; i++) { double b = Math.Pow(r.NextDouble(), 3); mnStars[i] = ((float)r.NextDouble(), (float)r.NextDouble(), b > .55 ? 2 : 1, (float)(.25 + .75 * b), (float)(r.NextDouble() * 6.3)); } }
        foreach (var (x, y, s, a, t) in mnStars) { double tw = .8 + .2 * Math.Sin(now / 900.0 + t * 5), z = Math.Max(1, Math.Round(s * mk)); Rect(Math.Round(x * W), Math.Round(y * H), z, z, .85f, .9f, 1, (float)(a * tw)); }
        if (mnFor != d) { mnFor = d; mnFade = 0; } mnFade = Math.Min(1, mnFade + dt * 2.2); if (d == null) return; mnShown = d; MGlobe(d, X(cx), Y(cy), rad * mk * (.94 + .06 * mnFade), mnSpin, mnFade);
    }
    /// <summary>A planet's or a star's ball: its picture (SkyMaps: drawn by another run of the game when it is a new one: its plain colour till then) on it, turned by spin (rad), the sun from the upper left.</summary>
    static void MGlobe(PlanetDef d, double cx, double cy, double rad, double spin, double fade)
    {
        var px = d.Kind == PlanetKind.Star ? null : SkyMaps.Want(d); V3 plain = d.Kind == PlanetKind.Star ? new V3(1, .86, .5) : Orrery.Plain(d), light = M.Nrm(new V3(-.62, .5, .62)); double tilt = Math.Min(.6, Math.Abs(d.Tilt) * Math.PI / 180); V3 ay = new(Math.Sin(tilt), Math.Cos(tilt), 0), ax0 = new(Math.Cos(tilt), -Math.Sin(tilt), 0), az0 = new(0, 0, 1), ax = ax0 * Math.Cos(spin) - az0 * Math.Sin(spin), az = ax0 * Math.Sin(spin) + az0 * Math.Cos(spin);
        if (d.Bar > .02 && d.Kind != PlanetKind.Star) for (int i = 4; i >= 1; i--) MapDisc(cx, cy, rad * (1 + i * .014), .42f, .66f, 1, (float)(.085 * fade));
        const int N = 84; int n = N + 1; var vx = new (float x, float y, float r, float g, float b)[n * n];
        for (int j = 0; j <= N; j++)
        {
            double v = 1 - 2.0 * j / N, half = Math.Sqrt(Math.Max(0, 1 - v * v));
            for (int i = 0; i <= N; i++)
            {
                double u = (2.0 * i / N - 1) * half, w = Math.Sqrt(Math.Max(0, 1 - u * u - v * v)); V3 q = new(u, v, w); double r = plain.X, g = plain.Y, b = plain.Z;
                if (px != null) { double la = Math.Asin(Math.Clamp(M.Dot(q, ay), -1, 1)), lo = Math.Atan2(M.Dot(q, ax), M.Dot(q, az)); int tx = Math.Clamp((int)((lo / Math.PI + 1) / 2 * Orrery.MapW), 0, Orrery.MapW - 1), ty = Math.Clamp((int)((.5 - la / Math.PI) * Orrery.MapH), 0, Orrery.MapH - 1), o = (ty * Orrery.MapW + tx) * 4; r = px[o] / 255.0; g = px[o + 1] / 255.0; b = px[o + 2] / 255.0; }
                double lit = d.Kind == PlanetKind.Star ? .7 + .3 * w : (.05 + .95 * M.Sm(-.12, .75, M.Dot(q, light))) * (.7 + .3 * w), rim = d.Bar > .02 ? Math.Pow(1 - w, 3) * .35 * M.Sm(-.2, .6, M.Dot(q, light)) : 0;
                vx[j * n + i] = ((float)(cx + u * rad), (float)(cy - v * rad), (float)(r * lit + .3 * rim), (float)(g * lit + .55 * rim), (float)(b * lit + rim));
            }
        }
        void P(int i) { var q = vx[i]; V(q.x, q.y, 0, 0, q.r, q.g, q.b, (float)fade, 0, 0); } for (int j = 0; j < N; j++) for (int i = 0; i < N; i++) { int a = j * n + i; P(a); P(a + 1); P(a + n + 1); P(a); P(a + n + 1); P(a + n); }
    }

    // ---------- the pages ----------
    static void DrawStart()
    {
        if (worlds == null) RefreshWorlds(); MenuScale(); mnAsking = false;
        switch (MenuPage) { case Page.Home: DrawHome(); break; case Page.Worlds: DrawWorlds(); break; case Page.New: DrawNew(); break; default: DrawKeys(); break; }
        if (mnConfirm != null) DrawConfirm(); if (Environment.TickCount64 < mnSayTill && mnSay.Length > 0) { var ls = Wrap(mnSay, (int)(660 * mk / (GW * mF))); double h = ls.Count * 22 + 18, w = ls.Max(l => MWide(l)) + 36 + (mnGone != null ? 110 : 0), y = 24, mid = Math.Max(640, 1256 - w / 2); MRect(mid - w / 2, y, w, h, .05f, .09f, .15f, .97f); MRect(mid - w / 2, y, w, 2, mnGold.R, mnGold.G, mnGold.B, .8f); for (int i = 0; i < ls.Count; i++) MText(ls[i], mid - w / 2 + 18, y + 12 + i * 22, cWhite); if (mnGone != null && MSmall("UNDO", mid + w / 2 - 104, y + (h - 28) / 2, 90, 28, mnGold)) BringBack(); }
        if (Environment.TickCount64 >= mnSayTill) mnGone = null; if (settingsOpen) DrawSettings(); clicked = false; scroll = 0;
    }
    static bool Back(string title) { bool b = MSmall("< BACK", 64, 40, 104, 34, mnBlue); MText(title, 190, 46, cWhite, 1); if (b) { MenuBack(); return true; } return false; }
    static void MenuBack() { if (mnConfirm != null) mnConfirm = null; else if (settingsOpen) settingsOpen = false; else if (mnRename != null) mnRename = null; else { MenuPage = Page.Home; mnFind = ""; } }

    static void DrawHome()
    {
        var last = worlds.Count > 0 ? worlds[0] : null; DrawSpace(last != null ? PlanetIn(last) : Earth(), 930, 350, 262); MText("CUBE PLANET", 64, 64, cWhite, 2); MText("BUILD, FLY, AND LAND ON OTHER WORLDS", 66, 130, mnGrey);
        double y = 182, x = 64, w = 480; void Gap(double h) => y += h + 10;
        if (last != null) { if (MBig("CONTINUE", $"{last.Name}, {WhereIn(last)}", x, y, w, 70, true)) { OnStart?.Invoke(last); return; } Gap(70); }
        if (worlds.Count > 1) { if (MBig("LOAD A WORLD", $"{worlds.Count} worlds", x, y, w, 60)) { OpenWorlds(); return; } Gap(60); } else if (worlds.Count == 1) { if (MBig("MY WORLD", "another name, or delete it", x, y, w, 60)) { OpenWorlds(); return; } Gap(60); }
        if (MBig("NEW WORLD", "Earth, Mars, or another star", x, y, w, 60, last == null)) { OpenNew(); return; } Gap(60);
        if (MBig("SETTINGS", null, x, y, w, 44)) settingsOpen = true; Gap(44); if (MBig("CONTROLS", null, x, y, w, 44)) MenuPage = Page.Keys; Gap(44); if (MBig("QUIT", null, x, y, w, 44)) OnQuit?.Invoke();
        if (last != null) { MText(last.Name, 930, 636, cWhite, 0, 0, 560); MText($"{WhereIn(last)}, played {When(last.LastPlayed)}", 930, 660, mnGrey, -1, 0, 560); }
    }
    /// <summary>Closes the game (set by the window).</summary>
    public static Action OnQuit;

    // ---- the saved worlds
    static WorldSave.Info mnSel, mnGone; static string mnFind = "", mnGoneAt; const double MRow = 60; static double mnTop, mnDrag = double.NaN; static long mnClickAt; static string mnRename; static WorldSave.Info mnConfirm; static bool mnAsking;
    static readonly Dictionary<string, (DateTime at, PlanetDef d, int ships)> mnKnown = new();
    static List<WorldSave.Info> Found => mnFind.Trim().Length == 0 ? worlds : worlds.Where(w => w.Name.Contains(mnFind.Trim(), StringComparison.OrdinalIgnoreCase) || WhereIn(w).Contains(mnFind.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
    static void OpenWorlds() { RefreshWorlds(); MenuPage = Page.Worlds; mnFind = ""; mnTop = 0; mnSel = worlds.Count > 0 ? worlds[0] : null; mnRename = null; }
    static PlanetDef earth; static PlanetDef Earth() => earth ??= PlanetDef.Earth(300000, 1337);
    /// <summary>The body its player is on, and how many vessels there are there (read once, when it is looked at).</summary>
    static (PlanetDef d, int ships) Known(WorldSave.Info w)
    {
        if (mnKnown.TryGetValue(w.Folder, out var k) && k.at == w.LastPlayed) return (k.d, k.ships); PlanetDef d = null; int ships = 0;
        try { d = WorldSave.Look(w, out ships); } catch { } mnKnown[w.Folder] = (w.LastPlayed, d ?? PlanetDef.Earth(Math.Max(200, w.Radius), w.Seed), ships); return (mnKnown[w.Folder].d, ships);
    }
    static PlanetDef PlanetIn(WorldSave.Info w) => Known(w).d;
    static string WhereIn(WorldSave.Info w) => w.Body == null ? w.Radius < 100000 ? $"a small planet, {w.Radius:0} m" : "Earth" : w.At is { } a && a.Star != Universe.Sun ? $"{(a.Moon > 0 ? "a moon" : "a planet")} of star {a.Star}" : w.Body is "Moon" or "Sun" ? "the " + w.Body : w.Body;
    static string When(DateTime t)
    {
        var day = (DateTime.Today - t.Date).Days; var ic = CultureInfo.InvariantCulture; return day == 0 ? "today " + t.ToString("HH:mm", ic) : day == 1 ? "yesterday " + t.ToString("HH:mm", ic) : day is > 1 and < 7 ? $"{day} days ago" : t.ToString(t.Year == DateTime.Today.Year ? "d MMMM" : "d MMMM yyyy", ic);
    }
    static void DrawWorlds()
    {
        var l = Found; if (mnSel == null || !l.Contains(mnSel)) mnSel = l.Count > 0 ? l[0] : null; DrawSpace(mnSel != null ? PlanetIn(mnSel) : Earth(), 985, 236, 150); if (Back("LOAD A WORLD")) return;
        MField(null, mnFind, "type to look for one", mnRename == null, 64, 96, 620, () => mnRename = null); if (mnFind.Length > 0 && MSmall("X", 640, 98, 40, 28, mnGrey)) mnFind = "";
        // the list: rolled by the wheel, or by its bar
        const double top = 144, tall = 540, row = MRow; double most = Math.Max(0, l.Count * row - tall); mnTop = Math.Clamp(mnTop - scroll * row, 0, most); if (l.Count == 0) MText(worlds.Count == 0 ? "NO WORLDS YET" : "NONE IS CALLED THAT", 64 + 310, top + 60, mnGrey, 0, 0);
        for (int i = (int)(mnTop / row); i < l.Count && i * row - mnTop < tall; i++)
        {
            var w = l[i]; double y = top + i * row - mnTop, h = row - 6, y0 = Math.Max(y, top), y1 = Math.Min(y + h, top + tall); if (y1 - y0 < 4) continue; bool sel = w == mnSel, hov = mnConfirm == null && MIn(64, y0, 600, y1 - y0); if (sel) MRect(64, y0, 600, y1 - y0, .13f, .36f, .58f, .9f); else MRect(64, y0, 600, y1 - y0, .1f, .15f, .24f, hov ? .95f : .7f); MRect(64, y0, 4, y1 - y0, mnBlue.R, mnBlue.G, mnBlue.B, sel ? 1 : .4f);
            if (y >= top - 8 && y + 26 < top + tall) MText(w.Name, 80, y + 9, cWhite, 0, -1, 570); if (y >= top - 26 && y + 46 < top + tall) { MText(WhereIn(w), 80, y + 32, sel ? new Col(.85f, .93f, 1) : mnGrey, -1, -1, 380); MText(When(w.LastPlayed), 652, y + 32, sel ? new Col(.85f, .93f, 1) : mnGrey, -1, 1); }
            if (hov && clicked) { clicked = false; long now = Environment.TickCount64; if (sel && now - mnClickAt < 450) { OnStart?.Invoke(w); return; } mnClickAt = now; mnSel = w; mnRename = null; }
        }
        if (most > 0)
        {
            double bh = Math.Max(40, tall * tall / (l.Count * row)), by = top + (tall - bh) * mnTop / most; bool hov = MIn(666, top, 18, tall); MRect(670, top, 10, tall, 1, 1, 1, .06f); MRect(670, by, 10, bh, mnBlue.R, mnBlue.G, mnBlue.B, hov || !double.IsNaN(mnDrag) ? .95f : .55f);
            double at = (my - moy) / mk; if (hov && clicked) { clicked = false; mnDrag = at >= by && at <= by + bh ? at - by : bh / 2; } if (!double.IsNaN(mnDrag)) { if (!down) mnDrag = double.NaN; else mnTop = Math.Clamp((at - mnDrag - top) / (tall - bh) * most, 0, most); }
        }
        // the one picked
        if (mnSel is not { } s) return; var (d, ships) = Known(s); if (mnRename != null) MField(null, mnRename, "", true, 725, 420, 520, () => { }); else MText(s.Name, 985, 428, cWhite, 1, 0, 540);
        MText($"{WhereIn(s)}, played {When(s.LastPlayed)}", 985, 464, mnGrey, 0, 0, 540); MText(ships == 0 ? "NO SHIPS THERE" : ships == 1 ? "1 SHIP THERE" : $"{ships} SHIPS THERE", 985, 490, mnGrey, 0, 0);
        if (mnRename != null) { if (MSmall("KEEP THIS NAME", 725, 530, 255, 44, mnGreen)) Rename(); if (MSmall("CANCEL", 990, 530, 255, 44, mnGrey)) mnRename = null; return; }
        if (MBig("PLAY", null, 725, 530, 520, 62, true)) { OnStart?.Invoke(s); return; } if (MSmall("OTHER NAME", 725, 604, 255, 40, mnBlue)) mnRename = s.Name; if (MSmall("DELETE", 990, 604, 255, 40, mnRed)) mnConfirm = s;
    }
    static void Rename()
    {
        string n = mnRename?.Trim() ?? ""; var s = mnSel; mnRename = null; if (s == null || n.Length == 0 || n == s.Name) return; if (worlds.Any(w => w != s && w.Name.Equals(n, StringComparison.OrdinalIgnoreCase))) { MenuSay($"There is a world called {n} already"); return; }
        try { WorldSave.Rename(s, n); RefreshWorlds(); mnSel = worlds.FirstOrDefault(w => w.Folder == s.Folder); } catch (Exception e) { MenuSay("It could not be given another name: " + e.Message); }
    }
    static void DrawConfirm()
    {
        mnAsking = true; Rect(0, 0, W, H, 0, 0, 0, .6f); MRect(340, 250, 600, 210, .06f, .1f, .16f, 1); MRect(340, 250, 600, 3, mnRed.R, mnRed.G, mnRed.B, 1); MText("DELETE THIS WORLD?", 640, 278, cWhite, 1, 0); MText(mnConfirm.Name, 640, 318, mnGold, 0, 0, 560); MText("YOU CAN BRING IT BACK RIGHT AFTER", 640, 346, mnGrey, 0, 0);
        if (MSmall("KEEP IT", 370, 392, 260, 46, mnGreen)) { mnConfirm = null; return; } if (!MSmall("DELETE IT", 650, 392, 260, 46, mnRed)) return; var w = mnConfirm; mnConfirm = null;
        try { mnGoneAt = WorldSave.Delete(w); mnGone = w; int i = worlds.IndexOf(w); RefreshWorlds(); mnSel = worlds.Count > 0 ? worlds[Math.Clamp(i, 0, worlds.Count - 1)] : null; MenuSay($"{w.Name} is deleted", 15); } catch (Exception e) { MenuSay("It could not be deleted: " + e.Message); }
    }
    static void BringBack() { var w = mnGone; mnGone = null; try { WorldSave.BringBack(w, mnGoneAt); RefreshWorlds(); mnSel = worlds.FirstOrDefault(q => q.Folder == w.Folder); MenuSay($"{w.Name} is back", 5); } catch (Exception e) { MenuSay("It could not be brought back: " + e.Message); } }

    // ---- a new world
    static int nwWhere; static bool nwMore; static string nwFor; static PlanetDef nwDef; static string nwWhy; static List<(string, string, Col?)> nwFacts = new(); static string nwTitle = "";
    static void OpenNew() { MenuPage = Page.New; field = 0; if (nwFor == null) Where(0); }
    static void Where(int i)
    {
        nwWhere = i; if (i < 5 && int.TryParse(universeStr, out int u) && u <= 1) universeStr = (2 + pick.Next(999997)).ToString();
        switch (i) { case 0: planetStr = "earth"; radiusStr = NewWorldRadius; break; case 1: planetStr = "moon"; break; case 2: planetStr = "mars"; break; case 3: RandomPlanet(true); break; case 4: RandomPlanet(false); break; }
    }
    static void DrawNew()
    {
        string key = $"{universeStr}|{planetStr}|{radiusStr}|{seedStr}"; if (nwFor != key) Look(key); DrawSpace(nwDef ?? Earth(), 985, 218, 140); if (Back("NEW WORLD")) return;
        MField("ITS NAME", nameStr, "you can leave it to the game", field == 0, 64, 122, 600, () => field = 0);
        MText("WHERE DO YOU BEGIN?", 64, 178, mnGrey, -1); (string t, string sub)[] places = { ("EARTH", "plants and animals"), ("THE MOON", "no air, low weight"), ("MARS", "cold, thin air"), ("A LIVING PLANET", "of another star"), ("ANY PLANET", "a surprise"), ("ON THE MAP", "look round and pick") };
        for (int i = 0; i < 6; i++) if (MBig(places[i].t, places[i].sub, 64 + i % 2 * 305, 200 + i / 2 * 66, 295, 58, false, nwWhere == i)) { if (i == 5) { nwWhere = 5; ToggleMap(); return; } Where(i); }
        double y = 414; MText("ELECTRICITY", 64, y, mnGrey, -1); for (int i = 0; i < EnergyPicks.Length; i++) if (MSmall(new[] { "AS IN REALITY", "NORMAL", "EASY" }[i], 64 + i * 203, y + 21, 194, 34, mnGrey, i == energyPick)) energyPick = i; MText(new[] { "SUN AND WIND GIVE LITTLE: BUILD POWER PLANTS", "SUN AND WIND GIVE 25 TIMES MORE THAN IN REALITY", "SUN AND WIND GIVE 100 TIMES MORE THAN THAT" }[energyPick], 64, y + 62, mnGrey, -1);
        y += 95; MText("HEAT ON THE WAY DOWN FROM SPACE", 64, y, mnGrey, -1); for (int i = 0; i < 3; i++) if (MSmall(new[] { "NONE", "A LITTLE", "LIKE THE REAL THING" }[i], 64 + (i < 2 ? i * 160 : 320), y + 21, i < 2 ? 151 : 283, 34, mnGrey, i == heatPick)) heatPick = i; MText(new[] { "SHIPS NEVER GET HOT", "SHIPS HARDLY GET HOT", "A SHIP WITHOUT A HEAT SHIELD BURNS UP" }[heatPick], 64, y + 62, mnGrey, -1);
        y += 92; if (MSmall(nwMore ? "- NUMBERS" : "+ NUMBERS (FOR EXPERTS)", 64, y, 290, 28, mnGrey)) nwMore = !nwMore;
        if (nwMore) { MField("UNIVERSE", universeStr, "", field == 4, 64, y + 52, 150, () => field = 4); MField("STAR:PLANET, OR A NAME", planetStr, "its best planet", field == 3, 224, y + 52, 270, () => { field = 3; }); if (OnEarth) MField("SIZE (M)", radiusStr, "", field == 1, 504, y + 52, 160, () => field = 1); else if (SeedCounts) MField("NUMBER", seedStr, "", field == 2, 504, y + 52, 160, () => field = 2); }
        // what it is like there
        MText(nwTitle, 985, 384, cWhite, 1, 0, 540); double fy = 420; if (nwWhy != null) { foreach (string t in Wrap(nwWhy.ToUpperInvariant(), (int)(520 * mk / (GW * mF)))) { MText(t, 985, fy, mnRed, 0, 0); fy += 22; } } else foreach (var (k, v, c) in nwFacts) { MText(k, 745, fy, mnGrey); MText(v, 1225, fy, c ?? cWhite, 0, 1); fy += 23; }
        if (nwWhy == null && MBig("CREATE THIS WORLD", null, 725, 620, 520, 62, true)) OnStart?.Invoke(null);
    }
    static void Look(string key)
    {
        nwFor = key; nwDef = PickedPlanet(out nwWhy); if (nwWhy == null && nwDef == null) nwDef = PlanetDef.Earth(double.TryParse(radiusStr, out double er) && er >= 200 ? er : 300000, int.TryParse(seedStr, out int sd) ? sd : 1337); if (nwWhy == null && nwDef is { NoGround: true }) nwWhy = "there is no ground to stand on there"; nwFacts.Clear(); if (nwDef is not { } d) { nwTitle = ""; return; }
        bool real = d.At == null || d.At.Star == Universe.Sun; nwTitle = real ? d.Name == "Moon" ? "THE MOON" : d.Name.ToUpperInvariant() : $"{(d.IsMoon ? "MOON" : "PLANET")} {d.At.Planet}{(d.At.Moon > 0 ? "." + d.At.Moon : "")} OF STAR {d.At.Star}"; void F(string k, string v, Col? c = null) => nwFacts.Add((k, v, c)); double t = d.Temp - 273.15; bool fit = Universe.Habitable(d) || OnEarth;
        F("LIFE", d.Life ? "PLANTS AND ANIMALS" : "NONE", d.Life ? mnGreen : null); F("AIR", d.Bar < 1e-4 ? "NONE" : d.Life ? $"TO BREATHE, {d.Bar.ToString("0.0", IC)} BAR" : $"{d.Bar.ToString(d.Bar < .1 ? "0.000" : "0.0", IC)} BAR, NOT TO BREATHE", d.Bar < 1e-4 || !d.Life ? mnRed : mnGreen); F("WARMTH, ON AVERAGE", $"{t.ToString("0", IC)}\u00B0C", t is > 0 and < 35 ? mnGreen : t < -60 || t > 60 ? mnRed : null);
        { double g = d.Gravity / PlanetBody.G0; F("YOU WEIGH", g is > .97 and < 1.03 ? "AS MUCH AS ON EARTH" : g > 1 ? $"{((g - 1) * 100).ToString("0", IC)} % MORE THAN ON EARTH" : $"{(g * 100).ToString(g < .1 ? "0.0" : "0", IC)} % OF THAT ON EARTH"); } F("A DAY LASTS", Turning.DayText(d).Split(" (")[0]); F("SIZE", $"{(d.GameRadius * 2 / 1000).ToString("N0", IC)} KM ACROSS"); if (!real) { var st = Universe.StarOf(d.At.Universe, d.At.Star); F("ITS STAR", st.What.ToUpperInvariant()); } if (fit) F("", "A GOOD PLACE TO LIVE", mnGreen);
    }

    // ---- the keys
    static readonly (string head, (string key, string does)[] rows)[] mnKeys = {
        ("ON FOOT", new[] { ("W A S D", "walk"), ("SPACE", "jump"), ("SPACE TWICE", "fly, and land again"), ("CTRL", "run"), ("SHIFT", "sneak, fly down"), ("V", "a free camera") }),
        ("BUILDING", new[] { ("LEFT MOUSE", "break a block"), ("RIGHT MOUSE", "place, or use a block"), ("MIDDLE MOUSE", "take the same block"), ("WHEEL, 1 TO 0", "what is in your hand"), ("E", "all blocks and ready ships"), ("R", "turn the block you place"), ("Q", "throw away what you hold") }),
        ("IN A SHIP", new[] { ("SPACE", "engines on, next stage"), ("SHIFT, CTRL", "more, less throttle"), ("Z, X", "full throttle, engines off"), ("W A S D, Q E", "turn it"), ("T", "hold it steady"), ("P", "land by itself"), ("O", "open the parachutes"), ("C", "look from outside, inside"), ("TAB", "your ship's screens"), ("F", "get up from the seat") }),
        ("ALWAYS", new[] { ("M", "the map: where to?"), (". AND ,", "time faster, slower"), ("/", "time as usual"), ("ESC", "settings, leave the world"), ("F11", "full screen"), ("F3", "technical numbers") }) };
    static void DrawKeys()
    {
        DrawSpace(null, 0, 0, 1); if (Back("CONTROLS")) return; double[] xs = { 64, 64, 660, 660 }, ys = { 110, 330, 110, 430 };
        for (int k = 0; k < mnKeys.Length; k++) { double y = ys[k]; MText(mnKeys[k].head, xs[k], y, mnGold); y += 28; foreach (var (key, does) in mnKeys[k].rows) { MRect(xs[k], y - 5, 190, 24, .12f, .18f, .28f, .9f); MText(key, xs[k] + 95, y, cWhite, 0, 0, 184); MText(does, xs[k] + 206, y, new Col(.8f, .86f, .93f), 0, -1, 360); y += 28; } }
    }

    // ---------- typing and keys (the window's) ----------
    public static void MenuChar(char c)
    {
        if (settingsOpen || mnConfirm != null) return; bool word = char.IsLetterOrDigit(c) && c < 128 || c is ' ' or '-' or '_' or '(' or ')'; static string Add(string t, char c, int most) => t.Length < most ? t + c : t;
        if (MenuPage == Page.Worlds) { if (!word) return; if (mnRename != null) mnRename = Add(mnRename, c, 40); else { mnFind = Add(mnFind, c, 30); mnTop = 0; } return; } if (MenuPage != Page.New) return;
        if (field == 0) { if (word) nameStr = Add(nameStr, c, 40); } else if (field == 3) { if (char.IsLetterOrDigit(c) && c < 128 || c == ':') { planetStr = Add(planetStr, c, 32); nwWhere = -1; } } else if (field == 4) { if (char.IsDigit(c)) universeStr = Add(universeStr, c, 9); } else if (field == 1) { if (char.IsDigit(c)) radiusStr = Add(radiusStr, c, 8); } else if (char.IsDigit(c) || c == '-' && seedStr.Length == 0) seedStr = Add(seedStr, c, 9);
    }
    /// <summary>A key on the start screen. Esc goes a page back and never closes the game; Enter does what the page is for.</summary>
    public static void MenuKey(OpenTK.Windowing.GraphicsLibraryFramework.Keys k)
    {
        static string Cut(string t) => t.Length > 0 ? t[..^1] : t; bool enter = k is OpenTK.Windowing.GraphicsLibraryFramework.Keys.Enter or OpenTK.Windowing.GraphicsLibraryFramework.Keys.KeyPadEnter;
        if (k == OpenTK.Windowing.GraphicsLibraryFramework.Keys.Escape) { MenuBack(); return; } if (settingsOpen || mnConfirm != null) return;
        switch (MenuPage)
        {
            case Page.Home: if (enter) { if (worlds?.Count > 0) OnStart?.Invoke(worlds[0]); else OpenNew(); } break;
            case Page.Worlds:
                if (k == OpenTK.Windowing.GraphicsLibraryFramework.Keys.Backspace) { if (mnRename != null) mnRename = Cut(mnRename); else mnFind = Cut(mnFind); } else if (enter) { if (mnRename != null) Rename(); else if (mnSel != null) OnStart?.Invoke(mnSel); }
                else if (k is OpenTK.Windowing.GraphicsLibraryFramework.Keys.Down or OpenTK.Windowing.GraphicsLibraryFramework.Keys.Up && mnRename == null) { var l = Found; int i = Math.Clamp(l.IndexOf(mnSel) + (k == OpenTK.Windowing.GraphicsLibraryFramework.Keys.Down ? 1 : -1), 0, Math.Max(0, l.Count - 1)); if (l.Count > 0) { mnSel = l[i]; mnTop = Math.Clamp(mnTop, i * MRow + MRow - 540, i * MRow); } }
                break;
            case Page.New:
                if (enter) { if (nwWhy == null) OnStart?.Invoke(null); } else if (k == OpenTK.Windowing.GraphicsLibraryFramework.Keys.Tab) { if (nwMore) field = NextField(field); }
                else if (k == OpenTK.Windowing.GraphicsLibraryFramework.Keys.Backspace) { if (field == 0) nameStr = Cut(nameStr); else if (field == 3) { planetStr = Cut(planetStr); nwWhere = -1; } else if (field == 4) universeStr = Cut(universeStr); else if (field == 1) radiusStr = Cut(radiusStr); else seedStr = Cut(seedStr); }
                break;
        }
    }

    // ---------- the loading screen ----------
    static double ldPart;
    static void DrawLoading()
    {
        DrawSpace(Loading.Planet ?? Earth(), 640, 268, 170); double p = Loading.Part; ldPart = p < ldPart - .3 ? p : Math.Max(ldPart, ldPart + (p - ldPart) * .12); MText(Loading.Title, 640, 476, cWhite, 1, 0, 1000);
        MRect(340, 520, 600, 10, 1, 1, 1, .1f); MRect(340, 520, 600 * Math.Clamp(ldPart, 0, 1), 10, mnBlue.R, mnBlue.G, mnBlue.B, 1); double sh = Environment.TickCount64 % 1600 / 1600.0 * 700 - 50, a = Math.Max(0, sh), b = Math.Min(600 * ldPart, sh + 50); if (b > a) MRect(340 + a, 520, b - a, 10, 1, 1, 1, .35f);
        MText(Loading.Text, 640, 546, mnGrey, 0, 0); MText($"{Math.Min(99, ldPart * 100):0} %", 640, 572, mnGrey, 0, 0); MText(Loading.Tip, 640, 664, mnGold, 0, 0, 1200); clicked = false; scroll = 0;
    }
    /// <summary>Tests: a frame of the start screen without a window; what it says, the page and the list.</summary>
    public static void MenuFrame(int w, int h, double x, double y, bool click) { W = w; H = h; S = Math.Max(1, (int)Math.Round(h / 600.0)); vs.Clear(); mx = x; my = y; clicked = click; down = click; if (Loading.On) DrawLoading(); else DrawStart(); }
    /// <summary>Tests: how far any letter of the last frame stands past the window's edge (pixels).</summary>
    public static double MenuPast { get { double p = 0; for (int i = 0; i + 9 < vs.Count; i += 10) if (vs[i + 8] == 1) p = Math.Max(p, Math.Max(Math.Max(-vs[i], vs[i] - W), Math.Max(-vs[i + 1], vs[i + 1] - H))); return p; } }
    public static (int worlds, string picked, string find, bool asking, string said, string why, int fields) MenuNow => (Found.Count, mnSel?.Name, mnFind, mnConfirm != null, Environment.TickCount64 < mnSayTill ? mnSay : "", nwWhy, nwFacts.Count);
}
