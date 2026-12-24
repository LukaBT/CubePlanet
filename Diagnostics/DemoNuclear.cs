namespace CubePlanet;

public static partial class DemoWorld
{
    // ---------- --demonuclear NAME [--demosecs S]: a nuclear power station round one block of fuel, a small reactor, a radioisotope generator ----------
    // The core (x -1..1, y 0..2, z -1..1): the fuel in the middle, its controller in the north wall (front out), a reactor pump east, a steam generator south, control rods on top, reactor walls
    // round all the rest. A steam pipe south to four turbines in a row (z 3..6), four cooling towers beside them (x -1), batteries east of them as the load. Water by a liquid pipe from the
    // controller's front to a tank (x -9..-5), the towers on the same pipe. A small reactor (x 10) and a radioisotope generator (x 13) with batteries and lamps. Real watts (energy multiplier 25).
    public static int RunNuclear(string name, double secs)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOWORLD a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(1200, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; EnergyRules.Mult = EnergyRules.Normal;
        if (!FindSite()) { Console.WriteLine("DEMOWORLD no dry building site near spawn"); return 1; }
        int stone = Id("concrete_grey");
        for (int y = -3; y <= 20; y++) for (int z = -16; z <= 16; z++) for (int x = -14; x <= 20; x++) Cell(x, y, z, y <= -1 ? stone : 0);
        void Battery(int x, int y, int z) { Put(x, y, z, "battery"); E(x, y, z).SetNum("energy", EnergyRules.Kwh(400) * .2); }
        NuclearPlant();
        // the small one and the generator, each with a battery and lamps on a cable
        Put(10, 0, 0, "small_reactor", "north"); E(10, 0, 0).SetNum("on", 1); Battery(11, 0, 0); for (int z = 1; z <= 3; z++) Put(11, 0, z, "copper_cable"); Put(11, 1, 3, "electric_lamp");
        Put(13, 0, 0, "rtg"); Battery(14, 0, 0); Put(14, 0, 1, "copper_cable"); Put(14, 1, 1, "electric_lamp");
        for (int y = 0; y <= 2; y++) for (int x = -1; x <= 1; x++) Put(x, y, -6, "concrete_grey"); // a shield to stand behind
        string[] give = { "reactor_fuel", "reactor_wall", "reactor_controller", "reactor_pump", "steam_generator", "control_rod", "steam_pipe", "steam_turbine", "cooling_tower" };
        for (int i = 0; i < give.Length; i++) PlayerInventory.Hotbar[i] = new ItemStack(GameAssets.ItemReg.Id(give[i]), 64); PlayerInventory.Selected = 0;
        Kinetics.Clock = 300; WaterSim.WAct.Clear(); WaterSim.wactQ.Clear(); var r = E(0, 1, -1); BEH[r.BlockId].UiSet(r, "on", 1);
        for (int i = 0; i < (int)(secs * 10); i++) BlockActions.Tick(.1);
        string report = $"NUCLEARDEMO after {secs:0} s: {BEH[r.BlockId].Describe(r)}; turbine {BEH[E(0, 1, 3).BlockId].Describe(E(0, 1, 3))}; tower {BEH[E(-1, 1, 3).BlockId].Describe(E(-1, 1, 3))}; small: {BEH[E(10, 0, 0).BlockId].Describe(E(10, 0, 0))}; rtg: {BEH[E(13, 0, 0).BlockId].Describe(E(13, 0, 0))}; " +
                        $"radiation 6 m north {Radiation.Text(Radiation.At(At(0, 1, -7).Center, out _))} behind the shield, {Radiation.Text(Radiation.At(At(4, 1, -6).Center, out _))} beside it";
        return Finish(folder, name, report, 8, -12, 0, 1, 2, false);
    }

    /// <summary>The power station round one block of fuel (core, four turbines, four towers, batteries, a tank of water), from (-9, 0, -4) to (3, 4, 6).</summary>
    static void NuclearPlant(bool tank = true)
    {
        void Battery(int x, int y, int z) { Put(x, y, z, "battery"); E(x, y, z).SetNum("energy", EnergyRules.Kwh(400) * .2); }
        for (int x = -1; x <= 1; x++) for (int y = 0; y <= 2; y++) for (int z = -1; z <= 1; z++) if (x != 0 || y != 1 || z != 0) Put(x, y, z, "reactor_wall");
        Put(0, 1, 0, "reactor_fuel"); Put(0, 1, -1, "reactor_controller", "north"); Put(1, 1, 0, "reactor_pump"); Put(0, 1, 1, "steam_generator"); Put(0, 2, 0, "control_rod");
        Put(0, 1, 2, "steam_pipe"); for (int z = 3; z <= 6; z++) { Put(0, 1, z, "steam_turbine"); Put(-1, 1, z, "cooling_tower"); }
        for (int x = 1; x <= 3; x++) for (int y = 0; y <= 2; y++) for (int z = 3; z <= 6; z++) Battery(x, y, z); for (int z = 0; z <= 2; z++) Battery(2, 1, z);
        for (int x = 0; x >= -3; x--) Put(x, 1, -2, "liquid_pipe"); for (int z = -1; z <= 3; z++) Put(-3, 1, z, "liquid_pipe"); Put(-2, 1, 3, "liquid_pipe"); for (int x = -4; x >= -4; x--) Put(x, 1, -2, "liquid_pipe");
        if (!tank) return; int wall = Id("tank_wall"); for (int y = 0; y <= 4; y++) for (int z = -4; z <= 0; z++) for (int x = -9; x <= -5; x++) Cell(x, y, z, x is -9 or -5 || z is -4 or 0 || y is 0 or 4 ? wall : 0);
        Put(-5, 1, -2, "valve"); var room = GasRooms.Form(At(-5, 1, -2)); room.Vent = false; room.SetAir(1); room.PutLiquid(200, Water);
    }
}
