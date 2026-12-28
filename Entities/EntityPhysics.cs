namespace CubePlanet;

/// <summary>
/// Movement of entities other than the player: radial gravity scaled like the player's (shell theorem, <see cref="PlayerPhysics.GravK"/>),
/// air drag, ground friction, floating in liquids, and a hitbox against the block collision boxes. Like the player, a move is split along the
/// block grid (two ground directions + up), so a blocked direction only stops its own part (things slide along walls).
/// </summary>
public static class EntityPhysics
{
    public static V3 Up(V3 p) { double r = p.Len; return r < 1e-6 ? new V3(0, 1, 0) : p / r; }

    /// <summary>Does a hitbox (half width hw, height h) standing at p overlap a solid block part?</summary>
    public static bool Hit(V3 p, double hw, double h) => HitSlice(p, hw, .01, h - .01);
    /// <summary>Like <see cref="Hit"/> for the part of the box between heights y0 and y1 only (a vertical move only reaches new space at
    /// its bottom or top, so it tests that slice).</summary>
    public static bool HitSlice(V3 p, double hw, double y0, double y1)
    {
        V3 g = Up(p); var (a1, a2) = GridAx(p, g);
        if (!NearVessel(p) && FastSlice(p, g, a1, a2, hw, y0, y1, out bool hit)) return hit; // (the fast path reads the planet's blocks only)
        return ExactSlice(p, hw, y0, y1); // (Collision.SolidAt: a vessel's blocks too: an animal walking into a landed rocket stands on its deck)
    }
    /// <summary>Is a vessel's bounds within a few blocks of p (its blocks are tested exactly there)?</summary>
    static bool NearVessel(V3 p)
    {
        if (Vessels.All.Count == 0) return false;
        foreach (var v in Vessels.All) if (v.Count > 0 && (v.BoundsCentre - p).Len < v.BoundsRadius + 3) return true;
        return false;
    }
    /// <summary>HitSlice mapping every sample point exactly (the self-test compares the fast path with it).</summary>
    internal static bool ExactSlice(V3 p, double hw, double y0, double y1)
    {
        V3 g = Up(p); var (a1, a2) = GridAx(p, g);
        // sample points: a 3x3 grid across (5x5 for boxes wider than a block's thinnest parts) at heights every <= 0.45 blocks
        int n = hw > .3 ? 2 : 1; int layers = Math.Max(1, (int)Math.Ceiling((y1 - y0) / .45));
        for (int k = 0; k <= layers; k++)
        {
            double y = y0 + (y1 - y0) * k / layers;
            for (int i = -n; i <= n; i++)
                for (int j = -n; j <= n; j++)
                {
                    V3 q = p + a1 * (hw * i / n) + a2 * (hw * j / n) + g * y;
                    if (Collision.SolidAt(q.X, q.Y, q.Z)) return true;
                }
        }
        return false;
    }

