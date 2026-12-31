namespace CubePlanet;

/// <summary>
/// Placing, breaking and using blocks the way a player does: facing from the look direction, multiblocks (every part must fit; breaking one
/// part removes all), behaviour hooks, block entities and neighbour notifications. What placing costs is the player's business (<see cref="Progress.Placed"/>). Breaking drops
/// the block's items and everything its block entities held as item entities on the ground (<see cref="Entities"/>).
/// </summary>
public static class BlockActions
{
    /// <summary>Cells a placed block may replace: air, water, plants, snow that lies.</summary>
    public static bool Replaceable(int id) => id == 0 || LIQ[id] || SPC[id] != 0 || SnowCover.Is(id) || id == Flames.Id;

    /// <summary>Facing index for a block placed while looking along look (see placement_facing).</summary>
    public static int FacingFor(BlockDefinition d, BlockPos p, V3 look, int orient = 0)
    {
        var f = d.State.Find("facing"); if (f == null) return 0;
        var (ax, ay, az) = p.Axes(); V3 l = BlockOrient.Back(orient, new V3(M.Dot(look, ax), M.Dot(look, ay), M.Dot(look, az))); // in the block's own frame
        double x = l.X, y = l.Y, z = l.Z;
        string dir = Math.Abs(x) > Math.Abs(z) ? (x > 0 ? "east" : "west") : (z > 0 ? "south" : "north");
        if (Array.IndexOf(f.Values, "up") >= 0 && Math.Abs(y) > Math.Max(Math.Abs(x), Math.Abs(z))) dir = y > 0 ? "up" : "down";
        if (!d.FacingAway) dir = dir switch { "east" => "west", "west" => "east", "north" => "south", "south" => "north", "up" => "down", _ => "up" };
        return Math.Max(0, Array.IndexOf(f.Values, dir));
    }
    /// <summary>A part that stands on what it is clicked onto (<see cref="BlockDefinition.Mount"/>), looked at straight on, would point right into it: it points away. x, y, z: the way from its cell to the clicked block (its own axes).</summary>
    public static int Mounted(BlockDefinition d, int facing, (int x, int y, int z)? on)
    {
        if (d.Mount == 0 || on is not var (x, y, z) || d.State.Find("facing") is not { } f || y < 0 && d.Mount == 1) return facing; string into = x > 0 ? "east" : x < 0 ? "west" : y > 0 ? "up" : y < 0 ? "down" : z > 0 ? "south" : "north", away = x > 0 ? "west" : x < 0 ? "east" : y > 0 ? "down" : y < 0 ? "up" : z > 0 ? "north" : "south";
        return f.Values[facing] == into && Array.IndexOf(f.Values, away) is >= 0 and var k ? k : facing;
    }
    static string FacingName(BlockDefinition d, int state) { var f = d.State.Find("facing"); return f == null ? "north" : f.Values[f.Index((uint)state)]; }

    /// <summary>Cells of all parts of the multiblock that p belongs to (just p for normal blocks); false if p's state matches no part.</summary>
    public static bool Parts(BlockPos p, int id, int state, List<(BlockPos pos, int part)> into)
    {
        into.Clear(); var d = DEFS[id];
        if (d == null || d.Parts.Length == 0) { into.Add((p, -1)); return true; }
        int me = d.PartOf((uint)state); if (me < 0) { into.Add((p, -1)); return false; }
        string face = FacingName(d, state); int o = ORIENT[id] ? BlockOrient.Of(state) : 0;
        var (ox, oy, oz) = PartOffset(face, o, d.Parts[me]);
        if (!p.TryOffset(-ox, -oy, -oz, out var origin)) return false;
        for (int i = 0; i < d.Parts.Length; i++)
        {
            var (x, y, z) = PartOffset(face, o, d.Parts[i]);
            if (origin.TryOffset(x, y, z, out var q)) into.Add((q, i));
        }
        return true;
    }

    /// <summary>A multiblock part's offset turned by the facing, then by the way up (<see cref="BlockOrient"/>).</summary>
    public static (int x, int y, int z) PartOffset(string facing, int orient, BlockDefinition.Part part)
    {
        var (x, y, z) = BlockVariant.TurnOffset(facing, part.X, part.Y, part.Z);
        return BlockOrient.Turn(orient, x, y, z);
    }

