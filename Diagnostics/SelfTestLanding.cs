namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// The landing autopilot's last part (VESSELS.md section 28): the Starship's ship alone (its booster dropped), 150 t of propellant, falling
    /// tail first 2.5 km (steady gravity and sea-level air: the self-test's planet is small), 150 m off a launch pad, at 150 m/s down and 30 across; P: its landing burn puts its
    /// landing legs out and sets it down upright on the pad's middle, slowly; on its legs it settles. (The whole way down from orbit on the game's planet: --landtest, a minute headless.)
    /// </summary>
    static void LandingTest()
    {
        int pad = GameAssets.BlockReg.Id("launch_pad");
        var (_, _, g) = SpotInFront(40); int bi = BlockAccess.P2b(g.X, g.Y, g.Z); int f = PF, x0 = PX, y0 = PY + 24, z0 = PZ;
        for (int dy = -1; dy <= 4; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                {
                    long k = ck(bi, f, (x0 >> 5) + dx, (y0 >> 5) + dy, (z0 >> 5) + dz);
                    if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = bi, face = f, cx = (x0 >> 5) + dx, cy = (y0 >> 5) + dy, cz = (z0 >> 5) + dz }; AddChunk(c); }
                    ChunkGenerator.Ensure(c); c.built = true;
                }
        for (int y = -1; y <= 120; y++) for (int z = -10; z <= 10; z++) for (int x = -10; x <= 10; x++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, y == -1 && Math.Abs(x) <= 7 && Math.Abs(z) <= 7 ? pad : 0);
        bool onWas = P.on, padWas = LandingAutopilot.HasPad; V3 padTopWas = LandingAutopilot.PadTop; P.on = false;
        try
        {
            Vessels.Clear(); GasRooms.Reset();
            var b = new BlockPos(false, bi, f, x0, y0 - 1, z0); var (ax, upg, az) = b.Axes();
            V3 up = M.Nrm(upg), ex = M.Nrm(ax - up * M.Dot(ax, up)), ez = M.Cross(ex, up);
            V3 top = b.Center + up * .5; LandingAutopilot.SetPad(top);
            var ss = DemoWorld.BuildStarship(top + up * 2500 - ex * 150 - up * (DemoWorld.SsY0 + DemoWorld.SsShipBottom), ex, up, ez, 1000, 150000, 0, out string rep);
            if (ss == null) { Check(false, "the demo Starship builds: " + rep); return; }
            // ---- liftoff lights the booster, engines lit already or not, and never lets it go; P refuses a rocket standing on its pad
            {
                int n0 = Vessels.All.Count, c0 = ss.Count; string l1 = VesselSplit.Light(ss); int lit1 = ss.Engines.Count; ss.Throttle = 0; string l2 = VesselSplit.Light(ss);
                bool kept = Vessels.All.Count == n0 && ss.Count == c0 && ss.Engines.Count == lit1 && lit1 == 33;
                ss.Engines.Clear(); ss.Throttle = 0; ss.Asleep = true; bool refused = !LandingAutopilot.Start(ss, out string pw) && ss.Engines.Count == 0;
                Check(kept && refused, $"a Starship on its pad: lighting it twice lights {lit1} engines and lets no stage go ({l1}; {l2}); the landing autopilot leaves it alone ({pw})");
            }
            {   // ---- the flight computer's stages: two, their masses adding up to the vessel's, the booster's engines and thrust, the ship's tanks and speed
                var d = FlightData.Make(ss, null, false); var s1 = d.Stages[0]; var s2 = d.Stages[^1]; var inf = VesselPhysics.Get(ss);
                double th = inf.Engines.Where(e => !e.D.Rcs && e.Y < DemoWorld.SsY0 + DemoWorld.SsBoosterTop).Sum(e => e.D.ThrustVac), dv2 = s2.ThrustVac / s2.Flow * Math.Log(s2.Mass / (s2.Mass - s2.Burnable));
                Check(d.Stages.Count == 2 && Math.Abs(d.Mass - ss.Mass) < 1e-6 * ss.Mass && s1.Engines.Where(e => !e.Rcs).Sum(e => e.Count) == 33 && s2.Engines.Where(e => !e.Rcs).Sum(e => e.Count) == 6 && Math.Abs(s1.ThrustVac - th) < 1 && Math.Abs(s1.MassLit - ss.Mass) < 1
                      && Math.Abs(s2.PropKg - 150000) < 2000 && Math.Abs(s2.Dv - dv2) < .01 && Math.Abs(d.Dry + d.PropKg + d.ThrusterKg - d.Mass) < 1e-6 && d.Pic != null && d.Pic.Tanks.Count == 4,
                      $"the flight computer: {d.Stages.Count} stages of {s1.Mass / 1000:0.0} and {s2.Mass / 1000:0.0} t, together {d.Mass / 1000:0.0} of {ss.Mass / 1000:0.0} t; {s1.Engines.Where(e => !e.Rcs).Sum(e => e.Count)} and {s2.Engines.Where(e => !e.Rcs).Sum(e => e.Count)} engines, {s1.ThrustVac / 1e6:0.0} MN; the ship's {s2.PropKg / 1000:0.0} t give {s2.Dv:0} m/s; 4 tanks in its side view ({d.Pic?.Tanks.Count})");
            }
            // ---- engine groups: ready-made, switched, limited, saved, the thrusters of one put off; then staged: each group goes with its engines
            int boosterGroups = 0, shipGroups = 0;
            {
                var d = FlightData.Make(ss, null, false); int made = EngineGroups.Standard(ss, e => d.StageOfSeg(e.Seg)?.No ?? 0, _ => true); var inf = VesselPhysics.Get(ss); V3 com = ss.ToWorld(ss.CoM);
                var ce = ss.Groups.First(g => g.Name == "S1 CENTRE"); var ou = ss.Groups.First(g => g.Name == "S1 OUTER"); EngineGroups.Switch(ss, ce, true); int litC = ss.Engines.Count; EngineGroups.Switch(ss, ou, true); ou.Limit = .5; ss.Throttle = 1;
                double one = inf.Engines.First(e => ce.Cells.Contains(e.Key)).D.Thrust(0), th = VesselPhysics.Burn(ss, inf, com, 0, .001).thrust, want = one * (ce.Cells.Count + ou.Cells.Count * .5);
                EngineGroups.Switch(ss, ou, false); double th2 = VesselPhysics.Burn(ss, inf, com, 0, .001).thrust; ss.Throttle = 0;
                var rcs = new EngineGroup { Name = "THRUSTERS", Cells = inf.Engines.Where(e => e.D.Rcs).Select(e => e.Key).ToHashSet() }; ss.Groups.Add(rcs); ss.Trans = new V3(1, 0, 0); double f1 = VesselPhysics.Burn(ss, inf, com, 0, .001).F.Len; EngineGroups.Switch(ss, rcs, false); double f2 = VesselPhysics.Burn(ss, inf, com, 0, .001).F.Len; ss.Trans = new V3();
                string j1 = EngineGroups.Save(ss).ToJsonString(); EngineGroups.Load(ss, System.Text.Json.Nodes.JsonNode.Parse(j1)); bool same = EngineGroups.Save(ss).ToJsonString() == j1 && ss.Groups.Count == 5 && ss.RcsOff.Count == rcs.Cells.Count; EngineGroups.Switch(ss, ss.Groups[^1], true); ss.Groups.RemoveAt(4);
                var js = d.Joints(); var dk = d.Docks();
                Check(made == 4 && ce.Cells.Count + ou.Cells.Count == 33 && litC == ce.Cells.Count && Math.Abs(th / want - 1) < 1e-6 && Math.Abs(th2 / (one * ce.Cells.Count) - 1) < 1e-6 && f1 > 100 && f2 < 1e-6 && same && ss.RcsOff.Count == 0,
                      $"engine groups: {made} ready-made ({ce.Cells.Count} in the booster's centre, {ou.Cells.Count} outer); the outer at 50 % gives {th / 1e6:0.0} of {want / 1e6:0.0} MN, off {th2 / 1e6:0.0}; thrusters push {f1 / 1000:0.0} kN, switched off {f2 / 1000:0.0}; saved and loaded the same");
                Check(js.Count == 1 && js[0].Hull && js[0].A == "STAGE 1" && js[0].B == "STAGE 2" && dk.Count == 1 && !dk[0].Docked && dk[0].Hatch && d.Legs.Count == 4, $"the flight computer lists {js.Count} decoupler ({(js.Count > 0 ? js[0].A + " / " + js[0].B : "-")}), {dk.Count} docking hatch, {d.Legs.Count} landing legs");
                ss.Engines.Clear(); ss.Throttle = 0;
            }
            ss.Asleep = false; VesselSplit.Stage(ss); VesselSplit.Stage(ss); ss.Throttle = 0;
            foreach (var o in Vessels.All) { var en = VesselPhysics.Get(o).Engines.Select(e => e.Key).ToHashSet(); foreach (var eg in o.Groups) if (eg.Cells.IsSubsetOf(en)) { if (VesselPhysics.Get(o).Pod != null) shipGroups++; else boosterGroups++; } }
            Check(shipGroups == 2 && boosterGroups == 2 && Vessels.All.Sum(o => o.Groups.Count) == 4, $"staged, the booster takes its {boosterGroups} engine groups and the ship keeps its {shipGroups}");
            // (the self-test's planet is 1.2 km across: gravity there falls to a quarter in 2.5 km. Steady gravity and sea-level air instead.)
            VesselPhysics.GravityOverride = p => up * -9.81; VesselPhysics.DensityOverride = 1.2; VesselPhysics.BarOverride = 1.01325;
            var ship = Vessels.All.FirstOrDefault(o => VesselPhysics.Get(o).Pod != null); foreach (var o in Vessels.All.Where(o => o != ship).ToList()) Vessels.Remove(o);
            if (ship == null) { Check(false, "the Starship's ship after staging"); return; }
            ship.Vel = up * -150 + ex * 30; ship.AngVel = new V3();
            bool started = LandingAutopilot.Start(ship, out string why); double t = 0;
            while (t < 300 && LandingAutopilot.V != null) { VesselPhysics.Tick(.1); t += .1; }
            // on its legs it settles (on its engines alone it balanced on one corner and another and never did)
            bool landed = LandingAutopilot.Phase == LandingAutopilot.Landed; double settle = 0; while (landed && settle < 40 && !ship.Asleep) { VesselPhysics.Tick(.1); settle += .1; }
            int strut = GameAssets.BlockReg.Id("landing_leg_strut"), legFoot = GameAssets.BlockReg.Id("landing_leg_foot");
            int legParts = ship.Cells().Count(q => q.id == strut || q.id == legFoot), feet = ship.Cells().Count(q => q.id == legFoot);
            V3 bot = ship.ToWorld(new V3(ship.CoM.X, ship.SMinY, ship.CoM.Z)), rel = bot - top;
            // standing on the pad beside it (8 m from its axis, past its legs) it doesn't carry the player; in its payload bay it does
            V3 axisFoot = ship.ToWorld(new V3(.5, ship.SMinY, .5)), side = axisFoot + ship.DirToWorld(new V3(8, 0, 0)) - up * M.Dot(axisFoot - top, up);
            bool besideIt = Riding.Attached(ship, side, up), inBay = Riding.Attached(ship, ship.ToWorld(new V3(-1.5, DemoWorld.SsY0 + 95 + .1, .5)), up); double hgt = M.Dot(rel, up), offPad = (rel - up * hgt).Len;
            double tilt = Math.Acos(Math.Clamp(M.Dot(ship.Ey, up), -1, 1)) * 180 / Math.PI;
            string log = string.Join(" | ", LandingAutopilot.Log.Where(l => l.Contains("landing burn") || l.Contains("touched") || l.Contains("FAILED")).Select(l => l.Trim()));
            if (LandingAutopilot.Phase != LandingAutopilot.Landed) foreach (var l in LandingAutopilot.Log) Console.WriteLine("  LANDINGTEST " + l);
            Check(!besideIt && inBay, $"landed, the ship carries the player in its payload bay ({(inBay ? "yes" : "NO")}), not standing on the pad beside it ({(besideIt ? "IT DID: they rocked with it" : "no")})");
            Check(started && landed && offPad < 3 && tilt < 5 && Math.Abs(hgt) < 1 && feet == 4 && legParts == 12 && ship.Asleep,
                  $"the Starship's ship falling 2.5 km, 150 m off a launch pad: the landing autopilot puts its 4 landing legs out ({feet} feet, {legParts} parts) and sets it down {offPad:0.0} m from the pad's middle, tipped {tilt:0.0} degrees; on its legs it settles ({(ship.Asleep ? $"asleep after {settle:0.0} s" : "STILL ROCKING")}) ({log})");
        }
        finally
        {
            VesselPhysics.GravityOverride = null; VesselPhysics.DensityOverride = null; VesselPhysics.BarOverride = null;
            LandingAutopilot.Abort(); if (padWas) LandingAutopilot.SetPad(padTopWas); else LandingAutopilot.HasPad = false;
            Vessels.Clear(); GasRooms.Reset(); P.on = onWas;
            for (int y = -1; y <= 120; y++) for (int z = -10; z <= 10; z++) for (int x = -10; x <= 10; x++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, 0);
        }
    }
}
