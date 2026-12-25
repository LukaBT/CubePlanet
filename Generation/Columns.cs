using System.Numerics;

namespace CubePlanet;

/// <summary>Per-chunk-column terrain cache (shared) and the per-thread cave-node / feature caches.</summary>
public static class Columns
{
    // ---------- column / cave caches ----------
    // caches are per thread (no locking); WGEN is bumped when a new world is created so every thread drops its old caches
    public static volatile int WGEN;
    [ThreadStatic] internal static int tlGen;
    [ThreadStatic] internal static Dictionary<long, double> tlNode;
    [ThreadStatic] internal static Dictionary<long, Feat> tlPlc, tlStc;
    internal static void TlSync() { if (tlNode == null || tlGen != WGEN) { tlNode = new(); tlPlc = new(); tlStc = new(); tlGen = WGEN; } }
    // the column cache is shared by all threads (the mesher on the main thread needs the same columns the workers just computed)
    internal static readonly System.Collections.Concurrent.ConcurrentDictionary<long, Col> colCache = new();
    internal static Dictionary<long, double> nodeCache { get { TlSync(); return tlNode; } }
    internal static Dictionary<long, Feat> PLC { get { TlSync(); return tlPlc; } }
    internal static Dictionary<long, Feat> STC { get { TlSync(); return tlStc; } }


    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)] public static Col ColsOf(Band B, int f, int cx, int cz)
    {
        long key = (((long)(B.b * 6 + f) * 1048576) + cx) * 1048576 + cz;
        if (colCache.TryGetValue(key, out var c)) return c;
        if (colCache.Count > 6000) colCache.Clear();
        c = new Col(); if (PlanetTerrain.Ocean) { c.ot = new float[CS * CS]; c.ob = new float[CS * CS]; }
        for (int z = 0; z < CS; z++)
            for (int x = 0; x < CS; x++)
            {
                V3 t = GpA(f, -PI / 4 + (cz * CS + z + .5) * B.d, -PI / 4 + (cx * CS + x + .5) * B.d, 1);
                Terrain(t.X, t.Y, t.Z, 0);
                int i = x + CS * z;
                c.h[i] = (float)gH; c.t[i] = (ushort)gT; c.f[i] = (ushort)gF; c.fd[i] = (byte)gFD; c.ice[i] = (ushort)gI; c.b[i] = (byte)gB;
                c.rs[i] = (float)Lakes.gLS; c.rn[i] = (float)Lakes.gLN;
                if (c.ot != null) { PlanetTerrain.Under(t, gH, out double ot, out double ob); c.ot[i] = (float)ot; c.ob[i] = (float)ob; if (ot > c.om) c.om = ot; }
                if (gH > c.hi) c.hi = gH; if (gH < c.lo) c.lo = gH;
            }
        // (its highest block is its lakes' water too: a chunk over the ground but under a deep lake's surface was taken for sky, and left empty)
        if (TerrainV >= 2) for (int i = 0; i < CS * CS; i++) if (c.rs[i] > c.hi) c.hi = c.rs[i];
        colCache[key] = c; return c;
    }
    // ---------- which chunks hold anything ----------
    static readonly System.Collections.Concurrent.ConcurrentDictionary<long, (float lo, float hi)> spans = new(); static int spanGen = -1;
    /// <summary>About how low and high the ground is in a chunk column (terrain version 3, whose mountains are kilometres high): its own columns' when they
    /// are made, else from five looks at it, with room for what they missed.</summary>
    static (float lo, float hi) Span(Band B, int f, int cx, int cz)
    {
        if (spanGen != WGEN) { spans.Clear(); spanGen = WGEN; } long key = (((long)(B.b * 6 + f) * 1048576) + cx) * 1048576 + cz; if (spans.TryGetValue(key, out var s)) return s; if (spans.Count > 60000) spans.Clear();
        float lo = 1e9f, hi = -1e9f; for (int k = 0; k < 5; k++) { double a = k == 0 ? 16 : (k & 1) * 32, b = k == 0 ? 16 : (k > 2 ? 1 : 0) * 32; V3 t = GpA(f, -PI / 4 + (cz * CS + a) * B.d, -PI / 4 + (cx * CS + b) * B.d, 1); Terrain(t.X, t.Y, t.Z, 4); lo = Math.Min(lo, (float)gH); hi = Math.Max(hi, (float)gH); }
        float more = 10 + (hi - lo) * .6f; return spans[key] = (lo - more, Math.Max(hi, 0) + more);
    }
    /// <summary>Can nothing of a chunk be seen, unless something was built or dug there: all sky, or stone under every cave? (rMin: how far from the centre it
    /// starts.) Such chunks are not made at all.</summary>
    public static bool Nothing(Band B, int f, int cx, int cy, int cz)
    {
        double rMin = B.inner + cy * CS; if (rMin > R + HMAX || rMin + CS < R - DEP) return true; if (TerrainV < 3) return rMin + CS <= R - CAVB - 2;
        if (cx < 0 || cz < 0 || cx >= B.fc || cz >= B.fc) return true; var (lo, hi) = Span(B, f, cx, cz); if (rMin > R + hi + 36) return true; if (rMin + CS > R + lo - CAVB - 2) return false;
        if (!PlanetTerrain.Ocean || rMin > R + PlanetTerrain.Highest(GpA(f, -PI / 4 + (cz * CS + 16) * B.d, -PI / 4 + (cx * CS + 16) * B.d, 1)) + 2) return true; var c = ColsOf(B, f, cx, cz); double floor = 1e9; foreach (float q in c.ob) floor = Math.Min(floor, q); return rMin > R + c.om + 2 || rMin + CS < R + floor - 4;
    }

    /// <summary>Is a chunk all sky, by what is known without making its column (<see cref="Nothing"/>'s sky half)? A ship in orbit asks what is round it all the time, and its answer was
    /// worked out from the whole ground under it: 8 ms for each new column, 15 for each new tile of lakes, so a stutter every second at 1.4 km/s.</summary>
    public static bool Sky(Band B, int f, int cx, int cy, int cz)
    {
        double rMin = B.inner + cy * CS; if (rMin > R + HMAX) return true; if (TerrainV < 3 || rMin < R || cx < 0 || cz < 0 || cx >= B.fc || cz >= B.fc) return false;
        return rMin > R + Span(B, f, cx, cz).hi + 36 && (!PlanetTerrain.Ocean || rMin > R + PlanetTerrain.Highest(GpA(f, -PI / 4 + (cz * CS + 16) * B.d, -PI / 4 + (cx * CS + 16) * B.d, 1)) + 2);
    }

    public static Col ColsPeek(Band B, int f, int cx, int cz) =>
        colCache.TryGetValue((((long)(B.b * 6 + f) * 1048576) + cx) * 1048576 + cz, out var c) ? c : null;
}
