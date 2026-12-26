using System.Text;
using System.Text.RegularExpressions;

namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>Earth's numbers written in the code: its gravity (9.81, 9.8, 9.80665), its air's pressure (1.01325, 1.013, 101325) and density (1.225).
    /// Each is written once, as a named unit to measure by (<see cref="PlanetBody.G0"/>, <see cref="VesselPart.G0"/> for engines' Isp,
    /// <see cref="Atmosphere.Atm"/>, <see cref="Atmosphere.StdDensity"/>); what a world is like comes from its planet (VesselPhysics.SurfaceG,
    /// SurfaceBar, SurfaceDensity, GravityAt, BarAt, DensityAt). Comments and text are left out; the tests (Diagnostics) may use real values.
    /// Reads the sources beside the game (the folder with CubePlanet.csproj above the exe, or CP_SOURCE); without them it has nothing to read.</summary>
    static void EarthNumbersTest()
    {
        string dir = Environment.GetEnvironmentVariable("CP_SOURCE");
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); dir == null && d != null; d = d.Parent) if (File.Exists(Path.Combine(d.FullName, "CubePlanet.csproj"))) dir = d.FullName;
        if (dir == null || !File.Exists(Path.Combine(dir, "CubePlanet.csproj"))) { Check(true, "Earth's numbers in the code: no sources beside this build to read (set CP_SOURCE)"); return; }
        var earth = new Regex(@"(?<![\w.])(9\.81|9\.8|9\.80665|1\.01325(e5)?|1\.013|101325|1\.225)(?![\w\d])");
        // (file, what the line says): the four definitions
        (string file, string def)[] allowed = { ("Worlds/PlanetBody.cs", "G0 = 9.81"), ("Vessels/VesselPart.cs", "G0 = 9.80665"), ("Energy/Atmosphere.cs", "Atm = 1.01325"), ("Energy/Atmosphere.cs", "StdDensity = 1.225") };
        var found = new List<string>(); int files = 0, defs = 0;
        foreach (var path in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(dir, path).Replace('\\', '/');
            if (rel.StartsWith("Diagnostics/") || rel.StartsWith("bin/") || rel.StartsWith("obj/") || rel.Contains("/obj/") || rel.Contains("/bin/")) continue;
            files++; int ln = 0; bool inBlock = false;
            foreach (string line in File.ReadLines(path))
            {
                ln++; string code = CodeOnly(line, ref inBlock);
                foreach (Match m in earth.Matches(code))
                {
                    if (allowed.Any(a => a.file == rel && line.Contains(a.def) && line.IndexOf(a.def, StringComparison.Ordinal) + a.def.Length - m.Value.Length == m.Index)) { defs++; continue; }
                    found.Add($"{rel}:{ln} {m.Value}");
                }
            }
        }
        Check(files > 100 && defs == allowed.Length && found.Count == 0, $"Earth's numbers in the code ({files} files): {defs} of {allowed.Length} named definitions, {found.Count} written out elsewhere{(found.Count > 0 ? ": " + string.Join(", ", found.Take(12)) : "")}");
    }

    /// <summary>A line's code alone: its comments gone, the text of its strings blanked (an interpolated string's {holes} are code and stay).</summary>
    static string CodeOnly(string line, ref bool inBlock)
    {
        var sb = new StringBuilder(line.Length); int i = 0, n = line.Length, depth = 0; char mode = ' ';
        while (i < n)
        {
            char ch = line[i];
            if (inBlock) { int j = line.IndexOf("*/", i, StringComparison.Ordinal); if (j < 0) return sb.ToString(); inBlock = false; i = j + 2; continue; }
            if (mode == ' ')
            {
                if (ch == '/' && i + 1 < n && line[i + 1] == '/') break;
                if (ch == '/' && i + 1 < n && line[i + 1] == '*') { inBlock = true; i += 2; continue; }
                if (ch == '"') { bool interp = i > 0 && line[i - 1] == '$' || i > 1 && line[i - 1] == '@' && line[i - 2] == '$'; mode = interp ? 'i' : 's'; sb.Append(' '); i++; continue; }
                if (ch == '\'') { int j = line.IndexOf('\'', i + (i + 1 < n && line[i + 1] == '\\' ? 3 : 2)); sb.Append(' '); i = j > 0 ? j + 1 : i + 1; continue; }
                sb.Append(ch); i++; continue;
            }
            if (ch == '\\' && depth == 0) { sb.Append("  "); i += 2; continue; }
            if (ch == '"' && depth == 0) { mode = ' '; sb.Append(' '); i++; continue; }
            if (mode == 'i' && ch == '{') { if (depth == 0 && i + 1 < n && line[i + 1] == '{') { i += 2; continue; } depth++; sb.Append(' '); i++; continue; }
            if (mode == 'i' && ch == '}' && depth > 0) { depth--; sb.Append(' '); i++; continue; }
            sb.Append(depth > 0 ? ch : ' '); i++;
        }
        return sb.ToString();
    }

    /// <summary>
    /// Landing and lifting off where the ground is not Earth's: Titan, air thicker than Earth's (1.45 bar) and an eighth of its gravity, by the
    /// autopilots made for air. The Starship's ship falls 2.5 km tail first onto a place on the ground, drifting 0.5 m/s: the landing
    /// autopilot sets it down there; then the launch autopilot (by way of the orbit autopilot) climbs into an orbit over the air. Before 2026-12-21
    /// they took Earth's numbers for any world's: its 9.81 m/s^2, 1.013 bar, the heights and pressures their climb and descent were tuned for, and
    /// they hovered in the air (a push ten times the weight), came down sliding sideways, and burnt all the propellant in Titan's air.
    /// (Not yet: under weak gravity its landing burn moves it little sideways (from 300 m up some 60 to 90 m on Titan, against kilometres on Earth: it
    /// tips only so far, and its push up is small), and the fall from an orbit through Titan's deep air ends some 300 m short of the place.)
    /// </summary>
    /// <summary>CP_NUDGE: the landings begun a little differently, to see how much hangs on chance.</summary>
    static double Nudge => double.TryParse(Environment.GetEnvironmentVariable("CP_NUDGE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double n) ? n : 0;
    static void AirLandingTest()
    {
        bool wasOn = P.on;
        try
        {
            World.InitWorldData(300000, 1337, 3); double earthTop = LaunchAutopilot.AirTop, earthPark = LaunchAutopilot.ParkAlt; double[] tuned = { 600, 1400, 12600, 30000, 40000 }; bool same = tuned.All(h => LaunchAutopilot.SameAir(h) == h && LaunchAutopilot.EarthAltOf(h) == h);
            Check(earthTop == LaunchAutopilot.TunedAirTop && earthPark == 72000 && LaunchAutopilot.AirScale == 1 && LaunchAutopilot.GScale == 1 && same, $"on the Earth they were tuned on the autopilots' heights are as they were: air top {earthTop:0} m, parking orbit {earthPark:0} m, climb heights {string.Join(", ", tuned.Select(h => LaunchAutopilot.SameAir(h).ToString("0.###")))}");
            World.InitWorldData(0, 0, 3, Universe.Find("titan", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); P.on = false;
            double g = VesselPhysics.SurfaceG(new V3(0, R, 0)), bar = VesselPhysics.SurfaceBar;
            Check(World.Planet.Name == "Titan" && Math.Abs(g / World.Planet.Gravity - 1) < .05 && bar > 1.2 && bar < 1.8 && !AirlessPilot.Here, $"Titan's ground: gravity {g:0.00} m/s^2 (its planet says {World.Planet.Gravity:0.00}), air {bar:0.00} bar; the autopilots for air fly here; the air ends {LaunchAutopilot.AirTop / 1000:0.0} km up, parking orbit {LaunchAutopilot.ParkAlt / 1000:0.0} km");
            double h0 = LaunchAutopilot.ParkAlt + 8000; var spot = LandingSite.Find(.02, 2.2); V3 top = spot.Top, up = M.Nrm(top), ex = M.Nrm(M.Cross(up, new V3(0, 0, 1))), ez = M.Cross(ex, up);
            var ss = DemoWorld.BuildStarship(top + up * 2500 - up * (DemoWorld.SsY0 + DemoWorld.SsShipBottom), ex, up, ez, 1000, 150000, 0, out string rep); if (ss == null) { Check(false, "the demo Starship builds: " + rep); return; }
            ss.Asleep = false; VesselSplit.Stage(ss); VesselSplit.Stage(ss); ss.Throttle = 0; var ship = Vessels.All.First(o => VesselPhysics.Get(o).Pod != null); foreach (var o in Vessels.All.Where(o => o != ship).ToList()) Vessels.Remove(o);
            ship.Vel = up * -55 + ex * (.5 + Nudge); ship.AngVel = new V3(); ship.RefreshContents(); VesselPhysics.WeighTanks(ship);
            double Fly(double limit)
            {
                double t = 0;
                while (t < limit && (OrbitAutopilot.V != null || LandingAutopilot.V != null || LaunchAutopilot.V != null))
                {
                    double dt = Math.Min(60, Math.Max(.05, Math.Min(OrbitAutopilot.MaxDt, Math.Min(LandingAutopilot.MaxDt, LaunchAutopilot.MaxDt)))); VesselPhysics.Tick(dt); t += dt;
                    if (verbose && LaunchAutopilot.V is { } lv && Math.Floor(t / 5) != Math.Floor((t - dt) / 5))
                    { V3 lc = lv.ToWorld(lv.CoM); double lq = .5 * VesselPhysics.DensityAt(lc) * lv.Vel.Len2; Console.WriteLine($"    climb {t:0} s: {(lc.Len - R) / 1000:0.0} km, {lv.Vel.Len:0} m/s (up {M.Dot(lv.Vel, M.Nrm(lc)):0}), q {lq / 1000:0.0} kPa, throttle {lv.Throttle:0.00}, lit {lv.Engines.Count}, {LaunchAutopilot.DvLeft(lv):0} m/s left, tilt {Math.Acos(Math.Clamp(M.Dot(lv.Ey, M.Nrm(lc)), -1, 1)) * 57.3:0} deg"); }
                }
                return t;
            }
            // ---- down onto the place, from 2.5 km over it, falling as fast as Titan's thick air lets it
            string why0 = "", why = ""; bool started = LandingAutopilot.StartAt(ship, top, out why0); double took = Fly(1200);
            double settle = 0; while (LandingAutopilot.Phase == LandingAutopilot.Landed && settle < 60 && !ship.Asleep) { VesselPhysics.Tick(.1); settle += .1; } // (on its legs it settles: slower under weak gravity)
            V3 c5 = ship.ToWorld(ship.CoM); for (int i = 0; i < 50; i++) VesselPhysics.Tick(.1); V3 c = ship.ToWorld(ship.CoM); double moved = (c - c5).Len / 5;
            V3 bot = ship.ToWorld(new V3(ship.CoM.X, ship.SMinY, ship.CoM.Z)); double hgt = M.Dot(bot - top, up), miss = (bot - top - up * hgt).Len, lean = Math.Acos(Math.Clamp(M.Dot(ship.Ey, up), -1, 1)) * 180 / Math.PI, left = LaunchAutopilot.DvLeft(ship, true);
            if (verbose) { var (sp, ed, hc) = TipSpare(ship); Console.WriteLine($"  Titan, landed: leaning {lean:0.0} degrees; its centre of mass {hc:0.0} m over its feet, {ed:0.0} m from the nearest edge of their square: it tips over past {sp:0.0} degrees more"); }
            if (verbose || LandingAutopilot.Phase != LandingAutopilot.Landed) Console.WriteLine("  landing: " + string.Join(" | ", LandingAutopilot.Log.TakeLast(12)));
            var (spareT, _, _) = LandingAutopilot.Phase == LandingAutopilot.Landed ? TipSpare(ship) : (0, 0, 0);
            Check(started && LandingAutopilot.Phase == LandingAutopilot.Landed && miss < 15 && Math.Abs(hgt) < 3 && lean < 8 && spareT > 5 && moved < .05,
                $"onto Titan: the Starship's ship ({ship.Mass / 1000:0} t), falling 2.5 km onto it, stands {miss:0.0} m from the place's middle, {hgt:0.0} m over it, leaning {lean:0.0} degrees (it would tip over {spareT:0.0} more), moving {moved:0.000} m/s ({(ship.Asleep ? $"settled {settle:0.0} s after" : "STILL ROCKING")}), after {took:0} s{(started ? "" : ": " + why0)}; landing autopilot: {LandingAutopilot.State}");
            if (LandingAutopilot.Phase != LandingAutopilot.Landed) return;
            // ---- and up again into an orbit over the air
            var goal = new OrbitPlan.Goal { Peri = h0, Apo = h0 }; var can = OrbitAutopilot.Look(ship, goal, left); bool go = can.Ok && OrbitAutopilot.Start(ship, goal, out why); took = Fly(20000);
            var e = OrbitPlan.Of(ship.ToWorld(ship.CoM), Turning.Seen(ship)); bool inOrbit = go && e.PeriAlt > LaunchAutopilot.AirTop && Math.Abs(e.ApoAlt - h0) < 15000 && e.Ecc < .05; if (verbose || !inOrbit) Console.WriteLine("  launch: " + string.Join(" | ", LaunchAutopilot.Log.TakeLast(14)));
            Check(inOrbit,
                $"and up again into an orbit of {e.PeriAlt / 1000:0.0} x {e.ApoAlt / 1000:0.0} km (the air ends at {LaunchAutopilot.AirTop / 1000:0.0}) in {took / 60:0} minutes{(go ? "" : ": " + (can.Ok ? why : can.Why))}; launch autopilot: {LaunchAutopilot.State}");
        }
        finally { LandingAutopilot.Abort(); LaunchAutopilot.Abort(); OrbitAutopilot.Abort(); P.on = wasOn; WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; }
    }

    /// <summary>
    /// Mars: 0.006 bar, too thin for the autopilots made for air (AirlessPilot flies), and 3.7 m/s^2 (the game's): down from an orbit onto a place
    /// and up again, as MoonLandingTest on the Moon (1.6 m/s^2) and AirLandingTest on Titan (1.2 m/s^2, thick air).
    /// </summary>
    static void MarsLandingTest()
    {
        bool wasOn = P.on;
        try
        {
            World.InitWorldData(0, 0, 3, Universe.Find("mars", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); P.on = false;
            double g = VesselPhysics.SurfaceG(new V3(0, R, 0)), h0 = Math.Max(17000, LaunchAutopilot.AirTop + 8000); V3 n = OrbitPlan.NormalOf(.05, .4), at = OrbitPlan.Dir(0, .4 + Nudge * .01), fwd = M.Nrm(M.Cross(n, at));
            Check(World.Planet.Name == "Mars" && Math.Abs(g / World.Planet.Gravity - 1) < .05 && AirlessPilot.Here, $"Mars's ground: gravity {g:0.00} m/s^2 (its planet says {World.Planet.Gravity:0.00}), air {VesselPhysics.SurfaceBar * 1000:0.0} mbar: the autopilot for airless bodies flies here");
            var ss = DemoWorld.BuildStarship(at * (World.R + h0), at, fwd, M.Cross(at, fwd), 1000, 300000, 0, out string rep); if (ss == null) { Check(false, "the demo Starship builds: " + rep); return; }
            ss.Asleep = false; ss.Vel = fwd * 300; VesselSplit.Stage(ss); VesselSplit.Stage(ss); ss.Throttle = 0; var ship = Vessels.All.First(o => VesselPhysics.Get(o).Pod != null); foreach (var o in Vessels.All.Where(o => o != ship).ToList()) Vessels.Remove(o);
            V3 c = ship.ToWorld(ship.CoM); ship.Vel = Turning.Against(c, M.Nrm(M.Cross(n, c)) * Math.Sqrt(PlanetBody.Mu / c.Len)); ship.AngVel = new V3(); ship.RefreshContents(); VesselPhysics.WeighTanks(ship); int blocks = ship.Count;
            double Fly(double limit) { double t = 0; while (t < limit && (OrbitAutopilot.V != null || AirlessPilot.V != null)) { double dt = Math.Min(60, Math.Max(.1, Math.Min(OrbitAutopilot.MaxDt, AirlessPilot.MaxDt))); VesselPhysics.Tick(dt); t += dt; } return t; }
            var spot = LandingSite.Find(.02, 2.2); double have = LaunchAutopilot.DvLeft(ship, true); var say = LandingSite.Look(ship, spot, have); bool off = say.Ok && OrbitAutopilot.Start(ship, say.Goal, out _, spot.Top); double took = Fly(20000); for (int i = 0; i < 100; i++) VesselPhysics.Tick(.1);
            c = ship.ToWorld(ship.CoM); V3 up = M.Nrm(c); double miss = (M.Nrm(spot.Top) - up).Len * World.R, lean = Math.Acos(Math.Clamp(M.Dot(ship.Ey, up), -1, 1)) * 180 / Math.PI, left = LaunchAutopilot.DvLeft(ship, true);
            var (spareM, _, _) = TipSpare(ship); Check(off && AirlessPilot.Phase == AirlessPilot.Landed && miss < 30 && lean < 8 && spareM > 5 && ship.Vel.Len < .5 && Vessels.All.Count == 1, $"onto Mars: a Starship of {ship.Mass / 1000:0} t stands {miss:0.0} m from the place, leaning {lean:0.0} degrees (it would tip over {spareM:0.0} more), after {took / 60:0} minutes; about {say.Dv:0} m/s said, {have - left:0} spent{(say.Ok ? "" : ": " + say.Why)}{(AirlessPilot.Phase == AirlessPilot.Failed ? "; " + AirlessPilot.State : "")}");
            if (verbose) Console.WriteLine("  " + string.Join("\n  ", OrbitAutopilot.Log) + "\n  --\n  " + string.Join("\n  ", AirlessPilot.Log));
            if (verbose) { var (sp, ed, hc) = TipSpare(ship); Console.WriteLine($"  Mars, landed: leaning {lean:0.0} degrees; its centre of mass {hc:0.0} m over its feet, {ed:0.0} m from the nearest edge of their square: it tips over past {sp:0.0} degrees more"); }
            var goal = new OrbitPlan.Goal { Peri = h0, Apo = h0 }; var can = OrbitAutopilot.Look(ship, goal, left); bool go = OrbitAutopilot.Start(ship, goal, out string why); took = Fly(9000); var e = OrbitPlan.Of(ship.ToWorld(ship.CoM), Turning.Seen(ship)); double used = left - LaunchAutopilot.DvLeft(ship, true);
            Check(go && can.Ok && AirlessPilot.Phase == AirlessPilot.Done && Math.Abs(e.PeriAlt - h0) < 2500 && Math.Abs(e.ApoAlt - h0) < 2500 && used < can.Dv && ship.Count <= blocks + 12, $"and up again into an orbit of {e.PeriAlt / 1000:0.0} x {e.ApoAlt / 1000:0.0} km in {took / 60:0} minutes: {used:0} m/s ({can.Dv:0} said){(go ? "" : ": " + why)}{(AirlessPilot.Phase == AirlessPilot.Failed ? "; " + AirlessPilot.State : "")}");
            // ---- with parachutes (AirlessPilot.Under), against the same without: a small lander, and a Starship with one big and one braking one on its nose
            foreach (string kind in new[] { "Lander", "Starship" })
            {
                var res = new List<(double spent, double said, double miss, double lean, bool ok, string log)>(); foreach (bool with in new[] { false, true })
                {
                    Vessels.Clear(); GasRooms.Reset(); V3 o = at * (World.R + h0); Vessel w;
                    if (kind == "Lander") { w = BuildHopper("Lander", o, at, fwd, M.Cross(at, fwd)); if (!Vessels.All.Contains(w)) Vessels.Add(w); if (with) { int py = w.MaxY; foreach (var (x, z) in w.Cells().Where(q => q.y == py).Select(q => (q.x, q.z)).ToList()) PutPart(w, x, py + 1, z, GameAssets.BlockReg.Id("parachute"), "up"); } }
                    else { w = DemoWorld.BuildStarship(o, at, fwd, M.Cross(at, fwd), 1000, 300000, 0, out _); w.Asleep = false; w.Vel = fwd * 300; VesselSplit.Stage(w); VesselSplit.Stage(w); w = Vessels.All.First(q => VesselPhysics.Get(q).Pod != null); w.Throttle = 0; foreach (var q in Vessels.All.Where(q => q != w).ToList()) Vessels.Remove(q); if (with) AddParachutes(w); }
                    w.RefreshContents(); VesselPhysics.WeighTanks(w); w.Asleep = false; V3 cc = w.ToWorld(w.CoM); w.Vel = Turning.Against(cc, M.Nrm(M.Cross(n, cc)) * Math.Sqrt(PlanetBody.Mu / cc.Len)); w.AngVel = new V3(); int k = VesselPhysics.Get(w).Chutes.Count; double kg = w.Mass, had = LaunchAutopilot.DvLeft(w, true);
                    var sp = LandingSite.Find(.02, 2.2); var look = LandingSite.Look(w, sp, had); if (look.Ok) OrbitAutopilot.Start(w, look.Goal, out _, sp.Top); Fly(20000); for (int i = 0; i < 50; i++) VesselPhysics.Tick(.1); cc = w.ToWorld(w.CoM); V3 uu = M.Nrm(cc);
                    res.Add((had - LaunchAutopilot.DvLeft(w, true), look.Dv, (M.Nrm(sp.Top) - uu).Len * World.R, Math.Acos(Math.Clamp(M.Dot(w.Ey, uu), -1, 1)) * 57.3, look.Ok && AirlessPilot.Phase == AirlessPilot.Landed, look.Ok ? AirlessPilot.State : look.Why)); if (verbose) Console.WriteLine($"  MARS {kind} {kg / 1000:0.0} t, {k} parachutes:\n    " + string.Join("\n    ", AirlessPilot.Log));
                }
                Check(res.All(q => q.ok && q.miss < 30 && q.lean < 8) && (kind == "Lander" ? res[1].spent < res[0].spent * .4 : AirlessPilot.Log.Any(l => l.Contains("stay packed")) && res[1].spent < res[0].spent * 1.05) && (kind == "Starship" || res[1].spent < res[1].said), $"a {kind} onto Mars with parachutes{(kind == "Lander" ? "" : ", too few for it (they stay packed)")}: {res[1].spent:0} m/s ({res[1].said:0} said), without {res[0].spent:0} ({res[0].said:0}); {res[1].miss:0.0} m from the place, leaning {res[1].lean:0.0} degrees{(res.All(q => q.ok) ? "" : ": " + string.Join(" / ", res.Select(q => q.log)))}");
            }
        }
        finally { AirlessPilot.Abort(); OrbitAutopilot.Abort(); P.on = wasOn; WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; }
    }

    /// <summary>How far a landed vessel may yet lean before it tips over (degrees): its centre of mass over the nearest edge of its feet's square
    /// (landing leg feet, else its lowest cells), and its centre of mass's height over them (m).</summary>
    static (double spare, double edge, double height) TipSpare(Vessel v)
    {
        int foot = GameAssets.BlockReg.Id("landing_leg_foot"); var feet = v.Cells().Where(q => q.id == foot).Select(q => v.ToWorld(new V3(q.x + .5, q.y, q.z + .5))).ToList();
        if (feet.Count < 3) { int lo = v.Cells().Min(q => q.y); feet = v.Cells().Where(q => q.y == lo).Select(q => v.ToWorld(new V3(q.x + .5, q.y, q.z + .5))).ToList(); }
        V3 com = v.ToWorld(v.CoM), up = M.Nrm(com), ax = M.Nrm(M.Cross(up, new V3(0, 0, 1))), az = M.Cross(ax, up);
        var pts = feet.Select(f => (x: M.Dot(f - com, ax), z: M.Dot(f - com, az), y: M.Dot(f - com, up))).ToList(); double h = -pts.Average(q => q.y);
        // the edges of the hull of the feet seen from above (four feet: a square), the centre's distance to the nearest
        var hull = pts.OrderBy(q => Math.Atan2(q.z, q.x)).ToList(); double edge = double.MaxValue;
        for (int i = 0; i < hull.Count; i++) { var a = hull[i]; var b = hull[(i + 1) % hull.Count]; double ex = b.x - a.x, ez = b.z - a.z, len = Math.Sqrt(ex * ex + ez * ez); if (len < 1e-6) continue; edge = Math.Min(edge, Math.Abs(ex * a.z - ez * a.x) / len); }
        return (Math.Atan2(edge, h) * 180 / Math.PI, edge, h);
    }
}
