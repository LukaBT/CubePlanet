namespace CubePlanet;

/// <summary>
/// The structure scanner: put down beside a building it saves what stands in a box round it (<see cref="Blueprint"/>). The box reaches so many blocks from the scanner to each side; FIT finds the building the scanner touches by itself: everything
/// built that hangs together. By default only what somebody built is taken (<see cref="Built"/>), not the ground it stands on. Put down aboard a vessel it saves a part of that vessel the same way. Numbers: "x0", "x1", "y0", "y1", "z0", "z1" (cells from the scanner), "all" (the ground too), "show" (its box is seen in the world all the time, not only with its page open).
/// </summary>
public sealed class ScannerBehavior : BlockBehavior
{
    public const int Farthest = 100;
    public override bool Usable => true;
    public override void OnPlace(BlockPos p, int id) { var e = BlockStates.EntityOrNew(p, id); if (e == null || p.V == 0 && Fit(e)) return; foreach (var (k, v) in new[] { ("x0", -4), ("x1", 4), ("y0", 0), ("y1", 5), ("z0", -4), ("z1", 4) }) e.SetNum(k, v); } // (nothing stands there yet: a box one can see)
    public override bool OnUse(BlockPos p, int id, int state) { BlockStates.EntityOrNew(p, id); UI.OpenStructures(p); return true; }
    public static (int x0, int x1, int y0, int y1, int z0, int z1) Box(BlockEntity e) { int N(string k) => (int)e.Num(k); return (N("x0"), N("x1"), N("y0"), N("y1"), N("z0"), N("z1")); }
    /// <summary>How far the box reaches one way (0..5: +x -x +y -y +z -z), and that set to another number: not past the other side.</summary>
    public static int Reach(BlockEntity e, int d) { var b = Box(e); return d switch { 0 => b.x1, 1 => -b.x0, 2 => b.y1, 3 => -b.y0, 4 => b.z1, _ => -b.z0 }; }
    public static void Reach(BlockEntity e, int d, int n) { n = Math.Clamp(n, -Reach(e, d ^ 1), Farthest); while (n + Reach(e, d ^ 1) + 1 > Blueprint.MostWide) n--; e.SetNum(new[] { "x1", "x0", "y1", "y0", "z1", "z0" }[d], (d & 1) == 0 ? n : -n); }

    /// <summary>The box round the building that touches the scanner (or stands within a few blocks of it): everything built that hangs together. False: there is none.</summary>
    public static bool Fit(BlockEntity e)
    {
        var p = e.Pos; if (p.InCore) return false; if (p.Vessel is { } ship) return FitShip(e, ship); bool Good(BlockPos q) { if (!q.Loaded || q.B != p.B || q.F != p.F) return false; int id = q.Id; return id > 0 && !LIQ[id] && !SnowCover.Is(id) && BEH[id] is not (ScannerBehavior or BuilderBehavior) && DEFS[id].Tool != "shovel" && Built.Is(q); } // (soil that somebody put down or levelled is where it stands, no part of it)
        var q0 = new Queue<BlockPos>(); var seen = new HashSet<long> { p.Key }; for (int r = 1; r <= 5 && q0.Count == 0; r++) for (int y = -r; y <= r; y++) for (int x = -r; x <= r; x++) for (int z = -r; z <= r; z++) if ((r == 1 ? Math.Abs(x) + Math.Abs(y) + Math.Abs(z) == 1 : Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), Math.Abs(z))) == r) && p.TryOffset(x, y, z, out var n) && !seen.Contains(n.Key) && Good(n)) { seen.Add(n.Key); q0.Enqueue(n); }
        if (q0.Count == 0) return false; int x0 = 99, x1 = -99, y0 = 99, y1 = -99, z0 = 99, z1 = -99, count = 0; while (q0.Count > 0 && count++ < Blueprint.Most)
        {
            var c = q0.Dequeue(); int dx = c.X - p.X, dy = c.Y - p.Y, dz = c.Z - p.Z; if (Math.Max(Math.Abs(dx), Math.Max(Math.Abs(dy), Math.Abs(dz))) > Farthest || Math.Max(x1, dx) - Math.Min(x0, dx) >= Blueprint.MostWide || Math.Max(y1, dy) - Math.Min(y0, dy) >= Blueprint.MostWide || Math.Max(z1, dz) - Math.Min(z0, dz) >= Blueprint.MostWide) continue; (x0, x1, y0, y1, z0, z1) = (Math.Min(x0, dx), Math.Max(x1, dx), Math.Min(y0, dy), Math.Max(y1, dy), Math.Min(z0, dz), Math.Max(z1, dz));
            // (what touches by an edge belongs to it too: a roof's steps, a ladder on a wall)
            for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) if (Math.Abs(x) + Math.Abs(y) + Math.Abs(z) is 1 or 2 && c.TryOffset(x, y, z, out var n) && seen.Add(n.Key) && Good(n)) q0.Enqueue(n);
        }
        foreach (var (k, v) in new[] { ("x0", x0), ("x1", x1), ("y0", y0), ("y1", y1), ("z0", z0), ("z1", z1) }) e.SetNum(k, v); return true;
    }
    /// <summary>Aboard: round the whole ship, as far as a box goes (then one takes sides in till it holds the part one wants).</summary>
    static bool FitShip(BlockEntity e, Vessel v)
    {
        var p = e.Pos; if (v.InRing(p.X)) return false; int Near(int lo, int n, bool up) => up ? Math.Clamp(lo - n, 0, Farthest) : Math.Clamp(lo - n, -Farthest, 0); var (a, b, c, d, f, g) = (Near(v.SMinX, p.X, false), Near(v.SMaxX, p.X, true), Near(v.SMinY, p.Y, false), Near(v.SMaxY, p.Y, true), Near(v.SMinZ, p.Z, false), Near(v.SMaxZ, p.Z, true)); if (b - a >= Blueprint.MostWide) (a, b) = (Math.Max(a, -60), Math.Min(b, 60)); if (d - c >= Blueprint.MostWide) (c, d) = (Math.Max(c, -60), Math.Min(d, 60)); if (g - f >= Blueprint.MostWide) (f, g) = (Math.Max(f, -60), Math.Min(g, 60));
        foreach (var (k, n) in new[] { ("x0", a), ("x1", b), ("y0", c), ("y1", d), ("z0", f), ("z1", g) }) e.SetNum(k, n); return true;
    }
    /// <summary>What it would save now.</summary>
    public static Blueprint Take(BlockEntity e, string name, out string why) { var b = Box(e); return Blueprint.Of(name, e.Pos, b.x0, b.x1, b.y0, b.y1, b.z0, b.z1, e.Num("all") > .5, out why); }
    public override string Describe(BlockEntity e) { var b = Box(e); return $"SAVES A BUILDING: BOX {b.x1 - b.x0 + 1} X {b.y1 - b.y0 + 1} X {b.z1 - b.z0 + 1} (RIGHT CLICK)"; }
}
