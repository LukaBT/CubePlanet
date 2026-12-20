namespace CubePlanet;

/// <summary>
/// Compressors (key "compressor": {"intake": m^3 a second at the intake's pressure, "max_power": E/s, "max_bar": highest target,
/// "efficiency"}). A liquid pump cannot do this job: liquids barely squeeze, so a pump only pushes them along, while gas has to be squeezed
/// into a smaller volume to be stored, which takes a compressor. Real physics:
/// <list type="bullet">
/// <item>It takes in a fixed volume a second, so the gas it moves (mol = p V / R T) follows the intake's pressure: in thin air it moves
/// little, from a 30 bar tank a lot.</item>
/// <item>Squeezing costs the isothermal work R T ln(p_out / p_in) a mol (70 % efficient): topping up a tank that is nearly at the intake's
/// pressure is cheap, pumping a room down to a vacuum gets dearer the emptier it gets. Its power limit caps the flow.</item>
/// <item>The target (the screen: type the exact pressure, absolute bar) is where the outlet stops. With the outlet in the open (nothing
/// there) it vents what it takes in instead and the target is how far it pumps its intake down: a vacuum pump.</item>
/// </list>
/// Air compressor (no facing): takes in what is around it (the planet's air, or the gas of the sealed room it stands in) and pushes it into a
/// water tank valve it touches (the air cushion) or into gas stores on any side. Gas compressor (faces a way): takes in from its back (gas
/// pipes, a tank, a room's valve, or what is around it if the back is open) and pushes out of its front.
/// </summary>
public sealed class CompressorBehavior : BlockBehavior, IEnergyMachine
{
    public const double FreeAir = .5, Efficiency = .7, MinIntake = .001, BaseJPerMol = 200;
    static readonly double[] legacy = { 10, 20, 0, 2, 5 }; // the old right-click modes
    public sealed class Spec { public double Intake = FreeAir, MaxPower = 25, MaxBar = 30, Efficiency = CompressorBehavior.Efficiency; public bool Directional; }
    static readonly Dictionary<int, Spec> specs = new();
    public static Spec SpecOf(int id)
    {
        lock (specs)
        {
            if (specs.TryGetValue(id, out var s)) return s;
            s = new Spec { Directional = DEFS[id]?.State.Find("facing") != null };
            if (DEFS[id] != null && DefinitionFile.Get(DEFS[id].Json, "properties.definition.compressor") is { ValueKind: System.Text.Json.JsonValueKind.Object } j)
            { s.Intake = DefinitionFile.Num(j, "intake", FreeAir); s.MaxPower = DefinitionFile.Num(j, "max_power", 25); s.MaxBar = DefinitionFile.Num(j, "max_bar", 30); s.Efficiency = DefinitionFile.Num(j, "efficiency", Efficiency); }
            return specs[id] = s;
        }
    }
    public override void OnPlace(BlockPos p, int id)
    {
        var e0 = BlockStates.EntityOrNew(p, id);
        if (!SpecOf(id).Directional) { if (e0 != null) Upgrade(e0); return; }
        // placed against a valve, tank or gas pipe: its intake (back) goes there, whichever way the player was looking (looking
        // down at the floor in front of a valve would otherwise turn it to face up, its intake into the ground)
        var f = DEFS[id].State.Find("facing"); string now = f.Values[f.Index((uint)p.State)];
        bool GasEnd(BlockPos q) => q.Loaded && (GasNet.IsStore(q) || GasNet.IsPipe(q.Id) || GasRooms.IsValve(q.Id) || BEH[q.Id] is GasTankBehavior); // a valve counts before its tank has formed
        if (Side(p, now, -1) is { } back && GasEnd(back)) return;
        if (Side(p, now, 1) is { } front && GasEnd(front)) return; // it faces a tank on purpose: it fills it
        foreach (var dir in new[] { "north", "south", "east", "west", "up", "down" })
        {
            if (Array.IndexOf(f.Values, dir) < 0 || Side(p, dir, -1) is not { } q || !GasEnd(q)) continue;
            p.Set(id, (int)f.With((uint)p.State, Array.IndexOf(f.Values, dir))); BlockActions.NotifyNeighbors(p); return;
        }
    }
    /// <summary>The old air compressor (no facing) is gone: one in a saved world turns into a gas compressor as soon as it touches what it
    /// fed (a water tank valve, a valve, a tank or a gas pipe) with open air (or gas) on the opposite side: its outlet (front)
    /// toward that, its intake (back) away from it, its settings kept. Until then (or where its back would face a wall) it works the old way.</summary>
    public override void OnTick(BlockEntity e, double dt) { if (!SpecOf(e.BlockId).Directional) Upgrade(e); }
    static void Upgrade(BlockEntity e)
    {
        var p = e.Pos; if (!p.Loaded || p.Id != e.BlockId || !GameAssets.BlockReg.Has("gas_compressor")) return;
        int gid = GameAssets.BlockReg.Id("gas_compressor"); var f = DEFS[gid].State.Find("facing");
        bool Fed(BlockPos q) => q.Loaded && (GasRooms.IsValve(q.Id) || GasNet.IsStore(q) || GasNet.IsPipe(q.Id) || BEH[q.Id] is GasTankBehavior);
        bool OpenBack(string dir) => Side(p, dir, -1) is { } b && (Open(b) || Fed(b));
        // prefer a side it feeds whose opposite side is open (its intake needs air there)
        string best = null;
        foreach (var dir in new[] { "up", "north", "south", "east", "west", "down" })
            if (Side(p, dir, 1) is { } q && Fed(q) && (best == null || (OpenBack(dir) && !OpenBack(best)))) best = dir;
        if (best == null || !OpenBack(best)) return; // its intake would face a wall: it stays an old air compressor (taking in air on any side)
        var keep = new Dictionary<string, double>(e.Numbers); Target(e); keep["target"] = e.Num("target"); keep["on"] = e.Num("on");
        BlockStates.entities.Remove(p.Key); p.Set(gid, (int)f.With(0, Array.IndexOf(f.Values, best)));
        var ne = BlockStates.EntityOrNew(p, gid); if (ne != null) foreach (var (k, v) in keep) if (k is "target" or "on" or "gas_filter") ne.SetNum(k, v);
        BlockActions.NotifyNeighbors(p);
    }
    static readonly Dictionary<string, (int x, int y, int z)> dirs = new() { ["north"] = (0, 0, -1), ["south"] = (0, 0, 1), ["east"] = (1, 0, 0), ["west"] = (-1, 0, 0), ["up"] = (0, 1, 0), ["down"] = (0, -1, 0) };
    static BlockPos? Side(BlockPos p, string facing, int sign) { var (dx, dy, dz) = dirs[facing]; return p.TryOffset(sign * dx, sign * dy, sign * dz, out var n) ? n : null; }
    static readonly Dictionary<string, string> opposite = new() { ["north"] = "south", ["south"] = "north", ["east"] = "west", ["west"] = "east", ["up"] = "down", ["down"] = "up" };

