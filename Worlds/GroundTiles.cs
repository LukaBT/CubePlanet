using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;

namespace CubePlanet;

/// <summary>
/// The pictures of the ground for the map (UI/MapGround.cs) and the menus' planet (UI/Menu.cs), asked for as they are looked at: painted by another run of the game (<see cref="GroundPaint"/>), what is in the middle and coarse first, kept on the graphics card till others need the room. One planet at a time is painted,
/// the one looked at before any other in view. Each body's first two, all of it from far off, are kept on disk: whatever body comes into view has its ground at once.
/// </summary>
public static class GroundTiles
{
    readonly record struct Key(int Body, int Level, int X, int Y);
    static readonly Dictionary<Key, int> layerOf = new(); static readonly HashSet<Key> asked = new(); static readonly Key[] keyOf = new Key[Gpu.TileLayers]; static readonly int[] used = new int[Gpu.TileLayers]; static readonly double[] born = new double[Gpu.TileLayers];
    static readonly short[][] high = new short[Gpu.TileLayers][]; static readonly byte[][] land = new byte[Gpu.TileLayers][]; static int full, frame; static readonly List<(double first, Key key)> wants = new();
    /// <summary>The bodies seen so far: what each is made of (as the painter is told), its number, its picture from far off.</summary>
    static readonly Dictionary<PlanetDef, int> numbers = new(ReferenceEqualityComparer.Instance); static readonly Dictionary<string, int> bodies = new(); static readonly List<Body> all = new();
    sealed class Body { public string Def, File; public byte[] Far = new byte[FarW * FarH * 4]; public int Halves; public volatile bool Read; }
    /// <summary>The one drawn now, the one looked at, the one being painted.</summary>
    static int body = -1, main = -1, painted = -1;
    static Process run; static StreamWriter to; static readonly ConcurrentQueue<byte[]> came = new(); static readonly ConcurrentBag<byte[]> spare = new(); static double lastUse; static int failed;
    /// <summary>Is there a graphics card to draw them (the tests have none)?</summary>
    public static bool On => Gpu.texFont != null;
    const int Room = 20 + GroundPaint.Px * GroundPaint.Px * 7, Kept = 600; public const int FarW = GroundPaint.Own, FarH = GroundPaint.Own / 2;

