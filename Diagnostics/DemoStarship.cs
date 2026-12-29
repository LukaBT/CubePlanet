namespace CubePlanet;

/// <summary>
/// The Starship-like rocket that flies to the big ring station (VESSELS.md section 26): a booster and a ship on one 9 m Hull Frame, 122 m
/// tall, 5,000 t at liftoff with its cargo. From the bottom:
/// <list type="bullet">
/// <item>The booster: 33 Methane Engines (Raptor-like) under a layer of pipes round the frame (the hull's fuel manifold), its oxygen and
/// methane tanks (68 m) and a bulkhead on top.</item>
/// <item>The hot-staging ring: a Decoupler on the axis in that bulkhead, its north face up: it cuts the whole hull there
/// (VesselPhysics.HullCut) and the booster's fuel line ends at it. Above it the ship's 3 Methane Engines and 3 Methane Vacuum Engines
/// (Raptor Vacuum-like) hang under the ship's bottom, on pipes from its oxygen tank's port, with its reaction wheels.</item>
/// <item>The ship: its oxygen and methane tanks (24 m), then the payload bay: a crew space from the bulkhead over the tanks up to the
/// docking hatch on its nose's flat top (decks, a ladder), the command pod and 24 cargo chests on its two lowest decks; 8 groups of
/// methane thrusters outside the skin, on its main tanks.</item>
/// </list>
/// The tanks are filled to the chosen loads (not to the brim) and the chests take steel ingots up to the liftoff mass: the cargo is
/// what is left of 5,000 t after the rocket and its propellant.
/// </summary>
public static partial class DemoWorld
{
    /// <summary>Liftoff mass with cargo (kg).</summary>
    public const double StarshipLiftoff = 5_000_000;
    /// <summary>The propellant loaded (kg): booster and ship (tuned for the most cargo at the station, VESSELS.md section 26).</summary>
    public static double StarshipBoosterProp = 2_109_000, StarshipShipProp = 741_000;
    /// <summary>The tanker's booster load (kg): it burns out 60 to 100 m/s short of orbit with the ship's tanks full (2,109 t let it go with 690 t
    /// still in it; VESSELS.md section 34).</summary>
    public const double TankerBoosterProp = 1_800_000;
    /// <summary>The hull's levels (m up from the bottom of the hull, layer 0 at vessel y 2): the booster's tanks 0..68, the hot-staging
    /// ring's two layers (68: the booster's top bulkhead, 69: the ship's engines), the ship's tanks 70..94, the payload bay from 94 (the
    /// hull's straight part ends at 102, the nose is 18 m) with decks at 95, 99, 103, 107 and 111 (things stand on decks: one in the bulkhead's
    /// layer would open the tank under it).</summary>
    public const int SsLength = 102, SsBoosterTop = 68, SsShipBottom = 70, SsShipTop = 94, SsY0 = 2;
    static readonly int[] SsDecks = { 95, 99, 103, 107, 111 };
    /// <summary>A tanker (VESSELS.md section 28): the ship's tanks to the brim and no steel (a full booster would nearly escape this small
    /// planet on its own): what the ship has left at the station is cargo for its depot, less what it keeps to land back on its pad (at
    /// least 150 t).</summary>
    public static bool StarshipTanker;
    /// <summary>The ship's pod (on the payload bay's floor).</summary>
    public static readonly (int x, int y, int z) StarshipPod = (2, SsY0 + 95, 0);

    /// <summary>The Starship on the pad (its engines on pad cell (0, 1, 0)), its tanks loaded and its cargo up to the liftoff mass.</summary>
    internal static Vessel BuildStarship(double boosterProp, double shipProp, out string report)
    {
        var b = At(0, 1, 0); var (ax, upg, az) = b.Axes();
        V3 ey = M.Nrm(upg), ex = M.Nrm(ax - ey * M.Dot(ax, ey)), ez = az - ey * M.Dot(az, ey); ez = M.Nrm(ez - ex * M.Dot(ez, ex));
        return BuildStarship(b.Center - (ex + ey + ez) * .5, ex, ey, ez, boosterProp, shipProp, StarshipTanker ? 0 : StarshipLiftoff, out report);
    }

