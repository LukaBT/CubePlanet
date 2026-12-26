namespace CubePlanet;

/// <summary>
/// A command pod one sits in (VESSELS.md section 70; its shape: <see cref="Cabin"/>). Right click a seat: sit down in it; a hatch: open or shut it; the console or the wall: its panel (power, air, crew, the ship). It is its own
/// room: the air in it is kept by what it carries.
/// <para><b>Power</b>: a battery ("energy", E), on the ship's network when a cable or a machine touches the middle of its floor; everything in it runs on it.</para>
/// <para><b>Air</b> ("air" on): oxygen up to 0.21 bar out of its bottles ("o2", kg), nitrogen for the rest up to sea level's ("n2"), the carbon dioxide its crew breathes out taken out of the air and put overboard, the room
/// kept at <see cref="Warm"/>. The bottles fill again from the ship's liquid oxygen tanks, and from outside air one can breathe. Without power nothing of it works: the crew uses up what is in the room.</para>
/// </summary>
public sealed class CabinBehavior : BlockBehavior, IEnergyMachine
{
    /// <summary>The temperature it keeps (K), the pressures (bar), the carbon dioxide it starts to take out at (bar), and the most gas it lets in a second (mol).</summary>
    public const double Warm = 294.15, Bar = Atmosphere.Atm, O2 = .21, Clean = .002, Flow = 12;
    /// <summary>The light in it (0..15), how fast its bottles fill (kg/s), and how long a second click may take (ms).</summary>
    public const int Light = 11; const double Refill = .05; const long Again = 5000;

    public static double Capacity(Cabin c) => EnergyRules.Kwh(c.Has.Kwh);
    static double Load(BlockEntity e, Cabin c) => e.Num("air") > .5 ? EnergyRules.Kw(c.Has.LifeKw + e.Num("heat") * c.Has.HeatKw + e.Num("cool") * c.Has.CoolKw / 3) : EnergyRules.Kw(c.Has.LifeKw * .1); // (a cooler moves three times what it takes)
    public static BlockEntity Main(BlockPos p) { var m = Electric.MainPart(p); return Cabin.Of(m.Id) == null ? null : BlockStates.EntityOrNew(m, m.Id); }
    /// <summary>The room it is part of (its own; a station's when it is docked there with the hatches open).</summary>
    public static GasRoom Room(BlockEntity e) => GasRooms.Around(Cabin.Seat(e.Pos));

    public override void OnPlace(BlockPos p, int id)
    {
        if (Main(p) is not { } e) return; var c = Cabin.Of(id); Fill(e, c); // (it comes charged and full)
    }
    public static void Fill(BlockEntity e, Cabin c) { e.SetNum("energy", Capacity(c)); e.SetNum("o2", c.Has.O2); e.SetNum("n2", c.Has.N2); e.SetNum("air", 1); e.SetNum("fresh", 1); }
    /// <summary>New, its air not let out yet: said once. (It was full of the outside's: carbon dioxide at 92 bar on Venus, that it could never get out again; on the Moon it took a minute to have any.)</summary>
    internal static bool Fresh(BlockPos p) { if (Main(p) is not { } e || e.Num("fresh") < .5) return false; e.Numbers.Remove("fresh"); return true; }
    public override void OnNeighborChanged(BlockPos p, int id, BlockPos from) => BlockActions.RemoveIfBroken(p, id);
    public override bool Usable => true;

