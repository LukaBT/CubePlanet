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
/// <item>Its tyre grips: across it, it does not slide; along it, it rolls, held back by its rolling resistance (its roll times its load: a tyre 0.015, a steel wheel on a rail 0.002)
/// and its brake (its torque over its radius), pushed by its motor (its torque over its radius, at most its power over its speed:
/// <see cref="MotorEta"/> of what its network gives it). All of it together at most its grip times its load: past that it skids.</item>
/// <item>It brakes when its pilot brakes (B), and holds on its own at a standstill with the throttle at zero (it doesn't roll away
/// parked on a slope).</item>
/// <item>A wheel that steers turns, as the pilot asks (A / D), the way that turns the vessel that way, worked out from where it is (a car's
/// front wheels one way, back wheels the other, a plane's nose wheel), no further than its tyre can hold at its speed, nor than
/// would tip it over (its wheels' spread against the height of its centre of mass).</item>
/// <item>It turns in the picture as it rolls (its block entity: "angle" its steering, "angle2" how far it has rolled).</item>
/// <item>A wheel with a flange (a rail wheel) on a rail block is pulled onto the rail's line (<see cref="RailLine"/>: through the middles of
/// the rail blocks joined to the one under it, the near ones counting most) by a spring (its coned tread: a vehicle's wheels pulled
/// against each other keep it in the middle of its track and pointing along it), up to its flange times its load across it: pushed harder
/// (too fast round a bend) it climbs off. It rides on its rail's top even where its own point is over the gap between two rail blocks (the
/// corners of a bend laid in steps). Two side by side on two rails are a wheelset: the pair centres between the rails, each keeping
/// its place on its axle. On a rail its tyre's own grip across is not used: the rail steers it (a vehicle's fixed axles would have to
/// slide sideways round a bend).</item>
/// </list>
/// </summary>
public static class WheelPhysics
{
    /// <summary>A spring's damping (of critical), its motor's efficiency, how fast it steers (rad/s),
    /// and the speed (m/s) under which a vessel with the throttle at zero holds its brakes on.</summary>
    public const double Zeta = .5, MotorEta = .9, SteerRate = 4, HoldBelow = .3;

    public sealed class WheelCell
    {
        public int X, Y, Z; public long Key; public VesselPart.WheelDef D;
        /// <summary>In the vessel's frame: its hub, its down (its spring), its front (where its motor drives it: its north), the axis it steers
        /// about and the one it rolls about (as their moving parts turn: pointing the positive way in its cell).</summary>
        public V3 At, Down, Front, SteerAxis, RollAxis;
        /// <summary>Last step: standing on its tyre (its down within 60 degrees of the ground's), touching, skidding; its load (N) and how far
        /// its spring is in (m).</summary>
        public bool Upright, Touch, Skid; public double Load, Compress;
        /// <summary>Last step, a flanged wheel: on a rail, how far it was off the rail's line (m) and the push of its flange across it (N).</summary>
        public bool OnRail; public double RailOff, FlangeForce;
        /// <summary>Last step: the vessel it stood on (null: the planet).</summary>
        public Vessel On;
        /// <summary>From it to its rail's line last step (its vessel's frame; zero: not on a rail).</summary>
        internal V3 ToRail;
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
        public WheelCell W; public BlockEntity E; public V3 R, N, F, L, Vg, Axle, P, Lat; public Vessel G; public double X, Kn, Kf, Kl, Gamma, Bias, Jd, Bimp, Off, Kr, GammaR, BiasR, Stop;
        public double AccN, AccH, AccLong, AccLat, AccFl; public bool Skid, Rail;
    }

