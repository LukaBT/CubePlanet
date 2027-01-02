namespace CubePlanet;

/// <summary>Player movement: radial gravity, walking, swimming, flying, core movement.</summary>
public static class PlayerPhysics
{
    public static Plr P = new();
    public static bool sprint;

    // ---------- player physics (radial gravity, voxel collision) ----------
    public const double EYE = 1.62, GRAV = 30, JUMP = 9, HW = .24;
    /// <summary>Realistic gravity (setting): 9.81 m/s^2 at the surface; the jump is set to still reach 1.25 blocks (4.95 m/s take-off), so it
    /// lasts ~1 s instead of the game's 0.6 s. Both scale with the planet's gravity factor like the game's values.</summary>
    public const double RealG = PlanetBody.G0, RealJump = 4.95;
    public static double Gravity => Settings.SET.realgrav > .5 ? RealG : GRAV;
    public static double JumpSpeed => Settings.SET.realgrav > .5 ? RealJump : JUMP;
    /// <summary>Highest ledge the player walks up without jumping (stairs, slabs), like Minecraft's step height.</summary>
    public const double STEP = .6;
    /// <summary>How far the camera still trails a step-up (glides to 0).</summary>
    public static double stepLag;

    // Gravity always points at the planet centre. Its strength follows the shell theorem for a uniform planet: inverse-square above the surface (R/r)^2, linear in depth below it (r/R)
    public static double GravK(double r) => (r >= R ? (R / r) * (R / r) : r / R) * (PlanetBody.Surface / PlanetBody.G0);
    /// <summary>On a body with less gravity than this (m/s^2) and no air to speak of a step carries off into space: the suit's jets hold the walker
    /// down (as if it were <see cref="SuitHold"/>), and a jump is let go of into free flight (SpaceTick), on a trajectory round the moon or away from it.</summary>
    public const double WeakG = 1, SuitHold = 3;
    public static bool Weak(V3 p) => PlanetBody.Surface < WeakG && VesselPhysics.DensityAt(p) < SpaceAir;
    /// <summary>The fastest a body falls (m/s): 55 in air as at the sea, more in thin air, with none as fast as it gets.</summary>
    static double Fastest(V3 p) { double d = VesselPhysics.DensityAt(p); return d > .6 ? 55 : d < 1e-4 ? 5000 : 55 * Math.Sqrt(Atmosphere.StdDensity / d); }
    internal static void UpdMode(V3 p)
    {
        double r = p.Len;
        if (P.core) { if (r > CORE + 1) P.core = false; } else if (r < CORE - 1) P.core = true;
        if (P.core)
        {
            V3 g = UpVec(p); double x = Math.Abs(g.X), y = Math.Abs(g.Y), z = Math.Abs(g.Z); int k = x <= y && x <= z ? 0 : y <= z ? 1 : 2;
            if (Math.Abs(g[P.rf]) > Math.Abs(g[k]) + .15) P.rf = k;
        }
    }
    internal static V3 UpVec(V3 p) { double r = p.Len; if (r < 3) return P.gv; return new V3(p.X / r, p.Y / r, p.Z / r); }

