using System.Globalization;
using System.Runtime.CompilerServices;

namespace CubePlanet;

/// <summary>
/// A nuclear reactor of any size. Its core is a closed room of reactor walls with what one likes in it: fuel, control rods, water between. What it can do follows from what is in it, one block of fuel or
/// a hundred by the same rules; nothing here is multiplied (<see cref="EnergyRules.Mult"/>), it is strong enough.
/// <list type="bullet">
/// <item><b>Fuel</b>: a block gives up to 100 MW of heat, for four years. <b>Control rods</b>: one for every 8 blocks of fuel, in the wall or among the fuel.</item>
/// <item><b>Reactor pumps</b> and <b>steam generators</b>, in the wall: each takes 200 MW out. The pumps need 400 kW each, from a battery to start with.</item>
/// <item><b>Water</b> fills it through a liquid pipe at a pump or at the controller's front. Without water the chain reaction stops by itself (it slows the neutrons), but the heat does not.</item>
/// <item><b>Steam pipes</b> lead from the steam generators to steam turbines (<see cref="SteamTurbineBehavior"/>), their waste heat goes into a <see cref="CoolingLoop"/>.</item>
/// </list>
/// <para><b>The controller</b>, in the wall with its back to the core, moves the rods: they follow what the turbines take, up to the power set, and keep the water at 312 C. <b>Shut down</b>, what the
/// fission left behind goes on giving heat, 6 % of the power at first, 1 % after hours: the pumps must run on and the turbines' cooling take it (the steam goes round the turbine, straight into its
/// condenser). Hot water rises by itself: 2 % of full power gets out without any pump. What is left over boils the water away, and then the fuel melts at 1,230 C. A melted core does not explode, it is ruined and shines for ever. The controller shuts the reactor down before that, unless
/// somebody switched that off.</para>
/// Numbers of the controller: "on", "set" (% of full power), "protect", "level" (0..1), "temp" (K), "water" (kg), "d1" to "d3" (what is left of fission products, shares of full power), "trip" (why it stopped), "melted".
/// </summary>
public sealed class ReactorBehavior : BlockBehavior, IEnergyMachine, IRadiant, ICoolingLoop
{
    /// <summary>The share of full power hot water carries by rising, without pumps.</summary>
    public const double Natural = .02;
    public const double FuelW = 100e6, PumpW = 200e6, SteamW = 200e6, Hot = 585, Trip = 612, Relief = 620, Melts = 1500, FuelJ = FuelW * 4 * 365.25 * 86400, PumpKw = 400, RodsFor = 8; const int Most = 4000;
    static readonly (double share, double tau)[] Left = { (.03, 60), (.02, 1800), (.012, 50000) };
    /// <summary>Neutrons one fission can spare, put into neptunium: kg of plutonium-238 a joule.</summary>
    public const double PuPerJ = 1 / 8.1e13;