    // ---------- rails ----------
    /// <summary>How far (blocks) a rail's line is looked for round a wheel, how much the blocks there count by their distance (m: the
    /// Gaussian's width; a curve laid in steps is followed smoothly), how far off its rail's line a wheel (a wheelset: its middle off the
    /// track's) is pulled back with its whole flange (m: a spring, as a real wheel's coned tread is), and how far off it goes at most (its
    /// flange against the rail: past that it is stopped hard, up to its flange times its load). (The planet's blocks are not all 1 m, so two
    /// rails three blocks apart are not 3 m apart: a wheelset's two wheels sit off their rails' lines alike, and its middle is what is held.
    /// A spring soft enough for that, 0.6 m to its whole flange, let a locomotive entering a bend at 21 m/s swing half a metre and drop off.)</summary>
    public const int RailReach = 8; public const double RailSigma = 3;
    public static readonly double RailSpring = Env("CP_RAILSPRING", .1), RailStop = Env("CP_RAILSTOP", .25);
    static double Env(string n, double d) => double.TryParse(Environment.GetEnvironmentVariable(n), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double x) ? x : d;
    public static bool IsRail(int id) => id > 0 && (DEFS[id]?.HasTag("rail") ?? false);
    /// <summary>Is the cell at world point q (on the ground g: null, the planet) a rail block?</summary>
    static bool IsRailUnder(Vessel g, V3 q)
    {
        if (g == null) return BlockPos.TryAt(q.X, q.Y, q.Z, out var p) && p.Loaded && IsRail(p.Id);
        V3 l = g.ToLocal(q); return IsRail(g.Get((int)Math.Floor(l.X), (int)Math.Floor(l.Y), (int)Math.Floor(l.Z)));
    }
    static readonly List<V3> railPts = new(); static readonly List<(BlockPos p, V3 c)> railNb = new(); static readonly HashSet<long> railSeen = new();
    /// <summary>
    /// The rail line under a point p on the ground g (null: the planet; ground normal n): the rail block there and the rail blocks it runs on
    /// to either way, joined face to face (or a block up or down: a slope), up to <see cref="RailReach"/> blocks each way, their middles fitted
    /// with a line (weighted by their distance from p). Followed block by block, each step to the one nearest straight on (the way it went
    /// over its last few blocks). Two rails must not touch (a track's rails three blocks apart, two between them, never meet in a bend laid in
    /// steps; 2 m apart they meet corner to corner, and a wheel there would be pulled between them). False: no rail there (or a rail block
    /// alone: no line).
    /// </summary>
    public static bool RailLine(Vessel g, V3 p, V3 n, out V3 mid, out V3 dir)
    {
        mid = dir = default; V3 q = p - n * .05; BlockPos c; int up = 1;
        if (g == null) { if (!BlockPos.TryAt(q.X, q.Y, q.Z, out c)) return false; }
        else
        {
            if (g.Ring != null) return false;
            V3 l = g.ToLocal(q); c = BlockPos.InVessel(g.Id, (int)Math.Floor(l.X), (int)Math.Floor(l.Y), (int)Math.Floor(l.Z));
            double ax = Math.Abs(M.Dot(n, g.Ex)), ay = Math.Abs(M.Dot(n, g.Ey)), az = Math.Abs(M.Dot(n, g.Ez)); up = ax > ay && ax > az ? 0 : ay >= az ? 1 : 2;
        }
        if (!c.Loaded || !IsRail(c.Id)) return false;
        // the grid's offsets: across the layer (two axes) and up (the third)
        void Next(BlockPos at)
        {   // the rail blocks next to at: face to face across the layer, or a block up or down from those
            railNb.Clear();
            for (int k = 0; k < 4; k++)
                for (int dh = -1; dh <= 1; dh++)
                {
                    int a = k == 0 ? 1 : k == 1 ? -1 : 0, b = k == 2 ? 1 : k == 3 ? -1 : 0;
                    int ox = up == 0 ? dh : a, oy = up == 1 ? dh : up == 0 ? a : b, oz = up == 2 ? dh : b; // (a along i1, b along i2, dh up)
                    if (at.TryOffset(ox, oy, oz, out var np) && np.Loaded && IsRail(np.Id) && !railSeen.Contains(np.Key)) railNb.Add((np, np.Center));
                }
        }
        V3 Flat(V3 d) => d - n * M.Dot(d, n);
        railPts.Clear(); railSeen.Clear(); railSeen.Add(c.Key); V3 c0 = c.Center; railPts.Add(c0);
        Next(c); var starts = railNb.ToList();
        if (starts.Count == 0) return false;
        // its two ends: the two neighbours most nearly opposite each other (one: a rail's end)
        var ends = new List<(BlockPos p, V3 c)> { starts[0] };
        if (starts.Count > 1)
        {
            double best = 2; (int a, int b) pick = (0, 1);
            for (int a = 0; a < starts.Count; a++) for (int b = a + 1; b < starts.Count; b++) { double d = M.Dot(M.Nrm(Flat(starts[a].c - c0)), M.Nrm(Flat(starts[b].c - c0))); if (d < best) { best = d; pick = (a, b); } }
            ends = new() { starts[pick.a], starts[pick.b] };
        }
        foreach (var e in ends) railSeen.Add(e.p.Key);
        foreach (var e in ends)
        {
            var trail = new List<V3> { c0, e.c }; var cur = e.p; railPts.Add(e.c);
            for (int s = 1; s < RailReach; s++)
            {
                V3 back = trail[Math.Max(0, trail.Count - 4)], here = trail[^1], way = Flat(here - back); if (way.Len < 1e-6) break; way = way / way.Len;
                // (where the planet's grid is skewed, a step along one of its axes goes partly backward along the rail: at 119 degrees a
                // sideways step is 0.55 m back; a follower that would not step back stopped at every such step, and its line, through one
                // side's blocks only, was half a metre off: blocks already taken are never taken again, so only a step right back is refused)
                Next(cur); (BlockPos p, V3 c) go = default; double near = 2.5;
                foreach (var nb in railNb)
                {
                    V3 d = Flat(nb.c - here); if (M.Dot(d, way) <= -.9 * d.Len) continue;
                    double l = (d - way).Len; if (l < near) { near = l; go = nb; }
                }
                if (go.c.Len2 == 0) break;
                railSeen.Add(go.p.Key); railPts.Add(go.c); trail.Add(go.c); cur = go.p;
            }
        }
        if (railPts.Count < 2) return false;
        // a weighted line through them, across n
        V3 e1 = M.Nrm(M.Cross(n, Math.Abs(n.X) < .9 ? new V3(1, 0, 0) : new V3(0, 1, 0))), e2 = M.Cross(n, e1);
        double sw = 0; V3 mu = new();
        foreach (var pt in railPts) { V3 d = pt - p; d -= n * M.Dot(d, n); double w = Math.Exp(-d.Len2 / (2 * RailSigma * RailSigma)); sw += w; mu += pt * w; }
        if (sw <= 1e-12) return false; mu = mu / sw;
        double saa = 0, sab = 0, sbb = 0;
        foreach (var pt in railPts)
        {
            V3 d = pt - p; d -= n * M.Dot(d, n); double w = Math.Exp(-d.Len2 / (2 * RailSigma * RailSigma)); V3 r = pt - mu;
            double ra = M.Dot(r, e1), rb = M.Dot(r, e2); saa += w * ra * ra; sab += w * ra * rb; sbb += w * rb * rb;
        }
        double th = .5 * Math.Atan2(2 * sab, saa - sbb); mid = mu; dir = e1 * Math.Cos(th) + e2 * Math.Sin(th);
        return true;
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
        // (still: against what it stands on, a ship's deck or the ground; and all of a train, not a wagon a locomotive pushes)
        Vessel under = null; foreach (var w0 in ws) if (w0.Touch && w0.On is { Asleep: false } o && Vessels.All.Contains(o)) { under = o; break; }
        double still = under != null ? (v.Vel - Vessels.PointVel(under, comW)).Len : Joints.Any ? Joints.Speed(v) : v.Vel.Len;
        double brake = Math.Max(Math.Clamp(v.Brake, 0, 1), thr == 0 && still < HoldBelow ? 1 : 0); // (parked on a moving ship's deck it held nothing: its speed over the ground was the ship's)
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
        // ---- the steering: all its wheels round one point beside the axles that don't steer (those of one that has none: beside its centre of mass), so that none of them slides. As near as the
        // lock of its wheels lets it, but no nearer than its tyres hold at its speed, nor than tips it. (Each wheel by its own speed, the outer front one was turned half as far as the inner, and pushed the car straight on)
        V3 fwd = new(), fixedAt = new(), pivot = new(); int nFixed = 0; bool steers = false;
        if (Math.Abs(turn) > 1e-3)
        {
            foreach (var w in ws) { fwd += v.DirToWorld(w.Front); if (w.D.Steer <= 0) { fixedAt += v.ToWorld(w.At) - comW; nFixed++; } } if (nFixed > 0) fixedAt *= 1.0 / nFixed; fwd -= up * M.Dot(fwd, up);
            if (fwd.Len > 1e-6)
            {
                fwd = fwd / fwd.Len; if (Math.Abs(M.Dot(vh, fwd)) > .5 ? M.Dot(vh, fwd) < 0 : thr < 0) fwd = -fwd; V3 left = M.Cross(up, fwd) * Math.Sign(turn); double near0 = 0, grip = double.MaxValue; // (fwd: the way it rolls)
                foreach (var w in ws) { if (w.Touch) grip = Math.Min(grip, w.D.Grip); if (w.D.Steer <= 0) continue; V3 d = v.ToWorld(w.At) - comW - fixedAt; near0 = Math.Max(near0, Math.Abs(M.Dot(d, fwd)) / Math.Tan(w.D.Steer * Math.PI / 180) + Math.Abs(M.Dot(d, left))); steers = true; }
                double hold = Math.Min(.9 * (grip < 1e9 ? grip : 1) * g, .8 * tip); pivot = fixedAt + left * (Math.Max(near0, vh.Len2 / Math.Max(hold, .1)) / Math.Min(1, Math.Abs(turn)));
            }
        }
        var cs = new List<C>();
        Carriers.Catapult(v, ws, comW, Ii, h, near); // (a wheel over a catapult: its push, on the vessel and back on what it is built on)
        foreach (var w in ws)
        {
            var e = v.Entity(w.X, w.Y, w.Z);
            V3 hub = v.ToWorld(w.At), s = v.DirToWorld(w.Down), sax = v.DirToWorld(w.SteerAxis), f0 = v.DirToWorld(w.Front), a0 = v.DirToWorld(w.RollAxis), r = hub - comW;
            double lastLoad = w.Load; // (its tread's pull this step: as the load on it last step)
            w.Upright = M.Dot(s, up) < -.5; w.Touch = w.Skid = w.OnRail = false; w.Load = w.Compress = w.RailOff = w.FlangeForce = 0;
            // ---- steering: full over the way that turns it as asked (from where it is, for the way it rolls), as far as its tyre can hold
            double delta = e?.Num("angle") ?? 0;
            if (w.D.Steer > 0)
            {
                double dmax = w.D.Steer * Math.PI / 180, target = 0;
                if (steers)
                {
                    V3 arm = r - pivot, to = M.Cross(up, arm) * Math.Sign(turn), fh = f0 - up * M.Dot(f0, up); if (M.Dot(to, fh) < 0) to = -to; // (across the way to the point it turns round)
                    target = Math.Clamp(Math.Atan2(M.Dot(M.Cross(fh, to), up), M.Dot(fh, to)) * (M.Dot(sax, up) < 0 ? -1 : 1), -dmax, dmax);
                }
                delta += Math.Clamp(target - delta, -SteerRate * h, SteerRate * h);
                e?.SetNum("angle", delta);
            }
            if (!w.Upright) continue;
            double d = Probe(hub, s, w.D.Radius, out var gv); V3 toRail = new();
            if (d < 0 && w.D.Flange > 0 && w.ToRail.Len2 > 0)
            {   // a rail wheel over a gap between two rail blocks (a bend laid in steps): it rides on its rail, where it was last step
                toRail = v.DirToWorld(w.ToRail); d = Probe(hub + toRail, s, w.D.Radius, out gv);
            }
            if (d < 0 && w.D.Flange > 0)
            {   // still nothing: across its tread, along its axle up to half a block either way (a rail block's top is a block wide; the
                // smooth line a wheel follows past a rail's step runs along the edge between two of them, and a wheel just past the edge of
                // one, over the gap beside the next, dropped off the track at 22 m/s)
                V3 axle = v.DirToWorld(w.RollAxis);
                foreach (double o in new[] { .25, -.25, .5, -.5 })
                {
                    double dd = Probe(hub + axle * o, s, w.D.Radius, out var gg);
                    if (dd >= 0 && IsRailUnder(gg, hub + axle * o + s * (dd + .05))) { d = dd; gv = gg; toRail = axle * o; break; }
                }
            }
            if (d < 0) { w.ToRail = new V3(); continue; }
            V3 p = hub + s * d, n = gv == null ? M.Nrm(p) : FaceAgainst(gv, s);
            V3 fW = delta != 0 ? M.Rot(f0, sax, delta) : f0, ax = delta != 0 ? M.Rot(a0, sax, delta) : a0;
            V3 f = fW - n * M.Dot(fW, n); if (f.Len < 1e-6) continue; f = f / f.Len;
            var c = new C { W = w, E = e, P = p, R = p - comW, N = n, F = f, L = M.Cross(n, f), X = w.D.Radius - d, G = gv, Axle = ax };
            c.Vg = gv == null || gv.Asleep ? new V3() : Vessels.PointVel(gv, p);
            c.Kn = K(m, Ii, c.R, n); c.Kf = K(m, Ii, c.R, c.F); c.Kl = K(m, Ii, c.R, c.L);
            // a flange on a rail: held across the rail's line
            w.ToRail = new V3();
            if (w.D.Flange > 0 && RailLine(gv, p + toRail, n, out V3 rmid, out V3 rdir))
            {
                V3 lat = M.Cross(n, rdir);
                if (lat.Len > 1e-6)
                {   // (a soft constraint as its spring: its whole flange at RailSpring off the line for the load on it, damped to half of critical;
                    // a coned tread's pull is its load's: a wheel carrying little pulls little)
                    c.Rail = true; c.Lat = lat / lat.Len; if (M.Dot(c.Lat, a0) < 0) c.Lat = -c.Lat; // (across the way its axle points: alike on every wheel)
                    c.Off = M.Dot(p - rmid, c.Lat); c.Kr = K(m, Ii, c.R, c.Lat);
                    V3 back = c.Lat * -c.Off; w.ToRail = new V3(M.Dot(back, v.Ex), M.Dot(back, v.Ey), M.Dot(back, v.Ez)); // (from it to its rail's line, its own frame)
                    double kr = w.D.Flange * Math.Max(lastLoad, .1 * w.D.Load * VesselPart.G0) / RailSpring, cr = 2 * Zeta * Math.Sqrt(kr / c.Kr);
                    c.GammaR = 1 / (h * (cr + h * kr)); c.BiasR = -h * kr / (cr + h * kr) / h; // (times how far off: below, once its partner is known)
                }
            }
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
        // a wheelset: two rail wheels on rails, side by side (within 0.6 m along the way they roll, over 1 m apart across it), keep their own
        // spacing: it is the pair that centres between its rails (pulled by how far its middle is off the track's), each wheel as far off
        // its own rail's line as half the difference between the rails' spacing and theirs (the planet's blocks are not all 1 m)
        foreach (var c in cs)
        {
            if (!c.Rail) continue; double off = c.Off;
            foreach (var o in cs)
            {
                if (o == c || !o.Rail) continue; V3 d = o.P - c.P;
                if (Math.Abs(M.Dot(d, c.F)) < .6 && Math.Abs(M.Dot(d, c.Lat)) > 1) { off = (c.Off + o.Off) / 2; break; }
            }
            c.BiasR *= off; c.Stop = Math.Abs(off) > RailStop ? off - Math.Sign(off) * RailStop : 0; // (its flange against the rail: back hard)
        }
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
                double cap = c.W.D.Grip * load, res = c.Bimp + c.W.D.Roll * load;
                double lat = c.Rail ? 0 : c.AccLat - vl / c.Kl, along = c.Jd + Math.Clamp(c.AccLong - c.Jd - vf / c.Kf, -res, res);
                double t = Math.Sqrt(lat * lat + along * along); c.Skid = t > cap * 1.0001;
                if (c.Skid) { double sc = t > 0 ? cap / t : 0; lat *= sc; along *= sc; }
                Push(c.R, c.F * (along - c.AccLong) + c.L * (lat - c.AccLat)); c.AccLong = along; c.AccLat = lat;
                if (c.Rail)
                {   // its tread and flange: back toward the rail's line, at most its flange times its load
                    double vr = M.Dot(vel + M.Cross(om, c.R) - c.Vg, c.Lat), lim = c.W.D.Flange * load;
                    double fl = c.Stop != 0 ? c.AccFl - (vr + .3 * c.Stop / h) / c.Kr // (past its stop: hard, back a third of the way past it a step)
                                            : c.AccFl - (vr - c.BiasR + c.GammaR * c.AccFl) / (c.Kr + c.GammaR);
                    fl = Math.Clamp(fl, -lim, lim); Push(c.R, c.Lat * (fl - c.AccFl)); c.AccFl = fl;
                }
            }
        v.Vel = vel; v.AngVel = om;
        // ---- back on a vessel it stands on (one that gives: not asleep, not a ring station's half); bottomed out: lifted out gently
        double over = 0; V3 overN = new();
        foreach (var c in cs)
        {
            V3 J = c.N * (c.AccN + c.AccH) + c.F * c.AccLong + c.L * c.AccLat + c.Lat * c.AccFl;
            if (c.G is { Asleep: false } gv && (Bearings.All.Count == 0 || Bearings.Of(gv) == null) && gv.Mass > 0)
            {
                gv.Vel -= J * (1 / gv.Mass); gv.AngVel -= Mul(VesselPhysics.Inv(VesselPhysics.WorldInertia(gv)), M.Cross(c.P - gv.ToWorld(gv.CoM), J));
            }
            if (c.X - c.W.D.Travel > over) { over = c.X - c.W.D.Travel; overN = c.N; }
            var w = c.W; w.Touch = true; w.Skid = c.Skid; w.Load = (c.AccN + c.AccH) / h; w.Compress = c.X; drive += Math.Abs(c.Jd) / h;
            w.OnRail = c.Rail; w.RailOff = c.Off; w.FlangeForce = Math.Abs(c.AccFl) / h; w.On = c.G;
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
        string motor = d.Power > 0 ? $"  MOTOR {d.Torque:0} N M, {Units.P(d.Power)}{(Want(e) > 0 ? $", POWERED {e.Num("powered") * 100:0} %" : "")}" : "";
        return $"WHEEL: CARRIES {d.Load:0} KG A THIRD IN{(d.Steer > 0 ? $", STEERS {d.Steer:0} DEGREES" : "")}, BRAKE {d.Brake:0} N M{motor}";
    }
}
