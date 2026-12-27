namespace CubePlanet;

/// <summary>
/// Propellers and fins (VESSELS.md section 48): parts that push on the air or water they are in, by the same rules wherever they are.
/// <list type="bullet">
/// <item>A propeller turns its network's power into thrust through its disk by momentum theory: P = T (V/2 + sqrt(V^2/4 + T / 2 rho A)),
/// V its speed through the medium along its push, at <see cref="Eta"/> of the power (<see cref="EtaBack"/> backing). Standing still it
/// gives (2 rho A P^2)^(1/3): 1,000 kg/m^3 of water against 1.2 of air, about 9.4 times the thrust for the same power. In the vacuum
/// nothing.</item>
/// <item>A fin is a flat plate: the flow meeting it at an angle a lifts it across the flow by 1/2 rho v^2 S CL and holds it back by
/// 1/2 rho v^2 S CD (<see cref="Coeffs"/>): CL = 2 pi A / (A + 2) a up to <see cref="Stall"/>, CD = 0.02 + CL^2 / (pi A 0.8) (the
/// longer the wing the less its lift costs); past the stall toward a flat plate's (1.2 sin a, pushed along its normal). A keel in
/// water, a wing in air: the same block. Fins side by side in one plane are one wing (<see cref="Panels"/>): its aspect A the span
/// squared over its area, the span across the flow; a wing whose root is against the vessel twice that (the vessel's side a mirror:
/// the air cannot go round that end).</item>
/// <item>A control fin (deflect) turns about its hinge (the block's up) to give the torque asked for: the pilot's (full over, the way that
/// turns the vessel as asked: worked out from where it is, as the RCS picks thrusters) or, with nothing pressed, the SAS's (enough to
/// brake the turning, shared between the control fins). It moves at <see cref="Rate"/>. Standing still a boat's rudder still turns, for
/// a flow along its propellers' push.</item>
/// </list>
/// </summary>
public static class Propulsion
{
    /// <summary>Share of a propeller's power that becomes thrust (its figure of merit), going ahead and backing.</summary>
    public const double Eta = .75, EtaBack = .5;
    /// <summary>A fin's stall angle (rad) and a control fin's turning speed (rad/s). (A fin behind a propeller is in its wash: 1.5 x its induced
    /// speed, sqrt(V^2/4 + T / 2 rho A) - V/2, faster.) The pilot turns a control fin at most to the stall.</summary>
    public const double Stall = .3, Rate = 1.2;
    /// <summary>A propeller's blades at full power (rad/s, drawn).</summary>
    public const double Spin = 40;
    /// <summary>The control fins' SAS: the time (s) it asks them to turn the vessel to the spin it wants in (all of them together), and how fast
    /// a fin's trim follows what it is asked for (per s): a plane's tail holds it steady against a strong pull, so they ask for a lot.</summary>
    const double SasP = .1, SasI = 3;

    public sealed class PropCell { public int X, Y, Z; public VesselPart.PropDef D; public V3 Dir, At; public double Thrust;
        /// <summary>Its wash: the speed it throws the air or water back at (just behind it: 1.5 x the induced speed through its disk), the way it goes (local).</summary>
        public double Wash; public V3 WashDir; }
    public sealed class FinCell
    {
        public int X, Y, Z; public VesselPart.FinDef D; public V3 N, Hinge, At; public double Force;
        /// <summary>Its wing (Panels): the plate's two axes (local) and the wing's aspect with its span along each.</summary>
        public V3 A1, A2; public double Asp1 = 1, Asp2 = 1;
        /// <summary>The angle the flow met it at last step (rad) and its speed (m/s): the HUD's stall warning.</summary>
        public double Aoa, Speed;
        /// <summary>The force on it last step (world, N).</summary>
        public V3 Fw;
        /// <summary>A control fin's trim (share of its full turn): what the SAS has found it must hold it at (a nose-heavy plane's elevators
        /// up a little), built up over seconds.</summary>
        public double Trim;
    }

