namespace CubePlanet;

/// <summary>
/// A ring station's bearing (VESSELS.md section 18, step 5): the ring (the vessel with the curved band) turns on its axis against the
/// spine (the rest, past the Ring Bearing block: where ships dock), which need not turn. Engaged, the bearing cuts the station in two
/// vessels at the block's north face, as a decoupler would; from then on this joint moves them as one body:
/// <list type="bullet">
/// <item>one centre of mass, all the mass (its orbit on rails as one), the forces of both's engines and thrusters;</item>
/// <item>the spine turns as a rigid body with the ring's inertia across the axis added, and the ring's spin about the axis held as
/// angular momentum (Hr): a spinning ring is a gyroscope, the pair resists being tipped (L = I' w + a Hr, d/dt L = T);</item>
/// <item>FREE: the bearing passes no torque about the axis, so the spine's reaction wheels (its SAS) stop the spine turning while the ring
/// spins on; BRAKED: it brakes the ring against the spine until they turn together (the spin shared out, nothing lost).</item>
/// </list>
/// The ring's place, axes, velocity, spin and spin-up are set from the spine every step (Place), so everything aboard the ring (felt
/// gravity, riding, drawing) sees an ordinary turning vessel.
/// </summary>
public sealed class Bearing
{
    public Vessel Ring, Spine;
    /// <summary>The axis (unit) and a point on it in the spine's frame; the same point in the ring's frame; the ring's axes in the spine's
    /// frame at Angle 0.</summary>
    public V3 AxisS, PointS, PointR, Rx0, Ry0, Rz0;
    /// <summary>The axis in the ring's frame: the spine's until the spine moves into another grid (a hull ship it docked with keeps its own
    /// grid and the spine comes into it: VesselDocking.MoveSpine), then kept as it was.</summary>
    public V3 AxisR { get => axisR.Len2 > 0 ? axisR : AxisS; set => axisR = value; }
    V3 axisR;
    /// <summary>How far round the ring has turned against the spine (rad); the ring's angular momentum about the axis (kg m^2/s, world).</summary>
    public double Angle, Hr;
    /// <summary>The pair's centre of mass's velocity (world), kept as it is: not made again from the two vessels' velocities each step (a ring
    /// whose centre of mass is off its axis carries a velocity turning round with it: summed into the pair's every step, it shook the
    /// pair's orbit apart, faster the more frames a second).</summary>
    public V3 Vcom;
    public bool Braked;
    /// <summary>The spin-up autopilot (step 6): the gravity wanted at the ring's floor (g), and whether it is spinning the ring to it with
    /// the ring's RCS thrusters (the spine held still by its SAS); the torque about the axis its thrusters gave in the last step (N m).</summary>
    public double TargetG = 1, LastTau; public bool Auto;
    /// <summary>The ring's spin about its axis (rad/s, not against the spine: what its floor feels) and the floor's radius (m).</summary>
    public double RingSpin => Hr / Ia;
    public double FloorR => Ring.Ring is { } rb ? rb.Rout - 1 : 1;
    /// <summary>The spin the target gravity takes (rad/s).</summary>
    public double TargetSpin => Math.Sqrt(Math.Max(0, TargetG) * PlanetBody.G0 / FloorR);
    /// <summary>The ring's balance: its centre of mass's offset from the axis (m, in the ring's frame, across the axis) and its mass times that
    /// (kg m: what a counterweight on the other side must make up), and how far the axis is from a principal axis of its inertia (rad: off,
    /// a spinning ring wobbles).</summary>
    public (V3 off, double km, double tilt) Balance()
    {
        V3 ar = AxisR, d = Ring.CoM - PointR; d -= ar * M.Dot(d, ar); var I = Ring.Inertia(); V3 Ia3 = VesselPhysics.Mul(I, ar); double ia = M.Dot(ar, Ia3);
        return (d, Ring.Mass * d.Len, ia > 0 ? (Ia3 - ar * ia).Len / ia : 0);
    }
    /// <summary>Where the block is (in the ring's grid: it goes with the ring).</summary>
    public int BX, BY, BZ;
    /// <summary>Which way along the axis (AxisS) the spine is from the seal plane (+1 / -1). The plane goes through PointS / PointR, across
    /// the axis: the bearing's far face.</summary>
    public int SpineSide = 1;
    /// <summary>Across the seal plane: within Pass of the axis air and people go straight through (a 3 x 3 passage's inside: at any angle
    /// its inside meets the other side's); from there out to Seal it is a turning seal (closed); further out nothing may cross.</summary>
    public const double Pass = 1.5, Seal = 3.5;
    public Vessel Other(Vessel v) => v == Ring ? Spine : Ring;
    /// <summary>A point's distance from the seal plane toward the spine (m) and from the axis, in v's frame (v the ring or the spine).</summary>
    public (double along, double rho) Where(Vessel v, V3 l)
    {
        V3 ax = v == Ring ? AxisR : AxisS, d = l - (v == Ring ? PointR : PointS); double s = M.Dot(d, ax); return (s * SpineSide, (d - ax * s).Len);
    }

