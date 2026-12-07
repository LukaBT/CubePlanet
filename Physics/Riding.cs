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
    public static Vessel V => P.ride;
    /// <summary>The local axis (0 x, 1 y, 2 z) and its sign the player's head points along: away from the felt gravity (the vessel's up
    /// while floating).</summary>
    public static int UpAxis = 1, UpSign = 1;
    public static bool Floating, Ground;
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
        u = default; if (v.Ring is not { } r) return false;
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
    public static void Board(Vessel v, V3 vel)
    {
        P.ride = v; P.space = false; P.rail = null; P.fly = false; P.vh = new V3(); P.vu = 0; P.vel = new V3();
        P.lp = v.ToLocal(P.p); P.lv = Loc(v, vel - Vessels.PointVel(v, P.p));
        UpAxis = 1; UpSign = 1; have0 = false; Felt = new V3(); Floating = true; Ground = false;
        InRing = RingUp(v, P.lp, out ringUpL);
        V3 g = VesselPhysics.GravityAt(P.p); if (v.Asleep && g.Len2 > 0) Orient(Loc(v, g)); // landed: stand the way the ground pulls
        Unstick(v);
    }
    /// <summary>Out of the vessel's frame: free flight at the current velocity (walking when slow or landed).</summary>
    public static void Unboard()
    {
        if (P.ride is not { } v) return;
        V3 vel = WorldVel(); P.ride = null; P.lv = new V3(); have0 = false;
        PlayerPhysics.StartSpace(vel); // a vessel docked into another: free flight boards that one next frame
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
            V3 feet = mid - Up * (H / 2); if (Col(v, feet)) { (UpAxis, UpSign) = (ua, us); UI.Note("No room to turn that way here", 2); return; }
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
        var (ua, us) = (UpAxis, UpSign); (UpAxis, UpSign) = (a, s); if (Col(v, P.lp)) (UpAxis, UpSign) = (ua, us);
    }
    static readonly string[] Names = { "east", "west", "top", "bottom", "south", "north" }; // the floor's face: down along +x, -x, +y, -y, +z, -z

    /// <summary>The player's box (feet at local point f, H tall along the up axis, HW half wide) overlaps a vessel block (or the ground,
    /// when the vessel is low).</summary>
    public static bool Col(Vessel v, V3 f) => Col(v, f, Collision.PH);
    /// <summary>Heights up the body every 5 cm (Collision.PH's scale: 1.75 is the top), finer than the thinnest panel (a plate, 1/16 m).</summary>
    static readonly double[] FineH = Enumerable.Range(0, 37).Select(k => Math.Max(.001, Math.Min(1.75, k * .05 * 1.75 / H))).ToArray();
    /// <summary>Col with the body tested every 5 cm up its height. Col's four heights are 0.6 m apart: a moving body can't pass a plate
    /// between them (it moves in steps under the plate's thickness, <see cref="MaxStep"/>), but one put somewhere (boarding, the free
    /// camera's return) can stand with a plate through it.</summary>
    public static bool ColFine(Vessel v, V3 f) => Col(v, f, FineH);
    /// <summary>Longest move (m) checked at once aboard: under the thinnest panel (1/16 m), so no part of the body steps through one.</summary>
    public const double MaxStep = .05;
    /// <summary>In a ring, how far (m) a step along its floor may lift the body to go on over it: the floor curves up ahead and rises at
    /// each cell's edge (a few mm in a 40 m ring); under a plate's thickness, so a plate on the floor still stops the feet.</summary>
    public const double RingRise = .03;
    /// <summary>A body overlapping the vessel's blocks (put aboard inside a floor plate, say) moves out the shortest way up (where the eyes
    /// are) within 2.5 m, else down; false: no free place that near.</summary>
    public static bool Unstick(Vessel v)
    {
        if (P.ride != v || !ColFine(v, P.lp)) return true;
        foreach (int s in new[] { 1, -1 })
            for (double d = .05; d <= 2.5; d += .05)
                if (!ColFine(v, P.lp + Up * (s * d))) { P.lp += Up * (s * d); P.p = v.ToWorld(P.lp); P.lv = new V3(); return true; }
        return false;
    }
    static bool Col(Vessel v, V3 f, double[] heights)
    {
        V3 u = Up, a1 = InRing ? new V3(-u.Y, u.X, 0) : Ax((UpAxis + 1) % 3), a2 = InRing ? new V3(0, 0, 1) : Ax((UpAxis + 2) % 3); double hw = PlayerPhysics.HW; // in a ring: along it and along its axis
        bool ground = v.BoundsCentre.Len - R < v.BoundsRadius + HMAX + 8;
        // at a ring station's bearing the other half's blocks count too (near its seal plane)
        var br = Bearings.All.Count > 0 ? Bearings.Of(v) : null; Vessel other = br?.Other(v); bool nearPlane = false;
        if (br != null) { var (s0, rho0) = br.Where(v, f); nearPlane = Math.Abs(s0) < H + 1 && rho0 < Bearing.Seal + 1; }
        foreach (var o in Collision.HOF)
            foreach (double h in heights)
            {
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
        if (P.fly && !v.Asleep) P.fly = false; // no flying in free fall (PlayerPhysics.ToggleFly): you float with the vessel
        if (!Vessels.All.Contains(v) || P.on && P.fly) { Unboard(); return; }
        V3 com = v.ToWorld(v.CoM);
        // the vessel's own acceleration apart from gravity: its velocity change less the gravity it fell in (trapezoid); landed it holds
        // the player up against gravity
        V3 aNg = v.Asleep ? -VesselPhysics.GravityAt(com) : have0 ? (v.Vel - vel0) / dt - (VesselPhysics.GravityAt(com0) + VesselPhysics.GravityAt(com)) * .5 : new V3();
        if (!v.Asleep && aNg.Len < .05) aNg = new V3();
        if (have0)
        {   // the view turns with the vessel
            V3 Turn(V3 w) { V3 l = new(M.Dot(w, ex0), M.Dot(w, ey0), M.Dot(w, ez0)); return v.DirToWorld(l); }
            C.f = M.Nrm(Turn(C.f)); C.u = M.Nrm(Turn(C.u));
        }
        ex0 = v.Ex; ey0 = v.Ey; ez0 = v.Ez; vel0 = v.Vel; com0 = com; have0 = true;
        // in a ring: up toward its axis where the player is now (switching to it only where the body fits that way round)
        if (RingUp(v, P.lp, out var ru)) { bool was = InRing; InRing = true; var keep = ringUpL; ringUpL = ru; if (!was && Col(v, P.lp)) { InRing = false; ringUpL = keep; } }
        else InRing = false;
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
        if (!Floating && !InRing) { var (ua, us) = (UpAxis, UpSign); Orient(Felt); if ((ua, us) != (UpAxis, UpSign) && Col(v, P.lp)) (UpAxis, UpSign) = (ua, us); }

        V3 u = Up, lf = Loc(v, C.f), lr = Loc(v, C.rt), lu = Loc(v, C.up); V3 lv = P.lv;
        int n = Math.Max(1, (int)Math.Ceiling(dt / .017)); double h = dt / n;
        bool spin = !v.Asleep && (v.AngVel.Len2 > 1e-18 || v.AngAcc.Len2 > 1e-18);
        for (int s = 0; s < n; s++)
        {
            V3 fs = spin ? felt0 + SpinAt(P.lp, lv) : Felt; FeltMove = fs;
            if (Floating)
            {
                V3 dir = lf * fw + lr * sd + lu * ((jump ? 1 : 0) - (sneak ? 1 : 0)); if (dir.Len > 1) dir = M.Nrm(dir);
                if (dir.Len2 > 0) lv += (dir * FloatSpeed * (ctrl ? 2 : 1) - lv) * (1 - Math.Exp(-FloatResponse * h));
                else lv *= Math.Exp(-FloatDrag * h);
                lv += fs * h;
            }
            else
            {
                double gm = -M.Dot(fs, u); V3 side = fs + u * gm; // pressed toward the floor by gm; a little sideways (thrust, Coriolis)
                if (Ground) side = Grip(side, gm); // standing: the floor's grip holds against a sideways pull (a flat floor off a spin's axis)
                V3 f2 = lf - u * M.Dot(lf, u); if (f2.Len < .05) { f2 = lu - u * M.Dot(lu, u); if (M.Dot(lf, u) > 0) f2 = -f2; }
                f2 = M.Nrm(f2); V3 r2 = M.Nrm(M.Cross(f2, u));
                V3 w = f2 * fw + r2 * sd; if (w.Len > 1) w = M.Nrm(w);
                double sp = sneak ? 1.8 : (ctrl || PlayerPhysics.sprint) && fw > 0 ? 5.8 : 4.3;
                double vu = M.Dot(lv, u); V3 vh = lv - u * vu;
                vh += (w * sp - vh) * (1 - Math.Exp(-(Ground ? 14 : 2.5) * h)) + side * h;
                vu = Math.Max(-55, vu - PlayerPhysics.Gravity * gm / PlayerPhysics.RealG * h); if (jump && Ground) vu = PlayerPhysics.JumpSpeed;
                lv = vh + u * vu;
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
                        if (!Col(v, np)) { P.lp = np; continue; }
                        if (wi > 0) { bool over = false; for (double lift = .002; lift <= RingRise + 1e-9; lift += .002) if (!Col(v, np + u * lift)) { P.lp = np + u * lift; over = true; break; } if (over) continue; }
                        double lo = 0, hi = 1; for (int j = 0; j < 7; j++) { double mid = (lo + hi) / 2; if (Col(v, P.lp + ax * (d * mid))) hi = mid; else lo = mid; }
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
                    if (!Col(v, np)) { P.lp = np; continue; }
                    double lo = 0, hi = 1; for (int j = 0; j < 7; j++) { double mid = (lo + hi) / 2; if (Col(v, P.lp + Ax(a) * (d * mid))) hi = mid; else lo = mid; }
                    P.lp += Ax(a) * (d * lo); lv = With(lv, a, 0); break;
                }
            }
            Ground = !Floating && Col(v, P.lp - u * .04);
        }
        P.lv = lv;
        // through a ring station's bearing: past its seal plane near the axis the player rides the other half (its floor kept)
        if (Bearings.All.Count > 0 && Bearings.Of(v) is { } br)
        {
            var (s, rho) = br.Where(v, P.lp + u * (H / 2)); bool onSpineSide = s > 0;
            if (rho < Bearing.Seal && onSpineSide == (v == br.Ring))
            {
                var o = br.Other(v); V3 upW = v.DirToWorld(u), vel = WorldVel(); P.p = v.ToWorld(P.lp);
                Board(o, vel); if (!InRing) { Orient(-Loc(o, upW)); } v = o; u = Up;
            }
        }
        P.p = v.ToWorld(P.lp); V3 uw = v.DirToWorld(u); P.gv = uw; P.vh = new V3(); P.vu = 0;
        V3 eye = P.p + uw * PlayerPhysics.EYE; C.x = eye.X; C.y = eye.Y; C.z = eye.Z;
        camL = v.ToLocal(eye); camW = eye; camHave = true; // a switch to the free camera next frame starts here (the vessel moves first)
        if (!Near(v, P.p, Reach)) Unboard();
        else if (v.Asleep && v.BoundsCentre.Len - R < v.BoundsRadius + HMAX + 8 && !Near(v, P.p, .5)) Unboard(); // stepped off a landed vessel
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

    /// <summary>What is around the player's head aboard: a sealed room of the vessel (its cabin) or the outside.</summary>
    public static Atmosphere.Air Air()
    {
        if (P.ride is not { } v) return Atmosphere.Outside(P.p.Len);
        v.CellAtLocal(P.lp + Up * (H - .3), out int x, out int y, out int z);
        return Atmosphere.At(v.At(x, y, z));
    }
    /// <summary>HUD line aboard.</summary>
    public static string Hud()
    {
        if (P.ride is not { } v) return null;
        return $"\nABOARD {v.Name.ToUpperInvariant()}  {(Floating ? "FLOATING (W A S D / SPACE / SHIFT: PUSH, CTRL: FASTER)" : $"WALKING  {Felt.Len:0.00} M/S^2")}  SPEED HERE {P.lv.Len:0.0} M/S  {Air().Text}";
    }
}
