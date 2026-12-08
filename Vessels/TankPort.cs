namespace CubePlanet;

/// <summary>
/// The Tank Port (VESSELS.md section 19, step 1): a block in the wall of a sealed space, like a Valve (it forms that space's room), that
/// makes the whole space one tank of a rocket propellant: liquid hydrogen or liquid oxygen. A tank of any size and shape (a cylinder, a
/// box round a cabin) is its walls and one port; its liquid is the room's pool (GasRoom.Water / Liquid), not thousands of tank blocks.
/// Liquid pipes from the port take it to engines (VesselPhysics.FuelGroups: a port is a fuel line's end like a tank). Its mass is the
/// vessel's (Vessel.SetLump, spread over the room's cells: the centre of mass moves as it drains). Breached, it vents to space.
/// Its screen: the propellant, the tank's volume and what it holds, FILL (creative rules) and EMPTY.
/// </summary>
public sealed class TankPortBehavior : BlockBehavior
{
    /// <summary>The propellants a port can hold, by its "prop" setting (each a liquid block of the same name).</summary>
    public static readonly string[] Props = { "liquid_hydrogen", "liquid_oxygen", "liquid_methane" };
    static readonly string[] PropNames = { "LIQUID HYDROGEN", "LIQUID OXYGEN", "LIQUID METHANE" };
    /// <summary>How fast a breached tank vents (of what it holds per second, per hole).</summary>
    public const double VentRate = .05;

    public static string Prop(BlockEntity e) => Props[Math.Clamp((int)e.Num("prop"), 0, Props.Length - 1)];
    public static int LiquidOf(string prop) => GameAssets.BlockReg.Id(prop);
    /// <summary>The tank behind this port: the room it formed (it is that room's valve), or null.</summary>
    public static GasRoom Tank(BlockPos p) => GasRooms.Of(p) is { } r && r.Valve.Key == p.Key ? r : null;
    /// <summary>Kg of liquid in a room's pool.</summary>
    public static double Kg(GasRoom r) => r == null || r.Holds == 0 ? 0 : r.Water * GasRoom.Unit * LiquidDensity[r.Holds];

    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override bool Usable => true;
    public override bool OnUse(BlockPos p, int id, int state) { if (Tank(p) == null) GasRooms.Form(p); return false; } // its screen
    public override void OnTick(BlockEntity e, double dt)
    {
        var r = Tank(e.Pos);
        if (r != null && r.Leaking && r.Water > 0) r.Water *= Math.Exp(-dt * VentRate * Math.Max(1, r.Holes)); // breached: it vents to space
        double c = e.Num("form_t") - dt; if (c > 0) { e.SetNum("form_t", c); return; }
        e.SetNum("form_t", 1); GasRooms.Request(e.Pos);
    }

    public override void UiSet(BlockEntity e, string key, double val)
    {
        var r = Tank(e.Pos) ?? GasRooms.Form(e.Pos);
        switch (key)
        {
            case "prop":
                if (r != null && Kg(r) > 0 && r.Holds != LiquidOf(Props[Math.Clamp((int)val, 0, Props.Length - 1)])) { UI.Note("EMPTY it first: a tank holds one liquid", 2.5); return; }
                e.SetNum("prop", val); return;
            case "fill":
                if (r == null) { UI.Note("No tank: put the port in the wall of a sealed space (airtight blocks)", 3); return; }
                if (r.Leaking) { UI.Note("It leaks: seal its walls first", 2.5); return; }
                r.Write(new Contents()); r.Liquid = LiquidOf(Prop(e)); r.Water = r.Free / GasRoom.Unit; // to the brim, no gas left
                UI.Note($"Filled: {Mass.Text(Kg(r))} of {PropNames[Math.Clamp((int)e.Num("prop"), 0, Props.Length - 1)].ToLowerInvariant()}", 2); return;
            case "empty":
                if (r != null) r.Water = 0; return;
        }
    }

