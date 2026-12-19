namespace CubePlanet;

/// <summary>
/// --benchworld NAME [--benchticks N]: loads a saved world headless (the chunks of all its machines), runs N machine ticks (0.1 s each, the
/// way the game does) and prints the average and worst tick, the split between the parts of a tick, and the machine types that cost most.
/// </summary>
public static class WorldBench
{
    public static int Run(string name, int ticks)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name);
        if (w == null) { Console.WriteLine($"BENCHWORLD no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        WorldSave.LoadInto(w.Folder);
        // load the chunks the machines are in (in the game the ones around the player are loaded)
        foreach (var e in BlockStates.entities.Values.ToArray())
        {
            var p = e.Pos; long k = ck(p.B, p.F, p.X >> 5, p.Y >> 5, p.Z >> 5);
            if (!chunks.TryGetValue(k, out var ch)) { ch = new Chunk { key = k, band = p.B, face = p.F, cx = p.X >> 5, cy = p.Y >> 5, cz = p.Z >> 5 }; AddChunk(ch); }
            ChunkGenerator.Ensure(ch);
        }
        Console.WriteLine($"BENCHWORLD '{name}': {BlockStates.entities.Count} block entities, {chunks.Count} chunks");
        double F = System.Diagnostics.Stopwatch.Frequency / 1000.0;
        for (int i = 0; i < 20; i++) { BlockActions.Tick(.1); WaterSim.WaterTick(.1); } // warm up (networks are built on the first tick)
        Array.Clear(BlockActions.Prof); Array.Clear(EnergyNet.PP); var times = new List<double>();
        for (int i = 0; i < ticks; i++)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            BlockActions.Tick(.1); WaterSim.WaterTick(.1);
            times.Add((System.Diagnostics.Stopwatch.GetTimestamp() - t0) / F);
        }
        var s = times.OrderBy(x => x).ToList();
        Console.WriteLine($"BENCHWORLD tick: avg {times.Average():0.00} ms, median {s[s.Count / 2]:0.00} ms, worst {s[^1]:0.00} ms; " +
                          $"tanks {BlockActions.Prof[0] / F / ticks:0.00}, rotation {BlockActions.Prof[1] / F / ticks:0.00}, energy networks {BlockActions.Prof[2] / F / ticks:0.00} " +
                          $"(plan/solve/settle inside), block ticks {BlockActions.Prof[3] / F / ticks:0.00} ms; {EnergyNet.LastNetworks} networks");
        Console.WriteLine($"  energy: plan {EnergyNet.PP[0] / F / ticks:0.00}, solve {EnergyNet.PP[1] / F / ticks:0.00}, cable loads {EnergyNet.PP[2] / F / ticks:0.00}, settle {EnergyNet.PP[3] / F / ticks:0.00} ms");
        // the same with a timer per machine type (the timers add some cost of their own)
        EnergyNet.TypeProf = new();
        for (int i = 0; i < ticks; i++) { BlockActions.Tick(.1); WaterSim.WaterTick(.1); }
        foreach (var (what, t) in EnergyNet.TypeProf.OrderByDescending(kv => kv.Value).Take(14))
            Console.WriteLine($"  {what,-34} {t / F / ticks:0.000} ms a tick");
        EnergyNet.TypeProf = null;
        Console.WriteLine($"  rooms: edits {GasRooms.TickProf[0] / F / ticks:0.000}, leaks {GasRooms.TickProf[1] / F / ticks:0.000}, heat {GasRooms.TickProf[2] / F / ticks:0.000}, once a second {GasRooms.TickProf[3] / F / ticks:0.000}, fills {GasRooms.TickProf[4] / F / ticks:0.000} ms a tick");
        foreach (var r in GasRooms.All.Values.Take(12)) Console.WriteLine($"  room at {r.Valve}: {r.Describe()}"); // sealed rooms and old tanks as they loaded
        return 0;
    }
}
