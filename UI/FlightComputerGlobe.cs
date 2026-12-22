namespace CubePlanet;

/// <summary>
/// The flight computer's globe (VESSELS.md section 37): the planet as a map, turned with the mouse and zoomed with the wheel, with the orbits,
/// burns, vessels and landing places over it. Its colours come from the terrain itself: once for the whole planet on a worker thread, and
/// again, finer, for what is seen when it is zoomed in and held still. Seen from infinitely far (no perspective).
/// </summary>
public static partial class UI
{
    // ---------- the map's colours ----------
    const int MapW = 960, MapH = 480; static uint[] mapCol; static int mapSeed = int.MinValue; static volatile int mapDone; static int mapTask;
    static readonly Dictionary<string, (int r, int g, int b)> biomeCol = new()
    {
        ["Ocean"] = (28, 74, 138), ["Deep Ocean"] = (18, 48, 102), ["Warm Ocean"] = (34, 112, 158), ["Kelp Forest"] = (26, 88, 116), ["Coral Reef"] = (52, 142, 160), ["Frozen Ocean"] = (150, 182, 208),
        ["Plains"] = (120, 166, 84), ["Flower Meadow"] = (142, 176, 98), ["Forest"] = (66, 122, 58), ["Birch Forest"] = (94, 144, 82), ["Lush Forest"] = (52, 128, 66), ["Cherry Grove"] = (206, 150, 172), ["Swamp"] = (84, 102, 62),
        ["Jungle"] = (44, 122, 40), ["Bamboo Jungle"] = (88, 146, 48), ["Tropical Island"] = (84, 160, 80), ["Taiga"] = (62, 100, 80), ["Old Growth Taiga"] = (52, 86, 64), ["Snowy Taiga"] = (166, 186, 182), ["Snowy Plains"] = (224, 232, 238),
        ["Snowy Peaks"] = (236, 240, 246), ["Glacier Peaks"] = (198, 220, 236), ["Savanna"] = (168, 160, 82), ["Desert"] = (216, 198, 136), ["Oasis"] = (104, 158, 84), ["Badlands"] = (186, 104, 60), ["Red Canyon"] = (170, 84, 52),
        ["Mountains"] = (128, 130, 128), ["Stony Shore"] = (138, 138, 134), ["Beach"] = (222, 210, 160), ["Tropical Beach"] = (236, 222, 170), ["Volcano"] = (72, 58, 58),
        ["Dark Plains"] = (74, 72, 76), ["Dust Plains"] = (138, 134, 130), ["Highlands"] = (170, 168, 162), ["Red Desert"] = (176, 96, 56), ["Ice Plains"] = (206, 222, 236), ["Ice Uplands"] = (176, 204, 230), ["Dry Ice Cap"] = (232, 240, 246), ["Nitrogen Plains"] = (238, 222, 214), ["Sulphur Plains"] = (214, 190, 70), ["Tholin Dunes"] = (116, 66, 30), ["Methane Sea"] = (34, 22, 14), ["Methane Shore"] = (142, 88, 46),
        ["Tar Flats"] = (30, 26, 26), ["Graphite Plains"] = (62, 64, 70), ["Iron Plains"] = (146, 142, 138), ["Comet Crust"] = (58, 52, 50), ["Geyser Field"] = (240, 246, 250),
    };
    static uint MapColour(V3 d, double width)
    {
        if (World.Rock) { double out0 = World.Moon.Far(d), q = .45 + .5 * Math.Clamp((out0 - World.Moon.Least) / Math.Max(1, World.Moon.Most - World.Moon.Least), 0, 1); int grey = (int)(q * 190); return (uint)(grey | grey << 8 | (grey - 6) << 16); }
        if (World.Void) { V3 p = Orrery.AtStar ? Orrery.SunColour * .95 : Orrery.Plain(World.Planet) * (.86 + .2 * Math.Sin(d.Y * 34 + Math.Sin(d.Y * 11) * 2)); return (uint)(Math.Clamp((int)(p.X * 255), 0, 255) | Math.Clamp((int)(p.Y * 255), 0, 255) << 8 | Math.Clamp((int)(p.Z * 255), 0, 255) << 16); } // (a giant's bands, a star's face)
        var (h, b) = LandingSite.Far(d, width); var c = b >= 0 && b < TerrainGen.BNM.Length && biomeCol.TryGetValue(TerrainGen.BNM[b], out var k) ? k : (110, 110, 110);
        double f = h < 0 ? 1 + Math.Max(-.35, h / 400) : .92 + Math.Min(.3, h / 900); return (uint)(Math.Clamp((int)(c.Item1 * f), 0, 255) | Math.Clamp((int)(c.Item2 * f), 0, 255) << 8 | Math.Clamp((int)(c.Item3 * f), 0, 255) << 16);
    }
    /// <summary>A cell's colour: the middle of four samples (one hit or missed the narrow rivers: blue specks all over the land).</summary>
    static uint MapCell(V3 d, V3 e, V3 n, double half)
    {
        uint a = 0, b = 0, c = 0; for (int i = 0; i < 4; i++) { uint q = MapColour(M.Nrm(d + e * (((i & 1) - .5) * half) + n * (((i >> 1) - .5) * half)), half * R); a += q & 255; b += q >> 8 & 255; c += q >> 16 & 255; }
        return a / 4 | b / 4 << 8 | c / 4 << 16;
    }
    static (V3 e, V3 n) MapAxes(V3 d) { V3 e = M.Cross(new V3(0, 1, 0), d); e = e.Len > 1e-6 ? M.Nrm(e) : new V3(1, 0, 0); return (e, M.Cross(d, e)); }
    /// <summary>The whole planet's map, made once for a world on a few threads: every eighth cell first, then all.</summary>
    static void MapStart()
    {
        int mark = HashCode.Combine(SEEDV, World.Planet.Name); if (mapSeed == mark && mapCol != null) return; mapSeed = mark; var m = mapCol = new uint[MapW * MapH]; mapDone = 0; int id = ++mapTask; int threads = Math.Clamp(Environment.ProcessorCount / 3, 1, 4);
        new Thread(() =>
        {
            foreach (int st in new[] { 8, 1 })
            {
                double cell = Math.PI * st / MapH;
                Parallel.For(0, MapH / st, new ParallelOptions { MaxDegreeOfParallelism = threads }, row =>
                {
                    if (id != mapTask) return; int y = row * st; double lat = Math.PI / 2 - (row + .5) * cell; int skip = st == 1 ? Math.Clamp((int)(.7 / Math.Max(.02, Math.Cos(lat))), 1, 16) : st; // (near the poles the cells are narrow: one for several)
                    for (int x = 0; x < MapW; x += skip) { V3 d = OrbitPlan.Dir(lat, ((x + skip * .5) / MapW * 2 - 1) * Math.PI); uint c; if (st > 1) c = MapColour(d, cell * R); else { var (e, n) = MapAxes(d); c = MapCell(d, e, n, cell * .5); } for (int j = 0; j < st; j++) for (int i = x; i < Math.Min(MapW, x + skip); i++) m[(y + j) * MapW + i] = c; }
                });
                if (id == mapTask) mapDone = st;
            }
        }) { IsBackground = true, Name = "flight map" }.Start();
    }
    static uint MapAt(V3 d)
    {
        int x = Math.Clamp((int)((OrbitPlan.Lon(d) / Math.PI + 1) / 2 * MapW), 0, MapW - 1), y = Math.Clamp((int)((.5 - OrbitPlan.Lat(d) / Math.PI) * MapH), 0, MapH - 1); return mapCol[y * MapW + x];
    }