    /// <summary>A block's north (its front) and up in the vessel's frame: its facing turned first (up / down tilts, then quarter turns),
    /// then its way up (BlockOrient), then a ring cell's own axes.</summary>
    public static (V3 north, V3 up) Axes(Vessel v, int x, int y, int z, int id, int st) => (Turned(v, x, y, z, id, st, new V3(0, 0, -1)), Turned(v, x, y, z, id, st, new V3(0, 1, 0)));
    /// <summary>A fin's normal and hinge in the vessel's frame (FinDef: in the block's own); the hinge as its moving part turns about it
    /// (MovingParts.WorldAxis: pointing the positive way in the block's cell), so the fin turns in the picture as it does in the physics.</summary>
    public static (V3 normal, V3 hinge) FinAxes(Vessel v, int x, int y, int z, int id, int st, VesselPart.FinDef d) => (Turned(v, x, y, z, id, st, d.Normal), Turned(v, x, y, z, id, st, d.Hinge, true));
    /// <summary>A direction in a block's own frame (b) in the vessel's frame (as a moving part's axis: pointing the positive way in its cell).</summary>
    public static V3 Turned(Vessel v, int x, int y, int z, int id, int st, V3 b, bool axis = false)
    {
        var d = DEFS[id]; var f = d?.Rotation != "none" ? d?.State.Find("facing") : null; string fs = f == null ? "north" : f.Values[f.Index((uint)st)];
        int ups = fs switch { "up" => 1, "down" => 3, _ => 0 }, turns = fs switch { "east" => 1, "south" => 2, "west" => 3, _ => 0 }, o = BlockOrient.Of(st);
        V3 T(V3 a)
        {
            for (int i = 0; i < ups; i++) a = new V3(a.X, -a.Z, a.Y);
            for (int i = 0; i < turns; i++) a = new V3(-a.Z, a.Y, a.X);
            return BlockOrient.Turn(o, a);
        }
        V3 c = T(b); if (axis) c = MovingParts.WorldAxis(c);
        return v.CellDir(x, y, z, c);
    }

    /// <summary>Wings: fins side by side (neighbours, their normals the same way and the step between them in their plate) are one wing.
    /// Its span across the flow decides its aspect (Apply): along each of its plate's two axes the wing's length there squared over its
    /// blocks, twice that for each end against another block of the vessel (a wing's root on the fuselage: the air cannot spill round it).</summary>
    public static void Panels(Vessel v, List<FinCell> fins)
    {
        var at = new Dictionary<long, int>(); for (int i = 0; i < fins.Count; i++) at[Vessel.CellKey(fins[i].X, fins[i].Y, fins[i].Z)] = i;
        var seen = new bool[fins.Count]; var q = new Queue<int>(); var mine = new List<int>();
        for (int s = 0; s < fins.Count; s++)
        {
            if (seen[s]) continue; seen[s] = true; q.Enqueue(s); mine.Clear(); V3 n = fins[s].N;
            while (q.Count > 0)
            {
                int i = q.Dequeue(); mine.Add(i); var c = fins[i];
                for (int k = 0; k < 6; k++)
                {
                    if (Math.Abs(DX[k] * n.X + DY[k] * n.Y + DZ[k] * n.Z) > .1) continue; // (a step across its plate: another wing over it)
                    if (at.TryGetValue(Vessel.CellKey(c.X + DX[k], c.Y + DY[k], c.Z + DZ[k]), out int j) && !seen[j] && Math.Abs(M.Dot(fins[j].N, n)) > .99) { seen[j] = true; q.Enqueue(j); }
                }
            }
            // its plate's two axes: the cell axes least along its normal
            int ax0 = Math.Abs(n.X) >= Math.Abs(n.Y) && Math.Abs(n.X) >= Math.Abs(n.Z) ? 0 : Math.Abs(n.Y) >= Math.Abs(n.Z) ? 1 : 2, a1 = ax0 == 0 ? 1 : 0, a2 = ax0 == 2 ? 1 : 2;
            int C(FinCell f, int a) => a == 0 ? f.X : a == 1 ? f.Y : f.Z;
            var set = new HashSet<long>(mine.Select(i => Vessel.CellKey(fins[i].X, fins[i].Y, fins[i].Z)));
            double Asp(int a)
            {
                int lo = mine.Min(i => C(fins[i], a)), hi = mine.Max(i => C(fins[i], a)); double ends = 1;
                foreach (int e in new[] { -1, 1 })
                    foreach (int i in mine)
                    {
                        var f = fins[i]; if (C(f, a) != (e < 0 ? lo : hi)) continue;
                        int nx = f.X + (a == 0 ? e : 0), ny = f.Y + (a == 1 ? e : 0), nz = f.Z + (a == 2 ? e : 0);
                        if (v.Get(nx, ny, nz) != 0 && !set.Contains(Vessel.CellKey(nx, ny, nz))) { ends++; break; }
                    }
                double span = hi - lo + 1; return span * span * ends / mine.Count;
            }
            double s1 = Asp(a1), s2 = Asp(a2); V3 A(int a) => a == 0 ? new V3(1, 0, 0) : a == 1 ? new V3(0, 1, 0) : new V3(0, 0, 1);
            foreach (int i in mine) { var f = fins[i]; f.A1 = A(a1); f.A2 = A(a2); f.Asp1 = s1 * f.D.Aspect; f.Asp2 = s2 * f.D.Aspect; }
        }
    }
    /// <summary>A fin's wing's aspect for a flow u (world): its span the way across the flow in its plate.</summary>
    static double AspectFor(Vessel v, FinCell f, V3 u, V3 nW)
    {
        V3 s = M.Cross(nW, u); double sl = s.Len; if (sl < 1e-6) return Math.Max(f.Asp1, f.Asp2);
        s = s / sl; double c1 = M.Dot(s, v.DirToWorld(f.A1)), c2 = M.Dot(s, v.DirToWorld(f.A2));
        return Math.Clamp(c1 * c1 * f.Asp1 + c2 * c2 * f.Asp2, .1, 30);
    }