    /// <summary>
    /// <see cref="HitSlice"/> without mapping every sample point onto the curved block grid (two arc tangents and a square root each, ~200
    /// points a step for a walking animal): the grid coordinates of the box's bottom centre and how they change along its three axes
    /// (central differences half a block out) give each sample's block and its place in it; the error over a box is ~(size)^3 / R^2, far below
    /// the 0.12-block sample spacing. False (use the exact path) where it cannot be used: near a cube-face edge or band border, in the core,
    /// with elevator cars moving, or for blocks whose shape depends on their state or that reach up into the cell above (fences).
    /// </summary>
    internal static bool FastSlice(V3 p, V3 g, V3 a1, V3 a2, double hw, double y0, double y1, out bool hit)
    {
        hit = false;
        if (!Elevator.Cars.IsEmpty) return false;
        int bi, f; double cx, cy, cz; Span<double> D = stackalloc double[9]; const double E = .5;
        if (linPending) { linPending = false; LinBegin(linP); } // the move's first collision test: set up its linearised grid now
        V3 dp = p - linP;
        if (linOn && dp.Len2 < LinReach * LinReach)
        {   // inside the current move's linearised grid: no arc tangents at all
            bi = linB; f = linF; var J = linJ;
            cx = linG[0] + J[0] * dp.X + J[1] * dp.Y + J[2] * dp.Z; cy = linG[1] + J[3] * dp.X + J[4] * dp.Y + J[5] * dp.Z; cz = linG[2] + J[6] * dp.X + J[7] * dp.Y + J[8] * dp.Z;
            for (int a = 0; a < 3; a++)
            {
                V3 ax = a == 0 ? a1 : a == 1 ? a2 : g;
                for (int k = 0; k < 3; k++) D[a * 3 + k] = J[k * 3] * ax.X + J[k * 3 + 1] * ax.Y + J[k * 3 + 2] * ax.Z;
            }
            Band B1 = bands[bi]; double ext1 = hw + 1, top1 = y1 + 1;
            if (cx < ext1 || cz < ext1 || cx > B1.cols - ext1 || cz > B1.cols - ext1 || cy + y0 < 1 || cy + top1 > B1.rows - 1) return false;
            return FastCells(bi, f, cx, cy, cz, D, hw, y0, y1, out hit);
        }
        bi = BlockAccess.GridAt(p.X, p.Y, p.Z, out f, out cx, out cy, out cz); if (bi < 0) return false;
        Band B = bands[bi]; double ext = hw + 1, top = y1 + 1;
        if (cx < ext || cz < ext || cx > B.cols - ext || cz > B.cols - ext || cy + y0 < 1 || cy + top > B.rows - 1) return false;
        for (int a = 0; a < 3; a++)
        {
            V3 ax = a == 0 ? a1 : a == 1 ? a2 : g; V3 qp = p + ax * E, qm = p - ax * E;
            if (BlockAccess.GridAt(qp.X, qp.Y, qp.Z, out int fp, out double xp, out double yp, out double zp) != bi || fp != f) return false;
            if (BlockAccess.GridAt(qm.X, qm.Y, qm.Z, out int fm, out double xm, out double ym, out double zm) != bi || fm != f) return false;
            D[a * 3] = (xp - xm) / (2 * E); D[a * 3 + 1] = (yp - ym) / (2 * E); D[a * 3 + 2] = (zp - zm) / (2 * E);
        }
        return FastCells(bi, f, cx, cy, cz, D, hw, y0, y1, out hit);
    }
    // ---- one move's linearised block grid: grid coordinates around linP = linG + linJ (world offset); built by LinBegin (6 exact mappings),
    // used by FastSlice for boxes within LinReach of linP (error ~ reach^2 / R: 0.001 blocks at R 1200)
    [ThreadStatic] static bool linOn, linPending; [ThreadStatic] static V3 linP; [ThreadStatic] static int linB, linF; [ThreadStatic] static double[] linG, linJ; const double LinReach = 1.2;
    internal static void LinBegin(V3 p)
    {
        linOn = false; linP = p; linG ??= new double[3]; linJ ??= new double[9];
        linB = BlockAccess.GridAt(p.X, p.Y, p.Z, out linF, out linG[0], out linG[1], out linG[2]); if (linB < 0) return;
        const double E = .5;
        for (int w = 0; w < 3; w++)
        {
            V3 ax = w == 0 ? new V3(1, 0, 0) : w == 1 ? new V3(0, 1, 0) : new V3(0, 0, 1), qp = p + ax * E, qm = p - ax * E;
            if (BlockAccess.GridAt(qp.X, qp.Y, qp.Z, out int fp, out double xp, out double yp, out double zp) != linB || fp != linF) return;
            if (BlockAccess.GridAt(qm.X, qm.Y, qm.Z, out int fm, out double xm, out double ym, out double zm) != linB || fm != linF) return;
            linJ[w] = (xp - xm) / (2 * E); linJ[3 + w] = (yp - ym) / (2 * E); linJ[6 + w] = (zp - zm) / (2 * E);
        }
        linOn = true;
    }
    internal static void LinEnd() => linOn = linPending = false;
    static bool FastCells(int bi, int f, double cx, double cy, double cz, Span<double> D, double hw, double y0, double y1, out bool hit)
    {
        hit = false;
        // the blocks the box can reach (its corners' extremes; plus the layer below for fences reaching up): read once
        double mnx = 1e9, mny = 1e9, mnz = 1e9, mxx = -1e9, mxy = -1e9, mxz = -1e9;
        for (int c = 0; c < 8; c++)
        {
            double s = (c & 1) != 0 ? hw : -hw, t = (c & 2) != 0 ? hw : -hw, y = (c & 4) != 0 ? y1 : y0;
            double gx = cx + D[0] * s + D[3] * t + D[6] * y, gy = cy + D[1] * s + D[4] * t + D[7] * y, gz = cz + D[2] * s + D[5] * t + D[8] * y;
            mnx = Math.Min(mnx, gx); mxx = Math.Max(mxx, gx); mny = Math.Min(mny, gy); mxy = Math.Max(mxy, gy); mnz = Math.Min(mnz, gz); mxz = Math.Max(mxz, gz);
        }
        int x0 = (int)Math.Floor(mnx), y0c = (int)Math.Floor(mny) - 1, z0 = (int)Math.Floor(mnz), nx = (int)Math.Floor(mxx) - x0 + 1, ny = (int)Math.Floor(mxy) - y0c + 1, nz = (int)Math.Floor(mxz) - z0 + 1;
        if (nx * ny * nz > 96) return false;
        Span<ushort> ids = stackalloc ushort[nx * ny * nz]; bool anySolid = false;
        for (int yy = 0; yy < ny; yy++) for (int zz = 0; zz < nz; zz++) for (int xx = 0; xx < nx; xx++)
                {
                    int id = Blk(bi, f, x0 + xx, y0c + yy, z0 + zz); Collision.SolidCalls++;
                    if (SnowCover.Is(id)) id = 0xFF00 | SnowCover.Layers(BlockStates.GetCell(bi, f, x0 + xx, y0c + yy, z0 + zz)) - 1; // (so many eighths of it carry)
                    else if (id != 0 && (VARG[id] || TALL[id])) return false; // shapes that depend on the state, fences: the exact path
                    ids[(yy * nz + zz) * nx + xx] = (ushort)id; if (id != 0 && yy > 0) anySolid = true;
                }
        if (!anySolid) return true; // only air (and see-through plants) around: nothing to hit
        int n = hw > .3 ? 2 : 1; int layers = Math.Max(1, (int)Math.Ceiling((y1 - y0) / .45));
        for (int k = 0; k <= layers; k++)
        {
            double y = y0 + (y1 - y0) * k / layers;
            for (int i = -n; i <= n; i++)
                for (int j = -n; j <= n; j++)
                {
                    double s = hw * i / n, t = hw * j / n;
                    double gx = cx + D[0] * s + D[3] * t + D[6] * y, gy = cy + D[1] * s + D[4] * t + D[7] * y, gz = cz + D[2] * s + D[5] * t + D[8] * y;
                    int bx = (int)Math.Floor(gx), by = (int)Math.Floor(gy), bz = (int)Math.Floor(gz);
                    int ix = bx - x0, iy = by - y0c, iz = bz - z0; if ((uint)ix >= nx || (uint)iy >= ny || (uint)iz >= nz) return false;
                    int lid = ids[(iy * nz + iz) * nx + ix]; if (lid == 0) continue;
                    if (lid >= 0xFF00) { if ((gy - by) * 8 < (lid & 7)) { hit = true; return true; } continue; }
                    if (Collides(lid, gx - bx, gy - by, gz - bz)) { hit = true; return true; }
                }
        }
        return true;
    }

