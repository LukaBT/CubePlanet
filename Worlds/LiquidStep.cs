namespace CubePlanet;

/// <summary>The cells a liquid moves through, as <see cref="LiquidStep"/> sees them: the planet's (WaterSim: band cells, a cell outside the
/// loaded chunks a wall) or a vessel's (VesselWater: its sparse grid, a ring's band wrapping round).</summary>
public interface ILiquidCells<C> where C : struct
{
    /// <summary>The cell is there (a planet cell in a loaded chunk).</summary>
    bool Ok(in C c);
    /// <summary>The cell through face <paramref name="face"/> (Cube order).</summary>
    C Next(in C c, int face);
    int Id(in C c);
    /// <summary>Its liquid's levels 1..8 (0: not liquid).</summary>
    int Level(in C c);
    /// <summary>Empty for liquid: air (or a plant the liquid washes away).</summary>
    bool Free(in C c);
    /// <summary>Sets its liquid to <paramref name="level"/> levels of <paramref name="liquid"/> (0: empty), the liquid round it woken.</summary>
    void Put(in C c, int level, int liquid);
    /// <summary>A move of <paramref name="units"/> levels out through <paramref name="face"/> (the planet's flow record).</summary>
    void Flowed(in C from, int face, int units);
    long Key(in C c);
    /// <summary>How high it is, in whole cells against the fall, comparable between <see cref="Comparable"/> cells (pressure).</summary>
    int Height(in C c);
    bool Comparable(in C a, in C b);
}

/// <summary>
/// One step of a liquid cell, the same on the planet (<see cref="WaterSim"/>) and on vessels (<see cref="VesselWater"/>): before, each had
/// its own rules, and a fix to one never reached the other. Each keeps its own schedule (the planet a few hundred cells a tick in a frame
/// budget, its sea and lava; a vessel its woken cells, its settled lake left alone, freezing and boiling with its rooms) and says which way
/// is down (the planet's -y; a ring's band outward; a ship's straight cells its felt gravity).
/// <para>In order: it falls (whole into an empty cell, into the same liquid below as much as fits; a heavier liquid changes places with a
/// lighter one under it). A full cell walled in on its sides only feels pressure: the highest surface of its connected body gives a level
/// to the lowest (U-tubes, pools joined under a wall). Else it runs toward the nearest drop along its layer (<see cref="Drop"/> cells, a
/// last level <see cref="LastDrop"/>), as much as fits a step; evens out with each side two or more levels lower (half the difference),
/// smooths a one-level step that goes on down; a one-level step across flat liquid gives a level to the nearest place two lower however
/// far (<see cref="Lower"/>: a lake levels to an eighth).</para>
/// </summary>
public static class LiquidStep
{
    /// <summary>How far (cells along its layer) a cell looks for a drop; a last level (a thin sheet's edge) looks further.</summary>
    public const int Drop = 4, LastDrop = 16;
    /// <summary>Most cells a pressure search visits.</summary>
    public const int PressCells = 256;
    /// <summary>The searches a caller allows in a step of many cells (pressure searches; level searches: their count, cells and time).</summary>
    public sealed class Budget
    {
        public int Press, Lower; public long LowerUntil; public readonly HashSet<long> NoLower = new();
        public const int LowerCells = 4096;
        /// <summary>A new step: <paramref name="press"/> pressure searches, <paramref name="lower"/> level searches within <paramref name="lowerMs"/>.</summary>
        public void Reset(int press, int lower, double lowerMs)
        {
            Press = press; Lower = lower; NoLower.Clear();
            LowerUntil = System.Diagnostics.Stopwatch.GetTimestamp() + (long)(lowerMs * System.Diagnostics.Stopwatch.Frequency / 1000);
        }
    }
    /// <summary>Level searches made and their time (Stopwatch ticks; the benches).</summary>
    public static long LowerCalls, ProfLower, DropCalls, ProfDrop, PressCalls, ProfPress;

    static class Buf<C> where C : struct
    {
        public static C[] Q = new C[(2 * LastDrop + 1) * (2 * LastDrop + 1)];
        public static readonly int[] Off = new int[Q.Length], First = new int[Q.Length]; public static readonly byte[] Seen = new byte[Q.Length];
        public static readonly HashSet<long> Set = new(); public static readonly List<C> List = new(); public static readonly Queue<C> Queue = new();
    }
    /// <summary>The four faces along the layer of a liquid falling through face <paramref name="down"/>, in Cube order.</summary>
    static void Sides(int down, Span<int> side) { int n = 0; for (int s = 0; s < 6; s++) if (s >> 1 != down >> 1) side[n++] = s; }

    /// <summary>Room for liquid <paramref name="L"/> in a cell (levels): 8 empty, 8 - level of the same liquid, 0 anything else.</summary>
    public static int Room<C, G>(ref G g, in C c, int L) where C : struct where G : struct, ILiquidCells<C>
        => !g.Ok(c) ? 0 : g.Free(c) ? 8 : g.Id(c) == L ? 8 - g.Level(c) : 0;

