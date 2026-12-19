namespace CubePlanet;

public static partial class DemoWorld
{
    // ---------- --demoaddgas NAME [--demosecs S]: adds a gas yard to a saved metal works (--demometals) world, south of the factory ----------
    // Three big gas tanks (4 x 6 x 4 inside, 96 m^3, tank walls with a window face), each with a valve, a pipe to a manifold and the
    // machines that fill it:
    //   air:      6 gas compressors taking the open air in at their backs, target 20 bar;
    //   oxygen:   2 gas compressors as vacuum pumps (the tank closes full of air: another gas goes in once it is under 0.05 bar), then 6 air
    //             separation units (the pumps are switched off once the oxygen is going in);
    //   hydrogen: 2 vacuum pumps the same way, then 14 electrolyzers (water from a spring-fed cell through a pipe along their backs; their
    //             oxygen goes into the air).
    // Coal generators under the machines; a door in the factory's south wall. The world is loaded, added to, run for S seconds (the factory
    // keeps working too) and saved again in place; the player stands in the yard.
    public static int RunAddGas(string name, double secs)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name);
        if (w == null) { Console.WriteLine($"DEMOWORLD no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        var (xa, xb, za, zb) = MetalsBox();
        if (!FindBigSite(xa, xb, za, zb)) { Console.WriteLine("DEMOWORLD could not find the metal works' site"); return 1; }
        int Zy = zb + 1, ya = -3, yb = 22; // the yard: x -4..46, z Zy..Zy+14
        LoadBox(-6, 48, -8, 42, Zy - 2, Zy + 16);
        WorldSave.ResetWorldState(); WorldSave.LoadInto(w.Folder);
        foreach (var ch in chunks.Values.ToArray()) ChunkGenerator.Ensure(ch);
        if (!BlockStates.entities.TryGetValue(At(1, 0, -2).Key, out var oreChest) || oreChest.Inv("slots") == null)
        { Console.WriteLine("DEMOWORLD this world has no metal works where --demometals builds it: not touching it"); return 1; }
        if (GasRooms.All.Count > 0) { Console.WriteLine("DEMOWORLD this world already has big gas tanks: not touching it"); return 1; }
        if (Atmosphere.Index != 0) { Console.WriteLine($"GASYARD the planet's air was {Atmosphere.Planet.Key}: set back to earth (fire, air and oxygen to collect)"); Atmosphere.Index = 0; }
        int stone = Id("stone_bricks"), wall = Id("tank_wall"), window = Id("tank_window"); int It(string n) => GameAssets.ItemReg.Id(n);
        bool wet = false;
        for (int y = ya; y <= 12; y++) for (int z = Zy; z <= Zy + 14; z++) for (int x = -4; x <= 46; x++) if (Blk(bi, f, x0 + x, y0 + y, z0 + z) == Water) wet = true;
        // clear the yard (a wall around it, so a lake next to it stays out), a door through the factory's south wall
        for (int y = ya; y <= yb; y++) for (int z = Zy; z <= Zy + 14; z++) for (int x = -4; x <= 46; x++)
                {
                    bool edge = x == -4 || x == 46 || z == Zy + 14;
                    Cell(x, y, z, y <= -1 || (edge && y <= 1) ? stone : 0);
                }
        for (int y = 0; y <= 1; y++) for (int x = -3; x <= -1; x++) Cell(x, y, zb, 0);
        // power: coal generators under the machine rows (one network)
        var waterCol = (x: 27, z: Zy + 1);
        for (int z = Zy; z <= Zy + 3; z++) for (int x = -3; x <= 43; x++)
            {
                if ((x, z) == waterCol) continue;
                Put(x, 0, z, "coal_generator", "north"); E(x, 0, z).Inv("fuel")[0] = new ItemStack(It("coal"), 64);
            }
        var rooms = new List<(string what, int gas, GasRoom room, List<BlockEntity> pumps)>();
        void Tank(string what, int X, int gas, int[] machines, string machine, int[] pumps)
        {
            int zt = Zy + 6;
            for (int y = 0; y <= 7; y++) for (int z = zt; z <= zt + 5; z++) for (int x = X; x <= X + 5; x++)
                    {
                        bool shell = x == X || x == X + 5 || y == 0 || y == 7 || z == zt || z == zt + 5;
                        bool face = z == zt && x > X && x < X + 5 && y > 1 && y < 7; // windows in the face toward the machines
                        Cell(x, y, z, !shell ? 0 : face ? window : wall);
                    }
            Put(X + 2, 1, zt, "valve"); Put(X + 2, 1, zt - 1, "gas_pipe"); Put(X + 2, 1, zt - 2, "gas_pipe");
            int lo = machines.Concat(pumps).Append(X + 2).Min(), hi = machines.Concat(pumps).Append(X + 2).Max();
            for (int x = lo; x <= hi; x++) Put(x, 1, Zy + 3, "gas_pipe");
            foreach (int x in machines)
            {
                Put(x, 1, Zy + 2, machine, machine == "air_separator" ? null : "south");
                if (machine == "gas_compressor") { var c = E(x, 1, Zy + 2); c.SetNum("target", 20); c.SetNum("on", 1); }
            }
            var ps = new List<BlockEntity>();
            foreach (int x in pumps) { Put(x, 1, Zy + 2, "gas_compressor", "north"); var c = E(x, 1, Zy + 2); c.SetNum("target", .02); c.SetNum("on", 1); ps.Add(c); }
            var room = GasRooms.Form(At(X + 2, 1, zt));
            if (room == null) throw new InvalidOperationException($"the {what} tank did not form");
            room.SetFilter(gas); rooms.Add((what, gas, room, ps));
        }
        Tank("AIR", 2, Gas.Air, new[] { 1, 2, 3, 5, 6, 7 }, "gas_compressor", Array.Empty<int>());
        Tank("OXYGEN", 16, Gas.Oxygen, new[] { 15, 16, 17, 18, 19, 20 }, "air_separator", new[] { 14, 21 });
        var ely = Enumerable.Range(27, 14).ToArray();
        Tank("HYDROGEN", 32, Gas.Hydrogen, ely, "electrolyzer", new[] { 26, 41 });
        // the electrolyzers' water: a pipe along their backs, down into a cell a spring keeps full
        foreach (int x in ely) Put(x, 1, Zy + 1, "liquid_pipe");
        Put(waterCol.x, 0, waterCol.z, "liquid_pipe"); Cell(waterCol.x, -1, waterCol.z, Water, 8);
        Cell(waterCol.x, -2, waterCol.z, 0); Put(waterCol.x, -2, waterCol.z, "spring", "up"); E(waterCol.x, -2, waterCol.z).SetNum("rate", 1);
        WaterSim.WAct.Clear(); WaterSim.wactQ.Clear();
        Console.WriteLine($"GASYARD built{(wet ? " (water next to the yard: walled off)" : "")}: " + string.Join(", ", rooms.Select(r => $"{r.what} {r.room.Free:0} m3")));
        var sw = System.Diagnostics.Stopwatch.StartNew(); int ticks = (int)(secs * 10);
        var pumpedAt = new double[rooms.Count];
        for (int i = 0; i < ticks; i++)
        {
            BlockActions.Tick(.1); WaterSim.WaterStep();
            for (int r = 0; r < rooms.Count; r++)
                if (pumpedAt[r] == 0 && rooms[r].pumps.Count > 0 && rooms[r].room.Gas == rooms[r].gas && rooms[r].room.Mol > 0)
                { foreach (var p in rooms[r].pumps) p.SetNum("on", 0); pumpedAt[r] = (i + 1) / 10.0; } // the new gas is going in: pumps off
            if ((i + 1) % 3000 == 0)
                Console.WriteLine($"  {(i + 1) / 10} s: " + string.Join(", ", rooms.Select(r => $"{r.what} {Gas.Name(r.room.Gas)} {r.room.Bar:0.00} bar")) + $" ({sw.ElapsedMilliseconds / (double)(i + 1):0.0} ms a tick)");
        }
        string report = $"GASYARD after {secs:0} s:\n" + string.Join("\n", rooms.Select((r, k) =>
            $"  {r.what}: {Gas.Name(r.room.Gas)} {r.room.Bar:0.00} / {r.room.MaxBar:0.0} bar, {r.room.Mol:0} mol = {r.room.Mol * Gas.MolarMass[Math.Max(1, r.room.Gas)]:0} kg" +
            (r.pumps.Count > 0 ? (pumpedAt[k] > 0 ? $" (pumped out and purged by {pumpedAt[k]:0} s)" : " (still pumping out the air)") : "")));
        foreach (var (x, z) in new[] { (15, Zy + 2), (27, Zy + 2), (14, Zy + 2), (18, Zy + 3) })
            if (BlockStates.entities.TryGetValue(At(x, 1, z).Key, out var de)) report += $"\n  {DEFS[de.BlockId].IdName} at {x}: {BEH[de.BlockId].Describe(de)}";
            else report += $"\n  pipe at {x}: carries {PipeContents.Describe(At(x, 1, z))}";
        return Finish(w.Folder, name, report, 10, Zy + 4, 18, 4, Zy + 9, false);
    }
}
