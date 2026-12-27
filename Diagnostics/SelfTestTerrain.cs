namespace CubePlanet;

public static partial class SelfTest
{
    // README, World generation: the terrain of the game's own Earth looked over (TerrainAudit). Run last (Run): the world changes under it.
    static void TerrainTest()
    {
        try
        {
            const double radius = 300000; const int sites = 60;
            {
                World.InitWorldData(radius, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; var l = TerrainAudit.Places(sites).AsParallel().Select(p => TerrainAudit.Look(p.b, p.f, p.x, p.z)).ToList();
                Check(l.Count == sites && l.Sum(s => s.Walls) == 0 && l.Count(s => s.Straight > 0) <= 1 && l.Sum(s => s.Steps) < 400 && l.Count(s => s.Lake > 100) >= 8, $"{sites} places on a planet of {radius / 1000:0} km: water standing against air {l.Sum(s => s.Walls)} blocks, steps of 5 blocks or more {l.Sum(s => s.Steps)}, dead straight ones {l.Sum(s => s.Straight)}; lakes or rivers at {l.Count(s => s.Lake > 100)} of them");
                // a lake from both sides of a tile's edge, and the same again after the caches were emptied
                var place = l.OrderByDescending(s => s.Lake).First(); var B = bands[place.Band]; float[] Levels() { var q = new List<float>(); for (int cz = place.Z >> 5; cz < (place.Z >> 5) + 10; cz++) for (int cx = place.X >> 5; cx < (place.X >> 5) + 10; cx++) { var c = ColsOf(B, place.F, cx, cz); q.AddRange(c.rs.Select(v => float.IsNaN(v) ? -1 : v)); q.AddRange(c.h); } return q.ToArray(); }
                var one = Levels(); ClearFeatCaches(); var two = Levels(); Check(one.SequenceEqual(two), $"the same ground and lakes when made again ({place.Lake} columns of water there)");
            }
        }
        finally { TestWorld(); }
    }
}
