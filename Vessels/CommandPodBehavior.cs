namespace CubePlanet;

/// <summary>Command pod on the planet: using it shows what would become a vessel (outlined, with block count and mass); using it again within
/// a few seconds assembles it (<see cref="VesselAssembly"/>). On a vessel, see <see cref="Vessels.Use"/>.</summary>
public sealed class CommandPodBehavior : BlockBehavior
{
    public override bool Usable => true;
    static long askT; static BlockPos askPos;
    public override bool OnUse(BlockPos p, int id, int state) => Assemble(p);
    /// <summary>What it would become, shown; asked again within a few seconds: made a vessel.</summary>
    public static bool Assemble(BlockPos p)
    {
        var plan = VesselAssembly.Make(p); long now = Environment.TickCount64;
        if (!plan.Ok)
        {
            UI.Note(plan.Why, 4); Highlight.ClearMarks();
            if (plan.Bad is BlockPos b) Highlight.Mark(Highlight.CellCorners(b), 1f, .2f, .2f, 6);
            askT = 0; return true;
        }
        if (!askPos.Equals(p) || now - askT > 6000)
        {
            askPos = p; askT = now; Highlight.ClearMarks();
            foreach (var c in plan.Cells.Take(1500)) Highlight.Mark(Highlight.CellCorners(c), 1f, 1f, 1f, 6);
            UI.Note($"Assemble: {plan.Cells.Count} blocks, {Mass.Text(plan.Mass)}, {(double.IsNaN(plan.CoMHeight) ? "on no launch pad (it floats or falls where it is)" : $"centre of mass {plan.CoMHeight:0.0} m above the pad")}. Use again to assemble", 6);
            return true;
        }
        askT = 0; Highlight.ClearMarks();
        var v = VesselAssembly.Execute(plan);
        UI.Note($"{v.Name} assembled: {v.Count} blocks, {Mass.Text(v.Mass)}", 4);
        return true;
    }
}
