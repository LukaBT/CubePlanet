namespace CubePlanet;

/// <summary>
/// Wheels (VESSELS.md section 50): parts that roll on whatever is under them, the planet's blocks or another vessel's, by the same rules on
/// any vessel (a car, a plane's undercarriage, a cart).
/// <list type="bullet">
/// <item>Its tyre reaches <see cref="VesselPart.WheelDef.Radius"/> from its hub (the block's middle) along its down. What it finds there presses
/// its spring in: the spring pushes back by load g / (travel / 3) per metre (its load rating presses it a third of the way in), damped
/// to half of critical for what it carries (<see cref="Zeta"/>), solved as a soft constraint (stable whatever the step or the mass on it).
/// Pressed past its travel it bottoms out: hard, like any block. Its tyre's bottom corners are not the vessel's corners while it stands on
/// it (they would scrape); its other corners are.</item>
/// <item>Its tyre grips: across it, it does not slide; along it, it rolls, held back by its rolling resistance (<see cref="Crr"/> of its load)
/// and its brake (its torque over its radius), pushed by its motor (its torque over its radius, at most its power over its speed:
/// <see cref="MotorEta"/> of what its network gives it). All of it together at most its grip times its load: past that it skids.</item>
/// <item>It brakes when its pilot brakes (B), and holds on its own at a standstill with the throttle at zero (it doesn't roll away
/// parked on a slope).</item>
/// <item>A wheel that steers turns, as the pilot asks (A / D), the way that turns the vessel that way, worked out from where it is (a car's
/// front wheels one way, back wheels the other, a plane's nose wheel), no further than its tyre can hold at its speed, nor than
/// would tip it over (its wheels' spread against the height of its centre of mass).</item>
/// <item>It turns in the picture as it rolls (its block entity: "angle" its steering, "angle2" how far it has rolled).</item>
/// </list>
/// </summary>
public static class WheelPhysics
{
    /// <summary>A spring's damping (of critical), a tyre's rolling resistance (of its load), its motor's efficiency, how fast it steers (rad/s),
    /// and the speed (m/s) under which a vessel with the throttle at zero holds its brakes on.</summary>
    public const double Zeta = .5, Crr = .015, MotorEta = .9, SteerRate = 1.5, HoldBelow = .3;

    public sealed class WheelCell
    {
        public int X, Y, Z; public long Key; public VesselPart.WheelDef D;
        /// <summary>In the vessel's frame: its hub, its down (its spring), its front (where its motor drives it: its north), the axis it steers
        /// about and the one it rolls about (as their moving parts turn: pointing the positive way in its cell).</summary>
        public V3 At, Down, Front, SteerAxis, RollAxis;
        /// <summary>Last step: standing on its tyre (its down within 60 degrees of the ground's), touching, skidding; its load (N) and how far
        /// its spring is in (m).</summary>
        public bool Upright, Touch, Skid; public double Load, Compress;
    }

    public static WheelCell Make(Vessel v, int x, int y, int z, int id, int st, VesselPart.WheelDef d) => new()
    {
        X = x, Y = y, Z = z, Key = Vessel.CellKey(x, y, z), D = d, At = v.Point(x + .5, y + .5, z + .5),
        Down = Propulsion.Turned(v, x, y, z, id, st, new V3(0, -1, 0)), Front = Propulsion.Turned(v, x, y, z, id, st, new V3(0, 0, -1)),
        SteerAxis = Propulsion.Turned(v, x, y, z, id, st, new V3(0, 1, 0), true), RollAxis = Propulsion.Turned(v, x, y, z, id, st, new V3(1, 0, 0), true)
    };

    /// <summary>Is this shell corner (local, of cell x, y, z) the bottom of a tyre standing on its wheel (its spring holds it: not a corner that
    /// touches)?</summary>
    public static bool Tyre(VesselPhysics.Info inf, V3 p, int x, int y, int z)
        => inf.WheelAt.TryGetValue(Vessel.CellKey(x, y, z), out var w) && w.Upright && M.Dot(p - w.At, w.Down) > .25;

