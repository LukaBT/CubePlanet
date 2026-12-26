namespace CubePlanet;

/// <summary>
/// The Moon's part of --demospaceport (VESSELS.md section 74): near a pole, where the ground holds ice in pits the sun never reaches, a landing pad, a habitat with a farm, a plant that melts the ice, splits its water and makes
/// rocket fuel and air of it, and one that takes the Moon's rock apart into aluminium, silicon, iron and oxygen and builds tanks, solar panels and heat tiles of them. In orbit over it a small station.
/// </summary>
public static partial class DemoWorld
{
    sealed class MoonWorks { public BlockEntity IceRig, RockRig, Oven, RockChest; public List<BlockEntity> Splitters = new(), Liquefiers = new(), Cells = new(), Reactors = new(); public GasRoom Water, Lox, Lh2, Hall; public List<(string what, BlockEntity machine, BlockEntity chest)> Made = new(); public V3 PadTop; public LandingSite.Spot Spot; public int Locks, Beds, Ice; }

    /// <summary>Where the ice rig stands (the ground there has to hold ice), and the rock rig.</summary>
    const int IceX = 30, IceZ = 34, RockX = 30, RockZ = 62;
    /// <summary>A flat place near a pole with ice under the ice rig: how much of it, of the 5 m under the shaft.</summary>
    static bool IceSite(out LandingSite.Spot spot, out int ice)
    {
        spot = null; ice = 0; var shaft = DrillRigBehavior.Layer(4); int best = 0; (int bi, int f, int x0, int y0, int z0, LandingSite.Spot s) at = default;
        for (int i = 0; i < 1500; i++)
        {
            double lat = (i % 2 == 0 ? 1 : -1) * (1.32 + .012 * (i / 2 % 12)), lon = i * 2.39996; V3 dir = new(Math.Cos(lat) * Math.Cos(lon), Math.Sin(lat), Math.Cos(lat) * Math.Sin(lon)); if (M.Dot(dir, Sky.SUN) < .06 || !FieldSite(dir, 60, 60, 9)) continue; // (the sun is up there now: so near the pole it only goes round low over the ground)
            int n = 0; foreach (var (x, z) in shaft) for (int y = -6; y <= 6; y++) if (Blk(bi, f, x0 + IceX + x, y0 + y, z0 + IceZ + z) == PackedIce) n++;
            if (n > best) { best = n; spot = new LandingSite.Spot { Lat = lat, Lon = lon }; at = (bi, f, x0, y0, z0, spot); } if (n > 250) break;
        }
        if (best == 0) return false; (bi, f, x0, y0, z0, spot) = at; ice = best; return true;
    }

