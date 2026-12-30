namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>Side boosters that fly home (BoosterReturn, VESSELS.md section 82).</summary>
    static void BoosterHomeTest()
    {
        bool wasOn = P.on, padWas = LandingAutopilot.HasPad; V3 homeWas = LandingAutopilot.Home; double mult = Reentry.Mult; bool talk = Environment.GetEnvironmentVariable("SELFTEST_VERBOSE") != null;
        try
        {
            World.InitWorldData(0, 0, Universe.Find("Earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); Vessels.Clear(); P.on = false; Orrery.Season(false); OtherDay(); Reentry.Mult = Reentry.LifeSize; LandingAutopilot.Pads.Clear();
            LandingSite.Spot spot = null; for (int i = 0; i < 400; i++) { spot = LandingSite.Find(.03 + .004 * (i % 60), i * .37); if (spot.Ok && spot.Rough < 1 && spot.Alt > 3) break; }
            if (talk && Weather.Any) Console.WriteLine($"  WIND at its place, each 80 s: " + string.Join(", ", Enumerable.Range(0, 7).Select(i => { var w = Weather.At(spot.Top, Orrery.Hours + i * 80 * Orrery.HoursPerSecond); return $"{w.Wind.Len:0.0} from {Kinetics.From(w.Wind, spot.Top)}"; })));
            Vessel Rocket(int n, bool home) { Vessels.Clear(); BoosterReturn.Load(null); V3 ey = M.Nrm(spot.Top), ex = M.Nrm(M.Cross(ey, new V3(0, 0, 1))); var v = DemoWorld.BuildBoosterRocket("Rocket", n, spot.Top + ey * .02 - (ex + M.Cross(ex, ey)) * .5, ex, ey, M.Cross(ex, ey), home); Vessels.Add(v); v.RefreshContents(); VesselPhysics.WeighTanks(v); v.Asleep = false; for (int i = 0; i < 100; i++) VesselPhysics.Tick(.05); return v; }
            foreach (var (n, feed) in new[] { (2, false), (2, true), (4, false) })
            {
                var v = Rocket(n, true); v.BoostersFeed = feed; var fd = FlightData.Make(v, null, false); double have = fd.Dv; bool go = LaunchAutopilot.StartToOrbit(v, new OrbitPlan.Goal { Peri = 100000, Apo = 100000 }, out string why); double t = 0, gone = -1; string how = ""; List<Vessel> off = new(); List<string> logs = new(); var sw = System.Diagnostics.Stopwatch.StartNew(); double tb = 0;
                while (go && t < 9000 && (LaunchAutopilot.V != null && LaunchAutopilot.Phase < LaunchAutopilot.Done || OrbitAutopilot.V != null || BoosterReturn.Trips.Count > 0))
                {
                    double dt = BoosterReturn.Trips.Count > 0 || LaunchAutopilot.V != null ? .1 : 1; var was = BoosterReturn.Trips.ToList(); VesselPhysics.Tick(dt); t += dt; if (gone < 0 && Vessels.All.Count > 1) { gone = t; off = Vessels.All.Where(o => VesselPhysics.Get(o).Pod == null).ToList(); how = LaunchAutopilot.Log.LastOrDefault(l => l.Contains("let go")); }
                    foreach (var tr in was) if (!BoosterReturn.Trips.Contains(tr)) { tb = t; logs.Add(tr.Name); logs.AddRange(tr.Flight.Log); }
                }
                v = Vessels.All.FirstOrDefault(o => VesselPhysics.Get(o).Pod != null) ?? v; var el = OrbitPlan.Of(v.ToWorld(v.CoM), Turning.Seen(v)); if (talk) { foreach (string l in LaunchAutopilot.Log.Concat(logs)) Console.WriteLine("    " + l); Console.WriteLine($"    {sw.Elapsed.TotalSeconds:0.0} s real"); }
                for (int i = 0; i < 200; i++) VesselPhysics.Tick(.05); double Lean(Vessel o) => Math.Acos(Math.Clamp(M.Dot(o.Ey, M.Nrm(o.ToWorld(o.CoM))), -1, 1)) * 180 / Math.PI;
                Check(go && off.Count == n && BoosterReturn.Done.Count == n && BoosterReturn.Done.All(d => d.landed && d.off < 10) && off.All(o => Vessels.All.Contains(o) && Lean(o) < 8 && (o.ToWorld(o.CoM) - spot.Top).Len < 3000), $"{n} boosters{(feed ? " that feed the stage between them" : "")}: {(go ? how : why)}; home after {tb:0} s: {string.Join("; ", BoosterReturn.Done.Select(d => $"{d.name} {(d.landed ? $"{d.off:0.0} m off, {d.note}" : d.note)}"))}; leaning {string.Join(", ", off.Select(o => Lean(o).ToString("0.0")))} degrees");
                Check(el.PeriAlt > 90000 && el.ApoAlt < 115000, $"the rocket in orbit at {el.PeriAlt / 1000:0} x {el.ApoAlt / 1000:0} km, {FlightData.Make(v, null, false).Dv:0} of {have:0} m/s left");
            }
        }
        finally { Reentry.Mult = mult; P.on = wasOn; BoosterReturn.Load(null); if (LaunchAutopilot.V != null) LaunchAutopilot.Abort(); if (OrbitAutopilot.V != null) OrbitAutopilot.Abort(); LandingAutopilot.HasPad = padWas; LandingAutopilot.Home = homeWas; Vessels.Clear(); WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); TestWorld(); }
    }
}
