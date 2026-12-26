namespace CubePlanet;

/// <summary>
/// Making a vessel from blocks built on a launch pad (VESSELS.md section 3). From the command pod, a flood fill through face-connected blocks
/// (not air, not liquids) finds the rocket. It never enters a launch pad block (tag launch_pad: pad, clamps) nor any cell at or below the top
/// of the pad the rocket stands on (the pad cells it reaches going down), so the ground under the pad is never part of it. It is refused, with
/// the place shown, when it reaches a block no player placed (the ground beside the pad), a block that can't be on a vessel yet, a band border
/// or cube edge, or more than <see cref="MaxBlocks"/> blocks.
/// </summary>
public static class VesselAssembly
{
    public const int MaxBlocks = 20000;
    /// <summary>Behaviours whose blocks may go on a vessel now. A vessel's cells are block positions (BlockPos.InVessel), so machines tick
    /// there and energy networks join through cables in it; machines that need planet water, wind, rooms, pipes or power lines (registries
    /// of planet cells) are let on one kind at a time as they are made to work (VESSELS.md section 14).</summary>
    static readonly HashSet<string> Allowed = new() { "", "door", "bed", "container", "stairs", "connecting", "command_pod", "cabin",
        "battery", "solar_panel", "lamp", "status_lamp", "electric_furnace", "charger", "gas_room_valve", "ring_frame", "ring_bearing", "tank_port", "hull_frame",
        "gas_tank", "hydrogen_tank", "compressor", "electrolyzer", "fuel_cell", "air_separator", "liquefier", "sabatier", // gas machines on gas pipes (section 14 step 4a)
        "pump", "pipe_valve", // liquid pumps and the pipe valve (4b)
        "farmland", "crop", "sprinkler", // farms (4d)
        "hatch", "airlock", // pressure hatches and the airlock panel (section 16)
        "heater", "thermostat", "radiator", "propellant_pump", "landing_leg", "parachute", "heat_shield", "elevator", "elevator_car", "elevator_stop", "sign", "ion_engine", "nuclear_engine",
        "propeller", "control_fin", // boats and the like (section 48)
        "wheel", "rotor", "gas_turbine", "coupler", "pivot", "ballast_tank", "balloon", "catapult", "charge", // cars, helicopters, trains, submarines, carriers (sections 50 to 56)
        // machines aboard (section 25): rotation (shafts, gearboxes, motors, generators, mills, the mechanical pump, wind turbines), the
        // coal furnace and generator (fire needs the air's oxygen), industry, transformers, belts and extractors, miners (they dig the ground
        // under a landed vessel), water machines (the vessel's water: a drain into its store, a spring out of it, turbines)
        "shaft", "gearbox", "motor", "generator", "spring", "processor", "mechanical_pump", "wind_turbine", "coal_generator", "smelting",
        "industry", "transformer", "conveyor", "extractor", "miner", "drain", "turbine",
        "reactor", "reactor_fuel", "reactor_pump", "isotope_target", "spent_fuel", "melted_core", "steam_turbine", "cooling_intake", "cooling_tower", "radiator_panel", "small_reactor", "rtg" /* nuclear power */ }; // a ring to live in (section 22) // pressure hatches and the airlock panel (section 16) // liquid pumps and the pipe valve (4b): water in tanks moved by pressure (and felt gravity)

    public sealed class Plan
    {
        public bool Ok; public string Why; public BlockPos? Bad;
        public BlockPos Pod; public int PadTop;
        public readonly List<BlockPos> Cells = new();
        public double Mass; public V3 CoM; // world
        /// <summary>Height of the centre of mass above the pad's top (m).</summary>
        public double CoMHeight;
    }

    /// <summary>Can this kind of block be part of a vessel (built on before assembly, or placed onto one)?</summary>
    public static bool CanBeOnVessel(BlockDefinition d) => d != null && Allowed.Contains(d.Behavior ?? "");
    static bool Placed(BlockPos p) { lock (EditLock) return edits.TryGetValue(p.Key, out ushort e) && e != 0; }
    static bool Connects(int id) => id != 0 && !LIQ[id];
    static bool IsPad(int id) => DEFS[id]?.Vessel is { LaunchPad: true } || WheelPhysics.IsRail(id); // (and rails: a wagon built on its track stood on all of the track)
    /// <summary>A pad built into a ship (a carrier's deck, higher than what she stands on): part of her. Clamps never are.</summary>
    static bool Deck(BlockPos p, int padTop) => DEFS[p.Id]?.IdName == "launch_pad" && p.Y > padTop && Placed(p);
    static Plan Fail(Plan pl, string why, BlockPos? at = null) { pl.Ok = false; pl.Why = why; pl.Bad = at; return pl; }

