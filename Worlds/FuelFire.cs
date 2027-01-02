namespace CubePlanet;

/// <summary>
/// Burning leaks: a liquid that burns (methane, hydrogen: "burns" in block_definitions.txt) on its way out of a broken tank. Any flame it passes lights it: a fire, lava, a torch, a lit furnace, an engine's jet, what burns already; and only where the air
/// has the oxygen for it (never on the Moon, on Mars or on Titan).
/// <list type="bullet">
/// <item><b>In the air</b> what falls burns as it falls, lights what flies beside it, and sets fire to what lies where it lands (<see cref="Flames"/> burns that off).</item>
/// <item><b>At the hole</b> the flame stands like a torch for as long as anything runs out.</item>
/// <item><b>The walls</b> round a burning hole, and a tank with fuel in it that stands in burning fuel, get hot. They hold for as long as their material does (<see cref="Holds"/>), then the tank bursts: what is in it goes up at once
/// (<see cref="Explosions.Wreck"/>). Out of the fire in time they cool down again.</item>
/// </list>
/// In a world where fire does not spread, leaks burn but no tank bursts of it.
/// </summary>
public static class FuelFire
{
    /// <summary>A liquid that burns.</summary>
    public static bool Fuel(int b) => b > 0 && LIQ[b] && Flames.Burns(b);
    /// <summary>How near a flame has to be to what runs past (m), how far from one burning lump to the next the fumes between them carry it (m), and how far off a pool is lit by one that only stands there (blocks).</summary>
    public const double Near = 1.6, Fumes = 3; const int PoolNear = 2;
    /// <summary>Seconds a wall holds in the flames: the more heat its material stands, the longer (aluminium 10, steel 18).</summary>
    public static double Holds(int id) => Math.Clamp(((DEFS[id] is { } d ? DefinitionFile.Num(d.Json, "properties.definition.heat.limit", 1100) : 290) - 290) / 45, 8, 45);

    sealed class Hole { public BlockPos At; public V3 Where; public double Since, Seen; }
    sealed class Hot { public Vessel V; public int X, Y, Z; public double Secs, Last, First; }
    static readonly Dictionary<long, Hole> holes = new(); static readonly Dictionary<(int, long), Hot> hot = new(); static readonly List<(V3 from, V3 to)> jets = new(); static readonly HashSet<(long, long, long)> burning = new(); static readonly Random rnd = new(17); static double clock, told = -100;
    /// <summary>Tanks that burst in a fire (tests).</summary>
    public static int Burst;
    public static void Clear() { holes.Clear(); hot.Clear(); jets.Clear(); burning.Clear(); clock = 0; told = -100; Burst = 0; }
    /// <summary>Holes that burn now, and where.</summary>
    public static int Count => holes.Count; public static IEnumerable<(V3 at, Vessel v)> Burning => holes.Values.Select(h => (h.Where, h.At.Vessel));
    /// <summary>The hottest wall: how many seconds it has been in the flames (tests).</summary>
    public static double Hottest => hot.Count == 0 ? 0 : hot.Values.Max(h => h.Secs);

