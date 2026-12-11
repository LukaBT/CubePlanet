namespace CubePlanet;

/// <summary>
/// The big station's propellant depot (VESSELS.md section 28): beside the habitat on its -x side, a liquid oxygen tank (+y) and a liquid
/// methane tank (-y), boxes of tank walls with a Tank Port each, empty; a fuel line from their ports to the axial docking hatch, out of the
/// habitat's end wall through Pipe Feedthroughs beside the hatch; eleven 200 bar gas bottles on a gas line the same way. A docked ship's
/// lines join these through the two hatches: its Propellant Pump fills the depot (or, reversed, takes from it), its compressor the bottles.
/// </summary>
public static partial class DemoWorld
{
    /// <summary>Builds the depot on the still part sp (o: along its axis, Zo(o) its z; the habitat's end wall at o = 33 with the 3 x 3
    /// docking hatch in it); returns a line for the log (or null and why).</summary>
    static string BuildStationDepot(Vessel sp, Func<int, int> Zo, out string why)
    {
        why = null; int put = 0; string bad = null;
        int Id(string n) => GameAssets.BlockReg.Id(n);
        bool Put(int a, int c, int o, string n, bool replace = false)
        {
            if (!replace && sp.Get(a, c, Zo(o)) != 0) { bad ??= $"the depot: something at {a} {c} {o} ({DEFS[sp.Get(a, c, Zo(o))]?.Name})"; return false; }
            int id = Id(n); sp.Set(a, c, Zo(o), id, 0, DEFS[id].State.Entity.Count > 0 ? new BlockEntity(default, id, DEFS[id].State) : null); put++; return true;
        }
        const int End = 33, A0 = -13, A1 = -7, O0 = 21, PortO = 30;
        // the two tanks: x -13..-7, o 21..33; oxygen y 1..9, methane y -9..-1 (5 x 7 x 11 inside each)
        foreach (var (c0, c1) in new[] { (1, 9), (-9, -1) })
            for (int a = A0; a <= A1; a++) for (int c = c0; c <= c1; c++) for (int o = O0; o <= End; o++)
                        if (a == A0 || a == A1 || c == c0 || c == c1 || o == O0 || o == End) Put(a, c, o, "tank_wall");
        // their ports in their inner walls (x -7), the fuel line just outside them up and down x = -6, over to the end wall at o 33
        Put(A1, 4, PortO, "tank_port", true); Put(A1, -4, PortO, "tank_port", true);
        for (int c = -4; c <= 4; c++) Put(-6, c, PortO, "liquid_pipe");
        for (int o = PortO + 1; o <= End; o++) Put(-6, 0, o, "liquid_pipe");
        Put(-5, 0, End, "liquid_pipe");
        // the end wall beside the hatch (its cells x -1..1): feedthroughs out to its corner, one more over it for the gas
        foreach (var (a, c) in new[] { (-2, 0), (-3, 0), (-4, 0), (-4, 1) }) Put(a, c, End, "pipe_feedthrough", true);
        // the gas: a line along x = -5, y 1 from the corner's feedthrough back to o 22, the bottles on it (y 2)
        for (int o = 22; o <= End; o++) Put(-5, 1, o, "gas_pipe");
        int bottles = 0; for (int o = 22; o <= 32; o++) if (Put(-5, 2, o, "high_pressure_tank")) bottles++;
        if (bad != null) { why = bad; return null; }
        // the tanks' rooms: oxygen and methane, empty
        var e1 = sp.Entity(A1, 4, Zo(PortO)); var e2 = sp.Entity(A1, -4, Zo(PortO)); e1?.SetNum("prop", 1); e2?.SetNum("prop", 2);
        var lox = GasRooms.Form(sp.At(A1, 4, Zo(PortO))); var ch4 = GasRooms.Form(sp.At(A1, -4, Zo(PortO)));
        if (lox == null || ch4 == null || lox.Leaking || ch4.Leaking) { why = "the depot's tanks didn't close"; return null; }
        double loxT = lox.Free * Propellants.Density("liquid_oxygen"), ch4T = ch4.Free * Propellants.Density("liquid_methane");
        return $"DEPOT {put} blocks: liquid oxygen {lox.Free:0} m3 ({Mass.Text(loxT)} full), liquid methane {ch4.Free:0} m3 ({Mass.Text(ch4T)} full), " +
               $"{bottles} gas bottles (200 bar), empty; fuel and gas lines through the habitat's end wall to the docking hatch";
    }
}