    static readonly List<Vessel> near = new();
    static bool Solid(V3 q, out Vessel hit)
    {
        hit = null; if (Collision.TerrainSolidAt(q.X, q.Y, q.Z)) return true;
        foreach (var u in near) if (u.SolidAt(q)) { hit = u; return true; }
        return false;
    }
    /// <summary>How far along s from the hub the ground is (0: the hub in it), up to reach; -1: nothing there. hit: the vessel it is (null: the planet).</summary>
    static double Probe(V3 hub, V3 s, double reach, out Vessel hit)
    {
        if (Solid(hub, out hit)) return 0;
        int n = Math.Max(1, (int)Math.Ceiling(reach / .05));
        for (int i = 1; i <= n; i++)
        {
            double t = reach * i / n; if (!Solid(hub + s * t, out hit)) continue;
            double lo = reach * (i - 1) / n, hi = t;
            for (int b = 0; b < 6; b++) { double mid = (lo + hi) * .5; if (Solid(hub + s * mid, out var hm)) { hi = mid; hit = hm; } else lo = mid; }
            return hi;
        }
        hit = null; return -1;
    }
    /// <summary>A vessel's face the way most against s (world): the ground's normal on a deck.</summary>
    static V3 FaceAgainst(Vessel u, V3 s)
    {
        V3 best = u.Ey; double bd = -2;
        foreach (var a in new[] { u.Ex, -u.Ex, u.Ey, -u.Ey, u.Ez, -u.Ez }) { double d = -M.Dot(a, s); if (d > bd) { bd = d; best = a; } }
        return best;
    }

    sealed class C
    {
        public WheelCell W; public BlockEntity E; public V3 R, N, F, L, Vg, Axle, P; public Vessel G; public double X, Kn, Kf, Kl, Gamma, Bias, Jd, Bimp;
        public double AccN, AccH, AccLong, AccLat; public bool Skid;
    }

    static V3 Mul(double[,] A, V3 x) => VesselPhysics.Mul(A, x);
    static double K(double m, double[,] Ii, V3 r, V3 n) => 1 / m + M.Dot(n, M.Cross(Mul(Ii, M.Cross(r, n)), r));

