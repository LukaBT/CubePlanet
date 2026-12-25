namespace CubePlanet;

/// <summary>
/// Aboard a moving vessel (VESSELS.md sections 10 and 14, step 2). Near an awake vessel the player is kept in its frame: feet position and
/// velocity in its local grid (P.lp, P.lv, relative to the vessel's material), collisions against its cells (and the ground when it is
/// low), and the gravity felt there: gravity minus the vessel's own acceleration. In orbit that is nothing, so the player floats
/// (W A S D / Space / Shift push gently along the view, the cabin air slows them down); under thrust, on a pad or landed they stand on the
/// face it presses them toward and walk as usual. The camera turns with the vessel. More than <see cref="Reach"/> m out of its bounds the
/// player flies freely again (PlayerPhysics.SpaceTick), which boards the nearest vessel when they come close and slow.
/// </summary>
public static class Riding
{
    /// <summary>Floating: top speed (m/s) and how fast it is reached (1/s); how fast you steady yourself with no key pressed (1/s: from
    /// 3 m/s to a stop in about 2 s, so a push up does not carry you on into the ceiling); below this felt gravity
    /// (m/s^2) the player floats; reach (m) out of the bounds before free flight; body height (m) along the up axis.</summary>
    public const double FloatSpeed = 3, FloatResponse = 1.5, FloatDrag = 2, Weightless = .3, Reach = 3, H = 1.8, BoardSpeed = 3;
    /// <summary>Flying aboard, the vessel's frame holds within this far of its bounds (m); further, the player flies on over the planet.</summary>
    public const double FlyReach = 60;
    public static Vessel V => P.ride;
    /// <summary>The local axis (0 x, 1 y, 2 z) and its sign the player's head points along: away from the felt gravity (the vessel's up
    /// while floating).</summary>
    public static int UpAxis = 1, UpSign = 1;
    public static bool Floating, Ground;
    static bool climbing; // on a ladder this step, or not walking (no stepping up)
    /// <summary>Gravity felt in the vessel (local, m/s^2) standing still there: what decides the floor and floating. FeltMove: what the
    /// player felt in the last substep, moving as they were (a spinning vessel's Coriolis part included: heavier running along the spin).</summary>
    public static V3 Felt, FeltMove;
    static V3 ex0, ey0, ez0, vel0, com0; static bool have0;
    /// <summary>Free camera aboard (V): the camera's place in the vessel's grid and in the world after the last frame (it moves with the
    /// vessel, the free-camera keys move it from there).</summary>
    static V3 camL, camW; static bool camHave;
    public static void ForgetCam() => camHave = false;

    static V3 Ax(int a) => a == 0 ? new V3(1, 0, 0) : a == 1 ? new V3(0, 1, 0) : new V3(0, 0, 1);
    static V3 With(V3 v, int a, double x) => a == 0 ? new V3(x, v.Y, v.Z) : a == 1 ? new V3(v.X, x, v.Z) : new V3(v.X, v.Y, x);
    static V3 Loc(Vessel v, V3 w) => new(M.Dot(w, v.Ex), M.Dot(w, v.Ey), M.Dot(w, v.Ez));
    /// <summary>Aboard a vessel with a ring band, more than <see cref="RingAxisClear"/> m from its axis: the body's (and the view's) up points
    /// at the ring's axis wherever the player is (the floor is the ring's outer side; turning left and right stays level along the ring),
    /// not one of the vessel's six directions. RingUpL: that up in the vessel's frame.</summary>
    public static bool InRing; static V3 ringUpL;
    public const double RingAxisClear = 3;
    static V3 Up => InRing ? ringUpL : Ax(UpAxis) * UpSign;
    /// <summary>The body's up in the vessel's frame (one of its axes, or toward a ring's axis).</summary>
    public static V3 UpLocal => Up;
    /// <summary>Up toward the ring's axis at local point lp (false: no ring, or too near its axis for a direction).</summary>
    public static bool RingUp(Vessel v, V3 lp, out V3 u)
    {
        u = default; if (v.Ring is not { Hull: false } r) return false; // a hull's skin: no ring up
        double dx = r.Cx - lp.X, dy = r.Cy - lp.Y, d = Math.Sqrt(dx * dx + dy * dy); if (d < RingAxisClear) return false;
        u = new V3(dx / d, dy / d, 0); return true;
    }

    /// <summary>The player's velocity in the world frame.</summary>
    public static V3 WorldVel() => P.ride is { } v ? Vessels.PointVel(v, P.p) + v.DirToWorld(P.lv) : P.vel;

    /// <summary>Is world point w within margin m of the vessel's bounding box (local)?</summary>
    public static bool Near(Vessel v, V3 w, double m)
    {
        V3 l = v.ToLocal(w);
        return l.X > v.MinX - m && l.X < v.MaxX + 1 + m && l.Y > v.MinY - m && l.Y < v.MaxY + 1 + m && l.Z > v.MinZ - m && l.Z < v.MaxZ + 1 + m;
    }

    /// <summary>Into the vessel's frame, moving at world velocity vel.</summary>
    public static void Board(Vessel v, V3 vel) => Board(v, vel, true);
    static void Board(Vessel v, V3 vel, bool unstick)
    {
        P.ride = v; P.space = false; P.rail = null; P.fly = false; P.vh = new V3(); P.vu = 0; P.vel = new V3();
        P.lp = v.ToLocal(P.p); P.lv = Loc(v, vel - Vessels.PointVel(v, P.p));
        UpAxis = 1; UpSign = 1; have0 = false; Felt = new V3(); Floating = true; Ground = false;
        InRing = RingUp(v, P.lp, out ringUpL);
        V3 g = VesselPhysics.GravityAt(P.p); if (v.Asleep && g.Len2 > 0) Orient(Loc(v, g)); // landed: stand the way the ground pulls
        if (unstick) Unstick(v);
    }
    /// <summary>Out of the vessel's frame: free flight at the current velocity (walking when slow or landed).</summary>
    public static void Unboard()
    {
        if (P.ride is not { } v) return;
        V3 vel = WorldVel(); P.ride = null; P.lv = new V3(); have0 = false;
        PlayerPhysics.StartSpace(vel); // a vessel docked into another: free flight boards that one next frame
    }

    /// <summary>The vessel v the player is aboard is n from now on, its grid turned (<see cref="VesselDocking.Upright"/>): at and dir take a point and a direction of the one to the other.</summary>
    public static void Turned(Vessel v, Vessel n, Func<V3, V3> at, Func<V3, V3> dir)
    {
        if (P.ride != v) return; P.ride = n; P.lp = at(P.lp); P.lv = dir(P.lv); V3 u = dir(Ax(UpAxis) * UpSign); UpAxis = Math.Abs(u.X) > .5 ? 0 : Math.Abs(u.Y) > .5 ? 1 : 2; UpSign = u[UpAxis] > 0 ? 1 : -1; have0 = false;
    }
    /// <summary>How much of a sideways pull a floor holds against, per m/s^2 pressing onto it (static friction: slopes up to ~31 degrees).</summary>
    public const double GripMu = .6;
    /// <summary>The part of a sideways pull (side) left once a floor pressed on with gm (m/s^2) holds against up to GripMu gm of it: a gentle
    /// slope of the felt gravity (a flat floor away from the middle of a spinning cabin is one) holds still, a steep one slides.</summary>
    public static V3 Grip(V3 side, double gm)
    {
        double s = side.Len, hold = GripMu * Math.Max(0, gm); return s <= hold ? new V3() : side * ((s - hold) / s);
    }