    /// <summary>A reactor's core as it was built.</summary>
    public sealed class Core
    {
        public BlockEntity E; public readonly List<BlockEntity> Fuel = new(), Targets = new(), Pumps = new(); public readonly List<BlockPos> Steam = new();
        /// <summary>The cells inside its walls; the blocks that belong to it (fuel, targets, pumps, steam generators).</summary>
        public HashSet<long> Inside = new(); public readonly HashSet<long> Parts = new();
        public int Rods; public string Why = "NOT LOOKED AT YET"; public bool Closed => Why == null; internal double Look;
        /// <summary>Heat (J) it can give this machine step, what went since its own last step; J it wants to be rid of.</summary>
        public double Offer, Used, Dump; double reserved, at = -1;
        public double Full => Fuel.Count * FuelW; public double WaterFull => (Fuel.Count * .5 + Math.Max(0, Inside.Count - Fuel.Count - Targets.Count)) * 1000;
        public bool NeedsPumps;
        /// <summary>Its middle (the fuel's), in the world.</summary>
        public V3 Middle { get { V3 s = new(); if (Fuel.Count == 0) return E.Pos.Center; foreach (var f in Fuel) s += f.Pos.Center; return s / Fuel.Count; } }
        public double Reserve(double j) { if (at != Kinetics.Clock) { at = Kinetics.Clock; reserved = 0; } double got = Math.Min(j, Math.Max(0, Offer - reserved)); reserved += got; return got; }
        internal void Forget() { Fuel.Clear(); Targets.Clear(); Pumps.Clear(); Steam.Clear(); Parts.Clear(); Inside = new(); Rods = 0; }
    }
    static readonly ConditionalWeakTable<BlockEntity, Core> cores = new();
    /// <summary>The core a pump, a steam generator or a fuel block belongs to.</summary>
    static readonly Dictionary<long, Core> byCell = new();
    public static void Reset() => byCell.Clear();
    public static Core Of(BlockEntity e) => cores.GetValue(e, k => new Core { E = k });
    public static Core At(BlockPos p) => byCell.TryGetValue(p.Key, out var c) && c.Parts.Contains(p.Key) && BlockStates.entities.TryGetValue(c.E.Pos.Key, out var e) && e == c.E ? c : null;
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);

    static bool Wall(int id) => DEFS[id]?.HasTag("reactor_wall") ?? false;
    static bool Open(int id) => id == 0 || id == Water || BEH[id] is ReactorFuelBehavior or IsotopeTargetBehavior;
    /// <summary>Looks through the room behind it: closed all round by reactor blocks, what is in it and in its walls. (Land not loaded: it stays as it was.)</summary>
    static void Survey(Core c)
    {
        var e = c.E; if (!e.Pos.Loaded) return; var (dx, dy, dz) = WaterMachines.Dir(e); BlockPos start = default; bool found = e.Pos.TryOffset(-dx, -dy, -dz, out start) && start.Loaded && Open(start.Id);
        for (int t = 0; t < 6 && !found; t++) found = e.Pos.TryStep(t, out start, out _) && start.Loaded && BEH[start.Id] is ReactorFuelBehavior;
        if (!found) { c.Forget(); c.Why = "NO CORE BEHIND IT: PUT IT IN THE WALL, ITS FRONT OUTWARDS"; return; }
        var seen = new HashSet<long> { start.Key }; var inside = new HashSet<long> { start.Key }; var q = new Queue<BlockPos>(); q.Enqueue(start); var touch = new List<(BlockPos n, int face)>(); var fuel = new List<BlockEntity>(); var targets = new List<BlockEntity>(); var pumps = new List<BlockEntity>(); var steam = new List<BlockPos>(); int rods = 0; string why = null;
        while (q.Count > 0)
        {
            var p = q.Dequeue(); int id = p.Id; if (BEH[id] is ReactorFuelBehavior) fuel.Add(BlockStates.EntityOrNew(p, id)); else if (BEH[id] is IsotopeTargetBehavior) targets.Add(BlockStates.EntityOrNew(p, id));
            if (inside.Count > Most) { why = "ITS WALLS ARE NOT CLOSED"; break; }
            p.Touching(touch); foreach (var (n, _) in touch)
            {
                if (!n.Loaded) return; if (!seen.Add(n.Key)) continue; int i = n.Id; if (Open(i)) { inside.Add(n.Key); q.Enqueue(n); continue; }
                if (!Wall(i)) { why ??= $"NOT CLOSED: {DEFS[i]?.Name.ToUpperInvariant()} AT X{n.X} Y{n.Y} Z{n.Z} IS NO REACTOR WALL"; continue; }
                if (i == ControlRod) rods++; else if (i == SteamGenerator) steam.Add(n); else if (BEH[i] is ReactorPumpBehavior) pumps.Add(BlockStates.EntityOrNew(n, i));
            }
        }
        c.Forget(); c.Fuel.AddRange(fuel); c.Targets.AddRange(targets); c.Pumps.AddRange(pumps); c.Steam.AddRange(steam); c.Rods = rods; c.Inside = inside;
        if (byCell.Count > 100000) byCell.Clear(); foreach (long k in fuel.Concat(targets).Concat(pumps).Select(b => b.Pos.Key).Concat(steam.Select(s => s.Key))) { byCell[k] = c; c.Parts.Add(k); }
        c.Why = why ?? (fuel.Count == 0 ? "NO FUEL IN IT" : rods * RodsFor < fuel.Count ? $"TOO FEW CONTROL RODS: {rods} FOR {fuel.Count} BLOCKS OF FUEL, ONE FOR EVERY {RodsFor} IS NEEDED" : pumps.Count == 0 ? "NO REACTOR PUMP IN ITS WALL" : steam.Count == 0 ? "NO STEAM GENERATOR IN ITS WALL" : null);
    }

    public void Plan(BlockEntity e, double dt, ref EnergyPlan p)
    {
        p.Demand = EnergyRules.Kw(2) * dt; var c = Of(e); c.Look -= dt; if (c.Look <= 0) { c.Look = 2; Survey(c); } if (c.Fuel.Count == 0) { c.Offer = c.Used = c.Dump = 0; c.NeedsPumps = false; e.SetNum("on", 0); return; }
        double full = c.Full, T = e.Num("temp") <= 0 ? 290 : e.Num("temp"), room = c.WaterFull, kg = Math.Min(e.Num("water"), room), wet = room > 0 ? kg / room : 0, run = c.Pumps.Count == 0 ? 0 : c.Pumps.Average(q => q.Num("run")), level = e.Num("level"), used = c.Used / dt; c.Used = 0;
        double C = c.Fuel.Count * 12e6 * (.35 + .65 * wet), avg = e.Num("load"); avg += (used - avg) * Math.Min(1, dt); e.SetNum("load", avg); bool on = e.Num("on") > 0; double since = on ? e.Num("since") + dt : 0; e.SetNum("since", since);
        // ---------- what shuts it down
        if (on)
        {
            // (started before it is full of water, it waits: without water there is no chain reaction to stop)
            bool going = level > .01; double starved = run < .5 && since > 8 ? e.Num("starved") + dt : 0; e.SetNum("starved", starved); // (their flywheels carry the pumps over a few seconds; and in the first step after a world is loaded none has had its power yet: every reactor shut down)
            int trip = !c.Closed ? 1 : going && wet < .4 ? 2 : c.Fuel.All(f => f.Num("burnt") >= 1) ? 3 : 0; if (trip == 0 && e.Num("protect") > 0) trip = T > Trip ? 4 : going && wet < .8 ? 2 : starved > 3 && going && e.Num("heat") + e.Num("decay") > Natural * full ? 5 : 0;
            if (trip > 0) { e.SetNum("trip", trip); e.SetNum("on", 0); on = false; }
        }
        // ---------- the rods; hotter, or short of water, it slows down by itself
        double want = on && wet > .8 ? Math.Clamp((avg + C * (Hot - T) / 15) / full, 0, Math.Clamp(e.Num("set") / 100, 0, 1)) : 0; level += Math.Clamp(want - level, -(on ? .2 : .5) * dt, .05 * dt); e.SetNum("level", level);
        double P = level * full * Math.Clamp((645 - T) / 40, 0, 1) * Math.Clamp((wet - .4) / .4, 0, 1) * (c.Closed ? 1 : 0), D = 0;
        for (int i = 0; i < 3; i++) { string k = i == 0 ? "d1" : i == 1 ? "d2" : "d3"; double d = e.Num(k); d += (P / full * Left[i].share - d) * (1 - Math.Exp(-dt / Left[i].tau)); e.SetNum(k, d); D += d * full; }
        // ---------- water in: cold, so it cools
        if (kg < room - .5)
        {
            double have = e.Num("thirst"), take = Math.Min(room - kg, 150 * c.Fuel.Count * dt); if (have < take)
            {
                var from = c.Pumps.Prepend(e).FirstOrDefault(q => CoolingLoop.Of(q.Pos).HasWater); e.SetNum("dry", from == null ? 1 : 0); if (from != null) have += CoolingLoop.Of(from.Pos).Drink((int)Math.Ceiling((take - have) / 125)) * 125;
            }
            take = Math.Min(take, have); e.SetNum("thirst", have - take); T -= take * 4200 * Math.Max(0, T - 290) / C; kg += take;
        }
        else e.SetNum("dry", 0);
        // ---------- heat in, heat out
        T += (P + D - used - 500 * c.Fuel.Count * Math.Max(0, T - 290)) * dt / C; if (T > Relief && kg > 0) { double boil = Math.Min(kg, (T - Relief) * C / 1.6e6); kg -= boil; T -= boil * 1.6e6 / C; e.SetNum("boiled", e.Num("boiled") + boil); }
        e.SetNum("temp", T); e.SetNum("water", kg); e.SetNum("heat", P); e.SetNum("decay", D); c.NeedsPumps = on ? P + D > Natural * full * .75 || T > Hot + 15 : T > 400 || D > .002 * full; /* (below that, hot water rising by itself carries the heat: the pumps stand still) */ double warm = on ? Math.Clamp((T - 555) / 25, 0, 1) : Math.Clamp((T - 470) / 100, 0, 1); // (running, it gives no more than it makes: its water stays hot)
        c.Offer = wet < .3 ? 0 : Math.Min(c.Pumps.Sum(q => q.Num("run")) * PumpW + Natural * full, c.Steam.Count * SteamW) * warm * dt; c.Dump = (on ? T > 592 ? C * (T - 590) / 10 : 0 : T > 480 ? D + C * (T - 480) / 60 : 0) * dt;
        // ---------- what it uses up, what it makes
        double burnt = e.Num("burning") + P * dt; if (burnt > full * 20 || !on && burnt > 0) { Burn(c, burnt); burnt = 0; } e.SetNum("burning", burnt); if (T > Melts) Melt(c);
    }
    static void Burn(Core c, double j)
    {
        double pu = j * PuPerJ * Math.Min(1, c.Targets.Count / (double)c.Fuel.Count) * Math.Max(1, EnergyRules.Mult); foreach (var t in c.Targets) t.SetNum("pu", Math.Min(IsotopeTargetBehavior.Holds, t.Num("pu") + pu / c.Targets.Count));
        foreach (var f in c.Fuel) { f.SetNum("burnt", f.Num("burnt") + j / c.Fuel.Count / FuelJ); if (f.Num("burnt") >= 1 && f.Pos.Loaded) { BlockStates.entities.Remove(f.Pos.Key); f.Pos.Set(SpentFuel); BEH[SpentFuel].OnPlace(f.Pos, SpentFuel); c.Look = 0; } }
    }
    static void Melt(Core c)
    {
        var e = c.E; foreach (var f in c.Fuel.Concat(c.Targets).ToArray()) if (f.Pos.Loaded) { BlockStates.entities.Remove(f.Pos.Key); f.Pos.Set(MeltedCore); BEH[MeltedCore].OnPlace(f.Pos, MeltedCore); BlockActions.NotifyNeighbors(f.Pos); }
        c.Forget(); c.Why = "ITS CORE MELTED"; e.SetNum("melted", 1); foreach (var k in new[] { "on", "level", "heat", "decay", "d1", "d2", "d3", "water", "load" }) e.SetNum(k, 0); e.SetNum("temp", 900);
    }
    public void Settle(BlockEntity e, double dt, double made, double got) { }

    /// <summary>Inside its walls: 2 million Sv an hour a metre from a block of fuel at full power; a big core hides most of itself. Shut down, what is left in the fuel.</summary>
    public (double at1m, V3 from, HashSet<long> own) Strength(BlockEntity e)
    {
        var c = Of(e); if (c.Fuel.Count == 0) return default; double p = (e.Num("heat") + .5 * e.Num("decay")) / FuelW, old = c.Fuel.Sum(ReactorFuelBehavior.Shine); return ((p * 2e12 + old) / Math.Pow(c.Fuel.Count, 1 / 3.0), c.Middle, c.Inside);
    }
    public string RadiantName => "REACTOR";

    // ---------- the screen
    public override void UiSet(BlockEntity e, string key, double v) { if (key == "on" && v > 0) { e.SetNum("trip", 0); e.SetNum("since", 0); Of(e).Look = 0; } if (key == "set") v = Math.Clamp(v, 1, 100); e.SetNum(key, v); }
    static readonly string[] Trips = { "", "THE CORE IS NOT AS IT SHOULD BE", "TOO LITTLE WATER IN IT", "ITS FUEL IS USED UP", "TOO HOT, ITS HEAT WAS NOT TAKEN AWAY", "ITS PUMPS HAVE NO POWER" };
    static string State(BlockEntity e)
    {
        var c = Of(e); double T = e.Num("temp"); if (e.Num("melted") > 0 && c.Fuel.Count == 0) return "MELTED: THE CORE IS RUINED. KEEP AWAY"; if (!c.Closed) return c.Why; if (e.Num("on") > 0) return e.Num("water") < c.WaterFull * .8 ? e.Num("dry") > 0 ? "NO WATER: A LIQUID PIPE FROM A TANK OR A COOLING INTAKE TO IT OR A PUMP" : "FILLING WITH WATER, THEN IT STARTS" : T < 555 ? $"HEATING UP: {T - 273:0} OF {Hot - 273:0} C" : e.Num("load") < .05 * Math.Clamp(e.Num("set") / 100, 0, 1) * c.Full ? "READY, NOTHING TAKES ITS STEAM" : "RUNNING";
        string cool = e.Num("decay") > .002 * c.Full ? $"  STILL MAKES {UI.Watts(e.Num("decay"))}: PUMPS ON" : ""; return (e.Num("trip") > 0 ? $"SHUT ITSELF DOWN: {Trips[(int)e.Num("trip")]}" : e.Num("water") < c.WaterFull * .8 ? e.Num("dry") > 0 ? "NO WATER: A LIQUID PIPE FROM A TANK OR A COOLING INTAKE TO IT OR A PUMP" : "FILLING WITH WATER" : "SHUT DOWN") + cool;
    }
    public override string UiText(BlockEntity e, string key)
    {
        var c = Of(e); switch (key)
        {
            case "status": return State(e); case "on_text": return e.Num("on") > 0 ? "SHUT DOWN" : "START"; case "protect_text": return e.Num("protect") > 0 ? "SHUTS ITSELF DOWN: YES" : "SHUTS ITSELF DOWN: NO";
            case "power_text": return $"Heat {UI.Watts(e.Num("heat") + e.Num("decay"))} of {UI.Watts(c.Full)}; the turbines take {UI.Watts(e.Num("load"))}";
            case "temp_text": return !c.Closed ? "" : $"Water {Math.Max(0, e.Num("temp") - 273):0} C, {e.Num("water") / 1000:0.0} of {c.WaterFull / 1000:0.0} t of it";
            case "core_text": return $"{c.Fuel.Count} fuel, {c.Rods} rods, {c.Pumps.Count} pumps and {c.Steam.Count} steam generators for {UI.Watts(Math.Min(c.Pumps.Count * PumpW, c.Steam.Count * SteamW))}{(c.Targets.Count > 0 ? $", {c.Targets.Count} targets" : "")}";
            case "fuel_text": { if (c.Fuel.Count == 0) return ""; double left = 1 - c.Fuel.Average(f => Math.Min(1, f.Num("burnt"))); return $"Fuel {(left * 100).ToString(left > .999 ? "0.000" : "0.0", CultureInfo.InvariantCulture)} %: {left * 4:0.00} years at full power"; }
            case "protect_note": return e.Num("protect") > 0 ? "when too hot, short of water or without power for its pumps" : "YOU MUST WATCH IT YOURSELF: IT CAN MELT NOW"; default: return null;
        }
    }
    public override string Describe(BlockEntity e) { var c = Of(e); return $"REACTOR: {State(e)}  HEAT {UI.Watts(e.Num("heat") + e.Num("decay"))} / {UI.Watts(c.Full)}  {Math.Max(0, e.Num("temp") - 273):0} C  {c.Fuel.Count} FUEL"; }
}

