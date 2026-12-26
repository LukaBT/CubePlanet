using System.Runtime.CompilerServices;

namespace CubePlanet;

/// <summary>
/// Steam turbine and generator, 10 MW a block: set as many in a row as the reactor needs (three or four for a block of fuel); side by side they pass steam and cooling water on to each other. Steam comes
/// through steam pipes from steam generators, the waste heat leaves by liquid pipes (<see cref="CoolingLoop"/>). What share of the heat becomes electricity is decided by the cold end: 34 % into a river,
/// 32 % with cooling towers, 17 % with radiator panels, which have to be hot to be small. It has its own transformer: it can feed a cable of any voltage.
/// </summary>
public sealed class SteamTurbineBehavior : BlockBehavior, IEnergyMachine, ICoolingLoop, IAnyVoltage
{
    public const double Rated = 10e6, SteamT = 560, PanelT = 430;
    /// <summary>The share of heat that becomes electricity, with a cold end of t K: 72 % of what nature allows.</summary>
    public static double Share(double t, double hot = SteamT, double good = .72) => good * Math.Max(0, 1 - t / hot);
    static readonly double[] Colds = { CoolingLoop.RiverT, CoolingLoop.TowerT, PanelT };
    sealed class Run { public double Heat, Elec; public readonly double[] Away = new double[3]; public CoolingLoop Loop; public readonly List<(ReactorBehavior.Core c, double j)> From = new(); }
    static readonly ConditionalWeakTable<BlockEntity, Run> runs = new();
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);

    sealed class Pipes { public double Until; public readonly Dictionary<ReactorBehavior.Core, int> Cores = new(); public bool Any; }
    static readonly Dictionary<long, Pipes> steam = new(); public static void Reset() => steam.Clear();
    static bool Steam(int id) => DEFS[id]?.HasTag("steam_pipe") ?? false;
    /// <summary>The reactors whose steam generators its steam pipes reach, and how many of them.</summary>
    static Pipes Reach(BlockEntity e)
    {
        double now = Kinetics.Clock; if (steam.TryGetValue(e.Pos.Key, out var l) && now < l.Until && l.Until - now < 3) return l; if (l != null && !e.Pos.Loaded) { l.Until = now + 2; return l; }
        if (steam.Count > 20000) steam.Clear(); var n = new Pipes { Until = now + 2 }; var seen = new HashSet<long> { e.Pos.Key }; var q = new Queue<BlockPos>(); q.Enqueue(e.Pos); var touch = new List<(BlockPos n, int face)>(); var mine = new List<long>(); bool whole = true;
        while (q.Count > 0 && seen.Count < 60000)
        {
            var p = q.Dequeue(); int id = p.Id; if (id == SteamGenerator) { n.Any = true; if (ReactorBehavior.At(p) is { } c) n.Cores[c] = n.Cores.GetValueOrDefault(c) + 1; continue; } if (BEH[id] is SteamTurbineBehavior) mine.Add(p.Key);
            p.Touching(touch); foreach (var (t, _) in touch) { if (!t.Loaded) { whole = false; continue; } if (Steam(t.Id) && seen.Add(t.Key)) q.Enqueue(t); }
        }
        if (!whole && l != null && l.Cores.Count > 0) { l.Until = now + 2; return l; } foreach (long k in mine) steam[k] = n; return n;
    }
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p)
    {
        var r = runs.GetOrCreateValue(e); r.From.Clear(); r.Heat = r.Elec = 0; Array.Clear(r.Away); var l = r.Loop = CoolingLoop.Of(e.Pos); var pipes = Reach(e); bool any = pipes.Cores.Keys.Any(c => c.Offer > 0); e.SetNum("why", !pipes.Any ? 1 : pipes.Cores.Count == 0 ? 2 : !any ? 3 : 0); if (!any) return; l.Ask();
        double steamW = Rated / Share(CoolingLoop.RiverT), got = 0; foreach (var (c, n) in pipes.Cores) { double j = c.Reserve(Math.Min(steamW * dt - got, n * ReactorBehavior.SteamW * dt)); if (j > 0) { r.From.Add((c, j)); got += j; } if (got >= steamW * dt - 1) break; }
        double left = got / dt; for (int i = 0; i < 3 && left > 1 && r.Elec < Rated - 1; i++)
        {
            double s = Share(Colds[i]), h = Math.Min(left, (Rated - r.Elec) / s), away = l.Reserve(i, h * (1 - s), PanelT); if (away <= 0) continue; h = away / (1 - s); r.Away[i] = away; r.Heat += h; r.Elec += h * s; left -= h;
        }
        if (got > 0 && r.Elec <= 0) e.SetNum("why", 4); p.DispatchStore = r.Elec / WaterMachines.JoulesPerE * dt;
    }
    public void Settle(BlockEntity e, double dt, double made, double got)
    {
        if (!runs.TryGetValue(e, out var r)) return; WaterMachines.Show(e, "power", made / dt); e.SetNum("can", r.Elec); double can = r.Elec / WaterMachines.JoulesPerE * dt, f = can > 0 ? Math.Min(1, made / can) : 0, heat = r.Heat * dt, all = r.From.Sum(q => q.j); if (all <= 0 || heat <= 0) { e.SetNum("dump", 0); return; }
        // what the reactors want to be rid of goes past the blades, straight into the condenser
        double dump = 0; foreach (var (c, j) in r.From) { double share = heat * j / all, turn = share * f, past = Math.Min(Math.Max(0, share - turn), c.Dump); c.Dump -= past; c.Used += turn + past; dump += past; }
        double k = f + dump / heat; for (int i = 0; i < 3; i++) if (r.Away[i] > 0) r.Loop.Use(i, r.Away[i] * k, PanelT); e.SetNum("dump", dump / dt); e.SetNum("share", r.Elec / r.Heat);
    }
    public override string Describe(BlockEntity e) => (int)e.Num("why") switch
    {
        1 => "NO STEAM: STEAM PIPES FROM A REACTOR'S STEAM GENERATOR TO IT", 2 => "ITS STEAM GENERATOR IS IN NO REACTOR'S WALL", 3 => "NO STEAM: THE REACTOR IS COLD", 4 => "NOWHERE FOR ITS WASTE HEAT: LIQUID PIPES TO COOLING INTAKES, TOWERS OR RADIATOR PANELS",
        _ => $"{Units.P(e.Num("power"))} OF {UI.Watts(e.Num("can"))} IT COULD MAKE NOW ({e.Num("share"):P0} OF THE HEAT){(e.Num("dump") > 1e4 ? $"  {UI.Watts(e.Num("dump"))} OF STEAM STRAIGHT INTO THE CONDENSER" : "")}",
    };
}