    public V3 Axis => Spine.DirToWorld(AxisS);
    public V3 Point => Spine.ToWorld(PointS);
    /// <summary>The ring's inertia about the axis (kg m^2).</summary>
    public double Ia { get { V3 a = Axis; return Math.Max(1e-6, M.Dot(a, VesselPhysics.Mul(VesselPhysics.WorldInertia(Ring), a)) + Ring.Mass * Off2(Ring.ToWorld(Ring.CoM) - Point, a)); } }
    static double Off2(V3 d, V3 a) { V3 p = d - a * M.Dot(d, a); return p.Len2; }
    /// <summary>The ring's spin about the axis against the spine (rad/s).</summary>
    public double Rate => Hr / Ia - M.Dot(Axis, Spine.AngVel);

    /// <summary>The ring put where the spine and Angle say: its axes, its place on the axis; its velocity and spin from the spine's (vcom:
    /// the pair's centre of mass's velocity, com its place; rate the ring's spin against the spine, rateDot its change).</summary>
    public void Place(V3 vcom, V3 com, double rate, double rateDot, V3 wDot)
    {
        V3 a = AxisS; Ring.Ex = Spine.DirToWorld(M.Rot(Rx0, a, Angle)); Ring.Ey = Spine.DirToWorld(M.Rot(Ry0, a, Angle)); Ring.Ez = Spine.DirToWorld(M.Rot(Rz0, a, Angle));
        Ring.Pos = Spine.ToWorld(PointS) - Ring.DirToWorld(PointR);
        V3 w = Spine.AngVel, aw = Axis, P = Point, wr = w + aw * rate, cr = Ring.ToWorld(Ring.CoM), cs = Spine.ToWorld(Spine.CoM);
        Spine.Vel = vcom + M.Cross(w, cs - com);
        Ring.Vel = vcom + M.Cross(w, P - com) + M.Cross(wr, cr - P);
        Ring.AngVel = wr; Ring.AngAcc = wDot + aw * rateDot + M.Cross(w, aw * rate);
        Ring.Accel = Spine.Accel; Ring.Rail = null; Ring.Home = Spine.Home = false; Ring.Asleep = Spine.Asleep = false; Ring.SleepT = Spine.SleepT = 0;
    }
}

public static class Bearings
{
    public static readonly List<Bearing> All = new();
    public static Bearing Of(Vessel v) { foreach (var b in All) if (b.Ring == v || b.Spine == v) return b; return null; }
    /// <summary>The slip ring: a Ring Bearing or Slip Ring block on either half, by the seal plane (within a cell and a half of it, out to a
    /// cell past the seal), carries power across the turning joint as brushes on copper rings do. Every contact on one half is joined to
    /// every contact on the other (EnergyNet), whatever the angle, so the network does not change as the ring turns.</summary>
    public static bool IsContact(int id) { if (contactB < 0) FindContacts(); return id > 0 && (id == contactB || id == contactS); }
    static int contactB = -1, contactS = -1;
    public static void FindContacts() { contactB = GameAssets.BlockReg.Id("ring_bearing"); contactS = GameAssets.BlockReg.Id("slip_ring"); }
    /// <summary>The slip ring contacts on half h of bearing b.</summary>
    public static List<BlockPos> Contacts(Bearing b, Vessel h)
    {
        var o = new List<BlockPos>(); if (contactB < 0) FindContacts();
        V3 c = h == b.Ring ? b.PointR : b.PointS; int reach = (int)Math.Ceiling(Bearing.Seal) + 2;
        for (int x = (int)Math.Floor(c.X) - reach; x <= (int)Math.Floor(c.X) + reach; x++)
            for (int y = (int)Math.Floor(c.Y) - reach; y <= (int)Math.Floor(c.Y) + reach; y++)
                for (int z = (int)Math.Floor(c.Z) - reach; z <= (int)Math.Floor(c.Z) + reach; z++)
                {
                    if (!IsContact(h.Get(x, y, z))) continue;
                    var (s, rho) = b.Where(h, new V3(x + .5, y + .5, z + .5)); if (Math.Abs(s) < 1.5 && rho < Bearing.Seal + 1) o.Add(h.At(x, y, z));
                }
        return o;
    }
    /// <summary>Is v the ring of a bearing (moved by its spine's step, not its own)?</summary>
    public static bool IsRing(Vessel v) { foreach (var b in All) if (b.Ring == v) return true; return false; }
    public static void Clear() => All.Clear();
    /// <summary>Joints whose vessels are gone (broken up, docked into another) or whose block is gone let go.</summary>
    public static void Prune()
    {
        for (int i = All.Count - 1; i >= 0; i--)
        {
            var b = All[i];
            if (!Vessels.All.Contains(b.Ring) || !Vessels.All.Contains(b.Spine) || b.Ring.Get(b.BX, b.BY, b.BZ) != GameAssets.BlockReg.Id("ring_bearing")) All.RemoveAt(i);
        }
    }

