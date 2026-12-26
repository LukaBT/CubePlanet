namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>Vessels built block by block with a player's clicks (PlayerBuild), assembled at their seats, and tried beside the ready-made ones: the same blocks, the same way round, and they do the same.</summary>
    static void ByHandTest()
    {
        double mult = EnergyRules.Mult; bool on = P.on, fly = P.fly, drops = Entities.DropsOn; var bar = PlayerInventory.Hotbar.ToArray(); int sel = PlayerInventory.Selected; var said = Console.Out; bool loud = Environment.GetEnvironmentVariable("SELFTEST_VERBOSE") != null;
        try
        {
            foreach (string[] some in new[] { new[] { "Car", "Helicopter", "Tandem Helicopter", "Jet", "Locomotive", "Wagon" }, new[] { "Lander", "Capsule Rocket", "Airship" }, new[] { "Motorboat", "Submarine" } })
            {
                if (!loud) Console.SetOut(TextWriter.Null); int bad; try { bad = DemoWorld.RunByHand(some); } finally { Console.SetOut(said); } Check(bad == 0, $"built by a player's clicks and tried beside the ready-made ones: {string.Join(", ", some)}{(bad == 0 ? ", all the same" : ": " + string.Join("; ", DemoWorld.HandFaults))}");
            }
            foreach (string n in new[] { "battery", "liquid_methane_tank", "crew_capsule" }) { int id = GameAssets.BlockReg.Id(n); Check(DEFS[id].State.Entity.Count > 0 && (DEFS[id].Vessel?.Tank is not { } t || Math.Abs(DEFS[id].State.Find("fill").DefNumber - t.Capacity) < .5), $"{DEFS[id].Name}: keeps what is in it{(DEFS[id].Vessel?.Tank != null ? ", and comes full" : "")}"); }
        }
        finally { P.on = on; P.fly = fly; P.ride = null; Entities.DropsOn = drops; Array.Copy(bar, PlayerInventory.Hotbar, bar.Length); PlayerInventory.Selected = sel; EnergyRules.Mult = mult; Pilot.V = null; Vessels.Clear(); GasRooms.Reset(); WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; }
    }
    /// <summary>Is every block of it joined to the rest face to face (what a player's click and assembly need, and what holds it together)? The blocks that are not.</summary>
    internal static List<(int x, int y, int z, int id)> Loose(Vessel v)
    {
        var all = v.Cells().Where(c => !LIQ[c.id]).Select(c => (c.x, c.y, c.z)).ToHashSet(); if (all.Count == 0) return new(); var seen = new HashSet<(int, int, int)>(); var q = new Queue<(int x, int y, int z)>(); var s = VesselPhysics.Get(v).Pod is { } p ? (p.x, p.y, p.z) : all.First(); if (!all.Contains(s)) s = all.First(); seen.Add(s); q.Enqueue(s); var nb = new List<(int x, int y, int z)>();
        while (q.Count > 0) { var c = q.Dequeue(); v.Around(c.x, c.y, c.z, nb); foreach (var n in nb) if (all.Contains(n) && seen.Add(n)) q.Enqueue(n); } return all.Where(c => !seen.Contains(c)).Select(c => (c.Item1, c.Item2, c.Item3, v.Get(c.Item1, c.Item2, c.Item3))).ToList();
    }
}