    public static void SyncCam()
    {
        // stepLag: the camera lags behind a step-up and glides after it, so walking up stairs looks smooth (the body moved up at once)
        double m = Math.Max(P.p.Len, 12), k = (EYE - stepLag) / m; C.x = P.p.X + P.p.X * k; C.y = P.p.Y + P.p.Y * k; C.z = P.p.Z + P.p.Z * k;
    }
    public static void ToPlayer()
    {
        V3 g = M.Nrm(new V3(C.x, C.y, C.z)); P.p = new V3(C.x, C.y, C.z) - g * EYE; UpdMode(P.p); P.vh = new V3(); P.vu = 0; P.gnd = false;
        for (int i = 0; i < 400 && Pcol(P.p, HW); i++) { V3 q = M.Nrm(P.p); P.p = P.p + q * .5; }
        SyncCam();
    }
    /// <summary>In free fall with a moving vessel or on an orbit (floating aboard a vessel, or flying freely in space)? Flying (F, double
    /// Space) is off there: the player already floats. Aboard a vessel that is not floating (a ship, a train, a plane: anything the
    /// planet's gravity presses them onto) they fly in its frame (Riding.Tick), carried along as it moves.</summary>
    public static bool FreeFall => P.space || P.ride is { Asleep: false } && Riding.Floating;
    /// <summary>F / double Space: flying on or off (not in free fall: a note instead).</summary>
    public static void ToggleFly()
    {
        if (!P.on || GameMode.Not("No flying by yourself in survival: build something that flies")) return;
        if (P.space && PlanetBody.Surface < WeakG && P.p.Len < R + HMAX * 2 + 2000) { EndSpace(false); P.fly = true; return; } // (after a jump off a small moon)
        if (FreeFall && !P.fly) { UI.Note("No flying here: you float along" + (P.ride != null ? " with " + P.ride.Name : "") + " (W A S D / Space / Shift push you)", 3); return; }
        P.fly = !P.fly; P.vu = 0;
    }
    /// <summary>Player or free camera (<see cref="GameMode"/>). Aboard a vessel or flying freely in space the body stays in that frame while the camera is free
    /// (it does not stop dead in space); back as the player, aboard: at the camera if that place is aboard and free, else back in the body;
    /// in free flight: at the camera with the body's velocity; elsewhere at the camera, as always.</summary>
    public static void SetMode(bool on)
    {
        if (!on && P.ready && GameMode.Not("The free camera is a game mode of its own: Esc, GAME MODE")) return; P.on = on; if (!P.on || !P.ready) return;
        if (P.ride != null) Riding.FromCamera();
        else if (P.space) { P.p = new V3(C.x, C.y, C.z) - C.u * EYE; }
        else ToPlayer();
    }