    /// <summary>
    /// One step (h s) of v's wheels, after its velocity was integrated and before it moves (as the ground contacts): their springs, tyres,
    /// brakes and motors as impulses on it (and back on a vessel they stand on). Returns how many touch; resting: how many on the planet or
    /// on a vessel asleep; drive: their motors' push together (N).
    /// </summary>
    public static int Step(Vessel v, VesselPhysics.Info inf, V3 comL, double[,] Ii, double h, out int resting, out double drive)
    {
        resting = 0; drive = 0; var ws = inf.Wheels; if (ws.Count == 0) return 0;
        double m = v.Mass; if (m <= 0) return 0;
        V3 comW = v.ToWorld(comL), up = M.Nrm(comW); double g = VesselPhysics.GravityAt(comW).Len;
        near.Clear();
        foreach (var u in Vessels.All) if (u != v && u.Count > 0 && (u.BoundsCentre - v.BoundsCentre).Len < u.BoundsRadius + v.BoundsRadius + 1) near.Add(u);
        double thr = Math.Clamp(v.Throttle, -1, 1), turn = M.Dot(v.DirToWorld(new V3(v.Pitch, v.Roll, v.Yaw)), up); // (the pilot's turn about the vertical)
        double brake = Math.Max(Math.Clamp(v.Brake, 0, 1), thr == 0 && v.Vel.Len < HoldBelow ? 1 : 0);
        // how hard it may turn before it tips: its wheels on the ground (last step) furthest out each side of its centre of mass, across the
        // way it goes, over how high its centre of mass is above them (g w / h: a tall narrow cart tips before its tyres slide)
        double tip = double.MaxValue; V3 vh = v.Vel - up * M.Dot(v.Vel, up);
        if (vh.Len > .5)
        {
            V3 lat = M.Cross(up, vh / vh.Len); double hs = 0, sp = 0, sm = 0; int on = 0;
            foreach (var w in ws)
            {
                if (!w.Touch) continue; V3 dd = v.ToWorld(w.At) + v.DirToWorld(w.Down) * (w.D.Radius - w.Compress) - comW;
                hs -= M.Dot(dd, up); sp = Math.Max(sp, M.Dot(dd, lat)); sm = Math.Max(sm, -M.Dot(dd, lat)); on++;
            }
            if (on >= 2 && hs / on > .05) tip = g * Math.Min(sp, sm) / (hs / on);
        }
        var cs = new List<C>();
        foreach (var w in ws)
        {
            var e = v.Entity(w.X, w.Y, w.Z);
            V3 hub = v.ToWorld(w.At), s = v.DirToWorld(w.Down), sax = v.DirToWorld(w.SteerAxis), f0 = v.DirToWorld(w.Front), a0 = v.DirToWorld(w.RollAxis), r = hub - comW;
            w.Upright = M.Dot(s, up) < -.5; w.Touch = w.Skid = false; w.Load = w.Compress = 0;
            // ---- steering: full over the way that turns it as asked (from where it is, for the way it rolls), as far as its tyre can hold
            double delta = e?.Num("angle") ?? 0;
            if (w.D.Steer > 0)
            {
                double dmax = w.D.Steer * Math.PI / 180, target = 0;
                if (Math.Abs(turn) > 1e-3)
                {
                    V3 u = v.Vel + M.Cross(v.AngVel, r); u -= up * M.Dot(u, up); double sp = u.Len;
                    V3 fh = f0 - up * M.Dot(f0, up); fh = fh.Len > 1e-6 ? fh / fh.Len : f0;
                    V3 go = sp > .5 ? u / sp : fh * (thr < 0 ? -1 : 1);
                    double Score(double d) { V3 l = M.Rot(a0, sax, d); return M.Dot(M.Cross(r, l * -M.Dot(go, l)), up) * Math.Sign(turn); }
                    double sP = Score(dmax), sM = Score(-dmax);
                    if (Math.Abs(sP - sM) > 1e-9)
                    {
                        // (no sharper than its grip holds at this speed, nor than tips it: a turn of radius about twice its distance from the centre of
                        // mass, ahead or behind, over the steering angle)
                        double reach = 2 * Math.Abs(M.Dot(r, go)), aMax = Math.Min(w.D.Grip * g, .8 * tip), lim = sp > .5 && reach > .1 ? Math.Atan(aMax * reach / (sp * sp)) : dmax;
                        target = (sP > sM ? 1 : -1) * Math.Min(dmax, Math.Max(lim, .02)) * Math.Min(1, Math.Abs(turn));
                    }
                }
                delta += Math.Clamp(target - delta, -SteerRate * h, SteerRate * h);
                e?.SetNum("angle", delta);
            }
            if (!w.Upright) continue;
            double d = Probe(hub, s, w.D.Radius, out var gv); if (d < 0) continue;
            V3 p = hub + s * d, n = gv == null ? M.Nrm(p) : FaceAgainst(gv, s);
            V3 fW = delta != 0 ? M.Rot(f0, sax, delta) : f0, ax = delta != 0 ? M.Rot(a0, sax, delta) : a0;
            V3 f = fW - n * M.Dot(fW, n); if (f.Len < 1e-6) continue; f = f / f.Len;
            var c = new C { W = w, E = e, P = p, R = p - comW, N = n, F = f, L = M.Cross(n, f), X = w.D.Radius - d, G = gv, Axle = ax };
            c.Vg = gv == null || gv.Asleep ? new V3() : Vessels.PointVel(gv, p);
            c.Kn = K(m, Ii, c.R, n); c.Kf = K(m, Ii, c.R, c.F); c.Kl = K(m, Ii, c.R, c.L);
            // its spring (a soft constraint: stiffness k, damping cd for the mass it carries there)
            double k = w.D.Load * VesselPart.G0 / (w.D.Travel / 3), cd = 2 * Zeta * Math.Sqrt(k / c.Kn);
            c.Gamma = 1 / (h * (cd + h * k)); c.Bias = h * k / (cd + h * k) * Math.Min(c.X, w.D.Travel) / h;
            // its motor (ahead or astern with the throttle, as its network powers it) and its brake
            V3 vp0 = v.Vel + M.Cross(v.AngVel, c.R) - c.Vg; double vf0 = M.Dot(vp0, f);
            if (w.D.Power > 0 && thr != 0)
            {
                double powered = e?.Num("powered") ?? 0, fm = Math.Min(w.D.Torque / w.D.Radius, w.D.Power * WaterMachines.JoulesPerE * MotorEta / Math.Max(1, Math.Abs(vf0))) * Math.Abs(thr) * powered;
                c.Jd = Math.Sign(thr) * fm * h;
            }
            c.Bimp = w.D.Brake / w.D.Radius * h * brake;
            cs.Add(c);
        }
        if (cs.Count == 0) return 0;
        // ---- the impulses together (projected Gauss-Seidel, 12 rounds): springs never pulling, bottoming out hard, the tyres' grip a circle
        V3 vel = v.Vel, om = v.AngVel;
        void Push(V3 r, V3 j) { vel += j * (1 / m); om += Mul(Ii, M.Cross(r, j)); }
        for (int it = 0; it < 12; it++)
            foreach (var c in cs)
            {
                double vn = M.Dot(vel + M.Cross(om, c.R) - c.Vg, c.N);
                double na = Math.Max(0, c.AccN - (vn - c.Bias + c.Gamma * c.AccN) / (c.Kn + c.Gamma)); Push(c.R, c.N * (na - c.AccN)); c.AccN = na;
                if (c.X > c.W.D.Travel)
                {
                    vn = M.Dot(vel + M.Cross(om, c.R) - c.Vg, c.N);
                    double nh = Math.Max(0, c.AccH - vn / c.Kn); Push(c.R, c.N * (nh - c.AccH)); c.AccH = nh;
                }
                V3 vp = vel + M.Cross(om, c.R) - c.Vg; double vf = M.Dot(vp, c.F), vl = M.Dot(vp, c.L), load = c.AccN + c.AccH;
                double cap = c.W.D.Grip * load, res = c.Bimp + Crr * load;
                double lat = c.AccLat - vl / c.Kl, along = c.Jd + Math.Clamp(c.AccLong - c.Jd - vf / c.Kf, -res, res);
                double t = Math.Sqrt(lat * lat + along * along); c.Skid = t > cap * 1.0001;
                if (c.Skid) { double sc = t > 0 ? cap / t : 0; lat *= sc; along *= sc; }
                Push(c.R, c.F * (along - c.AccLong) + c.L * (lat - c.AccLat)); c.AccLong = along; c.AccLat = lat;
            }
        v.Vel = vel; v.AngVel = om;
        // ---- back on a vessel it stands on (one that gives: not asleep, not a ring station's half); bottomed out: lifted out gently
        double over = 0; V3 overN = new();
        foreach (var c in cs)
        {
            V3 J = c.N * (c.AccN + c.AccH) + c.F * c.AccLong + c.L * c.AccLat;
            if (c.G is { Asleep: false } gv && (Bearings.All.Count == 0 || Bearings.Of(gv) == null) && gv.Mass > 0)
            {
                gv.Vel -= J * (1 / gv.Mass); gv.AngVel -= Mul(VesselPhysics.Inv(VesselPhysics.WorldInertia(gv)), M.Cross(c.P - gv.ToWorld(gv.CoM), J));
            }
            if (c.X - c.W.D.Travel > over) { over = c.X - c.W.D.Travel; overN = c.N; }
            var w = c.W; w.Touch = true; w.Skid = c.Skid; w.Load = (c.AccN + c.AccH) / h; w.Compress = c.X; drive += Math.Abs(c.Jd) / h;
            if (c.G == null || c.G.Asleep) resting++;
            // (drawn: rolling at the speed the ground passes under it)
            if (c.E != null)
            {
                V3 vp = vel + M.Cross(om, c.R) - c.Vg; vp -= c.N * M.Dot(vp, c.N);
                double a = c.E.Num("angle2") + M.Dot(M.Cross(c.N, vp) * (1 / w.D.Radius), c.Axle) * h; c.E.SetNum("angle2", a % (2 * Math.PI));
            }
        }
        if (over > .01) v.Pos += overN * ((over - .01) * .3);
        return cs.Count;
    }
}

