namespace CubePlanet;

/// <summary>
/// Drill rig (block "miner", "heavy_drill_rig"): turns a drill bit at the end of a string of drill pipes. All of it is really there: the bit and every pipe are blocks in the shaft, one pipe for
/// every metre, from the rig down to the bit. The bit cuts the round layer it is in, block by block, then the rig screws in another pipe and pushes it a metre deeper. What it cuts comes up inside
/// the string into the rig, and into the chests touching it. So it digs only where its string reaches: with no pipes left it stops, a pipe taken out of the shaft parts the bit from the rig till another
/// is put in there, and what can't be cut stops it. Raising takes the pipes and the bit back up. Aboard a vessel it drills the ground under it, through a way down that must be open (a hole in the
/// deck); taking off with the string in the ground tears it off. Set to no depth it stops where it comes through into water (the sea shut in under a moon's ice). The ground down there need not be loaded: a
/// shaft of 900 m is dug from its top. <b>As a lift</b> the string comes up for good, a guide rail on the shaft's wall at each metre, and the rig becomes that shaft's lift. FREE: pipes, bit and rails out of nothing, what it
/// cuts goes nowhere (creative rules), else all of it is taken from its slots and the chests touching it. Key "miner": {"power": E/s}; a bit's "drill_bit": {"radius"}.
/// </summary>
public sealed class DrillRigBehavior : BlockBehavior, IEnergyMachine
{
    public const int Stopped = 0, Drill = 1, Raise = 2, Lift = 3;
    static bool Free(BlockEntity e) => e.Num("free") > .5;
    static int Rail => GameAssets.BlockReg.Id("guide_rail");
    /// <summary>The lift that goes into a shaft so wide: its car's size, and how far behind the middle its rails stand.</summary>
    static (int car, int back) LiftOf(int radius) => radius >= 3 ? (5, 3) : radius == 2 ? (3, 2) : (1, 1);
    /// <summary>How fast the string goes down or up where nothing has to be cut (m/s).</summary>
    public const double Feed = 4;
    public static double Cost(int id) => 2 + 6 * (DEFS[id]?.Hardness ?? 1);
    /// <summary>E for a block it cuts: in real units by what it is (EnergyRules.DigKwh); hand tools keep the light cost.</summary>
    public static double DigCost(int id) => EnergyRules.Real ? EnergyRules.Work(EnergyRules.DigKwh(id)) : Cost(id);
    static int pipe = -1; public static int Pipe => pipe >= 0 ? pipe : pipe = GameAssets.BlockReg.Id("drill_pipe");
    static int PipeItem => GameAssets.ItemReg.ItemForBlock(Pipe);
    static readonly Dictionary<int, int> radii = new();
    /// <summary>How far a bit reaches out from the shaft's middle (0: no bit).</summary>
    public static int Radius(int block)
    {
        if (block <= 0) return 0; lock (radii) { if (!radii.TryGetValue(block, out int r)) radii[block] = r = DEFS[block] != null && DefinitionFile.Get(DEFS[block].Json, "properties.definition.drill_bit") is { ValueKind: System.Text.Json.JsonValueKind.Object } j ? (int)DefinitionFile.Num(j, "radius", 1) : 0; return r; }
    }
    static readonly Dictionary<int, (int x, int z)[]> layers = new();
    /// <summary>The cells of a layer a bit cuts: round, the middle first, then outward ring by ring the way it turns.</summary>
    public static (int x, int z)[] Layer(int r)
    {
        lock (layers)
        {
            if (layers.TryGetValue(r, out var l)) return l; var all = new List<(int x, int z)>(); for (int x = -r; x <= r; x++) for (int z = -r; z <= r; z++) if (x * x + z * z <= (r + .5) * (r + .5)) all.Add((x, z));
            return layers[r] = all.OrderBy(c => (int)Math.Round(Math.Sqrt(c.x * c.x + c.z * c.z))).ThenBy(c => Math.Atan2(c.z, c.x)).ToArray();
        }
    }
    double Power(BlockEntity e) => Electric.Key(this, e.BlockId, "miner", "power", 20);

    public override void OnPlace(BlockPos p, int id)
    {
        var e = BlockStates.EntityOrNew(p, id); if (e == null) return; e.SetNum("mode", Drill);
        // over a string left in the ground (the rig was taken away): it takes hold of it
        int n = 0; while (n < 4000 && p.TryOffset(0, -1 - n, 0, out var c) && c.Loaded && c.Id == Pipe) n++;
        if (p.V == 0 && p.TryOffset(0, -1 - n, 0, out var b) && b.Loaded && Radius(b.Id) > 0) { e.SetNum("deep", n + 1); e.SetNum("bit_id", b.Id); e.SetNum("cut", 0); }
    }