/// <summary>A block of reactor fuel: 3.5 t of uranium with 4.5 % of it U-235, in rods with water between. "burnt": 0 fresh, 1 used up (<see cref="ReactorBehavior.FuelJ"/>). Once used it shines.</summary>
public sealed class ReactorFuelBehavior : BlockBehavior, IRadiant
{
    public override void OnPlace(BlockPos p, int id) { BlockStates.EntityOrNew(p, id); EnergyNet.Changed(); }
    public static double Shine(BlockEntity e) => e.Num("burnt") is > 1e-7 and var b ? 1e9 * Math.Min(1, .02 + 20 * b) : 8;
    public (double at1m, V3 from, HashSet<long> own) Strength(BlockEntity e) => ReactorBehavior.At(e.Pos) != null ? default : (Shine(e), e.Pos.Center, null);
    public string RadiantName => "REACTOR FUEL";
    /// <summary>Fuel hardly used comes back as it is; else it is spent: nobody opens it to take out the rest.</summary>
    public override IEnumerable<ItemStack> Harvest(BlockPos p, int id, int state) => BlockStates.Entity(p)?.Num("burnt") > .01 ? new[] { new ItemStack(GameAssets.ItemReg.Id("spent_fuel"), 1) } : null;
    public override string Describe(BlockEntity e) => $"{(1 - Math.Min(1, e.Num("burnt"))) * 100:0.0} % LEFT{(ReactorBehavior.At(e.Pos) != null ? "" : e.Num("burnt") > 1e-7 ? "  USED: KEEP AWAY FROM IT" : "  FRESH: SAFE TO TOUCH")}";
}
/// <summary>Spent fuel, or a core that melted: they only shine.</summary>
public sealed class RadiantBlockBehavior : BlockBehavior, IRadiant
{
    readonly double at1m; public string RadiantName { get; } public RadiantBlockBehavior(double s, string name) { at1m = s; RadiantName = name; }
    public override void OnPlace(BlockPos p, int id) { BlockStates.EntityOrNew(p, id); EnergyNet.Changed(); } // (the networks' look through all blocks finds what shines)
    public (double at1m, V3 from, HashSet<long> own) Strength(BlockEntity e) => (at1m, e.Pos.Center, null);
}
/// <summary>Isotope target: neptunium among the fuel takes up spare neutrons and becomes plutonium-238, the heat of radioisotope generators. One holds 4 kg. A reactor makes a kilogram out of 22 GWh of
/// heat at best (the world's multiplier speeds it up: no energy can be won this way round).</summary>
public sealed class IsotopeTargetBehavior : BlockBehavior
{
    public const double Holds = 4; public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id); static bool Done(BlockEntity e) => e != null && e.Num("pu") >= Holds - 1e-9;
    public override IEnumerable<ItemStack> Harvest(BlockPos p, int id, int state) => Done(BlockStates.Entity(p)) ? new[] { new ItemStack(GameAssets.ItemReg.Id("plutonium_238"), 1) } : null;
    public override string Describe(BlockEntity e) => $"PLUTONIUM-238: {e.Num("pu"):0.000} OF {Holds:0} KG{(Done(e) ? ", READY: BREAK IT TO GET IT" : ReactorBehavior.At(e.Pos) == null ? "  PUT IT IN A REACTOR'S CORE" : "")}";
}
/// <summary>Reactor pump, in the core's wall: 200 MW of heat out of the fuel into the steam generators, for 400 kW. A liquid pipe at it fills the core. "run": the share of its power it gets.</summary>
public sealed class ReactorPumpBehavior : BlockBehavior, IEnergyMachine, ICoolingLoop
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p) { double want = ReactorBehavior.At(e.Pos) is { NeedsPumps: true } ? EnergyRules.Kw(ReactorBehavior.PumpKw) * dt : 0; e.SetNum("want", want); p.Demand = want; if (want <= 0) e.SetNum("run", 0); }
    public void Settle(BlockEntity e, double dt, double made, double got) { double w = e.Num("want"); e.SetNum("run", w > 0 ? Math.Min(1, got / w) : 0); }
    public override string Describe(BlockEntity e) => ReactorBehavior.At(e.Pos) is not { } c ? "IN NO REACTOR'S WALL" : !c.NeedsPumps ? "STANDS STILL: THE REACTOR IS COLD" : $"RUNS AT {e.Num("run"):P0}  {Units.P(EnergyRules.Kw(ReactorBehavior.PumpKw) * e.Num("run"))}";
}
