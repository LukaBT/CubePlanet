namespace CubePlanet;

/// <summary>
/// The Tank Port (VESSELS.md section 19, step 1): a block in the wall of a sealed space, like a Valve (it forms that space's room), that
/// makes the whole space one tank of a rocket propellant: liquid hydrogen or liquid oxygen. A tank of any size and shape (a cylinder, a
/// box round a cabin) is its walls and one port; its liquid is the room's pool (GasRoom.Water / Liquid), not thousands of tank blocks.
/// Liquid pipes from the port take it to engines (VesselPhysics.FuelGroups: a port is a fuel line's end like a tank). Its mass is the
/// vessel's (Vessel.SetLump, spread over the room's cells: the centre of mass moves as it drains). The gas over the liquid is kept between the
/// outside's pressure and what the walls hold (GasRooms.Relief). Broken open, the liquid runs out through the holes (GasRooms.RunOut).
/// Its screen: the propellant, the tank's volume and what it holds, FILL (creative rules) and EMPTY.
/// </summary>
public sealed class TankPortBehavior : BlockBehavior
{
    /// <summary>The propellants a port can hold, by its "prop" setting (each a liquid block of the same name).</summary>
    public static readonly string[] Props = { "liquid_hydrogen", "liquid_oxygen", "liquid_methane", "liquid_argon" };
    static readonly string[] PropNames = { "LIQUID HYDROGEN", "LIQUID OXYGEN", "LIQUID METHANE", "LIQUID ARGON" };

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
                if (r.Leaking) return $"BROKEN OPEN ({r.Holes} hole{(r.Holes == 1 ? "" : "s")}): {Mass.Text(kg)} left in it";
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
    internal static void Weigh(Vessel v, GasRoom r) => ShapeOf(v, r);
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
            var r = Tank(v.At(x, y, z)); if (r is { Cells: null }) GasRooms.FillNow(r); // (loaded and not filled yet: filled now)
            if (r == null && GasRooms.Carrying(v.At(x, y, z))) r = Tank(v.At(x, y, z)) ?? (GasRooms.Form(v.At(x, y, z)) is { } fr && fr.Valve.Key == v.At(x, y, z).Key ? fr : null); // (split off as a new vessel: its tank formed again now, its liquid with it, before its engines ask)
            double m = Kg(r);
            if (m <= 0 || r.CellCount == 0) { v.SetLump(k, 0, default, default); continue; }
            var s = ShapeOf(v, r); v.SetLump(k, m, s.C, (s.Xx, s.Yy, s.Zz, s.Xy, s.Xz, s.Yz));
        }
        // (a tank whose port itself was broken: what has not run out of it yet)
        foreach (var r in GasRooms.All.Values)
            if (r.Leaking && r.Valve.V == v.Id && r.Holds > 0 && r.CellCount > 0 && Vessel.CellKey(r.Valve.X, r.Valve.Y, r.Valve.Z) is var k && keep.Add(k)) { var s = ShapeOf(v, r); v.SetLump(k, Kg(r), s.C, (s.Xx, s.Yy, s.Zz, s.Xy, s.Xz, s.Yz)); }
        v.DropLumpsBut(keep);
    }
}