    static void Orient(V3 gl)
    {
        int a = Math.Abs(gl.X) >= Math.Abs(gl.Y) && Math.Abs(gl.X) >= Math.Abs(gl.Z) ? 0 : Math.Abs(gl.Y) >= Math.Abs(gl.Z) ? 1 : 2;
        UpAxis = a; UpSign = gl[a] > 0 ? -1 : 1;
    }

    /// <summary>B while floating aboard: the face you look at becomes the floor. Down is the vessel direction nearest the view (its axis and
    /// sign), the body turns about its middle (only where it fits) and the view rolls so that floor is at the bottom of the screen. Nothing
    /// else changes the floor while floating; felt gravity (thrust, landed) still decides it.</summary>
    public static void SetFloor()
    {
        if (P.ride is not { } v || !P.on) { UI.Note("B picks the floor while floating aboard a vessel", 2); return; }
        if (InRing) { UI.Note("In a ring the floor is always its outer side: down points away from its axis", 2); return; }
        if (!Floating) { UI.Note("Not weightless here: the floor is where the felt gravity pulls", 2); return; }
        V3 cf = Loc(v, C.f); int a = Math.Abs(cf.X) >= Math.Abs(cf.Y) && Math.Abs(cf.X) >= Math.Abs(cf.Z) ? 0 : Math.Abs(cf.Y) >= Math.Abs(cf.Z) ? 1 : 2, s = cf[a] > 0 ? -1 : 1;
        if ((a, s) != (UpAxis, UpSign))
        {
            V3 mid = P.lp + Up * (H / 2); var (ua, us) = (UpAxis, UpSign); (UpAxis, UpSign) = (a, s);
            V3 feet = mid - Up * (H / 2); if (ColFine(v, feet)) { (UpAxis, UpSign) = (ua, us); UI.Note("No room to turn that way here", 2); return; }
            P.lp = feet;
        }
        // the view rolled (about where it looks) so the new up is up on screen; looking straight at the floor it keeps its roll
        V3 uw = v.DirToWorld(Up), u2 = uw - C.f * M.Dot(uw, C.f); if (u2.Len > .05) C.u = M.Nrm(u2);
        UI.Note($"Floor: the {Names[a * 2 + (s > 0 ? 1 : 0)]} face of {v.Name} (B: the face you look at)", 2);
    }
    /// <summary>Stand with up along the local direction u (the nearest axis) when the body fits that way (leaving a pod: its floor).</summary>
    public static void TryUp(V3 u)
    {
        if (P.ride is not { } v || InRing) return;
        int a = Math.Abs(u.X) >= Math.Abs(u.Y) && Math.Abs(u.X) >= Math.Abs(u.Z) ? 0 : Math.Abs(u.Y) >= Math.Abs(u.Z) ? 1 : 2, s = u[a] > 0 ? 1 : -1;
        var (ua, us) = (UpAxis, UpSign); (UpAxis, UpSign) = (a, s); if (ColFine(v, P.lp)) (UpAxis, UpSign) = (ua, us);
    }
    static readonly string[] Names = { "east", "west", "top", "bottom", "south", "north" }; // the floor's face: down along +x, -x, +y, -y, +z, -z

