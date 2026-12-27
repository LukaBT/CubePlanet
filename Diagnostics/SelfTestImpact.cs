namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 62: fast collisions, on a planet of the game's own size with its own gravity: vessels on orbits that cross 90 km up,
    // and one coming down on ground laid over the sea. Run last (Run): the world changes under it.
    static void ImpactTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        try
        {
            int frame = Id("hull_frame"), skin = Id("hull_skin"), stone = Id("stone"), dirt = Id("dirt");
            V3 up = M.Nrm(new V3(.3, .8, .5)), along = M.Nrm(M.Cross(up, new V3(1, 0, 0))), sideways = M.Cross(up, along), spot = up * (R + 90000); double orbit = Math.Sqrt(VesselPhysics.GravityAt(spot).Len * spot.Len);
            Vessel Box(string name, V3 at, V3 vel, int lx, int ly, int lz, Func<int, int, int, int> what)
            {   // (its z along the way, its middle at that point)
                var v = new Vessel { Name = name, Asleep = false, Sas = false, Home = false, Ex = sideways, Ey = up, Ez = M.Cross(sideways, up) }; for (int x = 0; x < lx; x++) for (int y = 0; y < ly; y++) for (int z = 0; z < lz; z++) { int id = what(x, y, z); if (id != 0) v.Set(x, y, z, id); }
                v.Pos = at - v.DirToWorld(new V3(lx, ly, lz) * .5); v.Vel = vel; Vessels.Add(v); return v;
            }
            void Clean() { Vessels.Clear(); GasRooms.Reset(); Explosions.Clear(); }
            void Run(double secs, double dt = 1 / 60.0) { for (double t = 0; t < secs - 1e-9; t += dt) { VesselPhysics.Tick(dt); Explosions.Tick(dt); Explosions.Finish(); } }
            V3 Mom() => Vessels.All.Aggregate(new V3(), (s, v) => s + v.Vel * v.Mass); int Blocks(string name) => Vessels.All.Where(v => v.Name.StartsWith(name)).Sum(v => v.Count);
            int Shell(int x, int y, int z, int lx, int ly, int lz) => x == 0 || y == 0 || z == 0 || x == lx - 1 || y == ly - 1 || z == lz - 1 ? skin : 0;

            // ---- two ships on one orbit the opposite ways round, met at different points of a step; hollow, 7 x 7 x 20 m
            int passed = 0, left = 0, all = 0; double speed = 0, most = 0, kg = 0; const int Tries = 8;
            for (int k = 0; k < Tries; k++)
            {
                Clean(); double gap = 120 + k * 6.3; var a = Box("Alpha", spot - along * gap, along * orbit, 7, 7, 20, (x, y, z) => Shell(x, y, z, 7, 7, 20)); var b = Box("Beta", spot + along * gap, along * -orbit, 7, 7, 20, (x, y, z) => Shell(x, y, z, 7, 7, 20));
                int n0 = a.Count + b.Count; all += n0; int c0 = FastImpacts.Count; Run(.25); if (FastImpacts.Count == c0) passed++; left += Vessels.All.Sum(v => v.Count); speed = FastImpacts.Last.Speed; most = Math.Max(most, FastImpacts.Last.Ms); kg = FastImpacts.Last.Kg;
            }
            Check(passed == 0 && left < all * .3 && speed > 2500, $"two hollow ships 20 m long on one orbit the opposite ways round meet at {speed:0} m/s: {passed} of {Tries} went through each other, {left} of {all} blocks left; as much as {kg:0} kg of TNT ({most:0} ms to work out, {FastImpacts.Last.LineMs:0.0} of it the lines)");

            // ---- passing 2 m beside each other: nothing
            { Clean(); var a = Box("Alpha", spot - along * 130, along * orbit, 7, 7, 20, (x, y, z) => Shell(x, y, z, 7, 7, 20)); var b = Box("Beta", spot + along * 130 + sideways * 9, along * -orbit, 7, 7, 20, (x, y, z) => Shell(x, y, z, 7, 7, 20)); int n0 = a.Count + b.Count; Run(.25); Check(Vessels.All.Sum(v => v.Count) == n0 && Vessels.All.Count == 2 && (a.Vel - along * orbit).Len < 5, $"passing 2 m beside each other at that speed: nothing touched ({Vessels.All.Sum(v => v.Count)} of {n0} blocks)"); }

            // ---- one loose block into a solid hull of 9 x 9 x 30 frames: a crater, the hull goes on; what it gave the hull against what it had
            {
                Clean(); var ship = Box("Ship", spot, along * orbit, 9, 9, 30, (_, _, _) => frame); var bolt = Box("Bolt", spot - along * 100, new V3(), 1, 1, 1, (_, _, _) => skin); bolt.Pos += along * 200; bolt.Vel = along * -orbit; double ms = ship.Mass; V3 v0 = ship.Vel; int n0 = ship.Count;
                Run(.12); int n1 = Vessels.All.Where(v => v.Name == "Ship").Sum(v => v.Count); V3 dv = ship.Vel - v0; double own = -M.Dot(dv, along), min = 40 * 2 * orbit / ms;
                Check(n1 < n0 && n1 > n0 * .98 && own > min * .5 && own < min * 2, $"one 40 kg plate into a ship of {ms / 1000:0} t at {2 * orbit:0} m/s: a crater of {n0 - n1} blocks of {n0}, as {FastImpacts.Last.Kg:0} kg of TNT; the ship slowed by {own * 100:0.0} cm/s (the plate stopped in it: {min * 100:0.0})");
            }

            // ---- a thin plate 6 m before a hull shields it
            {
                int Hurt(bool shield)
                {   // (the hull's front at z 11; the plate on a strut at its corner, 17 m before it)
                    Clean(); var ship = Box("Ship", spot, along * orbit, 9, 9, 29, (x, y, z) => z < 2 || z is > 8 and < 12 ? frame : x == 0 && y == 0 && z < 12 ? frame : shield && (z == 28 || z > 11 && x == 0 && y == 0) ? skin : 0); if (M.Dot(ship.DirToWorld(new V3(0, 0, 1)), along) < 0) { ship.Ez = -ship.Ez; ship.Ex = -ship.Ex; ship.Pos = spot - ship.DirToWorld(new V3(4.5, 4.5, 14.5)); }
                    int Frames() => Vessels.All.Where(v => v.Name.StartsWith("Ship")).Sum(v => v.Cells().Count(q => q.id == frame)); int n0 = Frames(); Box("Bolt", spot + along * 90, along * -orbit, 1, 1, 1, (_, _, _) => skin); Run(.1); return n0 - Frames();
                }
                int bare = Hurt(false), behind = Hurt(true);
                Check(bare > 0 && behind < bare, $"a plate one block thin some way before a hull takes the worst of it: {bare} blocks of the hull broken without it, {behind} with it");
            }

            // ---- no mass out of nothing: what flies about after two hulls met weighs no more than they did
            { Clean(); var a = Box("Alpha", spot - along * 130, along * orbit, 5, 5, 8, (_, _, _) => frame); var b = Box("Beta", spot + along * 130 + sideways * 2, along * -orbit, 3, 3, 4, (_, _, _) => frame); double m0 = a.Mass + b.Mass; Run(.3); double m1 = Vessels.All.Sum(v => v.Mass); Check(m1 <= m0 && FastImpacts.Last.Fragments >= 0, $"what is left after two hulls met weighs no more than they did ({m1 / 1000:0} t of {m0 / 1000:0} t, {Vessels.All.Count} pieces)"); }

            // ---- time warp: ticks of a second (a tick is 3 km of way)
            { Clean(); var a = Box("Alpha", spot - along * 4321, along * orbit, 5, 5, 5, (_, _, _) => frame); var b = Box("Beta", spot + along * 4321, along * -orbit, 5, 5, 5, (_, _, _) => frame); V3 fall = VesselPhysics.GravityAt(spot); double t = 4321 / orbit; foreach (var v in new[] { a, b }) { V3 p = M.Nrm(M.Rot(spot, sideways, (v == a ? 1 : -1) * 4321 / spot.Len)) * spot.Len; V3 p2 = M.Nrm(M.Rot(spot, sideways, (v == a ? -1 : 1) * 4321 / spot.Len)) * spot.Len; if (M.Dot(p - spot, along) > 0 == (v == a)) p = p2; v.Pos = p - v.DirToWorld(new V3(2.5, 2.5, 2.5)); V3 pu = M.Nrm(p); v.Vel = Turning.Against(p, M.Nrm(along * (v == a ? 1 : -1) - pu * M.Dot(along * (v == a ? 1 : -1), pu)) * orbit); } int c0 = FastImpacts.Count; Run(6, 1); Check(FastImpacts.Count > c0, $"in time warp, ticks of 1 s, 8.6 km apart on one orbit: they meet ({FastImpacts.Count - c0} collision{(FastImpacts.Count - c0 == 1 ? "" : "s")}, {Vessels.All.Sum(v => v.Count)} of 250 blocks left)"); }

            // ---- at 200 m/s: a jet-sized hull into one ten times as heavy: it doesn't get through it whole, momentum kept but for what broke off
            {
                Clean(); var a = Box("Alpha", spot - along * 40, along * (orbit + 200), 3, 3, 10, (x, y, z) => skin); var b = Box("Beta", spot, along * orbit, 9, 9, 9, (_, _, _) => stone); int na = a.Count, nb = b.Count; double mb = b.Mass, ma = a.Mass; Run(.6); double gain = Vessels.All.Where(v => v.Name == "Beta").Select(v => M.Dot(v.Vel - along * orbit, along)).FirstOrDefault();
                double all1 = Vessels.All.Sum(v => v.Mass * M.Dot(v.Vel - along * orbit, along)); Check(Blocks("Alpha") < na * .8 && Blocks("Beta") > nb * .6 && Math.Abs(all1 / (ma * 200) - 1) < .1, $"a light hull ({ma / 1000:0.0} t) into a stone block ({mb / 1000:0} t) at 200 m/s: {na - Blocks("Alpha")} of its {na} blocks and {nb - Blocks("Beta")} of the {nb} stones break, the stone goes on {gain:0.00} m/s faster; momentum {all1 / 1000:0} of {ma * 200 / 1000:0} kN s");
            }

            // ---- down on the ground at 1,500 m/s
            {
                Clean(); int bi = -1, f = 0, x0 = 0, y0 = 0, z0 = 0; V3 dir0 = new(0, 1, 0), sd = new(1, 0, 0);
                for (int t = 0; t < 8000 && bi < 0; t++)
                {
                    V3 dd = M.Rot(dir0, M.Rot(sd, dir0, t * .7), t * .0005 + .9), g = dd * (R + HMAX + 20); TerrainGen.Terrain(dd.X, dd.Y, dd.Z, 8); if (TerrainGen.gH > -3 || TerrainGen.gI > 0) continue; /* (open sea) */ int bb = P2b(g.X, g.Y, g.Z); if (bb < 0) continue; int ff = PF, xx = PX, zz = PZ; var B = bands[bb]; if (xx < 400 || zz < 400 || xx > B.fc * 32 - 400 || zz > B.fc * 32 - 400) continue;
                    bool sea = true; for (int x = -40; x <= 40 && sea; x += 10) for (int z = -40; z <= 40 && sea; z += 10) sea = Columns.ColsOf(B, ff, (xx + x) >> 5, (zz + z) >> 5).h[((xx + x) & 31) + 32 * ((zz + z) & 31)] < -10; if (sea) { bi = bb; f = ff; x0 = xx; z0 = zz; y0 = (int)Math.Round(R - B.inner) + 30; }
                }
                for (int cx = (x0 - 40) >> 5; cx <= (x0 + 40) >> 5; cx++) for (int cz = (z0 - 40) >> 5; cz <= (z0 + 40) >> 5; cz++) for (int cy = (y0 - 45) >> 5; cy <= (y0 + 60) >> 5; cy++) { long k = ck(bi, f, cx, cy, cz); if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = bi, face = f, cx = cx, cy = cy, cz = cz }; AddChunk(c); } ChunkGenerator.Ensure(c); c.built = true; }
                for (int x = -24; x <= 24; x++) for (int y = -20; y <= 0; y++) for (int z = -24; z <= 24; z++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, dirt);
                V3 top = new BlockPos(false, bi, f, x0, y0, z0).Center, u2 = M.Nrm(top); up = u2; along = M.Nrm(M.Cross(u2, new V3(1, 0, 0))); sideways = M.Cross(u2, along);
                var a = Box("Alpha", top + u2 * 60, u2 * -1500, 3, 3, 3, (_, _, _) => frame); double E = .5 * a.Mass * 1500 * 1500; int c0 = FastImpacts.Count; Run(.3); int dug = 0, deep = 0; for (int x = -24; x <= 24; x++) for (int y = -20; y <= 0; y++) for (int z = -24; z <= 24; z++) if (new BlockPos(false, bi, f, x0 + x, y0 + y, z0 + z).Id == 0) { dug++; deep = Math.Max(deep, 1 - y); }
                Check(FastImpacts.Count > c0 && Blocks("Alpha") < 8 && dug > 60 && deep is >= 3 and < 19, $"a {54} t block of steel on the ground at 1,500 m/s ({E / Explosions.Tnt:0} kg of TNT's worth): {Blocks("Alpha")} of its 27 blocks left, a crater of {dug} blocks, {deep} deep");
            }
        }
        finally { Vessels.Clear(); GasRooms.Reset(); Explosions.Clear(); TestWorld(); }
    }
}