    // ---------- the view ----------
    static double gLat, gLon, gZoom = 1; static bool gFit = true, gFollow = true, gDown, gMoved; static double gPx, gPy; static V3 gCam = new(0, 0, 1), gRight = new(1, 0, 0), gUp = new(0, 1, 0); static double gX, gY, gW, gH2, gCx, gCy, gRad;
    sealed class FineMap { public V3 Cam; public double Rad, W, H; public uint[] Col; public volatile bool Ready; }
    static FineMap gFine; static long gStill; static (V3 cam, double rad) gLast;
    /// <summary>--fccheck: the mouse put on this place of the globe (lat, lon, deg) and clicked.</summary>
    public static (double lat, double lon)? FcPressMap;

    /// <summary>What is drawn over the globe now is in the stars' view (<see cref="Turning"/>): its places turned to where they are over the ground.</summary>
    static bool gStars;
    static (double x, double y, double z) GAt(V3 p) { if (gStars) p = Turning.ToGround(p); return (gCx + M.Dot(p, gRight) / R * gRad, gCy - M.Dot(p, gUp) / R * gRad, M.Dot(p, gCam)); }
    static bool GHidden(V3 p) { if (gStars) p = Turning.ToGround(p); double z = M.Dot(p, gCam); return z < 0 && p.Len2 - z * z < (double)R * R; }
    static bool GIn(double x, double y, double m = 0) => x >= gX + m && x <= gX + gW - m && y >= gY + m && y <= gY + gH2 - m;
    /// <summary>The place of the planet under a point of the screen (null: past its edge).</summary>
    static V3? GPick(double sx, double sy) { double a = (sx - gCx) / gRad, b = (gCy - sy) / gRad, q = 1 - a * a - b * b; return q < 0 ? null : gRight * a + gUp * b + gCam * Math.Sqrt(q); }
    /// <summary>A line cut off at the globe's box.</summary>
    static void GLine(double x0, double y0, double x1, double y1, double w, Col c, double a)
    {
        double t0 = 0, t1 = 1, dx = x1 - x0, dy = y1 - y0;
        bool Cut(double p, double q) { if (Math.Abs(p) < 1e-12) return q >= 0; double t = q / p; if (p < 0) { if (t > t1) return false; t0 = Math.Max(t0, t); } else { if (t < t0) return false; t1 = Math.Min(t1, t); } return true; }
        if (!Cut(-dx, x0 - gX) || !Cut(dx, gX + gW - x0) || !Cut(-dy, y0 - gY) || !Cut(dy, gY + gH2 - y0) || t1 <= t0) return;
        Line(x0 + dx * t0, y0 + dy * t0, x0 + dx * t1, y0 + dy * t1, w, c.R, c.G, c.B, (float)a);
    }
    /// <summary>A path over the globe: bright before the planet, faint behind it; dash: only every other piece.</summary>
    static void GPath(IReadOnlyList<V3> ps, double w, Col c, double a, bool dash = false)
    {
        for (int i = 0; i + 1 < ps.Count; i++)
        {
            if (dash && i / 2 % 2 == 1) continue; var p = GAt(ps[i]); var q = GAt(ps[i + 1]); GLine(p.x, p.y, q.x, q.y, w, c, GHidden((ps[i] + ps[i + 1]) * .5) ? a * .13 : a);
        }
    }
    static void GText(string t, double x, double y, Col c, double a = 1)
    {
        double tw = TextW(t, fs); if (x + 6 * fs + tw > gX + gW) x -= tw + 12 * fs; if (!GIn(x, y - 4 * fs) || !GIn(x + tw, y + 4 * fs)) return;
        Rect(x + 5 * fs, y - 5 * fs, tw + 2 * fs, 10 * fs, 0, 0, 0, .45f); Text(t, x + 6 * fs, y - 3.5 * fs, fs, c.R, c.G, c.B, (float)a);
    }
    /// <summary>A dot (ring: hollow) at a place in space, with its name; faint behind the planet.</summary>
    static void GDot(V3 p, double rad, Col c, string name, bool ring = false)
    {
        var (x, y, _) = GAt(p); if (!GIn(x, y, rad)) return; bool hid = GHidden(p); float a = hid ? .25f : 1; Circle(x, y, rad, !ring, 2 * S, c.R, c.G, c.B, a); if (name != null && !hid) GText(name, x + rad, y, c, a);
    }
    /// <summary>An orbit all the way round (one that leaves the planet or comes down to it: only the part over the ground).</summary>
    static List<V3> GOrbit(V3 r, V3 v)
    {
        var e = OrbitPlan.Of(r, v); var res = new List<V3>(); if (e.Ecc >= 1 || double.IsNaN(e.Ecc)) return res; V3 node = M.Cross(new V3(0, 1, 0), e.Normal); node = node.Len > 1e-9 ? M.Nrm(node) : new V3(0, 0, 1);
        V3 p = M.Rot(node, e.Normal, e.ArgPeri), q = M.Cross(e.Normal, p); double k = e.Peri * (1 + e.Ecc);
        for (int i = 0; i <= 240; i++) { double a = i * Math.PI / 120, rr = k / (1 + e.Ecc * Math.Cos(a)); if (rr >= R) res.Add((p * Math.Cos(a) + q * Math.Sin(a)) * rr); else if (res.Count > 0 && res[^1].Len2 > 0) res.Add(M.Nrm(p * Math.Cos(a) + q * Math.Sin(a)) * R); }
        return res;
    }
    /// <summary>The way a body falls from (r, v) till the ground, without the air (it comes down a little earlier).</summary>
    static List<V3> GFall(V3 r, V3 v, double ground)
    {
        var res = new List<V3> { r }; for (double t = 0; t < 4000; t += 8) { (r, v) = Kepler.Propagate(r, v, VesselPhysics.RailMu > 0 ? VesselPhysics.RailMu : PlanetBody.Mu, 8); res.Add(r); if (r.Len < ground) break; }
        return res;
    }