    /// <summary>Do the vessel's own blocks hold up a body with its feet at world point feet, up along upW (any of the feet's points over a
    /// block within 6 cm: a deck's plate is 6.25 cm)? Standing on the ground beside a landed vessel, in its bounds, they don't. The feet's
    /// points as walking on the planet takes them (Pcol: along its grid), so both agree on a deck's edge (they did not: half over one,
    /// riding said off it and walking said on it, and the player was left standing on a moving wagon's edge walking, not carried).</summary>
    public static bool StandsOn(Vessel v, V3 feet, V3 upW)
    {
        var (a1, a2) = Collision.GridAx(feet, upW); double hw = PlayerPhysics.HW;
        foreach (var o in Collision.HOF)
            foreach (double d in new[] { .02, .06 })
                if (v.SolidAt(feet - upW * d + a1 * (o[0] * hw) + a2 * (o[1] * hw))) return true;
        return false;
    }
    /// <summary>In the air over the vessel's blocks: one of them under the feet (their middle or corners), within <see cref="OverReach"/> m
    /// down. A jump aboard stays in its frame (the player lands back where they jumped on a moving train); off its side they leave it.</summary>
    public static bool Over(Vessel v, V3 feet, V3 upW)
    {
        V3 a1 = M.Nrm(M.Cross(upW, Math.Abs(upW.X) < .9 ? new V3(1, 0, 0) : new V3(0, 1, 0))), a2 = M.Cross(upW, a1); double hw = PlayerPhysics.HW;
        for (double d = .05; d <= OverReach; d += .25)
        {
            if (v.SolidAt(feet - upW * d)) return true;
            foreach (var o in Collision.HOF) if (v.SolidAt(feet - upW * d + a1 * (o[0] * hw) + a2 * (o[1] * hw))) return true;
        }
        return false;
    }
    public const double OverReach = 3;
    /// <summary>Does a vessel carry the player (feet at world point feet, up along upW)? Only inside it (within its hull's skin, within a
    /// ring's band, in one of its rooms) or touching one of its blocks (within 8 cm of the body). Anywhere near its bounds it did: on the
    /// ground beside a landed rocket the player rocked with it, and floating up to a ring station from outside its spin pulled them out
    /// toward its band's inner side.</summary>
    public static bool Attached(Vessel v, V3 feet, V3 upW)
    {
        // free fall without a spin: being in its frame or not changes nothing felt; near it is aboard, as before (floating up to a wall)
        if (v.Rock != null) { v.CellAtLocal(v.ToLocal(feet + upW), out int rx, out int ry, out int rz); if (!v.Beyond(rx, ry, rz)) return true; } // (a loose moon: in it, and close over its ground or what is built on it)
        else if (!v.Asleep && !Bearings.IsRing(v) && v.AngVel.Len < .02 && v.BoundsCentre.Len - R > v.BoundsRadius + HMAX + 8) return true;
        foreach (double hgt in new[] { .3, 1.5 })
        {
            v.CellAtLocal(v.ToLocal(feet + upW * hgt), out int x, out int y, out int z);
            if (v.InRing(x) ? !v.Beyond(x, y, z) : v.InHull(x, y, z)) return true;
            if (GasRooms.Around(v.At(x, y, z)) != null) return true;
        }
        V3 a1 = M.Nrm(M.Cross(upW, Math.Abs(upW.X) < .9 ? new V3(1, 0, 0) : new V3(0, 1, 0))), a2 = M.Cross(upW, a1); double hw = PlayerPhysics.HW + .08;
        foreach (double hgt in new[] { -.08, .1, .9, 1.7, H + .08 })
        {
            if (v.SolidAt(feet + upW * hgt)) return true;
            foreach (var o in Collision.HOF) if (v.SolidAt(feet + upW * hgt + a1 * (o[0] * hw) + a2 * (o[1] * hw))) return true;
        }
        // closed in by its blocks (a cabin without air; a tube: a spoke, a bearing's passage): four of the six ways from the body's middle
        // (along the vessel's axes) meet them within 40 m (outside a ring's band one or two do)
        // (any block in a cell counts: a thin plate wall is between the samples; at a bearing the other half's too)
        V3 mid = feet + upW * (H / 2); int walls = 0, tried = 0; var br = Bearings.All.Count > 0 ? Bearings.Of(v) : null; var other = br == null ? null : br.Ring == v ? br.Spine : br.Ring;
        bool Block(Vessel q, V3 w) { q.CellAtLocal(q.ToLocal(w), out int x, out int y, out int z); return q.Get(x, y, z) != 0; }
        foreach (V3 d in new[] { v.Ex, -v.Ex, v.Ey, -v.Ey, v.Ez, -v.Ez })
        {
            tried++; for (double s = .5; s <= 40; s += .5) if (Block(v, mid + d * s) || other != null && Block(other, mid + d * s)) { walls++; break; }
            if (walls + 6 - tried < 4) return false; // (it can't reach four now)
        }
        return walls >= 4;
    }
    /// <summary>The player's box (feet at local point f, H tall along the up axis, HW half wide) overlaps a vessel block (or the ground,
    /// when the vessel is low).</summary>
    public static bool Col(Vessel v, V3 f) => Col(v, f, BodyH);
    /// <summary>Heights up the body Col tests (Collision.PH's scale: 1.75 is the top), 0.2 m apart: a cable (a 25 cm bar) across a body moving
    /// past it can't slip between two of them (the planet's 4 heights, 0.6 m apart, would let it).</summary>
    static readonly double[] BodyH = { .001, .2, .4, .6, .8, 1.0, 1.2, 1.4, 1.6, 1.75 };
    /// <summary>Col's heights above <see cref="PlayerPhysics.STEP"/> (0.72 m up of 1.8 m and over).</summary>
    static readonly double[] TallH = { .7, .9, 1.1, 1.3, 1.5, 1.75 };
    /// <summary>The body with its feet at f has a block in it above a step's height: no lift up to a step (StepUp, RingRise) frees it, as
    /// any such lift keeps that height in the body. Walking into a wall each blocked 5 cm went through 15 rises and 30 step heights, each
    /// a dense test of the body's faces (2026-12-09: 1-2 ms a frame pressing into a wall); a wall is found here at once.</summary>
    static bool Tall(Vessel v, V3 f) => Col(v, f, TallH);
    /// <summary>Col and the whole surface of the body tested <see cref="Dense"/> apart. Col's points are 12 cm apart across the body and
    /// 20 cm up it: a plate (1/16 m) can pass between them. Any plate through the body crosses its surface (a plate is wider than the
    /// body), so a body put somewhere (boarding, leaving a seat, turning, the free camera's return) that passes this has no plate through
    /// it.</summary>
    public static bool ColFine(Vessel v, V3 f) => Col(v, f, BodyH) || Surface(v, f, default, true);
    /// <summary>Col for a body moved by dir to feet f: and the faces it moved toward tested <see cref="Dense"/> apart. A move (in steps
    /// under a plate's thickness) brings a plate into the body only through those faces, so a plate between Col's points (an edge of
    /// a deck beside its ladder hole, a wall's end) stops it as a wall does: floating past one, the body no longer slips onto it.</summary>
    public static bool ColMove(Vessel v, V3 f, V3 dir) => Col(v, f, BodyH) || Surface(v, f, dir, false);
    /// <summary>Walking aboard into a ledge up to <see cref="PlayerPhysics.STEP"/> high (a slab, a stair), standing on a floor: the body goes up
    /// onto it, as on the planet (Player.StepMv): the lowest lift (2 cm steps) with room over the head now and the move free there. A full
    /// block still stops it.</summary>
    /// <summary>A flat conveyor belt under the feet aboard moves the player along it (Conveyor.CarryPlayer on the planet).</summary>
    static void CarryOnBelt(Vessel v, V3 u, double h)
    {
        BlockPos under = default; bool found = false;
        foreach (double at in new[] { -.05, .1 })
        {
            v.CellAtLocal(P.lp + u * at, out int x, out int y, out int z);
            if (Conveyor.IsBelt(v.Get(x, y, z))) { under = v.At(x, y, z); found = true; break; }
        }
        if (!found || Conveyor.Slope(under) != "flat") return;
        var (dx, _, dz) = Conveyor.Dir(Conveyor.Facing(under));
        V3 d = v.CellDir(under.X, under.Y, under.Z, new V3(dx, 0, dz)); d -= u * M.Dot(d, u); if (d.Len2 < 1e-9) return;
        V3 mv = M.Nrm(d) * (ConveyorBehavior.Speed * h);
        if (!ColMove(v, P.lp + mv, mv)) P.lp += mv;
    }
    static bool StepUp(Vessel v, V3 np, V3 move, V3 u)
    {
        if (!Ground || Floating || Tall(v, np)) return false;
        for (double lift = .02; lift <= PlayerPhysics.STEP + 1e-9; lift += .02)
        {
            if (ColMove(v, P.lp + u * lift, u * lift)) return false; // no head room to go up this far
            if (!ColMove(v, np + u * lift, move)) { P.lp = np + u * lift; return true; }
        }
        return false;
    }
    /// <summary>How far apart (m) the points Surface tests are: under a plate's thickness (1/16 m) over the square root of 2, so a plate
    /// crossing a face at any angle (a curved hull's skin too) covers one of them.</summary>
    public const double Dense = .04;
    /// <summary>The body's axes in the vessel's frame: up, and the two across it.</summary>
    static (V3 u, V3 a1, V3 a2) Body() { V3 u = Up; return (u, InRing ? new V3(-u.Y, u.X, 0) : Ax((UpAxis + 1) % 3), InRing ? new V3(0, 0, 1) : Ax((UpAxis + 2) % 3)); }
    /// <summary>The faces of the body box (feet at f) tested <see cref="Dense"/> apart against the vessel's blocks (at a bearing, the other
    /// half's too): all six (all), else those dir points out of. The ground is left to Col (its blocks are not thin).</summary>
    static bool Surface(Vessel v, V3 f, V3 dir, bool all)
    {
        var (u, a1, a2) = Body(); double hw = PlayerPhysics.HW, h0 = .001 * H / 1.75, hh = H - h0;
        var br = Bearings.All.Count > 0 ? Bearings.Of(v) : null; Vessel other = br?.Other(v); bool nearPlane = false;
        if (br != null) { var (s0, rho0) = br.Where(v, f); nearPlane = Math.Abs(s0) < H + 1 && rho0 < Bearing.Seal + 1; }
        int nw = (int)Math.Ceiling(2 * hw / Dense), nh = (int)Math.Ceiling(hh / Dense);
        int clr = Clear(v, f, u, a1, a2, nearPlane); if (clr == 7) return false;
        bool Face(V3 o, V3 e1, double l1, int n1, V3 e2, double l2, int n2)
        {
            for (int i = 0; i <= n1; i++)
                for (int j = 0; j <= n2; j++)
                {
                    V3 q = o + e1 * (i * l1 / n1) + e2 * (j * l2 / n2);
                    if (clr != 0 && (clr & Band(M.Dot(q - f, u))) != 0) continue; // nothing in that band's cells
                    if (v.SolidLocal(q) || nearPlane && other.SolidLocal(other.ToLocal(v.ToWorld(q)))) return true;
                }
            return false;
        }
        const double e = 1e-9; double cu = M.Dot(dir, u), c1 = M.Dot(dir, a1), c2 = M.Dot(dir, a2);
        V3 b = f + u * h0; // the middle of the soles
        if ((all || c1 > e) && Face(b + a1 * hw - a2 * hw, a2, 2 * hw, nw, u, hh, nh)) return true;
        if ((all || c1 < -e) && Face(b - a1 * hw - a2 * hw, a2, 2 * hw, nw, u, hh, nh)) return true;
        if ((all || c2 > e) && Face(b + a2 * hw - a1 * hw, a1, 2 * hw, nw, u, hh, nh)) return true;
        if ((all || c2 < -e) && Face(b - a2 * hw - a1 * hw, a1, 2 * hw, nw, u, hh, nh)) return true;
        if ((all || cu > e) && Face(b + u * hh - a1 * hw - a2 * hw, a1, 2 * hw, nw, a2, 2 * hw, nw)) return true;
        if ((all || cu < -e) && Face(b - a1 * hw - a2 * hw, a1, 2 * hw, nw, a2, 2 * hw, nw)) return true;
        return false;
    }
    /// <summary>Longest move (m) checked at once aboard: under the thinnest panel (1/16 m), so no part of the body steps through one.</summary>
    public const double MaxStep = .05;
    /// <summary>In a ring, how far (m) a step along its floor may lift the body to go on over it: the floor curves up ahead and rises at
    /// each cell's edge (a few mm in a 40 m ring); under a plate's thickness, so a plate on the floor still stops the feet.</summary>
    public const double RingRise = .03;
    /// <summary>How near (m) a blocked move goes up to what blocks it: the halving stops there (standing, each substep's fall into the floor
    /// is 3 mm: 2 halvings, not 7).</summary>
    const double Snug = .001;
    /// <summary>A body overlapping the vessel's blocks (put aboard inside a floor plate, say) moves out the shortest way up (where the eyes
    /// are) within 2.5 m, else down; false: no free place that near.</summary>
    public static bool Unstick(Vessel v)
    {
        if (P.ride != v || !ColFine(v, P.lp)) return true;
        foreach (int s in new[] { 1, -1 })
            for (double d = .05; d <= 2.5; d += .05)
                if (!ColFine(v, P.lp + Up * (s * d))) { P.lp += Up * (s * d); P.p = v.ToWorld(P.lp); P.lv = new V3(); return true; }
        // a wall's plate through the body from head to feet (up and down never free it): sideways, the shortest way, within 0.6 m
        var (_, a1, a2) = Body();
        for (double d = .02; d <= .6; d += .02)
            foreach (V3 dir in new[] { a1, -a1, a2, -a2 })
                if (!ColFine(v, P.lp + dir * d)) { P.lp += dir * d; P.p = v.ToWorld(P.lp); P.lv = new V3(); return true; }
        return false;
    }

