using System.Collections.Concurrent;

namespace CubePlanet;

/// <summary>
/// The painter of the map's ground (VESSELS.md section 100): pictures of a planet or moon from its own terrain, a square of latitude and longitude at a time, each level twice as fine as the one before. It works in a run of the game
/// of its own without a window (--groundtiles; the terrain generator makes one planet at a time, and the game is using its own), below all else, told what to paint on its input (<see cref="GroundTiles"/>) and gone when that ends.
/// </summary>
public static class GroundPaint
{
    /// <summary>A tile's picture in pixels, and those of them that are its own: one more on each side is its neighbour's, so that no seam shows where they are drawn side by side.</summary>
    public const int Px = 256, Own = Px - 2, Magic = 0x4C495447;
    /// <summary>How wide a tile's pixel is on the ground (m).</summary>
    public static double Cell(double radius, int level) => radius * Math.PI / Own / (1L << level);
    /// <summary>The finest level there is: pixels of a block (a giant's clouds have no such detail).</summary>
    public static int Finest(PlanetDef d) => d.Kind == PlanetKind.Gas ? 6 : Math.Clamp((int)Math.Ceiling(Math.Log2(d.GameRadius * Math.PI / Own / 1.3)), 0, 14);

    /// <summary>Near a pole the lines of longitude run together: a tile of that row is 2 to this many of the level's steps wide, so that its pixels stay about as wide as high (and a few tiles go round the pole, not thousands).</summary>
    public static int Wide(int level, int ty) { long rows = 1L << level; double s = Math.Sin(Math.Min(Math.PI / 2, (Math.Min(ty, rows - 1 - ty) + 1) * Math.PI / rows)); return Math.Clamp((int)Math.Floor(1e-9 - Math.Log2(s)), 0, level); }
    /// <summary>One more when tiles are painted another way: those kept on disk (GroundTiles) are painted again then.</summary>
    public const int Drawn = 2;

    static readonly Dictionary<string, (int r, int g, int b)> biomeCol = new()
    {
        ["Ocean"] = (28, 74, 138), ["Deep Ocean"] = (18, 48, 102), ["Warm Ocean"] = (34, 112, 158), ["Kelp Forest"] = (26, 88, 116), ["Coral Reef"] = (52, 142, 160), ["Frozen Ocean"] = (170, 198, 220),
        ["Plains"] = (120, 166, 84), ["Flower Meadow"] = (142, 176, 98), ["Forest"] = (66, 122, 58), ["Birch Forest"] = (94, 144, 82), ["Lush Forest"] = (52, 128, 66), ["Cherry Grove"] = (206, 150, 172), ["Swamp"] = (84, 102, 62),
        ["Jungle"] = (44, 122, 40), ["Bamboo Jungle"] = (88, 146, 48), ["Tropical Island"] = (84, 160, 80), ["Taiga"] = (62, 100, 80), ["Old Growth Taiga"] = (52, 86, 64), ["Snowy Taiga"] = (166, 186, 182), ["Snowy Plains"] = (224, 232, 238),
        ["Snowy Peaks"] = (236, 240, 246), ["Glacier Peaks"] = (198, 220, 236), ["Savanna"] = (168, 160, 82), ["Desert"] = (216, 198, 136), ["Oasis"] = (104, 158, 84), ["Badlands"] = (186, 104, 60), ["Red Canyon"] = (170, 84, 52),
        ["Mountains"] = (128, 130, 128), ["Stony Shore"] = (138, 138, 134), ["Beach"] = (222, 210, 160), ["Tropical Beach"] = (236, 222, 170), ["Volcano"] = (72, 58, 58),
        ["Dark Plains"] = (74, 72, 76), ["Dust Plains"] = (138, 134, 130), ["Highlands"] = (170, 168, 162), ["Red Desert"] = (156, 94, 64), ["Ice Plains"] = (206, 222, 236), ["Ice Uplands"] = (176, 204, 230), ["Dry Ice Cap"] = (232, 240, 246), ["Nitrogen Plains"] = (238, 222, 214), ["Sulphur Plains"] = (214, 190, 70), ["Tholin Dunes"] = (116, 66, 30), ["Methane Sea"] = (34, 22, 14), ["Methane Shore"] = (142, 88, 46),
        ["Tar Flats"] = (30, 26, 26), ["Graphite Plains"] = (62, 64, 70), ["Iron Plains"] = (146, 142, 138), ["Comet Crust"] = (58, 52, 50), ["Geyser Field"] = (240, 246, 250),
    };

