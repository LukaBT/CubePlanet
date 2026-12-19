namespace CubePlanet;

/// <summary>
/// --watchanimals NAME [--days N] (no window): loads a saved world, loads the land around its animals and lets them live N game days in
/// game time (nothing is saved). Reports per kind how often they got thirsty, found water or not, drank, ate, and how many died of
/// thirst or hunger: do the animals of that world really find food and water where they are?
/// </summary>
public static class AnimalWatch
{
    public static int Run(string name, double days)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name);
        if (w == null) { Console.WriteLine($"WATCH no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        WorldSave.LoadInto(w.Folder); World.Started = true; PlayerPhysics.P.on = false;
        var animals = Entities.All.Where(e => e.Def.Behavior == "animal" && e.Def.Needs != null).ToList();
        // the land around every animal (2 chunks each way, 1 up / down), as if the player stood there
        foreach (var e in animals)
        {
            if (!BlockPos.TryAt(e.Pos.X, e.Pos.Y, e.Pos.Z, out var p) || p.Core) continue;
            for (int dy = -1; dy <= 1; dy++) for (int dz = -2; dz <= 2; dz++) for (int dx = -2; dx <= 2; dx++)
                    {
                        long k = ck(p.B, p.F, (p.X >> 5) + dx, (p.Y >> 5) + dy, (p.Z >> 5) + dz);
                        if (!chunks.TryGetValue(k, out var ch)) { ch = new Chunk { key = k, band = p.B, face = p.F, cx = (p.X >> 5) + dx, cy = (p.Y >> 5) + dy, cz = (p.Z >> 5) + dz }; AddChunk(ch); }
                        ChunkGenerator.Ensure(ch); ch.built = true;
                    }
        }
        Console.WriteLine($"WATCH '{name}': {animals.Count} animals with needs, {chunks.Count} chunks loaded; {days} game days of {Settings.SET.day:0} s");
        string State() => string.Join(", ", animals.Where(e => !e.Removed).GroupBy(e => e.Def.IdName).Select(g =>
            $"{g.Key} {g.Count()} (water {g.Average(e => AnimalBehavior.WaterFrac(e)) * 100:0}%, food {g.Average(e => AnimalBehavior.FoodFrac(e)) * 100:0}%)"));
        Console.WriteLine("WATCH start: " + State());
        // what is really there: the nearest food / water block on the ground's surface within 48 blocks (every column)
        foreach (var grp in animals.GroupBy(e => e.Def.IdName))
        {
            var near = new List<string>();
            foreach (var e in grp.Take(4))
            {
                var nd = e.Def.Needs; double bf = 99, bw = 99; var kinds = new Dictionary<string, int>();
                if (!BlockPos.TryAt(e.Pos.X, e.Pos.Y + 0, e.Pos.Z, out var here)) continue;
                for (int dz = -48; dz <= 48; dz++) for (int dx = -48; dx <= 48; dx++)
                    {
                        if (!here.TryOffset(dx, 10, dz, out var q)) continue;
                        for (int dy = 10; dy >= -20 && q.Loaded; dy--)
                        {
                            int id = q.Id;
                            if (nd.FoodBlocks.ContainsKey(id)) { bf = Math.Min(bf, Math.Sqrt(dx * dx + dz * dz)); kinds[BN[id]] = kinds.GetValueOrDefault(BN[id]) + 1; break; }
                            if (nd.DrinkBlocks.ContainsKey(id)) { bw = Math.Min(bw, Math.Sqrt(dx * dx + dz * dz)); break; }
                            if (id != 0 && SPC[id] == 0 && !LEAFS[id]) { kinds["(" + BN[id] + ")"] = kinds.GetValueOrDefault("(" + BN[id] + ")") + 1; break; }
                            if (!q.TryOffset(0, -1, 0, out q)) break;
                        }
                    }
                near.Add($"food {(bf > 98 ? "none" : bf.ToString("0"))} / water {(bw > 98 ? "none" : bw.ToString("0"))} blocks [{string.Join(" ", kinds.OrderByDescending(k => k.Value).Take(4).Select(k => k.Key + " " + k.Value))}]");
            }
            Console.WriteLine($"WATCH around {grp.Key}: " + string.Join("; ", near));
        }
        AnimalBehavior.Stats.Clear();
        double secs = days * Settings.SET.day;
        for (double t = 0; t < secs; t += .05) { Entities.Tick(.05); WaterSim.WaterTick(.05); }
        Console.WriteLine("WATCH end:   " + State());
        foreach (var (kind, s) in AnimalBehavior.Stats.OrderBy(k => k.Key))
            Console.WriteLine($"WATCH {kind}: thirsty looks {s[0]}, water found {s[1]}, not found {s[2]}, drank {s[3]} times ({s[4]} units taken from the world), ate {s[5]} times, died of thirst {s[6]}, of hunger {s[7]}");
        return 0;
    }
}
