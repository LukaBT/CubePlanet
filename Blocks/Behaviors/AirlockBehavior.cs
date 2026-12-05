namespace CubePlanet;

/// <summary>
/// Airlock Panel (VESSELS.md section 16; key "airlock": {"intake", "max_power", "efficiency", "pump_to"}): a block in a wall of an airlock
/// chamber, its front (its facing) in the chamber. It is the chamber's valve (it forms the chamber's room) and it runs the cycle. The
/// chamber is the closed space in front of it (at most <see cref="MaxCells"/> cells, its hatches counted as walls whether open or not); its
/// hatches are the Pressure and Docking Hatches in the chamber's walls: an inner one has a room on its other side, an outer one has not
/// (space, the planet's air, the small space in front of a docking hatch).
/// <list type="bullet">
/// <item>Out (toward an outer hatch): the inner hatches shut; the chamber's gas is pumped back into the room behind them down to "pump_to"
/// bar (a compressor's physics: a fixed volume a second at the chamber's pressure, the isothermal work 70 % efficient, on the panel's power;
/// without power it waits); the rest is vented (or the outside's air let in, on a planet); the outer hatches open.</item>
/// <item>In (toward an inner hatch): the outer hatches shut; gas comes in from the room behind the inner hatch through the panel's
/// repressurisation valve ("fill_tau": its time constant); the inner hatches open.</item>
/// </list>
/// Right click on the panel cycles toward the side that is shut (both shut: away from where the chamber's pressure is); right click on a
/// hatch of its chamber that the pressure holds shut cycles toward that hatch (<see cref="HatchBehavior.Airlock"/>).
/// </summary>
public sealed class AirlockBehavior : BlockBehavior, IEnergyMachine
{
    public const int MaxCells = 125;
    /// <summary>Seconds over which venting (or the outside's air coming in) closes in on the outside's pressure.</summary>
    public const double VentTau = 1;
    public sealed class Spec { public double Intake = 3, MaxPower = 30, Efficiency = .7, PumpTo = .1, FillTau = 1.5; }
    static readonly Dictionary<int, Spec> specs = new();
    public static Spec SpecOf(int id)
    {
        lock (specs)
        {
            if (specs.TryGetValue(id, out var s)) return s;
            s = new Spec();
            if (DEFS[id] != null && DefinitionFile.Get(DEFS[id].Json, "properties.definition.airlock") is { ValueKind: System.Text.Json.JsonValueKind.Object } j)
            {
                s.Intake = DefinitionFile.Num(j, "intake", 3); s.MaxPower = DefinitionFile.Num(j, "max_power", 30); s.Efficiency = DefinitionFile.Num(j, "efficiency", .7);
                s.PumpTo = DefinitionFile.Num(j, "pump_to", .1); s.FillTau = DefinitionFile.Num(j, "fill_tau", 1.5);
            }
            return specs[id] = s;
        }
    }
    public AirlockBehavior() { HatchBehavior.Airlock = FromHatch; }
    public override bool Usable => true;
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);

    // ---------- the chamber ----------
    public sealed class Chamber
    {
        public HashSet<long> Cells; public BlockPos Front;
        public readonly List<BlockPos> Inner = new(), Outer = new();
        /// <summary>The chamber's own room (null while it is joined to the room behind an open inner hatch, or forming again).</summary>
        public GasRoom Room;
        /// <summary>The room behind the inner hatches; the cell beyond an outer hatch.</summary>
        public GasRoom InnerRoom; public BlockPos? OuterSide;
        public double Bar => Atmosphere.At(Front).Bar;
    }
    static int R(double v) => (int)Math.Round(v);
    static int Mask(BlockPos p) { int id = p.Id; return id == 0 || !AIRT[id] ? 0 : SealedFaces(id, p.State); }
    /// <summary>The chamber in front of the panel (null: not one: open, too big, or without hatches).</summary>
    public static Chamber Find(BlockPos panel)
    {
        var d = DEFS[panel.Id]; if (d == null || BEH[panel.Id] is not AirlockBehavior) return null;
        var n = VesselPhysics.NorthDir(d, panel.State);
        if (!panel.TryOffset(R(n.X), R(n.Y), R(n.Z), out var front) || !front.Loaded || HatchBehavior.IsHatch(front.Id) || Mask(front) == 63) return null;
        var seen = new HashSet<long> { front.Key }; var q = new Queue<BlockPos>(); q.Enqueue(front); var hatches = new Dictionary<long, BlockPos>();
        while (q.Count > 0)
        {
            var c = q.Dequeue(); int mc = Mask(c);
            for (int k = 0; k < 6; k++)
            {
                if ((mc & (1 << k)) != 0) continue;
                if (!c.TryOffset(DX[k], DY[k], DZ[k], out var nb) || !nb.Loaded) return null;
                if (HatchBehavior.IsHatch(nb.Id)) { var m = Electric.MainPart(nb); hatches[m.Key] = m; continue; } // a wall, open or shut
                if ((Mask(nb) & (1 << (k ^ 1))) != 0 || seen.Contains(nb.Key)) continue;
                if (seen.Count >= MaxCells) return null;
                seen.Add(nb.Key); q.Enqueue(nb);
            }
        }
        if (hatches.Count == 0) return null;
        var ch = new Chamber { Cells = seen, Front = front };
        foreach (var h in hatches.Values)
        {
            V3 hn = HatchBehavior.Normal(h); var near = HatchBehavior.Step(h, hn, -1); var beyond = HatchBehavior.Step(h, hn, 1);
            var other = near is { } nn && seen.Contains(nn.Key) ? beyond : near; // the chamber on its leaf's side: the hatch cell is between
            var room = other is { } o ? GasRooms.Around(o) : null;
            if (room != null && !room.Leaking) { ch.Inner.Add(h); ch.InnerRoom ??= room; }
            else { ch.Outer.Add(h); ch.OuterSide ??= other; }
        }
        var own = GasRooms.All.GetValueOrDefault(panel.Key); ch.Room = own != null && own.Cells != null && !own.Leaking ? own : null; // its own (it may be a wall of the room behind it too)
        return ch;
    }
    /// <summary>The outside's pressure (bar) beyond the outer hatches, and its air.</summary>
    static Atmosphere.Air Outside(Chamber ch) => Atmosphere.At(ch.OuterSide ?? ch.Front);
    /// <summary>How far the pump takes the chamber down: pump_to, or the outside's pressure if that is higher (on a planet).</summary>
    static double PumpTarget(BlockEntity e, Chamber ch) => Math.Max(SpecOf(e.BlockId).PumpTo, ch.OuterSide is { } ? Outside(ch).Bar : 0);

    // ---------- the cycle: "step" 0 ready; out 1 shutting the inner hatches, 2 pumping back, 3 venting, 4 opening the outer ones;
    // in 11 shutting the outer hatches, 12 filling, 13 opening the inner ones ----------
    const int Out = 1, In = 11;
    static void Go(BlockEntity e, int step) { e.SetNum("step", step); e.SetNum("t", 0); e.SetNum("status", 0); }
    static void Start(BlockEntity e, int dir)
    {
        if (e.Num("step") != 0) { UI.Note($"The airlock is cycling: {StepText(e)}", 3); return; }
        Go(e, dir);
        UI.Note(dir == Out ? "Airlock cycling out: the inner hatch shuts, the air is pumped back inside, then the outer hatch opens"
                           : "Airlock cycling in: the outer hatch shuts, air comes in from inside, then the inner hatch opens", 4);
    }
    public override bool OnUse(BlockPos p, int id, int state)
    {
        var e = BlockStates.EntityOrNew(p, id); if (e == null) return true;
        var ch = Find(p);
        if (ch == null) { UI.Note($"Not an airlock: the panel's front must be in a closed room of at most {MaxCells} m3 with hatches in its walls", 4); return true; }
        if (ch.Outer.Count == 0 || ch.Inner.Count == 0) { UI.Note($"An airlock needs a hatch with a room behind it and one without ({ch.Inner.Count} inner, {ch.Outer.Count} outer)", 4); return true; }
        bool outerOpen = ch.Outer.Any(HatchBehavior.IsOpen), innerOpen = ch.Inner.Any(HatchBehavior.IsOpen);
        int dir = outerOpen ? In : innerOpen ? Out : ch.Bar > (ch.InnerRoom?.Bar ?? 1) * .5 ? Out : In;
        Start(e, dir); return true;
    }
    /// <summary>A hatch the pressure holds shut: the panel of the chamber it is a wall of cycles toward it (a click: looking through the
    /// block entities is cheap enough).</summary>
    static bool FromHatch(BlockPos hatch)
    {
        foreach (var e in BlockStates.entities.Values.ToArray())
        {
            if (BEH[e.BlockId] is not AirlockBehavior || e.Pos.V != hatch.V || !e.Pos.Loaded || e.Pos.Id != e.BlockId) continue;
            var ch = Find(e.Pos); if (ch == null || ch.Inner.Count == 0 || ch.Outer.Count == 0) continue;
            if (ch.Outer.Any(h => h.Key == hatch.Key)) { Start(e, Out); return true; }
            if (ch.Inner.Any(h => h.Key == hatch.Key)) { Start(e, In); return true; }
        }
        return false;
    }

    public override void OnTick(BlockEntity e, double dt)
    {
        var p = e.Pos; if (!p.Loaded || p.Id != e.BlockId) return;
        double ft = e.Num("form_t") - dt; if (ft > 0) e.SetNum("form_t", ft); else { e.SetNum("form_t", 1); GasRooms.Request(p); }
        int step = (int)e.Num("step"); if (step == 0) return;
        var ch = Find(p);
        if (ch == null || ch.Inner.Count == 0 || ch.Outer.Count == 0) { Go(e, 0); e.SetNum("status", 1); return; }
        e.SetNum("t", e.Num("t") + dt);
        switch (step)
        {
            case 1: case 11: // shut the hatches on the side we leave; wait until the chamber is a room of its own again
                var shut = step == 1 ? ch.Inner : ch.Outer;
                foreach (var h in shut) HatchBehavior.CloseNow(h);
                if (step == 1) foreach (var h in ch.Outer) HatchBehavior.CloseNow(h); // (shut already)
                if (shut.Any(HatchBehavior.IsOpen) || ch.Room == null) return;
                Go(e, step + 1); return;
            case 2: // pumping back (Plan / Settle) until the chamber is down to the target
                if (ch.Room == null) { Go(e, 1); return; }
                if (ch.InnerRoom == null || ch.Room.Bar <= PumpTarget(e, ch) + 1e-4) Go(e, 3);
                else if (e.Num("t") > .5 && e.Num("power") < 1e-9) e.SetNum("status", 2); // no power: it waits
                else e.SetNum("status", 0);
                return;
            case 3: // the rest goes out (or, below the outside's pressure, the outside's air comes in)
            {
                if (ch.Room == null) { Go(e, 1); return; }
                var air = Outside(ch); double po = air.IsVacuum ? 0 : air.Bar, frac = 1 - Math.Exp(-dt / VentTau), r = ch.Room.Bar;
                if (Math.Abs(r - po) < HatchBehavior.MaxDiff * .4)
                {
                    if (po <= 0 || air.Gas <= 0) ch.Room.Set(0, 0); else ch.Room.Set(air.Gas, ch.Room.MolAt(po), air.Comp);
                    Go(e, 4); return;
                }
                if (r > po) ch.Room.Take((ch.Room.Mol - ch.Room.MolAt(po)) * frac);
                else if (air.Gas > 0) ch.Room.Put(air.Gas, (ch.Room.MolAt(po) - ch.Room.Mol) * frac, double.MaxValue, air.Comp);
                return;
            }
            case 4: foreach (var h in ch.Outer) HatchBehavior.OpenNow(h); Go(e, 0); return;
            case 12: // gas in from the room behind the inner hatch, through its valve
                if (ch.Room == null) { Go(e, 11); return; }
                if (ch.InnerRoom == null) { Go(e, 0); e.SetNum("status", 1); return; }
                HatchBehavior.Flow(ch.InnerRoom, ch.Room, dt, SpecOf(e.BlockId).FillTau); // its own repressurisation valve
                if (Math.Abs(ch.InnerRoom.Bar - ch.Room.Bar) < HatchBehavior.MaxDiff * .4) Go(e, 13);
                return;
            case 13: foreach (var h in ch.Inner) HatchBehavior.OpenNow(h); Go(e, 0); return;
            default: Go(e, 0); return;
        }
    }

    // ---------- its pump: the chamber's gas back into the room behind the inner hatch ----------
    public void Plan(BlockEntity e, double dt, ref EnergyPlan pl)
    {
        e.SetNum("plan_n", 0);
        if ((int)e.Num("step") != 2 || !e.Pos.Loaded) return;
        var ch = Find(e.Pos); if (ch?.Room == null || ch.InnerRoom == null) return;
        var s = SpecOf(e.BlockId); double pin = ch.Room.Bar, target = PumpTarget(e, ch); if (pin <= target || pin <= 1e-9) return;
        double t = ch.Room.T, pout = Math.Max(ch.InnerRoom.Bar, pin);
        double nVol = s.Intake * pin * 1e5 / (Gas.R * t), w = Gas.R * t * Math.Log(pout / pin) / s.Efficiency + CompressorBehavior.BaseJPerMol;
        double n = Math.Min(Math.Min(nVol, s.MaxPower * WaterMachines.JoulesPerE / w) * dt, ch.Room.Mol - ch.Room.MolAt(target));
        if (n <= 1e-12) return;
        e.SetNum("plan_n", n); e.SetNum("plan_w", w); pl.Demand = n * w / WaterMachines.JoulesPerE;
    }
    public void Settle(BlockEntity e, double dt, double made, double got)
    {
        e.SetNum("power", dt > 0 ? got / dt : 0);
        double n = e.Num("plan_n"), w = e.Num("plan_w"); if (n <= 0 || w <= 0 || got <= 0) return;
        n = Math.Min(n, got * WaterMachines.JoulesPerE / w);
        var ch = Find(e.Pos); if (ch?.Room == null || ch.InnerRoom == null || n <= 1e-12) return;
        int gas = ch.Room.Gas; var tally = GasNet.NewTally(); double taken = ch.Room.Take(n, tally);
        double[] comp = tally.Sum() > 1e-15 ? tally : null;
        double put = ch.InnerRoom.Put(gas, taken, double.MaxValue, comp);
        if (taken - put > 1e-12) ch.Room.Put(gas, taken - put, double.MaxValue, comp); // no room for it inside: back
    }

    static string StepText(BlockEntity e) => (int)e.Num("step") switch
    {
        0 => (int)e.Num("status") == 1 ? "STOPPED: NOT AN AIRLOCK ANY MORE" : "READY (CLICK TO CYCLE)",
        1 => "CYCLING OUT: SHUTTING THE INNER HATCH",
        2 => (int)e.Num("status") == 2 ? "CYCLING OUT: NO POWER, WAITING" : $"CYCLING OUT: PUMPING THE AIR BACK INSIDE ({e.Num("power"):0.0} E/S)",
        3 => "CYCLING OUT: VENTING",
        4 => "CYCLING OUT: OPENING THE OUTER HATCH",
        11 => "CYCLING IN: SHUTTING THE OUTER HATCH",
        12 => "CYCLING IN: LETTING AIR IN",
        13 => "CYCLING IN: OPENING THE INNER HATCH",
        _ => "",
    };
    public override string Describe(BlockEntity e)
    {
        if (!e.Pos.Loaded) return "";
        var ch = Find(e.Pos);
        if (ch == null) return $"AIRLOCK PANEL: NOT AN AIRLOCK (ITS FRONT IN A CLOSED ROOM OF AT MOST {MaxCells} M3 WITH HATCHES IN ITS WALLS)";
        string H(List<BlockPos> hs) => hs.Count == 0 ? "NONE" : hs.Any(HatchBehavior.IsOpen) ? "OPEN" : "SHUT";
        return $"AIRLOCK {StepText(e)}  CHAMBER {ch.Bar:0.00} BAR  INNER HATCH {H(ch.Inner)}{(ch.InnerRoom != null ? $" ({ch.InnerRoom.Bar:0.00} BAR BEHIND)" : "")}  OUTER HATCH {H(ch.Outer)} ({Outside(ch).Bar:0.00} BAR BEYOND)";
    }
}