/// <summary>A wheel (<see cref="WheelPhysics"/>): one with a motor asks its network for its power at the throttle (ahead or astern) and is
/// powered as far as it gets it; its block entity keeps its steering ("angle") and how far it has rolled ("angle2"), drawn by its moving part.</summary>
public sealed class WheelBehavior : BlockBehavior, IEnergyMachine
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    static double Want(BlockEntity e) => e.Pos.V != 0 && e.Pos.Vessel is { } v && DEFS[e.BlockId]?.Vessel?.Wheel is { Power: > 0 } d ? d.Power * Math.Min(1, Math.Abs(v.Throttle)) : 0;
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p) { double w = Want(e); if (w > 0) p.Demand = w * dt; }
    public void Settle(BlockEntity e, double dt, double made, double got) { double w = Want(e); e.SetNum("powered", w > 0 ? Math.Clamp(got / (w * dt), 0, 1) : 0); }
    public override void OnTick(BlockEntity e, double dt) { if (!EnergyNet.NetOf.ContainsKey(e.Pos.Key)) e.SetNum("powered", 0); }
    public override string Describe(BlockEntity e)
    {
        var d = DEFS[e.BlockId]?.Vessel?.Wheel; if (d == null) return "WHEEL";
        string motor = d.Power > 0 ? $"  MOTOR {d.Torque:0} N M, {d.Power:0} E/S ({d.Power * WaterMachines.JoulesPerE / 1000:0} KW){(Want(e) > 0 ? $", POWERED {e.Num("powered") * 100:0} %" : "")}" : "";
        return $"WHEEL: CARRIES {d.Load:0} KG A THIRD IN{(d.Steer > 0 ? $", STEERS {d.Steer:0} DEGREES" : "")}, BRAKE {d.Brake:0} N M{motor}";
    }
}
