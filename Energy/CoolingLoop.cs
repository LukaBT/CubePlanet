namespace CubePlanet;

/// <summary>A block that takes part in a cooling loop: it lets the loop's water through.</summary>
public interface ICoolingLoop { }
/// <summary>A generator with a transformer of its own: it works on a cable of any voltage.</summary>
public interface IAnyVoltage { }

/// <summary>
/// The cooling loop of steam turbines and small reactors: liquid pipes, and the blocks they reach or that touch each other: cooling water intakes, cooling towers, radiator panels, tanks by their valves.
/// What heat a machine may give off is shared out each machine step: first to the coldest place (a colder end makes more electricity out of the same heat).
/// </summary>
public sealed class CoolingLoop
{
    /// <summary>K: river or sea water, a cooling tower.</summary>
    public const double RiverT = 295, TowerT = 310;
    public readonly List<BlockEntity> Intakes = new(), Towers = new(), Panels = new(); readonly List<BlockPos> valves = new(); bool whole = true;
    double until, step = -1, asked = -9, river, tower, usedRiver, usedTower, panelNow, leftRiver, leftTower, leftPanel;
    static readonly Dictionary<long, CoolingLoop> of = new();
    public static void Reset() => of.Clear();

    /// <summary>The loop a machine is on (looked up anew every two seconds; what lies in land not loaded stays as it was).</summary>
    public static CoolingLoop Of(BlockPos p)
    {
        double now = Kinetics.Clock; if (of.TryGetValue(p.Key, out var l) && now < l.until && l.until - now < 3) return l; if (l != null && !p.Loaded) { l.until = now + 2; return l; }
        if (of.Count > 20000) of.Clear(); var n = new CoolingLoop { until = now + 2 }; var seen = new HashSet<long> { p.Key }; var q = new Queue<BlockPos>(); q.Enqueue(p); var touch = new List<(BlockPos n, int face)>(); var mine = new List<long> { p.Key };
        while (q.Count > 0 && seen.Count < 60000)
        {
            var c = q.Dequeue(); int id = c.Id; if (BEH[id] is ICoolingLoop)
            {
                mine.Add(c.Key); if (BlockStates.entities.TryGetValue(c.Key, out var e)) { if (BEH[id] is CoolingIntakeBehavior) n.Intakes.Add(e); else if (BEH[id] is CoolingTowerBehavior) n.Towers.Add(e); else if (BEH[id] is RadiatorPanelBehavior) n.Panels.Add(e); }
            }
            else if (GasRooms.IsValve(id)) { n.valves.Add(c); continue; }
            else if (BlockStates.entities.ContainsKey(c.Key)) continue; // (a pump or a pipe valve ends it)
            c.Touching(touch); foreach (var (t, _) in touch) { if (!t.Loaded) { n.whole = false; continue; } int i = t.Id; if ((WaterMachines.IsPipe(i) || BEH[i] is ICoolingLoop) && seen.Add(t.Key)) q.Enqueue(t); }
        }
        if (l != null && !n.whole && l.whole) { l.until = now + 2; return l; }
        if (l != null) (n.step, n.asked, n.river, n.tower, n.panelNow, n.usedRiver, n.usedTower, n.leftRiver, n.leftTower, n.leftPanel) = (l.step, l.asked, l.river, l.tower, l.panelNow, l.usedRiver, l.usedTower, l.leftRiver, l.leftTower, l.leftPanel);
        foreach (long k in mine) of[k] = n; return n;
    }

    /// <summary>A new machine step: the last one's heat is settled (towers drink), what each can take now is worked out.</summary>
    void Begin()
    {
        double now = Kinetics.Clock; if (step == now) return; step = now; PanelUse = panelNow;
        foreach (var e in Intakes) ((CoolingBlock)BEH[e.BlockId]).Took(e, usedRiver * CoolingBlock.Cap(e), this); foreach (var e in Towers) ((CoolingBlock)BEH[e.BlockId]).Took(e, usedTower * CoolingBlock.Cap(e), this);
        river = Intakes.Sum(CoolingBlock.Cap); tower = Towers.Sum(CoolingBlock.Cap); usedRiver = usedTower = panelNow = 0; leftRiver = leftTower = leftPanel = 1;
    }
    /// <summary>A machine has heat for it: pumps and fans start.</summary>
    public void Ask() { Begin(); asked = step; }
    public bool Asked { get { Begin(); return Kinetics.Clock - asked is >= 0 and < 2; } }
    /// <summary>Reserves room for so much heat (W) at a place: 0 river, 1 tower, 2 panels as hot as the machine makes them (K). What it got.</summary>
    public double Reserve(int place, double w, double panelT)
    {
        Begin(); double cap = place == 0 ? river : place == 1 ? tower : PanelW(panelT), left = place == 0 ? leftRiver : place == 1 ? leftTower : leftPanel; if (cap <= 0 || w <= 0 || left <= 0) return 0;
        double got = Math.Min(w, left * cap); left -= got / cap; if (place == 0) leftRiver = left; else if (place == 1) leftTower = left; else leftPanel = left; return got;
    }
    /// <summary>So much heat (W) went there.</summary>
    public void Use(int place, double w, double panelT) { if (place == 0) usedRiver += w / Math.Max(1, river); else if (place == 1) usedTower += w / Math.Max(1, tower); else panelNow += w / Math.Max(1, PanelW(panelT)); }
    /// <summary>The share of its panels in use.</summary>
    public double PanelUse { get; private set; }
    readonly Dictionary<double, double> panelW = new(); double panelAt = -9;
    /// <summary>What its panels give off at so many K (W).</summary>
    public double PanelW(double t) { if (Kinetics.Clock - panelAt is < 0 or > 1) { panelW.Clear(); panelAt = Kinetics.Clock; } if (!panelW.TryGetValue(t, out double w)) panelW[t] = w = Panels.Sum(e => RadiatorPanelBehavior.Watts(e, t)); return w; }