    /// <summary>A frame of the map, or of a menu with a planet, begins.</summary>
    public static void Begin() { frame++; lastUse = Renderer.NowMs; wants.Clear(); body = main = -1; Gpu.MakeTiles(); }
    /// <summary>What is asked for from here on is this body's; first: it is the one looked at.</summary>
    public static void Of(PlanetDef d, bool first) { body = Number(d); if (first) main = body; }
    static int Number(PlanetDef d)
    {
        if (numbers.TryGetValue(d, out int no)) return no; if (numbers.Count > 2000) numbers.Clear(); string def = GroundPaint.Write(d);
        if (!bodies.TryGetValue(def, out no))
        {
            bodies[def] = no = all.Count; var b = new Body { Def = def, File = Path.Combine(SkyMaps.Dir, SkyMaps.Key(d, $"ground {GroundPaint.Drawn}|{GroundPaint.Px}|")) }; all.Add(b); int n = no;
            Aside(() => { try { for (int x = 0; x < 2; x++) if (Load($"{b.File}_{x}.ground") is { } t) { Buffer.BlockCopy(new[] { GroundPaint.Magic, n, 0, x, 0 }, 0, t, 0, 20); came.Enqueue(t); } } catch { try { for (int x = 0; x < 2; x++) File.Delete($"{b.File}_{x}.ground"); } catch { } } b.Read = true; }); // (one that can't be read is painted again)
        }
        return numbers[d] = no;
    }
    /// <summary>On a thread of its own: behind all the ground being made round the player (after a jump, a world just opened) it would wait for many seconds, and the map with it.</summary>
    internal static Task Aside(Action act) => Task.Factory.StartNew(act, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    static byte[] Load(string f) { if (!File.Exists(f)) return null; if (!spare.TryTake(out var b)) b = new byte[Room]; using var z = new DeflateStream(File.OpenRead(f), CompressionMode.Decompress); z.ReadExactly(b, 20, Room - 20); return b; }
    static void Save(string f, byte[] b)
    {
        try
        {
            if (File.Exists(f)) return; Directory.CreateDirectory(SkyMaps.Dir); string tmp = f + "." + Environment.ProcessId; using (var z = new DeflateStream(File.Create(tmp), CompressionLevel.Fastest)) z.Write(b, 20, Room - 20); File.Move(tmp, f, true);
            var old = new DirectoryInfo(SkyMaps.Dir).GetFiles("*.ground"); if (old.Length > Kept) foreach (var o in old.OrderBy(q => q.LastWriteTimeUtc).Take(old.Length - Kept)) o.Delete();
        }
        catch { } // (only to save the time of painting it again)
    }
    /// <summary>All of a body small (RGBA, FarW x FarH), for one that is a small ball on the map; null: not painted yet.</summary>
    public static byte[] Far(PlanetDef d) { if (!On) return null; int was = body; body = Number(d); var b = all[body]; if (b.Halves != 3) for (int x = 0; x < 2; x++) Want(0, x, 0, -9); body = was; return b.Halves == 3 ? b.Far : null; }
    static void Halve(Body b, byte[] t, int x)
    {
        for (int j = 0; j < FarH; j++) for (int i = 0; i < FarW / 2; i++) for (int c = 0; c < 4; c++) { int q = 20 + ((j * 2 + 1) * GroundPaint.Px + i * 2 + 1) * 4 + c, w = GroundPaint.Px * 4; b.Far[(j * FarW + x * FarW / 2 + i) * 4 + c] = (byte)(t[q] + t[q + 4] + t[q + w] + t[q + w + 4] >> 2); }
        b.Halves |= 1 << x;
    }
    static void Start()
    {
        Stop(); if (failed > 3) return; var p = new ProcessStartInfo(Environment.ProcessPath, new[] { "--groundtiles" }) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, WorkingDirectory = AppContext.BaseDirectory }; var q = run = Process.Start(p); to = q.StandardInput; try { q.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
        new Thread(() =>
        {
            try { var s = q.StandardOutput.BaseStream; while (true) { if (!spare.TryTake(out var b)) b = new byte[Room]; s.ReadExactly(b); if (BitConverter.ToInt32(b, 0) != GroundPaint.Magic) break; came.Enqueue(b); } } catch { } // (it is gone)
        }) { IsBackground = true, Name = "map ground" }.Start();
    }
    /// <summary>The painter away (the map is closed; it goes by itself when the game does).</summary>
    public static void Stop() { if (run == null) return; try { to?.Close(); if (!run.WaitForExit(50)) run.Kill(); } catch { } run = null; to = null; painted = -1; asked.Clear(); }
    /// <summary>Each frame of the game: a while after the map was closed its painter is not needed.</summary>
    public static void Idle() { if (run != null && Renderer.NowMs - lastUse > 60000) Stop(); }

    /// <summary>The layer a tile is in and how far it has come up (0 to 1); -1: not painted yet.</summary>
    public static int Get(int level, int x, int y, out float shown)
    {
        shown = 0; if (!layerOf.TryGetValue(new(body, level, x, y), out int l)) return -1; used[l] = frame; shown = (float)Math.Clamp((Renderer.NowMs - born[l]) / 180, 0, 1); return l;
    }
    /// <summary>This one would be seen now; the smaller first the sooner.</summary>
    public static void Want(int level, int x, int y, double first) { if (Loading.On && level > 0) return; /* (a world is being made: that first) */ var k = new Key(body, level, x, y); if (all[body].Read && !asked.Contains(k) && !layerOf.ContainsKey(k)) wants.Add((first, k)); }
    /// <summary>The frame's end: what has been painted goes to the graphics card, what is wanted most to the painter.</summary>
    public static void End()
    {
        while (Gpu.TileRoom > 0 && came.TryDequeue(out var b))
        {
            var k = new Key(BitConverter.ToInt32(b, 4), BitConverter.ToInt32(b, 8), BitConverter.ToInt32(b, 12), BitConverter.ToInt32(b, 16)); asked.Remove(k); if (layerOf.ContainsKey(k)) { spare.Add(b); continue; } if (k.Level == 0 && k.Body < all.Count) { var o = all[k.Body]; Halve(o, b, k.X); if (o.Read) { var copy = (byte[])b.Clone(); string f = $"{o.File}_{k.X}.ground"; Aside(() => Save(f, copy)); } } int l = full < Gpu.TileLayers ? full++ : -1;
            if (l < 0) { l = 0; for (int i = 1; i < Gpu.TileLayers; i++) if (used[i] < used[l]) l = i; layerOf.Remove(keyOf[l]); }
            const int N = GroundPaint.Px * GroundPaint.Px; keyOf[l] = k; layerOf[k] = l; used[l] = frame; born[l] = Renderer.NowMs; Buffer.BlockCopy(b, 20 + N * 4, high[l] ??= new short[N], 0, N * 2); Buffer.BlockCopy(b, 20 + N * 6, land[l] ??= new byte[N], 0, N); Gpu.PutTile(l, b, 20, spare.Add); Painted++;
        }
        if (run is { HasExited: true }) { failed++; Stop(); } if (wants.Count == 0) return; wants.Sort((a, b) => a.first.CompareTo(b.first)); int most = GroundPaint.Hands * 2;
        // (which body: the one looked at; the others when nothing of it is missing, one after the other)
        int next = wants.Any(w => w.key.Body == main) ? main : asked.Count == 0 || painted < 0 ? wants[0].key.Body : painted; if (next != painted || run == null) { try { if (run == null) Start(); if (run == null) return; asked.Clear(); painted = next; to.WriteLine($"P {next} {all[next].Def}"); } catch { failed++; Stop(); return; } }
        try { bool any = false; foreach (var (_, k) in wants) { if (asked.Count >= most) break; if (k.Body != painted || !asked.Add(k)) continue; to.WriteLine($"T {k.Level} {k.X} {k.Y}"); any = true; } if (any) to.Flush(); } catch { failed++; Stop(); }
    }
    /// <summary>How many have been painted, and how many are still being (tests, benches).</summary>
    public static int Painted; public static int Waiting => asked.Count;

    /// <summary>How high it is there (m) and what kind of land, from the finest picture there is of it; a direction of the body's own axes.</summary>
    public static (double high, string land)? At(PlanetDef of, V3 d)
    {
        int no = Number(of); double lat = OrbitPlan.Lat(d), lon = OrbitPlan.Lon(d); for (int level = 14; level >= 0; level--)
        {
            double step = Math.PI / (1L << level), y = (Math.PI / 2 - lat) / step; int ty = (int)Math.Min(y, (1L << level) - 1), wide = GroundPaint.Wide(level, ty); double x = (lon + Math.PI) / step / (1 << wide); int tx = (int)Math.Min(x, ((2L << level) >> wide) - 1); if (!layerOf.TryGetValue(new(no, level, tx, ty), out int l)) continue;
            int k = (1 + (int)Math.Clamp((y - ty) * GroundPaint.Own, 0, GroundPaint.Own - 1)) * GroundPaint.Px + 1 + (int)Math.Clamp((x - tx) * GroundPaint.Own, 0, GroundPaint.Own - 1); byte b = land[l][k]; return (high[l][k], b < TerrainGen.BNM.Length ? TerrainGen.BNM[b] : null);
        }
        return null;
    }
}
