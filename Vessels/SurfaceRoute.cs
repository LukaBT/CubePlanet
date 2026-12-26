namespace CubePlanet;

/// <summary>
/// The ground as somebody travelling over it finds it (VESSELS.md section 90): the top of what is there, grown or built, wherever on the body it is; a way over it for something that rolls or floats
/// (<see cref="Route"/>), and a straight run of level ground for something that needs speed to fly (<see cref="Strip"/>). Both are looked for a few milliseconds at a time.
/// </summary>
public static class Surface
{
    /// <summary>The top of what stands under a direction (m from the body's middle), or of the liquid there; how deep that is; blocked: built or grown higher than it looks for.</summary>
    public struct Spot { public double Top, Depth; public bool Wet, Blocked; }
    /// <summary>How far over the ground it begins to look (m).</summary>
    const int Over = 10;
    public static Spot At(V3 d)
    {
        TerrainGen.Terrain(d.X, d.Y, d.Z, 0); double h = TerrainGen.gH, level = !double.IsNaN(Lakes.gLS) && Lakes.gLS > h ? Lakes.gLS : h < 0 ? 0 : double.NaN, from = R + Math.Floor(Math.Max(h, double.IsNaN(level) ? h : level)) + Over + .43; var s = new Spot(); int more = 0; for (int k = 4; k > 0 && more == 0; k--) if (Touched(d * (from + 16 * k - 8))) more = 16 * k; from += more; // (where something is built, from over it)
        for (int i = 0; i < Over + more + 14; i++)
        {
            double r = from - i; V3 q = d * r; if (Collision.TerrainSolidAt(q.X, q.Y, q.Z)) { if (i == 0) s.Blocked = true; double lo = r, hi = r + 1; for (int k = 0; k < 5; k++) { double m = (lo + hi) / 2; V3 p = d * m; if (Collision.TerrainSolidAt(p.X, p.Y, p.Z)) lo = m; else hi = m; } s.Top = hi; return s; }
            if (LIQ[GetAt(q.X, q.Y, q.Z)]) { s.Wet = true; s.Top = r; s.Depth = Math.Max(0, r - R - h); return s; }
        }
        s.Top = R + h; return s;
    }
    /// <summary>The same, quicker where nothing is built and nobody is near: from the terrain itself (what grows there left out).</summary>
    public static Spot Quick(V3 d)
    {
        TerrainGen.Terrain(d.X, d.Y, d.Z, 0); double h = TerrainGen.gH, level = !double.IsNaN(Lakes.gLS) && Lakes.gLS > h ? Lakes.gLS : h < 0 ? 0 : double.NaN, up = double.IsNaN(level) ? h : level;
        for (int i = -1; i <= 4; i++) if (Touched(d * (R + up + i * 14 + .5))) return At(d); return double.IsNaN(level) ? new Spot { Top = R + Math.Floor(h + .5) } : new Spot { Top = R + level, Wet = true, Depth = level - h };
    }
    static bool Touched(V3 q) { int b = P2b(q.X, q.Y, q.Z); if (b < 0) return false; long k = ck(b, PF, PX >> 5, PY >> 5, PZ >> 5); if (chunkMap.ContainsKey(k)) return true; lock (EditLock) return ecount.TryGetValue(k, out int n) && n > 0 || WorldSave.IsSaved(k); }
    /// <summary>Along the ground from d so many metres towards the unit vector t (level there).</summary>
    public static V3 Go(V3 d, V3 t, double m) => M.Nrm(d * Math.Cos(m / R) + t * Math.Sin(m / R));
    public static V3 Level(V3 v, V3 up) => v - up * M.Dot(v, up);
    /// <summary>The way from one place to another along the ground, and how far (m).</summary>
    public static (V3 way, double far) To(V3 from, V3 to)
    {
        V3 a = M.Nrm(from), b = M.Nrm(to), t = Level(b, a); double l = t.Len; return (l > 1e-12 ? t / l : new V3(), Math.Atan2(l, M.Dot(a, b)) * R);
    }
    /// <summary>The highest ground from d on over the next len metres (m over the sea; trees and what else grows not counted).</summary>
    public static double Highest(V3 d, V3 t, double len, double step) { double most = 0; for (double s = 0; s <= len; s += step) most = Math.Max(most, LandingSite.Ground(Go(d, t, s)).h); return most; }
}