/// <summary>
/// Small reactor: a whole power station in one block, 1 MW of electricity for ten years. Its core of 20 % uranium runs at 630 C; it cools itself with fans in air, in water, or by liquid pipes to any
/// <see cref="CoolingLoop"/> (in space: some 60 radiator panels for all of its power, fewer for less). It cannot melt: too small to hold its heat when it stops.
/// </summary>
public sealed class SmallReactorBehavior : BlockBehavior, IEnergyMachine, ICoolingLoop, IRadiant, IAnyVoltage
{
    public const double Rated = 1e6, HotT = 900, PanelT = 500, Good = .5, SelfW = 2.3e6, Life = 10 * 365.25 * 86400; static readonly double[] Colds = { CoolingLoop.RiverT, CoolingLoop.TowerT, PanelT };
    static double Share(double t) => SteamTurbineBehavior.Share(t, HotT, Good);
    /// <summary>This step: the heat it gives to a river, towers, panels (W); the heat it makes; the electricity it could.</summary>
    static readonly ConditionalWeakTable<BlockEntity, double[]> runs = new();
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    /// <summary>What it can give off by itself (W): in water all of it, in air by how dense it is, in a closed room or a vacuum nothing.</summary>
    static double Self(BlockEntity e)
    {
        static bool Wet(BlockPos q) => q.Loaded && LIQ[q.Id] && q.Id != Lava; V3 c = e.Pos.Center;
        if (!World.Void) { if (e.Pos.V != 0) { if (BlockPos.TryAt(c.X, c.Y, c.Z, out var q) && Wet(q)) return SelfW; } else for (int d = 0; d < 6; d++) if (e.Pos.TryStep(d, out var n, out _) && Wet(n)) return SelfW; }
        var a = Atmosphere.At(e.Pos); return a.Indoor ? 0 : SelfW * Math.Clamp(a.Density / 1.1, 0, 1);
    }
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p)
    {
        var r = runs.GetValue(e, _ => new double[5]); Array.Clear(r); double warm = e.Num("warm"); warm += Math.Clamp((e.Num("on") > 0 && e.Num("burnt") < 1 ? 1 : 0) - warm, -dt / 30, dt / 30); e.SetNum("warm", warm); if (warm <= 0) return;
        double t = e.Num("look") - dt; if (t <= 0) { t = 1; e.SetNum("self", Self(e)); } e.SetNum("look", t); double left = Rated * warm, own = e.Num("self"); if (own > 0) { double s = Share(Math.Max(330, GasRooms.OutsideT(e.Pos) + 30)), el = Math.Min(left, own * s / (1 - s)); r[4] += el; r[3] += el / s; left -= el; }
        if (left > 1) { var l = CoolingLoop.Of(e.Pos); l.Ask(); for (int i = 0; i < 3 && left > 1; i++) { double s = Share(Colds[i]), away = l.Reserve(i, left / s * (1 - s), PanelT); if (away <= 0) continue; double el = away * s / (1 - s); r[i] = away; r[4] += el; r[3] += el / s; left -= el; } }
        p.DispatchStore = r[4] / WaterMachines.JoulesPerE * dt;
    }
    public void Settle(BlockEntity e, double dt, double made, double got)
    {
        WaterMachines.Show(e, "power", made / dt); if (!runs.TryGetValue(e, out var r)) return; double can = r[4] / WaterMachines.JoulesPerE * dt, f = can > 0 ? Math.Min(1, made / can) : 0; for (int i = 0; i < 3; i++) if (r[i] > 0) CoolingLoop.Of(e.Pos).Use(i, r[i] * f, PanelT);
        e.SetNum("can", r[4]); e.SetNum("heat", r[3] * f); e.SetNum("burnt", e.Num("burnt") + f * r[4] / Rated * dt / Life);
    }
    public (double at1m, V3 from, HashSet<long> own) Strength(BlockEntity e) => (e.Num("burnt") <= 0 && e.Num("warm") <= 0 ? 1 : 10 + 190 * e.Num("heat") / 4.5e6, e.Pos.Center, null);
    public string RadiantName => "SMALL REACTOR";
    static string State(BlockEntity e) => e.Num("burnt") >= 1 ? "ITS FUEL IS USED UP" : e.Num("on") <= 0 ? "SHUT DOWN" : e.Num("warm") < 1 ? $"STARTING: {e.Num("warm"):P0}" : e.Num("can") < 1 ? "NOWHERE FOR ITS HEAT: LIQUID PIPES TO RADIATOR PANELS, OR AIR OR WATER ROUND IT" : "RUNNING";
    public override string UiText(BlockEntity e, string key) => key switch
    {
        "status" => State(e), "on_text" => e.Num("on") > 0 ? "SHUT DOWN" : "START", "power_text" => $"{Units.P(e.Num("power"))} now; with the cooling it has {UI.Watts(e.Num("can"))} of {UI.Watts(Rated)}",
        "cool_text" => $"It cools itself of {UI.Watts(e.Num("self"))}; {CoolingLoop.Of(e.Pos).Panels.Count} radiator panels take {UI.Watts(CoolingLoop.Of(e.Pos).PanelW(PanelT))}", "fuel_text" => $"Fuel for {(1 - Math.Min(1, e.Num("burnt"))) * 10:0.00} years at full power", _ => null,
    };
    public override string Describe(BlockEntity e) => $"SMALL REACTOR: {State(e)}  {Units.P(e.Num("power"))} OF {UI.Watts(e.Num("can"))} IT COULD MAKE NOW";
}

