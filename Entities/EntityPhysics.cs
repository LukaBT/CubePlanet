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
        var d = e.Def; double hw = e.HalfW, h = d.Height; V3 g = Up(e.Pos); double gs = GravK(e.Pos.Len);
        // checked 4 times a second, not every frame: inside a block (one was placed on it): out the top, like Minecraft pushes items out
        e.CheckT -= dt; bool check = e.CheckT <= 0; if (check) e.CheckT = .25;
        if (check && Hit(e.Pos, hw, h))
        {
            for (double u = .05; u <= 1.6; u += .05) if (!Hit(e.Pos + g * u, hw, h)) { e.Pos += g * u; break; }
            g = Up(e.Pos);
        }
        V3 mid = e.Pos + g * Math.Min(h * .5, .3); e.InLiquid = Blocks.Wet(GetAt(mid.X, mid.Y, mid.Z));
        double vu = M.Dot(e.Vel, g); V3 vh = e.Vel - g * vu;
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