/// <summary>A way over the ground from place to place for what rolls (level, dry) or floats (deep enough): A* over a grid of cells.</summary>
public sealed class Route
{
    public readonly bool Water; public readonly double Cell; readonly double need, most; readonly V3 o, e, n; readonly (int i, int j) goal; readonly bool lost;
    readonly Dictionary<(int, int), (bool ok, double top)> seen = new(); readonly Dictionary<(int, int), (double g, (int, int) from)> best = new(); readonly PriorityQueue<(int i, int j), double> open = new(); readonly HashSet<(int, int)> done = new();
    /// <summary>0: still looking, 1: there is one, -1: there is none (or it is too long a way round).</summary>
    public int Found; public List<V3> Way; public double Length, Moved; const int Most = 60000;

    /// <param name="need">Floating: how deep the water has to be. Rolling: how wide it is.</param>
    public Route(V3 from, V3 to, bool water, double cell, double need, HashSet<V3> bad = null)
    {
        most = water ? .6 : .4; Water = water; Cell = cell; this.need = need; o = M.Nrm(from); var (t, far) = Surface.To(from, to); e = t.Len2 > 0 ? t : M.Nrm(M.Cross(o, Math.Abs(o.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))); n = M.Cross(o, e);
        if (far > R * .9) { lost = true; Found = -1; return; } if (bad != null) foreach (V3 b in bad) seen[Of(b)] = (false, 0);
        // where it ends: the nearest cell it can stand on round the place asked for
        var g0 = Of(to); double reach = water ? 1500 : 40; bool any = false; for (int k = 0; k * cell <= reach && !any; k++) { double near = 1e18; for (int i = -k; i <= k; i++) for (int j = -k; j <= k; j++) { if (Math.Max(Math.Abs(i), Math.Abs(j)) != k) continue; var c = (g0.i + i, g0.j + j); if (i * i + j * j < near && Look(c).ok) { near = i * i + j * j; goal = c; any = true; } } if (any) Moved = Math.Sqrt(near) * cell; }
        if (!any) { lost = true; Found = -1; return; } best[(0, 0)] = (0, (0, 0)); seen[(0, 0)] = (true, Surface.At(o).Top); open.Enqueue((0, 0), 0);
    }
    public V3 Dir((int i, int j) c) => M.Nrm(o + e * (c.i * Cell / R) + n * (c.j * Cell / R));
    (int i, int j) Of(V3 d) { d = M.Nrm(d); double k = R / Math.Max(1e-6, M.Dot(d, o)); return ((int)Math.Round(M.Dot(d, e) * k / Cell), (int)Math.Round(M.Dot(d, n) * k / Cell)); }
    (bool ok, double top) Look((int i, int j) c, bool exact = false)
    {
        if (!exact && seen.TryGetValue(c, out var q)) return q; V3 d = Dir(c); var m = exact ? Surface.At(d) : Surface.Quick(d); bool ok = Good(m); double w = Water ? Cell * .42 : Math.Max(need / 2, Cell * .4) / 1.0;
        for (int k = 0; k < 8 && ok; k += Water ? 2 : 1) { double a = k * Math.PI / 4 + (Water ? .3 : 0); V3 at = M.Nrm(d + (e * Math.Cos(a) + n * Math.Sin(a)) * (w / R)); var s = exact ? Surface.At(at) : Surface.Quick(at); ok = Good(s) && Math.Abs(s.Top - m.Top) < most; }
        return seen[c] = (ok, m.Top);
    }
    bool Good(in Surface.Spot s) => !s.Blocked && (Water ? s.Wet && s.Depth >= need : !s.Wet);
    bool Step((int i, int j) a, (int i, int j) b, out double up)
    {
        var p = Look(a); var q = Look(b); up = q.top - p.top; if (!q.ok || !p.ok || Math.Abs(up) > most) return false; if (a.i != b.i && a.j != b.j) return Look((a.i, b.j)).ok && Look((b.i, a.j)).ok; return true;
    }
    Task job;
    /// <summary>Waits for it so many ms (it is looked for on a thread of its own); false: still not through.</summary>
    public bool Work(double ms) { if (Found == 0) { job ??= Task.Run(Search); job.Wait((int)Math.Ceiling(ms)); } return Found != 0; }
    void Search()
    {
        while (open.Count > 0)
        {
            var c = open.Dequeue(); if (!done.Add(c)) continue; if (c == goal)
            {   // looked at from the terrain so far: now block by block, what grows there too; where that is in the way it looks again
                if (Finish()) return; best.Clear(); done.Clear(); open.Clear(); best[(0, 0)] = (0, (0, 0)); open.Enqueue((0, 0), 0); if (++again > 40) break; continue;
            } if (done.Count > Most) break; double g = best[c].g;
            for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++)
                {
                    if (i == 0 && j == 0) continue; var b = (c.i + i, c.j + j); if (done.Contains(b) || !Step(c, b, out double up)) continue; double ng = g + Math.Sqrt(i * i + j * j) * Cell; if (best.TryGetValue(b, out var was) && was.g <= ng) continue; best[b] = (ng, c);
                    double di = b.Item1 - goal.i, dj = b.Item2 - goal.j; open.Enqueue(b, ng + 1.3 * Cell * Math.Sqrt(di * di + dj * dj));
                }
        }
        Found = -1;
    }
    int again;
    bool Finish()
    {
        var l = new List<(int i, int j)>(); for (var c = goal; ; c = best[c].from) { l.Add(c); if (c == (0, 0)) break; } l.Reverse(); if (!Water) { bool clear = true; foreach (var q in l) if (q != (0, 0) && checkedCells.Add(q) && !Look(q, true).ok) clear = false; if (!clear) return false; }
        // corners only: straight on as long as that can be gone too
        var w = new List<V3>(); int at = 0; while (at < l.Count - 1) { int far = at + 1; for (int k = Math.Min(l.Count - 1, at + 60); k > at + 1; k--) if (Straight(l[at], l[k])) { far = k; break; } at = far; w.Add(Dir(l[at])); } if (w.Count == 0) w.Add(Dir(goal));
        Way = w; V3 p = o; foreach (V3 q in w) { Length += Surface.To(p, q).far; p = q; } Volatile.Write(ref Found, 1); return true;
    }
    readonly HashSet<(int, int)> checkedCells = new();
    bool Straight((int i, int j) a, (int i, int j) b)
    {
        int m = 2 * Math.Max(Math.Abs(b.i - a.i), Math.Abs(b.j - a.j)); var last = a; for (int k = 1; k <= m; k++) { var c = ((int)Math.Round(a.i + (b.i - a.i) * (double)k / m), (int)Math.Round(a.j + (b.j - a.j) * (double)k / m)); if (c == last) continue; if (!Step(last, c, out _) ) return false; last = c; } return true;
    }
}