/// <summary>
/// The Propellant Pump (VESSELS.md sections 22 and 28): moves one propellant from the tanks whose fuel lines reach its intake into the tanks
/// whose lines reach its outlet, on a vessel: a tanker's tanks into a depot's through the two docking hatches (docked, they pass fuel lines
/// on: VesselPhysics.ConductsFuel), or back. Its intake is its back (south face) and its outlet its front, or the other way round when
/// REVERSED. Its screen: the propellant (hydrogen, oxygen, methane, argon, OFF), the direction, how many tonnes to move (0: all it can).
/// It moves <see cref="Rate"/> kg/s using <see cref="Power"/> E/s, into tanks whose port is set to that propellant (an empty one takes
/// it), up to their brim; it stops when the tanks at its intake are empty, those at its outlet full, or the tonnes asked for have gone.
/// </summary>
public sealed class PropellantPumpBehavior : BlockBehavior, IEnergyMachine
{
    public const double Rate = 2000, Power = 12;
    static readonly string[] Names = { "LIQUID HYDROGEN", "LIQUID OXYGEN", "LIQUID METHANE", "LIQUID ARGON", "OFF" };
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override bool Usable => true;
    public override bool OnUse(BlockPos p, int id, int state) { BlockStates.EntityOrNew(p, id); return false; } // its screen
    static string Prop(BlockEntity e) { int m = (int)e.Num("prop"); return m >= 0 && m < TankPortBehavior.Props.Length ? TankPortBehavior.Props[m] : null; }
    static bool Reversed(BlockEntity e) => e.Num("reverse") > .5;
    /// <summary>The tank ports whose fuel lines reach the cell on this side of the pump (front: its north face; back: its south).</summary>
    public static List<BlockPos> TanksOn(BlockEntity e, bool front)
    {
        var res = new List<BlockPos>(); var p = e.Pos; if (p.V == 0 || p.Vessel is not { } v) return res;
        var d = DEFS[p.Id]; if (d == null) return res;
        V3 n = VesselPhysics.NorthDir(d, v.StateAt(p.X, p.Y, p.Z)); var start = v.Next(p.X, p.Y, p.Z, Vessel.FaceOf(front ? n : -n));
        if (!VesselPhysics.ConductsFuel(v, start.x, start.y, start.z)) return res;
        var seen = new HashSet<long> { Vessel.CellKey(p.X, p.Y, p.Z), Vessel.CellKey(start.x, start.y, start.z) }; var q = new Queue<(int, int, int)>(); q.Enqueue(start);
        var nb = new List<(int x, int y, int z)>();
        while (q.Count > 0 && seen.Count < 200000)
        {
            var (x, y, z) = q.Dequeue();
            if (BEH[v.Get(x, y, z)] is TankPortBehavior) res.Add(v.At(x, y, z));
            v.Around(x, y, z, nb);
            foreach (var (nx, ny, nz) in nb) if (seen.Add(Vessel.CellKey(nx, ny, nz)) && VesselPhysics.ConductsFuel(v, nx, ny, nz)) q.Enqueue((nx, ny, nz));
        }
        return res;
    }
    /// <summary>The tank ports at its intake (from) or its outlet.</summary>
    public static List<BlockPos> Side(BlockEntity e, bool outlet) => TanksOn(e, outlet != Reversed(e));
    /// <summary>The tanks it takes from and fills now (rooms), for its propellant.</summary>
    static (List<GasRoom> from, List<GasRoom> to) Ends(BlockEntity e, string prop)
    {
        int liq = TankPortBehavior.LiquidOf(prop); var from = new List<GasRoom>(); var to = new List<GasRoom>();
        foreach (var t in Side(e, false)) if (TankPortBehavior.Tank(t) is { } r && r.Holds == liq && r.Water > 1e-6) from.Add(r);
        foreach (var t in Side(e, true))
        {
            if (TankPortBehavior.Tank(t) is not { } r || r.Leaking || from.Contains(r)) continue;
            var pe = BlockStates.EntityOrNew(t, t.Id); if (pe == null || TankPortBehavior.Prop(pe) != prop || r.Holds != 0 && r.Holds != liq) continue;
            if (r.Water < r.Free / GasRoom.Unit - 1e-6) to.Add(r);
        }
        return (from, to);
    }
    /// <summary>Kg still to move of what was asked (infinity: all it can).</summary>
    static double Left(BlockEntity e) => e.Num("amount_t") > 0 ? Math.Max(0, e.Num("amount_t") * 1000 - e.Num("batch")) : double.PositiveInfinity;
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p)
    {
        var prop = Prop(e); if (prop == null || Left(e) <= 1e-6) return;
        var (from, to) = Ends(e, prop); if (from.Count > 0 && to.Count > 0) p.Demand = Power * dt;
    }
    public void Settle(BlockEntity e, double dt, double made, double got)
    {
        e.SetNum("flow", 0); var prop = Prop(e); if (prop == null || got <= 0) return;
        var (from, to) = Ends(e, prop); if (from.Count == 0 || to.Count == 0) return;
        double rho = Propellants.Density(prop), want = Math.Min(Rate * dt * Math.Min(1, got / (Power * dt)), Left(e)) / (GasRoom.Unit * rho); // units of 125 l
        double room = to.Sum(r => r.Free / GasRoom.Unit - r.Water), have = from.Sum(r => r.Water), u = Math.Min(want, Math.Min(room, have));
        if (u <= 0) return;
        double left = u; foreach (var r in from) { double t = Math.Min(left, r.Water); r.Water -= t; left -= t; if (r.Water < 1e-9) { r.Water = 0; r.Liquid = 0; } }
        left = u; int liq = TankPortBehavior.LiquidOf(prop);
        foreach (var r in to) { double t = Math.Min(left, r.Free / GasRoom.Unit - r.Water); if (t <= 0) continue; if (r.Water < 1e-9) r.Write(new Contents()); r.Liquid = liq; r.Water += t; left -= t; }
        double kg = u * GasRoom.Unit * rho;
        e.SetNum("flow", kg / dt); e.SetNum("moved", e.Num("moved") + kg); e.SetNum("batch", e.Num("batch") + kg);
    }
    public override void UiSet(BlockEntity e, string key, double val)
    {
        switch (key)
        {
            case "prop": e.SetNum("prop", Math.Clamp((int)val, 0, Names.Length - 1)); break;
            case "reverse": e.SetNum("reverse", val > .5 ? 1 : 0); break;
            case "amount_t": e.SetNum("amount_t", Math.Max(0, val)); break;
            default: return;
        }
        e.SetNum("batch", 0); // a new order: the tonnes count from now
    }
    static string Tanks(List<GasRoom> rs, string prop, bool room)
    {
        double rho = Propellants.Density(prop);
        double kg = rs.Sum(r => room ? r.Free / GasRoom.Unit - r.Water : r.Water) * GasRoom.Unit * rho;
        return $"{rs.Count} tank{(rs.Count == 1 ? "" : "s")} {(room ? "with room for" : "holding")} {Mass.Text(kg)}";
    }
    public override string UiText(BlockEntity e, string key)
    {
        int m = Math.Clamp((int)e.Num("prop"), 0, Names.Length - 1); var prop = Prop(e);
        if (key.Length == 2 && key[0] == 'p' && char.IsDigit(key[1])) { int k = key[1] - '0'; string n = k < 4 ? Names[k].Split(' ')[1] : "OFF"; return k == m ? $"[{n}]" : n; }
        switch (key)
        {
            case "from": case "to":
                {
                    bool outlet = key == "to"; var ports = Side(e, outlet);
                    string where = outlet ? "OUTLET" : "INTAKE", face = outlet != Reversed(e) ? "front" : "back";
                    if (prop == null) return $"{where} ({face}): {ports.Count} tank port{(ports.Count == 1 ? "" : "s")} on its fuel lines";
                    var (from, to) = Ends(e, prop);
                    return outlet ? $"{where} ({face}): {Tanks(to, prop, true)} of {Names[m].ToLowerInvariant()} ({ports.Count} ports on its lines)"
                                  : $"{where} ({face}): {Tanks(from, prop, false)} of {Names[m].ToLowerInvariant()} ({ports.Count} ports on its lines)";
                }
            case "dir": return Reversed(e) ? "REVERSED: FROM ITS FRONT TO ITS BACK" : "FROM ITS BACK TO ITS FRONT";
            case "status":
                {
                    if (prop == null) return "OFF";
                    if (Left(e) <= 1e-6) return $"DONE: {Mass.Text(e.Num("batch"))} moved";
                    var (from, to) = Ends(e, prop);
                    if (e.Num("flow") > 0) return $"PUMPING {e.Num("flow") / 1000:0.0} T/S{(e.Num("amount_t") > 0 ? $", {Mass.Text(Left(e))} to go" : "")}";
                    if (from.Count == 0) return $"NOTHING TO TAKE: no {Names[m].ToLowerInvariant()} in the tanks at its intake";
                    if (to.Count == 0) return "NOWHERE TO PUT IT: the tanks at its outlet are full, or set to another propellant";
                    return $"NO POWER (it needs {Units.P(Power)})";
                }
            case "moved_text": return $"This order {Mass.Text(e.Num("batch"))}, in all {Mass.Text(e.Num("moved"))}";
            case "hint": return "Docked, the two ships' fuel lines join through their docking hatches or ports. Gas: a Gas Compressor, the same way.";
        }
        return null;
    }
    public override string Describe(BlockEntity e)
    {
        var prop = Prop(e); if (prop == null) return "PROPELLANT PUMP: OFF";
        return $"PROPELLANT PUMP: {Names[(int)e.Num("prop")]}{(Reversed(e) ? " (REVERSED)" : "")}  {UiText(e, "status")}  {UiText(e, "from")?.ToUpperInvariant()}  {UiText(e, "to")?.ToUpperInvariant()}";
    }
}

