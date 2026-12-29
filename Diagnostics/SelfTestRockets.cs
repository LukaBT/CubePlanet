namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// The crew rockets (VESSELS.md section 71): the Moon Rocket's stages let go one after the other, the pod's side always the pilot's, the lander left standing in its tube; then both rockets flown from the pad by
    /// the autopilots alone: the Crew Rocket into orbit and home under parachutes, the Moon Rocket to the Moon with its lander down, up again and docked, and home.
    /// </summary>
    static void RocketsTest()
    {
        double mult = EnergyRules.Mult; bool wasOn = P.on, loud = Environment.GetEnvironmentVariable("SELFTEST_VERBOSE") != null; V3 up = new(0, 1, 0), ex = new(1, 0, 0), ez = new(0, 0, 1);
        try
        {
            // ---- the stages, in empty space
            World.InitWorldData(0, 0, Universe.Find("Earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); Vessels.Clear(); P.on = false; Travel.Headless = true;
            var b = DemoWorld.BuildCrewRocket(true, up * (World.R + 150000), ex, up, ez, out string rep); if (b is not { } r) { Check(false, "the Moon Rocket builds: " + rep); return; }
            var v = r.V; v.Asleep = false; Pilot.Sit(v, r.Pod.x, r.Pod.y + 1, r.Pod.z); int whole = v.Count; double mass = v.Mass; var steps = new List<string>(); bool kept = true;
            void Drop(Vessel of) { VesselSplit.Drop(of); for (int i = 0; i < 20; i++) VesselPhysics.Tick(.05); }
            for (int i = 0; i < 3; i++) { Drop(Pilot.V); kept &= DemoWorld.Mission.Has(Pilot.V, "crew_capsule"); steps.Add($"{Pilot.V.Mass / 1000:0.0} t"); }
            var bay = DemoWorld.Mission.With("lander_cabin"); int all = Vessels.All.Sum(o => o.Count), gone = whole - all; // (each decoupler that fired is still there, or it is not: never a block of the rest)
            Check(kept && VesselPhysics.Get(Pilot.V).Decouplers.Count == 0 && Vessels.All.Count == 4 && gone >= 0 && gone <= 18, $"the Moon Rocket ({mass / 1000:0} t, {whole} blocks) lets go its first stage, its second and its service module, the pilot always on the pod's side: {string.Join(", ", steps)}; {Vessels.All.Count} parts, {gone} decouplers used up");
            Check(bay != null && DemoWorld.Mission.Has(bay, "rocket_engine"), $"the lander stays in its tube on the second stage ({(bay == null ? "none" : bay.Name)})");
            // ---- its legs: out to the side, then down; in again they leave nothing behind
            DemoWorld.LetLanderGo(bay); var lander = DemoWorld.Mission.With("lander_cabin"); int before = lander.Count, folded = lander.Cells().Max(c => Math.Abs(c.x)), n = LandingLegBehavior.SetAll(lander, true), wide = lander.Cells().Max(c => Math.Abs(c.x)), low = lander.MinY, n2 = LandingLegBehavior.SetAll(lander, false);
            Check(!lander.Name.EndsWith(" part") && Vessels.All.Count(o => o != lander && DemoWorld.Mission.Has(o, "rocket_engine")) == 1 && !DemoWorld.Mission.Has(lander, "rocket_engine") && n == 4 && n2 == 4 && wide > folded && lander.Count == before, $"released, the lander is a vessel of its own ({lander.Name}); its {n} legs come out {wide - folded} m beyond its sides (half-width {folded} to {wide}) and go in again without a trace");
            Pilot.Leave();
            // ---- flown
            foreach (bool moon in new[] { false, true })
            {
                DemoWorld.Mission.Story.Clear(); DemoWorld.Mission.Loud = loud; bool ok = DemoWorld.RunMoonMission(moon) == 0; var story = DemoWorld.Mission.Story; var ship = Pilot.V; string last = story.LastOrDefault() ?? "nothing"; double km = CapsuleReturn.Off / 1000;
                if (!ok && !loud) foreach (string s in story) Console.WriteLine("  ROCKETSTEST " + s);
                Check(ok, $"the {(moon ? "Moon" : "Crew")} Rocket flown by its autopilots, {story.Count} steps: {last}");
                Check(ok && ship != null && DemoWorld.Mission.Has(ship, "crew_capsule") && km < 8 && CapsuleReturn.Touch < 9, $"its pod came down {km:0.0} km from the place it chose, at {CapsuleReturn.Touch:0.0} m/s, whole"); if (Pilot.Seated) Pilot.Leave();
            }
            // ---- what it refuses: no air there, no parachutes, on the ground
            Check(!CapsuleReturn.Look(v).Ok, $"on the ground it says so: {CapsuleReturn.Look(DemoWorld.Mission.With("crew_capsule")).Why}");
        }
        finally
        {
            EnergyRules.Mult = mult; DemoWorld.Mission.Loud = true; if (Pilot.Seated) Pilot.Leave(); CapsuleReturn.Abort(); MoonPilot.Abort(); OrbitAutopilot.Abort(); LaunchAutopilot.Abort(); Travel.Headless = false; WorldSave.ResetWorldState(); WorldSave.Current = WorldSave.Home = null; Vessels.Clear(); GasRooms.Reset();
            P.on = wasOn; P.ride = null; P.space = P.fly = false; P.vel = P.vh = new V3(); P.vu = 0; World.chunks.Clear(); World.chunkMap.Clear(); TestWorld();
        }
    }
}
