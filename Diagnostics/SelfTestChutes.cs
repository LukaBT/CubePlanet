namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>A capsule: 3 x 3 x 3 blocks (hull skin, a cross of heavy hull at the bottom, a command pod in the middle of its top layer with reaction wheels round it), on its top the
    /// parachutes asked for (in a row, or round a drogue in the middle); its middle at pos, upright along up but leaning by lean radians, moving at vel.</summary>
    static Vessel BuildCapsule(string name, V3 pos, V3 up, V3 vel, int mains, bool drogue, double lean = 0)
    {
        V3 ex = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))), ez = M.Cross(ex, up), ey = M.Nrm(up * Math.Cos(lean) + ex * Math.Sin(lean)); ex = M.Nrm(M.Cross(ey, ez));
        var v = new Vessel { Name = name, Asleep = false, Sas = false, Ex = ex, Ey = ey, Ez = ez, Pos = pos }; int iron = GameAssets.BlockReg.Id("hull_skin");
        for (int x = -1; x <= 1; x++) for (int y = 0; y <= 2; y++) for (int z = -1; z <= 1; z++) PutPart(v, x, y, z, y == 0 && x * z == 0 ? GameAssets.BlockReg.Id("pressure_hull") : y < 2 ? iron : GameAssets.BlockReg.Id(x == 0 && z == 0 ? "command_pod" : "reaction_wheel"));
        if (drogue) PutPart(v, 0, 3, 0, GameAssets.BlockReg.Id("drogue_parachute"), "up");
        var at = drogue ? new[] { (1, 0), (-1, 0), (0, 1), (0, -1) } : mains == 1 ? new[] { (0, 0) } : new[] { (1, 0), (-1, 0), (0, 0) }; for (int i = 0; i < mains; i++) PutPart(v, at[i].Item1, 3, at[i].Item2, GameAssets.BlockReg.Id("parachute"), "up");
        Vessels.Add(v); v.RefreshContents(); v.Pos += pos - v.ToWorld(v.CoM); v.Vel = vel; return v;
    }

    /// <summary>Parachutes (VESSELS.md section 68): a capsule comes down under them as fast as its mass, the planet's gravity and its air say, on Earth, Mars and
    /// Titan; upright; no harder than asked; torn when opened too fast; nothing without air; packed, saved and loaded.</summary>
    static void ParachuteTest()
    {
        bool wasOn = P.on; string dir = Path.Combine(Path.GetTempPath(), $"cubeplanet_chutes_{Environment.ProcessId}");
        try
        {
            foreach (string world in new[] { "earth", "mars", "titan", "moon" })
            {
                World.InitWorldData(0, 0, Universe.Find(world, out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); P.on = false;
                string W = World.Planet.Name; var spot = LandingSite.Find(.3, 1.1 + Nudge * .01); V3 top = spot.Top, up = M.Nrm(top), side = M.Nrm(M.Cross(up, new V3(0, 0, 1)));
                double g = VesselPhysics.SurfaceG(top), rho = VesselPhysics.DensityAt(top); int St(Vessel q, int i) => Parachutes.State(q, VesselPhysics.Get(q).Chutes[i]);
                bool All(Vessel q, int s) => VesselPhysics.Get(q).Chutes.All(c => Parachutes.State(q, c) == s);
                double Lean(Vessel q) => Math.Acos(Math.Clamp(M.Dot(q.Ey, M.Nrm(q.ToWorld(q.CoM))), -1, 1)) * 180 / Math.PI; double Over(Vessel q) => Parachutes.Alt(q.ToWorld(q.CoM));
                double Hung(Vessel q) => VesselPhysics.Get(q).Chutes.Sum(c => c.Pull) / (q.Mass * VesselPart.G0);
                if (world == "moon")
                {
                    var mv = BuildCapsule("Capsule", top + up * 1500, up, up * -20, 3, false); string said = Parachutes.Press(mv); VesselPhysics.Tick(.02); Check(All(mv, Parachutes.Packed) && Parachutes.Ready(mv) == (false, Parachutes.Bar.Airless), $"{W}: without air they can't be opened: \"{said}\"");
                    break;
                }
                // ---- from 3 km up, tipped over and turning, faster than it would land: they open by themselves at their height
                double fast = Math.Min(160, 6 * Math.Sqrt(2 * g * 10000 / (rho * 3400))); if (world == "earth") fast = 160;
                var v = BuildCapsule("Capsule", top + up * 3000 + side * 5, up, up * -fast + side * 8, 3, false, 1.0); v.AngVel = side * .3; int blocks = v.Count; double m = v.Mass;
                foreach (var c in VesselPhysics.Get(v).Chutes) { var e = Parachutes.Ent(v, c); e.SetNum("auto", 1); }
                double cda = Parachutes.Areas(v).all, expect = Math.Sqrt(2 * m * g / (rho * cda)), T = 0, openAt = -1, felt = 0, leanLate = 0, vLate = 0; bool broke = false;
                while (T < 3000 && !v.Asleep)
                {
                    double alt = Over(v); VesselPhysics.Tick(.02); T += .02; if (!Vessels.All.Contains(v) || v.Count != blocks) { broke = true; break; }
                    if (openAt < 0 && St(v, 0) == Parachutes.Open) openAt = alt; if (alt > 10) felt = Math.Max(felt, Hung(v));
                    if (alt is < 60 and > 10) { leanLate = Math.Max(leanLate, Lean(v)); vLate = v.Vel.Len; }
                    if (verbose && (T < 60 ? Math.Floor(T / 4) != Math.Floor((T - .02) / 4) : Math.Floor(T / 200) != Math.Floor((T - .02) / 200))) Console.WriteLine($"    {W} {T:0} s: {alt:0} m, {v.Vel.Len:0.0} m/s, open {Parachutes.Ent(v, VesselPhysics.Get(v).Chutes[0]).Num("open"):0.00}, leaning {Lean(v):0} deg, {v.Accel.Len / VesselPart.G0:0.0} g");
                }
                Check(openAt is > 1300 and <= 1502, $"{W}: set to 1,500 m, the parachutes opened by themselves {openAt:0} m over the ground");
                Check(Math.Abs(vLate / expect - 1) < .06 && leanLate < 12, $"{W}: a capsule of {m / 1000:0.0} t (g {g:0.00}, air {rho:0.000} kg/m^3) comes down at {vLate:0.0} m/s under three (its formula {expect:0.0}), leaning at most {leanLate:0.0} degrees over the last 50 m; hardest pull {felt:0.0} g");
                Check(felt < 4.8, $"{W}: the parachutes never pulled much harder than the 4 g asked for: {felt:0.0} g (it tumbles as they open: swinging round it whips them through the air faster than it falls)");
                bool soft = expect < 9; if (soft) Check(!broke && v.Asleep && All(v, Parachutes.Used), $"{W}: it stands whole on the ground, its parachutes collapsed ({(broke ? "broken" : "whole")}, {T:0} s)"); else Check(broke || v.Count < blocks || vLate > 9, $"{W}: that is too fast to land on parachutes alone ({vLate:0} m/s)");
                if (world != "earth") { foreach (var o in Vessels.All.ToList()) Vessels.Remove(o); continue; }
                // ---- packed again, saved and loaded
                if (!broke) { string pk = Parachutes.Pack(v); Check(All(v, Parachutes.Packed), $"at rest they are packed again: \"{pk}\""); }
                foreach (var o in Vessels.All.ToList()) Vessels.Remove(o);
                var s = BuildCapsule("Capsule", top + up * 2000, up, up * -60, 2, true); string p1 = Parachutes.Press(s); Check(St(s, 0) + St(s, 1) + St(s, 2) == Parachutes.Open && Parachutes.Areas(s).open < 200, $"the first press opens the braking parachute only: \"{p1}\"");
                for (int i = 0; i < 100; i++) VesselPhysics.Tick(.02); string air = Parachutes.Pack(s); Check(Parachutes.Areas(s).open > 0, $"not packed in the air: \"{air}\"");
                double f0 = VesselPhysics.Get(s).Chutes.Sum(c => Parachutes.Ent(s, c).Num("open")), auto = 777; Parachutes.Ent(s, VesselPhysics.Get(s).Chutes[0]).SetNum("auto_h", auto); s.BoostersFeed = true;
                Directory.CreateDirectory(dir); WorldSave.SaveTo(dir, "chutes"); WorldSave.ResetWorldState(); WorldSave.LoadInto(dir, restorePlayer: false); var l = Vessels.All.FirstOrDefault(q => q.Name == "Capsule");
                Check(l != null && Math.Abs(VesselPhysics.Get(l).Chutes.Sum(c => Parachutes.Ent(l, c).Num("open")) - f0) < 1e-6 && Parachutes.Areas(l).open is > 0 and < 200 && VesselPhysics.Get(l).Chutes.Any(c => Parachutes.Ent(l, c).Num("auto_h") == auto), $"saved and loaded with its drogue {f0 * 100:0}% open and its settings"); Check(l?.BoostersFeed == true, "and with the word that its boosters feed the main rocket");
                foreach (var o in Vessels.All.ToList()) Vessels.Remove(o); P.on = false;
                // ---- too fast for the big one, not for the braking one
                double safe = Parachutes.SafeSpeed(DEFS[GameAssets.BlockReg.Id("parachute")].Vessel.Parachute, rho), sd = Parachutes.SafeSpeed(DEFS[GameAssets.BlockReg.Id("drogue_parachute")].Vessel.Parachute, rho), quick = (safe + sd) / 2;
                var a = BuildCapsule("Main", top + up * 1200, up, up * -quick, 1, false); string w1 = Parachutes.Press(a), w2 = Parachutes.Press(a); Check(St(a, 0) == Parachutes.Packed && Parachutes.Why(a, VesselPhysics.Get(a).Chutes[0]) == Parachutes.Bar.Fast, $"at {quick:0} m/s the big one (it bears {safe:0}) can't be opened, asked twice either: \"{w2}\"");
                a.Vel = up * -Parachutes.OpenUnder(VesselPhysics.Get(a).Chutes[0].D, rho) * .97; string w3 = Parachutes.Press(a); for (int i = 0; i < 200; i++) VesselPhysics.Tick(.02); Check(St(a, 0) == Parachutes.Open, $"just under the speed it says it opens and holds: \"{w3}\", {a.Vel.Len:0} m/s after 4 s");
                a.Vel = up * -quick * 1.5; for (int i = 0; i < 100 && St(a, 0) == Parachutes.Open; i++) VesselPhysics.Tick(.02); Check(St(a, 0) == Parachutes.Gone, "an open one dragged through the air that fast tears off"); Vessels.Remove(a);
                // ---- where it would not work either: hardly moving, under a block of the ship, standing on the ground
                a = BuildCapsule("Slow", top + up * 1200, up, new V3(), 1, false); a.Vel = WeatherWork.Blow(a.ToWorld(a.CoM)); w1 = Parachutes.Press(a); Check(St(a, 0) == Parachutes.Packed && Parachutes.Why(a, VesselPhysics.Get(a).Chutes[0]) == Parachutes.Bar.Slow, $"in air that does not stir past it: \"{w1}\"");
                a.Vel = up * -40; PutPart(a, 0, 4, 0, GameAssets.BlockReg.Id("hull_skin")); w1 = Parachutes.Press(a); bool under = Parachutes.Why(a, VesselPhysics.Get(a).Chutes[0]) == Parachutes.Bar.Covered; Check(St(a, 0) == Parachutes.Packed && under, $"a block on top of it: \"{w1}\""); Vessels.Remove(a);
                a = BuildCapsule("Down", top + up * 2, up, new V3(), 1, false); for (int i = 0; i < 400; i++) VesselPhysics.Tick(.02); w1 = Parachutes.Press(a); Check(St(a, 0) == Parachutes.Packed && Parachutes.Ready(a).why == Parachutes.Bar.Still, $"on the ground: \"{w1}\""); Vessels.Remove(a);
                var b = BuildCapsule("Drogue", top + up * 3500, up, up * -quick, 0, true); Parachutes.Press(b); double worst = 0; for (int i = 0; i < 750; i++) { VesselPhysics.Tick(.02); worst = Math.Max(worst, Hung(b)); }
                double vd = Math.Sqrt(2 * b.Mass * g / (rho * Parachutes.Areas(b).all)); Check(St(b, 0) == Parachutes.Open && b.Vel.Len < vd * 1.25 && worst < 4.3, $"the braking one (it bears {sd:0}) holds and slows it to {b.Vel.Len:0} m/s in 15 s (it ends at {vd:0}), pulling at most {worst:0.0} g"); Vessels.Remove(b);
            }
        }
        finally { P.on = wasOn; WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); TestWorld(); try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (IOException) { } }
    }

    /// <summary>Parachutes on the axis of a ship, on top of its highest straight block there: a big one, a braking one over it.</summary>
    static string AddParachutes(Vessel v)
    {
        var (tx, ty, tz) = v.Cells().Where(c => !v.InRing(c.x)).Where(c => Math.Abs(c.x + .5 - v.CoM.X) < 1 && Math.Abs(c.z + .5 - v.CoM.Z) < 1).OrderByDescending(c => c.y).Select(c => (c.x, c.y, c.z)).First();
        PutPart(v, tx, ty + 1, tz, GameAssets.BlockReg.Id("parachute"), "up"); PutPart(v, tx, ty + 2, tz, GameAssets.BlockReg.Id("drogue_parachute"), "up"); v.RefreshContents(); return $"on {DEFS[v.Get(tx, ty, tz)].Name} at {ty - v.CoM.Y:0} m over its middle";
    }

    /// <summary>The landing autopilot with parachutes aboard: the Starship's ship from an orbit onto a place of Earth, slowed by a braking parachute and a big one,
    /// its landing burn only for the speed they leave.</summary>
    static void ParachuteLandingTest()
    {
        bool only = Environment.GetEnvironmentVariable("CP_NOCHUTE") != null; if (!only) LandOnAPlace(false);
        LandOnAPlace(true); // (and without them: from here it once came down 837 m off and burnt its tanks empty standing there)
    }
    static void LandOnAPlace(bool none)
    {
        bool wasOn = P.on; double over = LandingAutopilot.Overshoot; if (double.TryParse(Environment.GetEnvironmentVariable("CP_LAND_OVER"), out double ov)) LandingAutopilot.Overshoot = ov; // (aimed short on purpose: can it still fly there?)
        try
        {
            World.InitWorldData(0, 0, Universe.Find(Environment.GetEnvironmentVariable("CP_CHBODY") ?? "earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); P.on = false; double h0 = LaunchAutopilot.ParkAlt + 8000;
            var ship = TripShip(h0, 130000); string where = none ? "none" : AddParachutes(ship); VesselPhysics.WeighTanks(ship); LandingSite.Spot spot = null; for (int i = 0; i < 100; i++) { spot = LandingSite.Find(.03 + Nudge * .02, 2.2 + Nudge * .1 + i * .05); if (spot.Ok) break; } double have = LaunchAutopilot.DvLeft(ship, true);
            var say = LandingSite.Look(ship, spot, have); if (!say.Ok) { Check(false, "it can land there: " + say.Why); return; }
            bool off = OrbitAutopilot.Start(ship, say.Goal, out string why, spot.Top); double t = 0, burnV = 0, burnDv = 0; int cells = ship.Count;
            while (t < 40000 && (OrbitAutopilot.V != null || LandingAutopilot.V != null))
            {
                double dt = Math.Min(60, Math.Max(.05, Math.Min(OrbitAutopilot.MaxDt, LandingAutopilot.MaxDt))); VesselPhysics.Tick(dt); t += dt;
                if (LandingAutopilot.Phase == LandingAutopilot.LandingBurn && burnV == 0) { burnV = ship.Vel.Len; burnDv = LaunchAutopilot.DvLeft(ship, true); }
            }
            if (verbose) Console.WriteLine("  " + string.Join("\n  ", OrbitAutopilot.Log.TakeLast(8)) + "\n  --\n  " + string.Join("\n  ", LandingAutopilot.Log));
            double left = LaunchAutopilot.DvLeft(ship, true); for (int i = 0; i < 300 && !ship.Asleep; i++) VesselPhysics.Tick(.1); V3 up = M.Nrm(ship.ToWorld(ship.CoM)); double lean = Math.Acos(Math.Clamp(M.Dot(ship.Ey, up), -1, 1)) * 180 / Math.PI, miss = (M.Nrm(spot.Top) - up).Len * R;
            Check(off && LandingAutopilot.Phase == LandingAutopilot.Landed && miss < 15 && lean < 5 && ship.Asleep, $"a Starship of {ship.Mass / 1000:0} t (parachutes {where}) from {h0 / 1000:0} km onto a place of {World.Planet.Name}: {miss:0.0} m from it, leaning {lean:0.0} degrees{(off ? "" : ": " + why)}");
            if (!none) Check(burnV is > 0 and < 100 && burnDv - left < 300 && VesselPhysics.Get(ship).Chutes.All(c => Parachutes.State(ship, c) == Parachutes.Used), $"its landing burn began at {burnV:0} m/s and took {burnDv - left:0} m/s (without parachutes, measured: from 300 m/s, 526); its parachutes held and collapsed at the end");
            else Console.WriteLine($"  without parachutes: the burn began at {burnV:0} m/s and took {burnDv - left:0} m/s");
        }
        finally { LandingAutopilot.Overshoot = over; LandingAutopilot.Abort(); OrbitAutopilot.Abort(); Pilot.Leave(); P.on = wasOn; WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); TestWorld(); }
    }
}