    static MoonWorks BuildMoonWorks()
    {
        var m = new MoonWorks(); if (!IceSite(out m.Spot, out m.Ice)) { Console.WriteLine("SPACEPORT no flat icy place on the Moon"); return null; } LoadBox(-82, 150, -20, 38, -60, 98);
        // level: the pad's and the plants' ground; the ice stays what it is (the levels over y -1 come off, holes are filled with regolith)
        Level(-78, 146, -56, 95, "regolith", 12); for (int x = -12; x <= 12; x++) for (int z = -12; z <= 12; z++) Cell(x, -1, z, Id("launch_pad")); foreach (var (x, z) in new[] { (-14, -14), (14, -14), (-14, 14), (14, 14) }) for (int y = 0; y <= 2; y++) Cell(x, y, z, Id("lamp_post"));
        m.PadTop = At(0, -1, 0).Center + M.Nrm(At(0, -1, 0).Center) * .5; (m.Hall, m.Locks, m.Beds) = Habitat(-40);
        void Stock(int x, int z, string item, int n) { var s = E(x, 0, z).Inv("slots"); int i = Array.FindIndex(s, q => q == null || q.IsEmpty); s[i] = new ItemStack(GameAssets.ItemReg.Id(item), n); }
        BlockEntity Rig(int x, int z, int deep, (int, int)[] gaps)
        {
            LoadBox(x - 6, x + 6, -deep - 4, 2, z - 6, z + 6); PutAt(x, 0, z, "miner"); var e = E(x, 0, z); e.Inv("bit")[0] = new ItemStack(GameAssets.ItemReg.Id("drill_bit_9"), 1); e.Inv("pipes")[0] = new ItemStack(GameAssets.ItemReg.Id("drill_pipe"), Math.Min(64, deep - 1)); e.SetNum("limit", deep);
            for (int k = -6; k <= 6; k++) foreach (var (px, pz, s) in new[] { (x + k, z - 6, "north"), (x + k, z + 6, "south"), (x - 6, z + k, "west"), (x + 6, z + k, "east") }) if (Math.Abs(k) < 6 && !gaps.Contains((px, pz))) Put(px, 0, pz, "railing", s); return e;
        }
        // ---- water, hydrogen, oxygen: the ice rig, a belt to the oven, its water into a tank, two electrolyzers on that, their gases in bottles, two liquefiers, a tank for each
        const int px0 = 40; int iz = IceZ; m.IceRig = Rig(IceX, iz, 30, new[] { (IceX + 6, iz), (IceX + 6, iz + 1) }); Extract(IceX + 1, 0, iz, "east", "packed_ice"); for (int x = IceX + 2; x < px0; x++) Put(x, 0, iz, "conveyor_belt", "east"); for (int x = IceX; x <= px0; x++) Put(x, 0, iz + 1, Super);
        Put(IceX, 0, iz - 1, "chest", "south"); Extract(px0, 0, iz, "east"); // (what is not ice: into the chest beside the rig)
        PutAt(px0, 0, iz, "volatile_oven", "north"); m.Oven = E(px0, 0, iz); m.Oven.Inv("input")[0] = new ItemStack(GameAssets.ItemReg.Id("packed_ice"), 16);
        m.Water = TankBox(px0 + 2, 0, iz - 3, 7, 6, 7, px0 + 2, 1, iz, "water", .5); Put(px0 + 1, 0, iz, "liquid_pipe"); Put(px0 + 1, 1, iz, "liquid_pipe");
        // the electrolyzers east of the tank: water from a second valve in its east wall
        PutAt(px0 + 8, 1, iz, "valve"); GasRooms.Form(At(px0 + 8, 1, iz)); int ex = px0 + 10; for (int z = iz - 4; z <= iz + 4; z++) Put(ex - 1, 1, z, "liquid_pipe");
        foreach (int z in new[] { iz - 4, iz, iz + 4 }) { Put(ex, 1, z, "electrolyzer", "east"); m.Splitters.Add(E(ex, 1, z)); Put(ex, 0, z, Super); Put(ex, 2, z, "gas_pipe"); }
        for (int z = iz - 4; z <= iz + 4; z++) { Put(ex + 1, 1, z, "gas_pipe"); Put(ex, 3, z, "gas_pipe"); if (z != iz) Put(ex, 0, z, Super); }
        // hydrogen (x ex+1, y 1) east into bottles and a liquefier; oxygen (y 3) over it to its own
        for (int k = 2; k <= 5; k++) { Put(ex + k, 1, iz - 4, "gas_pipe"); Put(ex + k, 0, iz - 4, "tank"); E(ex + k, 0, iz - 4).SetNum("gas", Gas.Hydrogen); } Put(ex + 6, 1, iz - 4, "liquefier", "north"); var lh = E(ex + 6, 1, iz - 4); lh.SetNum("gas", 2); m.Liquefiers.Add(lh); Put(ex + 6, 0, iz - 4, Super);
        for (int k = 1; k <= 5; k++) { Put(ex + k, 3, iz + 4, "gas_pipe"); Put(ex + k, 2, iz + 4, "tank"); E(ex + k, 2, iz + 4).SetNum("gas", Gas.Oxygen); } Put(ex + 6, 3, iz + 4, "liquefier", "south"); var lo = E(ex + 6, 3, iz + 4); lo.SetNum("gas", 1); m.Liquefiers.Add(lo); for (int y = 0; y <= 2; y++) Put(ex + 6, y, iz + 4, Super);
        for (int z = iz - 4; z <= iz + 4; z++) if (z != iz - 4 && z != iz + 4) Put(ex + 6, 0, z, Super); for (int x = ex; x <= ex + 6; x++) if (x > ex && x < ex + 6) Put(x, 0, iz, Super);
        Put(ex + 7, 1, iz - 4, "liquid_pipe"); m.Lh2 = TankBox(ex + 8, 0, iz - 8, 8, 7, 8, ex + 8, 1, iz - 4, "liquid_hydrogen", .3); Put(ex + 7, 3, iz + 4, "liquid_pipe"); m.Lox = TankBox(ex + 8, 0, iz + 1, 8, 7, 8, ex + 8, 3, iz + 4, "liquid_oxygen", .3);
        for (int x = px0; x < ex; x++) Put(x, -1, iz + 1, Super); Superline(px0, ex, -1, iz + 1, iz + 1); Put(px0, 0, iz + 1, Super);
        // ---- oxygen for the habitat: a pipe from the bottles along the ground to the valve in its north wall
        int hx = -40, hz = -9; for (int y = 3; y >= 0; y--) Put(ex - 2 + 0, y, iz + 6, "gas_pipe"); for (int x = ex - 2; x <= ex; x++) Put(x, 3, iz + 6, "gas_pipe"); Put(ex, 3, iz + 5, "gas_pipe");
        for (int x = ex - 2; x >= hx - 18; x--) Put(x, -1, iz + 6, "gas_pipe"); Put(ex - 2, -1, iz + 6, "gas_pipe"); for (int z = iz + 6; z >= hz - 2; z--) Put(hx - 18, -1, z, "gas_pipe"); for (int x = hx - 18; x <= hx; x++) Put(x, -1, hz - 2, "gas_pipe"); for (int y = 0; y <= 1; y++) Put(hx, y, hz - 2, "gas_pipe"); Put(hx, 1, hz - 1, "gas_pipe");
        // ---- the rock plant: its rig, a chest it fills, two cells that melt it, a row of chests with what comes of it, machines on both sides
        int rz = RockZ; m.RockRig = Rig(RockX, rz, 48, new[] { (RockX + 6, rz), (RockX + 6, rz + 1) }); Extract(RockX + 1, 0, rz, "east"); for (int x = RockX + 2; x < px0; x++) Put(x, 0, rz, "conveyor_belt", "east"); for (int x = RockX; x <= px0; x++) Put(x, 0, rz + 1, Super); PutAt(px0, 0, rz, "chest", "south"); m.RockChest = E(px0, 0, rz); Stock(px0, rz, "regolith", 64);
        Superline(px0 - 1, px0 + 34, -1, rz, rz + 1); foreach (int s in new[] { -1, 1 })
        {
            Extract(px0, 0, rz + s, s < 0 ? "north" : "south"); Put(px0, 0, rz + 2 * s, "regolith_cell", "north"); m.Cells.Add(E(px0, 0, rz + 2 * s)); Extract(px0 + 1, 0, rz + 2 * s, "east"); PutAt(px0 + 2, 0, rz + 2 * s, "chest", "south"); Extract(px0 + 2, 0, rz + s, s < 0 ? "south" : "north", limit: 16); Superline(px0, px0 + 2, -1, rz + Math.Min(0, 2 * s), rz + Math.Max(0, 2 * s));
            Put(px0, 1, rz + 2 * s, "gas_pipe"); // its oxygen up and over to the oxygen's pipe
        }
        for (int z = rz - 2; z <= rz + 2; z++) Put(px0, 2, z, "gas_pipe"); for (int z = rz - 3; z > iz + 6; z--) Put(px0, 2, z, "gas_pipe"); for (int x = px0; x <= ex - 2; x++) Put(x, 2, iz + 6, "gas_pipe");
        var makes = new (string block, string what, string of, bool part)[] { ("plate_mill", "aluminium_rod", "aluminium_ingot", true), ("plate_mill", "aluminium_plate", "aluminium_ingot", true), ("assembler", "propellant_tank", null, false), ("assembler", "solar_panel_large", null, false), ("assembler", "nose_cone", null, false), ("assembler", "fin", null, false), ("assembler", "solar_panel_medium", null, false), ("assembler", "heat_tiles", null, false) };
        int X(int i) => px0 + 2 + 2 * i; int n = makes.Length + 3; var recipes = IndustryBehavior.RecipesOf(Id("assembler")).ToList(); for (int i = 0; i < n; i++) PutAt(X(i), 0, rz, "chest", "south"); for (int i = 0; i + 1 < n; i++) Extract(X(i) + 1, 0, rz, "east", limit: i + 2 == n ? 256 : 8); Stock(X(0), rz, "aluminium_ingot", 64); Stock(X(0), rz, "silicon", 64);
        for (int k = 0; k < makes.Length; k++)
        {
            var (block, what, of, part) = makes[k]; int s = k % 2 == 0 ? -1 : 1, x = X(2 * (k / 2) + 1), zm = rz + 2 * s; string toward = s < 0 ? "north" : "south", back = s < 0 ? "south" : "north"; Extract(x, 0, rz + s, toward, of); PutAt(x, 0, zm, block, toward); var e = E(x, 0, zm); Superline(x, x + 2, -1, rz + Math.Min(0, s), rz + Math.Max(0, s));
            if (block == "assembler") { int ri = recipes.FindLastIndex(r => r.Out[0].item == GameAssets.ItemReg.Id(what)); e.SetNum("recipe", ri); } else e.SetNum("rods", what.EndsWith("_rod") ? 1 : 0); int most = part ? 16 : what == "propellant_tank" ? 64 : 24; e.SetNum("most", Math.Min(16, most)); Extract(x + 1, 0, zm, "east", limit: most); PutAt(x + 2, 0, zm, "chest", toward); if (part) Extract(x + 2, 0, rz + s, back, limit: 8); m.Made.Add((what, e, E(x + 2, 0, zm)));
            Put(x + 2, 0, zm + s, "sign", toward); E(x + 2, 0, zm + s).Text = GameAssets.ItemReg.Get(GameAssets.ItemReg.Id(what)).Name.ToUpperInvariant();
        }
        // ---- power: small reactors, each with sixty radiator panels on its own pipes, and a cable to all of it
        int pid = Id("radiator_panel"); var part9 = DEFS[pid].State.Find("part"); Superline(76, 76, -1, -40, 80); Superline(ex + 6, 76, -1, iz, iz); Superline(ex, ex + 6, -1, iz, iz); Superline(ex, ex, -1, iz, iz + 1); Superline(px0 + 34, 76, -1, rz, rz); for (int i = 0; i < 14; i++)
        {
            int col = i % 2, row = i / 2, rx = 78 + col * 34, zr = -36 + row * 19; Put(rx, 0, zr, "small_reactor", "north"); var r = E(rx, 0, zr); r.SetNum("on", 1); r.SetNum("warm", 1); m.Reactors.Add(r); Superline(76, rx, -1, zr, zr); for (int x = rx + 1; x <= rx + 30; x++) Put(x, 0, zr, "liquid_pipe");
            for (int a = 0; a < 10; a++) for (int b = 0; b < 6; b++) { int pz = b < 3 ? zr - 3 - 3 * b : zr + 1 + 3 * (b - 3), px = rx + 1 + a * 3; for (int k = 0; k < 9; k++) At(px + k % 3, 0, pz + k / 3).Set(pid, (int)part9.With(0, k)); BEH[pid].OnPlace(At(px, 0, pz), pid); }
        }
        // the habitat's cable, round the pad's south side under the ground
        Superline(-18, 76, -1, -40, -40); Superline(-18, -18, -1, -40, 13); Superline(-30, -18, -1, 13, 13);
        foreach (int x in new[] { hx - 3, hx + 3, hx + 8, hx + 12 }) foreach (int z in new[] { -5, 1 }) if (At(x, 3, z).Id == 0) Cell(x, 3, z, Id("sea_lantern")); // (more light under its ceiling)
        // ---- water for its farm: a pipe from the water tank in the ground, through the south wall, sprinklers between the beds on the lights' power
        PutAt(px0 + 5, 1, iz - 3, "valve"); GasRooms.Form(At(px0 + 5, 1, iz - 3)); for (int y = 1; y >= -1; y--) Put(px0 + 5, y, iz - 4, "liquid_pipe"); for (int z = iz - 5; z >= 22; z--) Put(px0 + 5, -1, z, "liquid_pipe"); int wx = hx - 14 + 3; for (int x = px0 + 5; x >= wx; x--) if (At(x, -1, 22).Id != Id(Super)) Put(x, -1, 22, "liquid_pipe");
        for (int z = 21; z >= 10; z--) Put(wx, -1, z, "liquid_pipe"); Put(wx, 0, 10, "liquid_pipe"); PutAt(wx, 0, 9, "pipe_feedthrough"); for (int x = wx; x <= wx + 4; x++) PutAt(x, 0, 8, "liquid_pipe"); foreach (int x in new[] { wx, wx + 4 })
        {
            for (int z = 7; z >= -5; z--) PutAt(x, 0, z, "liquid_pipe"); foreach (int z in new[] { -4, 1, 6 }) { PutAt(x, 1, z, "sprinkler", "up"); for (int y = 2; y <= 3; y++) PutAt(x, y, z, "copper_cable"); }
        }
        return m;
    }
    /// <summary>Lights on posts over a stretch of ground, where nothing stands.</summary>
    static void Posts(int xa, int xb, int za, int zb, int step)
    {
        int post = Id("lamp_post"), lamp = Id("sea_lantern"); for (int x = xa; x <= xb; x += step) for (int z = za; z <= zb; z += step)
            { bool free = true; for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) for (int y = 0; y <= 4; y++) free &= At(x + dx, y, z + dz).Id == 0; int g = At(x, -1, z).Id; if (!free || g == 0 || LIQ[g] || BlockStates.entities.ContainsKey(At(x, -1, z).Key) || g == Id(Super)) continue; for (int y = 0; y <= 3; y++) Cell(x, y, z, post); Cell(x, 4, z, lamp); }
    }
    static void FinishHabitatPower() { for (int z = 13; z >= 10; z--) PutAt(-30, -1, z, "copper_cable"); for (int y = 0; y <= 3; y++) PutAt(-30, y, 10, "copper_cable"); PutAt(-30, -1, 10, "copper_cable"); }

    static string MoonWorksReport(MoonWorks m)
    {
        var r = new System.Text.StringBuilder($"  ice in the ground under the ice rig: {m.Ice} blocks\n"); string D(BlockEntity e) => BEH[e.BlockId].Describe(e); r.Append($"  habitat lamp: {D(E(-40, 3, 7))}; grow light: {D(E(-52, 3, -8))}; battery {D(E(-30, 3, 9))}\n"); r.Append($"  ICE RIG {D(m.IceRig)}\n  ROCK RIG {D(m.RockRig)}; its chest {Holds(m.RockChest.Inv("slots"))}\n  OVEN {D(m.Oven)}\n");
        foreach (var e in m.Splitters.Concat(m.Liquefiers).Concat(m.Cells)) r.Append($"  {D(e)}\n"); r.Append($"  water {m.Water.Water * 125 / 1000:0.0} t, liquid hydrogen {TankPortBehavior.Kg(m.Lh2) / 1000:0.00} t, liquid oxygen {TankPortBehavior.Kg(m.Lox) / 1000:0.00} t\n");
        foreach (var (what, e, c) in m.Made) r.Append($"  {what}: {e.Num("batches"):0} batches, in its chest {Holds(c.Inv("slots"))}: {D(e)}\n"); r.Append($"  reactors {m.Reactors.Sum(e => e.Num("power")) * WaterMachines.JoulesPerE / 1e6:0.0} MW of {m.Reactors.Sum(e => e.Num("can")) / 1e6:0.0}; first: {D(m.Reactors[0])}\n");
        r.Append($"  habitat {m.Hall.Temp - 273.15:0.0} C, {m.Hall.Bar:0.000} bar, holes {m.Hall.Holes}; airlocks {m.Locks}, beds {m.Beds}; its sprinklers watered {BlockStates.entities.Values.Where(e => BEH[e.BlockId] is SprinklerBehavior && e.Pos.V == 0).Sum(e => e.Num("watered")):0}; one: {string.Join("", BlockStates.entities.Values.Where(e => BEH[e.BlockId] is SprinklerBehavior && e.Pos.V == 0).Take(1).Select(D))}; crops {BlockStates.entities.Values.Count(e => BEH[e.BlockId] is CropBehavior)}\n"); return r.ToString();
    }

    /// <summary>The station round the Moon: two modules of 3 x 3 m inside, docking hatches at both ends, seats, beds, a bed of vegetables, air from bottles, two wings of solar panels.</summary>
    internal static Vessel LunarStation(V3 up, V3 along, double h, out string why)
    {
        why = null; var v = new Vessel { Name = "Lunar Station", Asleep = false, Sas = true, Ey = up, Ez = along, Ex = M.Cross(up, along), Pos = up * (R + h) }; void Put(int x, int y, int z, string n, string facing = null) => SelfTest.PutPart(v, x, y, z, Id(n), facing); const int L = 26;
        for (int z = 0; z <= L; z++) for (int x = -2; x <= 2; x++) for (int y = -2; y <= 2; y++) { bool hull = Math.Max(Math.Abs(x), Math.Abs(y)) == 2, end = z is 0 or L, bulk = z == 13 && !(x == 0 && y <= 0 && y >= -1); if (hull || !end && bulk) Put(x, y, z, "tank_wall"); }
        foreach (int z in new[] { 4, 6, 8, 17, 19, 21 }) { v.Set(-2, 0, z, 0); Put(-2, 0, z, "tank_window"); v.Set(2, 0, z, 0); Put(2, 0, z, "tank_window"); } for (int z = 5; z <= 7; z++) { v.Set(0, -2, z, 0); Put(0, -2, z, "tank_window"); }
        for (int z = 1; z < L; z++) Put(1, 1, z, "gold_cable"); Put(-1, -1, 2, "command_pod"); foreach (int z in new[] { 3, 8, 11, 16, 23 }) Put(0, 1, z, "electric_lamp"); foreach (int z in new[] { 14, 15 }) foreach (int x in new[] { -1, 0 }) Put(x, 1, z, "battery"); v.Set(0, 2, 14, 0); Put(0, 2, 14, "battery"); Put(-1, -1, 11, "chest"); Put(1, -1, 11, "chest"); Put(-1, -1, 10, "reaction_wheel"); Put(1, -1, 10, "reaction_wheel"); Put(1, -1, 24, "reaction_wheel");
        for (int z = 17; z <= 22; z++) { SelfTest.PutPart(v, -1, -1, z, Id("farmland")); v.SetState(-1, -1, z, FarmlandWet()); int c = Id(z % 2 == 0 ? "potatoes" : "carrots"); Put(-1, 0, z, z % 2 == 0 ? "potatoes" : "carrots"); v.SetState(-1, 0, z, Mature(c)); if (z % 2 == 0) Put(0, 1, z, "grow_light"); }
        v.Set(2, -1, 15, 0); Put(2, -1, 15, "valve"); for (int z = 13; z <= 17; z++) { Put(3, -1, z, "gas_pipe"); Put(4, -1, z, "high_pressure_tank"); Put(3, -2, z, "high_pressure_tank"); }
        foreach (var (x, y, f) in new[] { (3, 0, "east"), (-3, 0, "west"), (0, 3, "up"), (0, -3, "down") }) foreach (int z in new[] { 1, L - 1 }) Put(x, y, z, "rcs_thruster", f); foreach (int z in new[] { 1, L - 1 }) { Put(1, 3, z, "liquid_hydrogen_tank"); Put(-1, 3, z, "liquid_oxygen_tank"); Put(2, 3, z, "liquid_pipe"); Put(3, 3, z, "liquid_pipe"); Put(3, 2, z, "liquid_pipe"); Put(3, 1, z, "liquid_pipe"); Put(-2, 3, z, "liquid_pipe"); Put(-3, 3, z, "liquid_pipe"); Put(-3, 2, z, "liquid_pipe"); Put(-3, 1, z, "liquid_pipe"); }
        for (int x = -24; x <= 24; x++) { Put(x, 5, 14, "diamond_cable"); if (x % 2 == 0) { Put(x, 5, 13, "aluminium_rod", "east"); Put(x, 5, 15, "aluminium_rod", "east"); } } for (int y = 3; y <= 4; y++) Put(0, y, 14, "diamond_cable");
        foreach (int s in new[] { -1, 1 }) for (int k = 1; k <= 8; k++) foreach (int d in new[] { -1, 1 }) Put(s * 18, 5, 14 + d * k, "gold_cable"); Vessels.Add(v); bool on = P.on; P.on = false; int placed = 0;
        foreach (int s in new[] { -1, 1 }) foreach (int c in new[] { -3, 1 }) foreach (int z in new[] { 14 + 2, 14 + 6, 14 - 4, 14 - 8 }) if (VesselEditing.Place(v, s * 18 + c, 5, z, Id("solar_panel_large"), -v.Ey, out _)) placed++;
        bool ends = PlaceHatch(v, "docking_hatch_3", new[] { (-1, -1, 0), (1, -1, 0), (-1, 1, 0), (1, 1, 0) }, -v.Ez) && PlaceHatch(v, "docking_hatch_3", new[] { (-1, -1, L), (1, -1, L), (-1, 1, L), (1, 1, L) }, v.Ez); P.on = on; if (!ends) { why = "a docking hatch did not go in"; return null; }
        foreach (var e in v.Ents.Values) { if (BEH[e.BlockId] is SolarPanelBehavior || DEFS[e.BlockId].IdName is "electric_lamp" or "grow_light") e.SetNum("mode", 1); if (BEH[e.BlockId] is BatteryBehavior) e.SetNum("energy", EnergyRules.Kwh(400) * .8); if (DEFS[e.BlockId].IdName == "high_pressure_tank") { var s = new TankStore(e); s.Set(e.Pos.X == 4 ? Gas.Oxygen : Gas.Nitrogen, s.MolAt(150)); } }
        var room = GasRooms.Form(v.At(2, -1, 15)); if (room == null) { why = "its room did not form"; return null; } room.SetAir(Regulator.Bar); room.Regulate = true; room.Temp = 294; v.RefreshContents(); VesselPhysics.WeighTanks(v);
        V3 at = v.ToWorld(v.CoM); double r = at.Len; v.Vel = Turning.Against(at, M.Nrm(along - at / r * M.Dot(along, at / r)) * Math.Sqrt(PlanetBody.Mu / r)); v.AngVel = Turning.W * -1; Console.WriteLine($"SPACEPORT Lunar Station: {v.Count} blocks, {v.Mass / 1000:0} t, {placed} solar panels, room {room.Free:0} m3 at {room.Bar:0.000} bar, holes {room.Holes}, {h / 1000:0} km up"); return v;
    }

    /// <summary>--demomoonworks [--demosecs S]: the Moon's part alone, nothing saved.</summary>
    public static int RunMoonWorksTest(double secs)
    {
        World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find("moon", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); Vessels.Clear(); EnergyRules.Mult = EnergyRules.Normal; P.on = false; var sw = System.Diagnostics.Stopwatch.StartNew();
        var m = BuildMoonWorks(); if (m == null) return 1; FinishHabitatPower(); Console.WriteLine($"MOONWORKS built in {sw.ElapsedMilliseconds} ms at {m.Spot.Lat * 57.3:0.0} {m.Spot.Lon * 57.3:0.0}, {BlockStates.entities.Count} entities"); V3 up = M.Nrm(At(0, 0, 0).Center), along = M.Nrm(M.Cross(up, new V3(1, 0, 0))); var s = LunarStation(up, along, 60000, out string why); if (s == null) Console.WriteLine("MOONWORKS station: " + why);
        WaterSim.WAct.Clear(); WaterSim.wactQ.Clear(); Kinetics.Clock = 300; sw.Restart(); for (int i = 0; i < (int)(secs * 10); i++) BlockActions.Tick(.1); Console.WriteLine($"MOONWORKS {sw.ElapsedMilliseconds / Math.Max(1, secs * 10):0.0} ms a tick\n{MoonWorksReport(m)}"); return 0;
    }
}