    // inside the Cartesian core walls are world-axis aligned but gravity is radial: move one world axis at a time (a blocked axis only cancels its own part -> sliding).
    internal static void CoreMove(double dt, V3 g, V3 vh, bool moving)
    {
        for (int i = 0; i < 10 && Pcol(P.p, HW); i++) P.p = P.p + g * .05;
        V3 Vv = vh + g * P.vu; double[] va = { Vv.X, Vv.Y, Vv.Z };
        for (int a = 0; a < 3; a++) { double dd = va[a] * dt; if (dd != 0 && !Mv(AXV[a], dd, false)) va[a] = 0; }
        Vv = new V3(va[0], va[1], va[2]);
        g = UpVec(P.p); P.gv = g; double vu = M.Dot(Vv, g); V3 h = Vv - g * vu;
        P.gnd = vu <= .5 && Pcol(P.p - g * .04, HW);
        P.vu = P.gnd && vu < 0 ? 0 : vu;
        if (P.gnd && !moving && h.Len < .6) h = new V3();
        P.vh = h;
    }
    internal static void PStep(double dt, double fw, double sd, bool jump, bool sneak, bool ctrl)
    {
        UpdMode(P.p); V3 g = UpVec(P.p); P.gv = g; double gs = GravK(P.p.Len);
        V3 Pj(V3 v) => v - g * M.Dot(v, g);
        V3 lf = Pj(C.f);
        if (lf.Len < .05) { lf = Pj(C.up); if (M.Dot(C.f, g) > 0) lf = -lf; }
        lf = M.Nrm(lf); V3 lr = M.Nrm(M.Cross(lf, g));
        V3 w = lf * fw + lr * sd; double wl = w.Len; if (wl > 1) w = w / wl;
        double sp = P.fly ? FLYS * (ctrl ? 3 : 1) : sneak ? 1.8 : (ctrl || sprint) && fw > 0 ? 5.8 : 4.3;
        if (P.wet && !P.fly) sp *= .55;
        double k = P.fly ? 8 : P.gnd ? 14 : P.wet ? 4 : 2.5, a = 1 - Math.Exp(-k * dt); V3 vh = Pj(P.vh);
        V3 reach = default; bool held = !P.fly && Ladders.At(P.p, g, out reach, !P.gnd && P.vu > 0) && Ladders.Holds(P.gnd, w, reach, jump, sneak);
        if (held) vh += (w * (sp * .5) - vh) * (1 - Math.Exp(-14 * dt)); // (on a ladder the hands hold: no gliding off, a step to the side is a slow one)
        else if (!P.fly && !P.gnd && !P.wet && vh.Len > sp + .5)
        {   // in the air faster than walking (off a moving vessel, a fall's sideways speed): it keeps its speed, slowed by the air's drag (a body
            // falls at most 55 m/s: g / 55^2 times v^2, as thin as the air), the keys steering it a little
            double kd = RealG / (55 * 55) * VesselPhysics.DensityAt(P.p) / Atmosphere.StdDensity, hs = vh.Len;
            vh -= vh * Math.Min(1, kd * hs * dt); vh += w * (AirSteer * dt);
        }
        else vh = vh + (w * sp - vh) * a;
        if (P.fly) P.vu += (((jump ? 1 : 0) - (sneak ? 1 : 0)) * FLYS * (ctrl ? 2 : 1) - P.vu) * (1 - Math.Exp(-8 * dt));
        else if (held) P.vu = jump || M.Dot(w, reach) > Ladders.Push ? Riding.ClimbSpeed : sneak ? -Riding.ClimbSpeed : 0;
        else if (P.wet)
        {
            P.vu -= 7 * gs * dt; if (jump) P.vu += 24 * dt; P.vu *= Math.Exp(-2.2 * dt); P.vu = Math.Max(-5, Math.Min(5, P.vu));
            if (jump && !P.head) P.vu = Math.Max(P.vu, 6.5);
        }
        else if (Weak(P.p))
        {
            if (jump && P.gnd) { StartSpace(vh + g * RealJump); if (P.space) return; }
            P.vu -= Math.Max(RealG * gs, SuitHold) * dt;
        }
        else { P.vu = Math.Max(-Fastest(P.p), P.vu - Gravity * gs * dt); if (jump && P.gnd) P.vu = JumpSpeed; }
        if (!P.fly && !P.wet && !held && Geysers.Any && Geysers.Push(P.p + g * .9, vh + g * P.vu, .7, .3, out _) is { Len2: > 0 } jet)
        {   // in a geyser's jet: thrown up with it, where there is no air into free flight
            V3 dv = jet * (dt / Geysers.Body); double up = M.Dot(dv, g); vh += dv - g * up; P.vu += up; if (P.vu > 2.5 && VesselPhysics.DensityAt(P.p) < SpaceAir) { StartSpace(vh + g * P.vu); if (P.space) return; }
        }
        // climbing out of water like Minecraft: feet still in water, pushing against a wall (the bank) and jump held -> rise at climbing speed,
        // which lifts the feet over a 1 block high edge (the chest leaves the water earlier, so the swim lift alone stops too low)
        if (!P.fly && jump && feetWet && pushBlocked) P.vu = Math.Max(P.vu, 6);
        if (P.core) CoreMove(dt, g, vh, Math.Abs(fw) + Math.Abs(sd) > .01);
        else
        {
            var (tu, tv) = GridAx(P.p, g); Depenetrate(g, tu, tv); double uv = M.Dot(tu, tv), c = 1 - uv * uv, bu = M.Dot(vh, tu), bv = M.Dot(vh, tv), ca = (bu - uv * bv) / c, cb = (bv - uv * bu) / c;
            // velocity split along the block grid: a blocked axis only cancels its own part, so walking diagonally into a wall slides along it
            bool bu2 = !StepMv(tu, ca * dt, g), bv2 = !StepMv(tv, cb * dt, g);
            if (bu2) vh = vh - tu * ca;
            if (bv2) vh = vh - tv * cb;
            pushBlocked = (bu2 && Math.Abs(ca) > .01) || (bv2 && Math.Abs(cb) > .01); // walking / swimming into a wall
            P.vh = vh; g = UpVec(P.p); P.gnd = false;
            if (!Mv(g, P.vu * dt, true)) { if (P.vu < 0) P.gnd = true; P.vu = 0; }
        }
        g = UpVec(P.p); P.gv = g;
        // (in a dry cell of a vessel afloat, a hull's inside, the sea it sits in is not there: Buoyancy)
        V3 chest = P.p + g * .9, eye = P.p + g * EYE;
        P.wet = Wet(GetAt(chest.X, chest.Y, chest.Z)) && !Buoyancy.DryAt(chest) || GasRooms.PoolAt(chest) > 0;
        P.head = Wet(GetAt(eye.X, eye.Y, eye.Z)) && !Buoyancy.DryAt(eye) || GasRooms.PoolAt(eye) > 0;
        V3 feet = P.p + g * .1; feetWet = Wet(GetAt(feet.X, feet.Y, feet.Z)) && !Buoyancy.DryAt(feet) || GasRooms.PoolAt(feet) > 0;
    }
    static bool feetWet, pushBlocked;
    /// <summary>
    /// Horizontal move that walks up low ledges: when blocked while standing on the ground (not flying / swimming), try the same move lifted
    /// by STEP; if that gets further, settle down onto the ledge. Full blocks (1 high) still stop the player.
    /// </summary>
    static bool StepMv(V3 ax, double dist, V3 g)
    {
        V3 start = P.p;
        if (Mv(ax, dist, false)) return true;
        if (!P.gnd || P.fly || P.wet || dist == 0) return false;
        V3 blocked = P.p;
        P.p = start;
        if (Pcol(P.p + g * STEP, HW)) { P.p = blocked; return false; } // no head room to step up
        P.p = P.p + g * STEP;
        bool free = Mv(ax, dist, false);
        if (M.Dot(P.p - blocked, ax) * Math.Sign(dist) < .01) { P.p = blocked; return false; } // the ledge is too high: no progress
        Mv(g, -STEP, true); // settle onto the step
        stepLag = Math.Min(stepLag + Math.Max(0, M.Dot(P.p - start, g)), 1.2); // the camera follows smoothly (SyncCam)
        return free;
    }
    public static void PlayerUpdate(double dt, double fw, double sd, bool jump, bool sneak, bool ctrl)
    {
        int ride = Elevator.Update(dt, jump, sneak); if ((ride & 1) != 0) jump = false; if ((ride & 2) != 0) sneak = false; // elevator cars move (carrying the player); jump / sneak in one = ride
        int n = Math.Max(1, (int)Math.Ceiling(dt / .017)); double h = dt / n;
        for (int i = 0; i < n && !P.space; i++) PStep(h, fw, sd, jump, sneak, ctrl);
        if (P.space) { stepLag = 0; SyncCam(); return; } // (jumped off a small moon)
        Conveyor.CarryPlayer(dt); // standing on a conveyor belt carries the player
        stepLag *= Math.Exp(-dt * 14); if (stepLag < 1e-3) stepLag = 0;
        // standing on a vessel's blocks (in at its hatch, up its ladder): aboard it (Riding), whose collisions know its thin plates
        // and floors; the planet's walking tests a body against them only 0.6 m apart up it. On the ground in its bounds: not (Riding
        // leaves it there too)
        // the same on one that moves (a boat afloat, a train, a plane on its runway): aboard, it carries the player (walking on it as on the
        // ground, it slid away under them)
        if (!P.fly && P.on)
            foreach (var q in Vessels.All)
                if (q.Count > 0 && Riding.Near(q, P.p, 0) && Riding.StandsOn(q, P.p, UpVec(P.p))) { V3 g = UpVec(P.p); SyncCam(); Riding.Board(q, P.vh + g * P.vu); return; }
        SyncCam();
    }
    // ---------- free flight (out of a flying vessel) ----------
    /// <summary>Suit push (m/s^2) with W A S D / Space / Shift in free flight, along the view; drag area (m^2, drag coefficient included).</summary>
    public const double SuitAccel = 1.5, SpaceCdA = .8;
    /// <summary>How hard the keys steer a body flying through the air faster than walking (m/s^2).</summary>
    public const double AirSteer = 2;
    /// <summary>Air thinner than this (kg/m^3: about 30 km up), or on an orbit: out of a vessel the player flies freely on their own
    /// trajectory (SpaceTick); in the air under it they walk, jump and fall as anywhere on the planet, keeping their velocity.</summary>
    public const double SpaceAir = .02;
    /// <summary>Out of a vessel moving at vel: high up (out of the air, or on an orbit) and faster than 2 m/s they fly freely with that
    /// velocity; in the air near the planet they fall and swim as usual, carried on at the vessel's velocity (jumping off a train or out of a
    /// plane, they go on at its speed, slowed by the air).</summary>
    public static void StartSpace(V3 vel)
    {
        P.vel = vel; P.rail = null;
        if (vel.Len > 2 && !P.fly && (VesselPhysics.OnRails(P.p, 2) || VesselPhysics.DensityAt(P.p) < SpaceAir)) { P.space = true; P.vh = new V3(); P.vu = 0; P.gnd = false; }
        else EndSpace(true);
    }
    /// <summary>Back to walking: keep the velocity (as the falling and sideways speed walking knows) or stop dead (hit the ground).</summary>
    public static void EndSpace(bool keep)
    {
        P.space = false; V3 g = UpVec(P.p);
        if (!keep) { P.vh = new V3(); P.vu = 0; P.vel = new V3(); return; }
        P.vu = Math.Clamp(M.Dot(P.vel, g), -55, 55); P.vh = P.vel - g * M.Dot(P.vel, g); P.vel = new V3(); P.gnd = false; // (on the ground or not: the next step finds out; the flag from before boarding was stale)
    }
    /// <summary>
    /// Free flight, after the vessels moved (Game): the player falls on their own trajectory, with the vessels' gravity, air and steps
    /// (VesselPhysics.GravityAt, Step, semi-implicit Euler), so leaving a ship in orbit puts the player in the same orbit beside it. The
    /// path is swept against the planet (hitting it stops the player, who walks again); bumping into a vessel takes on its velocity there
    /// (standing on it: it carries the player along; landed: walking again); close to a moving vessel and slow against it, the player
    /// boards it (Riding). Flying (double Space) ends free flight.
    /// </summary>
    public static void SpaceTick(double dt, double fw, double sd, bool jump, bool sneak)
    {
        if (!P.space || dt <= 0) return;
        if (P.on) { SpaceStep(dt, fw, sd, jump, sneak); return; }
        // free camera (V): the body coasts on its trajectory and the camera keeps its place beside it (both fly at orbital speed)
        V3 b0 = P.p, cam = new(C.x, C.y, C.z); SpaceStep(dt, 0, 0, false, false);
        cam += P.p - b0; C.x = cam.X; C.y = cam.Y; C.z = cam.Z;
        if (P.ride != null) Riding.ForgetCam(); // boarded a vessel: the camera goes on from here in its frame
    }
    static void SpaceStep(double dt, double fw, double sd, bool jump, bool sneak)
    {
        if (P.fly) P.fly = false; // no flying on an orbit (ToggleFly): it would stop the player dead over the ground
        V3 push = C.f * fw + C.rt * sd + C.up * ((jump ? 1 : 0) - (sneak ? 1 : 0)); if (push.Len > 1) push = M.Nrm(push); push = push * SuitAccel;
        if (!P.on) push = new V3(); // free camera: the body coasts on (the camera moves along with it, below)
        double m = Math.Max(1, Pilot.Mass()); V3 p0 = P.p;
        int n = Math.Clamp((int)Math.Ceiling(dt / VesselPhysics.Step), 1, 250); double h = Math.Min(dt / n, .1);
        // high up: on the orbit (as vessels); coasting there (no push, no air) in one step however long
        if (VesselPhysics.OnRails(P.p, 2) && push.Len2 == 0 && VesselPhysics.DensityAt(P.p) == 0) { n = 1; h = dt; }
        for (int i = 0; i < n; i++)
        {
            double k = .5 * VesselPhysics.DensityAt(P.p) * P.vel.Len * SpaceCdA / m; V3 dv = push * h - P.vel * Math.Min(k * h, .5); if (Geysers.Any) dv += Geysers.Push(P.p, P.vel, .7, .3, out _) * (h / Geysers.Body);
            if (VesselPhysics.OnRails(P.p, 2)) Kepler.Advance(ref P.rail, ref P.p, ref P.vel, dv, h, VesselPhysics.RailMu);
            else { P.rail = null; P.vel += VesselPhysics.FallAt(P.p, P.vel) * h + dv; P.p += P.vel * h; }
        }
        // the planet: sweep the path in steps of 0.3 m when anywhere near the ground (vessels are tested where they are now, below)
        V3 d = P.p - p0; double far = Math.Min(p0.Len, P.p.Len) - R;
        if (far < 8000)
        {
            Collision.SkipVessels = true;
            try
            {
                int ns = Math.Max(1, (int)Math.Ceiling(d.Len / .3)); V3 last = p0;
                for (int i = 1; i <= ns; i++)
                {
                    V3 q = p0 + d * ((double)i / ns);
                    if (!Pcol(q, HW)) { last = q; continue; }
                    // rising past a wall or a ledge (a jump off a small moon beside one): straight on up, the sideways speed lost
                    V3 gu = UpVec(p0); double rise = M.Dot(P.vel, gu); if (rise > .3) { bool clear = true; for (double s = .25; clear && s < rise * dt; s += .25) clear = !Pcol(p0 + gu * s, HW); if (clear && !Pcol(p0 + gu * (rise * dt), HW)) { P.p = p0 + gu * (rise * dt); P.vel = gu * rise; SyncCam(); return; } }
                    double lo = 0, hi = 1; V3 a = last, b = q;
                    for (int j = 0; j < 8; j++) { double mid = (lo + hi) / 2; if (Pcol(a + (b - a) * mid, HW)) hi = mid; else lo = mid; }
                    P.p = a + (b - a) * lo; EndSpace(false); SyncCam(); return;
                }
            }
            finally { Collision.SkipVessels = false; }
        }
        // a vessel: back out along the way the player moved relative to it, then move with it
        if (Pcol(P.p, HW))
        {
            var v = Vessels.All.Where(q => q.Count > 0 && (q.BoundsCentre - P.p).Len < q.BoundsRadius + 2.5).OrderBy(q => (q.BoundsCentre - P.p).Len).FirstOrDefault();
            if (v != null)
            {
                V3 rel = (P.vel - Vessels.PointVel(v, P.p)) * dt, b = P.p, a = P.p - rel;
                if (!Pcol(a, HW))
                {
                    double lo = 0, hi = 1; for (int j = 0; j < 10; j++) { double mid = (lo + hi) / 2; if (Pcol(a + (b - a) * mid, HW)) hi = mid; else lo = mid; }
                    P.p = a + (b - a) * lo;
                }
                else { V3 out_ = M.Nrm(P.p - v.BoundsCentre); for (int j = 0; j < 80 && Pcol(P.p, HW); j++) P.p += out_ * .1; }
                P.vel = Vessels.PointVel(v, P.p);
                if (v.Rock == null && (v.Asleep || P.vel.Len < 2)) { EndSpace(true); SyncCam(); return; }
            }
        }
        // close to a moving vessel, slow against it, and inside it or touching it: aboard (Riding)
        foreach (var q in Vessels.All)
            if (q.Count > 0 && (!q.Asleep || q.Rock != null) && Riding.Near(q, P.p, 1) && (P.vel - Vessels.PointVel(q, P.p)).Len < Riding.BoardSpeed && Riding.Attached(q, P.p, P.gv.Len2 > 0 ? M.Nrm(P.gv) : M.Nrm(P.p))) { Riding.Board(q, P.vel); Riding.Tick(1e-6, 0, 0, false, false, false); return; }
        SyncCam();
    }
    /// <summary>" AP 120.0 KM  PE 95.3 KM" (heights above the ground of the orbit's highest and lowest point; ESCAPING when it leaves).</summary>
    public static string OrbitText(V3 r, V3 v)
    {
        if (r.Len < R) return "";
        var o = Kepler.Shape(r, v, PlanetBody.Mu);
        return o.e >= 1 ? $"  PE {(o.peri - R) / 1000:0.0} KM  ESCAPING" : $"  AP {(o.apo - R) / 1000:0.0} KM  PE {(o.peri - R) / 1000:0.0} KM";
    }
    /// <summary>HUD line in free flight: height, speed, the nearest vessel and how fast it moves relative to the player.</summary>
    public static string SpaceHud()
    {
        if (!P.space) return null;
        string s = "\nFREE FLIGHT  (W A S D / SPACE / SHIFT: SUIT PUSH)"; // (how fast and where to: the flight display)
        var v = Vessels.All.Where(q => q.Count > 0).OrderBy(q => (q.BoundsCentre - P.p).Len).FirstOrDefault();
        if (v != null) s += $"\n{v.Name.ToUpperInvariant()} {Math.Max(0, (v.BoundsCentre - P.p).Len - v.BoundsRadius):0.0} M AWAY  RELATIVE SPEED {(P.vel - Vessels.PointVel(v, P.p)).Len:0.00} M/S";
        return s;
    }
}
