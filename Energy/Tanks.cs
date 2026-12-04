using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// A sealed liquid tank (multiblock): a cuboid room up to 12 x 12 x 12 whose six faces are tank blocks (group tag "tank_wall": tank walls,
/// tank windows, tank valves). It holds water and an air cushion; 1 block = 1 m^3 = 8 units, 1 unit = 125 l. Real physics:
/// <list type="bullet">
/// <item>The air follows Boyle's law (isothermal): p x V_air = Air (bar x m^3: m^3 of air at 1 bar). Pumping water into a sealed tank squeezes the
/// air and raises the pressure; a compressor adds air.</item>
/// <item>Water itself barely compresses (bulk modulus 2.2 GPa: 0.45 % at 100 bar), so pressure stores energy, not water: every bar
/// above the air outside is 10.2 m of extra head for a turbine (and costs a pump the same to push against).</item>
/// <item>A safety valve lets air out above the tank's rating (20 bar above the outside: the walls carry the difference). VENTED (right
/// click on a valve): open to the outside, at the outside's pressure (<see cref="Atmosphere"/>: 1 bar on an Earth-like planet, nothing in a
/// vacuum), fills to the brim.</item>
/// <item>Breaking a face or putting a block inside bursts it: the water spills into the room.</item>
/// </list>
/// The water is not world water while it is in the tank; the renderer draws its level behind tank windows.
/// </summary>
public sealed class Tank
{
    public const double Rating = 20, BulkModulus = 2.2e9, P0 = 1e5, Unit = .125, HeadPerBar = P0 / (1000 * 9.81), JoulesPerE = 125 * 9.81 / WaterMachines.K;
    public int B, F, X0, Y0, Z0, X1, Y1, Z1;
    /// <summary>Units of liquid in it (1 unit = 125 l) and which liquid (one at a time; 0 = water for old saves / tests).</summary>
    public double Water, Air; public bool Vent = true; public int Liquid;
    /// <summary>The liquid it holds (0 when empty).</summary>
    public int Holds => Water >= 1e-9 ? (Liquid > 0 ? Liquid : CubePlanet.Blocks.Water) : 0;
    public double Rho => Holds > 0 ? LiquidDensity[Holds] : 1000;
    /// <summary>Can this liquid go in (empty, or the same liquid)?</summary>
    public bool Accepts(int liquid) => Holds == 0 || Holds == liquid;
    public int W => X1 - X0 + 1; public int H => Y1 - Y0 + 1; public int D => Z1 - Z0 + 1;
    public double Volume => W * H * D; public double Foot => W * D;
    /// <summary>Pressure outside the tank (bar): the planet's air where it stands.</summary>
    public double Amb => Atmosphere.Outside(Anchor).Bar;
    /// <summary>The highest pressure the walls hold (bar): the rating above the outside.</summary>
    public double MaxP => Amb + Rating;
    public long Key => new BlockPos(false, B, F, X0, Y0, Z0).Key;
    public BlockPos Anchor => new(false, B, F, X0, Y0, Z0);
    /// <summary>Water volume in m^3 at pressure p (it shrinks a little under pressure).</summary>
    double WaterVol(double p) => Water * Unit / (1 + (p - 1) * P0 / BulkModulus);
    /// <summary>Pressure in bar (absolute).</summary>
    public double Pressure
    {
        get
        {
            if (Vent) return Amb;
            if (Air <= 1e-9) { double a = Amb, over = Water * Unit / Volume - 1; return over > 0 ? a + over * BulkModulus / P0 : a; }
            // p x V_air(p) = Air, where V_air = Volume - water volume (which shrinks a little as p rises): the left side only grows with p,
            // so bisect (on a log scale). A plain fixed-point iteration swings between huge and tiny values when the tank is nearly full.
            double lo = 1e-6, hi = 1e7;
            for (int i = 0; i < 100; i++)
            {
                double mid = Math.Sqrt(lo * hi);
                if (mid * Math.Max(0, Volume - WaterVol(mid)) < Air) lo = mid; else hi = mid;
            }
            return Math.Sqrt(lo * hi);
        }
    }
    /// <summary>The water surface's height in the tank (blocks above its floor).</summary>
    public double Depth => Math.Min(H, WaterVol(Pressure) / Foot);
    /// <summary>Gravity where the tank is (m/s^2).</summary>
    public double G => WaterMachines.G(Anchor);
    /// <summary>The pressure above the outside as height of water here (blocks): (p - p_outside) / (rho g); 10.2 blocks per bar on the
    /// surface, more in low gravity.</summary>
    public double PressureHead => (Pressure - Amb) * P0 / (Rho * Math.Max(G, 1e-6));
    /// <summary>The level a turbine / pump effectively sees (block Y): the water surface plus the pressure's head.</summary>
    public double Level => Y0 + Depth + PressureHead;
    /// <summary>Units of water that still fit before the pressure reaches the rating.</summary>
    public int Room()
    {
        double mp = MaxP, vmax = Vent ? Volume : (Volume - Air / mp) * (1 + (mp - 1) * P0 / BulkModulus);
        return Math.Max(0, (int)Math.Floor(vmax / Unit - Water + 1e-9));
    }
    public int Take(int n) { int t = Math.Max(0, Math.Min(n, (int)Math.Floor(Water + 1e-9))); Water -= t; if (Water < 1e-9) Liquid = 0; Settle(); return t; }
    public int Put(int n, int liquid = 0)
    {
        if (liquid <= 0) liquid = CubePlanet.Blocks.Water; if (!Accepts(liquid)) return 0;
        int t = Math.Max(0, Math.Min(n, Room())); if (t > 0) Liquid = liquid; Water += t; Settle(); return t;
    }
    /// <summary>A vented tank breathes (the outside's pressure); a sealed one vents air above its rating (safety valve).</summary>
    public void Settle()
    {
        if (Vent) { Air = Amb * Math.Max(0, Volume - Water * Unit); return; }
        double p = Pressure, mp = MaxP; if (p > mp && Air > 0) Air = mp * Math.Max(0, Volume - WaterVol(mp));
    }

