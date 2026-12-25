namespace CubePlanet;

/// <summary>
/// Ices that don't last in the warm, and liquids that boil. Where each turns follows from the temperature and the pressure round it:
/// <list type="bullet">
/// <item>Dry ice turns straight to carbon dioxide: 195 K at 1 bar, 148 at Mars's 0.006. Nitrogen ice to nitrogen: 63 K, less in a vacuum. In a sealed room the gas is in its air then: a block of dry
/// ice is 35,000 mol, enough to burst a small room, and it cools a ship's cabin as it goes.</item>
/// <item>Methane ice melts at 91 K into liquid methane, or goes as gas where the air is too thin for a liquid (under 0.12 bar).</item>
/// <item>Liquid methane, oxygen, argon and hydrogen boil away where they lie open to the sky, unless it is cold enough for them: methane lasts on a world like Titan.</item>
/// </list>
/// Only what somebody put there goes: the ground of a cold world was made where it lasts the year round, and a summer's day does not eat it.
/// </summary>
public static class Frost
{
    /// <summary>Which blocks are such ices.</summary>
    public static readonly bool[] Is = new bool[65536];
    /// <summary>Boiling point at 1 atm (K), heat to boil it (J/mol) and the pressure under which there is no liquid (bar).</summary>
    static (double t, double h, double least) Boiling(string name) => name switch { "liquid_methane" => (111.7, 8180, .117), "liquid_oxygen" => (90.2, 6820, .0015), "liquid_argon" => (87.3, 6430, .69), "liquid_hydrogen" => (20.3, 900, .07), _ => (1e9, 1, 0) };
    /// <summary>When a liquid of that name boils under so much pressure (K); 0: at any temperature.</summary>
    public static double BoilsAt(string name, double bar) { var (t, h, least) = Boiling(name); return bar < least ? 0 : 1 / (1 / t - 8.314 / h * Math.Log(bar / Atmosphere.Atm)); }
    /// <summary>When carbon dioxide freezes out, or its ice goes, under this much of it (K).</summary>
    public static double DryIceAt(double bar) => 3180 / (16.32 - Math.Log(Math.Max(bar, 1e-6)));

    static int methane; static (double t, double bar, V3 at, long when) last;
    public static void Build()
    {
        Array.Clear(Is); foreach (int i in new[] { DryIce, NitrogenIce, MethaneIce, SulphurFrost }) if (i > 0) Is[i] = true; methane = LiquidMethane;
    }
    /// <summary>At what temperature a block of such an ice goes under so much pressure (K).</summary>
    public static double GoesAt(int id, double bar) => id == DryIce ? DryIceAt(bar) : id == NitrogenIce ? bar > .125 ? 63.2 : 830 / (11.06 - Math.Log(Math.Max(bar, 1e-6))) /* (Pluto: 37 K at a hundred-thousandth of a bar) */ : id == MethaneIce ? bar > .117 ? 90.7 : 70 : id == SulphurFrost ? 200 : 1e9;

    /// <summary>Does this liquid boil away at p, open to the sky (Climate, looked up once in a while for a place)?</summary>
    public static bool Boils(int liquid, V3 p)
    {
        long now = Environment.TickCount64; if (now - last.when > 4000 || (p - last.at).Len > 24) last = (Climate.At(p).T, Atmosphere.Outside(p.Len).Bar, p, now); return Boils(liquid, last.bar, last.t);
    }
    /// <summary>Does it boil under so much pressure (bar) at that temperature (K)?</summary>
    public static bool Boils(int liquid, double bar, double t) => t > BoilsAt(DEFS[liquid].IdName, bar);
    static readonly Dictionary<long, (double rate, long when)> places = new();
    /// <summary>How fast liquid water put down there freezes (a block's chance a second), or boils away (less than 0); 0: it stays. Asked of each chunk once in ten seconds. Under -20 C it
    /// freezes while one looks on; in a milder frost ice grows far too slowly to see. Below 0.006 bar there is no liquid water: boiling, it freezes. In a room the room's air counts.</summary>
    internal static double WaterAt(WC c)
    {
        long k = ck(c.b, c.F, c.X >> 5, c.Y >> 5, c.Z >> 5), now = Environment.TickCount64; if (!places.TryGetValue(k, out var p) || now - p.when > 10000)
        {
            if (places.Count > 4000) places.Clear(); V3 at = new BlockPos(false, c.b, c.F, c.X, c.Y, c.Z).Center; places[k] = p = (Rate(Atmosphere.Outside(at.Len).Bar, Climate.At(at).T), now);
        }
        if (p.rate == 0) return 0; return Beside(new BlockPos(false, c.b, c.F, c.X, c.Y, c.Z)) is { Leaking: false } room ? Rate(room.Bar, room.Temp) : p.rate;
    }
    static double Rate(double bar, double t) => bar < .0061 ? .3 : t < 253 ? Math.Clamp((253 - t) / 1600, .01, .15) : t > VesselWater.BoilingK(bar) ? -2 : 0;
    internal static void Forget() { last = default; places.Clear(); lock (going) { going.Clear(); asked.Clear(); } }