    /// <summary>
    /// Out of a seat (cell seatCell, its middle at local point seat, the pod's up upL): where the body fits nearest it, reached from the
    /// seat along a straight line through no block, so never through a wall, a deck or the hull to its other side. Looked for round the
    /// seat at its floor first, then higher and lower, out to 4 m; the body stands as the pod does (in a ring: toward its axis). feet: the
    /// body's feet; way: its up there (for <see cref="BoardAt"/>). False: no such place.
    /// </summary>
    public static bool SpotNear(Vessel v, V3 seat, (int x, int y, int z) seatCell, V3 upL, out V3 feet, out (int a, int s, bool ring, V3 ru) way)
    {
        feet = default; way = default; var keep = (UpAxis, UpSign, InRing, ringUpL);
        try
        {
            InRing = false; Orient(-upL); var podWay = (UpAxis, UpSign);
            if (RingUp(v, seat, out var ru0)) { InRing = true; ringUpL = ru0; }
            var (u, a1, a2) = Body();
            var cands = new List<(double cost, V3 f, bool floor)>();
            foreach (double dv in new[] { 0, .5, -.5, 1, -1, 1.5, 2 })
                for (double r = .8; r <= 4.01; r += .2)
                    for (int k = 0; k < 16; k++)
                    {
                        double an = k * Math.PI / 8;
                        cands.Add((r + Math.Abs(dv) * 1.2 + k * 1e-4, seat + u * (dv - .5) + a1 * (Math.Cos(an) * r) + a2 * (Math.Sin(an) * r), dv == 0));
                    }
            foreach (var (_, f0, floor) in cands.OrderBy(c => c.cost))
            {
                V3 f = f0;
                if (RingUp(v, f, out var ru)) { InRing = true; ringUpL = ru; } else { InRing = false; (UpAxis, UpSign) = podWay; }
                // (the cheap test first); at the seat's floor, up onto what is there (a deck's plate, the pod standing on it): up to 30 cm
                bool hit = Col(v, f);
                if (hit && floor) for (double k = .01; k <= .3 && hit; k += .01) if (!Col(v, f0 + Up * k)) { f = f0 + Up * (k + .002); hit = false; }
                if (hit) continue;
                V3 mid = f + Up * (H / 2);
                if (Through(v, seat, mid, seatCell) || Through(v, seat, f + Up * .2, seatCell) || ColFine(v, f)) continue;
                feet = f; way = (UpAxis, UpSign, InRing, ringUpL); return true;
            }
            return false;
        }
        finally { (UpAxis, UpSign, InRing, ringUpL) = keep; }
    }
    /// <summary>Does the straight line from local point a to b pass through a vessel block (every 2 cm: under a plate's thickness), the
    /// seat's own cell left out?</summary>
    static bool Through(Vessel v, V3 a, V3 b, (int x, int y, int z) skip)
    {
        int n = Math.Max(1, (int)Math.Ceiling((b - a).Len / .02));
        for (int i = 1; i <= n; i++)
        {
            V3 q = a + (b - a) * ((double)i / n);
            if (((int)Math.Floor(q.X), (int)Math.Floor(q.Y), (int)Math.Floor(q.Z)) == skip) continue;
            v.CellAtLocal(q, out int x, out int y, out int z); if ((x, y, z) == skip) continue;
            if (v.SolidLocal(q)) return true;
        }
        return false;
    }
    /// <summary>Aboard v with the feet at local point feet, standing the way <see cref="SpotNear"/> found, moving at world velocity vel.</summary>
    public static void BoardAt(Vessel v, V3 vel, V3 feet, (int a, int s, bool ring, V3 ru) way)
    {
        P.p = v.ToWorld(feet); Board(v, vel, false); P.lp = feet; (UpAxis, UpSign, InRing, ringUpL) = way;
    }
    /// <summary>Tests: the hitbox point by point everywhere (Clear off), to check it answers the same.</summary>
    internal static bool NoFastClear;
    /// <summary>Tests: how many times a band was found empty.</summary>
    internal static long Cleared;
    /// <summary>Tests: does the body with its feet at local point f of v (standing toward the ring's axis there, in a ring) overlap a block?</summary>
    internal static bool TestHits(Vessel v, V3 f)
    {
        var keep = (UpAxis, UpSign, InRing, ringUpL);
        try { if (RingUp(v, f, out var u)) { InRing = true; ringUpL = u; } else InRing = false; return ColFine(v, f); }
        finally { (UpAxis, UpSign, InRing, ringUpL) = keep; }
    }
    /// <summary>The body's three height bands (feet, middle, head: bits 1, 2, 4) a point h up from the feet is in.</summary>
    static int Band(double h) => h < BandLow ? 1 : h < BandHigh ? 2 : 4;
    const double BandLow = .35, BandHigh = 1.1;
    /// <summary>Which of the body's height bands (feet at f) have no block in any cell they could reach (bits as <see cref="Band"/>): the
    /// hitbox's points there need no test (walking, only the feet's band is near the floor). None where the ground or a bearing's other
    /// half counts (unknown), or an elevator car is near.</summary>
    static int Clear(Vessel v, V3 f, V3 u, V3 a1, V3 a2, bool unknown)
    {
        if (NoFastClear || unknown || Elevator.OnVessels > 0 && Elevator.NearOnVessel(v, f, H + 1)) return 0;
        double hw = PlayerPhysics.HW + .01; int clr = 0;
        for (int b = 0; b < 3; b++)
        {
            double h0 = b == 0 ? -.01 : b == 1 ? BandLow - .01 : BandHigh - .01, h1 = b == 0 ? BandLow + .01 : b == 1 ? BandHigh + .01 : H + .01;
            V3 lo = new(1e18, 1e18, 1e18), hi = new(-1e18, -1e18, -1e18);
            for (int i = 0; i < 8; i++)
            {
                V3 q = f + u * ((i & 1) == 0 ? h0 : h1) + a1 * ((i & 2) == 0 ? -hw : hw) + a2 * ((i & 4) == 0 ? -hw : hw);
                lo = new V3(Math.Min(lo.X, q.X), Math.Min(lo.Y, q.Y), Math.Min(lo.Z, q.Z)); hi = new V3(Math.Max(hi.X, q.X), Math.Max(hi.Y, q.Y), Math.Max(hi.Z, q.Z));
            }
            if (v.NoCellsIn(lo, hi)) clr |= 1 << b;
        }
        if (clr != 0) Cleared++;
        return clr;
    }
    static bool Col(Vessel v, V3 f, double[] heights, bool partner = true)
    {
        V3 u = Up, a1 = InRing ? new V3(-u.Y, u.X, 0) : Ax((UpAxis + 1) % 3), a2 = InRing ? new V3(0, 0, 1) : Ax((UpAxis + 2) % 3); double hw = PlayerPhysics.HW; // in a ring: along it and along its axis
        bool ground = v.BoundsCentre.Len - R < v.BoundsRadius + HMAX + 8;
        // at a ring station's bearing the other half's blocks count too (near its seal plane)
        var br = Bearings.All.Count > 0 ? Bearings.Of(v) : null; Vessel other = br?.Other(v); bool nearPlane = false;
        if (br != null && partner) { var (s0, rho0) = br.Where(v, f); nearPlane = Math.Abs(s0) < H + 1 && rho0 < Bearing.Seal + 1; }
        var clr = Clear(v, f, u, a1, a2, nearPlane || ground); if (clr == 7) return false;
        foreach (var o in Collision.HOF)
            foreach (double h in heights)
            {
                if ((clr & Band(h * H / 1.75)) != 0) continue; // nothing in that band's cells
                V3 q = f + a1 * (o[0] * hw) + a2 * (o[1] * hw) + u * (h * H / 1.75);
                if (v.SolidLocal(q)) return true; // straight cells and a ring's band
                if (nearPlane && other.SolidLocal(other.ToLocal(v.ToWorld(q)))) return true;
                if (ground) { V3 w = v.ToWorld(q); if (Collision.TerrainSolidAt(w.X, w.Y, w.Z)) return true; }
            }
        return false;
    }