    /// <summary>The target pressure (absolute bar); old saves and demos that set "mode" get the old preset.</summary>
    public static double Target(BlockEntity e)
    {
        if (!e.Numbers.ContainsKey("target"))
        {
            double t = e.Numbers.ContainsKey("mode") ? legacy[(int)e.Num("mode") % legacy.Length] : 10;
            e.SetNum("target", t > 0 ? t : 10); e.SetNum("on", t > 0 ? 1 : 0);
        }
        return e.Num("target");
    }
    public static bool On(BlockEntity e) { Target(e); return e.Num("on") > .5; }

    /// <summary>One side of a compressor: where gas comes from / goes.</summary>
    sealed class End
    {
        public int Kind; // 0 none (blocked), 1 the surroundings (planet air or a sealed room), 2 gas stores (through pipes or a valve)
        public BlockPos Cell; public Atmosphere.Air Air; public GasRoom Room; public List<BlockPos> Starts = new();
        public string Why = "";
    }
    static BlockPos? Side(BlockEntity e, int sign) { var (dx, dy, dz) = WaterMachines.Dir(e); return e.Pos.TryOffset(sign * dx, sign * dy, sign * dz, out var n) ? n : null; }
    static bool Open(BlockPos p) { int id = p.Id; return id == 0 || (!LIQ[id] && OPQ[id] == 0 && !BlockStates.entities.ContainsKey(p.Key)); }
    static End Around(BlockPos p)
    {
        var air = Atmosphere.At(p);
        return new End { Kind = 1, Cell = p, Air = air, Room = air.Indoor ? GasRooms.Around(p) : null };
    }
    static End Intake(BlockEntity e, Spec s)
    {
        if (!s.Directional) return Around(e.Pos);
        var b = Side(e, -1); if (b == null || !b.Value.Loaded) return new End { Why = "NOTHING AT ITS BACK" };
        if (GasNet.IsStore(b.Value) || GasNet.Conducts(b.Value.Id) || BEH[b.Value.Id] is AirlockBehavior) { var en = new End { Kind = 2, Cell = b.Value }; en.Starts.Add(b.Value); return en; } // a panel: also while its chamber is joined to the room
        if (Open(b.Value)) return Around(b.Value);
        return new End { Why = "ITS BACK IS BLOCKED (GAS PIPE, GAS TANK OR OPEN AIR THERE)" };
    }
    static End Outlet(BlockEntity e, Spec s)
    {
        if (!s.Directional)
        {
            var en = new End { Kind = 2 }; foreach (var side in GasNet.Sides(e)) if (GasNet.IsStore(side) || GasNet.IsPipe(side.Id)) en.Starts.Add(side);
            return en.Starts.Count > 0 ? en : new End { Why = "NOT ON A VALVE, TANK OR GAS PIPE" };
        }
        var f = Side(e, 1); if (f == null || !f.Value.Loaded) return new End { Why = "NOTHING AT ITS FRONT" };
        if (GasNet.IsStore(f.Value) || GasNet.Conducts(f.Value.Id)) { var en = new End { Kind = 2, Cell = f.Value }; en.Starts.Add(f.Value); return en; }
        if (Open(f.Value)) return Around(f.Value);
        return new End { Why = "ITS FRONT IS BLOCKED" };
    }
    static List<GasStore> Stores(BlockEntity e, End end, int gas)
    {
        var seen = new HashSet<long>(); var res = new List<GasStore>();
        foreach (var st in end.Starts) foreach (var (t, _) in GasNet.Reach(st, e.Pos, gas)) if (seen.Add(t.Key)) res.Add(t);
        return res;
    }
    /// <summary>An Airlock Panel's chamber at the intake (the panel itself, or on the intake's gas pipe): the compressor pumps it down for
    /// the panel, only while the panel cycles out (step 2), down to the panel's "pump_to"; it reports to the panel whether it ran. Room is
    /// null while the chamber is not a room of its own (joined to the room behind an open inner hatch).</summary>
    sealed class Lock { public BlockEntity Panel; public GasRoom Room; }
    static Lock LockOf(BlockEntity e, End inl)
    {
        if (inl.Kind != 2) return null;
        foreach (var st in inl.Starts)
        {
            if (st.Loaded && BEH[st.Id] is AirlockBehavior) return Found(st);
            if (!GasNet.Conducts(st.Id)) continue;
            for (int g = 1; g < Gas.Names.Length; g++)
                foreach (var (t, _) in GasNet.Reach(st, e.Pos, g)) if (t is GasRoom r && r.Valve.Loaded && BEH[r.Valve.Id] is AirlockBehavior) return Found(r.Valve);
        }
        return null;
        static Lock Found(BlockPos p) => BlockStates.entities.TryGetValue(p.Key, out var pe) ? new Lock { Panel = pe, Room = GasNet.StoreAt(p) as GasRoom } : null;
    }
    static void Report(Lock lk, string what) => lk?.Panel.SetNum(what, lk.Panel.Num("t"));