    // ---------- where the string is
    /// <summary>The cell on the planet that is k metres under the rig; virt: still inside the vessel it stands on (no block there: the pipe goes through its open way down). False: nowhere.</summary>
    static bool Under(BlockEntity e, int k, out BlockPos c, out bool virt)
    {
        virt = false; if (e.Pos.V == 0) return e.Pos.TryOffset(0, -k, 0, out c);
        var v = e.Pos.Vessel; c = default; if (v == null) return false; virt = k <= e.Pos.Y - v.MinY; V3 w = e.Pos.Center; return BlockPos.TryAt(w.X, w.Y, w.Z, out var o) && !o.Core && o.TryOffset(0, -k, 0, out c);
    }
    /// <summary>How many cells under it are still the vessel's (drawn, not blocks).</summary>
    public static int Through(BlockEntity e) => e.Pos.Vessel is { } v ? e.Pos.Y - v.MinY : 0;
    /// <summary>Aboard: is the way down through the vessel open?</summary>
    static bool Open(BlockEntity e) { if (e.Pos.Vessel is not { } v) return true; for (int y = e.Pos.Y - 1; y >= v.MinY; y--) if (v.Get(e.Pos.X, y, e.Pos.Z) != 0) return false; return true; }
    /// <summary>Aboard: has the vessel moved off the place its string is in the ground?</summary>
    static bool Moved(BlockEntity e)
    {
        if (e.Pos.V == 0 || e.Num("deep") <= 0) return false; V3 w = e.Pos.Center; if (!BlockPos.TryAt(w.X, w.Y, w.Z, out var o)) return true;
        return o.X != (int)e.Num("ox") || o.Y != (int)e.Num("oy") || o.Z != (int)e.Num("oz") || o.F != (int)e.Num("of");
    }
    static void Hold(BlockEntity e) { if (e.Pos.V == 0) return; V3 w = e.Pos.Center; if (!BlockPos.TryAt(w.X, w.Y, w.Z, out var o)) return; e.SetNum("ox", o.X); e.SetNum("oy", o.Y); e.SetNum("oz", o.Z); e.SetNum("of", o.F); }

    // ---------- its pipes and what it brings up
    static int Pipes(BlockEntity e) => e.Inv("pipes")?.Where(s => s is { IsEmpty: false } && s.Item == PipeItem).Sum(s => s.Count) ?? 0;
    static IEnumerable<BlockEntity> Chests(BlockEntity e)
    {
        foreach (var (dx, dy, dz) in ItemsUtil.N6) if (e.Pos.TryOffset(dx, dy, dz, out var n) && BlockStates.entities.TryGetValue(n.Key, out var c) && c.Inv("slots") != null) yield return c;
    }
    static bool HasPipe(BlockEntity e) => Free(e) || Pipes(e) > 0 || Chests(e).Any(c => c.Inv("slots").Any(q => q is { IsEmpty: false } && q.Item == PipeItem));
    static bool TakePipe(BlockEntity e) => Take(e, PipeItem);
    static bool Take(BlockEntity e, int item)
    {
        if (Free(e)) return true; foreach (var inv in new[] { e.Inv("pipes") }.Concat(Chests(e).Select(c => c.Inv("slots"))))
            for (int i = 0; inv != null && i < inv.Length; i++) if (inv[i] is { IsEmpty: false } s && s.Item == item) { if (--s.Count <= 0) inv[i] = null; return true; }
        return false;
    }
    /// <summary>What it has cut goes into the chests touching it.</summary>
    static void Hand(BlockEntity e)
    {
        var o = e.Inv("output"); if (o == null) return;
        for (int i = 0; i < o.Length; i++) { if (o[i] is not { IsEmpty: false } s) continue; foreach (var c in Chests(e)) { s.Count -= ItemsUtil.Insert(c.Inv("slots"), s); if (s.Count <= 0) break; } if (s.Count <= 0) o[i] = null; }
    }
    static bool Keep(BlockEntity e, List<ItemStack> drops)
    {
        if (Free(e)) return true; var o = e.Inv("output"); if (o == null) return false; var copy = o.Select(x => x?.Clone()).ToArray(); if (drops.Any(d => ItemsUtil.Insert(copy, d) < d.Count)) return false; foreach (var d in drops) ItemsUtil.Insert(o, d); return true;
    }