    /// <summary>The globe in a box: its sides turned and zoomed, the planet drawn, then over's lines; pick: a click on the planet. reach: the
    /// farthest thing to be seen (m from the middle), look: where it looks from when it follows.</summary>
    static void FcGlobe(double x, double y, double w, double h, double reach, V3 look, Action over, Action<V3> pick)
    {
        MapStart(); (gX, gY, gW, gH2) = (x, y, w, h); gCx = x + w / 2; gCy = y + h / 2; Rect(x, y, w, h, 0, .01f, .03f, .85f); double full = Math.Min(w, h) * .46, btn = 13 * fs, bh = btn + 4 * fs;
        // the mouse: the wheel zooms, a drag turns it, a click picks
        bool on = In(x, y, w, h); if (on && scroll != 0) { if (gFit) gZoom = Math.Min(1, R / Math.Max(1, reach)); gFit = false; gZoom *= Math.Pow(1.25, scroll); scroll = 0; }
        double z = gFit ? Math.Min(1, R / Math.Max(1, reach)) : gZoom = Math.Clamp(gZoom, .02, 300); gRad = full * z;
        if (gFollow)
        {   // (close up it moves in steps: each is a new map to draw)
            V3 l = M.Nrm(look); if (z < 2.5 || Math.Acos(Math.Clamp(M.Dot(l, OrbitPlan.Dir(gLat, gLon)), -1, 1)) > .35 / z) { gLat = OrbitPlan.Lat(l); gLon = OrbitPlan.Lon(l); }
        }
        if (FcPressMap is { } fp) { if (M.Dot(OrbitPlan.Dir(fp.lat * Math.PI / 180, fp.lon * Math.PI / 180), OrbitPlan.Dir(gLat, gLon)) < .3) { gFollow = false; gLat = fp.lat * Math.PI / 180; gLon = (fp.lon + 20) * Math.PI / 180; } SetView(); var (px, py, _) = GAt(OrbitPlan.Dir(fp.lat * Math.PI / 180, fp.lon * Math.PI / 180) * R); mx = px; my = py; clicked = true; FcPressMap = null; on = true; }
        bool onBar = my < y + bh; if (clicked && on && !onBar) { clicked = false; gDown = true; gMoved = false; gPx = mx; gPy = my; }
        bool pickNow = false;
        if (gDown)
        {
            double dx = mx - gPx, dy = my - gPy; if (gMoved || Math.Abs(dx) + Math.Abs(dy) > 4 * S) { gMoved = true; gFollow = false; gLon -= dx / gRad / Math.Max(.2, Math.Cos(gLat)); gLat = Math.Clamp(gLat + dy / gRad, -1.55, 1.55); gLon = Math.IEEERemainder(gLon, 2 * Math.PI); gPx = mx; gPy = my; }
            if (!down) { gDown = false; pickNow = !gMoved; }
        }
        SetView(); static void SetView() { gCam = OrbitPlan.Dir(gLat, gLon); gRight = new V3(Math.Cos(gLon), 0, -Math.Sin(gLon)); gUp = M.Cross(gCam, gRight); }
        if (pickNow && GPick(mx, my) is { } pk) pick?.Invoke(pk);
        DrawPlanet(); over?.Invoke();
        // what is under the mouse, the buttons (a dark strip behind them: the map may be snow)
        Rect(x, y, w, btn + 6 * fs, .02f, .04f, .07f, .75f); Rect(x, y + h - 15 * fs, w, 15 * fs, .02f, .04f, .07f, .75f);
        if (on && !onBar && GPick(mx, my) is { } hv) { var (hh, bio) = LandingSite.Far(hv, R / gRad); Text($"{FcLatLon(hv)}: {TerrainGen.BNM[bio]}, {N0(hh)} M", x + 5 * fs, y + h - 11 * fs, fs, cWhite.R, cWhite.G, cWhite.B); }
        else Text(mapDone == 0 ? "DRAWING THE MAP..." : pick != null ? "DRAG: TURN   WHEEL: ZOOM   CLICK: LAND THERE" : "DRAG: TURN   WHEEL: ZOOM", x + 5 * fs, y + h - 11 * fs, fs, cDim.R, cDim.G, cDim.B);
        double bx = x + 3 * fs; void B(string t, bool lit, Action act) { double bw = TextW(t, fs) + 8 * fs; if (FcButton(bx, y + 3 * fs, bw, t, lit ? cBlue : cDim, lit)) act(); bx += bw + 3 * fs; }
        B("-", false, () => { gZoom = z / 1.6; gFit = false; }); B("+", false, () => { gZoom = z * 1.6; gFit = false; }); B("WHOLE ORBIT", gFit, () => gFit = true); B("FOLLOW", gFollow, () => gFollow = !gFollow);
    }
    static string FcLatLon(V3 d) { double a = OrbitPlan.Lat(d) * 180 / Math.PI, o = OrbitPlan.Lon(d) * 180 / Math.PI; return $"{Math.Abs(a).ToString("0.00", IC)} {(a < 0 ? "S" : "N")} {Math.Abs(o).ToString("0.00", IC)} {(o < 0 ? "W" : "E")}"; }