    public override string UiText(BlockEntity e, string key)
    {
        var r = Tank(e.Pos); int pi = Math.Clamp((int)e.Num("prop"), 0, Props.Length - 1); string prop = Props[pi];
        double rho = Propellants.Density(prop), full = r == null ? 0 : r.Free * rho, kg = Kg(r);
        switch (key)
        {
            case "prop_text": return PropNames[pi];
            case "status":
                if (r == null) return "No tank: put it in the wall of a sealed space (airtight blocks all round)";
                return $"{PropNames[pi][0]}{PropNames[pi][1..].ToLowerInvariant()} tank: {r.Free:N0} m3 inside, {Mass.Text(full)} full";
            case "status2":
                if (r == null) return "";
                if (r.Leaking) return $"LEAKING ({r.Holes} hole{(r.Holes == 1 ? "" : "s")}): venting to space, {Mass.Text(kg)} left";
                if (kg > 0 && r.Holds != LiquidOf(prop)) return $"Holds {Mass.Text(kg)} of something else: EMPTY it to use it for this";
                return $"Holds {Mass.Text(kg)} ({(full > 0 ? kg / full * 100 : 0):0} %)";
            case "hint": return "Pipe it to engines with an oxygen tank: oxygen 5.5-6 x the hydrogen, 3.6 x the methane";
        }
        return null;
    }

    public override string Describe(BlockEntity e) => Tank(e.Pos) is { } r ? $"TANK PORT: {UiText(e, "status")?.ToUpperInvariant()}  {UiText(e, "status2")?.ToUpperInvariant()}" : "TANK PORT: NO TANK (PUT IT IN THE WALL OF A SEALED SPACE)";

    // ---------- the tank's liquid as the vessel's mass ----------
    sealed class Shape { public int N; public V3 C; public double Xx, Yy, Zz, Xy, Xz, Yz; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GasRoom, Shape> shapes = new();
    /// <summary>A room's cells' middle and their mean second moments (vessel frame): its liquid spread evenly over them.</summary>
    static Shape ShapeOf(Vessel v, GasRoom r)
    {
        int n = r.CellCount; if (shapes.TryGetValue(r, out var s) && s.N == n) return s;
        s = new Shape { N = n }; double sx = 0, sy = 0, sz = 0;
        if (r.Cells != null)
            foreach (var c in r.Cells.List)
            {
                V3 q = v.Point(c.X + .5, c.Y + .5, c.Z + .5); sx += q.X; sy += q.Y; sz += q.Z;
                s.Xx += q.X * q.X; s.Yy += q.Y * q.Y; s.Zz += q.Z * q.Z; s.Xy += q.X * q.Y; s.Xz += q.X * q.Z; s.Yz += q.Y * q.Z;
            }
        if (n > 0) { s.C = new V3(sx / n, sy / n, sz / n); s.Xx /= n; s.Yy /= n; s.Zz /= n; s.Xy /= n; s.Xz /= n; s.Yz /= n; }
        shapes.AddOrUpdate(r, s); return s;
    }
    /// <summary>The vessel's mass made to hold what its tank ports' tanks hold now (each its own lump, spread over its cells); lumps of
    /// ports it no longer has go.</summary>
    public static void Lumps(Vessel v, IEnumerable<(int x, int y, int z)> ports)
    {
        var keep = new HashSet<long>();
        foreach (var (x, y, z) in ports)
        {
            long k = Vessel.CellKey(x, y, z); keep.Add(k);
            var r = Tank(v.At(x, y, z)); if (r is { Cells: null }) GasRooms.FillNow(r); double m = Kg(r); // (loaded and not filled yet: filled now)
            if (m <= 0 || r.CellCount == 0) { v.SetLump(k, 0, default, default); continue; }
            var s = ShapeOf(v, r); v.SetLump(k, m, s.C, (s.Xx, s.Yy, s.Zz, s.Xy, s.Xz, s.Yz));
        }
        v.DropLumpsBut(keep);
    }
}
