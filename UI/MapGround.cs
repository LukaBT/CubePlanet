namespace CubePlanet;

/// <summary>
/// The ground of the body one is at, for the map (VESSELS.md section 79): its colours from the terrain itself, once for the whole of it on worker threads and again, finer, for what is seen when the map is
/// close to it and held still; and which place of it is under the mouse.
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

    sealed class FineMap { public V3 Cam; public double Rad; public uint[] Col; public volatile bool Ready; }
    static FineMap gFine; static long gStill; static (V3 cam, double rad) gLast; static double gX, gY, gW, gH2;
    /// <summary>The colours of these places of the ground (seen from over cam, the body rad pixels wide to each side): the whole map's, or this view's own once they are ready. They are asked for when it is
    /// close and has stood still for a moment, and stay good while the body turns on under it by no more than half a cell.</summary>
    static uint[] GroundColours(V3[] dirs, V3 cam, double rad, double cell)
    {
        long now = Environment.TickCount64; double off(V3 a) => Math.Acos(Math.Clamp(M.Dot(a, cam), -1, 1)); if (gLast.rad != rad || off(gLast.cam) > cell * .5) { gLast = (cam, rad); gStill = now; } var f = gFine; bool same = f != null && f.Rad == rad && f.Col.Length == dirs.Length && off(f.Cam) < cell * .5;
        if (same && f.Ready) return f.Col; if (!same && rad > 700 && now - gStill > 120 && (f == null || f.Ready)) { var n = gFine = new FineMap { Cam = cam, Rad = rad, Col = new uint[dirs.Length] }; Task.Run(() => { for (int i = 0; i < dirs.Length; i++) { var (e, no) = MapAxes(dirs[i]); n.Col[i] = MapCell(dirs[i], e, no, cell * .5); } n.Ready = true; }); }
        var col = new uint[dirs.Length]; for (int i = 0; i < col.Length; i++) col[i] = MapAt(dirs[i]); return col;
    }
    /// <summary>The place of the ground (its own axes) under a point of the map's screen; null: past its edge.</summary>
    static V3? GroundAt(double sx, double sy)
    {
        if (mHere is not { } b) return null; V3 e = mMid + mToCam * mDist - b.At, d = M.Nrm(mRight * ((sx - mCx) / mScale) + mUp * ((H / 2.0 - sy) / mScale) - mToCam); double p = M.Dot(e, d), q = p * p - e.Len2 + b.RadiusKm * b.RadiusKm; if (q < 0) return null; double t = -p - Math.Sqrt(q); if (t < 0) return null;
        V3 s = M.Nrm(e + d * t); var (ax, ay, az) = Orrery.AxesOf(b.Def, b.Sky, Orrery.Hours); return new V3(M.Dot(s, ax), M.Dot(s, ay), M.Dot(s, az));
    }
    static string FcLatLon(V3 d) { double a = OrbitPlan.Lat(d) * 180 / Math.PI, o = OrbitPlan.Lon(d) * 180 / Math.PI; return $"{Math.Abs(a).ToString("0.00", IC)} {(a < 0 ? "S" : "N")} {Math.Abs(o).ToString("0.00", IC)} {(o < 0 ? "W" : "E")}"; }

    /// <summary>A line cut off at the map's edge; a name on a dark ground.</summary>
    static void GLine(double x0, double y0, double x1, double y1, double w, Col c, double a)
    {
        double t0 = 0, t1 = 1, dx = x1 - x0, dy = y1 - y0;
        bool Cut(double p, double q) { if (Math.Abs(p) < 1e-12) return q >= 0; double t = q / p; if (p < 0) { if (t > t1) return false; t0 = Math.Max(t0, t); } else { if (t < t0) return false; t1 = Math.Min(t1, t); } return true; }
        if (!Cut(-dx, x0 - gX) || !Cut(dx, gX + gW - x0) || !Cut(-dy, y0 - gY) || !Cut(dy, gY + gH2 - y0) || t1 <= t0) return;
        Line(x0 + dx * t0, y0 + dy * t0, x0 + dx * t1, y0 + dy * t1, w, c.R, c.G, c.B, (float)a);
    }
    static bool GIn(double x, double y, double m = 0) => x >= gX + m && x <= gX + gW - m && y >= gY + m && y <= gY + gH2 - m;
    static void GText(string t, double x, double y, Col c, double a = 1)
    {
        double tw = TextW(t, fs); if (x + 6 * fs + tw > gX + gW) x -= tw + 12 * fs; if (!GIn(x, y - 4 * fs) || !GIn(x + tw, y + 4 * fs)) return;
        Rect(x + 5 * fs, y - 5 * fs, tw + 2 * fs, 10 * fs, 0, 0, 0, .45f); Text(t, x + 6 * fs, y - 3.5 * fs, fs, c.R, c.G, c.B, (float)a);
    }
}
