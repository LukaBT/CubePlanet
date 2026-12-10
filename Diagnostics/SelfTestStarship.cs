namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// The Starship's staging (VESSELS.md section 26): the demo Starship in orbit, a little propellant in each stage. The decoupler on the
    /// hull's axis is a hull cut (its plane between the hot-staging ring's two layers); the booster's and the ship's engines are in two
    /// stages and two fuel systems (neither reaches the other's tanks); the first stage lights the 33 booster engines only; the second cuts
    /// the whole hull at the plane: two vessels, every cell of each on its side of it, the mass kept, the booster's skin ending at its top and
    /// the ship keeping the rest with its pod and its tanks' liquid (a new vessel: the booster has more cells), its 6 engines lit on its own tanks.
    /// </summary>
    static void StarshipStageTest()
    {
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        bool onWas = P.on, dropsWas = Entities.DropsOn; P.on = false; Entities.DropsOn = false;
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = p => p * (-gm / Math.Pow(p.Len, 3)); VesselPhysics.MuOverride = gm;
        try
        {
            Vessels.Clear(); GasRooms.Reset();
            V3 ey = M.Nrm(face), ez = M.Cross(along, ey);
            var ss = DemoWorld.BuildStarship(face, along, ey, ez, 60000, 40000, 0, out string rep);
            if (ss == null) { Check(false, "the demo Starship builds: " + rep); return; }
            ss.Asleep = false; ss.Vel = along * Math.Sqrt(gm / ss.ToWorld(ss.CoM).Len);
            int ring = DemoWorld.SsY0 + DemoWorld.SsBoosterTop;
            var inf = VesselPhysics.Get(ss); var cuts = VesselPhysics.HullCuts(ss, inf.Decouplers);
            var bEng = inf.Engines.Where(e => !e.D.Rcs && e.Y < ring).ToList(); var sEng = inf.Engines.Where(e => !e.D.Rcs && e.Y > ring).ToList();
            var bPorts = inf.FuelPorts.Where(p => p.y < ring).Select(p => p.g).ToHashSet(); var sPorts = inf.FuelPorts.Where(p => p.y > ring).Select(p => p.g).ToHashSet();
            bool apart = bEng.All(e => e.Fuel.Any(bPorts.Contains) && !e.Fuel.Any(sPorts.Contains)) && sEng.All(e => e.Fuel.Any(sPorts.Contains) && !e.Fuel.Any(bPorts.Contains));
            bool stages = bEng.Select(e => e.Seg).Distinct().Count() == 1 && sEng.Select(e => e.Seg).Distinct().Count() == 1 && bEng[0].Seg != sEng[0].Seg;
            Check(cuts.Count == 1 && cuts[0] == ring + 1 && bEng.Count == 33 && sEng.Count == 6 && apart && stages,
                  $"the Starship's decoupler is a hull cut (planes {string.Join(", ", cuts)}, wanted {ring + 1}); {bEng.Count} booster and {sEng.Count} ship engines in two stages ({stages}) and two fuel systems ({apart}); {rep}");

            double m0 = ss.Mass; int n0 = ss.Count, w0 = ss.Ring?.W ?? -1; var pod = DemoWorld.StarshipPod;
            string s1 = VesselSplit.Stage(ss); int lit1 = ss.Engines.Count;
            bool lowOnly = ss.Engines.All(k => Vessel.Unkey(k).y < ring);
            string s2 = VesselSplit.Stage(ss);
            var parts = Vessels.All.ToList(); var ship = parts.FirstOrDefault(p => p.Get(pod.x, pod.y, pod.z) == GameAssets.BlockReg.Id("command_pod")); var booster = parts.FirstOrDefault(p => p != ship);
            bool sides = ship != null && booster != null && parts.Count == 2
                && booster.Cells().All(c => VesselPhysics.BelowCut(booster, c.x, c.y, c.z, ring + 1)) && ship.Cells().All(c => !VesselPhysics.BelowCut(ship, c.x, c.y, c.z, ring + 1));
            double dm = ship == null || booster == null ? double.NaN : ship.Mass + booster.Mass - m0;
            string s3 = ship == null ? "" : VesselSplit.Stage(ship); VesselPhysics.Tick(.1); // (the autopilot lights the pod's part; a step forms its tanks again)
            int shipLit = ship?.Engines.Count ?? 0; double dvShip = ship == null ? 0 : LaunchAutopilot.DvLeft(ship);
            Check(lit1 == 33 && lowOnly && sides && Math.Abs(dm) < 1 && ship.Count + booster.Count == n0 && booster.Ring is { Hull: true } br && br.W == DemoWorld.SsBoosterTop + 1
                  && ship.Ring is { Hull: true } sr && sr.W == w0 && shipLit == 6 && dvShip > 100,
                  $"stage 1 ({s1}): {lit1} engines lit, all the booster's ({lowOnly}); stage 2 ({s2}): {parts.Count} vessels, each on its side of the cut ({sides}), mass kept ({dm:0.000} kg), " +
                  $"{booster?.Count} + {ship?.Count} of {n0} cells; the booster's skin ends at {booster?.Ring?.W} (its top {DemoWorld.SsBoosterTop + 1}), the ship's at {ship?.Ring?.W} (the whole hull's {w0}); the ship (with its pod; {s3}) {shipLit} engines lit, {dvShip:0} m/s in its own tanks");
        }
        finally
        {
            Vessels.Clear(); GasRooms.Reset(); P.on = onWas; Entities.DropsOn = dropsWas;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
}
