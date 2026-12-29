using OpenTK.Windowing.GraphicsLibraryFramework;

namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>A Starship flown by hand, with a pilot's keys: its engines answer every time, lying flat or upside down too; after an autopilot is switched off half way down it has all of them; with an autopilot at the controls, and with
    /// empty tanks, it is said why nothing happens; its small thrusters push it the way the arrows show (Thrusters).</summary>
    static void HandFlightTest()
    {
        bool wasOn = P.on, padWas = LandingAutopilot.HasPad; V3 homeWas = LandingAutopilot.Home; double mult = Reentry.Mult; try
        {
            World.InitWorldData(0, 0, Universe.Find("Earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); Vessels.Clear(); P.on = true; P.fly = false; Orrery.Season(false); Reentry.Mult = Reentry.LifeSize;
            LandingSite.Spot spot = null; for (int i = 0; i < 400; i++) { spot = LandingSite.Find(.03 + .004 * (i % 60), i * .37); if (spot.Ok && spot.Rough < 1 && spot.Alt > 3) break; } V3 ey = M.Nrm(spot.Top), ex = M.Nrm(M.Cross(ey, new V3(0, 0, 1))), ez = M.Cross(ex, ey);
            var v = DemoWorld.BuildStarship(spot.Top + ey * 60, ex, ey, ez, DemoWorld.FleetBoosterProp * 1000, DemoWorld.FleetShipProp * 1000, 0, out string rep); if (v == null) { Check(false, "it is built: " + rep); return; } v.Asleep = false; v.RefreshContents(); VesselPhysics.WeighTanks(v); var pod = VesselPhysics.Get(v).Pod.Value; Pilot.Sit(v, pod.x, pod.y, pod.z);
            int Burning() => VesselPhysics.Get(Pilot.V).Main.Count(e => e.Fire > 0); void Go(double secs) { for (double t = 0; t < secs && Pilot.V != null; t += .05) { VesselPhysics.Tick(.05); BlockActions.Tick(.05); WhyNot.Step(.05); } } void Key(Keys k) => Pilot.Key(k);
            Go(.5); Key(Keys.Space); Go(2); int first = Burning(); Key(Keys.Space); Go(2); int second = Burning(); Key(Keys.X); Go(.5); int off = Burning(); Key(Keys.Z); Go(1); Check(first == 33 && second == 6 && off == 0 && Burning() == 6, $"by hand: Space lights {first} engines, again and the ship goes on with {second}; X {off}, Z {Burning()}");
            var ship = Pilot.V; foreach (var o in Vessels.All.ToList()) if (o != ship) Vessels.Remove(o); BoosterReturn.Load(null); LandingAutopilot.HasPad = true; LandingAutopilot.Home = spot.Top;
            void Put(double lean, double high, double sinks) { V3 n = ey * Math.Cos(lean / 57.3) + ex * Math.Sin(lean / 57.3); ship.Ey = n; ship.Ex = M.Nrm(M.Cross(n, ez)); ship.Ez = M.Cross(ship.Ex, ship.Ey); ship.Pos += ey * (World.R + high) - ship.ToWorld(ship.CoM); ship.Vel = ey * -sinks; ship.AngVel = new V3(); ship.Throttle = 0; }
            string some = ""; bool all = true; foreach (var (lean, high, sinks) in new[] { (90.0, 12000.0, 90.0), (90, 6000, 250), (170, 6000, 100), (0, 4000, 150) }) { Put(lean, high, sinks); Go(3); Key(Keys.Z); Go(1); int n = Burning(); some += $"{lean:0} degrees over: {n}; "; all &= n == 6; } Check(all, "falling, its engines answer: " + some);
            // ---- an autopilot half way down, then the hand again
            foreach (var r in GasRooms.All.Values) if (r.Valve.V == ship.Id && r.Holds > 0) r.Water *= .35; VesselPhysics.Tick(.05); foreach (var (high, sinks) in new[] { (9000.0, 150.0), (2500, 180) }) { Put(0, high, sinks); Key(Keys.P); for (int i = 0; i < 240 && LandingAutopilot.V == ship; i++) Go(.5); string end = LandingAutopilot.Log.FirstOrDefault(l => l.Contains("touched down")) ?? LandingAutopilot.State; double at = (ship.ToWorld(ship.CoM) - spot.Top).Len; Check(LandingAutopilot.Phase == LandingAutopilot.Landed && Vessels.All.Contains(ship) && ship.Engines.Count > 0, $"P pressed {high / 1000:0.0} km up, falling at {sinks:0} m/s: {end.Trim()}"); }
            foreach (var r in GasRooms.All.Values) if (r.Valve.V == ship.Id && r.Holds > 0) r.Water *= .35; VesselPhysics.Tick(.05); Put(0, 9000, 150); Key(Keys.P); bool took = LandingAutopilot.V == ship; int least = 9; string says = ""; for (int i = 0; i < 240 && LandingAutopilot.V == ship; i++) { Go(.5); least = Math.Min(least, ship.Engines.Count); if (LandingAutopilot.Phase == LandingAutopilot.LandingBurn && ship.Throttle > .1) break; } string log = string.Join("; ", LandingAutopilot.Log.TakeLast(5)); UI.Note("", .01); Key(Keys.Z); says = UI.NoteText; Key(Keys.P); int back = ship.Engines.Count; Key(Keys.Z); Go(1);
            Check(took && least == 3 && says.Contains("autopilot has the controls") && LandingAutopilot.V == null && back == 6 && Burning() == 6, $"the landing autopilot takes it ({took}, down to {least} engines for the landing); Z then: \"{says}\"; switched off, all {back} are there again and {Burning()} burn ({log})");
            // ---- what the display says is left: the burning stage's own tanks, none of the thrusters' small ones
            { var left = FlightData.InTanks(ship, FlightData.Burning(ship)); double held = GasRooms.All.Values.Where(r => r.Valve.V == ship.Id && r.Propellant).Sum(r => TankPortBehavior.Kg(r)); Check(left.Count == 2 && left.All(q => q.prop is "liquid_methane" or "liquid_oxygen" && q.cap > q.kg) && Math.Abs(left.Sum(q => q.kg) - held) < 1, $"the display: {string.Join(", ", left.Select(q => $"{q.prop} {q.kg / 1000:0.0} of {q.cap / 1000:0.0} t"))}, all there is in its hull ({held / 1000:0.0} t)"); }
            // ---- its thrusters, on its main tanks
            foreach (var r in GasRooms.All.Values) if (r.Valve.V == ship.Id && r.Holds > 0) r.Water = r.Free / GasRoom.Unit * .3; VesselPhysics.Tick(.05); foreach (var e in VesselPhysics.Get(ship).Engines) e.Out = false;
            Put(0, 150000, 0); Key(Keys.X); Camera.C.f = ship.Ez * -1; Camera.C.up = ship.Ey; Camera.C.rt = M.Cross(Camera.C.f, Camera.C.up); Key(Keys.R); bool on = Thrusters.On; least = 9999; double worst = 0, spins = 0; string ways = ""; V3[] seen = { Camera.C.rt, Camera.C.up, Camera.C.f };
            for (int k = 0; k < 6; k++)
            {
                V3 to = seen[k >> 1] * ((k & 1) == 0 ? 1 : -1); double D(int i) => k >> 1 == i ? (k & 1) == 0 ? 1 : -1 : 0; double want = Thrusters.Force(ship, Thrusters.Way(k)) / ship.Mass * 4; least = Math.Min(least, (int)(want * 100)); V3 Fall(double push) { Put(0, 150000, 0); Key(Keys.X); Thrusters.Push(ship, D(0) * push, D(1) * push, D(2) * push); for (int i = 0; i < 80; i++) VesselPhysics.Tick(.05); return ship.Vel; }
                V3 dv = -Fall(0); dv += Fall(1); /* (against the same fall without them) */ double got = M.Dot(dv, to); worst = Math.Max(worst, Math.Abs(got / Math.Max(want, 1e-9) - 1)); spins = Math.Max(spins, ship.AngVel.Len); ways += $"{got * 100:0.0} "; Thrusters.Push(ship, 0, 0, 0);
            }
            var (full, secs) = Thrusters.Left(ship); Check(on && least > 60 && worst < .35 && spins < .01 && full > .2 && secs > 60, $"R: moved by its thrusters, each key the way it is shown on the screen ({ways}cm/s in 4 s, {worst * 100:0} % off at most, turning {spins * 57.3:0.00} degrees/s); propellant {full * 100:0} %, for {secs / 60:0} minutes"); Key(Keys.R); Check(!Thrusters.On, "R again: steering");
            // ---- empty tanks
            Put(0, 9000, 100); foreach (var r in GasRooms.All.Values) if (r.Valve.V == ship.Id && r.Holds > 0) r.Water = 0; Key(Keys.Z); Go(1.5); string why = WhyNot.HudLine() ?? ""; var none = FlightData.InTanks(ship, FlightData.Burning(ship)); Check(none.Count == 2 && none.All(q => q.kg == 0 && q.cap > 0) && Burning() == 0 && why.Contains("OUT OF LIQUID"), $"its tanks empty: \"{why.Trim()}\"");
        }
        finally { if (LandingAutopilot.V != null) LandingAutopilot.Abort(); Reentry.Mult = mult; Pilot.Leave(); P.on = wasOn; BoosterReturn.Load(null); LandingAutopilot.HasPad = padWas; LandingAutopilot.Home = homeWas; Vessels.Clear(); WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); TestWorld(); }
    }
}