    /// <summary>One frame aboard, after the vessels moved (Game, in place of free flight): felt gravity, walking or floating, collisions,
    /// the camera turned with the vessel and put at the eyes.</summary>
    public static void Tick(double dt, double fw, double sd, bool jump, bool sneak, bool ctrl)
    {
        var v = P.ride;
        if (v == null || dt <= 0) return;
        { int ride = Elevator.Update(dt, jump, sneak); if ((ride & 1) != 0) jump = false; if ((ride & 2) != 0) sneak = false; } // elevator cars move (one on this vessel carries the player)
        if (P.ride != v) return;
        if (P.fly && Floating && !v.Asleep) P.fly = false; // no flying in free fall (PlayerPhysics.ToggleFly): you float with the vessel
        if (!Vessels.All.Contains(v)) { Unboard(); return; }
        V3 com = v.ToWorld(v.CoM);
        // the vessel's own acceleration apart from gravity: its velocity change less the gravity it fell in (trapezoid); landed it holds
        // the player up against gravity
        V3 aNg = v.Asleep ? -VesselPhysics.GravityAt(com) : have0 ? (v.Vel - vel0) / dt - (VesselPhysics.FallAt(com0, vel0) + VesselPhysics.FallAt(com, v.Vel)) * .5 : new V3();
        if (!v.Asleep && aNg.Len < .05) aNg = new V3();
        if (have0)
        {   // the view turns with the vessel
            V3 Turn(V3 w) { V3 l = new(M.Dot(w, ex0), M.Dot(w, ey0), M.Dot(w, ez0)); return v.DirToWorld(l); }
            C.f = M.Nrm(Turn(C.f)); C.u = M.Nrm(Turn(C.u));
        }
        ex0 = v.Ex; ey0 = v.Ey; ez0 = v.Ez; vel0 = v.Vel; com0 = com; have0 = true;
        // in a ring: up toward its axis where the player is now (switching to it only where the body fits that way round)
        // (turning the body, checked every 5 cm up it: a turn can bring a plate's edge between Col's heights)
        if (RingUp(v, P.lp, out var ru)) { bool was = InRing; InRing = true; var keep = ringUpL; ringUpL = ru; if (!was && ColFine(v, P.lp)) { InRing = false; ringUpL = keep; } }
        else if (InRing)
        {   // near the ring's axis up is the vessel's direction nearest the ring's last; where the body doesn't fit that way round yet (it
            // turns about its feet) it stays as it was, to try again next frame
            var keepA = (UpAxis, UpSign); InRing = false; Orient(-ringUpL);
            if (ColFine(v, P.lp)) { (UpAxis, UpSign) = keepA; InRing = true; }
        }
        if (!P.on)
        {   // free camera: the body stays where it is aboard; the camera is carried along with the vessel and the keys move it from there
            P.p = v.ToWorld(P.lp); P.gv = v.DirToWorld(Up); P.lv = new V3();
            V3 cam = new(C.x, C.y, C.z); if (camHave) cam = v.ToWorld(camL) + (cam - camW);
            C.x = cam.X; C.y = cam.Y; C.z = cam.Z; camL = v.ToLocal(cam); camW = cam; camHave = true;
            return;
        }
        V3 wp = v.ToWorld(P.lp); V3 felt0 = Loc(v, VesselPhysics.GravityAt(wp) - VesselPhysics.GravityAt(com) - aNg); // all but the spin's part
        if (v.Asleep) felt0 = Loc(v, VesselPhysics.GravityAt(wp));
        // a spinning vessel: the spin's part at the middle of the body; standing still (Felt decides the floor and floating), and while
        // moving (SpinMove: Coriolis too, every substep, with the velocity then)
        V3 SpinAt(V3 lp, V3 lv) => v.Asleep ? new V3() : Loc(v, VesselPhysics.Spin(v, v.DirToWorld(lp + Up * (H / 2) - v.CoM), v.DirToWorld(lv)));
        Felt = felt0 + SpinAt(P.lp, new V3());
        Floating = Felt.Len < Weightless;
        if (!Floating && !InRing) { var (ua, us) = (UpAxis, UpSign); Orient(Felt); if ((ua, us) != (UpAxis, UpSign) && ColFine(v, P.lp)) (UpAxis, UpSign) = (ua, us); }

        if (Bearings.All.Count > 0 && Bearings.Of(v) is { } bp) PushOut(v, bp);
        V3 u = Up, lf = Loc(v, C.f), lr = Loc(v, C.rt), lu = Loc(v, C.up); V3 lv = P.lv;
        int n = Math.Max(1, (int)Math.Ceiling(dt / .017)); double h = dt / n;
        bool swims = GasRooms.PoolAt(v.ToWorld(P.lp + u * .9)) > 0; // (in a tank's liquid)
        bool spin = !v.Asleep && ((v.AngVel + Turning.W).Len2 > 1e-18 || v.AngAcc.Len2 > 1e-18);
        for (int s = 0; s < n; s++)
        {
            V3 fs = spin ? felt0 + SpinAt(P.lp, lv) : Felt; FeltMove = fs;
            if (P.fly && !Floating)
            {   // flying aboard (double Space): as flying over the planet, in the vessel's frame: it carries the player along as it moves
                V3 f2 = lf - u * M.Dot(lf, u); if (f2.Len < .05) { f2 = lu - u * M.Dot(lu, u); if (M.Dot(lf, u) > 0) f2 = -f2; }
                f2 = M.Nrm(f2); V3 r2 = M.Nrm(M.Cross(f2, u)); V3 w = f2 * fw + r2 * sd; if (w.Len > 1) w = M.Nrm(w);
                double k = 1 - Math.Exp(-8 * h), vu = M.Dot(lv, u); V3 vh = lv - u * vu;
                vh += (w * (Camera.FLYS * (ctrl ? 3 : 1)) - vh) * k; vu += (((jump ? 1 : 0) - (sneak ? 1 : 0)) * Camera.FLYS * (ctrl ? 2 : 1) - vu) * k;
                lv = vh + u * vu; climbing = false;
            }
            else if (Floating)
            {
                V3 dir = lf * fw + lr * sd + lu * ((jump ? 1 : 0) - (sneak ? 1 : 0)); if (dir.Len > 1) dir = M.Nrm(dir);
                if (dir.Len2 > 0) lv += (dir * FloatSpeed * (ctrl ? 2 : 1) - lv) * (1 - Math.Exp(-FloatResponse * h));
                else lv *= Math.Exp(-FloatDrag * h);
                lv += fs * h; climbing = false;
            }
            else
            {
                double gm = -M.Dot(fs, u); V3 side = fs + u * gm; // pressed toward the floor by gm; a little sideways (thrust, Coriolis)
                V3 rungs = u; bool climb = fw >= 0 && OnLadder(v, P.lp, out rungs); climbing = climb || (fw == 0 && sd == 0); // (no walking: no stepping up: a spin's sideways push into a ladder's wall is not a step) // on a ladder: forward or jump climbs, sneak goes down, nothing held stays put
                if (Ground) side = Grip(side, gm); // standing: the floor's grip holds against a sideways pull (a flat floor off a spin's axis)
                if (climb) side = new V3(); // on a ladder the hands hold against it (climbing a spoke, Coriolis pushes sideways)
                V3 f2 = lf - u * M.Dot(lf, u); if (f2.Len < .05) { f2 = lu - u * M.Dot(lu, u); if (M.Dot(lf, u) > 0) f2 = -f2; }
                f2 = M.Nrm(f2); V3 r2 = M.Nrm(M.Cross(f2, u));
                V3 w = f2 * (climb ? 0 : fw) + r2 * sd; if (w.Len > 1) w = M.Nrm(w); // (climbing, forward is up the ladder, not off it)
                double sp = sneak ? 1.8 : (ctrl || PlayerPhysics.sprint) && fw > 0 ? 5.8 : 4.3;
                double vu = M.Dot(lv, u); V3 vh = lv - u * vu;
                vh += (w * sp - vh) * (1 - Math.Exp(-(Ground || climb ? 14 : 2.5) * h)) + side * h;
                vu = Math.Max(-55, vu - PlayerPhysics.Gravity * gm / PlayerPhysics.RealG * h); if (jump && Ground) vu = PlayerPhysics.JumpSpeed;
                if (swims && !climb) { vh *= Math.Exp(-1.5 * h); vu = Math.Clamp((Math.Max(vu, -5) + (jump ? 24 : 0) * h) * Math.Exp(-2.2 * h), -5, 5); } if (climb) vu = fw > 0 || jump ? ClimbSpeed : sneak ? -ClimbSpeed : Ground ? Math.Max(0, vu) : 0;
                lv = vh + u * vu;
                // climbing, along the ladder itself (its own up), not straight at a ring's axis: up a spoke off its middle those lines meet at
                // the axis, and the body would drift off the ladder on the way
                if (climb) { V3 hv = vh - rungs * M.Dot(vh, rungs); lv = hv + rungs * vu; }
            }
            // move one local axis at a time: a blocked axis only stops its own part (sliding along walls); in steps under a plate's
            // thickness, so neither the feet nor the head can step over one
            // in a ring along its own ways instead (up, round it, along its axis): its floor is at a slant to the vessel's x and y, so a
            // move along one of them went partly into it and was stopped; round the ring the floor curves up ahead (and steps up a little
            // at each cell's edge), so a move along the floor may lift the body up to RingRise to go on over it
            if (InRing)
            {
                u = ringUpL; V3[] ways = { u, new V3(-u.Y, u.X, 0), new V3(0, 0, 1) };
                for (int wi = 0; wi < 3; wi++)
                {
                    V3 ax = ways[wi]; double dAll = M.Dot(lv, ax) * h; if (Math.Abs(dAll) < 1e-12) continue;
                    int m = (int)Math.Ceiling(Math.Abs(dAll) / MaxStep); double d = dAll / m;
                    for (int k = 0; k < m; k++)
                    {
                        V3 np = P.lp + ax * d;
                        if (!ColMove(v, np, ax * d)) { P.lp = np; continue; }
                        bool tall = wi > 0 && Tall(v, np);
                        if (wi > 0 && !tall) { bool over = false; for (double lift = .002; lift <= RingRise + 1e-9; lift += .002) if (!ColMove(v, np + u * lift, ax * d + u * lift)) { P.lp = np + u * lift; over = true; break; } if (over) continue; }
                        if (wi > 0 && !tall && !climbing && StepUp(v, np, ax * d, u)) continue; // a slab, a stair, a kerb: up onto it
                        // sliding: the parts of the move along the vessel's own axes that are free (a spoke's straight walls are along them:
                        // falling down a spoke off its middle, the way out from the axis slants into a wall, and stopping dead would hang the
                        // body there)
                        // only where the free parts are most of the move (a spoke's wall at a slant): pressed into a ring's floor the free part
                        // is its slant (1 % of it a few metres off the bottom), and sliding there carried the body along the floor while the
                        // fall speed into it, never stopped, built up to 55 m/s (2026-12-09: the player slid back, 20 tests a substep)
                        // (the largest parts first; given up once the parts left can't make half of it)
                        bool slid = false; V3 mv = ax * d, keep = P.lp; double free2 = 0, left = mv.Len2;
                        foreach (int e in new[] { 0, 1, 2 }.OrderByDescending(e => Math.Abs(mv[e])))
                        {
                            double c = mv[e]; if (Math.Abs(c) < 1e-9 || free2 + left < .5 * mv.Len2) break; left -= c * c;
                            V3 sp2 = P.lp + Ax(e) * c; if (!ColMove(v, sp2, Ax(e) * c)) { P.lp = sp2; slid = true; free2 += c * c; }
                        }
                        if (slid && free2 >= .5 * mv.Len2) continue;
                        P.lp = keep;
                        double lo = 0, hi = 1; for (int j = 0; j < 7 && Math.Abs(d) * (hi - lo) > Snug; j++) { double mid = (lo + hi) / 2; if (ColMove(v, P.lp + ax * (d * mid), ax * d)) hi = mid; else lo = mid; }
                        P.lp += ax * (d * lo); lv -= ax * M.Dot(lv, ax); break;
                    }
                }
                if (RingUp(v, P.lp, out var ru2)) ringUpL = ru2; // up turns with the body as it goes round
                u = ringUpL;
            }
            else
            for (int a = 0; a < 3; a++)
            {
                double dAll = lv[a] * h; if (Math.Abs(dAll) < 1e-12) continue;
                int m = (int)Math.Ceiling(Math.Abs(dAll) / MaxStep); double d = dAll / m;
                for (int k = 0; k < m; k++)
                {
                    V3 np = P.lp + Ax(a) * d;
                    if (!ColMove(v, np, Ax(a) * d)) { P.lp = np; continue; }
                    if (Funnel(v, np, Math.Abs(d))) continue;
                    if (Math.Abs(M.Dot(Ax(a), u)) < .5 && !climbing && StepUp(v, np, Ax(a) * d, u)) continue; // a slab, a stair, a kerb: up onto it
                    double lo = 0, hi = 1; for (int j = 0; j < 7 && Math.Abs(d) * (hi - lo) > Snug; j++) { double mid = (lo + hi) / 2; if (ColMove(v, P.lp + Ax(a) * (d * mid), Ax(a) * d)) hi = mid; else lo = mid; }
                    P.lp += Ax(a) * (d * lo); lv = With(lv, a, 0); break;
                }
            }
            Ground = !Floating && Col(v, P.lp - u * .04);
            if (Ground) CarryOnBelt(v, u, h); // standing on a flat conveyor belt aboard: it carries the player, as on the planet
        }
        P.lv = lv;
        // through a ring station's bearing: past its seal plane near the axis the player rides the other half (its floor kept)
        if (Bearings.All.Count > 0 && Bearings.Of(v) is { } br)
        {
            var (s, rho) = br.Where(v, P.lp + u * (H / 2)); bool onSpineSide = s > 0;
            if (rho < Bearing.Seal && onSpineSide == (v == br.Ring) && Cross(v, br, u)) { v = P.ride; u = Up; }
        }
        P.p = v.ToWorld(P.lp); V3 uw = v.DirToWorld(u); P.gv = uw; P.vh = new V3(); P.vu = 0;
        V3 eye = P.p + uw * PlayerPhysics.EYE; C.x = eye.X; C.y = eye.Y; C.z = eye.Z;
        camL = v.ToLocal(eye); camW = eye; camHave = true; // a switch to the free camera next frame starts here (the vessel moves first)
        bool aloft = !Floating && !Ground && Over(v, P.p, uw); // (jumped: in the air over its blocks, it stays the frame the player falls back in)
        if (P.fly && !Floating) aloft = Near(v, P.p, FlyReach); // (flying aboard: its frame within FlyReach of it)
        if (!Near(v, P.p, P.fly ? FlyReach : Reach) || !Attached(v, P.p, uw) && !aloft) Unboard(); // (only inside it, touching it or over it: see Attached)
        else if (v.Rock == null && v.BoundsCentre.Len - R < v.BoundsRadius + HMAX + 8 && (!Near(v, P.p, .5) && !aloft || Ground && !StandsOn(v, P.p, uw))) Unboard(); // (landed, settled or still rocking) // stepped off a landed vessel (onto the ground, though still in its bounds: a toppled part's frame is tilted against the ground, and walking on the ground in it went up a slope it could not step up)
    }