    /// <summary>Usable energy (E) of the compressed air: the work it does expanding to the outside pressure pa, minus pushing the outside
    /// away (isothermal): p0 (n ln(p / pa) - pa (n / pa - n / p)), n = Air (bar x m^3). Into a vacuum it is counted down to 0.01 bar.</summary>
    public double AirEnergy { get { double p = Pressure, pa = Math.Max(Amb, .01); return p > pa ? P0 * (Air * Math.Log(p / pa) - (Air - pa * Air / p)) / JoulesPerE : 0; } }
    public bool Contains(BlockPos p) => !p.Core && p.B == B && p.F == F && p.X >= X0 - 1 && p.X <= X1 + 1 && p.Y >= Y0 - 1 && p.Y <= Y1 + 1 && p.Z >= Z0 - 1 && p.Z <= Z1 + 1;
    public string Describe() =>
        $"TANK {W}X{H}X{D} ({Volume * 8:0} UNITS)  {(Holds > 0 ? DEFS[Holds].Name.ToUpperInvariant() : "EMPTY")} {Water:0} ({Water * Unit / Volume * 100:0}%)  {(Vent ? "VENTED" : "SEALED")} {Pressure:0.00} BAR" +
        (Vent ? "" : $"  = {PressureHead:0} BLOCKS OF HEAD HERE  AIR STORES {AirEnergy:0} E") + $"  OUTSIDE {Amb:0.00} BAR  LEVEL Y {Level:0.0}";
}

public static class Tanks
{
    public const int MaxSide = 12;
    public static readonly Dictionary<long, Tank> All = new();
    public static bool IsWall(int id) => DEFS[id]?.HasTag("tank_wall") ?? false;
    public static bool IsValve(int id) => BEH[id] is TankValveBehavior;
    /// <summary>The tank whose shell holds this block (a valve), if any.</summary>
    public static Tank Of(BlockPos p) { foreach (var t in All.Values) if (t.Contains(p)) return t; return null; }

