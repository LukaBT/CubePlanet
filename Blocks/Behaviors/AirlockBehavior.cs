namespace CubePlanet;

/// <summary>
/// Airlock Panel (VESSELS.md section 16; key "airlock": {"pump_to", "fill_rate", "fill_tau"}): a block in a wall of an airlock chamber, its
/// front (its facing) in the chamber. It is the chamber's valve (it forms the chamber's room, and on a gas pipe it is that room's store) and
/// it runs the cycle. The chamber is the closed space in front of it (at most <see cref="MaxCells"/> cells, its hatches counted as walls
/// whether open or not); its hatches are the Pressure and Docking Hatches in the chamber's walls: an inner one has a room on its other side,
/// an outer one has not (space, the planet's air, the small space in front of a docking hatch).
/// <list type="bullet">
/// <item>Out (toward an outer hatch): the inner hatches shut; the Gas Compressors whose intake is the panel (or its gas pipe) pump the
/// chamber's gas into the tanks at their outlet, down to "pump_to" bar (they run only now: <see cref="CompressorBehavior"/>; switched off
/// or without power the panel waits for them; with none, or none that can take more, the air is vented); the rest is vented (or the
/// outside's air let in, on a planet); the outer hatches open.</item>
/// <item>In (toward an inner hatch): the outer hatches shut; the tanks those compressors fill (and any on the panel's own pipe) give their
/// gas back through its valve, choked flow ("fill_rate" mol a second per bar in the tanks: from 150 bar about a second); without tanks, or
/// once they are down to the chamber's pressure, gas comes in from the room behind the inner hatch ("fill_tau": its time constant); the
/// inner hatches open.</item>
/// </list>
/// <item>Where the gas outside is another one (Venus, Mars) as much of it as there is air inside is not enough: going out the chamber's air is pumped into the tanks first whatever the pressure outside; coming in
/// the panel pumps the outside's gas out of the chamber again before it lets air in.</item>
/// Right click on the panel cycles toward the side that is shut (both shut: away from where the chamber's pressure is); right click on a
/// hatch of its chamber that the pressure holds shut cycles toward that hatch (<see cref="HatchBehavior.Airlock"/>).
/// </summary>
public sealed class AirlockBehavior : BlockBehavior
{
    public const int MaxCells = 125;
    /// <summary>Seconds over which venting (or the outside's air coming in) closes in on the outside's pressure.</summary>
    public const double VentTau = 1;
    /// <summary>And over which the panel pumps the outside's gas out of the chamber.</summary>
    public const double PumpTau = 1.5;
    public sealed class Spec { public double PumpTo = .1, FillRate = 10, FillTau = 1.5; }
    static readonly Dictionary<int, Spec> specs = new();
    public static Spec SpecOf(int id)
    {
        lock (specs)
        {
            if (specs.TryGetValue(id, out var s)) return s;
            s = new Spec();
            if (DEFS[id] != null && DefinitionFile.Get(DEFS[id].Json, "properties.definition.airlock") is { ValueKind: System.Text.Json.JsonValueKind.Object } j)
            {
                s.PumpTo = DefinitionFile.Num(j, "pump_to", .1); s.FillRate = DefinitionFile.Num(j, "fill_rate", 10); s.FillTau = DefinitionFile.Num(j, "fill_tau", 1.5);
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
    static double PumpTarget(BlockEntity e, Chamber ch) => Math.Max(SpecOf(e.BlockId).PumpTo, ch.OuterSide is { } && !Foreign(ch) ? Outside(ch).Bar : 0);
    /// <summary>Is the gas outside another one than in the room inside?</summary>
    static bool Foreign(Chamber ch) => ch.InnerRoom is { } r && HatchBehavior.Strange(Outside(ch), new Atmosphere.Air(r.Bar, r.Temp, r.Mol > 0 ? r.Gas : 0, true, r.Mol > 0 ? r.C.GasComp() : null));
    /// <summary>Is the gas in the chamber another one than in the room inside (and more than what the pump leaves)?</summary>
    static bool Foul(BlockEntity e, Chamber ch) => ch.InnerRoom is { } r && ch.Room is { } c && c.Bar > SpecOf(e.BlockId).PumpTo + 1e-3 && HatchBehavior.Strange(new Atmosphere.Air(c.Bar, c.Temp, c.Mol > 0 ? c.Gas : 0, true, c.Mol > 0 ? c.C.GasComp() : null), new Atmosphere.Air(r.Bar, r.Temp, r.Mol > 0 ? r.Gas : 0, true, r.Mol > 0 ? r.C.GasComp() : null));

    // ---------- the cycle: "step" 0 ready; out 1 shutting the inner hatches, 2 pumping back, 3 venting, 4 opening the outer ones;
    // in 11 shutting the outer hatches, 14 pumping the outside's gas out, 12 filling, 13 opening the inner ones ----------
    const int Out = 1, In = 11;
    static void Go(BlockEntity e, int step) { e.SetNum("step", step); e.SetNum("t", 0); e.SetNum("status", 0); e.SetNum("ran_at", -9); e.SetNum("wait_at", -9); }
    static void Start(BlockEntity e, int dir)
    {
        if (e.Num("step") != 0) { UI.Note($"The airlock is cycling: {StepText(e)}", 3); return; }
        Go(e, dir);
        UI.Note(dir == Out ? "Airlock cycling out: the inner hatch shuts, its compressors pump the air into the tanks, then the outer hatch opens"
                           : "Airlock cycling in: the outer hatch shuts, the tanks fill the chamber, then the inner hatch opens", 4);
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
                Go(e, step == 1 ? 2 : Foul(e, ch) ? 14 : 12); return;
            case 2: // its compressors pump the chamber down (they report each tick they ran, or that they wait: off or no power)
            {
                if (ch.Room == null) { Go(e, 1); return; }
                double to = PumpTarget(e, ch), t = e.Num("t"); e.SetNum("pump_to", to);
                if (ch.Room.Bar <= to + 1e-4) { Go(e, 3); return; }
                if (t - e.Num("ran_at") < .35) e.SetNum("status", 0);
                else if (t - e.Num("wait_at") < .35) e.SetNum("status", 2);
                else if (t > 1) { Go(e, 3); e.SetNum("status", 3); } // none on its pipe, or none can take more: the air goes out
                return;
            }
            case 3: // the rest goes out (or, below the outside's pressure, the outside's air comes in)
            {
                if (ch.Room == null) { Go(e, 1); return; }
                var air = Outside(ch); double po = air.IsVacuum ? 0 : air.Bar, frac = 1 - Math.Exp(-dt / VentTau), r = ch.Room.Bar;
                if (Math.Abs(r - po) < HatchBehavior.MaxDiff * .4)
                {
                    if ((int)e.Num("status") == 3) UI.Note("The airlock had no compressor to pump its air into tanks: the air was vented", 4);
                    if (po <= 0 || air.Gas <= 0) ch.Room.Set(0, 0); else ch.Room.TakeAir(air);
                    Go(e, 4); return;
                }
                if (r > po) ch.Room.Take((ch.Room.Mol - ch.Room.MolAt(po)) * frac);
                else if (air.Gas > 0) ch.Room.LetIn(air, r + (po - r) * frac);
                return;
            }
            case 4: foreach (var h in ch.Outer) HatchBehavior.OpenNow(h); Go(e, 0); return;
            case 12: // gas in from the tanks (choked flow through its valve), else from the room behind the inner hatch
            {
                if (ch.Room == null) { Go(e, 11); return; }
                if (ch.InnerRoom == null) { Go(e, 0); e.SetNum("status", 1); return; }
                if (Math.Abs(ch.InnerRoom.Bar - ch.Room.Bar) < HatchBehavior.MaxDiff * .4) { Go(e, 13); return; }
                double got = ch.Room.Bar < ch.InnerRoom.Bar ? FromTanks(e, ch, dt) : 0;
                e.SetNum("status", got > 0 ? 4 : 0); e.SetNum("filled", e.Num("filled") + got);
                if (got <= 0) Sounds.Hold(e.Pos.Key, "hiss", e.Pos.Center, e.Pos.Vessel, 88 + 10 * Math.Log10(Math.Max(1e-3, Math.Abs(ch.InnerRoom.Bar - ch.Room.Bar)))); if (got <= 0) HatchBehavior.Flow(ch.InnerRoom, ch.Room, dt, SpecOf(e.BlockId).FillTau); // its own repressurisation valve
                return;
            }
            case 14: // the outside's gas out of the chamber, by the panel's own pump, back outside: what it leaves (8 mbar) is little
            {
                if (ch.Room == null) { Go(e, 11); return; } const double to = .008; if (ch.Room.Bar <= to + 1e-3) { Go(e, 12); return; }
                ch.Room.Take((ch.Room.Mol - ch.Room.MolAt(to * .98)) * (1 - Math.Exp(-dt / PumpTau))); return;
            }
            case 13: foreach (var h in ch.Inner) HatchBehavior.OpenNow(h); Go(e, 0); return;
            default: Go(e, 0); return;
        }
    }

    // ---------- filling from the tanks ----------
    /// <summary>The tanks that give their gas back: those at the outlets of the Gas Compressors whose intake is the panel or its gas pipe,
    /// and those on the panel's own pipe (not the chamber itself).</summary>
    public static List<GasStore> Tanks(BlockPos panel, int gas)
    {
        var res = new List<GasStore>(); var keys = new HashSet<long> { panel.Key };
        void Add(BlockPos start, BlockPos machine) { foreach (var (t, _) in GasNet.Reach(start, machine, gas)) if (keys.Add(t.Key)) res.Add(t); }
        void Compressor(BlockPos c, BlockPos from)
        {
            if (!BlockStates.entities.TryGetValue(c.Key, out var ce) || BEH[ce.BlockId] is not CompressorBehavior) return;
            var (dx, dy, dz) = WaterMachines.Dir(ce);
            if (c.TryOffset(-dx, -dy, -dz, out var back) && back.Key == from.Key && c.TryOffset(dx, dy, dz, out var front)) Add(front, c);
        }
        // the panel's pipe: walk it, every compressor with its back on it (or on the panel)
        var seen = new HashSet<long> { panel.Key }; var q = new Queue<BlockPos>(); q.Enqueue(panel);
        while (q.Count > 0 && seen.Count < 4096)
        {
            var p = q.Dequeue();
            for (int k = 0; k < 6; k++)
            {
                if (!p.TryOffset(DX[k], DY[k], DZ[k], out var n) || !n.Loaded || seen.Contains(n.Key)) continue;
                if (BEH[n.Id] is CompressorBehavior) { Compressor(n, p); continue; }
                if (GasNet.IsPipe(n.Id)) { seen.Add(n.Key); q.Enqueue(n); }
                else if (p.Key != panel.Key && GasNet.StoreAt(n) is { } st && keys.Add(st.Key)) res.Add(st);
            }
        }
        return res;
    }
    /// <summary>One tick of gas from the tanks into the chamber, up to the inner room's pressure: choked flow through its valve, "fill_rate"
    /// mol a second per bar in the fullest tank, each tank giving only what it holds above the chamber's pressure. Returns the mol.</summary>
    static double FromTanks(BlockEntity e, Chamber ch, double dt)
    {
        int gas = ch.InnerRoom.Gas; if (gas <= 0) return 0;
        double want = ch.Room.MolAt(ch.InnerRoom.Bar) - ch.Room.Mol; if (want <= 1e-12) return 0;
        var tanks = Tanks(e.Pos, gas).Where(t => t.Gas == gas && t.Bar > ch.Room.Bar + HatchBehavior.MaxDiff).OrderByDescending(t => t.Bar).ToList();
        if (tanks.Count == 0) return 0;
        double n = Math.Min(want, SpecOf(e.BlockId).FillRate * tanks[0].Bar * dt), got = 0; var tally = GasNet.NewTally();
        foreach (var t in tanks) { if (n - got <= 1e-12) break; got += t.Take(Math.Min(n - got, Math.Max(0, t.Mol - t.MolAt(ch.Room.Bar))), tally); }
        if (got <= 1e-12) return 0;
        { var c = ch.Room.C; double had = c.GasMol; if (c.T > 293 && had + got > 0) { c.T = (c.T * had + 293 * got) / (had + got); ch.Room.Write(c); } } // (what is in the tanks is cool)
        double put = ch.Room.Put(gas, got, double.MaxValue, tally.Sum() > 1e-15 ? tally : null);
        if (got - put > 1e-12) tanks[0].Put(gas, got - put, double.MaxValue, tally.Sum() > 1e-15 ? tally : null);
        return put;
    }

    static string StepText(BlockEntity e) => (int)e.Num("step") switch
    {
        0 => (int)e.Num("status") == 1 ? "STOPPED: NOT AN AIRLOCK ANY MORE" : "READY (CLICK TO CYCLE)",
        1 => "CYCLING OUT: SHUTTING THE INNER HATCH",
        2 => (int)e.Num("status") == 2 ? "CYCLING OUT: WAITING FOR ITS COMPRESSORS (OFF OR NO POWER)" : "CYCLING OUT: COMPRESSORS PUMPING THE AIR INTO THE TANKS",
        3 => (int)e.Num("status") == 3 ? "CYCLING OUT: NO COMPRESSOR PUMPING, VENTING THE AIR" : "CYCLING OUT: VENTING THE REST",
        4 => "CYCLING OUT: OPENING THE OUTER HATCH",
        11 => "CYCLING IN: SHUTTING THE OUTER HATCH",
        14 => "CYCLING IN: PUMPING THE OUTSIDE'S GAS OUT",
        12 => (int)e.Num("status") == 4 ? "CYCLING IN: AIR IN FROM THE TANKS" : "CYCLING IN: LETTING AIR IN FROM INSIDE",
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