    /// <summary>The disc in rows of cells, each corner in its place's colour, darker to the edge.</summary>
    static void DrawPlanet()
    {
        double st = Math.Max(5 * S, Math.Max(gW, gH2) / 110), y0 = Math.Max(gY, gCy - gRad), y1 = Math.Min(gY + gH2, gCy + gRad); int rows = Math.Max(2, (int)Math.Ceiling((y1 - y0) / st)), cols = Math.Max(4, (int)Math.Ceiling(Math.Min(gW, 2 * gRad) / st));
        int n = cols + 1; var dirs = new V3[(rows + 1) * n]; var xy = new (float x, float y, float s)[dirs.Length];
        for (int j = 0; j <= rows; j++)
        {
            double sy = y0 + (y1 - y0) * j / rows, b = Math.Clamp((gCy - sy) / gRad, -1, 1), half = Math.Sqrt(1 - b * b) * gRad, xl = Math.Max(gX, gCx - half), xr = Math.Min(gX + gW, gCx + half);
            for (int i = 0; i < n; i++) { double sx = xl + (xr - xl) * i / cols, a = (sx - gCx) / gRad, c = Math.Sqrt(Math.Max(0, 1 - a * a - b * b)); dirs[j * n + i] = gRight * a + gUp * b + gCam * c; xy[j * n + i] = ((float)sx, (float)sy, (float)(.42 + .58 * Math.Sqrt(c))); }
        }
        // zoomed in and held still for a moment: this view's own colours
        long now = Environment.TickCount64; if (gLast.rad != gRad || (gLast.cam - gCam).Len2 > 1e-18) { gLast = (gCam, gRad); gStill = now; }
        bool Same(FineMap f) => f != null && f.Rad == gRad && f.W == gW && f.H == gH2 && (f.Cam - gCam).Len2 < 1e-18; uint[] fine = null;
        if (Same(gFine)) { if (gFine.Ready) fine = gFine.Col; }
        else if (gRad > 700 && now - gStill > 120 && (gFine == null || gFine.Ready)) { var f = gFine = new FineMap { Cam = gCam, Rad = gRad, W = gW, H = gH2, Col = new uint[dirs.Length] }; double wd = st / gRad * .5; var (fe, fn) = (gRight, gUp); Task.Run(() => { for (int i = 0; i < dirs.Length; i++) f.Col[i] = MapCell(dirs[i], fe, fn, wd); f.Ready = true; }); }
        var col = new uint[dirs.Length]; for (int i = 0; i < col.Length; i++) col[i] = fine != null ? fine[i] : MapAt(dirs[i]);
        void P(int i) { uint c = col[i]; var q = xy[i]; float k = q.s / 255; V(q.x, q.y, 0, 0, (c & 255) * k, (c >> 8 & 255) * k, (c >> 16 & 255) * k, 1, 0, 0); }
        for (int j = 0; j < rows; j++) for (int i = 0; i < cols; i++) { int a = j * n + i; P(a); P(a + 1); P(a + n + 1); P(a); P(a + n + 1); P(a + n); }
    }
}
