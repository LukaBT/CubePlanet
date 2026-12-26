namespace CubePlanet;

/// <summary>
/// Thermostat (key "thermostat": {"power" E/s, "tau" s}): keeps the sealed room it stands in (or is a wall of) at the temperature set on its
/// screen (number "target_c", C; "on"). It runs every Heater and Radiator on its cable network: each energy step it works out the heat the
/// room needs, what its hull loses (GasRoom.HeatOutW) less what other machines in it put in, plus what brings it to the target within
/// about tau, and gives that share of their power to the heaters (warmer) or the radiators (cooler). A heater it does not run (no
/// thermostat on its network, or one without power) keeps its own simple thermostat. Two on one network: an "on" one runs it, the
/// lowest-placed of them.
/// </summary>
public sealed class ThermostatBehavior : BlockBehavior, IEnergyMachine
{
    /// <summary>What a thermostat tells the machines on its network: the room they work for, the share of their power the heaters
    /// (Heat) and the radiators (Cool) use.</summary>
    public sealed class Control { public BlockEntity E; public GasRoom Room; public double Heat, Cool; public bool On; }
    static readonly Dictionary<EnergyNet.Net, Control> byNet = new();
    public static void Reset() => byNet.Clear();

    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    static double Power(int id) => Electric.Key(null, id, "thermostat", "power", .001);
    static double Tau(int id) => Electric.Key(null, id, "thermostat", "tau", 600);
    public static GasRoom Room(BlockEntity e) => GasRooms.Around(e.Pos) ?? GasRooms.Of(e.Pos);
    static double Target(BlockEntity e) => e.Num("target_c") + 273.15;

    /// <summary>The thermostat that runs the machine (it, a heater or a radiator), if any: on the same network, powered.</summary>
    public static Control Of(BlockEntity m)
    {
        if (m == null || !EnergyNet.NetOf.TryGetValue(m.Pos.Key, out var net) || !byNet.TryGetValue(net, out var c)) return null;
        return Valid(c, net) ? c : null;
    }
    static bool Valid(Control c, EnergyNet.Net net) => BlockStates.entities.TryGetValue(c.E.Pos.Key, out var e2) && e2 == c.E && c.E.Num("powered") > 0
                                                       && EnergyNet.NetOf.TryGetValue(c.E.Pos.Key, out var n2) && n2 == net;

    public void Plan(BlockEntity e, double dt, ref EnergyPlan p)
    {
        p.Demand = Power(e.BlockId) * dt;
        if (!EnergyNet.NetOf.TryGetValue(e.Pos.Key, out var net)) return;
        bool on = e.Num("on") > 0; var room = Room(e);
        // what it runs: the heaters and radiators on its network (looked at again every second)
        double st = e.Num("survey_t") - dt;
        if (st <= 0)
        {
            st = 1; int nh = 0, nr = 0; double hmax = 0, cmax = 0, faces = 0; double t = room?.Temp ?? 293.15;
            foreach (var m in net.Machines)
            {
                if (BEH[m.BlockId] is HeaterBehavior) { nh++; hmax += HeaterBehavior.Power(m.BlockId) * WaterMachines.JoulesPerE; }
                else if (BEH[m.BlockId] is RadiatorBehavior) { nr++; faces += RadiatorBehavior.Faces(m); cmax += RadiatorBehavior.Capacity(m, t); }
            }
            e.SetNum("n_heat", nh); e.SetNum("heat_max", hmax); e.SetNum("n_rad", nr); e.SetNum("cool_max", cmax); e.SetNum("rad_faces", faces);
        }
        e.SetNum("survey_t", st);
        // the heat the room needs (W): what it loses through its hull, less what other machines put in, plus what brings it to the target
        double heat = 0, cool = 0, need = 0;
        if (on && room != null && room.Cells != null)
        {
            double err = Target(e) - room.Temp; // (no dead band: the heat follows the error smoothly, nothing switches back and forth)
            need = room.HeatOutW - (room.HeatInW - room.HeaterInW) + room.HeatCap * err / Tau(e.BlockId);
            double hmax = e.Num("heat_max"), cmax = e.Num("cool_max");
            if (need > 0 && hmax > 0) heat = Math.Min(1, need / hmax);
            if (need < 0 && cmax > 0) cool = Math.Min(1, -need / cmax);
        }
        e.SetNum("need_w", need); e.SetNum("heat_f", heat); e.SetNum("cool_f", cool);
        if (e.Num("powered") <= 0) return;
        // the network's thermostat: an "on" one before an "off" one, then the lowest placed
        if (byNet.Count > 64) foreach (var k in byNet.Where(kv => !Valid(kv.Value, kv.Key)).Select(kv => kv.Key).ToArray()) byNet.Remove(k);
        if (byNet.TryGetValue(net, out var c) && c.E != e && Valid(c, net) && (c.On && !on || c.On == on && c.E.Pos.Key < e.Pos.Key)) return;
        byNet[net] = new Control { E = e, Room = room, Heat = heat, Cool = cool, On = on };
    }
    public void Settle(BlockEntity e, double dt, double made, double got) => e.SetNum("powered", got > 0 ? 1 : 0);

