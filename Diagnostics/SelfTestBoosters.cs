namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>Boosters at a rocket's sides (VESSELS.md section 73): Space, the numbers, how they come off, a climb into orbit by the autopilot.</summary>
    static void BoosterTest()
    {
        bool wasOn = P.on; double mult = Reentry.Mult;
        try
        {
            World.InitWorldData(0, 0, Universe.Find("Earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); Vessels.Clear(); P.on = false; Orrery.Season(false); Reentry.Mult = Reentry.LifeSize;
            Vessel High(int n) { Vessels.Clear(); V3 up = M.Nrm(new V3(.3, .5, .8)), ex = M.Nrm(M.Cross(up, new V3(0, 0, 1))); var v = DemoWorld.BuildBoosterRocket("Rocket", n, up * (World.R + 400000), ex, up, M.Cross(ex, up)); Vessels.Add(v); v.RefreshContents(); VesselPhysics.WeighTanks(v); return v; }
            int Lit(Vessel v) => VesselPhysics.Get(v).Main.Count(e => v.Engines.Contains(e.Key));
            void Dry(Vessel v, SideBoosters.Booster b) { foreach (var t in VesselPhysics.Get(v).Tanks) if (SideBoosters.Of(v).Of(Vessel.CellKey(t.X, t.Y, t.Z)) == b) v.Entity(t.X, t.Y, t.Z).SetNum("fill", 0); v.RefreshContents(); VesselPhysics.WeighTanks(v); }
            // ---- what is a booster and what is none
            var r0 = High(0); var s0 = SideBoosters.Of(r0); double dv0 = FlightData.Make(r0, null, false).Dv; string first0 = VesselSplit.Stage(r0); int lit0 = Lit(r0);
            var r2 = High(2); var s2 = SideBoosters.Of(r2); var fd = FlightData.Make(r2, null, false);
            Check(s0 == null && lit0 == 3 && s2 is { Boosters.Count: 2, Core.Count: 3 } && s2.Boosters.All(b => b.Engines.Count == 3 && b.Holds.Count == 2), $"a rocket without them has none and lights its {lit0} engines; one with two: {s2?.Boosters.Count} boosters on {s2?.Boosters.Sum(b => b.Holds.Count)} decouplers, {s2?.Core.Count} engines between them");
            // ---- the numbers: worked out here step by step, against the flight computer's
            double g0 = VesselPart.G0, m = r2.Mass, ve = 452 * g0, flow = 200000 / ve; double Fill(Func<VesselPhysics.TankCell, bool> which, string prop) => VesselPhysics.Get(r2).Tanks.Where(t => t.Prop == prop && which(t)).Sum(t => r2.Entity(t.X, t.Y, t.Z).Num("fill"));
            double Can(Func<VesselPhysics.TankCell, bool> which) => Math.Min(Fill(which, "liquid_hydrogen") * 7, Fill(which, "liquid_oxygen") * 7 / 6);
            double one = Can(t => t.X >= 3), mid = Can(t => Math.Abs(t.X) <= 1 && t.Y <= 5), tb = one / (3 * flow), dvWith = ve * Math.Log(m / (m - 9 * flow * tb)); var parts = VesselSplit.Apart(r2, VesselPhysics.Get(r2).Decouplers).part;
            double boost = r2.Cells().Where(c => Math.Abs(c.x) >= 3).Sum(c => Vessel.CellMass(c.id, r2.Entity(c.x, c.y, c.z), c.state)), m2 = m - boost - 3 * flow * tb, dvAfter = ve * Math.Log(m2 / (m2 - (mid - 3 * flow * tb)));
            Check(fd.Stages.Count == 4 && fd.Stages[0].Side && fd.Stages[0].Name == "2 SIDE BOOSTERS" && fd.Stages[1].Name == "STAGE 1" && Math.Abs(fd.Stages[0].Dv - dvWith) < 5 && Math.Abs(fd.Stages[1].Dv - dvAfter) < 5 && Math.Abs(LaunchAutopilot.DvLeft(r2) - dvWith - dvAfter) < 10,
                $"the flight computer: {string.Join(", ", fd.Stages.Select(s => $"{s.Name} {s.Dv:0} m/s"))} (worked out here {dvWith:0} with them and {dvAfter:0} after); {fd.Dv:0} m/s in all, {dv0:0} without boosters");
            // ---- they feed the stage between them: the numbers, worked out here, and then burnt
            {
                double all = 2 * one, fedWith = ve * Math.Log(m / (m - all)), m3 = m - boost, fedAfter = ve * Math.Log(m3 / (m3 - mid)); r2.BoostersFeed = true; var ff = FlightData.Make(r2, null, false); double said = LaunchAutopilot.DvLeft(r2);
                Check(Math.Abs(ff.Stages[0].Dv - fedWith) < 5 && Math.Abs(ff.Stages[1].Dv - fedAfter) < 5 && Math.Abs(said - fedWith - fedAfter) < 10 && fedWith + fedAfter > dvWith + dvAfter + 100, $"feeding it: {ff.Stages[0].Dv:0} and {ff.Stages[1].Dv:0} m/s (worked out here {fedWith:0} and {fedAfter:0}), {fedWith + fedAfter - dvWith - dvAfter:0} more than without; burns {ff.Stages[0].BurnTime:0} s (without {fd.Stages[0].BurnTime:0})");
                (double full, double t, double kg, double left) Burnt(bool feed)
                {
                    var q = High(2); q.BoostersFeed = feed; q.Asleep = false; VesselSplit.Stage(q); q.Throttle = 1; var qs = SideBoosters.Of(q); double Core() => VesselPhysics.Get(q).Tanks.Where(x => Math.Abs(x.X) <= 1 && x.Y <= 5).Sum(x => q.Entity(x.X, x.Y, x.Z).Num("fill")); double c0 = Core(), m0 = q.Mass, t = 0; while (t < 400 && !qs.Boosters.All(b => b.Spent(q))) { VesselPhysics.Tick(.05); t += .05; qs = SideBoosters.Of(q); } return (Core() / c0, t, m0 - q.Mass, qs.Boosters.Sum(b => SideBoosters.Burnable(q, b.Engines)));
                }
                var on = Burnt(true); var not = Burnt(false); Check(on.full > .985 && not.full < .9 && Math.Abs(on.t - ff.Stages[0].BurnTime) < 1.5 && Math.Abs(on.kg / (9 * flow * on.t) - 1) < .02 && on.left < 50, $"burnt: after {on.t:0} s the boosters are dry and the stage between them is {on.full * 100:0.0} % full (without feeding after {not.t:0} s {not.full * 100:0} %); {on.kg / 1000:0.0} t gone, {9 * flow * on.t / 1000:0.0} t is what nine engines burn");
                var none = High(2); foreach (var d in VesselPhysics.Get(none).Decouplers.Where(d => Math.Abs(d.North.Y) < .5).ToList()) none.Set(d.X, d.Y, d.Z, GameAssets.BlockReg.Id("decoupler"), none.StateAt(d.X, d.Y, d.Z)); var ns = SideBoosters.Of(none); Check(ns != null && ns.Boosters.All(b => SideBoosters.Line(none, ns, b) == 0), "on plain decouplers they have no line to feed it by");
                r2 = High(2); s2 = SideBoosters.Of(r2);
            }
            // ---- no parachute into the flames: climbing under power, but with the engines shut, or coming down on them
            {
                var q = High(0); var qc = VesselPhysics.Get(q).Chutes; V3 up = q.Ey, low = up * (World.R + 3000); q.Pos += low - q.ToWorld(q.CoM); q.Vel = up * 100; q.Asleep = false; VesselSplit.Stage(q); q.Throttle = 1; VesselPhysics.Tick(.02); string s1 = Parachutes.Press(q); var w1 = Parachutes.Why(q, qc[0]); q.Vel = up * -100; VesselPhysics.Tick(.02); var w2 = Parachutes.Why(q, qc[0]); q.Vel = up * 100; q.Throttle = 0; VesselPhysics.Tick(.02); var w3 = Parachutes.Why(q, qc[0]);
                Check(w1 == Parachutes.Bar.Flame && w2 == Parachutes.Bar.None && w3 == Parachutes.Bar.None, $"climbing at full power no parachute opens: \"{s1}\"; coming down on the engines it does ({w2}), and climbing without them ({w3})"); r2 = High(2); s2 = SideBoosters.Of(r2);
            }
            // ---- Space, Space, Space
            int blocks = r2.Count, core = r2.Cells().Count(c => Math.Abs(c.x) <= 2); string a = VesselSplit.Stage(r2); int lit = Lit(r2); string b2 = VesselSplit.Stage(r2); int litAfter = Lit(r2); var off = Vessels.All.Where(o => o != r2).ToList();
            V3 side = r2.Ex; double Out(Vessel o) => Math.Abs(M.Dot(o.Vel - r2.Vel, side)); double turn = off.Count > 0 ? off.Max(o => o.AngVel.Len) * 180 / Math.PI : 99, slow = off.Count > 0 ? off.Min(Out) : 0;
            Check(lit == 9 && off.Count == 2 && r2.Count == core && off.Sum(o => o.Count) == blocks - core && litAfter == 3 && off.All(o => o.Throttle == 0) && slow > 1 && turn < 1, $"Space: \"{a}\"; Space: \"{b2}\": {off.Count} vessels go outward at {slow:0.0} m/s, turning {turn:0.00} deg/s, their engines shut; {litAfter} engines burn on");
            string c3 = VesselSplit.Stage(r2); Check(r2.Get(0, 7, 0) != 0 && r2.Get(0, 1, 0) == 0 && Lit(r2) == 1, $"Space again: \"{c3}\": the second stage");
            // ---- burnt out ones only: of four one is dry before the others; then empty ones, the middle of whose mass is by their engines
            var r4 = High(4); VesselSplit.Stage(r4); var set = SideBoosters.Of(r4); Dry(r4, set.Boosters[0]); foreach (var e in set.Boosters[0].Engines) e.Out = true; string d1 = VesselSplit.Stage(r4); int left = SideBoosters.Of(r4)?.Boosters.Count ?? 0; var lone = Vessels.All.First(o => o != r4); double spin = lone.AngVel.Len * 180 / Math.PI, fast = (lone.Vel - r4.Vel).Len;
            Check(left == 3 && Lit(r4) == 12 && spin < 1 && fast > 1, $"one of four is dry: \"{d1}\", {left} stay and {Lit(r4)} engines burn; the empty one ({lone.Mass / 1000:0.0} t) goes at {fast:0.0} m/s, turning {spin:0.00} deg/s");
            // ---- up from the ground into orbit by the autopilot
            LandingSite.Spot spot = null; for (int i = 0; i < 400; i++) { spot = LandingSite.Find(.03 + .004 * (i % 60), i * .37); if (spot.Ok && spot.Rough < 1 && spot.Alt > 3) break; }
            double plain = 0; foreach (var (n, feed) in new[] { (2, false), (2, true), (4, false) })
            {
                Vessels.Clear(); V3 ey = M.Nrm(spot.Top), ex = M.Nrm(M.Cross(ey, new V3(0, 0, 1))); var v = DemoWorld.BuildBoosterRocket("Rocket", n, spot.Top + ey * .02 - (ex + M.Cross(ex, ey)) * .5, ex, ey, M.Cross(ex, ey)); Vessels.Add(v); v.RefreshContents(); VesselPhysics.WeighTanks(v); v.Asleep = false; v.BoostersFeed = feed; for (int i = 0; i < 100; i++) VesselPhysics.Tick(.05);
                int whole = v.Cells().Count(c => Math.Abs(c.x) <= 2 && Math.Abs(c.z) <= 2), each = (v.Count - whole) / n; double have = FlightData.Make(v, null, false).Dv; bool go = LaunchAutopilot.StartToOrbit(v, new OrbitPlan.Goal { Peri = 100000, Apo = 100000 }, out string why); double t = 0, gone = -1, near = 1e9; List<Vessel> fallen = null;
                while (go && t < 9000 && (LaunchAutopilot.V != null && LaunchAutopilot.Phase < LaunchAutopilot.Done || OrbitAutopilot.V != null)) { double dt = gone >= 0 && t - gone < 20 || LaunchAutopilot.V != null ? .1 : 1; VesselPhysics.Tick(dt); t += dt; if (gone < 0 && Vessels.All.Count > 1) { gone = t; fallen = Vessels.All.Where(o => o != (LaunchAutopilot.V ?? v)).ToList(); } if (gone >= 0 && t - gone < 20) v = LaunchAutopilot.V ?? v; if (gone >= 0 && t - gone is > 19.9 and < 20.05) near = fallen.Min(o => Vessels.All.Contains(o) && o.Count == each && v.Count == whole ? (o.ToWorld(o.CoM) - v.ToWorld(v.CoM)).Len : 0); }
                v = Vessels.All.FirstOrDefault(o => VesselPhysics.Get(o).Pod != null) ?? v; var el = OrbitPlan.Of(v.ToWorld(v.CoM), Turning.Seen(v)); if (Environment.GetEnvironmentVariable("SELFTEST_VERBOSE") != null) foreach (string l in LaunchAutopilot.Log.Concat(OrbitAutopilot.Log)) Console.WriteLine("    " + l);
                Check(go && fallen?.Count == n && near > 50 && el.PeriAlt > 90000 && el.ApoAlt < 115000, $"{n} boosters{(feed ? " that feed the stage between them" : "")}, the autopilot: {(go ? "" : why + "; ")}{fallen?.Count ?? 0} let go at {gone:0} s, whole and {near:0} m off 20 s later; in orbit at {el.PeriAlt / 1000:0} x {el.ApoAlt / 1000:0} km after {t:0} s, {FlightData.Make(v, null, false).Dv:0} of {have:0} m/s left"); double rest = FlightData.Make(v, null, false).Dv; if (n == 2 && !feed) plain = rest; if (feed) Check(rest > plain + 100, $"fed it has {rest - plain:0} m/s more left up there");
            }
        }
        finally { Reentry.Mult = mult; P.on = wasOn; if (LaunchAutopilot.V != null) LaunchAutopilot.Abort(); if (OrbitAutopilot.V != null) OrbitAutopilot.Abort(); Vessels.Clear(); WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); TestWorld(); }
    }
}