    /// <summary>Paints one tile: its colours (RGBA), how high it is there (m over the sea's level) and what kind of land (TerrainGen.BNM; 255: none).</summary>
    public static void Tile(PlanetDef d, int level, int tx, int ty, byte[] px, short[] high, byte[] land)
    {
        int k2 = 1 << Wide(level, ty); double step = Math.PI / (1L << level) / Own, stepX = step * k2, lat0 = Math.PI / 2 - ty * step * Own, lon0 = -Math.PI + tx * stepX * Own;
        if (d.Kind == PlanetKind.Gas)
        {
            for (int j = 0; j < Px; j++) for (int i = 0; i < Px; i++)
                {
                    V3 u = Dir(lat0 - (j - .5) * step, lon0 + (i - .5) * stepX); var (r, g, b) = Orrery.Giant(d, Math.Asin(Math.Clamp(u.Y, -1, 1)), u.X * 1000, u.Y * 1000, u.Z * 1000); int k = j * Px + i; Put(px, k, r, g, b); high[k] = 0; land[k] = 255;
                }
            return;
        }
        double cell = World.R * step; const int N = Px + 2; var h = new float[N * N]; var top = new ushort[N * N]; var kind = new byte[N * N]; var wet = new bool[N * N];
        for (int j = 0; j < N; j++) for (int i = 0; i < N; i++)
            {
                V3 u = Dir(lat0 - (j - 1.5) * step, lon0 + (i - 1.5) * stepX); TerrainGen.Terrain(u.X, u.Y, u.Z, cell); int k = j * N + i; h[k] = (float)TerrainGen.gH; top[k] = (ushort)TerrainGen.gT; kind[k] = (byte)TerrainGen.gB; wet[k] = TerrainGen.gT == World.SeaId || !double.IsNaN(Lakes.gLS) && Lakes.gLS >= TerrainGen.gH;
            }
        bool sea = d.Sea > 0 || d.Lakes > 0, tar = d.Lakes > 0; double most = Math.Max(60, d.Mountains * d.High);
        double steep = Math.Pow(Math.Clamp(cell / 6, 1, 1e4), .42); // (from far off slopes are averaged flat: drawn steeper the farther, or a mountain range could not be told from a plain)
        for (int j = 0; j < Px; j++)
        {
            double la = lat0 - (j - .5) * step, polar = M.Sm(1.05, 1.35, Math.Abs(la)), sinLa = Math.Sin(la), across = Math.Max(1e-3, Math.Cos(lat0 - (j - .5) * step)) * cell * k2;
            for (int i = 0; i < Px; i++)
            {
                double lo = lon0 + (i - .5) * stepX, lightE = -.62 + (.62 + .877 * Math.Cos(lo)) * polar, lightN = .62 + (-.62 - .877 * sinLa * Math.Sin(lo)) * polar; int q = (j + 1) * N + i + 1, k = j * Px + i; double y = h[q]; var bc = kind[q] < TerrainGen.BNM.Length && biomeCol.TryGetValue(TerrainGen.BNM[kind[q]], out var c0) ? c0 : (110, 110, 110); double r, g, b;
                double dx = (h[q + 1] - h[q - 1]) / (2 * across), dy = (h[q - N] - h[q + N]) / (2 * cell); // (up to the east, up to the north)
                bool under = sea && y < 0; if (under && kind[q] == 23) { double relief = Light(dx, dy, steep * .12, lightE, lightN); (r, g, b) = (206 * relief, 222 * relief, 234 * relief); } // (sea ice, whatever the sea's floor is under it)
                else if (under)
                {
                    double deep = Math.Clamp(-y / Math.Max(40, most * .5), 0, 1), s = Math.Sqrt(deep); (r, g, b) = tar ? (52 - 24 * s, 34 - 16 * s, 20 - 10 * s) : (64 - 48 * s, 146 - 102 * s, 178 - 76 * s); double relief = Light(dx, dy, steep * .5, lightE, lightN); r *= .75 + .25 * relief; g *= .75 + .25 * relief; b *= .75 + .25 * relief;
                }
                else if (wet[q]) (r, g, b) = tar ? (40, 26, 16) : (48, 112, 166);
                else
                {
                    var tc = Blocks.TileColor(top[q]); const double Own2 = .4; double t0 = tc[0], t1 = tc[1], t2 = tc[2]; if (kind[q] == 19 && cell > 3) { var pz = Blocks.TileColor(Blocks.Podzol); var gz = Blocks.TileColor(Blocks.TaigaGrass); (t0, t1, t2) = (gz[0] + (pz[0] - gz[0]) * .8, gz[1] + (pz[1] - gz[1]) * .8, gz[2] + (pz[2] - gz[2]) * .8); } /* (podzol in patches: from afar what they and the grass make together, or it would be brown up close and green beside it) */ (r, g, b) = (bc.Item1 + (t0 - bc.Item1) * Own2, bc.Item2 + (t1 - bc.Item2) * Own2, bc.Item3 + (t2 - bc.Item3) * Own2); double lit = Light(dx, dy, steep, lightE, lightN) * (.94 + .16 * Math.Clamp(y / most, 0, 1)); r *= lit; g *= lit; b *= lit;
                }
                Put(px, k, r, g, b); high[k] = (short)Math.Clamp(y, -32000, 32000); land[k] = kind[q];
            }
        }
    }
    static V3 Dir(double lat, double lon) => new(Math.Cos(lat) * Math.Sin(lon), Math.Sin(lat), Math.Cos(lat) * Math.Cos(lon));
    /// <summary>How bright a slope is (1: level ground) with the light from the north west, as on any map; round a pole, where that is another way at each step, from one side of it all.</summary>
    static double Light(double east, double north, double steep, double fromE, double fromN) { double x = -east * steep, y = -north * steep, l = Math.Sqrt(x * x + y * y + 1); return Math.Clamp((x * fromE + y * fromN + 1) / l * .86 + .14, .3, 1.45); }
    static void Put(byte[] px, int k, double r, double g, double b) { k *= 4; px[k] = (byte)Math.Clamp(r, 0, 255); px[k + 1] = (byte)Math.Clamp(g, 0, 255); px[k + 2] = (byte)Math.Clamp(b, 0, 255); px[k + 3] = 255; }