    static readonly (int x, int y, int z)[] N6 = { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
    /// <summary>Cuboid rooms (up to 12^3) on the sides of a valve whose cells are all 'open' (flooded from the valve's neighbour) and whose six
    /// faces are all tank blocks: band, face and the inner corners.</summary>
    public static IEnumerable<(int b, int f, int x0, int y0, int z0, int x1, int y1, int z1)> Rooms(BlockPos valve, Func<int, bool> open)
    {
        foreach (var (dx, dy, dz) in N6)
        {
            if (!valve.TryOffset(dx, dy, dz, out var q) || !q.Loaded || !open(q.Id)) continue;
            var seen = new HashSet<long> { q.Key }; var list = new List<BlockPos> { q }; bool ok = true;
            for (int i = 0; i < list.Count && ok; i++)
                foreach (var (ex, ey, ez) in N6)
                {
                    if (!list[i].TryOffset(ex, ey, ez, out var n) || !n.Loaded) { ok = false; break; }
                    if (!open(n.Id) || !seen.Add(n.Key)) continue;
                    if (n.B != q.B || n.F != q.F || list.Count >= MaxSide * MaxSide * MaxSide) { ok = false; break; }
                    list.Add(n);
                }
            if (!ok) continue;
            int x0 = list.Min(c => c.X), x1 = list.Max(c => c.X), y0 = list.Min(c => c.Y), y1 = list.Max(c => c.Y), z0 = list.Min(c => c.Z), z1 = list.Max(c => c.Z);
            int w = x1 - x0 + 1, h = y1 - y0 + 1, d = z1 - z0 + 1;
            if (list.Count != w * h * d || w > MaxSide || h > MaxSide || d > MaxSide || !ShellComplete(q.B, q.F, x0, y0, z0, x1, y1, z1)) continue;
            yield return (q.B, q.F, x0, y0, z0, x1, y1, z1);
        }
    }
    /// <summary>The cells of a room's six faces (edges and corners do not count).</summary>
    public static IEnumerable<BlockPos> Shell(int b, int f, int x0, int y0, int z0, int x1, int y1, int z1)
    {
        for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++) { yield return new(false, b, f, x0 - 1, y, z); yield return new(false, b, f, x1 + 1, y, z); }
        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) { yield return new(false, b, f, x, y, z0 - 1); yield return new(false, b, f, x, y, z1 + 1); }
        for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) { yield return new(false, b, f, x, y0 - 1, z); yield return new(false, b, f, x, y1 + 1, z); }
    }
    /// <summary>Every face cell is a tank block.</summary>
    public static bool ShellComplete(int b, int f, int x0, int y0, int z0, int x1, int y1, int z1) => Shell(b, f, x0, y0, z0, x1, y1, z1).All(p => IsWall(p.Id));
    /// <summary>Some face cell is a block of this kind (a liquid / gas valve).</summary>
    public static bool ShellHas(int b, int f, int x0, int y0, int z0, int x1, int y1, int z1, Func<int, bool> kind) => Shell(b, f, x0, y0, z0, x1, y1, z1).Any(p => kind(p.Id));

    /// <summary>Forms a tank behind a valve: the empty cuboid room on one of its sides, every face of it tank blocks (no gas tank valve).</summary>
    public static Tank Form(BlockPos valve)
    {
        if (valve.Core || !valve.Loaded) return null;
        var old = Of(valve); if (old != null) return old;
        foreach (var (b, f, x0, y0, z0, x1, y1, z1) in Rooms(valve, id => id == 0 || LIQ[id]))
        {
            if (ShellHas(b, f, x0, y0, z0, x1, y1, z1, GasRooms.IsValve)) continue; // a gas room (a valve in its shell)
            var t = new Tank { B = b, F = f, X0 = x0, X1 = x1, Y0 = y0, Y1 = y1, Z0 = z0, Z1 = z1 };
            // liquid already in the room becomes the tank's (one liquid: the first found)
            for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                    {
                        var w = Wcell(b, f, x, y, z); if (w.ok && LIQ[w.id] && (t.Liquid == 0 || t.Liquid == w.id)) { t.Liquid = w.id; t.Water += Wl(w); Wput(w, 0); }
                    }
            t.Settle(); All[t.Key] = t; return t;
        }
        return null;
    }
    static bool ShellOk(Tank t) => ShellComplete(t.B, t.F, t.X0, t.Y0, t.Z0, t.X1, t.Y1, t.Z1);
    static bool Intact(Tank t)
    {
        if (!ShellOk(t)) return false;
        for (int y = t.Y0; y <= t.Y1; y++) for (int z = t.Z0; z <= t.Z1; z++) for (int x = t.X0; x <= t.X1; x++) if (new BlockPos(false, t.B, t.F, x, y, z).Id != 0) return false;
        return true;
    }
    static double clock;
    /// <summary>Once a second: loaded tanks whose shell is broken (or with a block inside) burst and spill their water into the room.</summary>
    public static void Tick(double dt)
    {
        clock += dt; if (clock < 1) return; clock = 0;
        foreach (var t in All.Values.ToArray())
        {
            if (!t.Anchor.Loaded || !new BlockPos(false, t.B, t.F, t.X1, t.Y1, t.Z1).Loaded) continue;
            if (!Intact(t)) Burst(t);
        }
    }
    public static void Burst(Tank t)
    {
        All.Remove(t.Key); double left = t.Water; int liq = t.Holds > 0 ? t.Holds : Water;
        for (int y = t.Y0; y <= t.Y1 && left >= 1; y++) for (int z = t.Z0; z <= t.Z1 && left >= 1; z++) for (int x = t.X0; x <= t.X1 && left >= 1; x++)
                {
                    var c = Wcell(t.B, t.F, x, y, z); if (!c.ok || !(Wfree(c.id) || c.id == liq)) continue;
                    int put = (int)Math.Min(8 - (c.id == liq ? Wl(c) : 0), Math.Floor(left)); if (put <= 0) continue;
                    AddLiquid(c, put, liq); left -= put;
                }
        if (liq == Water) WaterSim.Reservoir += left; // (the last fractions)
    }
    public static JsonArray Save()
    {
        var r = new JsonArray();
        foreach (var t in All.Values) r.Add(new JsonObject { ["b"] = t.B, ["f"] = t.F, ["min"] = new JsonArray { t.X0, t.Y0, t.Z0 }, ["max"] = new JsonArray { t.X1, t.Y1, t.Z1 }, ["water"] = t.Water, ["air"] = t.Air, ["vent"] = t.Vent, ["liquid"] = t.Holds > 0 ? DEFS[t.Holds].FullName : "" });
        return r;
    }
    public static void Load(JsonNode n)
    {
        All.Clear(); if (n is not JsonArray a) return;
        foreach (var x in a)
        {
            var t = new Tank { B = (int)x["b"], F = (int)x["f"], X0 = (int)x["min"][0], Y0 = (int)x["min"][1], Z0 = (int)x["min"][2], X1 = (int)x["max"][0], Y1 = (int)x["max"][1], Z1 = (int)x["max"][2], Water = (double)x["water"], Air = (double)x["air"], Vent = (bool)x["vent"] };
            string ln = (string)x["liquid"] ?? ""; if (ln.Length > 0 && GameAssets.BlockReg.Has(ln)) t.Liquid = GameAssets.BlockReg.Id(ln);
            All[t.Key] = t;
        }
    }
    public static void Reset() { All.Clear(); PipeContents.Reset(); GasRooms.Reset(); }
}