    /// <summary>The Starship with its cell (0, 0, 0) at pos, its grid along ex, ey, ez (asleep, at rest); liftoff: the mass the cargo makes
    /// it up to (0: no cargo); thick: its crew space in walls that hold 100 bar (where the air outside would push light ones in).</summary>
    internal static Vessel BuildStarship(V3 pos, V3 ex, V3 ey, V3 ez, double boosterProp, double shipProp, double liftoff, out string report, bool thick = false)
    {
        report = null;
        var v = new Vessel { Name = "Starship", Sas = true, Asleep = true }; v.Ex = ex; v.Ey = ey; v.Ez = ez; v.Pos = pos;
        void Pv(int x, int y, int z, string n, string facing = null)
        {
            int id = Id(n); var d = DEFS[id]; var ff = d.State.Find("facing"); int i = ff == null || facing == null ? -1 : Array.IndexOf(ff.Values, facing);
            v.Set(x, y, z, id, i < 0 ? 0 : (int)ff.With(0, i), d.State.Entity.Count > 0 ? new BlockEntity(default, id, d.State) : null);
        }
        // the booster's engines: 33, the cells nearest the axis (a pinwheel of 4 in the last ring keeps the push on the axis), each under a pipe
        // of the layer round the frame
        var eng = new List<(int x, int z)>();
        for (int x = -3; x <= 3; x++) for (int z = -3; z <= 3; z++) if (x * x + z * z <= 9) eng.Add((x, z));
        eng.AddRange(new[] { (3, 1), (-1, 3), (-3, -1), (1, -3) });
        foreach (var (x, z) in eng) { Pv(x, 0, z, "methane_engine", "down"); if (x != 0 || z != 0) Pv(x, 1, z, "liquid_pipe"); }
        // the frame: 9 m across, 102 m of hull and an 18 m nose cut flat for a docking hatch; bulkheads at the tanks' ends and between oxygen
        // (below) and methane, the hot-staging ring's deck (taken out below), the payload bay's decks
        Pv(0, 1, 0, "hull_frame"); var fe = v.Entity(0, 1, 0); var beh = (HullFrameBehavior)BEH[Id("hull_frame")];
        fe.SetNum("diameter", 9); fe.SetNum("length", SsLength); fe.SetNum("nose", 3); fe.SetNum("open_top", 2); fe.SetNum("thick", thick ? 1 : 0);
        int boosterSplit = HullFrameBehavior.BestSplit(SsBoosterTop), shipSplit = SsShipBottom + HullFrameBehavior.BestSplit(SsShipTop - SsShipBottom);
        var marks = new List<(int lv, int mk)> { (boosterSplit, 2), (SsBoosterTop, 2), (SsBoosterTop + 1, 1), (SsShipBottom, 2), (shipSplit, 2), (SsShipTop, 2) };
        foreach (int d in SsDecks) marks.Add((d, 1));
        foreach (var (lv, mk) in marks) { fe.SetNum("level", lv); beh.UiSet(fe, "mark", mk); }
        // in the payload bay, before the hull goes up (the frame leaves a cell taken as it is): the pod and the crew space's valve on its lowest
        // deck, 12 chests there and 12 on the deck above, round the ladder
        int bay = SsY0 + SsDecks[0], bay2 = SsY0 + SsDecks[1];
        Pv(StarshipPod.x, StarshipPod.y, StarshipPod.z, "command_pod"); Pv(-2, bay, 0, "valve");
        var cargoAt = new List<(int x, int y, int z)>();
        foreach (int y in new[] { bay, bay2 })
            foreach (var (x, z) in new[] { (3, 1), (3, -1), (-3, 1), (-3, -1), (1, 3), (-1, 3), (1, -3), (-1, -3), (2, 2), (-2, 2), (2, -2), (-2, -2) })
            { Pv(x, y, z, "chest"); cargoAt.Add((x, y, z)); }
        Vessels.Add(v);
        beh.UiSet(fe, "build", 1); for (int i = 0; i < 4000 && fe.Num("build") > .5; i++) beh.OnTick(fe, .1);
        var pl = HullFrameBehavior.PlanOf(fe); if (pl.Why != null) { report = "the hull frame: " + pl.Why; return null; }

        // the hot-staging ring: the booster's top port becomes a decoupler (north up: it cuts the hull between the two layers); the ship's
        // engines, pipes and reaction wheels in the layer above in place of the deck and ladder the frame put there
        int ring = SsY0 + SsBoosterTop, shipEng = ring + 1;
        v.Set(0, ring, 0, 0); Pv(0, ring, 0, "decoupler", "up");
        foreach (var c in v.Cells().Where(q => q.y == shipEng && !v.InRing(q.x)).ToList()) v.Set(c.x, c.y, c.z, 0);
        foreach (var (x, z) in new[] { (0, 0), (1, 0), (-1, 0), (0, 1), (0, -1) }) Pv(x, shipEng, z, "liquid_pipe");
        foreach (var (x, z) in new[] { (2, 0), (-1, 1), (-1, -1) }) Pv(x, shipEng, z, "methane_engine", "down"); // (each three's push on the axis)
        foreach (var (x, z) in new[] { (-2, 0), (1, 1), (1, -1) }) Pv(x, shipEng, z, "methane_vacuum_engine", "down");
        foreach (var (x, z) in new[] { (0, 2), (0, -2), (2, 1), (2, -1), (-2, 1), (-2, -1), (1, 2), (-1, 2), (1, -2), (-1, -2), (2, 2), (-2, 2), (2, -2), (-2, -2),
                                       (3, 0), (-3, 0), (0, 3), (0, -3), (3, 1), (3, -1), (-3, 1), (-3, -1), (1, 3), (-1, 3), (1, -3), (-1, -3) })
            Pv(x, shipEng, z, "reaction_wheel");
        // methane thrusters outside the skin: four sides round its methane tank and four round its oxygen tank, so that both rings lie about as far from its middle; five a side on the end of a fuel line from the pipe up the axis (put in with the couplings, below)
        // the couplings (VESSELS.md section 28): a Pipe Feedthrough in the top bulkhead beside the axis, on a pipe up the axis from the methane
        // tank's port (the line runs on down through it to the oxygen tank's); on it in the bay a Propellant Pump (front up: unloading) with a
        // bank of batteries, a fuel line from its front up to the docking hatch; four 200 bar oxygen bottles on a manifold, a Gas Compressor (front up)
        // with batteries, a gas line up to the hatch. Docked, both lines go on through the two hatches.
        string couplings = StarshipCouplings(v, shipSplit, bay, Pv);
        if (couplings.StartsWith("NO ")) { report = "the couplings: " + couplings; return null; }
        foreach (int y in new[] { SsY0 + SsShipTop - 4, SsY0 + SsShipBottom + 2 }) foreach (var (dx, dz, outF, side1, side2) in new[] { (1, 0, "east", "south", "north"), (-1, 0, "west", "south", "north"), (0, 1, "south", "east", "west"), (0, -1, "north", "east", "west") })
            {
                if (v.Get(0, y, 0) is var ax0 && !VesselPhysics.IsFuelLine(ax0)) { report = $"no fuel line up the axis at {y} ({DEFS[ax0]?.Name})"; return null; }
                for (int i = 1; i <= 5; i++) { if (v.Get(dx * i, y, dz * i) is var was && was != 0 && !VesselPhysics.IsFuelLine(was)) { report = $"no room for a thruster's fuel line at {dx * i} {y} {dz * i} ({DEFS[was]?.Name})"; return null; } Pv(dx * i, y, dz * i, "liquid_pipe"); }
                // (the skin is a band of its own: the line goes through it by a feedthrough in place of the one plate between its two ends)
                var (sx, sy, sz) = v.Next(dx * 4, y, dz * 4, Vessel.FaceOf(new V3(dx, 0, dz))); if (!v.InRing(sx)) { report = $"no skin at {dx * 4} {y} {dz * 4}"; return null; } Pv(sx, sy, sz, "pipe_feedthrough");
                Pv(dx * 6, y, dz * 6, "methane_thruster", outF); Pv(dx * 5, y + 1, dz * 5, "methane_thruster", "up"); Pv(dx * 5, y - 1, dz * 5, "methane_thruster", "down"); Pv(dx * 5 + Math.Abs(dz), y, dz * 5 + Math.Abs(dx), "methane_thruster", side1); Pv(dx * 5 - Math.Abs(dz), y, dz * 5 - Math.Abs(dx), "methane_thruster", side2);
            }
        // four Landing Legs on the ship's bottom edge 5 m out, folded, facing down (they come out 3 m below its engines for the landing burn;
        // folded they stay above the hot-staging cut), each held by a block trimmed to the skin beside it
        foreach (var (x, z) in new[] { (5, 0), (-5, 0), (0, 5), (0, -5) })
        {
            int y = shipEng; if (v.Get(x, y, z) != 0 || v.Get(x - Math.Sign(x), y, z - Math.Sign(z)) != 0) { report = $"no room for a landing leg at {x} {y} {z}"; return null; }
            Pv(x - Math.Sign(x), y, z - Math.Sign(z), "tank_wall"); Pv(x, y, z, "landing_leg", "down");
        }
        // four Ceiling Lights on each of the bay's decks, under the deck above
        foreach (int d in SsDecks) foreach (var (x, z) in new[] { (2, 1), (-2, -1), (1, -2), (-1, 2) })
                for (int y = SsY0 + d + 4; y > SsY0 + d + 1; y--) if (v.Get(x, y, z) == 0 && v.Get(x, y + 1, z) != 0 && v.Get(x, y - 1, z) == 0 && !v.CutBySkin(x, y, z)) { Pv(x, y, z, "ceiling_light"); break; }
        // air in the payload bay at sea level; the tanks loaded at their ports: oxygen and methane at 3.6 to 1 (the engines' mix)
        GasRooms.Form(v.At(-2, bay, 0))?.SetAir(Regulator.Bar);
        var tp = BEH[Id("tank_port")];
        var ports = v.Cells().Where(q => BEH[q.id] is TankPortBehavior).Select(q => (q.x, q.y, q.z)).OrderBy(q => q.y).ToList();
        string loads = "";
        foreach (var (x, y, z) in ports)
        {
            var e = v.Entity(x, y, z); int prop = (int)(e?.Num("prop") ?? -1); bool booster = y < ring;
            if (prop is not (1 or 2)) continue;
            double want = (booster ? boosterProp : shipProp) * (prop == 1 ? 3.6 / 4.6 : 1 / 4.6);
            GasRooms.Form(v.At(x, y, z)); tp.UiSet(e, "fill", 1);
            var room = TankPortBehavior.Tank(v.At(x, y, z)); double full = TankPortBehavior.Kg(room);
            if (StarshipTanker && !booster) want = full; // (a tanker: the ship's to the brim)
            if (room == null || full < want - 1) { report = $"the {(booster ? "booster's" : "ship's")} {(prop == 1 ? "oxygen" : "methane")} tank holds {Mass.Text(full)}, not {Mass.Text(want)}"; return null; }
            room.Water *= want / full;
            loads += $"{(booster ? "booster" : "ship")} {(prop == 1 ? "LOX" : "CH4")} {Mass.Text(TankPortBehavior.Kg(room))} of {Mass.Text(full)}; ";
        }
        TankPortBehavior.Lumps(v, ports); v.RefreshContents();
        // the cargo: steel ingots in the chests up to the liftoff mass (the seated pilot counts)
        double cargo = 0;
        if (liftoff > 0)
        {
            double need = liftoff - v.Mass - 80; int ingot = GameAssets.ItemReg.Id("steel_ingot"); double kg = Mass.OfItem(ingot);
            int total = (int)Math.Floor(need / kg), each = total / cargoAt.Count, extra = total - each * cargoAt.Count;
            for (int i = 0; i < cargoAt.Count; i++)
            {
                var (x, y, z) = cargoAt[i]; var inv = v.Entity(x, y, z)?.Inv("slots"); if (inv == null) continue;
                int n = each + (i < extra ? 1 : 0);
                for (int s = 0; s < inv.Length && n > 0; s++) { int k = Math.Min(64, n); inv[s] = new ItemStack(ingot, k); n -= k; }
                if (n > 0) { report = "the cargo doesn't fit in the chests"; return null; }
            }
            v.RefreshContents(); cargo = total * kg;
        }
        v.RefreshContents(); VesselPhysics.Burn(v, VesselPhysics.Get(v), v.ToWorld(v.CoM), 0, 0); v.Asleep = true; v.Vel = new V3(); v.AngVel = new V3();
        var inf = VesselPhysics.Get(v);
        double thrust = inf.Engines.Where(q => !q.D.Rcs && q.Y < ring).Sum(q => q.D.Thrust(1.01325));
        report = $"{v.Count} blocks, {v.MaxY - v.MinY + 1} m tall; {couplings}; {loads}cargo {Mass.Text(cargo)} in {cargoAt.Count} chests; " +
                 $"booster {inf.Engines.Count(q => !q.D.Rcs && q.Y < ring)} engines, thrust to weight {thrust / ((v.Mass + 80) * 9.81):0.00}; ship {inf.Engines.Count(q => !q.D.Rcs && q.Y > ring)} engines, " +
                 $"{inf.Engines.Count(q => q.D.Rcs)} RCS thrusters, wheels {inf.WheelTorque / 1000:0} kN m";
        return v;
    }