    static GasRoom Pool(BlockPos v) => v.Loaded && GasRooms.Of(v) is { Cells: not null, Leaking: false } r && r.Holds == Water && r.Water >= 1 ? r : null;
    /// <summary>Is there water in reach: an intake in some, or a tank with some?</summary>
    public bool HasWater => Intakes.Any(e => CoolingIntakeBehavior.Wet(e)) || valves.Any(v => Pool(v) != null);
    /// <summary>Takes so many units (125 kg) of water out of a tank, or out of the water an intake stands in. What it got.</summary>
    public int Drink(int units)
    {
        int got = 0; foreach (var v in valves) { if (got >= units) return got; if (Pool(v) is not { } r) continue; int n = (int)Math.Min(units - got, Math.Floor(r.Water + 1e-9)); r.Water -= n; got += n; }
        foreach (var e in Intakes) { if (got >= units) break; got += CoolingIntakeBehavior.Draw(e, units - got); } return got;
    }
}

/// <summary>A block that gives a cooling loop's heat away with a pump or fans of its own. Numbers: "powered" (share of the power it wanted), "site" (1: it stands where it can work), "heat" (W).</summary>
public abstract class CoolingBlock : BlockBehavior, IEnergyMachine, ICoolingLoop
{
    public abstract double MaxW { get; }
    public abstract double KW { get; }
    /// <summary>Where it stands: 1 as it should, less in thin air, 0 not at all.</summary>
    protected abstract double Site(BlockEntity e, CoolingLoop l);
    public static double Cap(BlockEntity e) => BEH[e.BlockId] is CoolingBlock b ? b.MaxW * e.Num("powered") * e.Num("site") : 0;
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p)
    {
        var l = CoolingLoop.Of(e.Pos); double t = e.Num("look") - dt; if (t <= 0) { t = 1; if (e.Pos.Loaded) e.SetNum("site", Site(e, l)); } e.SetNum("look", t);
        double want = l.Asked && e.Num("site") > 0 ? EnergyRules.Kw(KW) * Math.Clamp(1.5 * e.Num("heat") / MaxW, .1, 1) * dt : 0; e.SetNum("want", want); p.Demand = want; if (want <= 0) { e.SetNum("powered", 0); e.SetNum("heat", 0); }
    }
    public void Settle(BlockEntity e, double dt, double made, double got) { double w = e.Num("want"); e.SetNum("powered", w > 0 ? Math.Min(1, got / w) : 0); e.SetNum("power", got / dt); }
    /// <summary>It took so much heat (W) in the last step.</summary>
    internal virtual void Took(BlockEntity e, double w, CoolingLoop l) => e.SetNum("heat", w);
    /// <summary>Heat that leaves as steam: kg of water gone in a machine step, a unit at a time. False: there was none left.</summary>
    protected static bool Steam(BlockEntity e, double w, Func<int, int> drink) { double kg = e.Num("thirst") + w * .1 / 2.26e6; bool ok = true; if (kg >= 125) { int n = (int)(kg / 125); ok = drink(n) == n; kg -= n * 125; } e.SetNum("thirst", kg); return ok; }
    protected abstract string Wrong(BlockEntity e);
    public override string Describe(BlockEntity e) => e.Num("site") <= 0 ? Wrong(e) : !CoolingLoop.Of(e.Pos).Asked ? "IDLE: NO TURBINE OR REACTOR ON ITS PIPES HAS HEAT FOR IT" : e.Num("powered") <= 0 ? $"NO POWER: NEEDS {Units.P(EnergyRules.Kw(KW))}" : $"TAKES {UI.Watts(e.Num("heat"))} OF {UI.Watts(MaxW * e.Num("site"))} AWAY  {Units.P(e.Num("power"))}";
}