    // ---------- what lights it
    static bool Lit(int id, int state) => BEH[id] is SmeltingBehavior or CoalGeneratorBehavior && DEFS[id].State.Find("lit") is { Packed: true } f && f.Index((uint)state) != 0;
    /// <summary>Does this block burn or glow hot enough to light what runs past?</summary>
    public static bool Source(BlockPos p) { int id = p.Id; return id > 0 && (id == Flames.Id || id == Lava || BEH[id] is TorchBehavior || Lit(id, p.State)); }
    /// <summary>The engines' jets of now (Flames.Tick looks at them four times a second).</summary>
    internal static void Jets(bool begin, V3 from = default, V3 to = default) { if (begin) jets.Clear(); else jets.Add((from, to)); }
    static (long, long, long) Cell(V3 p) => ((long)Math.Floor(p.X / Fumes), (long)Math.Floor(p.Y / Fumes), (long)Math.Floor(p.Z / Fumes));
    static double Off(V3 p, V3 a, V3 b) { V3 d = b - a; double t = d.Len2 < 1e-9 ? 0 : Math.Clamp(M.Dot(p - a, d) / d.Len2, 0, 1); return (a + d * t - p).Len; }
    /// <summary>A lump in the air at p: does it catch now? (A few places beside it are looked at, others the next time.)</summary>
    internal static bool Catches(V3 p)
    {
        bool near = burning.Count > 0 && (burning.Contains(Cell(p)) || burning.Contains(Cell(p + Any() * Fumes))); foreach (var (a, b) in jets) near |= Off(p, a, b) < Near; foreach (var h in holes.Values) near |= (h.Where - p).Len < Near;
        for (int i = 0; i < 2 && !near; i++) { V3 q = i == 0 ? p : p + Any() * Near; near = BlockPos.TryAt(q.X, q.Y, q.Z, out var c) && c.Loaded && Source(c); if (!near && Vessels.All.Count > 0 && Vessels.At(q) is { } v) { v.CellAtLocal(v.ToLocal(q), out int x, out int y, out int z); near = Source(v.At(x, y, z)); } }
        return near && BlockPos.TryAt(p.X, p.Y, p.Z, out var at) && Atmosphere.CanBurn(at);
    }
    static V3 Any() => new(rnd.NextDouble() * 2 - 1, rnd.NextDouble() * 2 - 1, rnd.NextDouble() * 2 - 1);
    /// <summary>Burning lumps are told here with each step, to light what flies beside them.</summary>
    internal static void Begin() => burning.Clear();
    internal static void Burns(V3 p) => burning.Add(Cell(p));
    /// <summary>It landed in this cell: on fire it sets what lies there alight, else whatever burns close by does.</summary>
    internal static void Landed(BlockPos p, bool lit)
    {
        if (!lit) { if (rnd.NextDouble() > .12) return; lit = Any(p, PoolNear, Source); } if (lit) for (int up = 0; up < 3; up++) if (p.TryOffset(0, up, 0, out var q) && q.Loaded && q.Id == 0) { Flames.Light(q); return; }
    }
    static bool Any(BlockPos p, int r, Func<BlockPos, bool> what) { for (int y = -r; y <= r; y++) for (int x = -r; x <= r; x++) for (int z = -r; z <= r; z++) if (p.TryOffset(x, y, z, out var q) && q.Loaded && what(q)) return true; return false; }
    /// <summary>A flame was put down at p (a torch): fuel that lies close by catches.</summary>
    public static void Spark(BlockPos p)
    {
        for (int y = -PoolNear; y <= PoolNear; y++) for (int x = -PoolNear; x <= PoolNear; x++) for (int z = -PoolNear; z <= PoolNear; z++) if (p.TryOffset(x, y, z, out var q) && q.V == 0 && q.Loaded && Fuel(q.Id) && q.TryOffset(0, 1, 0, out var over) && over.Id == 0 && Flames.Light(over) == null) return;
    }