    /// <summary>Thrust (N) of a propeller of disk area A (m^2) given power P (W) moving at V (m/s, >= 0) along its push through rho.</summary>
    public static double Thrust(double P, double V, double rho, double A)
    {
        if (P <= 0 || rho <= 0 || A <= 0) return 0;
        double t0 = Math.Pow(2 * rho * A * P * P, 1 / 3.0); if (V <= 1e-6) return t0;
        double lo = 0, hi = t0;
        for (int i = 0; i < 40; i++) { double m = (lo + hi) * .5; if (m * (V / 2 + Math.Sqrt(V * V / 4 + m / (2 * rho * A))) > P) hi = m; else lo = m; }
        return lo;
    }

    /// <summary>A fin's skin friction (its drag edge on) and how far short of an ideal wing its lift's drag falls (Oswald's e).</summary>
    public const double Cd0 = .02, Oswald = .8;
    /// <summary>A fin's lift and drag coefficients at angle of attack a (rad, 0..pi/2) for an aspect ratio: a wing's up to the stall,
    /// then over the next 20 degrees toward a flat plate's (1.2 sin a along its normal: lift 1.2 sin a cos a, drag 1.2 sin^2 a).</summary>
    public static (double cl, double cd) Coeffs(double a, double aspect)
    {
        double slope = 2 * Math.PI * aspect / (aspect + 2), k = Math.PI * aspect * Oswald;
        if (a <= Stall) { double cl = slope * a; return (cl, Cd0 + cl * cl / k); }
        double w = Math.Max(0, 1 - (a - Stall) / .35), cls = slope * Stall, sa = Math.Sin(a);
        return (w * cls + (1 - w) * 1.2 * sa * Math.Cos(a), w * (Cd0 + cls * cls / k) + (1 - w) * (Cd0 + 1.2 * sa * sa));
    }
    /// <summary>The angle (rad, 0..pi/2) a flow u meets a plate of normal n at.</summary>
    public static double Aoa(V3 u, V3 n) { double s = u.Len; return s < 1e-9 ? 0 : Math.Asin(Math.Min(1, Math.Abs(M.Dot(u, n)) / s)); }
    /// <summary>The force on a fin (world, N) moving at u through a medium of density rho, its normal n (unit, world): lift across the flow
    /// (the way the plate turns it), drag against it.</summary>
    public static V3 FinForce(V3 u, V3 n, double rho, double area, double aspect)
    {
        double s = u.Len; if (s < 1e-4 || rho <= 0) return new V3();
        V3 uh = u / s; double un = M.Dot(uh, n); var (cl, cd) = Coeffs(Math.Asin(Math.Min(1, Math.Abs(un))), aspect);
        V3 L = n * -Math.Sign(un) + uh * Math.Abs(un); double ll = L.Len; // (the plate's side away from the flow, square to it: |L| = cos a)
        double q = .5 * rho * s * s * area;
        return (ll > 1e-9 ? L * (q * cl / ll) : new V3()) - uh * (q * cd);
    }

