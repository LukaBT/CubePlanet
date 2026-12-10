namespace CubePlanet;

public static partial class DemoWorld
{
    // ---------- --demolamps NAME: the light blocks on the planet at night (no power) ----------
    // A stone street (z 0) with street lights every 8 blocks on its far side, sea lanterns set in the floor along it, a lava pool and
    // magma blocks on the left, an open shed with ceiling lights on the right; the sun 35 degrees under the horizon
    // (CP_NOLAMPS=1: the same place with stone instead of every light block, to compare).
    public static int RunLamps(string name)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOWORLD a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(1200, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        if (!FindSite()) { Console.WriteLine("DEMOWORLD no dry building site near spawn"); return 1; }
        int stone = Id("stone_bricks"), grass = Id("grass"), lava = Id("lava");
        for (int y = -3; y <= 30; y++) for (int z = -20; z <= 20; z++) for (int x = -10; x <= 50; x++) Cell(x, y, z, y < -1 ? stone : y == -1 ? (z >= -1 && z <= 1 ? stone : grass) : 0);
        // street lights on the far side, sea lanterns in the floor on the near side
        bool dark = Environment.GetEnvironmentVariable("CP_NOLAMPS") == "1";
        if (!dark) for (int x = 0; x <= 40; x += 8) Put(x, 0, 3, "street_light");
        if (!dark) for (int x = 4; x <= 36; x += 8) Cell(x, -1, -2, Id("sea_lantern"));
        // lava pool (1 deep, stone rim) and magma blocks
        for (int z = 5; z <= 9; z++) for (int x = -6; x <= -1; x++) Cell(x, -1, z, dark ? stone : lava, 8);
        for (int x = -6; x <= -2; x += 2) Cell(x, -1, 12, dark ? stone : Id("magma_block"));
        // open shed: walls on three sides, a roof, ceiling lights under it
        for (int y = 0; y <= 3; y++) for (int x = 30; x <= 40; x++) for (int z = 8; z <= 14; z++)
                    if (x == 30 || x == 40 || z == 14) Cell(x, y, z, stone);
        for (int x = 30; x <= 40; x++) for (int z = 8; z <= 14; z++) Cell(x, 4, z, stone);
        if (!dark) { Put(33, 3, 11, "ceiling_light"); Put(37, 3, 11, "ceiling_light"); }
        // night at the site: the sun 35 degrees under the horizon
        V3 up = M.Nrm(At(10, 0, 0).Center); double best = 9, sa = 0;
        for (int i = 0; i < 1440; i++)
        {
            double a = i * Math.PI / 720; Sky.SUNA = a; Sky.SunVec();
            double d = Math.Abs(M.Dot(Sky.SUN, up) - Math.Sin(-35 * Math.PI / 180)); if (d < best) { best = d; sa = a; }
        }
        Sky.SUNA = sa; Sky.SunVec();
        string report = $"LAMPDEMO sun {Math.Asin(M.Dot(Sky.SUN, up)) * 180 / Math.PI:0} deg up";
        return Finish(folder, name, report, 14, -9, 16, 0, 5, false);
    }
}