    static PlanetDef Read(string def) => PlanetDef.Load(System.Text.Json.Nodes.JsonNode.Parse(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(def))));
    public static string Write(PlanetDef d) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(d.Save().ToJsonString()));
    static void Begin(PlanetDef d) { if (d.Kind == PlanetKind.Gas) Noise.SeedNoise(d.Seed); else World.InitWorldData(0, 0, d, true); }

    /// <summary>--groundtiles: "P no planet" on the input: that planet from now on; "T level x y": paint that. Each comes out as Magic, no, level, x, y, then its colours, heights and kinds of land.</summary>
    public static int Serve()
    {
        using var to = Console.OpenStandardOutput(); Console.SetOut(TextWriter.Null); var work = new BlockingCollection<(int level, int x, int y)>(); PlanetDef d = null; int no = 0; using var turn = new ReaderWriterLockSlim();
        void Paint()
        {
            var px = new byte[Px * Px * 4]; var h = new short[Px * Px]; var l = new byte[Px * Px]; var o = new byte[20 + Px * Px * 7];
            foreach (var (level, x, y) in work.GetConsumingEnumerable())
            {
                turn.EnterReadLock(); try
                {
                    try { Tile(d, level, x, y, px, h, l); } catch { Array.Clear(px); }
                    Buffer.BlockCopy(new[] { Magic, no, level, x, y }, 0, o, 0, 20); Buffer.BlockCopy(px, 0, o, 20, px.Length); Buffer.BlockCopy(h, 0, o, 20 + px.Length, h.Length * 2); Buffer.BlockCopy(l, 0, o, 20 + px.Length + h.Length * 2, l.Length);
                }
                finally { turn.ExitReadLock(); }
                lock (to) { to.Write(o); to.Flush(); }
            }
        }
        for (int i = 0; i < Hands; i++) new Thread(Paint) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
        try
        {
            while (Console.In.ReadLine() is { } line)
            {
                var a = line.Split(' '); if (a[0] == "P") { while (work.TryTake(out _)) { } turn.EnterWriteLock(); try { d = Read(a[2]); no = int.Parse(a[1]); Begin(d); } finally { turn.ExitWriteLock(); } } else if (a[0] == "T") work.Add((int.Parse(a[1]), int.Parse(a[2]), int.Parse(a[3])));
            }
        }
        catch (IOException) { }
        return 0;
    }
    /// <summary>How many paint at once: the game goes on beside them (with the map open it draws no world, and they give way to it).</summary>
    public static int Hands => Math.Clamp(Environment.ProcessorCount * 3 / 4, 1, 16);

    /// <summary>--groundtile planet level x y file.png [across down]: some of them side by side, and how long each took.</summary>
    public static int Try(string[] a)
    {
        var d = Universe.Find(a[0], out _); Begin(d); int l = int.Parse(a[1]), x = int.Parse(a[2]), y = int.Parse(a[3]), nx = a.Length > 5 ? int.Parse(a[5]) : 1, ny = a.Length > 6 ? int.Parse(a[6]) : 1; var all = new byte[nx * Own * ny * Own * 4]; double ms = 0;
        Parallel.For(0, nx * ny, new ParallelOptions { MaxDegreeOfParallelism = Hands }, n =>
        {
            var px = new byte[Px * Px * 4]; var t = System.Diagnostics.Stopwatch.StartNew(); Tile(d, l, x + n % nx, y + n / nx, px, new short[Px * Px], new byte[Px * Px]); lock (all) ms += t.Elapsed.TotalMilliseconds; for (int j = 0; j < Own; j++) Buffer.BlockCopy(px, ((j + 1) * Px + 1) * 4, all, ((n / nx * Own + j) * nx * Own + n % nx * Own) * 4, Own * 4);
        });
        Png.Write(a[4], all, nx * Own, ny * Own, false, false); Console.WriteLine($"GROUNDTILE {a[0]} level {l} of {Finest(d)}: {nx * ny} tiles, {ms / nx / ny:0} ms each, {Cell(d.GameRadius, l):0.0} m a pixel"); return 0;
    }
}
