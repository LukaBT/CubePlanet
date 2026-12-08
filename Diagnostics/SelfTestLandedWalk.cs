namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// Walking by a landed vessel (VESSELS.md section 20). A toppled part (two stone walls leaning 25 degrees, asleep), the player on the
    /// ground between them, in its bounds: aboard it they would stand in its tilted frame, where the flat ground is a slope they can't
    /// walk up (they stood stuck); they leave it and walk on the ground, and walking there doesn't board it again. Stepping onto a landed
    /// vessel's floor boards it.
    /// </summary>
    static void LandedWalkTest()
    {
        int stone = GameAssets.BlockReg.Id("stone");
        var (_, _, g) = SpotInFront(28); int bi = BlockAccess.P2b(g.X, g.Y, g.Z); int f = PF, x0 = PX, y0 = PY + 24, z0 = PZ;
        for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                {
                    long k = ck(bi, f, (x0 >> 5) + dx, (y0 >> 5) + dy, (z0 >> 5) + dz);
                    if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = bi, face = f, cx = (x0 >> 5) + dx, cy = (y0 >> 5) + dy, cz = (z0 >> 5) + dz }; AddChunk(c); }
                    ChunkGenerator.Ensure(c); c.built = true;
                }
        for (int y = -1; y <= 12; y++) for (int z = -9; z <= 9; z++) for (int x = -9; x <= 9; x++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, y == -1 ? stone : 0);
        V3 pWas = P.p, pvh = P.vh; double pvu = P.vu, cx = C.x, cy = C.y, cz = C.z; V3 cf = C.f, cu = C.u; bool onWas = P.on, flyWas = P.fly, coreWas = P.core;
        try
        {
            Vessels.Clear(); P.on = true; P.fly = false; P.core = false; P.space = false; P.ride = null;
            var b = new BlockPos(false, bi, f, x0, y0, z0); var (ax, upg, az) = b.Axes();
            V3 ey0 = M.Nrm(upg), ex0 = M.Nrm(ax - ey0 * M.Dot(ax, ey0)), ez0 = M.Nrm(M.Cross(ex0, ey0));
            V3 feet = b.Center - ey0 * .5 + ey0 * .002; // on the stone
            // ---- the toppled part: walls at z 0 and 3 (cells x 0..6, y 0..4), leaning 25 degrees about its z; the player's feet at its (3.5, .5, 2)
            double tilt = 25 * Math.PI / 180;
            var v = new Vessel { Name = "Toppled", Asleep = true, Sas = false };
            v.Ex = ex0 * Math.Cos(tilt) + ey0 * Math.Sin(tilt); v.Ey = ey0 * Math.Cos(tilt) - ex0 * Math.Sin(tilt); v.Ez = ez0;
            for (int x = 0; x <= 6; x++) for (int y = 0; y <= 4; y++) { v.Set(x, y, 0, stone); v.Set(x, y, 3, stone); }
            v.Pos = feet - (v.Ex * 3.5 + v.Ey * .5 + v.Ez * 2); Vessels.Add(v);
            P.p = feet; C.f = ez0 * -1; C.u = ey0; Camera.CamUpdate(0);
            Riding.Board(v, new V3()); bool boarded = P.ride == v;
            for (int i = 0; i < 5; i++) { Camera.CamUpdate(1 / 60.0); if (P.ride != null) Riding.Tick(1 / 60.0, 0, 0, false, false, false); else PlayerPhysics.PlayerUpdate(1 / 60.0, 0, 0, false, false, false); }
            bool left = P.ride == null;
            // walk along the ground out between the walls (along its z, which is level), then across under the lean (along the ground's x)
            V3 p0 = P.p; C.f = M.Nrm(ex0 * -1); bool reboarded = false;
            for (int i = 0; i < 40; i++) { Camera.CamUpdate(1 / 60.0); if (P.ride != null) { reboarded = true; Riding.Tick(1 / 60.0, 1, 0, false, false, false); } else PlayerPhysics.PlayerUpdate(1 / 60.0, 1, 0, false, false, false); }
            double walked = (P.p - p0).Len;
            Check(boarded && left && walked > 1.5 && !reboarded,
                  $"on the ground in a toppled part's bounds (tilted {tilt * 180 / Math.PI:0} degrees) the player leaves it (left: {left}) and walks on the ground ({walked:0.00} m in 0.67 s), not boarded again: {!reboarded}");

            // ---- a landed vessel's floor: a level 5 x 5 slab on the ground; standing on it, walking boards it
            Vessels.Clear(); P.ride = null; P.space = false;
            var fl = new Vessel { Name = "Floor", Asleep = true, Sas = false }; fl.Ex = ex0; fl.Ey = ey0; fl.Ez = ez0;
            for (int x = 0; x < 5; x++) for (int z = 0; z < 5; z++) fl.Set(x, 0, z, stone);
            fl.Pos = b.Center - (ex0 + ey0 + ez0) * .5 - ex0 * 2 - ez0 * 2; Vessels.Add(fl);
            P.p = fl.ToWorld(2.5, 1.002, 2.5); P.vh = new V3(); P.vu = 0;
            for (int i = 0; i < 5 && P.ride == null; i++) { Camera.CamUpdate(1 / 60.0); PlayerPhysics.PlayerUpdate(1 / 60.0, 0, 0, false, false, false); }
            bool onFloor = P.ride == fl;
            for (int i = 0; i < 60; i++) { Camera.CamUpdate(1 / 60.0); if (P.ride != null) Riding.Tick(1 / 60.0, 0, 0, false, false, false); }
            Check(onFloor && P.ride == fl && Riding.Ground && (P.lp - new V3(2.5, 1, 2.5)).Len < .02,
                  $"standing on a landed vessel's floor, walking boards it (aboard: {P.ride?.Name ?? "no"}) and they stand on it (feet at {P.lp.X:0.00}, {P.lp.Y:0.00}, {P.lp.Z:0.00})");
        }
        finally
        {
            Vessels.Clear(); P.space = false; P.ride = null; P.vel = new V3(); P.on = onWas; P.fly = flyWas; P.core = coreWas; P.p = pWas; P.vh = pvh; P.vu = pvu; C.x = cx; C.y = cy; C.z = cz; C.f = cf; C.u = cu;
            for (int y = -1; y <= 12; y++) for (int z = -9; z <= 9; z++) for (int x = -9; x <= 9; x++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, 0);
        }
    }
}
