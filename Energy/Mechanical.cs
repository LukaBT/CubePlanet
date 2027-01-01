using System.Text.Json;

namespace CubePlanet;

/// <summary>A block that takes rotation power from its line (generators, millstones, sawmills, mechanical pumps).</summary>
public interface IRotationLoad
{
    /// <summary>Rotation power it would take now (E/s).</summary>
    double Wants(BlockEntity e);
    /// <summary>The power it gets this step (E/s; the line shares out what its sources make).</summary>
    void Work(BlockEntity e, double power, double dt);
}

/// <summary>Gearbox: joins shafts on all six sides (turns a line round a corner, splits it).</summary>
public sealed class GearboxBehavior : BlockBehavior, IKinetic
{
    static readonly (int, int, int)[] all = { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public (int x, int y, int z)[] Ports(BlockEntity e) => all;
    public override string Describe(BlockEntity e) => e.Num("turbines") > 0 ? $"{Kinetics.Rpm(e):0} RPM  LINE {Units.P(e.Num("line"))}" : "NOT DRIVEN";
}

/// <summary>
/// A machine processing items with rotation power (millstone, sawmill): definition key "processing": {"power": E/s it takes while working,
/// "recipes": [<see cref="ProcRecipe"/>, its "time" = E of rotation per batch]}. Takes rotation on any side but the top (a shaft from a turbine,
/// a motor or a gearbox); inventories "input", "output"; numbers "progress" (E done), "cook_time" (E needed).
/// Slower when the line gives it less than it wants.
/// </summary>
/// <para>With no shaft on it, it runs on current from a cable as every machine does (<see cref="IEnergyMachine"/>).</para>
public sealed class ProcessorBehavior : BlockBehavior, IKinetic, IRotationLoad, IEnergyMachine
{
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p) { if (e.Num("turbines") > 0) return; double w = Wants(e); if (w > 0) p.Demand = w * dt; else e.SetNum("cable", 0); }
    public void Settle(BlockEntity e, double dt, double made, double got) { if (e.Num("turbines") > 0) return; e.SetNum("cable", got / dt); if (got > 0) Work(e, got / dt, dt); }
    sealed class Spec { public double Power = 15; public List<ProcRecipe> Recipes = new(); }
    static readonly Dictionary<int, Spec> specs = new();
    static Spec SpecOf(int id)
    {
        lock (specs)
        {
            if (specs.TryGetValue(id, out var s)) return s;
            s = new Spec();
            if (DEFS[id] != null && DefinitionFile.Get(DEFS[id].Json, "properties.definition.processing") is { ValueKind: JsonValueKind.Object } j)
            {
                s.Power = DefinitionFile.Num(j, "power", 15);
                s.Recipes = Processing.Parse(DefinitionFile.Get(j, "recipes"), $"block {DEFS[id].FullName}", 100);
            }
            return specs[id] = s;
        }
    }
    public static double PowerOf(int id) => SpecOf(id).Power;
    public static IReadOnlyList<ProcRecipe> RecipesOf(int id) => BEH[id] is ProcessorBehavior ? SpecOf(id).Recipes : Array.Empty<ProcRecipe>();
    static readonly (int, int, int)[] ports = { (1, 0, 0), (-1, 0, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public (int x, int y, int z)[] Ports(BlockEntity e) => ports;
    string Wanting(BlockEntity e) => Processing.Tell(e.Inv("input"), e.Inv("output"), SpecOf(e.BlockId).Recipes);
    public override string UiText(BlockEntity e, string key) => key == "batch" ? Wanting(e) : null;
    ProcRecipe Job(BlockEntity e) => Processing.Job(e, SpecOf(e.BlockId).Recipes);
    /// <summary>What one turn of the crank by hand is worth (E; a small crusher's batch takes 120): slow, but it needs nothing else.</summary>
    public const double Turn = 12;
    public override void UiSet(BlockEntity e, string key, double v)
    {
        if (key != "crank") { base.UiSet(e, key, v); return; } var r = Job(e); if (r == null) { UI.Note(Wanting(e) is { Length: > 0 } w ? w : "There is nothing in it to work on", 2); return; }
        double was = e.Num("input_power"); Work(e, Turn / .1, .1); e.SetNum("input_power", was); Sounds.Of(e.BlockId, "hit", e.Pos, 6);
    }
    public double Wants(BlockEntity e) => Job(e) != null ? SpecOf(e.BlockId).Power : 0;
    public void Work(BlockEntity e, double power, double dt)
    {
        e.SetNum("input_power", power); var r = Job(e); if (r == null) { e.SetNum("progress", 0); return; }
        e.SetNum("cook_time", r.Time);
        double prog = e.Num("progress") + power * dt;
        if (prog >= r.Time) { prog = 0; Processing.Consume(e.Inv("input"), r); Processing.Give(e.Inv("output"), r); }
        e.SetNum("progress", prog);
    }
    public override string Describe(BlockEntity e)
    {
        var r = Job(e); if (r == null) return Wanting(e) is { Length: > 0 } w ? "IDLE: " + w : "IDLE: NOTHING IN IT";
        if (e.Num("turbines") == 0) return e.Num("cable") > 0 ? $"WORKING {Units.E(e.Num("progress"))} / {Units.E(r.Time)}  {Units.P(e.Num("cable"))} / {Units.P(SpecOf(e.BlockId).Power)}" : "NOT DRIVEN: NEEDS POWER FROM A CABLE, OR A SHAFT ON ANY SIDE BUT THE TOP";
        return $"WORKING {Units.E(e.Num("progress"))} / {Units.E(r.Time)}  ROTATION IN {Units.P(e.Num("input_power"))} / {Units.P(SpecOf(e.BlockId).Power)}  {Kinetics.Rpm(e):0} RPM";
    }
}

/// <summary>
/// Pipe valve: lets water flow from its back to its front through pipes on its own, driven by gravity and pressure (a pressurized tank
/// pushing water up a pipe, a siphon from a high lake to a low one), as fast as pipe friction allows: the energy per kg available
/// (g x the height difference + the pressure difference / 1000) all goes into friction, Q = sqrt(available / K). One way (a check valve:
/// nothing flows backwards). Right click: OPEN / CLOSED.
/// </summary>
public sealed class PipeValveBehavior : BlockBehavior
{
    public const double ValveLoss = .3, MaxFlow = 64;
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override bool Usable => true;
    public override bool OnUse(BlockPos p, int id, int state)
    {
        var e = BlockStates.EntityOrNew(p, id); if (e == null) return false;
        e.SetNum("closed", e.Num("closed") > 0 ? 0 : 1); UI.Note(e.Num("closed") > 0 ? "Valve CLOSED" : "Valve OPEN", 1.5); return true;
    }
    public override void OnTick(BlockEntity e, double dt)
    {
        int moved = 0; e.SetNum("q", 0);
        if (e.Num("closed") == 0 && e.Pos.Loaded)
        {
            var src = WaterMachines.IntakeEnd(e); var dst = src.Ok ? WaterMachines.OutletEnd(e, src.Liquid) : default;
            if (src.Ok && dst.Ok)
            {
                double g = WaterMachines.G(e.Pos), avail = -WaterMachines.SpecificEnergy(src, dst, g);
                double k = src.K + dst.K + ValveLoss * WaterMachines.MouthK(GameAssets.BlockReg.Id("liquid_pipe")) / WaterMachines.EndLoss + 2 * WaterMachines.MouthK(GameAssets.BlockReg.Id("liquid_pipe"));
                double q = avail > 0 ? Math.Min(MaxFlow, Math.Sqrt(avail / k)) : 0; e.SetNum("q", q); e.SetNum("drive", avail / Math.Max(g, 1e-6));
                double units = Math.Min(q * dt + e.Num("carry"), Math.Min(src.Available, dst.RoomFor(src.Liquid))); int n = (int)units; e.SetNum("carry", Math.Clamp(units - n, 0, 1));
                if (n > 0) moved = WaterMachines.Move(src, dst, n, WaterMachines.Dir(e));
            }
        }
        WaterMachines.Show(e, "flow", moved / dt);
    }
    public override string Describe(BlockEntity e) => e.Num("closed") > 0 ? "CLOSED" :
        $"OPEN  FLOW {e.Num("flow"):0.0} U/S  DRIVING HEAD {e.Num("drive"):0.0} BLOCKS" + (e.Num("drive") <= 0 ? "  (THE FRONT IS HIGHER OR UNDER MORE PRESSURE: NOTHING FLOWS)" : "");
}