    public override string Describe(BlockEntity e)
    {
        var r = Room(e);
        return $"{(e.Num("on") > 0 ? $"KEEPS {e.Num("target_c"):0.0} C" : "OFF")}  {(r != null ? $"ROOM {r.Temp - 273.15:0.00} C" : "NOT IN A ROOM")}  " +
               (e.Num("heat_f") > 0 ? $"HEATING {e.Num("heat_f"):P0}" : e.Num("cool_f") > 0 ? $"COOLING {e.Num("cool_f"):P0}" : "IDLE");
    }

    // ---- the screen (ui "thermostat")
    public override string UiText(BlockEntity e, string key)
    {
        var r = Room(e); double tt = e.Num("target_c");
        string W(double w) => UI.Watts(w);
        switch (key)
        {
            case "room": return r == null ? "NOT IN A SEALED ROOM: PUT IT INSIDE ONE, OR IN ITS WALL" : $"{(r.Valve.V == 0 ? "ROOM ON THE GROUND" : "ROOM")} {r.Free:#,0} M3 AT {r.Temp - 273.15:0.00} C{(r.Leaking ? "  (LEAKING)" : "")}";
            case "now": return r == null ? "" : $"HEAT IN {W(r.HeatInW)} (HEATERS {W(r.HeaterInW)})  LOST THROUGH THE {(r.Valve.V == 0 ? "WALLS" : "HULL")} {W(r.HeatOutW)}  RADIATORS TAKE {W(r.CoolW)}";
            case "on": return e.Num("on") > 0 ? "ON (CLICK: OFF)" : "OFF (CLICK: ON)";
            case "heaters": return $"HEATERS ON ITS NETWORK: {e.Num("n_heat"):0}, UP TO {W(e.Num("heat_max"))}   NOW {e.Num("heat_f"):P0}";
            case "radiators": return $"RADIATORS ON ITS NETWORK: {e.Num("n_rad"):0} ({e.Num("rad_faces"):0} M2 OPEN TO SPACE), UP TO {W(e.Num("cool_max"))} NOW   NOW {e.Num("cool_f"):P0}";
            case "status": return Status(e, r, tt);
            case "hint": return "HEATERS AND RADIATORS ON ITS CABLE NETWORK FOLLOW IT. HEATERS WARM THE ROOM THEY STAND IN;";
            case "hint2": return "RADIATORS GO ON THE OUTSIDE (FACES OPEN TO SPACE) AND TAKE THIS ROOM'S HEAT AWAY THROUGH A PUMPED LOOP.";
        }
        return null;
    }
    static string Status(BlockEntity e, GasRoom r, double tt)
    {
        if (e.Num("on") <= 0) return "OFF: THE HEATERS AND RADIATORS ON ITS NETWORK ARE IDLE";
        if (!EnergyNet.NetOf.TryGetValue(e.Pos.Key, out var net)) return "NOT ON A CABLE NETWORK: CONNECT IT TO THE HEATERS' AND RADIATORS' CABLES";
        if (e.Num("powered") <= 0) return "NO POWER: THE HEATERS KEEP THEIR OWN THERMOSTATS";
        if (byNet.TryGetValue(net, out var c) && c.E != e && Valid(c, net)) return $"ANOTHER THERMOSTAT ON THIS NETWORK RUNS IT ({c.E.Pos.X}, {c.E.Pos.Y}, {c.E.Pos.Z})";
        if (r == null || r.Cells == null) return "NOTHING TO DO: NOT IN A SEALED ROOM";
        double need = e.Num("need_w"), hmax = e.Num("heat_max"), cmax = e.Num("cool_max"), err = tt + 273.15 - r.Temp;
        if (Math.Abs(err) < .05 && need >= 0 && need <= hmax) return $"HOLDING {tt:0.0} C: THE HEATERS GIVE WHAT THE WALLS LOSE ({UI.Watts(need)})";
        if (Math.Abs(err) < .05 && need < 0 && -need <= cmax) return $"HOLDING {tt:0.0} C: THE RADIATORS TAKE WHAT THE MACHINES IN IT PUT IN ({UI.Watts(-need)})";
        if (need > 0) return hmax <= 0 ? "TOO COLD, AND NO HEATERS ON ITS NETWORK" : need > hmax ? $"HEATING AT FULL POWER ({UI.Watts(hmax)}): NOT ENOUGH HEATERS TO GET TO {tt:0.0} C QUICKLY" : $"HEATING: {UI.Watts(need)}";
        if (need < 0 && cmax <= 0)
        {
            double perDay = (r.HeatOutW - r.HeatInW) / r.HeatCap * 86400;
            return perDay > 0 ? $"TOO WARM: HEATERS OFF. NO RADIATORS: IT COOLS ONLY THROUGH ITS WALLS, {perDay:0.00} C A DAY" : "TOO WARM AND GETTING WARMER: THE MACHINES IN IT PUT IN MORE THAN THE WALLS LOSE. ADD RADIATORS";
        }
        return -need > cmax ? $"COOLING AT FULL ({UI.Watts(cmax)}): NOT ENOUGH RADIATORS TO GET TO {tt:0.0} C QUICKLY" : $"COOLING: {UI.Watts(-need)}";
    }
}