    /// <summary>Places block id at cell 'at' as a player looking along 'look' would. Returns false (with a reason) if it does not fit.</summary>
    /// <param name="upperHalf">the click was on the upper half of a side face or on the underside of a block: blocks with a "half" field
    /// (values bottom / top) are placed upside down, like Minecraft stairs</param>
    /// <param name="orient">which way its top points (<see cref="BlockOrient"/>; 0 = up)</param>
    public static bool Place(BlockPos at, int id, V3 look, out string why, bool upperHalf = false, int orient = 0, (int x, int y, int z)? on = null)
    {
        why = null; var d = DEFS[id];
        if (d == null) { at.Set(id); return true; }
        if (SnowCover.Is(id) && at.Id == id) { int n = SnowCover.Layers(at.State); if (n < 8) BlockStates.Set(at, n); return n < 8; } // (a layer more)
        if (!ORIENT[id]) orient = 0;
        int facing = Mounted(d, FacingFor(d, at, look, orient), on); var ff = d.State.Find("facing");
        uint baseWord = (uint)BlockOrient.With(ff != null ? (int)ff.With(0, facing) : 0, orient);
        var hf = d.State.Find("half");
        if (hf != null && hf.Packed && hf.Values != null && Array.IndexOf(hf.Values, "top") >= 0 && Array.IndexOf(hf.Values, "bottom") >= 0)
            baseWord = hf.With(baseWord, Array.IndexOf(hf.Values, upperHalf ? "top" : "bottom"));
        var cells = new List<(BlockPos pos, uint word)>();
        if (d.Parts.Length == 0) cells.Add((at, baseWord));
        else
        {
            string face = ff != null ? ff.Values[facing] : "north";
            foreach (var part in d.Parts)
            {
                var (x, y, z) = PartOffset(face, orient, part);
                if (!at.TryOffset(x, y, z, out var q)) { why = "Does not fit here"; return false; }
                cells.Add((q, d.State.Apply(baseWord, part.State)));
            }
        }
        foreach (var (q, _) in cells) if (!Replaceable(q.Id)) { why = $"{d.Name} needs {cells.Count} free cells"; return false; }
        BlockOrient.Placing = orient; bool can = BEH[id] == null || BEH[id].CanPlaceAt(at, id, out why); BlockOrient.Placing = 0;
        if (!can) return false;
        foreach (var (q, w) in cells) q.Set(id, (int)w);
        if (BlockKinds.Is(id)) { BlockKinds.Clicked = on is { } o && at.TryOffset(o.x, o.y, o.z, out var clicked) ? clicked : null; if (BEH[id] == null) BlockKinds.Placed(at, id); }
        BEH[id]?.OnPlace(at, id); BlockKinds.Clicked = null; Sounds.Of(id, "place", at);
        foreach (var (q, _) in cells) NotifyNeighbors(q);
        return true;
    }

    /// <summary>Breaks the block at p (every part of a multiblock). burnt: nothing of it is left to pick up.</summary>
    public static void Break(BlockPos p, bool burnt = false)
    {
        int id = p.Id; if (id == 0) return;
        int state = p.State; var parts = new List<(BlockPos pos, int part)>();
        Parts(p, id, state, parts);
        Sounds.Of(id, burnt ? "burnt" : "break", p); var harvest = BEH[id]?.Harvest(p, id, state);
        var drops = harvest != null ? harvest.Where(s => s != null && !s.IsEmpty).ToList() : ItemsUtil.PlainDrops(id);
        foreach (var (q, _) in parts) if (BlockStates.entities.TryGetValue(q.Key, out var be)) drops.AddRange(be.AllItems().Select(s => s.Clone())); // chest / machine contents
        if (burnt) drops.Clear(); // (gone in the fire, with what was in it)
        BEH[id]?.OnBreak(p, id, state); foreach (var (q, _) in parts) Pouring.TankBroken(q);
        foreach (var (q, _) in parts) if (q.Id == id) { BlockStates.entities.Remove(q.Key); q.Set(0); }
        foreach (var (q, _) in parts) NotifyNeighbors(q);
        PlayerInventory.Take(drops); Entities.DropAt(p, drops); // item entities popping out of the broken block (they join into stacks and are picked up by walking over them)
    }

    /// <summary>Removes p if it is a multiblock part whose other parts are gone (e.g. the other door half was replaced).</summary>
    public static void RemoveIfBroken(BlockPos p, int id)
    {
        var d = DEFS[id]; if (d == null || d.Parts.Length == 0) return;
        var parts = new List<(BlockPos pos, int part)>();
        if (!Parts(p, id, p.State, parts) || parts.Count < d.Parts.Length || parts.Any(q => q.pos.Id != id)) { BlockStates.entities.Remove(p.Key); p.Set(0); }
    }
    /// <summary>Does right-clicking this block do something?</summary>
    public static bool CanUse(int id) => BlockKinds.CanTurn(id) || (BEH[id]?.Usable ?? false) || (DEFS[id]?.UiId.Length ?? 0) > 0;
    /// <summary>Right click on a block: its behaviour, else its UI (ui_id). False if the block has no use.</summary>
    public static bool Use(BlockPos p)
    {
        int id = p.Id, state = p.State; if (BlockKinds.CanTurn(id)) { BlockKinds.Next(p); return true; }
        if (BEH[id] != null && BEH[id].OnUse(p, id, state)) { if (BEH[id] is not HatchBehavior) Sounds.Used(p, id, state); return true; }
        var d = DEFS[id];
        if (d != null && d.UiId.Length > 0) { Sounds.Of(id, "use", p); UI.OpenBlockUi(d.UiId, p, id); return true; }
        return false;
    }

    static readonly int[][] N6 = { new[] { 1, 0, 0 }, new[] { -1, 0, 0 }, new[] { 0, 1, 0 }, new[] { 0, -1, 0 }, new[] { 0, 0, 1 }, new[] { 0, 0, -1 } };
    public static void NotifyNeighbors(BlockPos p)
    {
        foreach (var o in N6)
            if (p.TryOffset(o[0], o[1], o[2], out var q)) { int nb = q.Id; BEH[nb]?.OnNeighborChanged(q, nb, p); }
    }