    /// <summary>One step of the liquid in <paramref name="cur"/>, falling through face <paramref name="down"/>; <paramref name="ro"/> turns
    /// the order the sides are tried in (0..3). True if any of it moved.</summary>
    public static bool Step<C, G>(ref G g, C cur, int down, int ro, Budget b) where C : struct where G : struct, ILiquidCells<C>
    {
        int L = g.Id(cur), l = g.Level(cur), l0 = l; if (l <= 0) return false;
        Span<int> side = stackalloc int[4]; Sides(down, side);
        var dn = g.Next(cur, down);
        if (g.Ok(dn))
        {
            if (g.Free(dn)) { g.Flowed(cur, down, l); g.Put(dn, l, L); g.Put(cur, 0, L); return true; }
            int did = g.Id(dn);
            if (did == L)
            {
                int ld = g.Level(dn);
                if (ld < 8) { int m = Math.Min(l, 8 - ld); g.Flowed(cur, down, m); g.Put(dn, ld + m, L); l -= m; if (l == 0) { g.Put(cur, 0, L); return true; } }
            }
            else if (LIQ[did] && LiquidDensity[L] > LiquidDensity[did])
            {   // heavier above lighter: they change places (water sinks under oil)
                int ld = g.Level(dn); g.Put(dn, l, L); g.Put(cur, ld, did); return true;
            }
        }
        // a full cell whose sides are full liquid or walls can't move sideways: only pressure may apply (most cells of a big body)
        if (l == 8)
        {
            bool shut = true;
            for (int i = 0; i < 4 && shut; i++) { var n = g.Next(cur, side[i]); shut = g.Ok(n) && (g.Id(n) == L ? g.Level(n) == 8 : !g.Free(n)); }
            if (shut) { Press(ref g, cur, down, b); return false; }
        }
        long td = System.Diagnostics.Stopwatch.GetTimestamp(); var drop = DropStep(ref g, cur, down, side, ro, l == 1 ? LastDrop : Drop); ProfDrop += System.Diagnostics.Stopwatch.GetTimestamp() - td; DropCalls++;
        if (drop is int fd)
        {
            var nc = g.Next(cur, fd); int ln = g.Id(nc) == L ? g.Level(nc) : 0, m = Math.Min(l, 8 - ln);
            if (m > 0) { g.Flowed(cur, fd, m); g.Put(nc, ln + m, L); l -= m; g.Put(cur, l, L); return true; }
        }
        bool oneLower = false;
        for (int i = 0; i < 4; i++)
        {
            int s = side[(i + ro) & 3]; var nc = g.Next(cur, s);
            if (!g.Ok(nc) || (g.Id(nc) != L && !g.Free(nc))) continue;
            int lo = g.Id(nc) == L ? g.Level(nc) : 0;
            if (l - lo >= 2) { int m = (l - lo) >> 1; l -= m; g.Flowed(cur, s, m); g.Put(nc, lo + m, L); }
            else if (l - lo == 1 && lo > 0)
            {   // a one-level step that goes on down beyond it is smoothed
                var n2 = g.Next(nc, s);
                if (g.Ok(n2) && (g.Id(n2) == L || g.Free(n2)) && (g.Id(n2) == L ? g.Level(n2) : 0) < lo) { l -= 1; g.Flowed(cur, s, 1); g.Put(nc, lo + 1, L); }
                else oneLower = true;
            }
        }
        if (l != l0) { g.Put(cur, l, L); return true; }
        // a one-level step across flat liquid: a level to the nearest place two lower, however far (a lake levels to an eighth)
        if (oneLower && l >= 2 && Lower(ref g, cur, side, L, l - 2, b) is C far) { g.Put(far, g.Level(far) + 1, L); g.Put(cur, l - 1, L); return true; }
        if (l == 8) Press(ref g, cur, down, b);
        return false;
    }

    /// <summary>The first face toward the nearest drop within <paramref name="reach"/> cells along the layer (a cell empty, or part full of
    /// the liquid within <see cref="Drop"/>, whose cell below can take it); null: none.</summary>
    static int? DropStep<C, G>(ref G g, in C c, int down, Span<int> side, int ro, int reach) where C : struct where G : struct, ILiquidCells<C>
    {
        int W = 2 * reach + 1, mid = reach * W + reach, L = g.Id(c);
        var q = Buf<C>.Q; var off = Buf<C>.Off; var first = Buf<C>.First; var seen = Buf<C>.Seen; Array.Clear(seen, 0, W * W);
        int qh = 0, qt = 0; q[qt] = c; off[qt++] = mid; seen[mid] = 1;
        while (qh < qt)
        {
            int qi = qh++, o = off[qi], ox = o % W - reach, oz = o / W - reach;
            if (Math.Abs(ox) + Math.Abs(oz) >= reach) continue;
            for (int i = 0; i < 4; i++)
            {
                int si = (i + ro) & 3, nx = ox + (si == 0 ? 1 : si == 1 ? -1 : 0), nz = oz + (si == 2 ? 1 : si == 3 ? -1 : 0), ni = (nz + reach) * W + nx + reach;
                if (seen[ni] != 0) continue; seen[ni] = 1;
                var n = g.Next(q[qi], side[si]);
                // (through empty cells, and part full ones of the liquid within Drop: a last level's longer search goes over empty floor only,
                // not across the sheet it is part of: that searched hundreds of cells for each cell of a spilt lake's sheet)
                if (!g.Ok(n) || !(g.Free(n) || (g.Id(n) == L && g.Level(n) < 8 && Math.Abs(nx) + Math.Abs(nz) < Drop))) continue;
                int f = qi == 0 ? side[si] : first[qi];
                var bl = g.Next(n, down);
                if (g.Ok(bl) && (g.Free(bl) || (g.Id(bl) == L && g.Level(bl) < 8))) return f;
                q[qt] = n; off[qt] = ni; first[qt++] = f;
            }
        }
        return null;
    }