    /// <summary>Which gas the intake gives: the surroundings' gas, or (stores) the filter's gas or the one there is most of.</summary>
    static int GasOf(BlockEntity e, End inl)
    {
        if (inl.Kind == 1) return inl.Air.Gas;
        if (inl.Kind != 2) return 0;
        int f = (int)e.Num("gas_filter"); if (f > 0) return f;
        int best = 0; double most = 1e-9;
        for (int g = 1; g < Gas.Names.Length; g++) { double m = Stores(e, inl, g).Where(t => t.Gas == g).Sum(t => t.Mol); if (m > most) { most = m; best = g; } }
        return best;
    }

    public void Plan(BlockEntity e, double dt, ref EnergyPlan pl)
    {
        var s = SpecOf(e.BlockId); double target = Math.Clamp(Target(e), MinIntake, s.MaxBar);
        e.SetNum("plan_n", 0); e.SetNum("flow", 0);
        e.SetNum("ambient", Atmosphere.At(e.Pos).Bar); e.SetNum("max_bar", s.MaxBar); e.SetNum("max_power", s.MaxPower);
        var inl = Intake(e, s); var lk = LockOf(e, inl);
        if (lk == null && !On(e)) { e.SetNum("status", 1); return; } // switched off and no airlock waiting on it: nothing more to look up (the fleet's ten idle compressors searched their pipes for every gas each step)
        var outl = Outlet(e, s); int gas = lk != null ? lk.Room?.Gas ?? 0 : GasOf(e, inl); e.SetNum("gas", gas);
        bool lockWaits = lk != null && ((int)lk.Panel.Num("step") != 2 || lk.Room == null); double lockTo = lk != null ? lk.Panel.Num("pump_to") : 0;
        // pressures at both ends
        double pin = 0, tin = 293, srcMol = double.MaxValue;
        if (inl.Kind == 1) { pin = inl.Air.Bar; tin = inl.Air.T; if (inl.Room != null) srcMol = Math.Max(0, inl.Room.Mol - inl.Room.MolAt(inl.Room.MinBar)); }
        if (lk?.Room != null) { pin = lk.Room.Bar; tin = lk.Room.T; srcMol = Math.Max(0, lk.Room.Mol - lk.Room.MolAt(lockTo)); }
        else if (inl.Kind == 2 && gas > 0) { var st = Stores(e, inl, gas).Where(t => t.Gas == gas && t.Mol > 0).ToList(); pin = st.Count > 0 ? st.Max(t => t.Bar) : 0; srcMol = st.Sum(t => t.Mol); }
        bool vent = outl.Kind == 1;
        double pout = 0, room = double.MaxValue;
        if (outl.Kind == 1) pout = outl.Air.Bar;
        else if (outl.Kind == 2 && gas > 0) { var st = Stores(e, outl, gas).Where(t => t.Accepts(gas, target)).ToList(); room = st.Sum(t => t.Room(gas, target)); pout = st.Count > 0 ? st.Min(t => t.Bar) : 0; }
        e.SetNum("p_in", pin); e.SetNum("p_out", pout); e.SetNum("vent", vent ? 1 : 0);
        int status = 0;
        if (lockWaits) status = 12;
        else if (!On(e)) status = 1;
        else if (inl.Kind == 0) status = 3;
        else if (outl.Kind == 0) status = 4;
        else if (gas == 0 || pin < MinIntake) status = 5;
        else if (lk != null ? pin <= lockTo + 1e-4 || (!vent && pout >= target - 1e-9) : vent ? pin <= target + 1e-9 : pout >= target - 1e-9) status = 2;
        else if (outl.Kind == 2 && gas > 0 && Stores(e, outl, gas).Any(t => t is GasRoom { Vent: true })) status = 6;
        else if (outl.Kind == 2 && room <= 1e-6) status = Stores(e, outl, gas).Any(t => t.Gas != gas && t.Gas > 0 && !t.Empty && (t.Filter == 0 || t.Filter == gas)) ? 10 : 7;
        else if (vent && inl.Kind == 1 && inl.Room == outl.Room) status = 8; // from the surroundings back into them
        else if (inl.Kind == 1 && inl.Room != null && inl.Room.MinBar > 0 && pin <= inl.Room.MinBar + 1e-6) status = 11; // its walls hold no lower
        e.SetNum("status", status);
        if (status == 1) Report(lk, "wait_at"); // switched off: its airlock waits for it
        if (status != 0) return;
        // how much: its intake volume, what the source has, what fits, its power
        double nVol = s.Intake * pin * 1e5 / (Gas.R * tin);
        if (vent && lk == null) srcMol = Math.Min(srcMol, inl.Kind == 2 ? Stores(e, inl, gas).Where(t => t.Gas == gas).Sum(t => Math.Max(0, t.Mol - t.MolAt(target))) : inl.Room != null ? Math.Max(0, inl.Room.Mol - inl.Room.MolAt(Math.Max(target, inl.Room.MinBar))) : 0);
        double w = Gas.R * tin * Math.Log(Math.Max(pout, pin) / pin) / s.Efficiency + BaseJPerMol;
        double nPow = s.MaxPower * WaterMachines.JoulesPerE / w;
        double n = Math.Min(Math.Min(nVol, nPow) * dt, Math.Min(srcMol, room));
        if (n <= 1e-12) { e.SetNum("status", 5); return; }
        e.SetNum("plan_n", n); e.SetNum("plan_w", w); pl.Demand = n * w / WaterMachines.JoulesPerE;
    }
    public void Settle(BlockEntity e, double dt, double made, double got)
    {
        WaterMachines.Show(e, "power", got / dt);
        double n = e.Num("plan_n"), w = e.Num("plan_w"); if (n <= 0 || w <= 0) return;
        var s = SpecOf(e.BlockId); var inl = Intake(e, s); var lk = LockOf(e, inl);
        if (got <= 0) { e.SetNum("status", 9); Report(lk, "wait_at"); return; } // no power: its airlock waits for it
        n = Math.Min(n, got * WaterMachines.JoulesPerE / w);
        double target = Math.Clamp(Target(e), MinIntake, s.MaxBar); int gas = (int)e.Num("gas"); var outl = Outlet(e, s);
        // take it in (a mixture comes as it is: what came out of the stores, or the air around it)
        double taken = n; var tally = GasNet.NewTally();
        if (lk != null) taken = lk.Room?.Take(n, tally) ?? 0;
        else if (inl.Kind == 1 && inl.Room != null) taken = inl.Room.Take(n, tally);
        else if (inl.Kind == 2) { taken = 0; foreach (var st in inl.Starts) { if (n - taken <= 1e-12) break; taken += GasNet.Pull(st, e.Pos, gas, n - taken, tally); } }
        double[] comp = tally.Sum() > 1e-15 ? tally : inl.Kind == 1 ? inl.Air.Comp ?? Gas.CompOf(gas) : Gas.CompOf(gas);
        // push it out (what does not fit goes back where it came from)
        double put = taken;
        if (outl.Kind == 2) { put = 0; foreach (var st in outl.Starts) { if (taken - put <= 1e-12) break; put += GasNet.Push(st, e.Pos, gas, taken - put, target, comp); } }
        else if (outl.Kind == 1 && outl.Room != null) put = outl.Room.Put(gas, taken, double.MaxValue, comp);
        double back = taken - put;
        if (back > 1e-12) { if (lk != null) lk.Room?.Put(gas, back, double.MaxValue, comp); else if (inl.Kind == 1 && inl.Room != null) inl.Room.Put(gas, back, double.MaxValue, comp); else if (inl.Kind == 2) foreach (var st in inl.Starts) back -= GasNet.Push(st, e.Pos, gas, back, double.MaxValue, comp); }
        double kgMol = comp != null ? Substance.MolarMass(comp) : Gas.MolarMass[Math.Max(0, gas)];
        if (put > 1e-12) Report(lk, "ran_at");
        e.SetNum("flow", put / dt); e.SetNum("moved_kg", e.Num("moved_kg") + put * kgMol); e.SetNum("kg_mol", kgMol);
    }

