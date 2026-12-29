namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>The landing guide (LandingGuide): a Starship's ship dropped without its engines comes down where and when it said; flown by nothing but what it says (its tail against its way, brake when it says so, the throttle it says) it
    /// lands softly, from straight falls and slanted ones; too weak engines, too little propellant and too late are said.</summary>
    static void LandingGuideTest() => GuidedLandings("Earth", (5000, 150, 0, .12), (8000, 120, 180, .12), (2500, 90, 60, .2));
    /// <summary>The same where there is no air, and where it is thin.</summary>
    static void LandingGuideFarTest() { GuidedLandings("Moon", (6000, 60, 40, .08), (3000, 20, 160, .08)); GuidedLandings("Mars", (9000, 200, 150, .08), (4000, 150, 0, .08)); }
    static void GuidedLandings(string body, params (double high, double sinks, double side, double fuel)[] flights)
    {
        bool wasOn = P.on, padWas = LandingAutopilot.HasPad; V3 homeWas = LandingAutopilot.Home; double mult = Reentry.Mult; try
        {
            World.InitWorldData(0, 0, Universe.Find(body, out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); Vessels.Clear(); P.on = true; P.fly = false; Orrery.Season(false); Reentry.Mult = 0;
            LandingSite.Spot spot = null; for (int i = 0; i < 400; i++) { spot = LandingSite.Find(.03 + .004 * (i % 60), i * .37); if (spot.Ok && spot.Rough < 1 && spot.Alt > 3) break; } V3 ey = M.Nrm(spot.Top), ex = M.Nrm(M.Cross(ey, new V3(0, 0, 1))), ez = M.Cross(ex, ey);
            var v = DemoWorld.BuildStarship(spot.Top + ey * 60, ex, ey, ez, DemoWorld.FleetBoosterProp * 1000, DemoWorld.FleetShipProp * 1000, 0, out string rep); if (v == null) { Check(false, "it is built: " + rep); return; } v.Asleep = false; v.RefreshContents(); VesselPhysics.WeighTanks(v); var pod = VesselPhysics.Get(v).Pod.Value; Pilot.Sit(v, pod.x, pod.y, pod.z);
            void Go(double secs) { for (double t = 0; t < secs - 1e-6 && Pilot.V != null; t += .05) { VesselPhysics.Tick(.05); BlockActions.Tick(.05); } }
            Go(.5); Pilot.Key(OpenTK.Windowing.GraphicsLibraryFramework.Keys.Space); Go(1); Pilot.Key(OpenTK.Windowing.GraphicsLibraryFramework.Keys.Space); Go(1); var ship = Pilot.V; foreach (var o in Vessels.All.ToList()) if (o != ship) Vessels.Remove(o); BoosterReturn.Load(null);
            void Fuel(double share) { foreach (var r in GasRooms.All.Values) if (r.Valve.V == ship.Id && r.Holds > 0) r.Water = r.Free / GasRoom.Unit * share; VesselPhysics.Tick(.05); }
            void Put(double high, V3 vel) { Pointing.Stop(ship); V3 n = M.Nrm(vel) * -1; ship.Ey = n; ship.Ex = M.Nrm(M.Cross(n, ez)); ship.Ez = M.Cross(ship.Ex, ship.Ey); ship.Pos += ey * (World.R + spot.Alt + high) - ship.ToWorld(ship.CoM); ship.Vel = vel; ship.AngVel = new V3(); ship.Throttle = 0; ship.Asleep = false; ship.Sas = true; }
            double Low() { double low = double.MaxValue; for (int i = 0; i < 8; i++) low = Math.Min(low, ship.ToWorld((i & 1) == 0 ? ship.SMinX : ship.SMaxX + 1, (i & 2) == 0 ? ship.SMinY : ship.SMaxY + 1, (i & 4) == 0 ? ship.SMinZ : ship.SMaxZ + 1).Len); return low - UI.GroundUnder(ship.ToWorld(ship.CoM)); }

            double works = 0; int asked = 0;
            // ---- let fall: where and when
            Fuel(.12); foreach (var (high, vel) in new[] { (6000.0, ey * -120), (9000, ey * -150 + ex * 220) })
            {
                Put(high, vel); Pointing.Press(ship, Pointing.Back); var g = LandingGuide.Work(ship); if (g == null) { Check(false, "it says where a falling ship comes down"); continue; } double t = 0; V3 last = ship.ToWorld(ship.CoM); while (t < 200 && Low() > 5 + ship.Vel.Len * .1) { Go(.05); t += .05; last = ship.ToWorld(ship.CoM); }
                t += Low() / Math.Max(1, ship.Vel.Len); last += ship.Vel * (Low() / Math.Max(1, ship.Vel.Len));
                double off = (M.Nrm(last) * g.Spot.Len - g.Spot).Len; Check(off < Math.Max(40, .05 * high) && Math.Abs(t - g.In) < 2 + .06 * t && Math.Abs(ship.Vel.Len - g.Speed) < .12 * g.Speed, $"let fall from {high:0} m at {vel.Len:0} m/s: down after {t:0.0} s ({g.In:0.0} said), {off:0} m from the ring, at {ship.Vel.Len:0} m/s ({g.Speed:0} said)");
            }
            // ---- flown by it
            foreach (var (high, sinks, side, fuel) in flights)
            {
                V3 vel = ey * -sinks + ex * side; Fuel(fuel); Put(high, vel); Pointing.Press(ship, Pointing.Back); foreach (var e in VesselPhysics.Get(ship).Engines) e.Out = false; double t = 0, lit = -1, hardest = 0, first = -1; string said = "", place = null; int whole = ship.Count; LandingGuide.Look g = null; double down = 0;
                for (; t < 260 && ship.Count > 0 && Pilot.V == ship; t += .25)
                {
                    long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); g = LandingGuide.Work(ship); works += System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds; asked++; if (g != null) { if (first < 0) first = g.BrakeIn; if (!g.Down) place = g.Place; if (g.No != null && said == "") said = $"{g.No} at {Low():0} m"; if (lit < 0 && g.BrakeIn <= .5) lit = t; if (lit >= 0) ship.Throttle = g.Throttle > 0 ? Math.Min(1, g.Throttle) : g.BrakeIn <= .5 ? LandingGuide.Share : 0; } else if (lit >= 0) ship.Throttle = 0;
                    if (g is { Down: true }) { down = ship.Vel.Len; ship.Throttle = 0; Go(8); break; }
                    down = ship.Vel.Len; Go(.25); hardest = Math.Max(hardest, ship.Throttle); if (Low() < .6) break; if (Environment.GetEnvironmentVariable("CP_GUIDE") == "1" && (int)(t * 4) % 4 == 0) Console.WriteLine($"   t {t:0.0} low {Low():0} v {ship.Vel.Len:0.0} thr {ship.Throttle:0.00} brake {g?.BrakeIn:0.0} hold {g?.Throttle:0.00} off {g?.Off:0} {g?.No}");
                }
                Check(g is { Down: true } && lit > 0 && down < 4 && said == "" && ship.Count == whole && (M.Dot(ship.Ey, M.Nrm(ship.ToWorld(ship.CoM))) > .97 || place == "STEEP GROUND") && Math.Abs(lit - first) < 3 + first * .1, $"{body}, flown by it from {high:0} m at {vel.Len:0} m/s: brakes after {lit:0.0} s ({first:0.0} said at the start), the engines out at {down:0.0} m/s, {(g is { Down: true } ? "said so" : "NOT SAID")}, stands {Math.Acos(Math.Clamp(M.Dot(ship.Ey, M.Nrm(ship.ToWorld(ship.CoM))), -1, 1)) * 57.3:0.0} degrees off upright, {whole - ship.Count} blocks lost{(place != null ? ", on " + place : "")}{(said != "" ? ", said: " + said : "")}");
            }
            Check(works / Math.Max(1, asked) < 12, $"{body}: it takes {works / Math.Max(1, asked):0.0} ms, four times a second");
            if (body != "Earth") return;
            // ---- what can't be done
            Put(3000, ey * -50);
            Fuel(.12); Put(400, ey * -260); string late = LandingGuide.Work(ship)?.No ?? ""; Fuel(.0015); Put(5000, ey * -150); string dry = LandingGuide.Work(ship)?.No ?? ""; Fuel(1); double g0 = VesselPhysics.SurfaceG(spot.Top), tw = VesselPhysics.Get(ship).Main.Sum(e => e.D.Thrust(VesselPhysics.SurfaceBar)) / ship.Mass / g0; Put(5000, ey * -150); string weak = LandingGuide.Work(ship)?.No ?? "";
            Check(late.Contains("TOO LATE") && dry.Contains("NOT ENOUGH PROPELLANT") && (tw < 1) == weak.Contains("TOO WEAK"), $"said: \"{late}\"; \"{dry}\"; full tanks, {tw:0.00} of its weight: \"{weak}\"");
            Fuel(.12); Put(5000, ey * 40); Check(LandingGuide.Work(ship) == null, "climbing: nothing is shown");
        }
        finally { Reentry.Mult = mult; Pilot.Leave(); P.on = wasOn; BoosterReturn.Load(null); LandingAutopilot.HasPad = padWas; LandingAutopilot.Home = homeWas; Vessels.Clear(); WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); TestWorld(); }
    }
}
