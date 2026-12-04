namespace CubePlanet;

/// <summary>
/// --demostation NAME (VESSELS.md section 14 step 5): a saved radius-300,000 world with a space station in a circular orbit above the air
/// and the player floating inside it. One vessel of about 4,500 blocks, built like the ISS:
/// <list type="bullet">
/// <item>Five modules in a row along its z axis, each 7 x 7 (5 x 5 inside), joined by open 3 x 3 hatches into one pressurised room of
/// about 2,400 m^3: the lab (z -20..-1: furnace, charger, chests, reaction wheels, the docking port on its end cap), the habitat (1..19:
/// beds, the command pod, windows), life support (21..39: the battery bank, the main water tank, the air regulator), farm A (41..59) and
/// farm B (61..80): 4-wide beds of wheat, carrots, potatoes and beetroots, sprinklers on the water main, grow lights.</item>
/// <item>Air: the life-support valve is REGULATED (1.013 bar, 0.21 oxygen) from 9 oxygen and 18 nitrogen bottles (200 bar) on a dual gas
/// pipe outside; it also condenses the water the crops give off back into the main tank.</item>
/// <item>Water: the main tank (102 m^3: 700 units of 125 l under 1 bar of air, squeezed to about 7 bar) on the water main, a liquid pipe along the floor corner of every module to the
/// farms' sprinklers.</item>
/// <item>Power: a 120 m truss across the life-support module carries 4 wings of 6 large solar panels (tracking the sun; 864 E/s in full
/// sun) on gold booms and a diamond main; a battery in the hull passes it to the bank of 20 batteries inside; a copper cable along the
/// ceiling feeds the lamps, grow lights and sprinklers.</item>
/// </list>
/// After saving it runs the station without a window for a while (not saved) and reports how its systems keep up.
/// </summary>
public static partial class DemoWorld
{
    /// <summary>Builds the station (not yet listed; the caller places it and adds it) and where its solar panels go (each one's corner:
    /// placed once it is listed, as a player would).</summary>
    public static (Vessel v, List<(int x, int y, int z)> panels) BuildStation()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        var v = new Vessel { Name = "Station", Asleep = false, Sas = true };
        uint Facing(int id, string f) { var ff = DEFS[id].State.Find("facing"); int i = ff == null || f == null ? -1 : Array.IndexOf(ff.Values, f); return i < 0 ? 0 : ff.With(0, i); }
        void Put(int x, int y, int z, string n, string facing = null, uint extra = 0)
        {
            int id = Id(n); var d = DEFS[id];
            v.Set(x, y, z, id, (int)(Facing(id, facing) | extra), d.State.Entity.Count > 0 ? new BlockEntity(default, id, d.State) : null);
        }
        const int Z0 = -21, Z1 = 81; // end caps
        // ---- the hull (tank walls, 20 bar), end caps, bulkheads with open hatches (the same room on both sides: what is in them may leak)
        for (int z = Z0; z <= Z1; z++)
            for (int x = -3; x <= 3; x++) for (int y = -3; y <= 3; y++)
                {
                    bool hull = Math.Max(Math.Abs(x), Math.Abs(y)) == 3, cap = z == Z0 || z == Z1, bulk = z is 0 or 20 or 40 or 60 && !(Math.Abs(x) <= 1 && Math.Abs(y) <= 1);
                    if (hull || cap || bulk) Put(x, y, z, "tank_wall");
                }
        // windows: the habitat's cupola (floor) and side windows, the lab's side windows
        for (int x = -1; x <= 1; x++) for (int z = 8; z <= 12; z++) Put(x, -3, z, "tank_window");
        foreach (int z in new[] { 4, 8, 12, 16, -16, -10, -4 }) { Put(-3, 0, z, "tank_window"); Put(3, 0, z, "tank_window"); Put(-3, 1, z, "tank_window"); Put(3, 1, z, "tank_window"); }
        Put(0, 0, Z0 - 1, "docking_port", "north");

