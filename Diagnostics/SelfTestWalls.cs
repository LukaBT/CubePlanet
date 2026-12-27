namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 59: the planet's blocks have sides: what runs into a wall is stopped by it, not lifted over it (every corner inside
    // a block went out upward), on a planet of the game's own size (its gravity, sea and air). Run last (Run): the world changes under it.
    static void WallTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); bool dbg = Environment.GetEnvironmentVariable("WALL_DEBUG") != null;
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        try
        {
            // ---- a site: open water (no ice) over 10 m deep, 300 m along the face's x, 100 across
            int bi = -1, f = 0, x0 = 0, y0 = 0, z0 = 0; V3 dir0 = new(0, 1, 0), side = new(1, 0, 0);
            for (int t = 0; t < 8000 && bi < 0; t++)
            {
                V3 d = M.Rot(dir0, M.Rot(side, dir0, t * .7), t * .0005 + .9), g = d * (R + HMAX + 20); TerrainGen.Terrain(d.X, d.Y, d.Z, 8); if (TerrainGen.gH > -3 || TerrainGen.gI > 0) continue; /* (open sea) */
                int b = P2b(g.X, g.Y, g.Z); if (b < 0) continue; int ff = PF, xx = PX, zz = PZ; var B = bands[b];
                if (xx < 400 || zz < 400 || xx > B.fc * 32 - 400 || zz > B.fc * 32 - 400) continue;
                double H(int x, int z) => Columns.ColsOf(B, ff, x >> 5, z >> 5).h[(x & 31) + 32 * (z & 31)];
                bool sea = true; for (int x = -60; x <= 260 && sea; x += 10) for (int z = -60; z <= 60 && sea; z += 10) sea = H(xx + x, zz + z) < -10;
                if (!sea) continue; int yy = (int)Math.Round(R - B.inner);
                V3 c = new BlockPos(false, b, ff, xx, yy, zz).Center; Chunk Ch(int dy) { long k = ck(b, ff, xx >> 5, (yy + dy) >> 5, zz >> 5); if (!chunks.TryGetValue(k, out var q)) { q = new Chunk { key = k, band = b, face = ff, cx = xx >> 5, cy = (yy + dy) >> 5, cz = zz >> 5 }; AddChunk(q); } ChunkGenerator.Ensure(q); return q; }
                Ch(-1); Ch(0); if (!LIQ[GetAt((c * ((c.Len - 1) / c.Len)).X, (c * ((c.Len - 1) / c.Len)).Y, (c * ((c.Len - 1) / c.Len)).Z)]) continue; // (frozen over)
                bi = b; f = ff; x0 = xx; z0 = zz; y0 = yy;
            }
            if (bi < 0) { Check(false, "walls: no open sea for the test"); return; }
            for (int cx = (x0 - 60) >> 5; cx <= (x0 + 260) >> 5; cx++) for (int cz = (z0 - 60) >> 5; cz <= (z0 + 60) >> 5; cz++) for (int cy = (y0 - 12) >> 5; cy <= (y0 + 40) >> 5; cy++)
                    { long k = ck(bi, f, cx, cy, cz); if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = bi, face = f, cx = cx, cy = cy, cz = cz }; AddChunk(c); } ChunkGenerator.Ensure(c); c.built = true; }
            int stone = Id("stone"), asphalt = Id("asphalt");
            void Fill(int xa, int xb, int ya, int yb, int za, int zb, int id) { for (int x = xa; x <= xb; x++) for (int y = ya; y <= yb; y++) for (int z = za; z <= zb; z++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, id); }
            BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z);
            V3 Top(int x, int y, int z) { V3 c = At(x, y, z).Center; return c - M.Nrm(c) * .5; } // (the middle of cell y's floor)
            var (axg, upg, azg) = At(0, 1, 0).Axes(); V3 up0 = M.Nrm(upg), along = M.Nrm(axg - up0 * M.Dot(axg, up0)), face = M.Nrm(M.Cross(up0, azg)); if (M.Dot(face, along) < 0) face = -face; // (face: straight into a wall across x; the grid may be at a slant)
            void Run(double secs, Action each = null) { for (double t = 0; t < secs - 1e-9; t += .1) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); each?.Invoke(); } }
            Vessel Place(Vessel v, V3 at, V3 refL, V3 ahead) { V3 u = M.Nrm(at); v.Ey = u; v.Ez = -M.Nrm(ahead - u * M.Dot(ahead, u)); v.Ex = M.Cross(v.Ey, v.Ez); v.Pos = at - v.DirToWorld(refL); v.Vel = new V3(); v.AngVel = new V3(); Vessels.Add(v); return v; }
            double Alt(Vessel v) => v.ToWorld(v.CoM).Len;
            // how far v's furthest corner is past the wall's face whose first blocks are at x xw
            double Past(Vessel v, int xw)
            {
                V3 p = (At(xw - 1, 1, 0).Center + At(xw, 1, 0).Center) * .5; double m = double.MinValue;
                foreach (var (x, y, z, _, _) in v.Cells()) for (int q = 0; q < 8; q++) m = Math.Max(m, M.Dot(v.ToWorld(new V3(x + (q & 1), y + (q >> 1 & 1), z + (q >> 2 & 1))) - p, face));
                return m;
            }

            // ---- a boat into a quay (its top 2 m over the sea): head on, its engine running on, and at 45 degrees: it stays down, and out of it
            Fill(40, 44, -8, 1, -50, 50, stone); V3 s0 = At(10, 0, 0).Center; Buoyancy.Probe(s0, s0.Len + 20, s0.Len - 20, out double surf, out _);
            foreach (bool slant in new[] { false, true })
            {
                Vessels.Clear(); GasRooms.Reset(); V3 ahead = slant ? M.Rot(face, up0, Math.PI / 4) : face;
                var boat = Place(DemoWorld.BuildMotorboat("boat"), M.Nrm(At(slant ? 8 : 12, 0, 0).Center) * (surf - .8), new V3(1.5, 0, 9), ahead);
                Run(10); double a0 = Alt(boat), hi = 0, past = -99, vHit = 0, vEnd = 0; int n0 = boat.Count; V3 p0 = new(), p1 = new(); boat.Throttle = 1; boat.Vel = -boat.Ez * 4;
                Run(30, () => { double pa = Past(boat, 40); if (pa < -.3 && past < -.3) vHit = M.Dot(boat.Vel, face); past = Math.Max(past, pa); hi = Math.Max(hi, Alt(boat) - a0); });
                p0 = boat.ToWorld(boat.CoM); Run(5); p1 = boat.ToWorld(boat.CoM); vEnd = M.Dot(p1 - p0, face) / 5; hi = Math.Max(hi, Alt(boat) - a0);
                Check(past > -.1 && past < .25 && hi < .4 && Math.Abs(vEnd) < .1 && vHit > 2 && boat.Count == n0,
                      $"a {boat.Mass / 1000:0} t motorboat into a quay {(slant ? "at 45 degrees" : "head on")} at {vHit:0.0} m/s, its propellers running on: it is stopped at its face ({past * 100:0} cm into it at most), rising {hi:0.00} m (every corner went out upward: 3.5 m, over it)");
            }

            // ---- on a floor: a car into a wall 3 high; then over a step one block high (its wheels climb it: natural ground is such steps)
            Fill(70, 250, 1, 1, -30, 30, asphalt); Fill(110, 112, 2, 4, -30, 30, stone);
            {
                Vessels.Clear(); GasRooms.Reset(); var car = Place(BuildCar("car"), Top(85, 2, 0) + up0 * .02, new V3(.5, 0, 2.5), face); Run(2); int n0 = car.Count; double a0 = Alt(car), hi = 0, past = -99;
                car.Vel = -car.Ez * 8; car.Throttle = 1; Run(12, () => { past = Math.Max(past, Past(car, 110)); hi = Math.Max(hi, Alt(car) - a0); });
                Check(past > -.1 && past < .25 && hi < .4 && car.Vel.Len < .3 && car.Count == n0, $"a car into a wall three blocks high at 8 m/s, its motors running on: stopped at its face ({past * 100:0} cm into it at most), rising {hi:0.00} m, {car.Vel.Len:0.00} m/s after");
            }
            Fill(110, 112, 2, 4, -30, 30, 0); Fill(110, 130, 2, 2, -30, 30, asphalt);
            {
                Vessels.Clear(); GasRooms.Reset(); var car = Place(BuildCar("car"), Top(95, 2, 0) + up0 * .02, new V3(.5, 0, 2.5), face); Run(2); int n0 = car.Count; double a0 = Alt(car), hi = 0;
                car.Vel = -car.Ez * 4; car.Throttle = 1; double t = 0; while (t < 15 && M.Dot(car.ToWorld(car.CoM) - Top(118, 2, 0), face) < 0) { Run(.1); t += .1; hi = Math.Max(hi, Alt(car) - a0); }
                Check(t < 15 && Alt(car) - a0 > .8 && hi < 2 && car.Count == n0, $"a step one block high a car climbs on its wheels, from 4 m/s ({t:0.0} s, {Alt(car) - a0:0.00} m up on it)");
            }
            Fill(110, 130, 2, 2, -30, 30, 0);

            // ---- a jet at 60 m/s (over a metre a step) into a wall 12 high, its wheels up off the floor: it breaks on it, and nothing of it goes through or up over it
            Fill(180, 183, 2, 13, -30, 30, stone);
            {
                Vessels.Clear(); GasRooms.Reset(); var jet = Place(BuildJetOnWheels("jet"), Top(140, 5, 0), new V3(.5, -2, .5), face); jet.Vel = -jet.Ez * 60; int n0 = jet.Count; double wallTop = Top(180, 14, 0).Len, over = -99; int through = 0;
                V3 back = (At(183, 5, 0).Center + At(184, 5, 0).Center) * .5;
                Run(6, () => { foreach (var v in Vessels.All) { V3 c = v.ToWorld(v.CoM); over = Math.Max(over, c.Len - wallTop); if (M.Dot(c - back, face) > 0) through++; } });
                Check(through == 0 && over < 0 && Vessels.All.Sum(v => v.Count) < n0, $"a jet at 60 m/s into a wall 12 blocks high breaks on it ({n0 - Vessels.All.Sum(v => v.Count)} of its {n0} blocks broken, {Vessels.All.Count} pieces left), none of it through it or over it (the highest {-over:0.0} m under its top)");
            }
            Fill(180, 183, 2, 13, -30, 30, 0);

            // ---- into the sea: a jet dived into it at 80 m/s breaks up; set down on it at 8 m/s it floats whole
            {
                int Dive(double speed, out double left) { Vessels.Clear(); GasRooms.Reset(); V3 sea = At(-30, 0, 0).Center, down = -M.Nrm(sea); var jet = Place(BuildJetOnWheels("jet"), M.Nrm(sea) * (surf + 20), new V3(.5, 0, 5), face); if (speed > 20) { V3 f0 = M.Nrm(down * 2 + face); jet.Ez = -f0; jet.Ex = M.Nrm(M.Cross(M.Nrm(sea), jet.Ez)); jet.Ey = M.Cross(jet.Ez, jet.Ex); jet.Vel = f0 * speed; } else { jet.Pos += down * 16; jet.Vel = down * speed; } int n0 = jet.Count; Run(4); left = Vessels.All.Sum(v => v.Count); return n0; }
                int n1 = Dive(80, out double wreck), n2 = Dive(8, out double whole);
                Check(wreck < n1 * .85 && whole == n2, $"a jet dived into the sea at 80 m/s breaks up ({wreck:0} of its {n1} blocks left, {Explosions.Count} explosions so far); coming down on it at 8 m/s it stays whole ({whole:0})");
            }

            // ---- a helicopter lifting off under a ceiling one block thick: it stops under it
            Fill(205, 235, 12, 12, -15, 15, stone);
            {
                Vessels.Clear(); GasRooms.Reset(); var heli = Place(BuildHeli("heli"), Top(220, 2, 0) + up0 * .02, new V3(.5, 0, 3), face); Run(2); double ceiling = Top(220, 12, 0).Len, hi = -99; heli.Throttle = .6;
                Run(15, () => { foreach (var v in Vessels.All) hi = Math.Max(hi, v.ToWorld(v.CoM).Len - ceiling); });
                Check(hi < 0 && hi > -6, $"a helicopter climbing under a ceiling one block thick stays under it (its middle {-hi:0.0} m below it at the highest)");
            }
        }
        finally
        {
            Pilot.V = null; Vessels.Clear(); GasRooms.Reset();
            TestWorld(); // (the self-test's world back)
        }
    }
}