    /// <summary>Across a ring station's bearing onto its other half: the body turns about its middle to the other half's way up nearest the
    /// one it had (the halves are turned against each other, so their axes differ), or the next nearest where that does not fit; false
    /// (still riding this half, to try again next frame) where no way round fits yet. Never Unstick: that may go through a wall.</summary>
    static bool Cross(Vessel v, Bearing br, V3 u)
    {
        P.p = v.ToWorld(P.lp); // (WorldVel's point: where the body is now, not where it was last frame, before the vessel moved on)
        var o = br.Other(v); V3 upW = v.DirToWorld(u), midW = v.ToWorld(P.lp + u * (H / 2)), vel = WorldVel();
        V3 upO = Loc(o, upW), midO = o.ToLocal(midW);
        var keep = (UpAxis, UpSign, InRing, ringUpL);
        var ways = new List<(int a, int s, bool ring, V3 ru)>();
        if (RingUp(o, midO, out var ruO)) ways.Add((0, 1, true, ruO));
        else
            foreach (var (a, sg) in Enumerable.Range(0, 6).Select(k => (k / 2, k % 2 == 0 ? 1 : -1)).OrderByDescending(w => upO[w.Item1] * w.Item2))
                ways.Add((a, sg, false, default));
        foreach (var w in ways)
        {
            (UpAxis, UpSign, InRing, ringUpL) = (w.a, w.s, w.ring, w.ru);
            V3 feet = midO - Up * (H / 2); if (ColFine(o, feet)) continue;
            P.p = o.ToWorld(feet); Board(o, vel, false); (UpAxis, UpSign, InRing, ringUpL) = (w.a, w.s, w.ring, w.ru); P.lp = feet;
            return true;
        }
        (UpAxis, UpSign, InRing, ringUpL) = keep; return false;
    }
    /// <summary>At a ring station's bearing the other half turns against this one, so its walls past the seal plane sweep into a body
    /// standing across the plane: it is pushed out the shortest way (back to this half's side of the plane, in toward the axis, or up),
    /// never through this half's own walls; a body stuck in this half's own blocks is left to Unstick.</summary>
    static void PushOut(Vessel v, Bearing br)
    {
        if (!Col(v, P.lp) || Col(v, P.lp, BodyH, false)) return;
        var (axL, inward) = Ways(v, br, P.lp);
        for (double k = .01; k <= 1.2; k += .01)
            foreach (V3 dir in new[] { axL, inward, Up })
            {
                if (dir.Len2 < .5 || Col(v, P.lp + dir * k)) continue;
                P.lp += dir * k; double into = M.Dot(P.lv, dir); if (into < 0) P.lv -= dir * into; return;
            }
    }

