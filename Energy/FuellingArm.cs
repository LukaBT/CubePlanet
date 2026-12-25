namespace CubePlanet;

/// <summary>
/// The Fuelling Arm (VESSELS.md section 80): a block on the ground at the end of a liquid pipe, beside a launch pad. A vessel standing within its reach (<see cref="Reach"/>) that has room for what lies in the
/// tank its pipe comes from (liquid hydrogen, oxygen, methane or argon) gets a hose from it and is filled up, tank after tank, at up to <see cref="Rate"/> kg/s for <see cref="Power"/> E/s. When the vessel
/// goes, or its tanks are full, it stops. Right click: off and on.
/// </summary>
public sealed class FuellingArmBehavior : BlockBehavior, IEnergyMachine
{
    public const double Reach = 14, Rate = 2000, Power = 12;
    /// <summary>What it is at now, looked at every second: the tank it takes from, the vessel, its tanks with room, where the hose goes.</summary>
    sealed class Job { public double Until; public string Prop; public GasRoom From; public Vessel To; public readonly List<GasRoom> Rooms = new(); public readonly List<(int x, int y, int z)> Blocks = new(); public V3 At; public double Room, Again; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BlockEntity, Job> jobs = new();
    static double clock;
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override bool Usable => true;
    public override bool OnUse(BlockPos p, int id, int state) { var e = BlockStates.EntityOrNew(p, id); e.SetNum("off", e.Num("off") > .5 ? 0 : 1); UI.Note(e.Num("off") > .5 ? "Fuelling arm off" : "Fuelling arm on: " + State(e).ToLowerInvariant(), 4); return true; }

    /// <summary>How much more of a propellant fits into a vessel (kg), and into which tanks of its.</summary>
    static double RoomFor(Vessel v, string prop, List<GasRoom> rooms, List<(int, int, int)> blocks)
    {
        double kg = 0; int liq = TankPortBehavior.LiquidOf(prop); var inf = VesselPhysics.Get(v); foreach (var t in inf.Tanks) if (t.Prop == prop && DEFS[v.Get(t.X, t.Y, t.Z)]?.Vessel?.Tank is { } d) { double k = d.Capacity - (v.Entity(t.X, t.Y, t.Z)?.Num("fill") ?? 0); if (k > 1e-6) { kg += k; blocks?.Add((t.X, t.Y, t.Z)); } }
        foreach (var c in inf.FuelPorts.Select(q => (q.x, q.y, q.z)).Distinct()) if (v.Entity(c.x, c.y, c.z) is { } pe && TankPortBehavior.Prop(pe) == prop && TankPortBehavior.Tank(v.At(c.x, c.y, c.z)) is { Leaking: false } r && (r.Holds == 0 || r.Holds == liq) && rooms?.Contains(r) != true) { double k = (r.Free / GasRoom.Unit - r.Water) * LiquidLines.Unit(prop); if (k > 1e-6) { kg += k; rooms?.Add(r); } }
        return kg;
    }
    static Job Look(BlockEntity e)
    {
        var j = jobs.GetOrCreateValue(e); if (clock < j.Until && (j.To == null || Vessels.All.Contains(j.To))) return j; j.Until = clock + 1 + (e.Pos.Key & 7) * .05; j.To = null; j.Rooms.Clear(); j.Blocks.Clear(); j.Room = 0; if (e.Pos.V != 0) return j;
        // the tank at the other end of its pipe: looked for now and then, and kept while the land between is not loaded
        if (j.From != null && (!GasRooms.All.ContainsValue(j.From) || j.From.Holds != 0 && j.From.Holds != TankPortBehavior.LiquidOf(j.Prop))) { j.From = null; j.Again = 0; }
        if (clock >= j.Again) { j.Again = clock + (j.From == null ? 5 : 60); foreach (string prop in TankPortBehavior.Props) { int liq = TankPortBehavior.LiquidOf(prop); if (WaterMachines.PoolAround(e, liq, r => r.Holds == liq) is { } r) { j.Prop = prop; j.From = r; break; } } }
        if (j.From == null) { j.Prop = null; return j; }
        V3 me = e.Pos.Center; double best = Reach; foreach (var v in Vessels.All)
        {   // the vessel nearest to it that stands still, by its nearest block
            if (v.Count == 0 || v.Vel.Len > .5 || (v.BoundsCentre - me).Len > v.BoundsRadius + Reach || RoomFor(v, j.Prop, null, null) <= 0) continue; V3 l = v.ToLocal(me); int y0 = (int)Math.Floor(l.Y); V3 up = M.Nrm(me); foreach (var c in v.Cells()) { V3 p = v.ToWorld(c.x + .5, c.y + .5, c.z + .5); double d = (p - me).Len, high = M.Dot(p - me, up); if (d - high * .5 < best && high > .5) { best = d - high * .5; j.To = v; j.At = p; } if (d > Reach * 4) continue; }
        }
        if (j.To != null) { if ((j.At - me).Len > Reach) { j.To = null; return j; } j.Room = RoomFor(j.To, j.Prop, j.Rooms, j.Blocks); } return j;
    }
    public override void OnTick(BlockEntity e, double dt) { }
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p) { if (e.Num("off") > .5) return; clock = Math.Max(clock, Kinetics.Clock); var j = Look(e); if (j.To != null && j.Room > 1e-3 && j.From.Water > 0) p.Demand = Power * dt; else e.SetNum("flow", 0); }
    public void Settle(BlockEntity e, double dt, double made, double got)
    {
        if (got <= 0) { e.SetNum("flow", 0); return; } var j = Look(e); if (j.To == null || j.From == null || !Vessels.All.Contains(j.To)) return; double unit = LiquidLines.Unit(j.Prop); int liq = TankPortBehavior.LiquidOf(j.Prop); double kg = Math.Min(Rate * dt * Math.Min(1, got / (Power * dt)), Math.Min(j.Room, j.From.Water * unit)), left = kg; if (kg <= 0) return;
        foreach (var (x, y, z) in j.Blocks) { if (left <= 1e-9) break; if (DEFS[j.To.Get(x, y, z)]?.Vessel?.Tank is not { } t || j.To.Entity(x, y, z) is not { } te) continue; double was = te.Num("fill"), put = Math.Min(left, t.Capacity - was); if (put <= 0) continue; te.SetNum("fill", was + put); j.To.AdjustMass(x, y, z, put); left -= put; }
        bool lumps = false; foreach (var r in j.Rooms) { if (left <= 1e-9) break; double put = Math.Min(left / unit, r.Free / GasRoom.Unit - r.Water); if (put <= 0) continue; if (r.Water < 1e-9) r.Write(new Contents()); r.Liquid = liq; r.Water += put; left -= put * unit; lumps = true; }
        double gone = kg - left; j.From.Water -= gone / unit; j.Room -= gone; if (lumps) VesselPhysics.WeighTanks(j.To); e.SetNum("flow", gone / dt); e.SetNum("moved", e.Num("moved") + gone);
    }

