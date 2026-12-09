namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// Blocks cut loose from a big vessel (the game froze when a player dug round a floor plate of the big ring station): only the piece that
    /// came off leaves, not the vessel's other loose bits (a pitched roof's stairs touch only at their edges); the piece is as big as it is
    /// (a ring piece's bounds are its own place, not the whole ring); the next steps stay quick with it touching the vessel.
    /// </summary>
    static void BreakOffTest()
    {
        int stone = GameAssets.BlockReg.Id("stone");
        V3 far = new V3(0, 3e7, 0); V3 gUni = new();
        VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = p => gUni; VesselPhysics.MuOverride = null;
        bool dropsWas = Entities.DropsOn, onWas = PlayerPhysics.P.on; Entities.DropsOn = false; PlayerPhysics.P.on = false;
        try
        {
            // ---- a deck of 240 x 240 stone (more than a fill takes for the main body) with a loose block over it; a stone dug round
            Vessels.Clear();
            var v = new Vessel { Name = "Deck", Asleep = false, Sas = false, Ex = new V3(1, 0, 0), Ey = new V3(0, 1, 0), Ez = new V3(0, 0, 1), Pos = far };
            for (int x = 0; x < 240; x++) for (int z = 0; z < 240; z++) v.Set(x, 0, z, stone);
            v.Set(10, 3, 10, stone); // touching nothing (a demo's roof stair): it stays a part of the deck
            Vessels.Add(v);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (var (x, z) in new[] { (119, 120), (121, 120), (120, 119), (120, 121) }) VesselEditing.Break(v, x, 0, z);
            double ms = sw.Elapsed.TotalMilliseconds;
            var piece = Vessels.All.FirstOrDefault(q => q != v);
            Check(Vessels.All.Count == 2 && piece != null && piece.Count == 1 && piece.Get(120, 0, 120) == stone && v.Get(10, 3, 10) == stone && piece.BoundsRadius < 2 && ms < 1000,
                  $"a stone dug round in a 57,600-block deck goes off alone ({Vessels.All.Count} vessels, the piece {piece?.Count} block(s), {piece?.BoundsRadius:0.0} m round), the deck's loose block stays ({DEFS[v.Get(10, 3, 10)]?.Name}); {ms:0} ms");

            // ---- a ring's floor band (radius 60, 11 wide): a plate dug round goes off as a piece with the ring's cells, its bounds its own place
            Vessels.Clear();
            var rb = new RingBand(60, 4, 11);
            var r = new Vessel { Name = "Ring", Asleep = false, Sas = false, Ring = rb, Ex = new V3(1, 0, 0), Ey = new V3(0, 1, 0), Ez = new V3(0, 0, 1), Pos = far };
            for (int i = 0; i < rb.N; i++) for (int k = 0; k < rb.W; k++) r.Set(Vessel.RX + i, 0, k, stone);
            Vessels.Add(r); r.AngVel = new V3(0, 0, .3);
            int ci = Vessel.RX + 50;
            foreach (var (di, dk) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) }) VesselEditing.Break(r, ci + di, 0, 5 + dk);
            var rp = Vessels.All.FirstOrDefault(q => q != r);
            sw.Restart(); for (int i = 0; i < 30; i++) VesselPhysics.Tick(1 / 60.0); double stepMs = sw.Elapsed.TotalMilliseconds;
            Check(Vessels.All.Count == 2 && rp != null && rp.Count == 1 && rp.Ring != null && rp.BoundsRadius < 3.5 && r.BoundsRadius > 55 && stepMs < 500,
                  $"a ring plate dug round goes off alone ({Vessels.All.Count} vessels): {rp?.BoundsRadius:0.0} m round (the ring {r.BoundsRadius:0} m), half a second of steps beside it in {stepMs:0} ms");
        }
        finally
        {
            Vessels.Clear(); Entities.DropsOn = dropsWas; PlayerPhysics.P.on = onWas;
            VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
}
