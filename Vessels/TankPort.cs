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
    public static readonly string[] Props = { "liquid_hydrogen", "liquid_oxygen", "liquid_methane", "liquid_argon" };
    static readonly string[] PropNames = { "LIQUID HYDROGEN", "LIQUID OXYGEN", "LIQUID METHANE", "LIQUID ARGON" };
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
            var r = Tank(v.At(x, y, z)); if (r is { Cells: null }) GasRooms.FillNow(r); // (loaded and not filled yet: filled now)
            if (r == null && GasRooms.Carrying(v.At(x, y, z))) r = Tank(v.At(x, y, z)) ?? (GasRooms.Form(v.At(x, y, z)) is { } fr && fr.Valve.Key == v.At(x, y, z).Key ? fr : null); // (split off as a new vessel: its tank formed again now, its liquid with it, before its engines ask)
            double m = Kg(r);
            if (m <= 0 || r.CellCount == 0) { v.SetLump(k, 0, default, default); continue; }
            var s = ShapeOf(v, r); v.SetLump(k, m, s.C, (s.Xx, s.Yy, s.Zz, s.Xy, s.Xz, s.Yz));
        }
        v.DropLumpsBut(keep);
    }
}

/// <summary>
/// The Propellant Pump (VESSELS.md section 22): moves one propellant from the tanks whose fuel lines reach its back (intake) into the tanks
/// whose lines reach its front, on a vessel: a depot's tanks into a docked ship's through the two docking hatches (they pass fuel lines
/// on once docked: VesselPhysics.ConductsFuel). Right click: LIQUID HYDROGEN, LIQUID OXYGEN, LIQUID METHANE, LIQUID ARGON, OFF. It moves
/// <see cref="Rate"/> kg/s using <see cref="Power"/> E/s, into tanks whose port is set to that propellant (an empty one takes it), up to
/// their brim; it stops when the tanks behind it are empty or those ahead are full.
/// </summary>
public sealed class PropellantPumpBehavior : BlockBehavior, IEnergyMachine
{
    public const double Rate = 500, Power = 4;
    static readonly string[] Names = { "LIQUID HYDROGEN", "LIQUID OXYGEN", "LIQUID METHANE", "LIQUID ARGON", "OFF" };
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override bool Usable => true;
    public override bool OnUse(BlockPos p, int id, int state)
    {
        var e = BlockStates.EntityOrNew(p, id); if (e == null) return false;
        int m = ((int)e.Num("prop") + 1) % Names.Length; e.SetNum("prop", m); UI.Note("Propellant Pump: " + Names[m], 1.5); return true;
    }
    static string Prop(BlockEntity e) { int m = (int)e.Num("prop"); return m >= 0 && m < TankPortBehavior.Props.Length ? TankPortBehavior.Props[m] : null; }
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
    /// <summary>The tanks it takes from and fills now (rooms), for its propellant.</summary>
    static (List<GasRoom> from, List<GasRoom> to) Ends(BlockEntity e, string prop)
    {
        int liq = TankPortBehavior.LiquidOf(prop); var from = new List<GasRoom>(); var to = new List<GasRoom>();
        foreach (var t in TanksOn(e, false)) if (TankPortBehavior.Tank(t) is { } r && r.Holds == liq && r.Water > 1e-6) from.Add(r);
        foreach (var t in TanksOn(e, true))
        {
            if (TankPortBehavior.Tank(t) is not { } r || r.Leaking || from.Contains(r)) continue;
            var pe = BlockStates.EntityOrNew(t, t.Id); if (pe == null || TankPortBehavior.Prop(pe) != prop || r.Holds != 0 && r.Holds != liq) continue;
            if (r.Water < r.Free / GasRoom.Unit - 1e-6) to.Add(r);
        }
        return (from, to);
    }
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p)
    {
        var prop = Prop(e); if (prop == null) return;
        var (from, to) = Ends(e, prop); if (from.Count > 0 && to.Count > 0) p.Demand = Power * dt;
    }
    public void Settle(BlockEntity e, double dt, double made, double got)
    {
        e.SetNum("flow", 0); var prop = Prop(e); if (prop == null || got <= 0) return;
        var (from, to) = Ends(e, prop); if (from.Count == 0 || to.Count == 0) return;
        double rho = Propellants.Density(prop), want = Rate * dt * Math.Min(1, got / (Power * dt)) / (GasRoom.Unit * rho); // units of 125 l
        double room = to.Sum(r => r.Free / GasRoom.Unit - r.Water), have = from.Sum(r => r.Water), u = Math.Min(want, Math.Min(room, have));
        if (u <= 0) return;
        double left = u; foreach (var r in from) { double t = Math.Min(left, r.Water); r.Water -= t; left -= t; if (r.Water < 1e-9) { r.Water = 0; r.Liquid = 0; } }
        left = u; int liq = TankPortBehavior.LiquidOf(prop);
        foreach (var r in to) { double t = Math.Min(left, r.Free / GasRoom.Unit - r.Water); if (t <= 0) continue; if (r.Water < 1e-9) r.Write(new Contents()); r.Liquid = liq; r.Water += t; left -= t; }
        e.SetNum("flow", u * GasRoom.Unit * rho / dt); e.SetNum("moved", e.Num("moved") + u * GasRoom.Unit * rho);
    }
    public override string Describe(BlockEntity e)
    {
        var prop = Prop(e); if (prop == null) return "PROPELLANT PUMP: OFF";
        var (from, to) = Ends(e, prop); double rho = Propellants.Density(prop);
        double have = from.Sum(r => r.Water) * GasRoom.Unit * rho, room = to.Sum(r => r.Free / GasRoom.Unit - r.Water) * GasRoom.Unit * rho;
        return $"PROPELLANT PUMP: {Names[(int)e.Num("prop")]}  {(e.Num("flow") > 0 ? $"{e.Num("flow"):0} KG/S" : "IDLE")}  BEHIND {from.Count} TANKS ({Mass.Text(have)})  AHEAD {to.Count} TANKS ({Mass.Text(room)} OF ROOM)  MOVED {Mass.Text(e.Num("moved"))}";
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
        return v.Engines.Contains(k) && v.Throttle > 0 ? d.Power * Math.Clamp(v.Throttle, 0, 1) : 0;
    }
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p) { double w = Want(e); if (w > 0) p.Demand = w * dt; }
    public void Settle(BlockEntity e, double dt, double made, double got) { double w = Want(e); e.SetNum("powered", w > 0 ? Math.Clamp(got / (w * dt), 0, 1) : 0); }
    public override void OnTick(BlockEntity e, double dt) { if (!EnergyNet.NetOf.ContainsKey(e.Pos.Key)) e.SetNum("powered", 0); }
    public override string Describe(BlockEntity e) => $"ION ENGINE: {(Want(e) > 0 ? $"LIT, POWERED {e.Num("powered") * 100:0} %" : "IDLE")}  NEEDS {DEFS[e.BlockId]?.Vessel?.Engine?.Power ?? 0:0} E/S AT FULL THROTTLE";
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
    public override string Describe(BlockEntity e) => $"NUCLEAR ENGINE: REACTOR {e.Num("made"):0.0} E/S TO ITS NETWORK ({Power * WaterMachines.JoulesPerE / 1000:0} KW AT MOST)";
}
