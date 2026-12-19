namespace CubePlanet;

/// <summary>
/// --vesselprof WORLD [Vessel=throttle ...]: what each awake vessel of a saved world costs (ms for each 0.02 s step, part by part), and which are
/// still awake after 20 s though nothing moves them. No window, nothing saved.
/// </summary>
public static class VesselProf
{
    public static int Run(string name, string[] set)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name); if (w == null) { Console.WriteLine($"VESSELPROF no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder); World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        WorldSave.LoadInto(w.Folder); World.Started = true; Pilot.Leave();
        foreach (var s in set) { var kv = s.Split('='); if (Vessels.All.FirstOrDefault(v => v.Name == kv[0]) is { } v) { v.Throttle = double.Parse(kv[1], System.Globalization.CultureInfo.InvariantCulture); v.Asleep = false; } }
        double f = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        for (int k = 0; k < 100; k++) { BlockActions.Tick(.02); VesselPhysics.Tick(.02); } // (warm)
        var names = Vessels.All.Where(v => !v.Asleep).ToList(); Console.WriteLine($"VESSELPROF {name}: {Vessels.All.Count} vessels, {names.Count} awake");
        foreach (var v in names)
        {
            if (!Vessels.All.Contains(v) || v.Asleep) continue; V3 p0 = v.Pos; VesselPhysics.Sections = new(); long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); int n = 0;
            for (; n < 100 && !v.Asleep && Vessels.All.Contains(v); n++) VesselPhysics.StepOnce(v, VesselPhysics.Step);
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * f / Math.Max(1, n);
            Console.WriteLine($"VESSELPROF {v.Name} ({v.Count} blocks, throttle {v.Throttle:0.00}, {v.Vel.Len:0.00} m/s, moved {(v.Pos - p0).Len:0.000} m): {ms:0.000} ms a step: " + string.Join(", ", VesselPhysics.Sections.OrderByDescending(q => q.Value).Take(6).Select(q => $"{q.Key} {q.Value * f / Math.Max(1, n):0.000}")));
        }
        VesselPhysics.Sections = null; long t1 = System.Diagnostics.Stopwatch.GetTimestamp(); for (int k = 0; k < 1000; k++) { BlockActions.Tick(.02); VesselPhysics.Tick(.02); }
        Console.WriteLine($"VESSELPROF 20 s of game: {(System.Diagnostics.Stopwatch.GetTimestamp() - t1) * f / 1000:0.000} ms for each 0.02 s; awake after: {string.Join(", ", Vessels.All.Where(v => !v.Asleep).Select(v => $"{v.Name} ({v.Vel.Len:0.00} m/s, throttle {v.Throttle:0.00})"))}");
        return 0;
    }
}
