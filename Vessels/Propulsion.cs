namespace CubePlanet;

/// <summary>
/// Propellers and fins (VESSELS.md section 48): parts that push on the air or water they are in, by the same rules wherever they are.
/// <list type="bullet">
/// <item>A propeller turns its network's power into thrust through its disk by momentum theory: P = T (V/2 + sqrt(V^2/4 + T / 2 rho A)),
/// V its speed through the medium along its push, at <see cref="Eta"/> of the power (<see cref="EtaBack"/> backing). Standing still it
/// gives (2 rho A P^2)^(1/3): 1,000 kg/m^3 of water against 1.2 of air, about 9.4 times the thrust for the same power. In the vacuum
/// nothing.</item>
/// <item>A fin is a flat plate (its normal along its north): the flow it meets at an angle a pushes it along its normal by
/// 1/2 rho v^2 S CN(a), CN = 2 pi A / (A + 2) a up to <see cref="Stall"/>, then falling toward a flat plate's 1.2 sin a; and skin
/// friction along the flow. A keel in water, a wing in air: the same block.</item>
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

    public sealed class PropCell { public int X, Y, Z; public VesselPart.PropDef D; public V3 Dir, At; public double Thrust;
        /// <summary>Its wash: the speed it throws the air or water back at (just behind it: 1.5 x the induced speed through its disk), the way it goes (local).</summary>
        public double Wash; public V3 WashDir; }
    public sealed class FinCell { public int X, Y, Z; public VesselPart.FinDef D; public V3 N, Hinge, At; public double Force; }

    /// <summary>A block's north (its front) and up in the vessel's frame: its facing turned first (up / down tilts, then quarter turns),
    /// then its way up (BlockOrient), then a ring cell's own axes.</summary>
    public static (V3 north, V3 up) Axes(Vessel v, int x, int y, int z, int id, int st) { var (n, u, _) = Axes3(v, x, y, z, id, st); return (n, u); }
    /// <summary>Axes, and a control fin's hinge: its up as its moving part turns about it (MovingParts.WorldAxis: pointing the positive way
    /// in the block's cell), so the fin turns in the picture as it does in the physics.</summary>
    public static (V3 north, V3 up, V3 hinge) Axes3(Vessel v, int x, int y, int z, int id, int st)
    {
        var d = DEFS[id]; var f = d?.Rotation != "none" ? d?.State.Find("facing") : null; string fs = f == null ? "north" : f.Values[f.Index((uint)st)];
        int ups = fs switch { "up" => 1, "down" => 3, _ => 0 }, turns = fs switch { "east" => 1, "south" => 2, "west" => 3, _ => 0 }, o = BlockOrient.Of(st);
        V3 T(V3 a)
        {
            for (int i = 0; i < ups; i++) a = new V3(a.X, -a.Z, a.Y);
            for (int i = 0; i < turns; i++) a = new V3(-a.Z, a.Y, a.X);
            return BlockOrient.Turn(o, a);
        }
        V3 n = T(new V3(0, 0, -1)), u = T(new V3(0, 1, 0)), hg = MovingParts.WorldAxis(u);
        return (v.CellDir(x, y, z, n), v.CellDir(x, y, z, u), v.CellDir(x, y, z, hg));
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

    /// <summary>A fin's normal force coefficient at angle of attack a (rad, 0..pi/2) for an aspect ratio.</summary>
    public static double Cn(double a, double aspect)
    {
        double slope = 2 * Math.PI * aspect / (aspect + 2);
        if (a <= Stall) return slope * a;
        return 1.2 * Math.Sin(a) + (slope * Stall - 1.2 * Math.Sin(Stall)) * Math.Max(0, 1 - (a - Stall) / .35);
    }
    /// <summary>The force on a fin (world, N) moving at u through a medium of density rho, its normal n (unit, world).</summary>
    public static V3 FinForce(V3 u, V3 n, double rho, double area, double aspect)
    {
        double s = u.Len; if (s < 1e-4 || rho <= 0) return new V3();
        double un = M.Dot(u, n), a = Math.Asin(Math.Min(1, Math.Abs(un) / s));
        return n * (-Math.Sign(un) * .5 * rho * s * s * area * Cn(a, aspect)) - u * (.5 * rho * s * area * .02);
    }

    /// <summary>Density at a local point of the vessel (its share in a liquid it floats in, the rest the air's).</summary>
    static double Rho(Vessel v, V3 local, double rhoAir)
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
                V3 u = v.Vel + M.Cross(w, atW - comW); double rho = Rho(v, p.At, rhoAir);
                double V = Math.Max(0, M.Dot(u, dirW) * Math.Sign(thr)); tn = Thrust(P, V, rho, p.D.Area);
                p.Wash = 1.5 * (Math.Sqrt(V * V / 4 + tn / (2 * rho * p.D.Area)) - V / 2); p.WashDir = p.Dir * -Math.Sign(thr); // (close behind it: 1.5 x the induced speed, 2 x far back)
            }
            else p.Wash = 0;
            V3 f = dirW * (tn * Math.Sign(thr)); F += f; T += M.Cross(atW - comW, f); p.Thrust = tn * Math.Sign(thr);
            if (e != null) { double a = e.Num("angle") + Math.Sign(thr) * Math.Abs(thr) * powered * Spin * h; e.SetNum("angle", a % (2 * Math.PI)); }
        }
        // what the control fins are asked for: the pilot's turn, else the SAS's braking
        V3 cmdL = new(v.Pitch, v.Roll, v.Yaw), cmdW = v.DirToWorld(cmdL); bool pilot = cmdL.Len2 > 1e-9;
        V3? want = null; int controls = 0; foreach (var fn in inf.Fins) if (fn.D.Deflect > 0) controls++;
        if (!pilot && v.Sas && controls > 0) { V3 hold = v.HoldSpin ? v.DirToWorld(v.SpinL) : new V3(); want = Mul(Iw, hold - w) * (1 / (.3 * controls)); }
        foreach (var fn in inf.Fins)
        {
            V3 atW = v.ToWorld(fn.At), r = atW - comW, u = v.Vel + M.Cross(w, r), nW = v.DirToWorld(fn.N), hW = v.DirToWorld(fn.Hinge);
            // in a propeller's wash (behind it, within its disk and half a block): the flow there is that much faster (a boat steers
            // with its rudder in the wash at any speed, a plane's tail in its propeller's)
            foreach (var p in inf.Props)
            {
                if (p.Wash <= 0) continue; V3 rel = fn.At - p.At; double a = M.Dot(rel, p.WashDir);
                if (a > 0 && a < 4 * p.D.Diameter + 2 && (rel - p.WashDir * a).Len <= p.D.Diameter / 2 + .5) u -= v.DirToWorld(p.WashDir) * p.Wash;
            }
            double rho = Rho(v, fn.At, rhoAir), area = fn.D.Area, asp = fn.D.Aspect, delta = 0;
            if (fn.D.Deflect > 0)
            {
                var e = v.Entity(fn.X, fn.Y, fn.Z); delta = e?.Num("angle") ?? 0; double dmax = fn.D.Deflect * Math.PI / 180, target = 0;
                V3 uc = u.Len > .3 ? u : push.Len2 > 1e-9 ? M.Nrm(push) * .3 : u; // (standing still: a flow along the propellers' push)
                V3 tP = M.Cross(r, FinForce(uc, M.Rot(nW, hW, dmax), rho, area, asp)), tM = M.Cross(r, FinForce(uc, M.Rot(nW, hW, -dmax), rho, area, asp)), td = tP - tM;
                if (td.Len2 > 1e-12)
                {
                    if (pilot) target = Math.Min(dmax, Stall) * Math.Clamp(2 * M.Dot(td / td.Len, cmdW / cmdW.Len), -1, 1) * Math.Min(1, cmdW.Len); // (never past the stall: more drag, no more turn)
                    else if (want is V3 wt) { V3 t0 = M.Cross(r, FinForce(uc, nW, rho, area, asp)); target = Math.Clamp(2 * M.Dot(wt - t0, td) / td.Len2, -1, 1) * dmax; }
                }
                delta += Math.Clamp(target - delta, -Rate * h, Rate * h);
                e?.SetNum("angle", delta);
            }
            V3 f = FinForce(u, delta != 0 ? M.Rot(nW, hW, delta) : nW, rho, area, asp);
            // (at most half the speed across the fin in a step: a light craft's fin slamming into the water would throw it back)
            double un = Math.Abs(M.Dot(u, nW)), lim = .5 * m * un / h; if (f.Len > lim && lim > 0) f = f * (lim / f.Len);
            F += f; T += M.Cross(r, f); fn.Force = f.Len;
        }
    }
    static V3 Mul(double[,] A, V3 x) => new(A[0, 0] * x.X + A[0, 1] * x.Y + A[0, 2] * x.Z, A[1, 0] * x.X + A[1, 1] * x.Y + A[1, 2] * x.Z, A[2, 0] * x.X + A[2, 1] * x.Y + A[2, 2] * x.Z);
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
        return $"PROPELLER: {(w > 0 ? $"TURNING, POWERED {e.Num("powered") * 100:0} %" : "STOPPED")}  NEEDS {d?.Power ?? 0:0} E/S ({(d?.Power ?? 0) * WaterMachines.JoulesPerE / 1000:0} KW) AT FULL THROTTLE, {d?.Diameter ?? 0:0.0} M ACROSS";
    }
}

/// <summary>A control fin (a rudder, an elevator): its block entity keeps how far it is turned ("angle", rad), drawn by its moving part.</summary>
public sealed class ControlFinBehavior : BlockBehavior
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override string Describe(BlockEntity e) => $"CONTROL FIN: TURNED {e.Num("angle") * 180 / Math.PI:+0;-0;0} DEGREES (AT MOST {DEFS[e.BlockId]?.Vessel?.Fin?.Deflect ?? 0:0})";
}