    // status: 0 drilling, 1 no bit, 2 something it can't cut, 3 nowhere for what it cuts, 4 no ground under the vessel, 5 no pipes, 6 the string is broken, 7 the way down is shut, 8 torn off, 9 off, 10 up, 11 raising, 12 the ground there is not loaded, 13 no power, 14 deep enough
    enum Cell { Empty, Cut, Hard, Leave, Far }
    static Cell What(BlockPos c)
    {
        int id = c.Id; if (id == 0 || LIQ[id]) return Cell.Empty; if (BlockStates.entities.ContainsKey(c.Key)) return Cell.Leave; return (DEFS[id]?.Hardness ?? 1) < 0 ? Cell.Hard : Cell.Cut;
    }
    /// <summary>What it has to do next: the block to cut, or none (c is null) and the string can go a metre on; false: it can't go on (status says why).</summary>
    bool Next(BlockEntity e, out BlockPos? cut)
    {
        cut = null; int deep = (int)e.Num("deep"), bit = (int)e.Num("bit_id"); int limit = (int)e.Num("limit"); bool Stop(int s) { e.SetNum("status", s); return false; }
        if (deep > 0)
        {
            var l = Layer(Radius(bit)); if (!Under(e, deep, out var mid, out bool virt)) return Stop(4);
            for (int i = Math.Max(1, (int)e.Num("cut")); !virt && i < l.Length; i++) { e.SetNum("cut", i); if (!mid.TryOffset(l[i].x, 0, l[i].z, out var c)) continue; var w = What(c); if (w == Cell.Far) return Stop(12); if (w == Cell.Cut) { cut = c; return true; } }
            e.SetNum("cut", l.Length); if (limit > 0 && deep >= limit) return Stop(14); if (limit <= 0 && Under(e, deep + 1, out var wet, out bool still) && !still && LIQ[wet.Id] && Under(e, deep + 3, out var wet3, out _) && LIQ[wet3.Id]) return Stop(15);
        }
        if (deep >= 1 && !HasPipe(e)) return Stop(5); // (what is under the bit is cut only with a pipe there to follow it)
        if (!Under(e, deep + 1, out var down, out bool open)) return Stop(4); if (open) return true;
        switch (What(down)) { case Cell.Far: return Stop(12); case Cell.Cut: cut = down; return true; case Cell.Empty: return true; default: return Stop(2); }
    }
    /// <summary>Is every pipe and the bit where it should be? One of them is looked at a tick, a broken place mended with a pipe when there is one.</summary>
    static bool Whole(BlockEntity e)
    {
        int deep = (int)e.Num("deep"); if (deep <= 0) return true; int look = (int)e.Num("look") + 1; if (e.Num("gap") > 0) look = (int)e.Num("gap"); if (look > deep) look = 1; e.SetNum("look", look);
        bool Good(int k, out BlockPos c, out bool virt) => !Under(e, k, out c, out virt) || virt || c.Id == (k == deep ? (int)e.Num("bit_id") : Pipe);
        if (!Good(deep, out var bc, out _))
        {   // the bit is gone: another one, if there is one in the rig
            var b = e.Inv("bit"); int nb = b?[0] is { IsEmpty: false } s ? s.Def?.PlacesBlockId ?? 0 : 0; if (Radius(nb) <= 0 && Free(e)) nb = (int)e.Num("bit_id"); if (Radius(nb) <= 0 || What(bc) != Cell.Empty) { e.SetNum("gap", deep); return false; }
            if (b != null) b[0] = null; e.SetNum("bit_id", nb); e.SetNum("cut", 0); bc.Set(nb);
        }
        if (Good(look, out var at, out _)) { e.SetNum("gap", 0); return true; }
        if (What(at) == Cell.Empty && TakePipe(e)) { at.Set(Pipe); e.SetNum("gap", 0); return true; }
        e.SetNum("gap", look); return false;
    }

