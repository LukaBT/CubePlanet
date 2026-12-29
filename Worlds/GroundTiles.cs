using System.Collections.Concurrent;
using System.Diagnostics;

namespace CubePlanet;

/// <summary>
/// The pictures of the ground for the map (UI/MapGround.cs), asked for as the map looks at them: painted by another run of the game (<see cref="GroundPaint"/>), what is in the middle and coarse first, kept on the graphics card till others need the room. One planet at a time is painted;
/// those of the ones before stay.
/// </summary>
public static class GroundTiles
{
    readonly record struct Key(int Body, int Level, int X, int Y);
    static readonly Dictionary<Key, int> layerOf = new(); static readonly HashSet<Key> asked = new(); static readonly Key[] keyOf = new Key[Gpu.TileLayers]; static readonly int[] used = new int[Gpu.TileLayers]; static readonly double[] born = new double[Gpu.TileLayers];
    static readonly short[][] high = new short[Gpu.TileLayers][]; static readonly byte[][] land = new byte[Gpu.TileLayers][]; static int full, frame; static readonly List<(double first, Key key)> wants = new();
    static readonly Dictionary<string, int> bodies = new(); static int body = -1; static PlanetDef of; static Process run; static StreamWriter to; static readonly ConcurrentQueue<byte[]> came = new(); static readonly ConcurrentBag<byte[]> spare = new(); static double lastUse; static int failed;
    /// <summary>Is there a graphics card to draw them (the tests have none)?</summary>
    public static bool On => Gpu.texFont != null;
    const int Room = 20 + GroundPaint.Px * GroundPaint.Px * 7;

    /// <summary>A frame of the map that shows this body begins.</summary>
    public static void Begin(PlanetDef d)
    {
        frame++; lastUse = Renderer.NowMs; wants.Clear(); Gpu.MakeTiles(); if (ReferenceEquals(d, of) && run != null) return; string def = GroundPaint.Write(d); if (!bodies.TryGetValue(def, out int no)) bodies[def] = no = bodies.Count; of = d; if (no == body && run is { HasExited: false }) return;
        body = no; asked.Clear(); try { if (run is not { HasExited: false }) Start(); to.WriteLine($"P {no} {def}"); to.Flush(); } catch { Stop(); }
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
    public static void Stop() { if (run == null) return; try { to?.Close(); if (!run.WaitForExit(50)) run.Kill(); } catch { } run = null; to = null; body = -1; of = null; asked.Clear(); }
    /// <summary>Each frame of the game: a while after the map was closed its painter is not needed.</summary>
    public static void Idle() { if (run != null && Renderer.NowMs - lastUse > 60000) Stop(); }

    /// <summary>The layer a tile is in and how far it has come up (0 to 1); -1: not painted yet.</summary>
    public static int Get(int level, int x, int y, out float shown)
    {
        shown = 0; if (!layerOf.TryGetValue(new(body, level, x, y), out int l)) return -1; used[l] = frame; shown = (float)Math.Clamp((Renderer.NowMs - born[l]) / 180, 0, 1); return l;
    }
    /// <summary>This one would be seen now; the smaller first the sooner.</summary>
    public static void Want(int level, int x, int y, double first) { var k = new Key(body, level, x, y); if (!asked.Contains(k) && !layerOf.ContainsKey(k)) wants.Add((first, k)); }
    /// <summary>The frame's end: what has been painted goes to the graphics card, what is wanted most to the painter.</summary>
    public static void End()
    {
        while (Gpu.TileRoom > 0 && came.TryDequeue(out var b))
        {
            var k = new Key(BitConverter.ToInt32(b, 4), BitConverter.ToInt32(b, 8), BitConverter.ToInt32(b, 12), BitConverter.ToInt32(b, 16)); asked.Remove(k); if (layerOf.ContainsKey(k)) { spare.Add(b); continue; } int l = full < Gpu.TileLayers ? full++ : -1;
            if (l < 0) { l = 0; for (int i = 1; i < Gpu.TileLayers; i++) if (used[i] < used[l]) l = i; layerOf.Remove(keyOf[l]); }
            const int N = GroundPaint.Px * GroundPaint.Px; keyOf[l] = k; layerOf[k] = l; used[l] = frame; born[l] = Renderer.NowMs; Buffer.BlockCopy(b, 20 + N * 4, high[l] ??= new short[N], 0, N * 2); Buffer.BlockCopy(b, 20 + N * 6, land[l] ??= new byte[N], 0, N); Gpu.PutTile(l, b, 20, spare.Add); Painted++;
        }
        if (run is { HasExited: true }) { failed++; Stop(); } if (run == null || wants.Count == 0) return; wants.Sort((a, b) => a.first.CompareTo(b.first)); int most = GroundPaint.Hands * 2;
        try { bool any = false; foreach (var (_, k) in wants) { if (asked.Count >= most) break; if (!asked.Add(k)) continue; to.WriteLine($"T {k.Level} {k.X} {k.Y}"); any = true; } if (any) to.Flush(); } catch { failed++; Stop(); }
    }
    /// <summary>How many have been painted, and how many are still being (tests, benches).</summary>
    public static int Painted; public static int Waiting => asked.Count;

    /// <summary>How high it is there (m) and what kind of land, from the finest picture there is of it; a direction of the body's own axes.</summary>
    public static (double high, string land)? At(V3 d)
    {
        double lat = OrbitPlan.Lat(d), lon = OrbitPlan.Lon(d); for (int level = 14; level >= 0; level--)
        {
            double step = Math.PI / (1L << level), x = (lon + Math.PI) / step, y = (Math.PI / 2 - lat) / step; int tx = (int)Math.Min(x, (2L << level) - 1), ty = (int)Math.Min(y, (1L << level) - 1); if (!layerOf.TryGetValue(new(body, level, tx, ty), out int l)) continue;
            int k = (1 + (int)Math.Clamp((y - ty) * GroundPaint.Own, 0, GroundPaint.Own - 1)) * GroundPaint.Px + 1 + (int)Math.Clamp((x - tx) * GroundPaint.Own, 0, GroundPaint.Own - 1); byte b = land[l][k]; return (high[l][k], b < TerrainGen.BNM.Length ? TerrainGen.BNM[b] : null);
        }
        return null;
    }
}
