using static CubePlanet.PlayerPhysics;

namespace CubePlanet;

/// <summary>Planets and moons that turn (<see cref="Turning"/>, VESSELS.md section 67): the day that comes of it, ships' ways among the stars, the two views.</summary>
public static partial class SelfTest
{
    static void TurningTest()
    {
        bool wasOn = P.on, was = Turning.On; string home = WorldSave.Home, now = WorldSave.Current; WorldSave.Home = null;
        try
        {
            Turning.On = true;
            foreach (string name in new[] { "earth", "mars", "moon", "io", "phobos" })
            {
                var def = Universe.Find(name, out _); World.InitWorldData(0, 0, 3, def); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); Sky.SunVec(); def = World.Planet;
                // ---- noon to noon by the ships' clock
                double day = Turning.SunDay(def), a0 = Sky.SUNA, step = day / 400, most = 0; for (int i = 0; i < 400; i++) { double b = Sky.SUNA; Sky.Coast(step); most = Math.Max(most, Math.Abs(Math.IEEERemainder(Sky.SUNA - b, 2 * Math.PI))); }
                double off = Math.Abs(Math.IEEERemainder(Sky.SUNA - a0, 2 * Math.PI)) / (2 * Math.PI); Check(off < .01 && most < .04 && Math.Abs(Turning.Rate.Len * def.GameDay / (2 * Math.PI) - 1) < 2.2 * (def.Round?.Oval ?? 0) + .002, $"{def.Name} turns once in {def.GameDay / 3600:0.00} h, noon comes again after {day / 3600:0.00} h ({off * 100:0.00} % of a day off)");
                if (MoonPilot.Tiny(def)) continue;
                // ---- a ship let go: round among the stars as if nothing turned, in short steps and under time warp; its attitude held among them
                foreach (double dt in new[] { .1, 20.0 })
                {
                    Vessels.Clear(); double h0 = Math.Max(Atmosphere.Airless ? 0 : LaunchAutopilot.AirTop + 40000, World.HMAX + 20000); var ship = TripShip(h0, DemoWorld.StarshipShipProp); VesselPhysics.Tick(.1);
                    V3 c = ship.ToWorld(ship.CoM); ship.Vel = Turning.Against(c, M.Nrm(M.Cross(new V3(.2, 1, .1), c)) * Math.Sqrt(PlanetBody.Mu / c.Len) * 1.02); ship.AngVel = Turning.W * -1; ship.Rail = null; ship.Sas = true;
                    V3 q0 = Orrery.ToStars(c), v0 = Orrery.ToStars(Turning.Seen(ship)), n0 = Orrery.ToStars(ship.Ey); double t = 0, span = dt < 1 ? 600 : 20000; while (t < span - 1e-6) { VesselPhysics.Tick(dt); t += dt; }
                    var (q, v) = Kepler.Propagate(q0, v0, PlanetBody.Mu, t); double d = (Orrery.ToStars(ship.ToWorld(ship.CoM)) - q).Len, dv = (Orrery.ToStars(Turning.Seen(ship)) - v).Len, lean = Math.Acos(Math.Clamp(M.Dot(Orrery.ToStars(ship.Ey), n0), -1, 1)) * 180 / Math.PI;
                    Check(d < 2 && dv < .01 && lean < .5, $"round {def.Name} for {t:0} s in steps of {dt} s: {d:0.000} m and {dv:0.00000} m/s from its orbit among the stars, its nose {lean:0.000} degrees; over the ground {ship.Vel.Len:0} m/s of {v.Len:0}");
                }
                // ---- into the stars' view and out again: nothing changed to the last bit; what is changed there comes back changed
                {
                    var s = Pilot.V; var a = (s.Pos, s.Vel, s.AngVel, s.Ex, s.Ey, s.Ez); double seen = Turning.Seen(s).Len, inside = Turning.Stars(() => s.Vel.Len), nested = Turning.Stars(() => Turning.Ground(() => (s.Vel - a.Vel).Len + (s.Pos - a.Pos).Len));
                    bool same = (a.Pos - s.Pos).Len + (a.Vel - s.Vel).Len + (a.AngVel - s.AngVel).Len + (a.Ex - s.Ex).Len + (a.Ey - s.Ey).Len + (a.Ez - s.Ez).Len == 0; V3 add = new(1, 2, 3), wanted = s.Vel + Orrery.FromStars(add); Turning.Stars(() => s.Vel += add); Check(same && nested == 0 && Math.Abs(seen - inside) < 1e-9 && (s.Vel - wanted).Len < 1e-9, $"{def.Name}: the stars' view and back leaves a ship exactly as it was, a push given there comes back turned ({(s.Vel - wanted).Len:0.0e0} m/s off)");
                }
                // ---- low down, step by step: what a turning ground does to a straight path
                {
                    V3 r = new V3(.6, .3, .74) * (World.R + 9000), v = new(120, 340, -90), q0 = Orrery.ToStars(r), u0 = Orrery.ToStars(Turning.Seen(r, v)); double g = PlanetBody.Mu, h = .01; V3 w = Turning.W; for (int i = 0; i < 6000; i++) { V3 mid = v + (r * (-g / Math.Pow(r.Len, 3)) + Turning.Pull(r, v)) * (h / 2), rm = r + v * (h / 2); v += (rm * (-g / Math.Pow(rm.Len, 3)) + Turning.Pull(rm, mid)) * h; r += mid * h; }
                    var (q, _) = Kepler.Propagate(q0, u0, g, 60); V3 back = M.Rot(Orrery.FromStars(q), w / w.Len, -w.Len * 60); Check((back - r).Len < .5, $"{def.Name}: a minute's fall worked out over the turning ground and among the stars: {(back - r).Len:0.000} m apart");
                }
                // ---- aboard in orbit: out of the seat one floats (the ship's way over the turning ground bends: once that was felt as 1 m/s^2 sideways)
                {
                    var s = Pilot.V; s.AngVel = Turning.W * -1; Pilot.Leave(); P.on = true; P.fly = false; double felt = 0; for (int i = 0; i < 400; i++) { VesselPhysics.Tick(.05); Riding.Tick(.05, 0, 0, false, false, false); if (i > 1) felt = Math.Max(felt, Riding.Felt.Len); }
                    Check(P.ride == s && Riding.Floating && felt < .001, $"{def.Name}: aboard a ship in orbit the player floats ({felt:0.0e0} m/s^2 felt at most in 20 s, {Turning.Pull(s.ToWorld(s.CoM), s.Vel).Len:0.00} of it from the ground's turning if it were counted)"); P.ride = null; P.on = wasOn;
                }
            }
            // ---- the time of year set by hand: the day asked for, the hour kept, the seasons with it (worlds from before too)
            foreach (bool turns in new[] { true, false }) foreach (string name in new[] { "earth", "mars", "moon", "venus" })
            {
                Turning.On = turns; World.InitWorldData(0, 0, 3, Universe.Find(name, out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); Sky.SunVec(); V3 g = M.Nrm(new V3(.4, .5, .6)); (Camera.C.x, Camera.C.y, Camera.C.z) = (g.X * World.R, g.Y * World.R, g.Z * World.R); Sky.SetHour(10);
                var (_, of) = Sky.YearDay(); double worst = 0, most = 0, high = -2, low = 2; int off = 0; string seasons = "";
                if (of == 0) { foreach (double p in new[] { .1, .8, .35, .05 }) { Sky.SetYear(p); worst = Math.Max(worst, Math.Abs(Orrery.YearPart - p)); } Check(worst < 1e-6, $"{World.Planet.Name}{(turns ? "" : " (not turning)")}: {Orrery.YearDays:0.0} days a year, its time of year set by its part ({worst:0.0e0} off)"); continue; }
                foreach (double p in new[] { .125, .375, .625, .875, .5, 0, 1, .25 })
                {
                    int want = 1 + (int)Math.Round(p * (of - 1)); Sky.SetYearDay(want); int got = Sky.YearDay().day; off = Math.Max(off, Math.Min(Math.Abs(got - want), of - Math.Abs(got - want))); worst = Math.Max(worst, Math.Abs(Math.IEEERemainder(Sky.LocalHour() - 10, 24))); most = Math.Max(most, Math.Abs(Orrery.YearPart - (want - .5) / Orrery.YearDays) * Orrery.YearDays);
                    if (p is .125 or .375 or .625 or .875) seasons += (Climate.SeasonName(g) ?? "none") + " "; high = Math.Max(high, Sky.SUN.Y); low = Math.Min(low, Sky.SUN.Y);
                }
                double tilt = Math.Sin(Orrery.Tilt); bool four = World.Planet.IsMoon || seasons == "SPRING SUMMER AUTUMN WINTER " && high > tilt * .95 && low < -tilt * .7;
                Check(off <= 1 && worst < 1e-3 && most < 1.2 && four, $"{World.Planet.Name}{(turns ? "" : " (not turning)")}: any of its {of} days set by hand, the hour kept ({worst * 3600:0.0} s off, {off} days); {seasons}the sun {Math.Asin(low) * 180 / Math.PI:0.0} to {Math.Asin(high) * 180 / Math.PI:0.0} degrees over the equator");
            }
            Turning.On = true;
            // ---- saved with the world; one saved before does not turn, and its sky is as it was
            {
                World.InitWorldData(300000, 1337, 3); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); string dir = Path.Combine(Path.GetTempPath(), "cubeplanet_selftest_turn_" + Environment.ProcessId); if (Directory.Exists(dir)) Directory.Delete(dir, true); WorldSave.Current = dir;
                Sky.Coast(5000); double hours = Orrery.Hours, sun = Sky.SUNA; WorldSave.SaveTo(dir, "turn"); Turning.On = false; Sky.Day = 0; WorldSave.LoadInto(dir); bool on = Turning.On; double dh = Math.Abs(Orrery.Hours - hours), ds = Math.Abs(Math.IEEERemainder(Sky.SUNA - sun, 2 * Math.PI));
                string f = Path.Combine(dir, "world.json"); var j = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(f)).AsObject(); j.Remove("turns"); File.WriteAllText(f, j.ToJsonString()); WorldSave.LoadInto(dir); double a = Sky.SUNA; Sky.Pass(.25); double went = Math.Abs(Math.IEEERemainder(Sky.SUNA - a, 2 * Math.PI)); Directory.Delete(dir, true);
                Check(on && dh < 1e-6 && ds < 1e-6 && !Turning.On && Turning.W.Len2 == 0 && Math.Abs(went - Math.PI / 2) < .02, $"a world that turns opens as it was saved ({dh * 3600:0.000} s, {ds:0.0e0} rad off); one from before stands still, its sun goes round by the settings' day");
            }
        }
        finally { Turning.On = was; Turning.Set(new V3(), false); Pilot.V = null; WorldSave.Home = home; WorldSave.Current = now; P.on = wasOn; P.ride = null; WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; }
    }
}