    /// <summary>Moves e along a unit axis, stopping at the first contact (refined by halving); false if it was blocked.</summary>
    static bool MoveAxis(Entity e, V3 ax, double dist, bool vert)
    {
        double hw = e.HalfW - (vert ? .004 : 0), h = e.Def.Height;
        double maxStep = Math.Max(.05, Math.Min(.3, e.HalfW * 1.5));
        int n = (int)Math.Ceiling(Math.Abs(dist) / maxStep); if (n == 0) return true; double st = dist / n;
        // vertical: only the slice that moves into new space (the bottom going down, the top going up)
        double y0 = .01, y1 = h - .01; if (vert) { double reach = Math.Abs(st) + .03; if (st < 0) y1 = Math.Min(y1, reach); else y0 = Math.Max(y0, h - reach); }
        bool H(V3 q) => HitSlice(q, hw, y0, y1);
        for (int i = 0; i < n; i++)
        {
            V3 np = e.Pos + ax * st;
            if (!H(np)) { e.Pos = np; continue; }
            double lo = 0, hi = st;
            for (int k = 0; k < 6; k++) { double m = (lo + hi) / 2; if (H(e.Pos + ax * m)) hi = m; else lo = m; }
            if (!vert) { double c = lo - Math.Sign(st) * .005; if (!H(e.Pos + ax * c)) { e.Pos += ax * c; return false; } }
            e.Pos += ax * lo; return false;
        }
        return true;
    }

