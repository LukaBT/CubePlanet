using System.Diagnostics;

namespace CubePlanet;

/// <summary>
/// --benchlife (no window): the main thread's cost of living things near spawn: animals spawning, thinking and moving (Entities.Tick,
/// NaturalSpawn.Tick) and plant growth random ticks (BlockGrowth.Tick), 60 frames a second for 30 s after the land around spawn loaded;
/// also how many blocks growth changed (each change re-meshes a chunk) and how many animals there were.
/// </summary>
public static class LifeBench
{
    public static void Run(double secs)
    {
        World.InitWorldData(1200, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        P.on = false; World.Started = true; double dt = 1 / 60.0;
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < 12) { ChunkLoader.LoadStep(); ChunkMeshes.PublishGen(); ChunkLoader.frameNo++; Thread.Sleep(5); } // the land around spawn generates
        int loaded = chunks.Values.Count(c => c.d != null);
        double tEnt = 0, tSpawn = 0, tGrow = 0, worst = 0; var spikes = new List<string>(); int g2 = GC.CollectionCount(2), g0 = GC.CollectionCount(0); long ch0 = BlockGrowth.Changes; int dirtyMarks = 0; int frames = (int)(secs * 60);
        double Ms(long a) => (Stopwatch.GetTimestamp() - a) * 1000.0 / Stopwatch.Frequency;
        for (int fr = 0; fr < frames; fr++)
        {
            foreach (var c in chunks.Values) c.dirty = false;
            long a = Stopwatch.GetTimestamp(); Entities.Tick(dt); double e = Ms(a); tEnt += e;
            a = Stopwatch.GetTimestamp(); NaturalSpawn.Tick(dt); double s = Ms(a); tSpawn += s;
            a = Stopwatch.GetTimestamp(); BlockGrowth.Tick(dt); double g = Ms(a); tGrow += g;
            worst = Math.Max(worst, e + s + g); if (fr > 600 && e + s + g > 2 && spikes.Count < 8) spikes.Add($"frame {fr}: entities {e:0.0} spawn {s:0.0} growth {g:0.0} (gc0 {GC.CollectionCount(0) - g0} gc2 {GC.CollectionCount(2) - g2})");
            foreach (var c in chunks.Values) if (c.dirty) dirtyMarks++;
        }
        int animals = Entities.All.Count(x => x.Def.Behavior == "animal");
        Console.WriteLine($"BENCHLIFE {loaded} chunks loaded, {animals} animals ({string.Join(", ", Entities.All.Where(x => x.Def.Behavior == "animal").GroupBy(x => x.Def.IdName).Select(g => g.Key + " " + g.Count()))})");
        Console.WriteLine($"BENCHLIFE per frame: entities {tEnt / frames:0.000} ms, spawning {tSpawn / frames:0.000} ms, growth {tGrow / frames:0.000} ms, worst frame {worst:0.0} ms");
        { var sw2 = Stopwatch.StartNew(); int q = 0; for (int i = 0; i < 200; i++) q = MovingParts.BuildEntitiesOnly(); Console.WriteLine($"BENCHLIFE drawing: {q} quads for the entities, built in {sw2.Elapsed.TotalMilliseconds / 200:0.000} ms a frame (CPU)"); }
        foreach (var sp in spikes) Console.WriteLine("BENCHLIFE spike " + sp);
        Console.WriteLine($"BENCHLIFE growth kinds: died {BlockGrowth.ByKind[0]}, spread {BlockGrowth.ByKind[1]}, sprouted {BlockGrowth.ByKind[2]}, leaves {BlockGrowth.ByKind[3]}; water cells active {WaterSim.WAct.Count}");
        Console.WriteLine($"BENCHLIFE growth changed {BlockGrowth.Changes - ch0} blocks in {secs} s; {dirtyMarks} chunk re-mesh requests ({dirtyMarks / secs:0.0} a second)");
    }
}