    /// <summary>The nearest cell with room and at most <paramref name="most"/> levels, across the step of liquid one level lower than c's
    /// (most + 1 levels) along its layer (null: none, or the budget spent; a search that found nothing marks the flat liquid it crossed, and
    /// the rest of it skips the same search this step).</summary>
    static C? Lower<C, G>(ref G g, in C c, Span<int> side, int L, int most, Budget b) where C : struct where G : struct, ILiquidCells<C>
    {
        if (b == null || b.Lower <= 0 || b.NoLower.Contains(g.Key(c)) || System.Diagnostics.Stopwatch.GetTimestamp() > b.LowerUntil) return null;
        b.Lower--; long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); LowerCalls++;
        try
        {
            var seen = Buf<C>.Set; seen.Clear(); seen.Add(g.Key(c)); var q = Buf<C>.Queue; q.Clear(); q.Enqueue(c);
            while (q.Count > 0 && seen.Count < Budget.LowerCells)
            {
                var at = q.Dequeue();
                for (int i = 0; i < 4; i++)
                {
                    var s = g.Next(at, side[i]); if (!g.Ok(s) || !seen.Add(g.Key(s))) continue;
                    if (Room(ref g, s, L) <= 0) continue;
                    int ls = g.Id(s) == L ? g.Level(s) : 0; if (ls <= most) return s;
                    if (ls == most + 1) q.Enqueue(s);
                }
            }
            b.NoLower.UnionWith(seen);
            return null;
        }
        finally { ProfLower += System.Diagnostics.Stopwatch.GetTimestamp() - t0; }
    }

    /// <summary>Pressure: the highest and lowest surface of the connected body of one liquid (up to <see cref="PressCells"/> cells) found,
    /// and a level moved from the high one to the low one when they differ by two or more.</summary>
    static void Press<C, G>(ref G g, in C st, int down, Budget b) where C : struct where G : struct, ILiquidCells<C>
    {
        if (b == null || b.Press <= 0) return;
        int upF = down ^ 1; var up0 = g.Next(st, upF); if (!g.Ok(up0) || g.Free(up0)) return; // (open above: nothing presses on it)
        b.Press--; long tp = System.Diagnostics.Stopwatch.GetTimestamp(); PressCalls++; try {
        var seen = Buf<C>.Set; var q = Buf<C>.List; seen.Clear(); q.Clear(); seen.Add(g.Key(st)); q.Add(st); int L = g.Id(st);
        C hi = default, lo = default, loUp = default; int hiS = 0, hiLv = 0, loS = 0, loLv = 0; bool hasHi = false, hasLo = false;
        for (int qi = 0; qi < q.Count && q.Count < PressCells; qi++)
        {
            var c = q[qi]; int lv = g.Level(c); var up = g.Next(c, upF); bool upW = g.Ok(up) && g.Id(up) == L;
            if (!upW && g.Comparable(c, st))
            {
                int S = g.Height(c) * 8 + lv;
                if (!hasHi || S > hiS) { hi = c; hiLv = lv; hiS = S; hasHi = true; }
                if ((lv < 8 || (g.Ok(up) && g.Free(up))) && (!hasLo || S < loS)) { lo = c; loLv = lv; loS = S; loUp = up; hasLo = true; }
            }
            for (int d = 0; d < 6; d++)
            {
                if (d == upF && !upW) continue;
                var n = d == upF ? up : g.Next(c, d);
                if (g.Ok(n) && g.Id(n) == L && seen.Add(g.Key(n))) q.Add(n);
            }
        }
        if (hasHi && hasLo && hiS - loS >= 2)
        {
            if (loLv < 8) g.Put(lo, loLv + 1, L); else if (g.Ok(loUp) && g.Free(loUp)) g.Put(loUp, 1, L); else return;
            g.Put(hi, hiLv - 1, L);
        }
        } finally { ProfPress += System.Diagnostics.Stopwatch.GetTimestamp() - tp; }
    }
}