    // ---------- using it ----------
    static long askedAt; static string asked = "";
    static bool Asked(string what) { long now = Environment.TickCount64; bool yes = asked == what && now - askedAt < Again; asked = yes ? "" : what; askedAt = now; return yes; }
    public override bool OnUse(BlockPos p, int id, int state)
    {
        if (Main(p) is not { } e) return true;
        switch (Cabin.RoleOf(id, state))
        {
            case Cabin.Role.Door: Hatch(e, Cabin.DoorField); return true;
            case Cabin.Role.Top: Hatch(e, Cabin.TopField); return true;
            case Cabin.Role.Seat when p.V == 0: CommandPodBehavior.Assemble(p); return true;
        }
        UI.OpenEntityUi(DEFS[id].UiId, e, id, () => e.Pos.Id == id); return true;
    }
    public static bool IsOpen(BlockEntity e, string field) => Cabin.Open(e.BlockId, e.Pos.State, field);
    /// <summary>Opens or shuts one of its hatches (its cells' state, and the main cell's: how it is drawn).</summary>
    public static void Set(BlockEntity e, string field, bool open)
    {
        int id = e.BlockId; var f = DEFS[id].State.Find(field); var role = field == Cabin.DoorField ? Cabin.Role.Door : Cabin.Role.Top; var parts = new List<(BlockPos pos, int part)>(); BlockActions.Parts(e.Pos, id, e.Pos.State, parts);
        foreach (var (q, i) in parts) if (q.Id == id && (i == 0 || Cabin.Of(id).Cells[i].Role == role)) BlockStates.Set(q, (int)f.With((uint)q.State, open ? 1 : 0));
    }
    /// <summary>The cell outside a hatch.</summary>
    static BlockPos Outside(BlockEntity e, string field)
    {
        int id = e.BlockId; var parts = new List<(BlockPos pos, int part)>(); BlockActions.Parts(e.Pos, id, e.Pos.State, parts); var cells = Cabin.Of(id).Cells; var role = field == Cabin.DoorField ? Cabin.Role.Door : Cabin.Role.Top;
        var (q, i) = parts.Where(x => cells[x.part].Role == role).OrderBy(x => role == Cabin.Role.Door ? cells[x.part].Z : -cells[x.part].Y).First(); int st = e.Pos.State; string face = DEFS[id].State.Find("facing") is { } f ? f.Values[f.Index((uint)st)] : "north";
        var (x, y, z) = role == Cabin.Role.Door ? BlockVariant.TurnOffset(face, 0, 0, -1) : (0, 1, 0); (x, y, z) = BlockOrient.Turn(BlockOrient.Of(st), x, y, z); return q.TryOffset(x, y, z, out var n) ? n : q;
    }
    static void Hatch(BlockEntity e, string field)
    {
        string name = field == Cabin.DoorField ? "side hatch" : "top hatch"; if (IsOpen(e, field)) { Set(e, field, false); UI.Note($"The {name} is shut", 2); return; }
        double mine = Room(e)?.Bar ?? 0; var o = Outside(e, field); double there = HatchBehavior.Pocket(o) && GasRooms.Around(o) == null ? mine : Atmosphere.At(o).Bar; // (a docking hatch's small space behind it: no pressure of its own)
        var out_ = HatchBehavior.Pocket(o) && GasRooms.Around(o) == null ? default : Atmosphere.At(o); if (out_.Bar > 0 && Math.Abs(mine - there) <= HatchBehavior.MaxDiff && Room(e) is { } own && HatchBehavior.Strange(new Atmosphere.Air(own.Bar, own.Temp, own.Mol > 0 ? own.Gas : 0, true, own.Mol > 0 ? own.C.GasComp() : null), out_) && !Asked(field + e.Pos.Key)) { UI.Note($"The same pressure, but {HatchBehavior.Named(out_)} outside: it would mix with the air in here. Again to open the {name}", 5); return; }
        if (Math.Abs(mine - there) > HatchBehavior.MaxDiff && !Asked(field + e.Pos.Key)) { UI.Note(there < mine ? $"{there:0.00} bar outside, {mine:0.00} in here: opening it lets the air out. Again to open the {name}" : $"{there:0.00} bar outside, {mine:0.00} in here. Again to open the {name}", 4); return; }
        Set(e, field, true); UI.Note($"The {name} is open", 2);
    }

