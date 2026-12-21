namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// Trips of several flights (TripPilot), by the same calls as the flight computer's buttons: from an orbit round Earth to Phobos (to Mars, then
    /// to a moon nothing can orbit: it stops beside it); then from there to the Moon (away from Phobos round Mars, back to Earth, out to the Moon).
    /// Each flight works out the next from where the last left it, its worlds change on the way, and the trip says beforehand what it costs.
    /// </summary>
    static void TripTest()
    {
        string root = WorldSave.Root; bool wasOn = P.on, loud = Environment.GetEnvironmentVariable("SELFTEST_VERBOSE") != null; string dir = Path.Combine(Path.GetTempPath(), "cubeplanet_selftest_tripsall_" + Environment.ProcessId); Travel.Headless = true; MoonPilot.Loud = loud;
        var pockets = (PlayerInventory.Hotbar.ToArray(), PlayerInventory.Main.ToArray()); Array.Clear(PlayerInventory.Hotbar); Array.Clear(PlayerInventory.Main);
        try
        {
            World.InitWorldData(300000, 1337, 3); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); if (Directory.Exists(dir)) Directory.Delete(dir, true);
            WorldSave.Home = WorldSave.Current = dir; WorldSave.CurrentName = "trips"; WorldSave.HomeBody = "Earth"; var ship = TripShip(100000, DemoWorld.StarshipShipProp); int id = ship.Id; for (int i = 0; i < 50; i++) VesselPhysics.Tick(.1);
            // ---- the bodies one can go to: every planet and small body of the Sun's, with their moons
            var sys = TripPilot.System(); int moons = sys.Sum(s => s.moons.Count);
            Check(sys.Any(s => s.planet.Name == "Jupiter" && s.moons.Count >= 4) && sys.Any(s => s.planet.Name == "Mars" && s.moons.Any(m => m.Name == "Phobos")) && TripPilot.Find("Phobos")?.IsMoon == true, $"the Sun's system to fly in: {sys.Count} planets and small bodies, {moons} moons");
            double Fly(int most)
            {
                double t = 0;
                for (int i = 0; i < most && TripPilot.V != null; i++)
                {
                    double dt = Math.Clamp(Math.Min(Math.Min(MoonPilot.MaxDt, OrbitAutopilot.MaxDt), Math.Min(TripPilot.MaxDt, AirlessPilot.MaxDt)), .1, 1666);
                    Sky.Pass(0, Sky.Out(ship.ToWorld(ship.CoM).Len)); VesselPhysics.Tick(dt); t += dt; if (Travel.Check()) ship = Vessels.ById(id) ?? ship;
                }
                return t;
            }
            // ---- to Phobos: two flights
            double have = LaunchAutopilot.DvLeft(ship, true); string first = Environment.GetEnvironmentVariable("CP_TRIPTO") ?? "Phobos"; var plan = TripPilot.Look(ship, TripPilot.Find(first), have);
            string legs = string.Join(", ", plan.Legs.Select(l => $"{l.To} {l.Dv:0}"));
            Check(plan.Ok && plan.Legs.Count == 2 && (first != "Phobos" || plan.Legs[0].To == "Mars" && plan.Legs[1].To == "Phobos") && plan.Dv * (1 + TripPilot.Reserve) <= have, $"a trip from round Earth to {first}: {plan.Legs.Count} flights ({legs} m/s), about {plan.Dv:0} of the {have:0} m/s it has{(plan.Ok ? "" : ": " + plan.Why)}");
            bool off = TripPilot.Start(ship, TripPilot.Find(first), out string why);
            { // (saved and read again, as when the world is: the same trip, at the same flight)
                var js = TripPilot.Save(); string was = js?.ToJsonString(); TripPilot.Load(js); bool same = TripPilot.V == ship && TripPilot.Save()?.ToJsonString() == was && TripPilot.Trip.Legs.Count == plan.Legs.Count;
                Check(off && same, $"a trip saved and read again is the same: {was?.Length ?? 0} characters, flight {TripPilot.At + 1} of {TripPilot.Trip?.Legs.Count ?? 0}");
            }
            double took = Fly(200000); ship = Vessels.ById(id) ?? ship; double used = have - LaunchAutopilot.DvLeft(ship, true);
            if (loud || TripPilot.State.StartsWith("TRIP FAILED")) foreach (var l in TripPilot.Log) Console.WriteLine("  TRIPTEST " + l);
            Check(off && World.Planet.Name == first && TripPilot.State.StartsWith("ARRIVED") && used < plan.Dv * (1 + TripPilot.Reserve), $"flown: at {World.Planet.Name} ({TripPilot.State}) after {took / 86400:0} days, {used:0} m/s spent ({plan.Dv:0} said, {plan.Dv * (1 + TripPilot.Reserve):0} with what it keeps in hand){(off ? "" : ": " + why)}");
            if (World.Planet.Name != "Phobos") return; // (CP_TRIPTO: another first trip, to try)
            // ---- from beside Phobos to the Moon: three flights (away round Mars, to Earth, out to the Moon); what it says it costs
            var back = TripPilot.Look(ship, TripPilot.Find("Moon"), 1e6); string legs2 = string.Join(", ", back.Legs.Select(l => $"{l.To} {l.Dv:0}"));
            Check(back.Ok && back.Legs.Count == 3 && back.Legs[0].To == "Mars" && back.Legs[0].Back && back.Legs[1].To == "Earth" && back.Legs[2].To == "Moon" && back.Legs.All(l => l.Dv > 0 && l.Dv < 20000),
                $"from Phobos to the Moon: {back.Legs.Count} flights ({legs2} m/s), about {back.Dv:0} m/s{(back.Ok ? "" : ": " + back.Why)}");
            var none = TripPilot.Look(ship, TripPilot.Find("Moon"), 100);
            Check(!none.Ok && none.Why.Contains("SHORT"), $"with 100 m/s it says so: {none.Why}");
        }
        finally
        {
            pockets.Item1.CopyTo(PlayerInventory.Hotbar, 0); pockets.Item2.CopyTo(PlayerInventory.Main, 0); if (Pilot.Seated) Pilot.Leave(); TripPilot.Abort(); MoonPilot.Abort(); OrbitAutopilot.Abort(); Travel.Headless = false; WorldSave.ResetWorldState(); WorldSave.Current = WorldSave.Home = null; WorldSave.Root = root;
            P.on = wasOn; P.ride = null; P.space = P.fly = false; P.vel = P.vh = new V3(); P.vu = 0; World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; try { Directory.Delete(dir, true); } catch { }
        }
    }
}