    // ---------- block entity ticking (furnaces, machines): 10 times per second ----------
    static double tickAcc;
    /// <summary>Machine tick time per part (Stopwatch ticks): 0 tanks, 1 rotation networks, 2 energy networks (3 of it: building them), 3 block ticks.</summary>
    public static readonly long[] Prof = new long[5];
    /// <summary>The game spreads each step's block entity ticks over the frames until the next step (a ring station's 28,000 crops and machines
    /// in one frame every 0.1 s were a stutter: 5 to 8 ms in one frame of 3). Off: each step's ticks all at once (tests, benches, servers that
    /// check right after a step).</summary>
    public static bool Spread;
    public static void Tick(double dt)
    {
        BlockKinds.Step(); tickAcc += dt; EnergyNet.Advance(tickAcc / .1);
        if (pendN > 0) RunPending(tickAcc >= .1 ? pendN : (int)(pendN * Math.Min(1, tickAcc / .1))); // this step's ticks, as far as its time has gone
        if (tickAcc < .1) return; double all = tickAcc; tickAcc = 0;
        if (BlockStates.entities.Count == 0 && Vessels.All.Count == 0) return; // (vessels' water flows with no machines anywhere)
        // game time in steps of at most a quarter second, so machines and tanks see the same small steps after a long frame
        int n = (int)Math.Ceiling(all / MaxStep - 1e-9); for (int i = 0; i < n; i++) TickStep(all / n, Spread && i == n - 1);
    }
    static BlockEntity[] pend = Array.Empty<BlockEntity>(); static int pendN, pendAt; static double pendStep; static long pendStepNo;
    /// <summary>The pending step's ticks up to index upto.</summary>
    static void RunPending(int upto)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        for (; pendAt < upto && pendAt < pendN; pendAt++) TickOne(pend[pendAt], pendAt, pendStep, pendStepNo);
        if (pendAt >= pendN) { Array.Clear(pend, 0, pendN); pendN = pendAt = 0; }
        Prof[3] += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
    }
    static void TickOne(BlockEntity e, int i, double step, long no)
    {
        var b = BEH[e.BlockId]; if (b == null) return;
        int every = b.TickEvery; if (every > 1 && (i + no) % every != 0) return;
        if (!EntityLists.Alive("tick", e)) return;
        long tp = EnergyNet.TypeProf != null ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        b.OnTick(e, step * every);
        if (EnergyNet.TypeProf != null) EnergyNet.Note("tick " + DEFS[e.BlockId].IdName, tp);
    }
    static long stepNo;
    /// <summary>Machine steps so far (benches).</summary>
    public static long Steps => stepNo;
    static readonly Dictionary<Type, bool> ticks = new();
    /// <summary>Does this behaviour do anything in OnTick (overrides it)?</summary>
    static bool Ticks(BlockBehavior b)
    {
        var t = b.GetType(); if (ticks.TryGetValue(t, out bool v)) return v;
        v = t.GetMethod(nameof(BlockBehavior.OnTick))?.DeclaringType != typeof(BlockBehavior); ticks[t] = v; return v;
    }
    /// <summary>Longest machine step (s).</summary>
    public const double MaxStep = .25;
    static void TickStep(double step, bool spread = false)
    {
        EnergyNet.Finish(); if (pendN > 0) RunPending(pendN); // (the last step's ticks first: steps stay in order)
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        GasRooms.Tick(step); // sealed rooms: leaks through holes, flood fills after edits, walls blowing out; their heat
        VesselWater.Tick(step); // vessels' loose water: flowing, freezing, melting, boiling
        long t1 = System.Diagnostics.Stopwatch.GetTimestamp(); Kinetics.Tick(step); // rotation first: generators know their input before the energy networks balance
        long t2 = System.Diagnostics.Stopwatch.GetTimestamp(); if (spread) EnergyNet.Start(step); else EnergyNet.Tick(step);
        long t3 = System.Diagnostics.Stopwatch.GetTimestamp();
        // the block entities whose behaviour ticks; those that tick every n-th step (farming: once a second) take turns, n steps' time each
        stepNo++;
        var list = EntityLists.Get("tick", e => BEH[e.BlockId] is { } b && Ticks(b));
        if (spread)
        {   // spread over the frames to the next step (Tick runs them as the step's time goes by); a copy: the list is made again in place
            if (pend.Length < list.Count) pend = new BlockEntity[list.Count + list.Count / 4]; list.CopyTo(pend); pendN = list.Count; pendAt = 0; pendStep = step; pendStepNo = stepNo;
        }
        else for (int i = 0; i < list.Count; i++) TickOne(list[i], i, step, stepNo);
        long t4 = System.Diagnostics.Stopwatch.GetTimestamp(); Prof[0] += t1 - t0; Prof[1] += t2 - t1; Prof[2] += t3 - t2; Prof[3] += t4 - t3;
    }
}