    /// <summary>The ship's couplings (see BuildStarship): returns a line for the report, or "NO ..." and why.</summary>
    static string StarshipCouplings(Vessel v, int shipSplit, int bay, Action<int, int, int, string, string> pv)
    {
        int plate = Plate(), plateT = HullFrameBehavior.Thicker(plate), hatch3 = Id("docking_hatch_3");
        var hatchCells = v.Cells().Where(q => q.id == hatch3).ToList(); if (hatchCells.Count == 0) return "NO docking hatch on the nose";
        int hy = hatchCells.Max(q => q.y), top = SsY0 + SsShipTop, put = 0;
        bool Free(int x, int y, int z) => v.Get(x, y, z) == 0 || v.Get(x, y, z) == plate || v.Get(x, y, z) == plateT;
        string bad = null;
        void Pv(int x, int y, int z, string n, string facing = null) { if (!Free(x, y, z)) { bad ??= $"NO room for a {n} at {x} {y} {z} ({DEFS[v.Get(x, y, z)]?.Name})"; return; } pv(x, y, z, n, facing); put++; }
        // the fuel line: up the axis through the methane tank from its port, across under the bulkhead, the feedthrough in it, the pump on it
        for (int y = SsY0 + shipSplit + 1; y < top; y++) Pv(0, y, 0, "liquid_pipe");
        Pv(1, top - 1, 0, "liquid_pipe"); Pv(1, top, 0, "pipe_feedthrough");
        Pv(1, bay, 0, "propellant_pump", "up"); foreach (var (x, z) in new[] { (1, 1), (0, 1), (2, 1), (1, 2) }) Pv(x, bay, z, "battery"); // (8,000 E: 12 E/s for 2 t/s, about 1,200 t)
        for (int y = bay + 1; y < hy; y++) Pv(1, y, 0, "liquid_pipe");
        // the gas: a manifold of two pipes on the bay's floor, four bottles round it, the compressor over its end, a line up to the hatch
        Pv(0, bay, -1, "gas_pipe"); Pv(0, bay, -2, "gas_pipe");
        foreach (var (x, z) in new[] { (1, -1), (-1, -1), (1, -2), (-1, -2) }) Pv(x, bay, z, "high_pressure_tank");
        Pv(0, bay + 1, -1, "gas_compressor", "up"); foreach (var (x, z) in new[] { (0, -2), (1, -1), (-1, -1), (1, -2), (-1, -2) }) Pv(x, bay + 1, z, "battery"); // (10,000 E: about a tonne of gas squeezed into 200 bar bottles)
        for (int y = bay + 2; y < hy; y++) Pv(0, y, -1, "gas_pipe");
        if (bad != null) return bad;
        double mol = 0;
        foreach (var (x, z) in new[] { (1, -1), (-1, -1), (1, -2), (-1, -2) })
        {
            var t = new TankStore(v.Entity(x, bay, z) ?? BlockStates.EntityOrNew(v.At(x, bay, z), v.Get(x, bay, z))); t.Set(Gas.Oxygen, t.MolAt(190), Gas.CompOf(Gas.Oxygen)); mol += t.Mol;
        }
        foreach (var (x, y, z) in new[] { (1, bay, 1), (0, bay, 1), (2, bay, 1), (1, bay, 2), (0, bay + 1, -2), (1, bay + 1, -1), (-1, bay + 1, -1), (1, bay + 1, -2), (-1, bay + 1, -2) }) v.Entity(x, y, z)?.SetNum("energy", BatteryBehavior.Capacity);
        var comp = v.Entity(0, bay + 1, -1); if (comp != null) { CompressorBehavior.Target(comp); comp.SetNum("target", 190); comp.SetNum("on", 0); }
        return $"couplings: {put} blocks, a Propellant Pump, {mol * .032 / 1000:0.00} t of oxygen gas in 4 bottles at 190 bar and a compressor, both lines to the hatch";
    }