/// <summary>
/// Radioisotope generator: 8 kg of plutonium-238 give 4.5 kW of heat by falling apart, thermocouples make 300 W of electricity out of it, day and night, in any cold and any vacuum. Nothing to switch, nothing
/// to cool, nothing to run out of: half of it is left after 88 years. In a ship's room its heat stays there.
/// </summary>
public sealed class RtgBehavior : BlockBehavior, IEnergyMachine, IRadiant
{
    public const double HeatW = 4500, ElectricW = 300, Half = 87.7 * 365.25 * 86400; public static double Now(BlockEntity e) => Math.Pow(.5, e.Num("age") / Half);
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p) { e.SetNum("age", e.Num("age") + dt); p.Fixed = ElectricW * Now(e) / WaterMachines.JoulesPerE * dt; if (e.Pos.V != 0) GasRooms.AddHeat(e.Pos, HeatW * Now(e) * dt); }
    public void Settle(BlockEntity e, double dt, double made, double got) => WaterMachines.Show(e, "power", made / dt);
    public (double at1m, V3 from, HashSet<long> own) Strength(BlockEntity e) => (80 * Now(e), e.Pos.Center, null);
    public string RadiantName => "RADIOISOTOPE GENERATOR";
    public override string Describe(BlockEntity e) => $"{Units.P(ElectricW * Now(e) / WaterMachines.JoulesPerE)} DAY AND NIGHT, {UI.Watts(HeatW * Now(e))} OF HEAT  {Units.P(e.Num("power"))} USED NOW";
}