    /// <summary>Works out what would become the vessel, without changing anything.</summary>
    public static Plan Make(BlockPos pod)
    {
        var pl = new Plan { Pod = pod };
        if (pod.Core) return Fail(pl, "Vessels can't be built in the planet's core", pod);
        // pass 1: through player-placed blocks, find the pad cells the rocket stands on (reached by a step down)
        var seen = new HashSet<BlockPos> { pod }; var q = new Queue<BlockPos>(); q.Enqueue(pod);
        int padTop = int.MinValue, n = 0;
        while (q.Count > 0 && n++ < MaxBlocks * 2)
        {
            var p = q.Dequeue();
            for (int d = 0; d < 6; d++)
            {
                if (!p.TryOffset(DX[d], DY[d], DZ[d], out var nb) || !nb.Loaded || !seen.Add(nb)) continue;
                int id = nb.Id; if (!Connects(id)) continue;
                if (IsPad(id)) { if (DY[d] < 0 && nb.B == pod.B && nb.F == pod.F) padTop = Math.Max(padTop, nb.Y); continue; }
                if (Placed(nb)) q.Enqueue(nb);
            }
        }
        // (no launch pad: it must touch no ground at all, pass 2: a boat built in the water floats off, a craft built on nothing falls)
        if (padTop != int.MinValue && pod.Y <= padTop) return Fail(pl, "The seat must be above the launch pad", pod);
        pl.PadTop = padTop;
        // pass 2: the vessel: everything connected above the pad's top
        seen = new HashSet<BlockPos> { pod }; q.Clear(); q.Enqueue(pod);
        while (q.Count > 0)
        {
            var p = q.Dequeue(); int pid = p.Id; pl.Cells.Add(p);
            if (pl.Cells.Count > MaxBlocks) return Fail(pl, $"Too big: more than {MaxBlocks} blocks", p);
            if (p.B != pod.B || p.F != pod.F) return Fail(pl, "It crosses a band border or a cube edge of the planet grid", p);
            var beh = DEFS[pid]?.Behavior ?? "";
            if (!Allowed.Contains(beh)) return Fail(pl, $"{DEFS[pid].Name} can't be on a vessel yet", p);
            for (int d = 0; d < 6; d++)
            {
                if (!p.TryOffset(DX[d], DY[d], DZ[d], out var nb) || seen.Contains(nb)) continue;
                if (!nb.Loaded) return Fail(pl, "Part of it is too far away (not loaded)", p);
                int id = nb.Id; if (!Connects(id) || IsPad(id) && !Deck(nb, padTop)) continue;
                if (nb.B == pod.B && nb.F == pod.F && nb.Y <= padTop) continue;
                seen.Add(nb);
                if (!Placed(nb)) return Fail(pl, $"{DEFS[id]?.Name ?? "This block"} is part of the ground: leave a gap (build it in the water, or on launch pad blocks)", nb);
                q.Enqueue(nb);
            }
        }
        V3 s = new(); double m = 0;
        foreach (var p in pl.Cells) { double cm = Vessel.CellMass(p.Id, BlockStates.Entity(p)); m += cm; s += p.Center * cm; }
        pl.Mass = m; pl.CoM = m > 0 ? s * (1 / m) : pod.Center;
        pl.CoMHeight = padTop == int.MinValue ? double.NaN : pl.CoM.Len - (bands[pod.B].inner + padTop + 1);
        pl.Ok = true; return pl;
    }

    /// <summary>Moves the planned blocks out of the planet grid into a new vessel (their cells become air) and returns it.</summary>
    public static Vessel Execute(Plan pl)
    {
        var pod = pl.Pod;
        var v = new Vessel { Home = true, HomeB = pod.B, HomeF = pod.F, HomeX = pod.X, HomeY = pod.Y, HomeZ = pod.Z };
        // frame: the planet grid's axes at the pod, made exactly orthonormal (up first)
        var (ax, up, az) = pod.Axes();
        V3 ey = M.Nrm(up), ex = M.Nrm(ax - ey * M.Dot(ax, ey)), ez = az - ey * M.Dot(az, ey); ez = M.Nrm(ez - ex * M.Dot(ez, ex));
        // (the grid is not square everywhere: whoever faces north or south at a helm keeps exactly that way, along the runway or road it was built on)
        if (DEFS[pod.Id]?.Vessel is { NoseForward: true } && DEFS[pod.Id].State.Find("facing") is { } ff && ff.Values[ff.Index((uint)pod.State)] is "north" or "south") { ez = M.Nrm(az - ey * M.Dot(az, ey)); ex = M.Cross(ey, ez); }
        v.Ex = ex; v.Ey = ey; v.Ez = ez; v.Pos = pod.Center - (ex + ey + ez) * .5;
        foreach (var p in pl.Cells) if (DEFS[p.Id]?.Vessel?.Tank != null) BlockStates.EntityOrNew(p, p.Id); // tanks carry their propellant as block entity numbers
        foreach (var p in pl.Cells) v.Set(p.X - pod.X, p.Y - pod.Y, p.Z - pod.Z, p.Id, p.State, BlockStates.Entity(p));
        foreach (var p in pl.Cells) { BlockStates.entities.Remove(p.Key); p.Set(0); }
        foreach (var p in pl.Cells) BlockActions.NotifyNeighbors(p);
        Vessels.Add(v); v.Name = "Vessel " + v.Id;
        return v;
    }
}