    sealed class Block { public BlockPos At; public double Left = 1; public int Id; }
    static readonly Dictionary<long, Block> going = new(); static readonly List<BlockPos> asked = new(); static double clock;
    /// <summary>Blocks going now (tests, HUD).</summary>
    public static int Going => going.Count;
    /// <summary>One of these ices was put down at p, or come across (BlockGrowth).</summary>
    public static void Seen(BlockPos p) { lock (going) asked.Add(p); }
    /// <summary>Come across in the land near the player: only if somebody put it there.</summary>
    internal static void Found(BlockPos p) { if (Strata.Gen(World.bands[p.B], p.F, p.X, p.Y, p.Z) != p.Id) Seen(p); }

    /// <summary>Once a second: every such block that is too warm loses some of itself, the faster the warmer it is (at 20 C dry ice is gone in some four minutes).</summary>
    public static void Tick(double dt)
    {
        clock += dt; if (clock < 1) return; double step = clock; clock = 0;
        foreach (var v in Vessels.All) if (v.Count > 0) foreach (var (x, y, z) in VesselPhysics.Get(v).Ices) { var p = v.At(x, y, z); if (!going.ContainsKey(p.Key)) Seen(p); }
        lock (going) { foreach (var p in asked) if (Is[p.Id]) going.TryAdd(p.Key, new Block { At = p, Id = p.Id }); asked.Clear(); } if (going.Count == 0) return;
        foreach (var (k, b) in going.ToArray())
        {
            if (b.At.V != 0 ? b.At.Vessel == null : !b.At.Loaded) { going.Remove(k); continue; } if (b.At.Id != b.Id) { going.Remove(k); continue; }
            var room = Beside(b.At); double bar, t; if (room != null) (bar, t) = (room.Bar, room.Temp); else { V3 c = b.At.Center; bar = Atmosphere.Outside(c.Len).Bar; t = bar < Atmosphere.Vacuum ? b.At.V != 0 ? GasRooms.SpaceT : Climate.At(c).T : Climate.At(c).T; }
            double goes = GoesAt(b.Id, bar); if (t <= goes) { if (b.Left >= 1) going.Remove(k); continue; }
            double loss = Math.Min(b.Left, Math.Clamp((t - goes) / 120, .05, 1.5) / 240 * step), mol = b.Id == DryIce ? 1560 / .044 : b.Id == NitrogenIce ? 1026 / .028 : 0; b.Left -= loss; if (b.Left < 1e-6) b.Left = 0;
            if (room != null && mol > 0 && !room.Leaking) { var c = room.C; c.G[b.Id == DryIce ? Substance.CO2 : Substance.N2] += mol * loss; c.Equilibrate(room.Volume); room.Write(c); if (b.At.V != 0) room.HeatIn -= loss * (b.Id == DryIce ? 8.9e8 : 2.6e8); }
            if (b.Left > 0) continue; going.Remove(k); int into = b.Id == MethaneIce && bar > .117 && b.At.V == 0 && t < BoilsAt("liquid_methane", bar) ? methane : 0;
            if (b.At.V != 0) VesselEditing.Break(b.At.Vessel, b.At.X, b.At.Y, b.At.Z); else { b.At.Set(into); BlockActions.NotifyNeighbors(b.At); }
        }
    }
    /// <summary>The sealed room a block stands in or forms a wall of.</summary>
    static GasRoom Beside(BlockPos p) { if (Atmosphere.RoomAt(p) is { } r) return r; for (int d = 0; d < 6; d++) if (p.TryStep(d, out var q, out _) && GasRooms.Around(q) is { } n) return n; return null; }
}