/// <summary>Cooling water intake: in or beside a river, a lake or the sea (a methane lake too), its pump sends 1.7 m^3 a second round the loop, 10 K warmer on the way back: 70 MW for 150 kW. A
/// pool somebody filled takes it too, but boils away by it.</summary>
public sealed class CoolingIntakeBehavior : CoolingBlock
{
    public override double MaxW => 70e6;
    public override double KW => 150;
    static bool Find(BlockEntity e, out WC c)
    {
        c = default; if (World.Void) return false; bool Is(BlockPos q) => q.Loaded && !q.Core && q.V == 0 && (q.Id == Water || q.Id == SeaId);
        if (e.Pos.V != 0) { V3 at = e.Pos.Center; if (BlockPos.TryAt(at.X, at.Y, at.Z, out var q) && Is(q)) { c = Wcell(q.B, q.F, q.X, q.Y, q.Z); return c.ok; } return false; }
        for (int d = 0; d < 6; d++) if (e.Pos.TryStep(d, out var n, out _) && Is(n)) { c = Wcell(n.B, n.F, n.X, n.Y, n.Z); if (c.ok) return true; } return false;
    }
    static bool Natural(WC c) => Strata.Gen(World.bands[c.b], c.F, c.X, c.Y, c.Z) == c.id;
    public static bool Wet(BlockEntity e) => Find(e, out var c) && c.id == Water;
    protected override double Site(BlockEntity e, CoolingLoop l) { bool ok = Find(e, out var c); e.SetNum("pond", ok && !Natural(c) ? 1 : 0); return ok ? 1 : 0; }
    internal static int Draw(BlockEntity e, int units) => Find(e, out var c) && c.id == Water ? Natural(c) ? units : WaterSim.TakeWater(c, units) : 0;
    internal override void Took(BlockEntity e, double w, CoolingLoop l) { base.Took(e, w, l); if (e.Num("pond") > 0) Steam(e, w, n => Draw(e, n)); }
    protected override string Wrong(BlockEntity e) => "NO WATER BESIDE IT: PUT IT IN A RIVER, A LAKE OR THE SEA";
}

/// <summary>Cooling tower: water falls through air that fans blow up, a little of it evaporates and takes 20 MW with it: 9 kg a second. It needs air round it and water: an intake or a tank on its pipes.</summary>
public sealed class CoolingTowerBehavior : CoolingBlock
{
    public override double MaxW => 20e6;
    public override double KW => 100;
    protected override double Site(BlockEntity e, CoolingLoop l) { var a = Atmosphere.At(e.Pos); double air = a.Indoor ? 0 : a.Density; e.SetNum("air", air); return air < .05 || !l.HasWater ? 0 : Math.Clamp(air / 1.1, 0, 1); }
    internal override void Took(BlockEntity e, double w, CoolingLoop l) { base.Took(e, w, l); if (!Steam(e, w, l.Drink)) e.SetNum("site", 0); }
    protected override string Wrong(BlockEntity e) => e.Num("air") < .05 ? "NO AIR TO SPEAK OF ROUND IT: USE RADIATOR PANELS" : "NO WATER: PIPE IT TO A TANK'S VALVE OR A COOLING WATER INTAKE";
}

/// <summary>Radiator panel, 3 x 3 m: gives heat off as light nobody sees, from both sides; the only way in a vacuum. 31 kW from a turbine's loop (157 C), 57 kW from a small reactor's (227 C); some more in air.</summary>
public sealed class RadiatorPanelBehavior : BlockBehavior, ICoolingLoop
{
    public const double Area = 18;
    public override void OnPlace(BlockPos p, int id) { var m = Electric.MainPart(p); BlockStates.EntityOrNew(m, id); }
    public static double Watts(BlockEntity e, double t)
    {
        if (Atmosphere.At(e.Pos).Indoor) return 0; var o = Atmosphere.Outside(e.Pos); double ts = o.IsVacuum ? GasRooms.SpaceT : o.T; return Math.Max(0, .9 * RadiatorBehavior.Sigma * Area * (Math.Pow(t, 4) - Math.Pow(ts, 4)) + (o.IsVacuum ? 0 : 10 * Area * (t - ts) * Math.Min(1, o.Bar)));
    }
    public override string Describe(BlockEntity e) { var l = CoolingLoop.Of(e.Pos); return Atmosphere.At(e.Pos).Indoor ? "IN A ROOM: IT ONLY WORKS OUTSIDE" : $"UP TO {UI.Watts(Watts(e, 430))} FROM A TURBINE, {UI.Watts(Watts(e, 500))} FROM A SMALL REACTOR  {l.Panels.Count} PANELS ON ITS LOOP, {Math.Min(1, l.PanelUse):P0} IN USE"; }
}
