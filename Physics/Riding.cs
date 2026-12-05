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
    /// <summary>Gravity felt in the vessel (local, m/s^2).</summary>
    public static V3 Felt;
    static V3 ex0, ey0, ez0, vel0, com0; static bool have0;
    /// <summary>Free camera aboard (V): the camera's place in the vessel's grid and in the world after the last frame (it moves with the
    /// vessel, the free-camera keys move it from there).</summary>
    static V3 camL, camW; static bool camHave;
    public static void ForgetCam() => camHave = false;

    static V3 Ax(int a) => a == 0 ? new V3(1, 0, 0) : a == 1 ? new V3(0, 1, 0) : new V3(0, 0, 1);
    static V3 With(V3 v, int a, double x) => a == 0 ? new V3(x, v.Y, v.Z) : a == 1 ? new V3(v.X, x, v.Z) : new V3(v.X, v.Y, x);
    static V3 Loc(Vessel v, V3 w) => new(M.Dot(w, v.Ex), M.Dot(w, v.Ey), M.Dot(w, v.Ez));
    static V3 Up => Ax(UpAxis) * UpSign;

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
        V3 g = VesselPhysics.GravityAt(P.p); if (v.Asleep && g.Len2 > 0) Orient(Loc(v, g)); // landed: stand the way the ground pulls
    }
    /// <summary>Out of the vessel's frame: free flight at the current velocity (walking when slow or landed).</summary>
    public static void Unboard()
    {
        if (P.ride is not { } v) return;
        V3 vel = WorldVel(); P.ride = null; P.lv = new V3(); have0 = false;
        PlayerPhysics.StartSpace(vel); // a vessel docked into another: free flight boards that one next frame
    }

    static void Orient(V3 gl)
    {
        int a = Math.Abs(gl.X) >= Math.Abs(gl.Y) && Math.Abs(gl.X) >= Math.Abs(gl.Z) ? 0 : Math.Abs(gl.Y) >= Math.Abs(gl.Z) ? 1 : 2;
        UpAxis = a; UpSign = gl[a] > 0 ? -1 : 1;
    }

    /// <summary>Floating, the body's up is the vessel axis nearest the view's up (the view turns freely, Camera.Weightless): turn the view
    /// past about 40 degrees toward another of the six and that way becomes up, so any face can be the floor. The body turns about its
    /// middle, and only where it fits.</summary>
    static void FollowView(Vessel v)
    {
        V3 cu = Loc(v, C.u); int a = Math.Abs(cu.X) >= Math.Abs(cu.Y) && Math.Abs(cu.X) >= Math.Abs(cu.Z) ? 0 : Math.Abs(cu.Y) >= Math.Abs(cu.Z) ? 1 : 2, s = cu[a] > 0 ? 1 : -1;
        if ((a, s) == (UpAxis, UpSign) || Math.Abs(cu[a]) < .77) return;
        V3 mid = P.lp + Up * (H / 2); var (ua, us) = (UpAxis, UpSign); (UpAxis, UpSign) = (a, s);
        V3 feet = mid - Up * (H / 2); if (Col(v, feet)) { (UpAxis, UpSign) = (ua, us); return; }
        P.lp = feet;
    }

    /// <summary>The player's box (feet at local point f, H tall along the up axis, HW half wide) overlaps a vessel block (or the ground,
    /// when the vessel is low).</summary>
    public static bool Col(Vessel v, V3 f)
    {
        V3 u = Up, a1 = Ax((UpAxis + 1) % 3), a2 = Ax((UpAxis + 2) % 3); double hw = PlayerPhysics.HW;
        bool ground = v.BoundsCentre.Len - R < v.BoundsRadius + HMAX + 8;
        foreach (var o in Collision.HOF)
            foreach (double h in Collision.PH)
            {
                V3 q = f + a1 * (o[0] * hw) + a2 * (o[1] * hw) + u * (h * H / 1.75);
                int x = (int)Math.Floor(q.X), y = (int)Math.Floor(q.Y), z = (int)Math.Floor(q.Z), id = v.Get(x, y, z);
                if (id != 0 && Collides(id, VARG[id] ? v.StateAt(x, y, z) : 0, q.X - x, q.Y - y, q.Z - z)) return true;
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
        if (!P.on)
        {   // free camera: the body stays where it is aboard; the camera is carried along with the vessel and the keys move it from there
            P.p = v.ToWorld(P.lp); P.gv = v.DirToWorld(Up); P.lv = new V3();
            V3 cam = new(C.x, C.y, C.z); if (camHave) cam = v.ToWorld(camL) + (cam - camW);
            C.x = cam.X; C.y = cam.Y; C.z = cam.Z; camL = v.ToLocal(cam); camW = cam; camHave = true;
            return;
        }
        V3 wp = v.ToWorld(P.lp); Felt = Loc(v, VesselPhysics.GravityAt(wp) - VesselPhysics.GravityAt(com) - aNg);
        if (v.Asleep) Felt = Loc(v, VesselPhysics.GravityAt(wp));
        Floating = Felt.Len < Weightless;
        if (!Floating) { var (ua, us) = (UpAxis, UpSign); Orient(Felt); if ((ua, us) != (UpAxis, UpSign) && Col(v, P.lp)) (UpAxis, UpSign) = (ua, us); }
        else FollowView(v);

        V3 u = Up, lf = Loc(v, C.f), lr = Loc(v, C.rt), lu = Loc(v, C.up); V3 lv = P.lv;
        int n = Math.Max(1, (int)Math.Ceiling(dt / .017)); double h = dt / n;
        for (int s = 0; s < n; s++)
        {
            if (Floating)
            {
                V3 dir = lf * fw + lr * sd + lu * ((jump ? 1 : 0) - (sneak ? 1 : 0)); if (dir.Len > 1) dir = M.Nrm(dir);
                if (dir.Len2 > 0) lv += (dir * FloatSpeed * (ctrl ? 2 : 1) - lv) * (1 - Math.Exp(-FloatResponse * h));
                else lv *= Math.Exp(-FloatDrag * h);
                lv += Felt * h;
            }
            else
            {
                double gm = -M.Dot(Felt, u); V3 side = Felt + u * gm; // pressed toward the floor by gm; a little sideways
                V3 f2 = lf - u * M.Dot(lf, u); if (f2.Len < .05) { f2 = lu - u * M.Dot(lu, u); if (M.Dot(lf, u) > 0) f2 = -f2; }
                f2 = M.Nrm(f2); V3 r2 = M.Nrm(M.Cross(f2, u));
                V3 w = f2 * fw + r2 * sd; if (w.Len > 1) w = M.Nrm(w);
                double sp = sneak ? 1.8 : (ctrl || PlayerPhysics.sprint) && fw > 0 ? 5.8 : 4.3;
                double vu = M.Dot(lv, u); V3 vh = lv - u * vu;
                vh += (w * sp - vh) * (1 - Math.Exp(-(Ground ? 14 : 2.5) * h)) + side * h;
                vu = Math.Max(-55, vu - PlayerPhysics.Gravity * gm / PlayerPhysics.RealG * h); if (jump && Ground) vu = PlayerPhysics.JumpSpeed;
                lv = vh + u * vu;
            }
            // move one local axis at a time: a blocked axis only stops its own part (sliding along walls)
            for (int a = 0; a < 3; a++)
            {
                double d = lv[a] * h; if (Math.Abs(d) < 1e-12) continue;
                V3 np = P.lp + Ax(a) * d;
                if (!Col(v, np)) { P.lp = np; continue; }
                double lo = 0, hi = 1; for (int j = 0; j < 7; j++) { double mid = (lo + hi) / 2; if (Col(v, P.lp + Ax(a) * (d * mid))) hi = mid; else lo = mid; }
                P.lp += Ax(a) * (d * lo); lv = With(lv, a, 0);
            }
            Ground = !Floating && Col(v, P.lp - u * .04);
        }
        P.lv = lv;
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
        if (Near(v, v.ToWorld(feet), 0) && !Col(v, feet)) P.lp = feet;
        P.lv = new V3(); P.p = v.ToWorld(P.lp);
        V3 eye = P.p + v.DirToWorld(Up) * PlayerPhysics.EYE; C.x = eye.X; C.y = eye.Y; C.z = eye.Z;
    }

    /// <summary>What is around the player's head aboard: a sealed room of the vessel (its cabin) or the outside.</summary>
    public static Atmosphere.Air Air()
    {
        if (P.ride is not { } v) return Atmosphere.Outside(P.p.Len);
        V3 head = P.lp + Up * (H - .3);
        return Atmosphere.At(v.At((int)Math.Floor(head.X), (int)Math.Floor(head.Y), (int)Math.Floor(head.Z)));
    }
    /// <summary>HUD line aboard.</summary>
    public static string Hud()
    {
        if (P.ride is not { } v) return null;
        return $"\nABOARD {v.Name.ToUpperInvariant()}  {(Floating ? "FLOATING (W A S D / SPACE / SHIFT: PUSH, CTRL: FASTER)" : $"WALKING  {Felt.Len:0.00} M/S^2")}  SPEED HERE {P.lv.Len:0.0} M/S  {Air().Text}";
    }
}
