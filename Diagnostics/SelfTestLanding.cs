namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// The landing autopilot's last part (VESSELS.md section 28): the Starship's ship alone (its booster dropped), 150 t of propellant, falling
    /// tail first 2.5 km (steady gravity and sea-level air: the self-test's planet is small), 150 m off a launch pad, at 150 m/s down and 30 across; P: its landing burn sets
    /// it down upright on the pad's middle, slowly. (The whole way down from orbit on the game's planet: --landtest, a minute headless.)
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
            ss.Asleep = false; VesselSplit.Stage(ss); VesselSplit.Stage(ss); ss.Throttle = 0;
            // (the self-test's planet is 1.2 km across: gravity there falls to a quarter in 2.5 km. Steady gravity and sea-level air instead.)
            VesselPhysics.GravityOverride = p => up * -9.81; VesselPhysics.DensityOverride = 1.2; VesselPhysics.BarOverride = 1.01325;
            var ship = Vessels.All.FirstOrDefault(o => VesselPhysics.Get(o).Pod != null); foreach (var o in Vessels.All.Where(o => o != ship).ToList()) Vessels.Remove(o);
            if (ship == null) { Check(false, "the Starship's ship after staging"); return; }
            ship.Vel = up * -150 + ex * 30; ship.AngVel = new V3();
            bool started = LandingAutopilot.Start(ship, out string why); double t = 0;
            while (t < 300 && LandingAutopilot.V != null) { VesselPhysics.Tick(.1); t += .1; }
            V3 bot = ship.ToWorld(new V3(ship.CoM.X, ship.SMinY, ship.CoM.Z)), rel = bot - top; double hgt = M.Dot(rel, up), offPad = (rel - up * hgt).Len;
            double tilt = Math.Acos(Math.Clamp(M.Dot(ship.Ey, up), -1, 1)) * 180 / Math.PI;
            string log = string.Join(" | ", LandingAutopilot.Log.Where(l => l.Contains("landing burn") || l.Contains("touched") || l.Contains("FAILED")).Select(l => l.Trim()));
            if (LandingAutopilot.Phase != LandingAutopilot.Landed) foreach (var l in LandingAutopilot.Log) Console.WriteLine("  LANDINGTEST " + l);
            Check(started && LandingAutopilot.Phase == LandingAutopilot.Landed && offPad < 3 && tilt < 5 && Math.Abs(hgt) < 1,
                  $"the Starship's ship falling 2.5 km, 150 m off a launch pad: the landing autopilot sets it down {offPad:0.0} m from the pad's middle, tipped {tilt:0.0} degrees ({log})");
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