    /// <summary>The brake's time to stop the ring against the spine (s) and its most torque (N m).</summary>
    public const double BrakeTime = 20, MaxBrake = 5e8;

    static double[,] Par(double m, V3 d) // m (|d|^2 1 - d d^T): the parallel axis term
    {
        double d2 = d.Len2; return new[,] { { m * (d2 - d.X * d.X), -m * d.X * d.Y, -m * d.X * d.Z }, { -m * d.Y * d.X, m * (d2 - d.Y * d.Y), -m * d.Y * d.Z }, { -m * d.Z * d.X, -m * d.Z * d.Y, m * (d2 - d.Z * d.Z) } };
    }
    static double[,] Add(params double[][,] a) { var o = new double[3, 3]; foreach (var m in a) for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) o[i, j] += m[i, j]; return o; }
    /// <summary>The pair's inertia about its centre of mass without the ring's part about the axis (that turns freely): I' (world).</summary>
    static double[,] Reduced(Bearing b, V3 com)
    {
        V3 a = b.Axis; double ia = b.Ia;
        var I = Add(VesselPhysics.WorldInertia(b.Spine), Par(b.Spine.Mass, b.Spine.ToWorld(b.Spine.CoM) - com), VesselPhysics.WorldInertia(b.Ring), Par(b.Ring.Mass, b.Ring.ToWorld(b.Ring.CoM) - com));
        for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) I[i, j] -= ia * a[i] * a[j];
        return I;
    }
    public static (double m, V3 com, V3 vcom) Body(Bearing b)
    {
        double ms = b.Spine.Mass, mr = b.Ring.Mass, m = ms + mr;
        return (m, (b.Spine.ToWorld(b.Spine.CoM) * ms + b.Ring.ToWorld(b.Ring.CoM) * mr) / m, b.Vcom);
    }
    /// <summary>The pair's momentum over its mass from the two vessels' velocities as they are now (when it is formed, or something else set
    /// them: a ship docked): the ring's spin about the axis left out (it is the ring's own, not the pair's motion).</summary>
    public static V3 VcomFromVessels(Bearing b)
    {
        var s = b.Spine; var r = b.Ring; double ms = s.Mass, mr = r.Mass; V3 cr = r.ToWorld(r.CoM), P = b.Point;
        V3 vr = r.Vel - M.Cross(b.Axis * b.Rate, cr - P); return (s.Vel * ms + vr * mr) / (ms + mr);
    }
    /// <summary>The pair's angular momentum about its centre of mass (world): I' w + a Hr.</summary>
    public static V3 Momentum(Bearing b) { var (_, com, _) = Body(b); return VesselPhysics.Mul(Reduced(b, com), b.Spine.AngVel) + b.Axis * b.Hr; }

    /// <summary>One step of the pair (VesselPhysics.TickOnce: in place of the spine's own steps; the ring's are left out).</summary>
    public static void Step(Bearing b, double dt)
    {
        var s = b.Spine; var r = b.Ring;
        if (b.Auto) AutoStep(b);
        if (CanCoast(b)) { Turning.Still(b, dt, () => Coast(b, dt)); return; }
        int n = Math.Clamp((int)Math.Ceiling(dt / VesselPhysics.Step), 1, 250); double h = Math.Min(dt / n, .1);
        for (int i = 0; i < n; i++) { if (b.Auto && i > 0) AutoStep(b); if (VesselPhysics.OnRails(Body(b).com, r.BoundsRadius * 2)) Turning.Still(b, h, () => StepOnce(b, h)); else StepOnce(b, h); } // (every step: a long one, time warp, must not overshoot)
    }
    /// <summary>How long the spin-up autopilot takes to ease into the target spin (s): its push in proportion to what is left of it.</summary>
    public const double EaseTime = 10;
    /// <summary>The torque the ring's thrusters (RCS and spin engines) give about its axis the way sign (N m): those the autopilot fires.</summary>
    public static double SpinTorque(Bearing b, int sign)
    {
        var r = b.Ring; var inf = VesselPhysics.Get(r); V3 comL = r.CoM, a = b.AxisR * sign; double t = 0;
        foreach (var e in inf.Engines)
        {
            V3 tq = M.Cross(e.At - comL, e.Dir); double tl = tq.Len; if (tl <= .5) continue;
            double c = M.Dot(tq / tl, a); if (c > .5) t += e.D.Thrust(0) * Math.Min(1, c) * M.Dot(tq, a);
        }
        return t;
    }
    /// <summary>The spin-up autopilot: the ring's thrusters turn it about its axis (SpinTurn along it: every one whose push turns it that way
    /// fires, RCS and spin engines) toward the target spin, flat out until the last EaseTime seconds of it, then easing in (its push in
    /// proportion to what is left, from the torque they give: big engines would overshoot it every step at any fixed least push); there it
    /// stops and says so.</summary>
    static void AutoStep(Bearing b)
    {
        double want = b.TargetSpin, now = b.RingSpin, err = want - now;
        if (Math.Abs(err) < Math.Max(1e-5, 2e-4 * want)) { b.Auto = false; b.Ring.SpinTurn = new V3(); UI.Note($"Spun up: {b.Ring.Name} at {Pilot.Rpm(now):0.00} rpm, {now * now * b.FloorR / PlanetBody.G0:0.00} g at its floor", 5); return; }
        int sign = Math.Sign(err); double tmax = SpinTorque(b, sign);
        double thr = tmax > 0 ? Math.Clamp(b.Ia * Math.Abs(err) / (EaseTime * tmax), 1e-4, 1) : 1;
        b.Ring.SpinTurn = b.AxisR * (sign * thr); // its RCS and any spin engines (in the ring's frame)
    }
    /// <summary>The autopilot stopped (by hand): the ring's thrusters off.</summary>
    public static void StopAuto(Bearing b) { b.Auto = false; b.Ring.SpinTurn = new V3(); }

    /// <summary>Nothing burning or steering, the spine not turning and the brake with nothing to do: the pair coasts on rails in one step
    /// however long (time warp), the ring turning on at its rate.</summary>
    static bool CanCoast(Bearing b)
    {
        foreach (var v in new[] { b.Spine, b.Ring })
            if ((v.Engines.Count > 0 && v.Throttle > 0) || v.Trans.Len2 > 0 || v.RcsTurn.Len2 > 0 || v.SpinTurn.Len2 > 0 || v.Pitch != 0 || v.Yaw != 0 || v.Roll != 0 || VesselDocking.Assist == v) return false;
        if ((b.Spine.AngVel + Turning.W).Len2 > (Turning.On ? 1e-16 : 1e-18) || b.Braked && Math.Abs(b.Rate) > 1e-9) return false;
        var (_, com, _) = Body(b); return VesselPhysics.OnRails(com, b.Ring.BoundsRadius * 2) && VesselPhysics.DensityAt(com) == 0;
    }
    static void Coast(Bearing b, double dt)
    {
        var s = b.Spine; var (m, com, vcom) = Body(b); double rate = b.Rate;
        Kepler.Advance(ref s.Rail, ref com, ref vcom, new V3(), dt, VesselPhysics.RailMu); b.Vcom = vcom;
        b.Angle = (b.Angle + rate * dt) % (2 * Math.PI); s.Accel = new V3(); s.AngAcc = new V3();
        Settle(b, com); b.Place(vcom, com, rate, 0, new V3());
    }
    /// <summary>The spine put so the pair's centre of mass is at com (its axes already turned; the ring's turned with them).</summary>
    internal static void Settle(Bearing b, V3 com)
    {
        var s = b.Spine; var r = b.Ring; V3 a = b.AxisS;
        r.Ex = s.DirToWorld(M.Rot(b.Rx0, a, b.Angle)); r.Ey = s.DirToWorld(M.Rot(b.Ry0, a, b.Angle)); r.Ez = s.DirToWorld(M.Rot(b.Rz0, a, b.Angle));
        double ms = s.Mass, mr = r.Mass, m = ms + mr;
        V3 off = (s.DirToWorld(s.CoM) * ms + (s.DirToWorld(b.PointS) - r.DirToWorld(b.PointR) + r.DirToWorld(r.CoM)) * mr) / m; // com - spine.Pos
        s.Pos = com - off;
    }
    static void StepOnce(Bearing b, double h)
    {
        var s = b.Spine; var r = b.Ring; var (m, com, vcom) = Body(b); if (m <= 0) return;
        double bar = VesselPhysics.BarOverride ?? Atmosphere.Outside(com.Len).Bar;
        var (F1, T1, _, g1) = VesselPhysics.Burn(s, VesselPhysics.Get(s), com, bar, h);
        var (F2, T2, _, g2) = VesselPhysics.Burn(r, VesselPhysics.Get(r), com, bar, h);
        V3 F = F1 + F2, T = T1 + T2, a = b.Axis, P = b.Point, w = s.AngVel;
        double ia = b.Ia, tauAx = M.Dot(a, T2 + M.Cross(com - P, F2)); // the ring's own thrusters' turn about the axis: its spin's
        var I = Reduced(b, com); var Ii = VesselPhysics.Inv(I);
        // steering: the reaction wheels and gimbals of both; the SAS (on either) holds the spine still (its spin about the axis too: the
        // ring spins on, the bearing passes nothing about the axis)
        double tmax = VesselPhysics.Get(s).WheelTorque + VesselPhysics.Get(r).WheelTorque + g1 + g2;
        V3 u = new V3(s.Pitch, s.Roll, s.Yaw) + new V3(r.Pitch, r.Roll, r.Yaw);
        if (tmax > 0)
        {
            if (u.Len2 > 1e-9) T += (u.Len2 > 0 && (s.Pitch != 0 || s.Roll != 0 || s.Yaw != 0) ? s.DirToWorld(u) : r.DirToWorld(u)) * tmax;
            else if (s.Sas || r.Sas) { V3 damp = VesselPhysics.Mul(I, -w) * (1 / .3); double dl = damp.Len; T += dl > tmax ? damp * (tmax / dl) : damp; }
        }
        // the brake: a torque between ring and spine about the axis, stopping the ring against the spine
        // (on the rate between them their inertia counts as mu = Is Ia / (Is + Ia): the spine's about the axis is small, so this is mostly
        // the spine taken up to the ring's spin; eased in, exp(-h / BrakeTime) a step, so a light spine can't be thrown about)
        double tauB = 0;
        if (b.Braked) { double isx = M.Dot(a, VesselPhysics.Mul(I, a)), mu = isx * ia / (isx + ia); tauB = Math.Clamp(-mu * b.Rate * (1 - Math.Exp(-h / BrakeTime)) / h, -MaxBrake, MaxBrake); }
        double hrDot = tauAx + tauB; b.LastTau = tauAx;
        // d/dt (I' w + a Hr) = T: I' w' = T - a Hr' - w x (I' w + a Hr)
        // (the ring as a gyroscope swings a spine that turns at all back and forth: taken from where the step begins, each swing came out a little wider than the last, and in half an
        // hour a station left turning once in five hours was thrown apart. Half of it from the step's end, a swing stays as wide as it is)
        if (w.Len2 > 0) { double k = h / 2 * b.Hr; I[0, 1] += k * a.Z; I[0, 2] -= k * a.Y; I[1, 0] -= k * a.Z; I[1, 2] += k * a.X; I[2, 0] += k * a.Y; I[2, 1] -= k * a.X; Ii = VesselPhysics.Inv(I); I = Reduced(b, com); }
        V3 wDot = VesselPhysics.Mul(Ii, T - a * hrDot - M.Cross(w, VesselPhysics.Mul(I, w) + a * b.Hr));
        s.Accel = F / m;
        if (VesselPhysics.OnRails(com, r.BoundsRadius * 2)) Kepler.Advance(ref s.Rail, ref com, ref vcom, F * (h / m), h, VesselPhysics.RailMu);
        else { s.Rail = null; vcom += (VesselPhysics.FallAt(com, vcom) * m + F) * (h / m); com += vcom * h; }
        b.Vcom = vcom;
        double rate0 = b.Rate;
        w += wDot * h; s.AngVel = w; s.AngAcc = wDot; b.Hr += hrDot * h;
        double ang = w.Len * h; if (ang > 1e-14) { V3 ax = w / w.Len; s.Ex = M.Rot(s.Ex, ax, ang); s.Ey = M.Rot(s.Ey, ax, ang); s.Ez = M.Rot(s.Ez, ax, ang); }
        VesselPhysics.Orthonormalise(s);
        double rate = b.Rate; b.Angle = (b.Angle + rate * h) % (2 * Math.PI);
        Settle(b, com); b.Place(vcom, com, rate, (rate - rate0) / h, wDot);
    }

    // ---------- engaging ----------
    /// <summary>The bearing block at (x, y, z) of v engaged: v cut in two at its north face, the ring's side and the spine's joined by a
    /// bearing (FREE). Null with why when it can't: not on a ring vessel's axis, not facing along it, nothing past it, or the spine touches
    /// the ring's side anywhere else.</summary>
    public static Bearing Engage(Vessel v, int x, int y, int z, out string why)
    {
        why = null; var rb = v.Ring;
        if (rb == null || rb.Hull) { why = "A ring bearing goes on a ring station's axis (this vessel has no ring)"; return null; }
        if (v.InRing(x)) { why = "It goes on the hub (a straight cell) on the ring's axis, not on the band"; return null; }
        if (Of(v) != null) { why = "This station has a bearing already"; return null; }
        double dx = x + .5 - rb.Cx, dy = y + .5 - rb.Cy; if (dx * dx + dy * dy > (Bearing.Seal - .5) * (Bearing.Seal - .5)) { why = $"It must be within {Bearing.Seal - .5:0} m of the ring's axis, in the hub (it is {Math.Sqrt(dx * dx + dy * dy):0.0} m off it)"; return null; }
        var nd = VesselPhysics.NorthDir(DEFS[v.Get(x, y, z)], v.StateAt(x, y, z)); int f = (int)Math.Round(nd.Z);
        if (f == 0) { why = "Turn it so its face points along the ring's axis (north or south)"; return null; }
        // the seal plane: across the axis at the block's far face; the ring's side z < plane (f > 0) or z >= plane, the spine's the other
        int plane = z + (f > 0 ? 1 : 0), ringZ = f > 0 ? plane - 1 : plane, spineZ = f > 0 ? plane : plane - 1;
        bool Near(int cx, int cy) { double ex = cx + .5 - rb.Cx, ey = cy + .5 - rb.Cy; return ex * ex + ey * ey <= Bearing.Seal * Bearing.Seal; }
        int reach = (int)Math.Ceiling(Bearing.Seal) + 1; var cut = new List<VesselPhysics.DecouplerCell>(); var seeds = new List<(int x, int y, int z)>();
        for (int cx = (int)Math.Floor(rb.Cx) - reach; cx <= (int)Math.Floor(rb.Cx) + reach; cx++)
            for (int cy = (int)Math.Floor(rb.Cy) - reach; cy <= (int)Math.Floor(rb.Cy) + reach; cy++)
            {
                if (!Near(cx, cy)) continue;
                bool r0 = v.Get(cx, cy, ringZ) != 0, s0 = v.Get(cx, cy, spineZ) != 0;
                if (s0) seeds.Add((cx, cy, spineZ));
                if (r0 && s0) cut.Add(new VesselPhysics.DecouplerCell { X = cx, Y = cy, Z = ringZ, North = new V3(0, 0, f), Impulse = 0 });
            }
        if (seeds.Count == 0) { why = "Nothing past it: build the spine on its face first"; return null; }
        // a dry run: everything reached from the spine's side of the plane without crossing it near the axis is the spine; it must not reach
        // the ring's side
        var seen = new HashSet<long>(); var q = new Queue<(int, int, int)>(); var nb = new List<(int x, int y, int z)>();
        foreach (var c in seeds) if (seen.Add(Vessel.CellKey(c.x, c.y, c.z))) q.Enqueue(c);
        while (q.Count > 0)
        {
            var (cx, cy, cz) = q.Dequeue(); v.Around(cx, cy, cz, nb);
            foreach (var c in nb)
            {
                if (v.Get(c.x, c.y, c.z) == 0 || seen.Contains(Vessel.CellKey(c.x, c.y, c.z))) continue;
                bool crossesHere = cz == spineZ && c.z == ringZ && c.x == cx && c.y == cy && Near(cx, cy);
                if (crossesHere) continue;
                if (v.InRing(c.x) || (f > 0 ? c.z < plane : c.z >= plane)) { why = "The spine touches the ring's side somewhere else: only the bearing may join them"; return null; }
                seen.Add(Vessel.CellKey(c.x, c.y, c.z)); q.Enqueue(c);
            }
        }
        var parts = VesselSplit.Split(v, cut);
        var ring = parts.FirstOrDefault(p => p.RingCount > 0); var spine = parts.FirstOrDefault(p => p != ring);
        if (ring == null || spine == null || parts.Count != 2) { why = "It didn't come apart in two"; return null; }
        spine.Name = v.Name + " spine"; if (ring != v) ring.Name = v.Name;
        // the same grid at first: the axis along both's z through the ring's axis; the plane at z = plane
        var b = new Bearing { Ring = ring, Spine = spine, AxisS = new V3(0, 0, 1), PointS = new V3(rb.Cx, rb.Cy, plane), PointR = new V3(rb.Cx, rb.Cy, plane),
                              Rx0 = new V3(1, 0, 0), Ry0 = new V3(0, 1, 0), Rz0 = new V3(0, 0, 1), BX = x, BY = y, BZ = z, SpineSide = f };
        // what turns about the axis now is the ring's angular momentum; the rest (the spine turning with it) is the spine's to stop
        b.Hr = b.Ia * M.Dot(b.Axis, ring.AngVel); b.Vcom = (spine.Vel * spine.Mass + ring.Vel * ring.Mass) / (spine.Mass + ring.Mass); // one body: its momentum
        var (m, com, vcom) = Body(b); spine.AngVel = ring.AngVel; // one body still: both turn as one
        All.Add(b); Settle(b, com); b.Place(vcom, com, 0, 0, new V3());
        GasRooms.BearingChanged(); // rooms that ran through here are filled again, through the passage
        EnergyNet.Changed(); // its slip ring joins the halves' power networks
        return b;
    }

    /// <summary>
    /// The cell across face d of straight cell (x, y, z) of v when that face is on the seal plane facing the other side (BlockPos.TryStep):
    /// 1, the other vessel's cell there (q) and its face against this one (back): the passage; 2, the seal (closed); 0, not the plane.
    /// </summary>
    public static int Across(Vessel v, int x, int y, int z, int d, out BlockPos q, out int back)
    {
        q = default; back = d ^ 1; var b = Of(v); if (b == null || v.InRing(x)) return 0;
        V3 dir = new(DX[d], DY[d], DZ[d]); double along = M.Dot(dir, v == b.Ring ? b.AxisR : b.AxisS); if (Math.Abs(along) < .5) return 0;
        int toOther = v == b.Ring ? b.SpineSide : -b.SpineSide; if (Math.Sign(along) != toOther) return 0;
        V3 c = new V3(x + .5, y + .5, z + .5) + dir * .5; var (s, rho) = b.Where(v, c);
        if (Math.Abs(s) > 1e-6 || rho > Bearing.Seal) return 0;
        if (rho > Bearing.Pass) { q = BlockPos.Sealed; return 2; }
        var o = b.Other(v); V3 l = o.ToLocal(v.ToWorld(c + dir * .5));
        q = BlockPos.InVessel(o.Id, (int)Math.Floor(l.X), (int)Math.Floor(l.Y), (int)Math.Floor(l.Z));
        V3 nw = v.DirToWorld(-dir); back = Vessel.FaceOf(new V3(M.Dot(nw, o.Ex), M.Dot(nw, o.Ey), M.Dot(nw, o.Ez)));
        return 1;
    }

    // ---------- saving ----------
    public static System.Text.Json.Nodes.JsonArray Save()
    {
        static System.Text.Json.Nodes.JsonArray V(V3 v) => new() { v.X, v.Y, v.Z };
        var a = new System.Text.Json.Nodes.JsonArray();
        foreach (var b in All)
            if (double.IsFinite(b.Angle) && double.IsFinite(b.Hr))
            a.Add(new System.Text.Json.Nodes.JsonObject
            {
                ["ring"] = b.Ring.Id, ["spine"] = b.Spine.Id, ["axis"] = V(b.AxisS), ["axis_r"] = V(b.AxisR), ["point_s"] = V(b.PointS), ["point_r"] = V(b.PointR),
                ["rx0"] = V(b.Rx0), ["ry0"] = V(b.Ry0), ["rz0"] = V(b.Rz0), ["angle"] = b.Angle, ["hr"] = b.Hr, ["vcom"] = V(b.Vcom), ["braked"] = b.Braked, ["block"] = new System.Text.Json.Nodes.JsonArray { b.BX, b.BY, b.BZ }, ["spine_side"] = b.SpineSide, ["target_g"] = b.TargetG, ["auto"] = b.Auto,
            });
        return a;
    }
    public static void Load(System.Text.Json.Nodes.JsonNode n)
    {
        All.Clear(); if (n is not System.Text.Json.Nodes.JsonArray a) return;
        static V3 V(System.Text.Json.Nodes.JsonNode j) => new((double)j[0], (double)j[1], (double)j[2]);
        foreach (var j in a)
        {
            var ring = Vessels.ById((int)j["ring"]); var spine = Vessels.ById((int)j["spine"]); if (ring == null || spine == null) continue;
            All.Add(new Bearing { Ring = ring, Spine = spine, AxisS = V(j["axis"]), AxisR = j["axis_r"] is { } axr ? V(axr) : V(j["axis"]), PointS = V(j["point_s"]), PointR = V(j["point_r"]), Rx0 = V(j["rx0"]), Ry0 = V(j["ry0"]), Rz0 = V(j["rz0"]),
                                  Angle = (double)j["angle"], Hr = (double)j["hr"], Braked = (bool)j["braked"], BX = (int)j["block"][0], BY = (int)j["block"][1], BZ = (int)j["block"][2],
                                  SpineSide = (int?)j["spine_side"] ?? 1 });
            var lb = All[^1]; lb.Vcom = j["vcom"] is { } vc ? V(vc) : VcomFromVessels(lb); // (saved before it was kept: from the vessels)
            lb.TargetG = (double?)j["target_g"] ?? 1; lb.Auto = (bool?)j["auto"] ?? false;
        }
    }
}