    // ---------- a burning hole
    public static bool HoleBurns(BlockPos h) => holes.ContainsKey(h.Key);
    /// <summary>What burns beside the hole it came out of lights it there.</summary>
    internal static void LightHole(BlockPos h, V3 at) { if (!holes.ContainsKey(h.Key)) holes[h.Key] = new Hole { At = h, Where = at, Since = clock, Seen = clock }; }
    /// <summary>So much runs out of it (units) in this step, that way: the flame it makes, and what it does to the walls.</summary>
    internal static void Run(BlockPos h, V3 at, V3 way, V3 vel, double units, double dt)
    {
        if (!holes.TryGetValue(h.Key, out var o)) return; if (!Atmosphere.CanBurn(h)) { holes.Remove(h.Key); return; } o.Where = at + way * .6; o.Seen = clock; double size = Math.Clamp(.8 * Math.Cbrt(units / dt), .7, 4);
        Particles.Summon("burning_leak", o.Where, size, way, vel, ship: h.Vessel, amount: dt / .1, lamp: .8f); if (h.Vessel is not { } v) return;
        for (int d = 0; d < 6; d++) if (h.TryOffset(DX[d], DY[d], DZ[d], out var q) && q.V != 0 && q.Id > 0 && !LIQ[q.Id]) Heat(v, q.X, q.Y, q.Z, dt);
    }
    /// <summary>Burning fuel on the ground at p, for h seconds: tanks with fuel in them that stand in it.</summary>
    internal static void Under(V3 p, V3 up, double h)
    {
        if (Vessels.All.Count == 0) return; V3 q = p + up * (rnd.NextDouble() * 2.4) + Any() * 1.1; foreach (var v in Vessels.All)
        {
            if (v.Count == 0 || (v.BoundsCentre - q).Len > v.BoundsRadius) continue; v.CellAtLocal(v.ToLocal(q), out int x, out int y, out int z); int id = v.Get(x, y, z); if (id > 0 && Full(v, x, y, z, id)) { Heat(v, x, y, z, h * 4); return; }
        }
    }
    /// <summary>Is there fuel in it, or behind it?</summary>
    static bool Full(Vessel v, int x, int y, int z, int id)
    {
        if (DEFS[id]?.Vessel?.Tank is { } t) return GameAssets.BlockReg.Has(t.Propellant) && Fuel(GameAssets.BlockReg.Id(t.Propellant)) && (v.Entity(x, y, z)?.Num("fill") ?? 0) > 1;
        for (int k = 0; k < 6; k++) { var (nx, ny, nz) = v.Next(x, y, z, k, out _); if (GasRooms.Of(v.At(nx, ny, nz)) is { Water: > 1 } r && Fuel(r.Holds)) return true; } return false;
    }
    /// <summary>A wall in the flames for so many seconds more (never more than went by since it was last looked at).</summary>
    static void Heat(Vessel v, int x, int y, int z, double secs)
    {
        if (!Flames.Spreads) return; var k = (v.Id, Vessel.CellKey(x, y, z)); if (!hot.TryGetValue(k, out var o)) { if (hot.Count > 400) return; hot[k] = o = new Hot { V = v, X = x, Y = y, Z = z, First = clock, Last = clock - secs }; }
        o.Secs += Math.Min(secs, clock - o.Last); o.Last = clock; int id = v.Get(x, y, z); double left = Holds(id) - o.Secs; if (clock - told > 8 && left > 2 && (v == Pilot.V || v == PlayerPhysics.P.ride || (v.BoundsCentre - new V3(C.x, C.y, C.z)).Len < v.BoundsRadius + 150)) { told = clock; UI.Note($"FIRE AT {v.Name.ToUpperInvariant()}'S TANKS: THE WALLS HOLD ANOTHER {left:0} S", 5); }
        if (left > 0) return; hot.Remove(k); if (id <= 0) return; Burst++; foreach (var q in hot.Where(q => q.Value.V == v).Select(q => q.Key).ToList()) hot.Remove(q); Explosions.Wreck(v, new List<(int x, int y, int z)> { (x, y, z) }, false);
    }

    /// <summary>Each frame: holes nothing runs out of any more go out, walls out of the fire cool down.</summary>
    public static void Tick(double dt)
    {
        clock += dt; if (holes.Count > 0) foreach (var k in holes.Where(h => clock - h.Value.Seen > .6 || h.Value.At.Vessel == null).Select(h => h.Key).ToList()) holes.Remove(k);
        if (hot.Count > 0) foreach (var (k, h) in hot.ToList()) if (!Vessels.All.Contains(h.V) || clock - h.Last > 2 && (h.Secs -= dt) <= 0) hot.Remove(k);
    }
}