    /// <summary>One physics step: forces, then the move with collisions. Sets OnGround, InLiquid, HitWall (blocked sideways), Blocked (any way).</summary>
    public static void Move(Entity e, double dt, double stepUp = 0)
    {
        if (e.Ride != null) { EntityRiding.Step(e, dt, stepUp); return; }
        if (EntityRiding.InSpace(e)) { EntityRiding.SpaceStep(e, dt); return; }
        linOn = false; linPending = true; linP = e.Pos; // set up only if the move tests collisions (resting items mostly do not)
        try { MoveIn(e, dt, stepUp); } finally { LinEnd(); }
        EntityRiding.BoardIfOn(e); // stepped onto a vessel (a landed one): aboard it
    }
    static void MoveIn(Entity e, double dt, double stepUp)
    {
        var d = e.Def; double hw = e.HalfW, h = d.Height; V3 g = Up(e.Pos); double gs = GravK(e.Pos.Len);
        // checked 4 times a second, not every frame: inside a block (one was placed on it): out the top, like Minecraft pushes items out
        e.CheckT -= dt; bool check = e.CheckT <= 0; if (check) e.CheckT = .25;
        if (check && Hit(e.Pos, hw, h))
        {
            for (double u = .05; u <= 1.6; u += .05) if (!Hit(e.Pos + g * u, hw, h)) { e.Pos += g * u; break; }
            g = Up(e.Pos);
        }
        double vu = M.Dot(e.Vel, g); V3 vh = e.Vel - g * vu;
        // in water? resting things look only on the 4-a-second check (water flowing over them still lifts them within a quarter second)
        if (check || !e.OnGround || vu > 0 || vh.Len2 >= 1e-4) { V3 mid = e.Pos + g * Math.Min(h * .5, .3); e.InLiquid = Blocks.Wet(GetAt(mid.X, mid.Y, mid.Z)) && !Buoyancy.DryAt(mid); }
        // resting on the ground and not pushed: nothing to do (most dropped items most of the time)
        if (e.OnGround && !e.InLiquid && vu <= 0 && vh.Len2 < 1e-4 && (!check || HitSlice(e.Pos - g * .03, hw * .9, .01, .04)))
        { e.Vel = new V3(); e.HitWall = e.Blocked = false; return; }
        double G = PlayerPhysics.Gravity * gs;
        if (d.Gravity) vu -= G * dt;
        if (e.InLiquid)
        {   // water slows everything; floating things rise to the surface
            if (d.Floats) vu += G * 1.25 * dt;
            vu *= Math.Exp(-3 * dt); vh *= Math.Exp(-2.5 * dt);
        }
        else { vu *= Math.Exp(-d.Drag * dt); vh *= Math.Exp(-(d.Drag + (e.OnGround ? d.Friction : 0)) * dt); }
        vu = Math.Clamp(vu, -60, 60);
        var (tu, tv) = GridAx(e.Pos, g);
        double uv = M.Dot(tu, tv), c = 1 - uv * uv, bu = M.Dot(vh, tu), bv = M.Dot(vh, tv), ca = (bu - uv * bv) / c, cb = (bv - uv * bu) / c;
        V3 before = e.Pos;
        bool blockU = Math.Abs(ca) > 1e-9 && !MoveAxis(e, tu, ca * dt, false), blockV = Math.Abs(cb) > 1e-9 && !MoveAxis(e, tv, cb * dt, false);
        if ((blockU || blockV) && stepUp > 0 && e.OnGround && !e.InLiquid)
        {   // walking into a ledge up to stepUp high (animals: their jump height, at most 1.05): try the move lifted by it, then settle onto
            // the step, like the player walks up slabs (the jump alone was too short for a wide animal to clear a 1-block step)
            V3 blocked = e.Pos; e.Pos = before + g * stepUp;
            if (Hit(e.Pos, hw, h)) e.Pos = blocked; // no head room
            else
            {
                bool u2 = Math.Abs(ca) > 1e-9 && !MoveAxis(e, tu, ca * dt, false), v2 = Math.Abs(cb) > 1e-9 && !MoveAxis(e, tv, cb * dt, false);
                V3 gain = e.Pos - (before + g * stepUp); gain -= g * M.Dot(gain, g);
                V3 had = blocked - before; had -= g * M.Dot(had, g);
                if (gain.Len > had.Len + .01) { MoveAxis(e, g, -stepUp, true); blockU = u2; blockV = v2; } // up and over
                else e.Pos = blocked; // the ledge is higher: no progress
            }
        }
        if (blockU) vh -= tu * ca;
        if (blockV) vh -= tv * cb;
        g = Up(e.Pos); e.OnGround = false; bool blockY = false;
        if (Math.Abs(vu) > 1e-9 && !MoveAxis(e, g, vu * dt, true)) { blockY = true; if (vu < 0) e.OnGround = true; vu = 0; }
        else if (vu <= 0 && HitSlice(e.Pos - g * .03, hw * .9, .01, .04)) e.OnGround = true;
        e.HitWall = blockU || blockV; e.Blocked = e.HitWall || blockY;
        e.Vel = vh + g * vu;
    }
}