/// <summary>The Ring Bearing block: right click engages it (the station cut in two at its seal plane, ring and spine joined, FREE); engaged,
/// right click opens its screen: the ring's spin and gravity, the target gravity, SPIN UP (the autopilot) and FREE / BRAKED, the balance.</summary>
public sealed class RingBearingBehavior : BlockBehavior
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override bool Usable => true;
    static Bearing Mine(BlockPos p) => p.Vessel is { } v && Bearings.Of(v) is { } b && b.Ring == v && (b.BX, b.BY, b.BZ) == (p.X, p.Y, p.Z) ? b : null;
    public override bool OnUse(BlockPos p, int id, int state)
    {
        if (p.Vessel is not { } v) { UI.Note("A ring bearing goes on a ring station's hub, by the ring's axis (on a vessel)", 3); return true; }
        if (Mine(p) is { } b) { BlockStates.EntityOrNew(p, id)?.SetNum("target_g", b.TargetG); return false; } // its screen
        var nb = Bearings.Engage(v, p.X, p.Y, p.Z, out string why);
        UI.Note(nb != null ? $"Engaged: {nb.Ring.Name} turns on its bearing against {nb.Spine.Name} (FREE). Right click: its screen" : why, 4);
        return true;
    }
    public override void UiSet(BlockEntity e, string key, double v)
    {
        if (Mine(e.Pos) is not { } b) return;
        switch (key)
        {
            case "auto":
                if (v > .5) { b.Auto = true; b.Braked = false; b.Spine.Sas = true; UI.Note($"Spinning up to {b.TargetG:0.00} g with the ring's RCS (the spine's SAS holds it still)", 3); }
                else Bearings.StopAuto(b);
                break;
            case "braked": b.Braked = v > .5; if (b.Braked) Bearings.StopAuto(b); break;
            case "target_g": b.TargetG = Math.Clamp(v, 0, 3); e.SetNum("target_g", b.TargetG); break;
        }
    }
    public override string UiText(BlockEntity e, string key)
    {
        if (Mine(e.Pos) is not { } b) return key is "state" ? "Not engaged" : "";
        double w = b.RingSpin, g = w * w * b.FloorR / PlanetBody.G0;
        switch (key)
        {
            case "state": return $"{(b.Braked ? "BRAKED" : "FREE")}: ring {Pilot.Rpm(w):0.00} rpm, {g:0.00} g at its floor; spine {Pilot.Rpm(b.Spine.AngVel.Len):0.000} rpm";
            case "auto_text": return b.Auto ? "STOP SPIN-UP" : "SPIN UP";
            case "brake_text": return b.Braked ? "BRAKED (CLICK: FREE)" : "FREE (CLICK: BRAKE)";
            case "auto_status":
                double want = b.TargetSpin;
                if (!b.Auto) return $"Target {b.TargetG:0.00} g: {Pilot.Rpm(want):0.00} rpm, rim {want * b.Ring.Ring.Rout:0} m/s";
                if (Math.Abs(b.LastTau) < 1) return "No push about the axis: the ring needs RCS thrusters (and propellant) to spin up";
                double left = b.Ia * Math.Abs(want - w) / Math.Abs(b.LastTau);
                return $"Spinning {(want > w ? "up" : "down")} to {b.TargetG:0.00} g: {Math.Abs(b.LastTau) / 1000:0} kN m, about {Time(left)} left";
            case "balance": return "Balanced: the ring's centre of mass is held on its axis, wherever its load is (no shaking, no wobble)";
            case "balance2": return "";
        }
        return null;
    }
    static string Time(double s) => s < 120 ? $"{s:0} s" : s < 7200 ? $"{s / 60:0} min" : s < 172800 ? $"{s / 3600:0.0} h" : $"{s / 86400:0.0} days";
    public override string Describe(BlockEntity e)
    {
        var p = e.Pos; if (Mine(p) is not { } b) return "RING BEARING: NOT ENGAGED (RIGHT CLICK)";
        return $"RING BEARING: {(b.Braked ? "BRAKED" : "FREE")}{(b.Auto ? " SPINNING UP" : "")}  RING {Pilot.Rpm(b.RingSpin):0.00} RPM ({b.RingSpin * b.RingSpin * b.FloorR / PlanetBody.G0:0.00} G)  SPINE {Pilot.Rpm(b.Spine.AngVel.Len):0.00} RPM";
    }
}
