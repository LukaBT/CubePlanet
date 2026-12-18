namespace CubePlanet;

public static partial class SelfTest
{
    // README, World generation: the terrain of a planet of the game's own size looked over (TerrainAudit), version 1 (worlds made before) against
    // version 2. Run last (Run): the world changes under it.
    static void TerrainTest()
    {
        try
        {
            List<TerrainAudit.Site> Over(double radius, int version, int sites) { World.InitWorldData(radius, 1337, version); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; return TerrainAudit.Places(sites).AsParallel().Select(p => TerrainAudit.Look(p.b, p.f, p.x, p.z)).ToList(); }
            var old = Over(300000, 1, 60); var now = Over(300000, 2, 60);
            Check(old.Sum(s => s.Walls) > 0 && now.Sum(s => s.Walls) == 0 && now.Sum(s => s.Straight) == 0 && now.Sum(s => s.Steps) * 5 < old.Sum(s => s.Steps) && now.Count(s => s.Lake > 100) >= 8,
                  $"60 places on the 300 km planet, terrain version 1 and 2: water standing against air {old.Sum(s => s.Walls)} and {now.Sum(s => s.Walls)} blocks, steps of 5 blocks or more {old.Sum(s => s.Steps)} and {now.Sum(s => s.Steps)}, dead straight ones {old.Sum(s => s.Straight)} and {now.Sum(s => s.Straight)}; lakes at {now.Count(s => s.Lake > 100)} of them");
            // a lake from both sides of a tile's edge, and the same again after the caches were emptied
            World.InitWorldData(300000, 1337, 2); var place = now.OrderByDescending(s => s.Lake).First(); var B = bands[place.Band]; float[] Levels() { var l = new List<float>(); for (int cz = place.Z >> 5; cz < (place.Z >> 5) + 10; cz++) for (int cx = place.X >> 5; cx < (place.X >> 5) + 10; cx++) { var c = ColsOf(B, place.F, cx, cz); l.AddRange(c.rs.Select(v => float.IsNaN(v) ? -1 : v)); l.AddRange(c.h); } return l.ToArray(); }
            var one = Levels(); ClearFeatCaches(); var two = Levels(); Check(one.SequenceEqual(two), $"the same ground and lakes when made again ({place.Lake} columns of water there)");
            // what a world is saved with is what it is loaded with; one saved before there were versions has the first
            Check(WorldSave.TerrainOf(System.Text.Json.Nodes.JsonNode.Parse("{\"seed\":1}")) == 1 && WorldSave.TerrainOf(System.Text.Json.Nodes.JsonNode.Parse("{\"terrain\":2}")) == 2, "a world saved before there were terrain versions keeps the first; a new one has its own written down");
        }
        finally { World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; }
    }
}
