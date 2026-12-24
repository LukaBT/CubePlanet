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
/// sun) on gold booms and a diamond main; a battery in the hull passes it to the bank of 20 batteries inside; a gold cable (256 E/s) along the
/// ceiling feeds the lamps, grow lights and sprinklers.</item>
/// </list>
/// <item>Hatches (section 16): an airlock on the lab's -x side (a 3 x 3 x 3 chamber outside the hull, a 2 x 2 Pressure Hatch into the lab,
/// another out to space, the Airlock Panel in the hull between them; behind it in the lab a gas pipe to 6 Gas Compressors, each filling a
/// 200 bar bottle of air above it (150 bar to start), 4 batteries beside them on the lab's power: cycling out the compressors pump the
/// chamber's air into the bottles, cycling in the bottles fill it again in about a second) and a 3 x 3 Docking Hatch in farm B's end cap
/// with the Ferry docked on it (a 3 x 3 x 3 cabin with its own air, a command pod, a reaction wheel and RCS: U in its seat undocks it,
/// Y docks it again).</item>
/// After saving it runs the station without a window for a while (not saved) and reports how its systems keep up.
/// </summary>
public static partial class DemoWorld
{
    /// <summary>Builds the station (not yet listed; the caller places it and adds it) and where its solar panels go (each one's corner:
    /// placed once it is listed, as a player would).</summary>
    /// <summary>The station's far end cap (farm B's end), where the docking hatch is.</summary>
    const int Z1Station = 81;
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
        const int Z0 = -21, Z1 = Z1Station; // end caps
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
        // ---- the airlock on the lab's -x side: a chamber x -6..-4, y -2..0, z -14..-12 inside walls outside the hull; the openings for
        //      its hatches (y -2..-1, z -14..-13) in the hull and its outer wall and the panel's place are left for placing (BuildHatches)
        for (int x = -7; x <= -3; x++) for (int y = -3; y <= 1; y++) for (int z = -15; z <= -11; z++)
                    if ((x is -7 or -3 || y is -3 or 1 || z is -15 or -11) && v.Get(x, y, z) == 0) Put(x, y, z, "tank_wall");
        foreach (int x in new[] { -3, -7 }) for (int y = -2; y <= -1; y++) for (int z = -14; z <= -13; z++) v.Set(x, y, z, 0);
        v.Set(-3, 0, -12, 0);
        // behind the panel in the lab (along the hull wall x = -2): a gas pipe at y 0 (z -15..-10), above it 6 Gas Compressors facing up
        // (their intake on the pipe), above each a 200 bar bottle; 4 batteries beside them, a gold cable from the last to the main
        for (int z = -15; z <= -10; z++) { Put(-2, 0, z, "gas_pipe"); Put(-2, 1, z, "gas_compressor", "up"); Put(-2, 2, z, "high_pressure_tank"); }
        foreach (var (x, z) in new[] { (-2, -16), (-2, -9), (-1, -14), (-1, -11) }) Put(x, 1, z, "battery");
        foreach (var (x, y) in new[] { (-2, 2), (-1, 2), (0, 2), (1, 2) }) Put(x, y, -9, "gold_cable");
        // ---- the docking hatch's opening in farm B's end cap
        for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) v.Set(x, y, Z1, 0);

        // ---- power inside: the gold main along the ceiling corner (through the bulkheads; copper's 64 E/s would starve the airlock's
        //      compressors), lamps beside it, the battery bank
        for (int z = Z0 + 1; z < Z1; z++) Put(2, 2, z, "gold_cable");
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

    /// <summary>The Ferry (not yet listed): a 5 x 5 x 5 hull of tank walls (a 3 x 3 x 3 cabin) with the opening for its docking hatch in its
    /// z = 0 wall, a valve, a command pod, a reaction wheel, hydrogen and oxygen tanks and 8 RCS thrusters.</summary>
    public static Vessel BuildFerry()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        var v = new Vessel { Name = "Ferry", Asleep = false, Sas = true };
        void Put(int x, int y, int z, string n, string facing = null)
        {
            int id = Id(n); var d = DEFS[id]; var ff = d.State.Find("facing"); int i = ff == null || facing == null ? -1 : Array.IndexOf(ff.Values, facing);
            v.Set(x, y, z, id, i < 0 ? 0 : (int)ff.With(0, i), d.State.Entity.Count > 0 ? new BlockEntity(default, id, d.State) : null);
        }
        for (int x = -2; x <= 2; x++) for (int y = -2; y <= 2; y++) for (int z = 0; z <= 4; z++)
                    if ((Math.Max(Math.Abs(x), Math.Abs(y)) == 2 || z is 0 or 4) && !(z == 0 && Math.Abs(x) <= 1 && Math.Abs(y) <= 1)) Put(x, y, z, "tank_wall");
        Put(2, 0, 2, "valve"); Put(-2, 0, 2, "tank_window"); Put(0, 0, 4, "tank_window");
        Put(-1, 0, 4, "liquid_hydrogen_tank"); Put(1, 0, 4, "liquid_oxygen_tank"); Put(0, 1, 4, "reaction_wheel");
        Put(0, -1, 3, "command_pod", "north");
        foreach (var (x, y, z, f) in new[] { (3, 0, 2, "east"), (-3, 0, 2, "west"), (0, 3, 2, "up"), (0, -3, 2, "down"), (0, 0, 5, "south"), (0, -1, 5, "south"), (3, -1, 0, "north"), (-3, -1, 0, "north") })
            Put(x, y, z, "rcs_thruster", f);
        // fuel lines (an engine burns only what reaches it): behind the hull the two tanks joined and the back thrusters fed; from there along
        // the outside to the side, top and bottom ones
        void Run(params (int x, int y, int z)[] pts)
        {
            for (int i = 0; i + 1 < pts.Length; i++)
            {
                var (a, b) = (pts[i], pts[i + 1]); int n = Math.Abs(b.x - a.x) + Math.Abs(b.y - a.y) + Math.Abs(b.z - a.z);
                for (int k = 0; k <= n; k++) { int x = a.x + Math.Sign(b.x - a.x) * k, y = a.y + Math.Sign(b.y - a.y) * k, z = a.z + Math.Sign(b.z - a.z) * k; if (v.Get(x, y, z) == 0) Put(x, y, z, "liquid_pipe"); }
            }
        }
        Run((-1, -1, 5), (-1, 0, 5), (-1, 1, 5), (1, 1, 5), (1, 0, 5));              // the tanks joined; the back thrusters (0, 0, 5) and (0, -1, 5)
        Run((1, 1, 5), (3, 1, 5), (3, 1, 0), (3, 0, 0));                            // east (3, 0, 2) and front-right (3, -1, 0)
        Run((-1, 1, 5), (-3, 1, 5), (-3, 1, 0), (-3, 0, 0));                        // west and front-left
        Run((0, 1, 5), (0, 3, 5), (0, 3, 3));                                       // up (0, 3, 2)
        Run((-1, -1, 5), (-1, -3, 5), (-1, -3, 2));                                 // down (0, -3, 2)
        return v;
    }
    /// <summary>Places an n x n hatch in the opening whose corner cells are given, as a player looking along look would (it grows from the
    /// placed cell along its own right and up: each corner is tried). True when all its cells are in.</summary>
    internal static bool PlaceHatch(Vessel v, string block, (int x, int y, int z)[] corners, V3 look)
    {
        int id = GameAssets.BlockReg.Id(block);
        foreach (var (x, y, z) in corners)
        {
            if (!VesselEditing.Place(v, x, y, z, id, look, out _)) continue;
            int n = DEFS[id].Parts.Length; if (VesselEditing.Parts(v, x, y, z).Count == n) return true;
            foreach (var (cx, cy, cz) in VesselEditing.Parts(v, x, y, z)) v.Set(cx, cy, cz, 0); // grew the wrong way: again
        }
        return false;
    }
    /// <summary>The station listed: its airlock's hatches and panel and its docking hatch placed as a player would; the Ferry built, listed,
    /// its docking hatch placed, and docked on the station's (returns the station with it, or null and why).</summary>
    public static Vessel BuildHatches(Vessel v, out string why)
    {
        why = null;
        bool ok = PlaceHatch(v, "pressure_hatch_2", new[] { (-3, -2, -14), (-3, -2, -13), (-3, -1, -14), (-3, -1, -13) }, -v.Ex) // from the lab, looking out
               && PlaceHatch(v, "pressure_hatch_2", new[] { (-7, -2, -14), (-7, -2, -13), (-7, -1, -14), (-7, -1, -13) }, -v.Ex) // from the chamber
               && VesselEditing.Place(v, -3, 0, -12, GameAssets.BlockReg.Id("airlock_panel"), v.Ex, out _) // from the chamber, looking at the hull
               && PlaceHatch(v, "docking_hatch_3", new[] { (-1, -1, 81), (1, -1, 81), (-1, 1, 81), (1, 1, 81) }, v.Ez); // from farm B, looking out
        if (!ok) { why = "the airlock's or the docking hatch's blocks did not go in"; return null; }
        var f = BuildFerry(); f.Ex = v.Ex; f.Ey = v.Ey; f.Ez = v.Ez; f.Pos = v.Pos; Vessels.Add(f);
        if (!PlaceHatch(f, "docking_hatch_3", new[] { (-1, -1, 0), (1, -1, 0), (-1, 1, 0), (1, 1, 0) }, -f.Ez)) { why = "the Ferry's docking hatch did not go in"; return null; }
        var pa = VesselDocking.Ports(v).FirstOrDefault(p => p.Size == 3); var pb = VesselDocking.Ports(f).FirstOrDefault(p => p.Size == 3);
        if (pa == null || pb == null) { why = "no 3 x 3 docking ports"; return null; }
        f.Pos += pa.Face - pb.Face; f.Vel = v.Vel; f.AngVel = v.AngVel;
        return VesselDocking.Dock(pa, pb, out why);
    }

    /// <summary>The station built, listed (with the Ferry docked) and set up (air, water, bottles, lamps, the airlock's compressors) in a
    /// circular orbit h m up over up, moving along along; null and why when something did not go in.</summary>
    public sealed class StationParts { public Vessel V; public GasRoom Room, Tank, Lock, Ferry; public int Placed, Panels, Beds; }
    public static StationParts MakeStation(V3 up, V3 along, double h, out string why, bool alone = true)
    {
        why = null;
        double gm = PlanetBody.Gravity(R + h) * (R + h) * (R + h);
        if (alone) { Vessels.Clear(); GasRooms.Reset(); }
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
        var joined = BuildHatches(v, out string hatchWhy);
        P.on = onWas;
        if (joined != v) { why = $"the hatches or the Ferry: {hatchWhy}"; return null; }
        foreach (var e in v.Ents.Values)
        {
            var beh = BEH[e.BlockId];
            if (beh is SolarPanelBehavior || DEFS[e.BlockId].IdName is "electric_lamp" or "grow_light") e.SetNum("mode", 1); // panels track the sun, lamps on
        }
        // the air: the whole station first (the water tank's valve then finds only its tank), sea-level air, regulated
        var room = GasRooms.Form(v.At(3, -2, 26)); var tank = GasRooms.Form(v.At(1, -2, 30));
        if (room == null || tank == null) { why = $"the station's rooms did not form (station {room != null}, tank {tank != null})"; return null; }
        room.SetAir(Regulator.Bar); room.Regulate = true;
        int valve = GameAssets.BlockReg.Id("valve");
        var lockRoom = GasRooms.Form(v.At(-3, 0, -12)); var ferryValve = v.Cells().FirstOrDefault(q => q.id == valve && q.z > Z1Station);
        var ferryRoom = ferryValve.id == valve ? GasRooms.Form(v.At(ferryValve.x, ferryValve.y, ferryValve.z)) : null;
        if (lockRoom == null || ferryRoom == null) { why = $"the airlock's or the Ferry's room did not form (airlock {lockRoom != null}, Ferry {ferryRoom != null})"; return null; }
        lockRoom.SetAir(Regulator.Bar); ferryRoom.SetAir(Regulator.Bar);
        tank.PutLiquid(700); tank.SetAir(1);
        foreach (var e in v.Ents.Values)
            if (DEFS[e.BlockId].IdName == "high_pressure_tank")
            {
                var s = new TankStore(e);
                if (e.Pos.X == -2) s.Set(3, s.MolAt(150), Gas.AirComp); // the airlock's bottles: air
                else s.Set(e.Pos.X == 5 ? Gas.Oxygen : Gas.Nitrogen, s.MolAt(150));
            }
            else if (BEH[e.BlockId] is CompressorBehavior) { e.SetNum("target", 200); e.SetNum("on", 1); } // the airlock's: up to 200 bar
            else if (BEH[e.BlockId] is BatteryBehavior && e.Pos.X < 0 && e.Pos.Y == 1 && e.Pos.Z < -8) e.SetNum("energy", 2000); // the airlock's: charged
        // circular orbit at the centre of mass
        V3 c = v.ToWorld(v.CoM); double r = c.Len; v.Vel = Turning.Against(c, M.Nrm(along - c / r * M.Dot(along, c / r)) * Math.Sqrt(gm / r)); v.AngVel = Turning.W * -1;
        return new StationParts { V = v, Room = room, Tank = tank, Lock = lockRoom, Ferry = ferryRoom, Placed = placed, Panels = panels.Count, Beds = beds };
    }

    public static int RunStation(string name, double secs)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOSTATION a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        double h = 50000; while (h < 1e6 && Atmosphere.Outside(R + h).Bar > 1e-9) h += 5000; h += 20000; // above the air, as --demoorbit
        V3 up = M.Nrm(new V3(C.x, C.y, C.z)), along = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        var sp = MakeStation(up, along, h, out string why);
        if (sp == null) { Console.WriteLine($"DEMOSTATION {why}"); return 1; }
        var (v, room, tank, lockRoom, ferryRoom, placed, beds) = (sp.V, sp.Room, sp.Tank, sp.Lock, sp.Ferry, sp.Placed, sp.Beds); var panels = new List<int>(new int[sp.Panels]);
        V3 c = v.ToWorld(v.CoM); double r = c.Len;
        // the player floats in the habitat, looking along the station
        P.on = true; P.fly = false; P.space = false; P.p = v.ToWorld(.5, -2, 10.5); C.f = v.Ez; C.u = v.Ey;
        Riding.Board(v, Vessels.PointVel(v, P.p)); Camera.CamUpdate(0);
        int crops = v.Cells().Count(q => BEH[q.id] is CropBehavior);
        string report = $"DEMOSTATION radius {R:0} m, orbit {h / 1000:0} km up, {v.Vel.Len:0} m/s, {2 * Math.PI * r / v.Vel.Len / 60:0.0} min a lap; Station {v.Count} blocks, {Mass.Text(v.Mass)}, " +
                        $"{v.MaxX - v.MinX + 1} x {v.MaxY - v.MinY + 1} x {v.MaxZ - v.MinZ + 1} m; {placed} of {panels.Count} solar panels; {beds} beds; {crops} crops; room {room.Free:0} m3 at {room.Bar:0.000} bar; " +
                        $"water tank {tank.Water:0} units at {tank.Bar:0.0} bar; airlock chamber {lockRoom.Free:0} m3, Ferry docked ({ferryRoom.Free:0} m3 cabin)";
        WorldSave.SaveTo(folder, name);
        Console.WriteLine(report); Console.WriteLine($"DEMOSTATION saved '{name}' in {folder}");

        // a run without a window (not saved): do the systems keep up?
        var bats = v.Ents.Values.Where(e => BEH[e.BlockId] is BatteryBehavior).ToList();
        double E() => bats.Sum(b => b.Num("energy"));
        int Stages() => v.Cells().Where(q => BEH[q.id] is CropBehavior).Sum(q => CropBehavior.AgeOf(q.id, q.state));
        double e0 = E(), w0 = tank.Water; int s0 = Stages(); double h0 = (v.ToWorld(v.CoM).Len - R) / 1000;
        var reg = BlockStates.Entity(v.At(3, -2, 26));
        // the airlock cycled out once from the start (both hatches shut), to time its compressors
        var lockPanel = v.Entity(-3, 0, -12); var lockComps = v.Ents.Values.Where(e => BEH[e.BlockId] is CompressorBehavior).ToList(); double lockT = -1;
        if (lockPanel != null) BEH[lockPanel.BlockId].OnUse(lockPanel.Pos, lockPanel.BlockId, lockPanel.Pos.State);
        for (double t = 0, log = 0; t < secs; t += .1)
        {
            VesselPhysics.Tick(.1); Riding.Tick(.1, 0, 0, false, false, false); Breathing.Tick(.1); BlockActions.Tick(.1);
            if (lockPanel != null && lockT < 0 && (lockPanel.Num("step") == 0 || (t % 5 < .1 && t > .1)))
            {
                var net = EnergyNet.NetOf.GetValueOrDefault(lockComps[0].Pos.Key);
                Console.WriteLine($"DEMOSTATION airlock {t,5:0.0} s: {BEH[lockPanel.BlockId].Describe(lockPanel)} | compressors {lockComps.Sum(e => e.Num("power")):0.0} E/s, {lockComps.Sum(e => e.Num("flow")):0.0} mol/s | " +
                                  $"network: {(net == null ? "NONE" : $"{net.Machines.Count} machines, supply {net.Supply:0.0}, demand {net.Demand:0.0}, stored {net.Stored:0}, got {net.Got:0.0} E/s")}");
                if (lockPanel.Num("step") == 0) lockT = t;
            }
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