        // ---- power inside: the copper main along the ceiling corner (through the bulkheads), lamps beside it, the battery bank
        for (int z = Z0 + 1; z < Z1; z++) Put(2, 2, z, "copper_cable");
        for (int x = -2; x <= 2; x++) for (int z = 26; z <= 29; z++) Put(x, 2, z, "battery");
        Put(0, 3, 29, "battery"); // in the hull: passes the solar power in (airtight)
        foreach (int z in new[] { -18, -12, -6, 3, 9, 15, 23, 33, 37 }) Put(1, 2, z, "electric_lamp");
        foreach (int z in new[] { 42, 46, 50, 54, 58, 62, 66, 70, 74, 78 }) Put(1, 2, z, "grow_light");

        // ---- water: the main along the floor corner (2, -2) from the regulator to the end of farm B; the main tank in life support
        for (int z = 26; z < Z1; z++) Put(2, -2, z, "liquid_pipe");
        for (int x = -2; x <= 1; x++) for (int y = -2; y <= 0; y++) for (int z = 21; z <= 39; z++)
                    if (x == 1 || y == 0 || z == 21 || z == 39) Put(x, y, z, "tank_wall"); // inside: x -2..0, y -2..-1, z 22..38 (102 m3)
        Put(1, -2, 30, "valve"); // the tank's valve, on the main

        // ---- air: the regulator valve in the hull at the start of the water main, a dual gas pipe outside with the bottles on it
        Put(3, -2, 26, "valve");
        for (int z = 22; z <= 30; z++) { Put(4, -2, z, "dual_gas_pipe"); Put(5, -2, z, "high_pressure_tank"); Put(4, -1, z, "high_pressure_tank"); Put(4, -3, z, "high_pressure_tank"); }

        // ---- the farms: farmland x -2..1 on the floor, crops on it, sprinklers on the main (facing up), between the bulkheads
        string[] crops = { "wheat", "carrots", "potatoes", "beetroots" }; var rng = new Random(7);
        foreach (var (z0, z1) in new[] { (41, 59), (61, 80) })
            for (int z = z0; z <= z1; z++)
            {
                for (int x = -2; x <= 1; x++)
                {
                    Put(x, -2, z, "farmland", null, (uint)Farming.Moisture(Id("farmland")).With(0, 6 - Farming.Moisture(Id("farmland")).Min));
                    int cid = Id(crops[(x + 2) % 4]); var age = DEFS[cid].State.Find("age");
                    Put(x, -1, z, crops[(x + 2) % 4], null, age.With(0, rng.Next(0, age.Count - 1)));
                }
                if ((z - z0) % 4 == 1) { Put(2, -1, z, "sprinkler", "up"); Put(2, 0, z, "copper_cable"); Put(2, 1, z, "copper_cable"); } // fed from the ceiling main
            }

        // ---- the habitat: the command pod, beds, chests, a charger
        Put(-2, -2, 2, "command_pod");
        Put(2, -2, 18, "chest"); Put(1, -2, 18, "chest"); Put(2, -1, 3, "charger");
        // ---- the lab: an electric furnace, a charger, chests, reaction wheels (attitude control)
        Put(-2, -2, -18, "electric_furnace"); Put(-1, -2, -18, "charger"); Put(2, -2, -18, "chest"); Put(2, -2, -17, "chest");
        foreach (var (x, y) in new[] { (-2, 2), (-2, -2), (2, -2) }) foreach (int z in new[] { -8, -2 }) Put(x, y, z, "reaction_wheel");
        for (int z = -18; z <= -2; z++) if (v.Get(2, 1, z) == 0) Put(2, 1, z, "copper_cable"); // the lab's machines on the main
        Put(-2, -1, -18, "copper_cable"); Put(-2, 0, -18, "copper_cable"); Put(-2, 1, -18, "copper_cable"); Put(-2, 2, -18, "copper_cable"); Put(-1, 2, -18, "copper_cable"); Put(0, 2, -18, "copper_cable"); Put(1, 2, -18, "copper_cable");