/// <summary>Tank valve: part of a tank's shell where pipes and machines connect; forms the tank (right after placing, then every second);
/// right click: VENTED / SEALED. The HUD shows the tank.</summary>
public sealed class TankValveBehavior : BlockBehavior
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override bool Usable => true;
    public override bool OnUse(BlockPos p, int id, int state)
    {
        var t = Tanks.Of(p) ?? Tanks.Form(p); if (t == null) { UI.Note("No tank: the valve must be in a face of a closed cuboid room (up to 12x12x12) walled with tank blocks", 3); return true; }
        t.Vent = !t.Vent; t.Settle(); UI.Note(t.Vent ? "Tank VENTED (1 bar, fills to the brim)" : "Tank SEALED (the air cushion holds pressure)", 2); return true;
    }
    public override void OnTick(BlockEntity e, double dt)
    {
        double c = e.Num("form_t") - dt; if (c > 0) { e.SetNum("form_t", c); return; }
        e.SetNum("form_t", 1); if (e.Pos.Loaded && Tanks.Of(e.Pos) == null) Tanks.Form(e.Pos);
    }
    public override string Describe(BlockEntity e) => Tanks.Of(e.Pos)?.Describe() ?? "NO TANK: PUT ME IN A FACE OF A CLOSED CUBOID ROOM WALLED WITH TANK BLOCKS";
}