    /// <summary>Density at a local point of the vessel (its share in a liquid it floats in, the rest the air's).</summary>
    internal static double Rho(Vessel v, V3 local, double rhoAir)
    {
        var s = v.Hydro; if (s is not { InLiquid: true }) return rhoAir;
        double sub = Math.Clamp(s.Level - M.Dot(local, s.UpL) + .5, 0, 1); return sub * s.Rho + (1 - sub) * rhoAir;
    }

    /// <summary>One step of the vessel's propellers and fins: forces and torques (world, about the centre of mass) added to F and T.</summary>
    public static void Apply(Vessel v, VesselPhysics.Info inf, V3 comW, double rhoAir, double h, double[,] Iw, ref V3 F, ref V3 T)
    {
        if (inf.Props.Count == 0 && inf.Fins.Count == 0) return;
        V3 w = v.AngVel; double thr = Math.Clamp(v.Throttle, -1, 1), m = Math.Max(v.Mass, 1); V3 push = new();
        foreach (var p in inf.Props)
        {
            var e = v.Entity(p.X, p.Y, p.Z); double powered = e?.Num("powered") ?? 0;
            V3 dirW = v.DirToWorld(p.Dir), atW = v.ToWorld(p.At); push += dirW;
            double P = p.D.Power * WaterMachines.JoulesPerE * Math.Abs(thr) * powered * (thr >= 0 ? Eta : EtaBack), tn = 0;
            if (P > 0)
            {
                V3 u = v.Vel + M.Cross(w, atW - comW); double rho = Rho(v, p.At, rhoAir); if (rho == rhoAir) u -= VesselPhysics.AirVel;
                double V = Math.Max(0, M.Dot(u, dirW) * Math.Sign(thr)); tn = Thrust(P, V, rho, p.D.Area);
                p.Wash = 1.5 * (Math.Sqrt(V * V / 4 + tn / (2 * rho * p.D.Area)) - V / 2); p.WashDir = p.Dir * -Math.Sign(thr); // (close behind it: 1.5 x the induced speed, 2 x far back)
            }
            else p.Wash = 0;
            V3 f = dirW * (tn * Math.Sign(thr)); F += f; T += M.Cross(atW - comW, f); p.Thrust = tn * Math.Sign(thr);
            if (e != null) { double a = e.Num("angle") + Math.Sign(thr) * Math.Abs(thr) * powered * Spin * h; e.SetNum("angle", a % (2 * Math.PI)); }
        }
        // what the control fins are asked for: the pilot's turn, else the SAS's
        V3 cmdL = new(v.Pitch, v.Roll, v.Yaw), cmdW = v.DirToWorld(cmdL); bool pilot = cmdL.Len2 > 1e-9;
        V3? want = null; int controls = 0; foreach (var fn in inf.Fins) if (fn.D.Deflect > 0) controls++;
        if (pilot || !v.Sas || v.HoldSpin) v.FinHold = null;
        if (!v.Sas) foreach (var fn in inf.Fins) fn.Trim = 0;
        if (!pilot && v.Sas && controls > 0) want = Mul(Iw, SasSpin(v, comW, h) - w) * (1 / (SasP * controls));
        foreach (var fn in inf.Fins)
        {
            V3 atW = v.ToWorld(fn.At), r = atW - comW, u = v.Vel + M.Cross(w, r) - (Rho(v, fn.At, rhoAir) == rhoAir ? VesselPhysics.AirVel : new V3()), nW = v.DirToWorld(fn.N), hW = v.DirToWorld(fn.Hinge);
            // in a propeller's wash (behind it, within its disk and half a block): the flow there is that much faster (a boat steers
            // with its rudder in the wash at any speed, a plane's tail in its propeller's)
            foreach (var p in inf.Props)
            {
                if (p.Wash <= 0) continue; V3 rel = fn.At - p.At; double a = M.Dot(rel, p.WashDir);
                if (a > 0 && a < 4 * p.D.Diameter + 2 && (rel - p.WashDir * a).Len <= p.D.Diameter / 2 + .5) u -= v.DirToWorld(p.WashDir) * p.Wash;
            }
            double rho = Rho(v, fn.At, rhoAir), area = fn.D.Area, asp = AspectFor(v, fn, u, nW), delta = 0;
            fn.Aoa = Aoa(u, nW); fn.Speed = u.Len;
            if (fn.D.Deflect > 0)
            {
                var e = v.Entity(fn.X, fn.Y, fn.Z); delta = e?.Num("angle") ?? 0; double dmax = fn.D.Deflect * Math.PI / 180, target = 0;
                V3 uc = u.Len > .3 ? u : push.Len2 > 1e-9 ? M.Nrm(push) * .3 : u; // (standing still: a flow along the propellers' push)
                V3 tP = M.Cross(r, FinForce(uc, M.Rot(nW, hW, dmax), rho, area, asp)), tM = M.Cross(r, FinForce(uc, M.Rot(nW, hW, -dmax), rho, area, asp)), td = tP - tM;
                if (td.Len2 > 1e-12)
                {
                    if (pilot)
                    {   // as far as turns the vessel most the way asked, the flow it meets as it is (past the stall: more drag, less turn), in
                        // proportion to how much of its turn is that way
                        V3 c = cmdW / cmdW.Len, t0 = M.Cross(r, FinForce(uc, nW, rho, area, asp)); double best = 0, bestD = 0;
                        for (int i = -4; i <= 4; i++)
                        {
                            if (i == 0) continue; double d = dmax * i / 4, sc = M.Dot(M.Cross(r, FinForce(uc, M.Rot(nW, hW, d), rho, area, asp)) - t0, c);
                            if (sc > best) { best = sc; bestD = d; }
                        }
                        target = bestD * Math.Min(1, 2 * Math.Abs(M.Dot(td / td.Len, c))) * Math.Min(1, cmdW.Len);
                    }
                    else if (want is V3 wt)
                    {   // on top of what it does undeflected (a plane's tail keeps it pointing into the wind), and its trim built up from it
                        double k = 2 * M.Dot(wt, td) / td.Len2; fn.Trim = Math.Clamp(fn.Trim + k * h * SasI, -1, 1);
                        target = Math.Clamp(fn.Trim + k, -1, 1) * dmax;
                    }
                }
                delta += Math.Clamp(target - delta, -Rate * h, Rate * h);
                e?.SetNum("angle", delta);
            }
            V3 f = FinForce(u, delta != 0 ? M.Rot(nW, hW, delta) : nW, rho, area, asp);
            // (all its fins together at most half the speed across them in a step: a light craft's fins slamming into the water would throw it back)
            double un = Math.Abs(M.Dot(u, nW)), lim = .5 * m * un / (h * inf.Fins.Count); if (f.Len > lim && lim > 0) f = f * (lim / f.Len);
            F += f; T += M.Cross(r, f); fn.Force = f.Len; fn.Fw = f;
        }
    }
    /// <summary>How fast the SAS would have a vessel with control fins turn (world, rad/s): in HoldSpin mode its spin; else back toward the
    /// tilt it had when the controls were let go (its pitch and bank: a plane flies on level, or climbs on as it was), taking a second and a
    /// half, and about the vertical as fast as its course turns (its nose follows where it goes: a banked plane turns, a boat stops turning),
    /// as far as it goes where its nose points (cos^2 of the angle between: a craft drifting sideways or backing holds its heading).</summary>
    internal static V3 SasSpin(Vessel v, V3 comW, double h)
    {
        if (v.HoldSpin) return v.DirToWorld(v.SpinL);
        V3 g = VesselPhysics.GravityAt(comW), up = g.Len2 > 1e-12 ? g / -g.Len : M.Nrm(comW), w = v.AngVel;
        V3 upL = new(M.Dot(up, v.Ex), M.Dot(up, v.Ey), M.Dot(up, v.Ez)); // (the way up in its own frame: its tilt, blind to its course)
        if (v.FinHold is not V3 want) { v.FinHold = upL; return up * M.Dot(w, up); }
        V3 tilt = v.DirToWorld(M.Cross(want, upL)) / 1.5; if (tilt.Len > .3) tilt = tilt * (.3 / tilt.Len); // (turning it so up is where it was)
        // its course's turning: the sideways push on it (along the ground) over its speed there
        V3 vh = v.Vel - up * M.Dot(v.Vel, up), ah = v.Accel - up * M.Dot(v.Accel, up); double s2 = vh.Len2;
        double course = s2 > 9 ? M.Dot(M.Cross(vh, ah), up) / s2 : 0;
        if (course != 0 && Nose(v) is V3 nl)
        {
            V3 nw = v.DirToWorld(nl); nw -= up * M.Dot(nw, up); double c = nw.Len2 > 1e-6 ? Math.Max(0, M.Dot(vh, nw) / Math.Sqrt(s2 * nw.Len2)) : 0;
            course *= c * c;
        }
        return tilt + up * (course + v.FinTurn);
    }
    /// <summary>Where the vessel's nose points (its frame): its command seat's front (a helm's) or top (a rocket's pod); null without one.</summary>
    internal static V3? Nose(Vessel v)
    {
        if (VesselPhysics.Get(v).Pod is not var (x, y, z)) return null; int id = v.Get(x, y, z); if (id <= 0 || DEFS[id]?.Vessel is not { } p) return null;
        var (n, up) = Axes(v, x, y, z, id, v.StateAt(x, y, z)); return p.NoseForward ? n : up;
    }
    internal static V3 Mul(double[,] A, V3 x) => new(A[0, 0] * x.X + A[0, 1] * x.Y + A[0, 2] * x.Z, A[1, 0] * x.X + A[1, 1] * x.Y + A[1, 2] * x.Z, A[2, 0] * x.X + A[2, 1] * x.Y + A[2, 2] * x.Z);
}