/// <summary>A straight run of level ground, natural or built, near a place: where something that needs speed to fly can come down (or take off).</summary>
public sealed class Strip
{
    readonly V3 mid; readonly double need, half; Task job; public int Found; /* 0: still looking, 1, -1 */ public V3 A, B; public double Length, Off;
    /// <summary>How far round the place it looks (m), and how finely.</summary>
    public const double Reach = 1500; const double Mesh = 12, Every = 8;
    public Strip(V3 place, double need, double half) { mid = M.Nrm(place); this.need = need; this.half = half; }
    public bool Work(double ms) { if (Found == 0) { job ??= Task.Run(() => { if (!Search()) Found = -1; }); job.Wait((int)Math.Ceiling(ms)); } return Found != 0; }
    /// <summary>How far on from d towards t the ground stays as high as it is at d, over the width it needs, up to most (m).</summary>
    public static double Run(V3 d, V3 t, double half, double most, double every = Every)
    {
        V3 c = M.Cross(d, t); double top = Surface.At(d).Top, s = 0; for (; s <= most; s += every) { V3 q = Surface.Go(d, t, s); for (int k = -1; k <= 1; k++) { var p = Surface.At(M.Nrm(q + c * (k * half / R))); if (p.Wet || p.Blocked || Math.Abs(p.Top - top) > .3) return Math.Max(0, s - every); } } return most;
    }
    bool Search()
    {
        // the tops of the ground round the place first, then every straight line of them that is level, the nearest first; what looks right is gone along closely
        V3 e0 = M.Nrm(M.Cross(mid, Math.Abs(mid.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))), n0 = M.Cross(mid, e0); int m = (int)(Reach / Mesh), w = 2 * m + 1; var top = new float[w * w]; V3 Dir(double i, double j) => M.Nrm(mid + (e0 * i + n0 * j) * (Mesh / R));
        Parallel.For(-m, m + 1, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 8) }, i => { for (int j = -m; j <= m; j++) { if (i * i + j * j > m * m) { top[(i + m) * w + j + m] = float.NaN; continue; } var s = Surface.Quick(Dir(i, j)); top[(i + m) * w + j + m] = s.Wet || s.Blocked ? float.NaN : (float)s.Top; } });
        var ways = new List<V3>(); V3 at = mid * (R + 1); if (BlockPos.TryAt(at.X, at.Y, at.Z, out var bp)) { var (x, _, z) = bp.Axes(); foreach (V3 a in new[] { x, z, x + z, x - z }) ways.Add(M.Nrm(Surface.Level(a, mid))); } for (int k = 0; k < 24; k++) { double a = k * Math.PI / 24; ways.Add(e0 * Math.Cos(a) + n0 * Math.Sin(a)); }
        int len = (int)(need / Mesh), tried = 0; var starts = new List<(int i, int j, int w, double d)>();
        for (int k = 0; k < ways.Count; k++)
        {
            double ci = M.Dot(ways[k], e0), cj = M.Dot(ways[k], n0); for (int i = -m; i <= m; i++) for (int j = -m; j <= m; j++)
                {
                    float h = top[(i + m) * w + j + m]; if (float.IsNaN(h)) continue; bool ok = true; for (int q = len; q >= 1 && ok; q -= 1) { int a = (int)Math.Round(i + ci * q), b = (int)Math.Round(j + cj * q); ok = Math.Abs(a) <= m && Math.Abs(b) <= m && Math.Abs(top[(a + m) * w + b + m] - h) < .3f; }
                    if (ok) starts.Add((i, j, k, new V3(i + ci * len / 2, j + cj * len / 2, 0).Len));
                }
        }
        foreach (var (i, j, k, d) in starts.OrderBy(q => q.d))
        {
            if (++tried > 1500) break; V3 a0 = Dir(i, j), t = M.Nrm(Surface.Level(ways[k], a0)); double f = Run(a0, t, half, need); if (f < need) continue;
            double more = Run(Surface.Go(a0, t, f), M.Nrm(Surface.Level(t, Surface.Go(a0, t, f))), half, 600); A = a0 * Surface.At(a0).Top; B = Surface.Go(a0, t, f + more) * Surface.At(a0).Top; Length = f + more; Off = d * Mesh; Volatile.Write(ref Found, 1); return true;
        }
        return false;
    }
}