    // ---- the screen (ui "compressor") and the HUD
    public override string UiText(BlockEntity e, string key)
    {
        var s = SpecOf(e.BlockId); int gas = (int)e.Num("gas");
        return key switch
        {
            "on" => On(e) ? "ON (CLICK: OFF)" : "OFF (CLICK: ON)",
            "kind" => s.Directional ? "GAS COMPRESSOR: IN AT THE BACK, OUT AT THE FRONT" : "AIR COMPRESSOR: TAKES IN WHAT IS AROUND IT",
            "gas" => gas > 0 ? Gas.Name(gas).ToUpperInvariant() : "-",
            "gas_filter" => (int)e.Num("gas_filter") is int f && f > 0 ? "ONLY " + Gas.Name(f).ToUpperInvariant() : "ANY (THE ONE THERE IS MOST OF)",
            "ambient" => Atmosphere.At(e.Pos).Text,
            "mode" => e.Num("vent") > .5 ? "OUTLET OPEN: PUMPS ITS INTAKE DOWN TO THE TARGET (VACUUM PUMP)" : "PUMPS UNTIL THE OUTLET REACHES THE TARGET",
            "status" => Status(e),
            "max_bar" => $"{s.MaxBar:0}", "power_text" => $"{Units.P(e.Num("power"))} / {Units.P(s.MaxPower)}",
            "ends" => !s.Directional ? "" : $"IN: {EndName(Intake(e, s))}   OUT: {EndName(Outlet(e, s))}",
            _ => null,
        };
    }
    public override void UiSet(BlockEntity e, string key, double v)
    {
        var s = SpecOf(e.BlockId);
        if (key == "target") { Target(e); e.SetNum("target", Math.Clamp(v, MinIntake, s.MaxBar)); }
        else if (key == "flip" && s.Directional && e.Pos.Loaded && e.Pos.Id == e.BlockId)
        {   // turn it around: intake and outlet swap (a vacuum pump becomes a filler and back)
            var f = DEFS[e.BlockId].State.Find("facing"); string now = f.Values[f.Index((uint)e.Pos.State)];
            e.Pos.Set(e.BlockId, (int)f.With((uint)e.Pos.State, Array.IndexOf(f.Values, opposite[now]))); BlockActions.NotifyNeighbors(e.Pos);
        }
        else if (key == "gas_filter") e.SetNum("gas_filter", ((int)Math.Round(v) % Gas.Names.Length + Gas.Names.Length) % Gas.Names.Length);
        else { Target(e); e.SetNum(key, v); }
    }
    static string EndName(End en) => en.Kind switch { 1 => en.Room != null ? "THE SEALED ROOM IT IS IN" : "OPEN AIR", 2 => "GAS PIPE / TANK", _ => "BLOCKED" };
    static string Status(BlockEntity e) => (int)e.Num("status") switch
    {
        1 => "OFF",
        2 => e.Num("vent") > .5 ? "DONE: THE INTAKE IS DOWN TO THE TARGET" : "DONE: THE OUTLET IS AT THE TARGET",
        3 => SpecOf(e.BlockId).Directional ? "NO INTAKE: PUT A GAS PIPE, TANK OR VALVE AT ITS BACK (OR LEAVE IT OPEN)" : "NO INTAKE",
        4 => SpecOf(e.BlockId).Directional ? "NO OUTLET: GAS PIPE, GAS TANK, TANK VALVE OR OPEN AIR AT ITS FRONT" : "NO OUTLET: PUT IT ON A TANK VALVE, GAS TANK OR GAS PIPE",
        5 => e.Num("p_in") < MinIntake ? "NOTHING TO TAKE IN (VACUUM OR EMPTY)" : "NOTHING TO MOVE",
        6 => "THE ROOM IS VENTED: SEAL IT (RIGHT CLICK ITS VALVE) TO BUILD PRESSURE",
        7 => $"THE OUTLET TAKES NO {Gas.Name((int)e.Num("gas")).ToUpperInvariant()} (FULL, OR SET TO ANOTHER GAS)",
        8 => "IT WOULD ONLY BLOW THE AIR AROUND",
        9 => "NO POWER",
        10 => "THE OUTLET HOLDS ANOTHER GAS: EMPTY IT FIRST (A ROOM: PUMP IT BELOW 0.05 BAR)",
        11 => "THE ROOM'S WEAKEST WALL HOLDS NO LOWER PRESSURE (USE TANK WALLS / TANK WINDOWS)",
        12 => "WAITING FOR ITS AIRLOCK TO CYCLE OUT (IT PUMPS THE CHAMBER DOWN THEN)",
        _ => $"RUNNING: {e.Num("flow"):0.0} MOL/S ({e.Num("flow") * (e.Num("kg_mol") > 0 ? e.Num("kg_mol") : Gas.MolarMass[Math.Max(0, (int)e.Num("gas"))]) * 3600:0} KG AN HOUR)",
    };
    public override string Describe(BlockEntity e)
    {
        double t = Target(e);
        return $"{(On(e) ? $"TARGET {t:0.###} BAR" : "OFF")}  IN {e.Num("p_in"):0.000} BAR  OUT {e.Num("p_out"):0.000} BAR  {UiText(e, "gas")}  {Units.P(e.Num("power"))}  {Status(e)}  (RIGHT CLICK: SETTINGS)";
    }
}