        // ---- the truss: 3 x 3 aluminium frame along x at y 5..7, z 28..30, a diamond main through its middle down to the hull battery;
        //      4 wings of 6 large solar panels on gold booms along z
        for (int x = -60; x <= 60; x++)
        {
            foreach (var (y, z) in new[] { (5, 28), (5, 30), (7, 28), (7, 30) }) Put(x, y, z, "aluminium_rod", "east");
            if (x % 6 == 0) foreach (var (y, z) in new[] { (5, 29), (6, 28), (6, 30), (7, 29) }) Put(x, y, z, "aluminium_rod", y == 6 ? "up" : "north");
            Put(x, 6, 29, "diamond_cable");
        }
        Put(0, 4, 29, "diamond_cable"); Put(0, 5, 29, "diamond_cable");
        var panels = new List<(int x, int y, int z)>();
        foreach (int sx in new[] { -1, 1 })
            foreach (int sz in new[] { -1, 1 })
            {
                int bx = sx * 51, zb = sz > 0 ? 30 : 28;
                for (int k = 0; k <= 20; k++) Put(bx, 6, zb + sz * k, "gold_cable");
                foreach (int col in new[] { -3, 1 }) foreach (int row in new[] { 2, 8, 14 })
                        panels.Add((bx + col, 6, sz > 0 ? zb + row : zb - row - 2)); // each panel's corner: x .. x+2, z .. z+2
            }
        return (v, panels);
    }

    public static int RunStation(string name, double secs)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOSTATION a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        double h = 50000; while (h < 1e6 && Atmosphere.Outside(R + h).Bar > 1e-9) h += 5000; h += 20000; // above the air, as --demoorbit
        V3 up = M.Nrm(new V3(C.x, C.y, C.z)), along = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        double gm = PlanetBody.Gravity(R + h) * (R + h) * (R + h);
        Vessels.Clear(); GasRooms.Reset();
        var (v, panels) = BuildStation();
        v.Ey = up; v.Ez = along; v.Ex = M.Cross(v.Ey, v.Ez); // floor toward the planet, modules along the orbit
        v.Pos = up * (R + h);
        Vessels.Add(v);
        int big = GameAssets.BlockReg.Id("solar_panel_large"); bool onWas = P.on; P.on = false; int placed = 0;
        foreach (var (x, y, z) in panels) if (VesselEditing.Place(v, x, y, z, big, -v.Ey, out _)) placed++;
        // beds (two cells each: the foot by the aisle, the head against the hull), placed as a player would
        int bed = GameAssets.BlockReg.Id("red_bed"), beds = 0;
        foreach (int z in new[] { 5, 7, 14, 16 })
            foreach (var look in new[] { -v.Ex, v.Ex, v.Ez, -v.Ez })
            {
                if (!VesselEditing.Place(v, -1, -2, z, bed, look, out _)) continue;
                if (v.Get(-2, -2, z) == bed) { beds++; break; }
                foreach (var (cx, cy, cz) in VesselEditing.Parts(v, -1, -2, z)) v.Set(cx, cy, cz, 0); // the wrong way round: again
            }
        P.on = onWas;
        foreach (var e in v.Ents.Values)
        {
            var beh = BEH[e.BlockId];
            if (beh is SolarPanelBehavior || DEFS[e.BlockId].IdName is "electric_lamp" or "grow_light") e.SetNum("mode", 1); // panels track the sun, lamps on
        }
        // the air: the whole station first (the water tank's valve then finds only its tank), sea-level air, regulated
        var room = GasRooms.Form(v.At(3, -2, 26)); var tank = GasRooms.Form(v.At(1, -2, 30));
        if (room == null || tank == null) { Console.WriteLine($"DEMOSTATION the station's rooms did not form (station {room != null}, tank {tank != null})"); return 1; }
        room.SetAir(Regulator.Bar); room.Regulate = true;
        tank.PutLiquid(700); tank.SetAir(1);
        foreach (var e in v.Ents.Values)
            if (DEFS[e.BlockId].IdName == "high_pressure_tank")
            {
                bool ox = e.Pos.X == 5; var s = new TankStore(e); s.Set(ox ? Gas.Oxygen : Gas.Nitrogen, s.MolAt(150));
            }
        // circular orbit at the centre of mass
        V3 c = v.ToWorld(v.CoM); double r = c.Len; v.Vel = M.Nrm(along - c / r * M.Dot(along, c / r)) * Math.Sqrt(gm / r);
        // the player floats in the habitat, looking along the station
        P.on = true; P.fly = false; P.space = false; P.p = v.ToWorld(.5, -2, 10.5); C.f = v.Ez; C.u = v.Ey; C.orbit = false;
        Riding.Board(v, Vessels.PointVel(v, P.p)); Camera.CamUpdate(0);
        int crops = v.Cells().Count(q => BEH[q.id] is CropBehavior);
        string report = $"DEMOSTATION radius {R:0} m, orbit {h / 1000:0} km up, {v.Vel.Len:0} m/s, {2 * Math.PI * r / v.Vel.Len / 60:0.0} min a lap; Station {v.Count} blocks, {Mass.Text(v.Mass)}, " +
                        $"{v.MaxX - v.MinX + 1} x {v.MaxY - v.MinY + 1} x {v.MaxZ - v.MinZ + 1} m; {placed} of {panels.Count} solar panels; {beds} beds; {crops} crops; room {room.Free:0} m3 at {room.Bar:0.000} bar; " +
                        $"water tank {tank.Water:0} units at {tank.Bar:0.0} bar";
        WorldSave.SaveTo(folder, name);
        Console.WriteLine(report); Console.WriteLine($"DEMOSTATION saved '{name}' in {folder}");

        // a run without a window (not saved): do the systems keep up?
        var bats = v.Ents.Values.Where(e => BEH[e.BlockId] is BatteryBehavior).ToList();
        double E() => bats.Sum(b => b.Num("energy"));
        int Stages() => v.Cells().Where(q => BEH[q.id] is CropBehavior).Sum(q => CropBehavior.AgeOf(q.id, q.state));
        double e0 = E(), w0 = tank.Water; int s0 = Stages(); double h0 = (v.ToWorld(v.CoM).Len - R) / 1000;
        var reg = BlockStates.Entity(v.At(3, -2, 26));
        for (double t = 0, log = 0; t < secs; t += .1)
        {
            VesselPhysics.Tick(.1); Riding.Tick(.1, 0, 0, false, false, false); Breathing.Tick(.1); BlockActions.Tick(.1);
            if (t >= log)
            {
                log += 60; double sun = v.Ents.Values.Where(e => BEH[e.BlockId] is SolarPanelBehavior).Sum(e => e.Num("power"));
                Console.WriteLine($"DEMOSTATION {t,5:0} s  {(v.ToWorld(v.CoM).Len - R) / 1000:0.000} km  aboard {P.ride != null}  air {room.Bar:0.000} bar O2 {room.C.PartialBar(Substance.O2, room.Volume):0.0000} " +
                                  $"CO2 {room.C.PartialBar(Substance.CO2, room.Volume):0.00000}  solar {sun:0} E/s  batteries {E():0} E  crops +{Stages() - s0} stages  water {tank.Water:0.0} + vapour {room.Vapour:0.00}  " +
                                  $"sprinkled {v.Ents.Values.Where(e => BEH[e.BlockId] is SprinklerBehavior).Sum(e => e.Num("watered")):0}  {Regulator.Status(reg).Trim()}");
            }
        }
        Console.WriteLine($"DEMOSTATION after {secs:0} s: height {h0:0.000} -> {(v.ToWorld(v.CoM).Len - R) / 1000:0.000} km, air {room.Bar:0.000} bar ({(GasRooms.All.ContainsKey(room.Key) && !room.Leaking ? "holding" : "LOST")}), " +
                          $"batteries {e0:0} -> {E():0} E, crops +{Stages() - s0} stages, water {w0:0} -> {tank.Water:0.0} units (+{room.Vapour:0.00} vapour)");
        return 0;
    }
}