    public void Plan(BlockEntity e, double dt, ref EnergyPlan p)
    {
        e.SetNum("speed", 0); if (!e.Pos.Loaded) return; Old(e); Hand(e); e.SetNum("wait", Math.Min(1.5, e.Num("wait") + dt * Feed));
        if (Moved(e)) { e.SetNum("deep", 0); e.SetNum("bit_id", 0); e.SetNum("status", 8); e.SetNum("mode", Stopped); e.SetNum("torn", 1); return; }
        int mode = (int)e.Num("mode"); if (mode == Stopped) { e.SetNum("status", e.Num("torn") > 0 ? 8 : 9); return; }
        if (!Whole(e)) { e.SetNum("status", 6); return; }
        if (mode is Raise or Lift) { if (e.Num("deep") <= 0) { if (mode == Lift) MakeLift(e); else e.SetNum("status", 10); return; } e.SetNum("status", 11); p.Demand = Power(e) * .2 * dt; return; }
        if (!Open(e)) { e.SetNum("status", 7); return; }
        if (e.Num("deep") <= 0 && Free(e) && Radius(e.Inv("bit")?[0]?.Def?.PlacesBlockId ?? 0) <= 0 && e.Inv("bit") is { } box) box[0] = new ItemStack(GameAssets.ItemReg.Id("drill_bit_5"), 1);
        if (e.Num("deep") <= 0 && (e.Inv("bit")?[0] is not { IsEmpty: false } s || Radius(s.Def?.PlacesBlockId ?? 0) <= 0)) { e.SetNum("status", 1); return; }
        if (!Next(e, out _)) return;
        e.SetNum("status", 0); p.Demand = Power(e) * dt;
    }
    public void Settle(BlockEntity e, double dt, double made, double got)
    {
        WaterMachines.Show(e, "power", got / dt); int st = (int)e.Num("status"); if (st is not (0 or 3 or 11 or 13)) return; if (got <= 0) { e.SetNum("status", 13); return; }
        double share = Math.Min(1, got / Math.Max(1e-9, Power(e) * dt * (st == 11 ? .2 : 1))); e.SetNum("speed", 3 * share); e.SetNum("angle", (e.Num("angle") + 3 * share * dt) % (2 * Math.PI));
        if (st == 11) { if (e.Num("mode") == Lift) e.SetNum("wait", Math.Min(8, e.Num("wait") + dt * Feed * 3)); for (int k = 0; k < 8 && e.Num("wait") >= 1 && e.Num("deep") > 0; k++) if (!Up(e)) break; return; }
        double work = e.Num("work") + got, most = 200;
        for (int i = 0; i < 64; i++)
        {
            if (!Next(e, out var cut)) break;
            if (cut is { } c)
            {
                double cost = DigCost(c.Id); most = Math.Max(most, cost); if (work < cost) break; if (!Keep(e, ItemsUtil.Drops(c))) { Hand(e); if (!Keep(e, ItemsUtil.Drops(c))) { e.SetNum("status", 3); break; } }
                ItemsUtil.Remove(c); work -= cost; e.SetNum("mined", e.Num("mined") + 1); continue;
            }
            if (e.Num("wait") < 1 || !Down(e)) break;
        }
        e.SetNum("work", Math.Min(work, most)); Hand(e);
    }
    /// <summary>The string goes a metre down: a pipe where the bit was, the bit under it (the first time: out of the rig).</summary>
    static bool Down(BlockEntity e)
    {
        int deep = (int)e.Num("deep"); if (!Under(e, deep + 1, out var to, out bool vt)) return false;
        if (deep == 0) { var b = e.Inv("bit"); if (b?[0] is not { IsEmpty: false } s || s.Def?.PlacesBlockId is not int id || Radius(id) <= 0) return false; e.SetNum("bit_id", id); if (--s.Count <= 0) b[0] = null; Hold(e); e.SetNum("torn", 0); }
        else { if (!TakePipe(e)) { e.SetNum("status", 5); return false; } if (Under(e, deep, out var was, out bool vw) && !vw) was.Set(Pipe); }
        if (!vt) to.Set((int)e.Num("bit_id")); e.SetNum("deep", deep + 1); e.SetNum("cut", 1); e.SetNum("wait", e.Num("wait") - 1); return true;
    }
    /// <summary>A metre up: the bit where the last pipe was, that pipe back in the rig (in a chest, when it is full).</summary>
    static bool Up(BlockEntity e)
    {
        int deep = (int)e.Num("deep"), bit = (int)e.Num("bit_id"); if (e.Num("mode") == Lift)
        {   // a rail on the wall there for good
            var (_, back) = LiftOf(Radius(bit)); if (Under(e, deep, out var mid, out bool inside) && !inside && mid.TryOffset(0, 0, -back, out var wall) && wall.Id != Rail) { if (!Take(e, GameAssets.ItemReg.Id("guide_rail"))) { e.SetNum("status", 16); return false; } wall.Set(Rail); }
        }
        var one = new ItemStack(deep == 1 ? GameAssets.ItemReg.ItemForBlock(bit) : PipeItem, 1); var into = deep == 1 ? e.Inv("bit") : e.Inv("pipes");
        if (!(Free(e) && deep > 1) && ItemsUtil.Insert(into, one) == 0 && !Chests(e).Any(c => ItemsUtil.Insert(c.Inv("slots"), one) == 1)) { e.SetNum("status", 3); return false; }
        if (Under(e, deep, out var was, out bool vw) && !vw) was.Set(0); if (deep > 1 && Under(e, deep - 1, out var to, out bool vt) && !vt) to.Set(bit);
        e.SetNum("deep", deep - 1); e.SetNum("cut", 1000); e.SetNum("wait", e.Num("wait") - 1); if (e.Num("mode") == Lift) e.SetNum("lift_r", Radius(bit)); return true;
    }
    /// <summary>The string up, the shaft railed: the rig goes, and over the shaft stands its lift: the rails on up to a motor with a charged battery by it, the car level with the ground, a stop beside it.</summary>
    static void MakeLift(BlockEntity e)
    {
        var p = e.Pos; int r = (int)e.Num("lift_r"); if (r <= 0 || p.V != 0) { e.SetNum("status", 10); e.SetNum("mode", Stopped); return; } var (car, back) = LiftOf(r); const int High = 4; int bat = GameAssets.BlockReg.Id("battery"), motor = GameAssets.BlockReg.Id("elevator"), stop = GameAssets.BlockReg.Id("elevator_stop");
        BlockPos At(int x, int y, int z) { p.TryOffset(x, y, z, out var q); return q; }
        if (!Free(e)) foreach (var (item, n) in new[] { ("elevator", 1), ("elevator_stop", 1), ("battery", 1), (car == 5 ? "elevator_car_5x5" : car == 3 ? "elevator_car_3x3" : "elevator_car", 1), ("guide_rail", High) }) for (int i = 0; i < n; i++) if (!Take(e, GameAssets.ItemReg.Id(item))) { e.SetNum("status", 16); return; }
        foreach (var (key, inv) in e.Inventories.ToList()) if (inv != null) { var left = inv.Where(s => s is { IsEmpty: false }).ToList(); if (left.Count > 0 && !Free(e)) Entities.DropAt(p, left); }
        ItemsUtil.Remove(p); int side = (car + 1) / 2; for (int x = -side + 1; x < side; x++) for (int z = -side + 1; z < side; z++) for (int y = 0; y <= High; y++)
        {   // (what stood against the rig stands in the car's way: its chests and batteries are put down beside the shaft, with what is in them)
            var q = At(x, y, z); if (q.Id == 0) continue; var drops = ItemsUtil.Drops(q); if (BlockStates.entities.TryGetValue(q.Key, out var qe)) drops.AddRange(qe.AllItems().Select(s => s.Clone())); ItemsUtil.Remove(q); if (Entities.DropsOn) Entities.DropAt(At(side + 2, 1, 0), drops);
        }
        // a floor round the car over the rest of the round hole
        int panel = GameAssets.BlockReg.Id("light_panel"); foreach (var (x, z) in Layer(r)) if ((Math.Abs(x) >= side || Math.Abs(z) >= side) && !(x == 0 && z == -back) && At(x, -1, z).Id == 0) At(x, -1, z).Set(panel);
        for (int y = 0; y < High; y++) At(0, y, -back).Set(Rail); var m = At(0, High, -back); m.Set(motor); BlockActions.NotifyNeighbors(m); var me = BlockStates.EntityOrNew(m, motor); me.SetNum("car", car); me.SetNum("cdx", 0); me.SetNum("cdz", 1); me.SetNum("fy", -High); me.SetNum("target", -High); Elevator.Add(me); me.SetNum("energy", ElevatorBehavior.Holds(me));
        var b = At(0, High, -back - 1); if (b.Id == 0) { b.Set(bat); BlockStates.EntityOrNew(b, bat)?.SetNum("energy", BatteryBehavior.Capacity); } var s0 = At(side, 0, 0); if (s0.Id == 0) s0.Set(stop); EnergyNet.Changed(); UI.Note($"The shaft has a lift now: {Elevator.Rails(me)} m. Step in: jump goes up, sneak goes down", 8);
    }
    /// <summary>An automatic miner from a world saved before (it dug by itself, 9 x 9 and 48 m deep, with nothing in the shaft): it gets the bit and the pipes for that, and goes on through its old shaft.</summary>
    static void Old(BlockEntity e)
    {
        if (e.Num("init") <= 0) return; e.SetNum("init", 0); e.SetNum("mode", e.Num("off") > 0 ? Stopped : Drill); e.SetNum("limit", 48);
        var reg = GameAssets.ItemReg; foreach (var (inv, n) in new[] { ("bit", 1), ("pipes", 3), ("output", 6) }) if (e.Inv(inv) == null) e.Inventories[inv] = new ItemStack[n];
        e.Inv("bit")[0] = new ItemStack(reg.Id("drill_bit_9"), 1); e.Inv("pipes")[0] = new ItemStack(reg.Id("drill_pipe"), 48);
    }