    /// <summary>At a bearing, for a body with its feet at lp: along the axis toward this half's side of the seal plane, and in toward the
    /// axis across it (zero on it).</summary>
    static (V3 own, V3 inward) Ways(Vessel v, Bearing br, V3 lp)
    {
        V3 axL = Loc(v, br.Axis) * (v == br.Ring ? -br.SpineSide : br.SpineSide);
        V3 d = lp + Up * (H / 2) - (v == br.Ring ? br.PointR : br.PointS); d -= axL * M.Dot(d, axL);
        return (axL, d.Len > 1e-6 ? d * (-1 / d.Len) : new V3());
    }
    /// <summary>A move to np blocked only by the other half's blocks (the lip where the two passages, turned against each other, don't
    /// line up): slid in toward the axis as well, up to 1.5 times the step, as through a funnel; or, where that is not enough, slid in
    /// along the lip by the step instead (on toward the axis until the body fits through). False: blocked otherwise.</summary>
    static bool Funnel(Vessel v, V3 np, double step)
    {
        if (Bearings.All.Count == 0 || Bearings.Of(v) is not { } br || Col(v, np, BodyH, false)) return false;
        V3 inward = Ways(v, br, np).inward; if (inward.Len2 < .5) return false;
        for (double k = .01; k <= 1.5 * step + 1e-9; k += .01)
            if (!Col(v, np + inward * k)) { P.lp = np + inward * k; return true; }
        V3 slid = P.lp + inward * step; if (Col(v, slid)) return false;
        P.lp = slid; return true;
    }