    /// <summary>
    /// --starshipclimb [--demosecs S]: the Starship's climb tried quickly (no window, nothing saved): the launch pad as in the Earth launch
    /// world, a small target (a command pod) in the big station's orbit over it instead of the station, the launch autopilot flown from G
    /// until the rendezvous starts (or S seconds): what the climb leaves in the tanks and where the target is at the apoapsis. The loads from
    /// CP_SSBOOST and CP_SSSHIP (kg), the kick from CP_KICK (height, angle[, insertion height]).
    /// </summary>
    public static int RunStarshipClimb(double secs)
    {
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        double h = 50000; while (h < 1e6 && Atmosphere.Outside(R + h).Bar > 1e-9) h += 5000; h += 20000;
        V3 up0 = M.Nrm(new V3(C.x, C.y, C.z)), side = M.Nrm(M.Cross(up0, Math.Abs(up0.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        bool site = false; for (int t = 0; t < 300 && !site; t++) site = LaunchSite(M.Rot(up0, side, t * .002));
        if (!site) { Console.WriteLine("STARSHIPCLIMB no dry flat place"); return 1; }
        Vessels.Clear(); GasRooms.Reset(); P.on = false;
        for (int x = -8; x <= 8; x++) for (int z = -8; z <= 8; z++) { Cell(x, -1, z, Id("stone")); for (int y = 1; y <= 140; y++) Cell(x, y, z, 0); Cell(x, 0, z, Id("launch_pad")); }
        StarshipBoosterProp = EnvNum("CP_SSBOOST", StarshipBoosterProp); StarshipShipProp = EnvNum("CP_SSSHIP", StarshipShipProp); StarshipTanker = EnvNum("CP_SSTANKER", 0) > .5;
        var rocket = BuildStarship(StarshipBoosterProp, StarshipShipProp, out string rep); StarshipTanker = false;
        if (rocket == null) { Console.WriteLine("STARSHIPCLIMB " + rep); return 1; }
        Console.WriteLine("STARSHIPCLIMB " + rep);
        // the target in the pad's orbit plane, where the launch window opens 30 s from now
        V3 padUp = M.Nrm(At(0, 0, 0).Center), nrm = M.Nrm(M.Cross(padUp, Math.Abs(padUp.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        double r2 = R + h, n2 = Math.Sqrt(PlanetBody.Mu / (r2 * r2 * r2));
        V3 stUp = M.Rot(padUp, nrm, LaunchAutopilot.GuidedLead(r2) - n2 * 30), fwd = M.Nrm(M.Cross(nrm, stUp));
        var tg = new Vessel { Name = "Target", Asleep = false, Sas = true }; tg.Ex = fwd; tg.Ey = stUp; tg.Ez = M.Cross(fwd, stUp); tg.Pos = stUp * r2;
        tg.Set(0, 0, 0, Id("command_pod"), 0, new BlockEntity(default, Id("command_pod"), DEFS[Id("command_pod")].State)); Vessels.Add(tg);
        tg.Vel = Turning.Against(tg.ToWorld(tg.CoM), fwd * Math.Sqrt(PlanetBody.Mu / tg.ToWorld(tg.CoM).Len));
        if (Environment.GetEnvironmentVariable("CP_CLIMBMODEL") != null)
        {   // the numbers a model of the climb needs: each stage's thrust by outside pressure, mass flow, drag area, masses; the air by height
            void Stage(Vessel v, string name)
            {
                var inf = VesselPhysics.Get(v); int seg = inf.Engines.Where(e => !e.D.Rcs).OrderBy(e => inf.SegMinY[e.Seg]).First().Seg; var es = inf.Engines.Where(e => !e.D.Rcs && e.Seg == seg).ToList();
                TankPortBehavior.Lumps(v, inf.FuelPorts.Select(p => (p.x, p.y, p.z)));
                Console.WriteLine($"MODEL {name} mass {v.Mass:0} prop {v.LumpMass:0} cda {string.Join(",", inf.CdA.Select(c => c.ToString("0.0")))} flow {es.Sum(e => e.D.MassFlow):0.0} thrust {string.Join(",", new[] { 0, .25, .5, .75, 1.01325 }.Select(b => es.Sum(e => e.D.Thrust(b)).ToString("0")))} wheels {inf.WheelTorque:0}");
            }
            Stage(rocket, "whole"); var vb = VesselSplit.Split(rocket, VesselPhysics.Get(rocket).Decouplers.ToList()); foreach (var q in vb) Stage(q, q.Name.Replace(" ", "_"));
            for (int km = 0; km <= 80; km++) { var o = Atmosphere.Outside(R + km * 1000); Console.WriteLine($"MODEL air {km} {o.Density:0.000000} {o.Bar:0.000000} {PlanetBody.Gravity(R + km * 1000):0.0000}"); }
            Console.WriteLine($"MODEL target {h:0} mu {PlanetBody.Mu:0.000e0} airtop {LaunchAutopilot.AirTop:0}"); return 0;
        }
        if (!LaunchAutopilot.Start(rocket, tg)) { Console.WriteLine("STARSHIPCLIMB no pod"); return 1; }
        int logged = 0; double tt = 0, log = 0; if (secs <= 0) secs = 3000;
        while (tt < secs && LaunchAutopilot.Phase < LaunchAutopilot.Rendezvous && LaunchAutopilot.V != null)
        {
            VesselPhysics.Tick(1); tt += 1;
            for (; logged < LaunchAutopilot.Log.Count; logged++) Console.WriteLine($"STARSHIPCLIMB {LaunchAutopilot.Log[logged]}");
            if (tt >= log && LaunchAutopilot.Phase <= LaunchAutopilot.Ascent) { log += 10; var lv = LaunchAutopilot.V ?? rocket; Console.WriteLine($"STARSHIPCLIMB {tt,6:0} s  {LaunchAutopilot.State}  tilt {Math.Acos(Math.Clamp(M.Dot(lv.Ey, M.Nrm(lv.ToWorld(lv.CoM))), -1, 1)) * 180 / Math.PI:0.0} thr {lv.Throttle:0.00}"); }
        }
        for (; logged < LaunchAutopilot.Log.Count; logged++) Console.WriteLine($"STARSHIPCLIMB {LaunchAutopilot.Log[logged]}");
        bool ok = LaunchAutopilot.Phase == LaunchAutopilot.Rendezvous;
        foreach (var o in Vessels.All.Where(o => o != tg)) { TankPortBehavior.Lumps(o, VesselPhysics.Get(o).FuelPorts.Select(p => (p.x, p.y, p.z))); Console.WriteLine($"STARSHIPCLIMB {o.Name}: {Mass.Text(o.Mass)}, of it propellant {Mass.Text(o.LumpMass)}"); }
        Console.WriteLine($"STARSHIPCLIMB {(ok ? "IN THE TRANSFER ORBIT" : "FAILED: " + LaunchAutopilot.State)} after {tt:0} s");
        return ok ? 0 : 1;
    }
}