    public override string UiText(BlockEntity e, string key) => key switch
    {
        "status_text" => Describe(e),
        "mode_text" => (int)e.Num("mode") switch { Drill => "DRILLING: CLICK TO STOP", Raise => "RAISING: CLICK TO STOP", Lift => "MAKING THE LIFT: CLICK TO STOP", _ => "STOPPED: CLICK TO DRILL" },
        "raise_text" => "RAISE THE STRING",
        "depth_text" => $"{e.Num("deep"):0} M DOWN, {Pipes(e)} PIPES LEFT",
        "limit_text" => e.Num("limit") > 0 ? $"DOWN TO {e.Num("limit"):0} M" : "DOWN TO WATER, OR AS FAR AS IT CAN",
        "free_text" => Free(e) ? "PARTS: FREE" : "PARTS: ITS SLOTS",
        "lift_text" => "MAKE IT A LIFT",
        "cut_text" => $"{e.Num("mined"):0} BLOCKS CUT, {Units.P(e.Num("power"))} OF {Units.P(Power(e))}",
        _ => null,
    };
    public override void UiSet(BlockEntity e, string key, double v)
    {
        if (key == "do_mode") e.SetNum("mode", (int)e.Num("mode") == Stopped ? Drill : Stopped); else if (key == "do_raise") e.SetNum("mode", Raise); else if (key == "do_free") { e.SetNum("free", Free(e) ? 0 : 1); return; }
        else if (key == "do_lift") { if (e.Pos.V != 0) { UI.Note("Aboard a vessel it can't leave a lift behind", 3); return; } if (e.Num("deep") < 6) { UI.Note("Drill a shaft first: its string comes up again and leaves rails on the wall for a lift", 4); return; } e.SetNum("mode", Lift); }
        else if (key == "do_limit") { double[] l = { 0, 16, 32, 48, 96, 192, 400 }; e.SetNum("limit", l[(Array.IndexOf(l, e.Num("limit")) + 1) % l.Length]); }
        else { e.SetNum(key, v); return; } e.SetNum("torn", 0);
    }
    public override string Describe(BlockEntity e)
    {
        int bit = (int)e.Num("bit_id"), r = Radius(bit), deep = (int)e.Num("deep"); string at = deep > 0 ? $"  {2 * r + 1} M WIDE, {deep} M DOWN, {Pipes(e)} PIPES LEFT  {e.Num("mined"):0} BLOCKS" : "";
        return (int)e.Num("status") switch
        {
            1 => "PUT A DRILL BIT IN IT", 2 => "SOMETHING IT CAN'T CUT IS IN THE WAY", 3 => "NOWHERE FOR WHAT IT CUTS: A CHEST NEXT TO IT WITH ROOM", 4 => "NO GROUND UNDER THE VESSEL", 5 => "NO DRILL PIPES LEFT: PUT SOME IN",
            6 => $"THE STRING IS BROKEN {e.Num("gap"):0} M DOWN: A {((int)e.Num("gap") == deep ? "BIT" : "PIPE")} IS MISSING THERE", 7 => "THE WAY DOWN IS SHUT: IT NEEDS A HOLE IN THE FLOOR UNDER IT", 8 => "ITS STRING WAS TORN OFF: IT IS STILL IN THE GROUND", 9 => "STOPPED",
            10 => "THE STRING IS UP", 11 => "RAISING THE STRING", 12 => "WAITING FOR THE GROUND DOWN THERE TO LOAD", 13 => $"NO POWER: NEEDS {Units.P(Power(e))}", 14 => "AS DEEP AS IT WAS SET TO GO", 15 => "THROUGH: WATER UNDER THE BIT", 16 => "NEEDS GUIDE RAILS, A MOTOR, A CAR, A STOP AND A BATTERY IN A CHEST NEXT TO IT", _ => $"DRILLING  {Units.P(e.Num("power"))}",
        } + at;
    }
}