    /// <summary>Climbing speed on a ladder (m/s), up or down, whatever the felt gravity (the hands hold on).</summary>
    public const double ClimbSpeed = 2.5;
    static int ladderId = -1;
    /// <summary>Is the body (feet at lp) at a ladder: one in a cell it overlaps or within 15 cm of its sides, at its feet, middle or head?</summary>
    public static bool OnLadder(Vessel v, V3 lp) => OnLadder(v, lp, out _);
    /// <summary>OnLadder, and the way up that ladder in the vessel's frame (its top: in a ring cell, turned with the cell).</summary>
    public static bool OnLadder(Vessel v, V3 lp, out V3 along)
    {
        along = Up; if (ladderId < 0) ladderId = GameAssets.BlockReg.Id("ladder"); if (ladderId <= 0) return false;
        V3 found = Up;
        bool Is(int x, int y, int z)
        {
            if (v.Get(x, y, z) != ladderId) return false;
            var (dx, dy, dz) = BlockOrient.Dir[BlockOrient.Of(v.StateAt(x, y, z))]; V3 a = M.Nrm(v.CellDir(x, y, z, new V3(dx, dy, dz)));
            found = M.Dot(a, Up) < 0 ? -a : a; return true; // (a ladder put upside down climbs the same)
        }
        V3 u = Up, a1 = InRing ? new V3(-u.Y, u.X, 0) : Ax((UpAxis + 1) % 3), a2 = InRing ? new V3(0, 0, 1) : Ax((UpAxis + 2) % 3);
        double r = PlayerPhysics.HW + .15;
        foreach (double hh in new[] { .1, .9, 1.6 })
            foreach (var (s1, s2) in new[] { (0, 0), (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                V3 q = lp + u * hh + a1 * (s1 * r) + a2 * (s2 * r);
                if (Is((int)Math.Floor(q.X), (int)Math.Floor(q.Y), (int)Math.Floor(q.Z))) { along = found; return true; }
                if (v.Ring != null && v.RingCellAt(q, out int x, out int y, out int z, out _) && Is(x, y, z)) { along = found; return true; }
            }
        return false;
    }

    /// <summary>Back from the free camera (V) aboard: the player is put where the camera is when that is aboard and free, else back in their
    /// body where they left it.</summary>
    public static void FromCamera()
    {
        camHave = false; if (P.ride is not { } v) return;
        V3 feet = v.ToLocal(new V3(C.x, C.y, C.z)) - Up * PlayerPhysics.EYE;
        if (Near(v, v.ToWorld(feet), 0) && !ColFine(v, feet)) P.lp = feet;
        P.lv = new V3(); P.p = v.ToWorld(P.lp);
        V3 eye = P.p + v.DirToWorld(Up) * PlayerPhysics.EYE; C.x = eye.X; C.y = eye.Y; C.z = eye.Z;
    }

    /// <summary>The vessel cell the player's head is in, aboard (false: not aboard).</summary>
    public static bool HeadCell(out BlockPos p)
    {
        if (P.ride is not { } v) { p = default; return false; }
        v.CellAtLocal(P.lp + Up * (H - .3), out int x, out int y, out int z); p = v.At(x, y, z); return true;
    }
    /// <summary>HUD line aboard.</summary>
    public static string Hud()
    {
        if (P.ride is not { } v) return null;
        return $"\nABOARD {v.Name.ToUpperInvariant()}  {(Floating ? "FLOATING (W A S D / SPACE / SHIFT: PUSH, CTRL: FASTER)" : P.fly ? "FLYING IN ITS FRAME (DOUBLE SPACE: STOP)" : $"WALKING  {Felt.Len:0.00} M/S^2")}  SPEED HERE {P.lv.Len:0.0} M/S{(v.Ring is { Hull: false } ? $"  RING TIME {RingDay.Text()}" : "")}";
    }
}