    /// <summary>The hoses to draw: from the top of each arm to the vessel it fills (or could). (Asked every frame: the arms from the short list of them; looked for among all block entities it took 0.8 ms in a world with a ring station.)</summary>
    public static IEnumerable<(V3 from, V3 to)> Hoses() { foreach (var e in EntityLists.Get("hoses", q => BEH[q.BlockId] is FuellingArmBehavior)) if (e.Num("off") < .5 && EntityLists.Alive("hoses", e) && jobs.TryGetValue(e, out var j) && j.To != null && j.Room > 1e-3 && Vessels.All.Contains(j.To)) { V3 c = e.Pos.Center; yield return (c + M.Nrm(c) * .5, j.At); } }
    static string Name(string prop) => prop.Replace("liquid_", "").ToUpperInvariant();
    static string State(BlockEntity e)
    {
        if (e.Num("off") > .5) return "OFF"; if (e.Pos.V != 0) return "IT WORKS ON THE GROUND ONLY"; var j = Look(e); if (j.Prop == null) return "ITS PIPE LEADS TO NO TANK OF FUEL"; if (j.To == null) return $"{Name(j.Prop)}: NOTHING TO FILL WITHIN {Reach:0} M"; if (j.From.Water <= 0) return $"{Name(j.Prop)}: THE TANK IT COMES FROM IS EMPTY";
        return e.Num("flow") > 0 ? $"{Name(j.Prop)} INTO {j.To.Name.ToUpperInvariant()}: {e.Num("flow") / 1000:0.0} T/S, {Mass.Text(j.Room).ToUpperInvariant()} TO GO" : $"{Name(j.Prop)} FOR {j.To.Name.ToUpperInvariant()}: NO POWER (NEEDS {Units.P(Power)})";
    }
    public override string Describe(BlockEntity e) => $"FUELLING ARM: {State(e)}{(e.Num("moved") > 0 ? $"  {Mass.Text(e.Num("moved")).ToUpperInvariant()} IN ALL" : "")}";
}