/// <summary>
/// Radiator (key "radiator": {"emissivity", "loop_drop" K, "pump" E/s}): a block of radiator panel with a pumped coolant loop. Run by a
/// thermostat on its cable network, it takes the heat of the thermostat's room out and radiates it from its faces that are open to space
/// (an empty cell outside any sealed room): emissivity x sigma x area x (T^4 - T_sink^4), the loop T loop_drop below the room's, the sink the
/// outside's (space: GasRooms.SpaceT; in air the air's, with convection too). About 0.3 kW a face at 20 C in space: a station's hall
/// needs thousands, like a real station's radiator wings. Its pump's power goes out with the heat (not into a room). Number "run" (0..1).
/// </summary>
public sealed class RadiatorBehavior : BlockBehavior, IEnergyMachine, ICoolingLoop
{
    public const double Sigma = 5.670374e-8;
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(Electric.MainPart(p), id);
    static double Key(int id, string k, double d) => Electric.Key(null, id, "radiator", k, d);
    /// <summary>What it gives off with a reactor's or a turbine's coolant at t K in it (W): that is far hotter than a room, so it gives off far more.</summary>
    public static double Watts(BlockEntity e, double t)
    {
        double a = Faces(e); if (a <= 0) return 0; var o = Atmosphere.Outside(e.Pos); double ts = o.IsVacuum ? GasRooms.SpaceT : GasRooms.OutsideT(e.Pos); return Math.Max(0, Key(e.BlockId, "emissivity", .9) * Sigma * a * (Math.Pow(t, 4) - Math.Pow(ts, 4)) + (o.IsVacuum ? 0 : 10 * a * (t - ts) * Math.Min(1, o.Bar)));
    }
    /// <summary>A machine's coolant runs through it: that takes all of it.</summary>
    static bool Hot(BlockEntity e) => e.Num("look_t") > 0 ? e.Num("hot") > 0 : HotNow(e);
    static bool HotNow(BlockEntity e) { bool h = CoolingLoop.Of(e.Pos) is { Asked: true, PanelUse: > 0 }; e.SetNum("hot", h ? 1 : 0); e.SetNum("look_t", 2); return h; }
    /// <summary>Its faces open to space, in m2 (a large one: both its sides, when it is outside; a single block: an empty cell outside any sealed room; the edge of the world), looked at every 2 s.</summary>
    public static int Faces(BlockEntity e)
    {
        if (e.Num("faces_t") > 0 && e.Numbers.ContainsKey("faces")) return (int)e.Num("faces");
        int n = 0, area = (int)Key(e.BlockId, "area", 0); if (area > 0) { n = Atmosphere.At(e.Pos).Indoor ? 0 : area; e.SetNum("faces", n); e.SetNum("faces_t", 2); return n; }
        for (int d = 0; d < 6; d++)
        {
            if (!e.Pos.TryStep(d, out var nb, out _)) { n++; continue; }
            if (nb.InCore || !GasRooms.Passable(nb) || nb.Id != 0) continue;
            if (Atmosphere.RoomAt(nb) == null) n++;
        }
        e.SetNum("faces", n); e.SetNum("faces_t", 2); return n;
    }
    /// <summary>What it can take out of a room at temperature t (W).</summary>
    public static double Capacity(BlockEntity e, double t)
    {
        int id = e.BlockId; double a = Faces(e); if (a <= 0 || e.Num("hot") > 0) return 0;
        double tl = t - Key(id, "loop_drop", 5), air = 0; var o = Atmosphere.Outside(e.Pos); double ts = o.IsVacuum ? GasRooms.SpaceT : o.T;
        if (!o.IsVacuum) air = 10 * a * (tl - o.T) * Math.Min(1, o.Bar);
        return Math.Max(0, Key(id, "emissivity", .9) * Sigma * a * (Math.Pow(tl, 4) - Math.Pow(ts, 4)) + air);
    }
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p)
    {
        e.SetNum("faces_t", e.Num("faces_t") - dt); e.SetNum("look_t", e.Num("look_t") - dt); if (Hot(e)) return;
        if (ThermostatBehavior.Of(e) is { Cool: > 0, Room: not null } && Faces(e) > 0) p.Demand = Key(e.BlockId, "pump", .005) * dt;
    }
    public void Settle(BlockEntity e, double dt, double made, double got)
    {
        double want = Key(e.BlockId, "pump", .005) * dt, run = 0, w = 0;
        if (got > 0 && want > 0 && ThermostatBehavior.Of(e) is { Cool: > 0, Room: { } room } c)
        {
            run = c.Cool * Math.Min(1, got / want); w = Capacity(e, room.Temp) * run;
            room.Cooled += w * dt;
        }
        e.SetNum("run", run); e.SetNum("w", w);
    }
    public override string Describe(BlockEntity e)
    {
        var c = ThermostatBehavior.Of(e); int f = Faces(e);
        if (f == 0) return "NOT OPEN TO THE OUTSIDE: ITS FACES ARE ALL COVERED OR INSIDE A ROOM";
        if (e.Num("hot") > 0) { var l = CoolingLoop.Of(e.Pos); return $"COOLS A MACHINE ON ITS LIQUID PIPES: UP TO {UI.Watts(Watts(e, 430))} FROM A TURBINE, {UI.Watts(Watts(e, 500))} FROM A SMALL REACTOR  {l.Panels.Count} RADIATORS ON ITS LOOP, {l.PanelUse:P0} IN USE"; }
        if (c == null) return $"{f} M2 OPEN TO SPACE  IDLE: IT COOLS A ROOM (A THERMOSTAT ON ITS CABLES) OR A REACTOR OR TURBINE (LIQUID PIPES)";
        return $"{f} M2 OPEN TO SPACE  UP TO {UI.Watts(c.Room != null ? Capacity(e, c.Room.Temp) : 0)}  " + (e.Num("run") > 0 ? $"TAKING {UI.Watts(e.Num("w"))} OUT ({e.Num("run"):P0})" : "IDLE");
    }
}