/// <summary>
/// Ion Engine (VESSELS.md section 22): an electric engine (engine key "power"): lit, it asks its network for power x throttle E/s and
/// pushes (and uses argon) only as far as it gets them; number "powered" (0..1) is what the vessel's burn reads.
/// </summary>
public sealed class IonEngineBehavior : BlockBehavior, IEnergyMachine
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    static double Want(BlockEntity e)
    {
        if (e.Pos.V == 0 || e.Pos.Vessel is not { } v || DEFS[e.BlockId]?.Vessel?.Engine is not { } d) return 0;
        long k = Vessel.CellKey(e.Pos.X, e.Pos.Y, e.Pos.Z);
        return v.Engines.Contains(k) && v.Throttle > 0 ? d.Power * Math.Clamp(v.Throttle, 0, 1) * EngineGroups.LimitNow(v, k) : 0;
    }
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p) { double w = Want(e); if (w > 0) p.Demand = w * dt; }
    public void Settle(BlockEntity e, double dt, double made, double got) { double w = Want(e); e.SetNum("powered", w > 0 ? Math.Clamp(got / (w * dt), 0, 1) : 0); }
    public override void OnTick(BlockEntity e, double dt) { if (!EnergyNet.NetOf.ContainsKey(e.Pos.Key)) e.SetNum("powered", 0); }
    public override string Describe(BlockEntity e) => $"ION ENGINE: {(Want(e) > 0 ? $"LIT, POWERED {e.Num("powered") * 100:0} %" : "IDLE")}  NEEDS {Units.P(DEFS[e.BlockId]?.Vessel?.Engine?.Power ?? 0)} AT FULL THROTTLE";
}

/// <summary>
/// Nuclear Engine (VESSELS.md section 22): a nuclear thermal rocket (engine: liquid hydrogen only, Isp 900 s); its reactor kept warm between
/// burns makes <see cref="Power"/> E/s for the network it is on (its power mode).
/// </summary>
public sealed class NuclearEngineBehavior : BlockBehavior, IEnergyMachine
{
    public const double Power = 8;
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p) => p.Fixed = Power * dt;
    public void Settle(BlockEntity e, double dt, double made, double got) => e.SetNum("made", made / Math.Max(dt, 1e-9));
    public override string Describe(BlockEntity e) => $"NUCLEAR ENGINE: REACTOR {Units.P(e.Num("made"))} TO ITS NETWORK ({Units.P(Power)} AT MOST)";
}