/// <summary>A propeller (<see cref="Propulsion"/>): it asks its network for its power at the throttle (ahead or backing) and is powered as
/// far as it gets it.</summary>
public sealed class PropellerBehavior : BlockBehavior, IEnergyMachine
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    static double Want(BlockEntity e) => e.Pos.V != 0 && e.Pos.Vessel is { } v && DEFS[e.BlockId]?.Vessel?.Prop is { } d ? d.Power * Math.Min(1, Math.Abs(v.Throttle)) : 0;
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p) { double w = Want(e); if (w > 0) p.Demand = w * dt; }
    public void Settle(BlockEntity e, double dt, double made, double got) { double w = Want(e); e.SetNum("powered", w > 0 ? Math.Clamp(got / (w * dt), 0, 1) : 0); }
    public override void OnTick(BlockEntity e, double dt) { if (!EnergyNet.NetOf.ContainsKey(e.Pos.Key)) e.SetNum("powered", 0); }
    public override string Describe(BlockEntity e)
    {
        var d = DEFS[e.BlockId]?.Vessel?.Prop; double w = Want(e);
        return $"PROPELLER: {(w > 0 ? $"TURNING, POWERED {e.Num("powered") * 100:0} %" : "STOPPED")}  NEEDS {Units.P(d?.Power ?? 0)} AT FULL THROTTLE, {d?.Diameter ?? 0:0.0} M ACROSS";
    }
}

/// <summary>A control fin (a rudder, an elevator): its block entity keeps how far it is turned ("angle", rad), drawn by its moving part.</summary>
public sealed class ControlFinBehavior : BlockBehavior
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override string Describe(BlockEntity e) => $"CONTROL FIN: TURNED {e.Num("angle") * 180 / Math.PI:+0;-0;0} DEGREES (AT MOST {DEFS[e.BlockId]?.Vessel?.Fin?.Deflect ?? 0:0})";
}