    // ---------- power ----------
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p)
    {
        var c = Cabin.Of(e.BlockId); double s = e.Num("energy"), cap = Capacity(c), rate = EnergyRules.Kw(c.Has.Kw) * dt; p.Demand = Math.Min(Load(e, c) * dt, Math.Max(0, cap - s)); e.SetNum("asks", p.Demand);
        p.StoreIn = Math.Max(0, Math.Min(rate, (cap - s - p.Demand) / BatteryBehavior.Efficiency)); p.StoreOut = Math.Max(0, Math.Min(rate, (s - cap * .2) * BatteryBehavior.Efficiency)); // (the last fifth it keeps for itself)
    }
    public void Settle(BlockEntity e, double dt, double made, double got)
    {
        double own = Math.Min(got, e.Num("asks")); e.SetNum("energy", Math.Clamp(e.Num("energy") + own + (got - own) * BatteryBehavior.Efficiency - made / BatteryBehavior.Efficiency, 0, Capacity(Cabin.Of(e.BlockId)))); e.SetNum("net", (got - made) / dt); e.SetNum("net_t", .5);
    }

    // ---------- the air ----------
    public override void OnTick(BlockEntity e, double dt)
    {
        var c = Cabin.Of(e.BlockId); if (c == null || !e.Pos.Loaded) return; double t = e.Num("form_t") - dt; if (t <= 0) { t = 1; GasRooms.Request(e.Pos); } e.SetNum("form_t", t);
        double nt = e.Num("net_t") - dt; e.SetNum("net_t", Math.Max(0, nt)); if (nt <= 0 && e.Num("net") != 0) e.SetNum("net", 0);
        double load = Load(e, c) * dt, s = e.Num("energy"), share = load > 0 ? Math.Min(1, s / load) : 1; e.SetNum("energy", Math.Max(0, s - load)); e.SetNum("uses", load * share / dt); bool lit = s > 0;
        if (e.Pos.V != 0) VesselLight.SetLamp(Cabin.Seat(e.Pos), lit ? Light : 0);
        var r = Room(e); if (r != null && load > 0) r.HeatIn += load * share * WaterMachines.JoulesPerE; if (r == null || r.Cells == null) { e.SetNum("heat", 0); e.SetNum("cool", 0); Bottles(e, c, dt, share); return; }
        bool on = e.Num("air") > .5 && share > .5; double off = r.Temp - Warm; e.SetNum("heat", on ? Math.Clamp(-off / 2, 0, 1) : 0); e.SetNum("cool", on ? Math.Clamp(off / 2, 0, 1) : 0);
        if (on) { double hot = c.Has.CoolKw * 1000 * e.Num("cool") * dt; r.Cooled += hot; }
        if (on && !r.Leaking && !r.Vent) Air(e, c, r, dt); Bottles(e, c, dt, share);
    }
    static void Air(BlockEntity e, Cabin c, GasRoom r, double dt)
    {
        var a = r.C; double per = 1e5 * r.Volume / (Contents.R * r.T), room = Flow * dt; bool changed = false;
        double From(string key, int gas, int sub, double want)
        {
            double m = Gas.MolarMass[gas], n = Math.Min(Math.Min(want, room), e.Num(key) / m); if (n <= 1e-9) return 0; a.G[sub] += n; e.SetNum(key, Math.Max(0, e.Num(key) - n * m)); room -= n; changed = true; return n;
        }
        double o2 = a.PartialBar(Substance.O2, r.Volume), co2 = a.PartialBar(Substance.CO2, r.Volume); if (O2 - o2 > .001) From("o2", Gas.Oxygen, Substance.O2, (O2 - o2) * per);
        if (Bar - r.Bar > .003) From("n2", Gas.Nitrogen, Substance.N2, (Bar - r.Bar) * per);
        if (co2 > Clean) { double n = Math.Min((co2 - Clean) * per, Breathing.CO2PerS * 6 * c.Seats.Length * dt); a.G[Substance.CO2] -= n; e.SetNum("cleaned", e.Num("cleaned") + n * Gas.MolarMass[Gas.CarbonDioxide]); changed = true; }
        if (changed) { a.Equilibrate(r.Volume); r.Write(a); }
    }
    /// <summary>Its bottles filled again: the oxygen from the ship's liquid oxygen tanks, both from outside air one can breathe.</summary>
    static void Bottles(BlockEntity e, Cabin c, double dt, double share)
    {
        if (share < .5) return; double wantO = Math.Min(c.Has.O2 - e.Num("o2"), Refill * dt), wantN = Math.Min(c.Has.N2 - e.Num("n2"), Refill * dt); if (wantO <= 1e-9 && wantN <= 1e-9) return;
        var air = Atmosphere.Outside(e.Pos); if (air.O2Bar > Breathing.LowO2) { if (wantO > 0) e.SetNum("o2", e.Num("o2") + wantO); if (wantN > 0) e.SetNum("n2", e.Num("n2") + wantN); return; }
        if (wantO <= 1e-9 || e.Pos.Vessel is not { } v) return;
        foreach (var t in VesselPhysics.Get(v).Tanks) if (t.Prop == "liquid_oxygen" && v.Entity(t.X, t.Y, t.Z) is { } te && te.Num("fill") > wantO) { te.SetNum("fill", te.Num("fill") - wantO); e.SetNum("o2", e.Num("o2") + wantO); return; }
    }

    // ---------- its panel ----------
    /// <summary>Who is in it: the player, sitting or standing in its hollow.</summary>
    static int Crew(BlockEntity e)
    {
        var P = PlayerPhysics.P; if (!P.on) return 0; V3 at = Pilot.Seated ? Pilot.V.ToWorld(new V3(Pilot.PX + .5, Pilot.PY + .5, Pilot.PZ + .5)) : new V3(C.x, C.y, C.z) - C.u * .5; return Cabin.Inside(e.Pos, at) ? 1 : 0;
    }
    static string Long(double seconds) => double.IsInfinity(seconds) || seconds > 86400.0 * 999 ? "FOR YEARS" : seconds > 86400 * 2 ? $"FOR {seconds / 86400:0} DAYS" : seconds > 5400 ? $"FOR {seconds / 3600:0} HOURS" : $"FOR {seconds / 60:0} MINUTES";
    public override string UiText(BlockEntity e, string key)
    {
        var c = Cabin.Of(e.BlockId); if (c == null) return ""; var r = Room(e); var v = e.Pos.Vessel; double s = e.Num("energy"), cap = Capacity(c), uses = e.Num("uses"), net = e.Num("net");
        switch (key)
        {
            case "power": return $"BATTERY {Units.E(s)} OF {Units.E(cap)} ({s / Math.Max(cap, 1e-9) * 100:0}%)   USES {Units.P(uses)}{(Math.Abs(net) > 1e-6 ? $"   {(net > 0 ? "FROM" : "TO")} THE SHIP {Units.P(Math.Abs(net))}" : "")}";
            case "lasts": return s <= 0 ? "NO POWER: ITS AIR MACHINES STAND STILL" : net >= uses - 1e-9 && net > 0 ? s >= cap * .995 ? "FULL, THE SHIP FEEDS IT" : "CHARGING" : $"LASTS {Long(s / Math.Max(1e-12, uses - net))} AT THIS RATE";
            case "ship_power":
                if (v == null) return ""; double st = 0, sc = 0; foreach (var g in FlightData.Power(v)) { st += g.Stored; sc += g.Capacity; } return sc > 0 ? $"BATTERIES ON THE SHIP'S NETWORKS {Units.E(st)} OF {Units.E(sc)}" : "NO BATTERIES ON THE SHIP'S NETWORKS";
            case "air":
                if (r == null) { bool open = IsOpen(e, Cabin.DoorField) || IsOpen(e, Cabin.TopField); return open ? $"A HATCH IS OPEN TO THE OUTSIDE: {Atmosphere.At(Cabin.Seat(e.Pos)).Bar:0.00} BAR" : "NO ROOM IN IT: SOMETHING IS BROKEN"; } if (r.Leaking) return $"OPEN TO THE OUTSIDE: {r.Bar:0.00} BAR"; double o2 = r.C.PartialBar(Substance.O2, r.Volume), co2 = r.C.PartialBar(Substance.CO2, r.Volume);
                return $"AIR {r.Bar:0.00} BAR   OXYGEN {o2:0.000} BAR{(o2 < Breathing.NoO2 ? " (TOO LITTLE)" : o2 < Breathing.LowO2 ? " (LOW)" : "")}   CO2 {co2 / Math.Max(r.Bar, 1e-9) * 100:0.00}%{(co2 > Breathing.HighCO2 ? " (STUFFY)" : "")}";
            case "climate": return r == null ? "" : $"{r.Temp - 273.15:0.0} C{(e.Num("heat") > .02 ? ", HEATING" : e.Num("cool") > .02 ? ", COOLING" : "")}   ROOM {r.Free:0.#} M3{(r.Valve.Key != e.Pos.Key ? " (JOINED TO THE NEXT ONE)" : "")}";
            case "bottles": { double days = e.Num("o2") / .84; return $"OXYGEN {e.Num("o2"):0.0} KG OF {c.Has.O2:0} ({days:0} DAYS FOR ONE)   NITROGEN {e.Num("n2"):0.0} KG OF {c.Has.N2:0}"; }
            case "crew": return $"CREW {Crew(e)} OF {c.Seats.Length} SEATS";
            case "ship":
                if (v == null) return "NOT A VESSEL YET: BUILD THE ROCKET UNDER IT, THEN ASSEMBLE IT"; double dv = LaunchAutopilot.DvLeft(v, true), prop = VesselPhysics.Get(v).Tanks.Sum(q => v.Entity(q.X, q.Y, q.Z)?.Num("fill") ?? 0);
                return $"{v.Name.ToUpperInvariant()}: {CubePlanet.Mass.Text(v.Mass)}, ENGINES CAN CHANGE ITS SPEED BY {dv:0} M/S";
            case "door": return IsOpen(e, Cabin.DoorField) ? "SHUT THE SIDE HATCH" : "OPEN THE SIDE HATCH";
            case "top": return IsOpen(e, Cabin.TopField) ? "SHUT THE TOP HATCH" : "OPEN THE TOP HATCH";
            case "air_on": return e.Num("air") > .5 ? "AIR MACHINES: ON" : "AIR MACHINES: OFF";
            case "sit": return v == null ? "ASSEMBLE THE VESSEL" : Pilot.Seated && Pilot.V == v ? "LEAVE THE SEAT" : "SIT DOWN AND FLY";
        }
        return null;
    }
    public override void UiSet(BlockEntity e, string key, double val)
    {
        switch (key)
        {
            case "do_door": Hatch(e, Cabin.DoorField); return;
            case "do_top": Hatch(e, Cabin.TopField); return;
            case "do_air": e.SetNum("air", e.Num("air") > .5 ? 0 : 1); return;
            case "do_sit": { var q = Cabin.Seat(e.Pos); if (e.Pos.Vessel is not { } v) { CommandPodBehavior.Assemble(q); return; } if (Pilot.Seated && Pilot.V == v) Pilot.Leave(); else Pilot.Sit(v, q.X, q.Y, q.Z); UI.CloseScreen(); return; }
        }
        base.UiSet(e, key, val);
    }
    public override string Describe(BlockEntity e)
    {
        var c = Cabin.Of(e.BlockId); var r = Room(e); double s = e.Num("energy"), cap = Capacity(c);
        return $"POWER {s / Math.Max(cap, 1e-9) * 100:0}%  {(r == null ? "NO ROOM" : $"AIR {r.Bar:0.00} BAR, {r.Temp - 273.15:0} C")}  OXYGEN {e.Num("o2"):0} KG  (RIGHT CLICK: A SEAT TO SIT, A HATCH TO OPEN IT, ELSE ITS PANEL)";
    }
}
