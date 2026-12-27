namespace CubePlanet;

/// <summary>
/// Rotors (VESSELS.md section 51): big slow propellers whose push is set for each of them, to lift and turn the vessel, by the same rules
/// wherever they are. Nothing knows it is a helicopter: one rotor and a small one sideways at a tail, two in tandem, four in a square,
/// the same code flies them.
/// <list type="bullet">
/// <item>A rotor's push for the power it takes: momentum theory, Glauert's for a disk the air also crosses (P = T (Vn + vi) / eta,
/// vi sqrt(Vt^2 + (Vn + vi)^2) = T / 2 rho A: going edgewise through the air it needs less power for its push, translational lift); at
/// most what its blades hold before they stall (<see cref="CtMax"/> rho A tip^2), less as it goes edgewise faster (its retreating
/// blades: none at <see cref="MuMax"/> of its tip speed). Its power from its network, up to its rating.</item>
/// <item>Its collective (how hard it pushes, and backwards as far as its reverse lets it) and its cyclic (tilting its push up to its
/// cyclic angle, with the moment its hub gives, <see cref="HubArm"/> of its diameter as an extra arm) are set for all of them together
/// (<see cref="Allocate"/>): their push along their common lift as the throttle asks (its share of what they give at full power) and
/// their torque about the centre of mass as the pilot asks (a turning speed) or the SAS (the tilt and course it holds, as fins do),
/// their reaction torque included: each turns the vessel the other way at its power over its blades' speed.</item>
/// </list>
/// </summary>
public static class Rotors
{
    /// <summary>The share of a rotor's power that lifts (its figure of merit); the most its blades push (a thrust coefficient: beyond it they
    /// stall); the share of its tip speed going edgewise at which its retreating blades lift nothing.</summary>
    public const double Eta = .75, CtMax = .012, MuMax = .45;
    /// <summary>The moment of a rotor's hub when its push tilts: as if the push were this share of its diameter further from the centre of
    /// mass along it.</summary>
    public const double HubArm = .1;
    /// <summary>The power a rotor asks its network for over what it used (share of its rating): what it can take more next step.</summary>
    public const double Headroom = .08;
    /// <summary>Its blades turning (rad/s, drawn).</summary>
    public const double Spin = 9;
    /// <summary>The turning the pilot asks for at full (rad/s), how fast the rotors bring the vessel to the turning wanted (s) and the most
    /// they try to (rad/s^2: an upset is righted, not flipped).</summary>
    const double RateMax = .8, Tc = .3, AlphaMax = 3;
    /// <summary>What counts most when they can't do all of it (least squares, a newton metre against a newton): the tilt (turning across
    /// their lift: upright first), then their turning about it and their lift alike, and least a push across their lift (their cyclic's:
    /// it would carry the vessel off sideways), wanted none.</summary>
    const double WTilt = 25, WYaw = 1, WSide = .25;
    /// <summary>The share of what they can give that may be asked of them at most (tilting, turning about their lift).</summary>
    const double CapShare = .7;
    /// <summary>Hovering (the SAS, held level: within <see cref="HoverTilt"/> rad): it leans at most <see cref="HoverLean"/> rad to stop going
    /// along the ground, taking <see cref="HoverP"/> s, and builds up a lean against a steady push over <see cref="HoverI"/> s.</summary>
    const double HoverTilt = .09, HoverLean = .26, HoverP = 2.5, HoverI = 8;

    // ---------- helped: flown by where it should go, not by its collective and its tilt ----------
    /// <summary>The speeds (m/s) the pilot's keys ask for: ahead and back (W / S), sideways (Q / E), up and down (Shift / Ctrl); the most it leans
    /// for them (rad); how fast it takes up a speed (s) and a height (1/s).</summary>
    public const double GoFast = 25, GoSide = 12, GoUp = 7, GoDown = 5, GoLean = .42; const double GoP = 1.2, AltP = .6, ClimbP = .5, AttP = 2.5, AttMax = 1;
    /// <summary>Do its rotors carry it (they can lift it, upward as it stands, and nothing else pushes it: no propeller, no engine)?</summary>
    public static bool Lifts(Vessel v)
    {
        var inf = VesselPhysics.Get(v); if (inf.Rotors.Count == 0 || inf.Props.Count > 0 || inf.Engines.Count > 0 || v.Mass <= 0) return false;
        // (could they lift it off this world's ground: its air and gravity there, so that a craft near its ceiling keeps the rotor controls)
        V3 at = v.ToWorld(v.CoM), up = M.Nrm(at); double rho = VesselPhysics.SurfaceDensity, s = 0; foreach (var c in inf.Rotors) s += Cap(c.D, rho, 0) * Math.Max(0, M.Dot(v.DirToWorld(c.Dir), up));
        return s > v.Mass * VesselPhysics.SurfaceG(at);
    }
    /// <summary>Its help on, from where it is (or that much higher, m).</summary>
    public static void Engage(Vessel v, double higher = 0) { v.RotorHold = true; v.RotorDown = 0; v.RotorAlt = higher > 0 ? v.ToWorld(v.CoM).Len + higher : double.NaN; v.Throttle = Math.Max(v.Throttle, .05); v.FinHold = null; }
    /// <summary>How far under its lowest point the ground, a deck or the sea is (m; 30: further).</summary>
    static double Clearance(Vessel v, V3 comW, V3 up)
    {
        double low = 0; foreach (var (p, _, _, _) in VesselPhysics.Get(v).Shell) low = Math.Min(low, M.Dot(v.ToWorld(p) - comW, up));
        V3 foot = comW + up * (low - .05); double sea = foot.Len - R;
        for (double d = 0; d < 30; d += .5)
        {
            V3 q = foot - up * d; if (d >= sea && sea > -1 && GetAt(q.X, q.Y, q.Z) is int id && LIQ[id] || Collision.TerrainSolidAt(q.X, q.Y, q.Z)) return d;
            foreach (var u in Vessels.All) if (u != v && u.Count > 0 && (u.BoundsCentre - q).Len2 < u.BoundsRadius * u.BoundsRadius && u.SolidAt(q)) return d;
        }
        return 30;
    }
    /// <summary>
    /// The SAS on and its rotors carrying it: the push along their lift L it needs (N) to climb as asked (Shift / Ctrl), or to keep the height it
    /// had when they were let go, and the turning that leans it as far as it takes to go as asked over the ground (W S Q E), or to stop there; A D
    /// turn it. Sinking, it slows near the ground, and once it stands there its rotors idle. (Its throttle was its collective and its keys its
    /// turning speed: nobody can hold a height by hand, and W held four seconds flew it into the ground.)
    /// </summary>
    static (double ask, V3 want) Assist(Vessel v, V3 comW, V3 L, V3 up, double gl, double fullLift, double h)
    {
        double vz = M.Dot(v.Vel, up), alt = comW.Len, climb = Math.Clamp(v.RotorClimb, -1, 1), vw;
        if (climb != 0 || double.IsNaN(v.RotorAlt))
        {
            vw = climb > 0 ? climb * GoUp : climb * Math.Min(GoDown, .6 + .35 * Clearance(v, comW, up)); v.RotorAlt = climb != 0 ? alt + vz * .8 : alt; // (let go: the height it comes to rest at)
            v.RotorDown = climb < 0 && Math.Abs(vz) < .15 ? v.RotorDown + h : 0; if (v.RotorDown > .6) { v.RotorHold = false; v.Throttle = 0; v.RotorDown = 0; return (0, new V3()); } // (it stands)
        }
        else { v.RotorDown = 0; vw = Math.Clamp((v.RotorAlt - alt) * AltP, -GoDown, GoUp); }
        double a = Math.Clamp((vw - vz) / ClimbP, -5, 5), ask = Math.Clamp(v.Mass * (gl + a) / Math.Max(.5, M.Dot(L, up)), .1 * v.Mass * gl, fullLift);
        // over the ground: the speed asked for, ahead and to the side as it faces
        V3 cmd = v.DirToWorld(new V3(v.Pitch, v.Roll, v.Yaw)); double turn = M.Dot(cmd, up); V3 tip = cmd - up * turn, go = M.Cross(tip, up); if (go.Len > 1) go = M.Nrm(go); // (tipped that way its lift pulls it that way)
        V3 ahead = -v.Ez; ahead = M.Nrm(ahead - up * M.Dot(ahead, up)); double along = M.Dot(go, ahead); V3 vh = v.Vel - up * vz, asked = ahead * (along * GoFast) + (go - ahead * along) * GoSide;
        double cap = gl * Math.Tan(GoLean); Hover.TryGetValue(v, out V3 trim); V3 miss = asked - vh;
        if (miss.Len < 4) trim += miss * (h / HoverI); trim -= up * M.Dot(trim, up); if (trim.Len > cap) trim = trim * (cap / trim.Len); Hover.Set(v, trim); // (against its drag, its tail rotor's push)
        V3 acc = trim + miss / GoP; if (acc.Len > cap) acc = acc * (cap / acc.Len);
        V3 lean = M.Cross(L, M.Nrm(up * gl + acc)) * AttP; if (lean.Len > AttMax) lean = lean * (AttMax / lean.Len);
        return (ask, lean - up * M.Dot(lean, up) + up * (Math.Clamp(turn, -1, 1) * RateMax));
    }

    public sealed class RotorCell
    {
        public int X, Y, Z; public long Key; public VesselPart.RotorDef D; public V3 Dir, E1, E2, At;
        /// <summary>Last step: its push along its axis (N, backwards < 0), its cyclic's push across (N, along E1 and E2), its shaft power (W),
        /// the force on it (world, N).</summary>
        public double Thrust, S1, S2, Power; public V3 Fw;
        /// <summary>The way it turns this step: its definition's, the other way when set so on its block (right click).</summary>
        public int Hand = 1;
    }
    public static RotorCell Make(Vessel v, int x, int y, int z, int id, int st, VesselPart.RotorDef d) => new()
    {
        X = x, Y = y, Z = z, Key = Vessel.CellKey(x, y, z), D = d, At = v.Point(x + .5, y + .5, z + .5),
        Dir = -Propulsion.Turned(v, x, y, z, id, st, new V3(0, 0, -1)), // (away from its north face, as a propeller)
        E1 = Propulsion.Turned(v, x, y, z, id, st, new V3(1, 0, 0)), E2 = Propulsion.Turned(v, x, y, z, id, st, new V3(0, 1, 0)),
    };

    /// <summary>Induced speed (m/s) through a disk of area A pushing T (N) in rho, the air meeting it at Vn along its push (>= 0) and Vt across.</summary>
    static double Induced(double T, double Vn, double Vt, double rho, double A)
    {
        double K = T / (2 * rho * A); if (K <= 0) return 0;
        double lo = 0, hi = Math.Sqrt(K);
        for (int i = 0; i < 32; i++) { double m = (lo + hi) * .5; if (m * Math.Sqrt(Vt * Vt + (Vn + m) * (Vn + m)) > K) hi = m; else lo = m; }
        return (lo + hi) * .5;
    }
    /// <summary>The shaft power (W) a rotor needs to push T (N, either way) with the air meeting it at Vn along its push and Vt across.</summary>
    public static double PowerFor(double T, double Vn, double Vt, double rho, double A)
    {
        double t = Math.Abs(T); if (t <= 0 || rho <= 0) return 0; double vn = Math.Max(0, T >= 0 ? Vn : -Vn);
        return t * (vn + Induced(t, vn, Vt, rho, A)) / Eta;
    }
    /// <summary>The push (N) a shaft power P (W) gives, at most cap.</summary>
    public static double ThrustFor(double P, double Vn, double Vt, double rho, double A, double cap)
    {
        if (P <= 0 || rho <= 0 || cap <= 0) return 0; if (PowerFor(cap, Vn, Vt, rho, A) <= P) return cap;
        double lo = 0, hi = cap;
        for (int i = 0; i < 32; i++) { double m = (lo + hi) * .5; if (PowerFor(m, Vn, Vt, rho, A) > P) hi = m; else lo = m; }
        return lo;
    }
    /// <summary>The most a rotor's blades push in rho going edgewise at Vt (N).</summary>
    public static double Cap(VesselPart.RotorDef d, double rho, double Vt) { double mu = Vt / d.Tip; return CtMax * rho * d.Area * d.Tip * d.Tip * Math.Max(0, 1 - mu * mu / (MuMax * MuMax)); }

    /// <summary>One step of the vessel's rotors: forces and torques (world, about the centre of mass) added to F and T; returns their push (N).</summary>
    public static double Apply(Vessel v, VesselPhysics.Info inf, V3 comW, double rhoAir, double h, double[,] Iw, ref V3 F, ref V3 T)
    {
        int n = inf.Rotors.Count; if (n == 0) return 0;
        V3 w = v.AngVel; double thr = Math.Clamp(v.Throttle, 0, 1);
        var dirW = new V3[n]; var e1 = new V3[n]; var e2 = new V3[n]; var r = new V3[n]; var hi = new double[n]; var lo = new double[n]; var full = new double[n];
        var vn = new double[n]; var vt = new double[n]; var rho = new double[n]; var tilt = new double[n]; var ents = new BlockEntity[n];
        V3 lift = new();
        for (int i = 0; i < n; i++)
        {
            var c = inf.Rotors[i]; var e = ents[i] = v.Entity(c.X, c.Y, c.Z); c.Hand = c.D.Hand * (e?.Num("cw") > .5 ? -1 : 1);
            dirW[i] = v.DirToWorld(c.Dir); e1[i] = v.DirToWorld(c.E1); e2[i] = v.DirToWorld(c.E2); V3 atW = v.ToWorld(c.At); r[i] = atW - comW;
            V3 u = v.Vel - VesselPhysics.AirVel + M.Cross(w, r[i]); vn[i] = M.Dot(u, dirW[i]); vt[i] = (u - dirW[i] * vn[i]).Len; rho[i] = Propulsion.Rho(v, c.At, rhoAir);
            double Pmax = c.D.Power * WaterMachines.JoulesPerE, share = Math.Clamp(e?.Num("supply") ?? 0, 0, 1), cap = Cap(c.D, rho[i], vt[i]);
            full[i] = ThrustFor(Pmax, Math.Max(0, vn[i]), vt[i], rho[i], c.D.Area, cap);
            hi[i] = ThrustFor(Pmax * share, Math.Max(0, vn[i]), vt[i], rho[i], c.D.Area, cap);
            lo[i] = -c.D.Reverse * ThrustFor(Pmax * share, Math.Max(0, -vn[i]), vt[i], rho[i], c.D.Area, cap);
            tilt[i] = Math.Tan(c.D.Cyclic * Math.PI / 180); lift += dirW[i] * full[i];
        }
        double ll = lift.Len; V3 L = ll > 1e-9 ? lift / ll : M.Nrm(comW);
        if (thr <= 0 || ll <= 1e-9)
        {   // the collective down (or nothing to push on): they idle
            for (int i = 0; i < n; i++) { var c = inf.Rotors[i]; c.Thrust = c.S1 = c.S2 = c.Power = 0; c.Fw = new V3(); ents[i]?.SetNum("load", 0); }
            Hover.Remove(v); return 0;
        }
        double ask = 0; for (int i = 0; i < n; i++) ask += thr * full[i] * Math.Max(0, M.Dot(dirW[i], L));
        // the torque asked for: the pilot's turning speed, else the SAS's (the tilt it holds, its course's turning; held level, it hovers), else none
        V3 cmdL = new(v.Pitch, v.Roll, v.Yaw), cmdW = v.DirToWorld(cmdL); bool pilot = cmdL.Len2 > 1e-9;
        V3 g = VesselPhysics.GravityAt(comW); double gl = g.Len; V3 up = gl > 1e-9 ? g / -gl : M.Nrm(comW);
        bool turnOnly = pilot && v.Sas && !v.HoldSpin && Math.Abs(M.Dot(cmdW, up)) > .9 * cmdW.Len; // (turning about the vertical: the SAS keeps its tilt)
        if ((pilot && !turnOnly) || !v.Sas || v.HoldSpin) v.FinHold = null;
        V3 tq = new(); bool hovering = false;
        if (v.RotorHold && v.Sas && !v.HoldSpin)
        {
            double fl = 0; for (int i = 0; i < n; i++) fl += full[i] * Math.Max(0, M.Dot(dirW[i], L));
            (ask, V3 want) = Assist(v, comW, L, up, gl, fl, h); v.FinHold = null; hovering = true; if (!v.RotorHold) return 0; // (set down)
            v.Throttle = Math.Clamp(ask / fl, .02, 1); V3 al = (want - w) / Tc; if (al.Len > 2 * AlphaMax) al = al * (2 * AlphaMax / al.Len); tq = Propulsion.Mul(Iw, al);
        }
        else if (pilot || v.Sas)
        {
            v.RotorAlt = double.NaN; // (its help off a while: on again, it holds the height it has then)
            V3 want = pilot && !turnOnly ? cmdW * RateMax : Propulsion.SasSpin(v, comW, h);
            if ((!pilot || turnOnly) && !v.HoldSpin && v.FinHold is V3 held)
            {
                V3 Ll = new(M.Dot(L, v.Ex), M.Dot(L, v.Ey), M.Dot(L, v.Ez)); // (their lift in its own frame)
                if (M.Dot(M.Nrm(held), Ll) > Math.Cos(HoverTilt))
                {   // held level: the lift tilted as far as stops it going along the ground (and, built up over seconds, against whatever pushes it)
                    hovering = true; V3 vh = v.Vel - up * M.Dot(v.Vel, up);
                    double cap = gl * Math.Tan(HoverLean); Hover.TryGetValue(v, out V3 trim);
                    trim -= vh * (h / HoverI); if (trim.Len > cap) trim = trim * (cap / trim.Len); trim -= up * M.Dot(trim, up); Hover.Set(v, trim);
                    V3 a = trim - vh / HoverP; if (a.Len > cap) a = a * (cap / a.Len);
                    V3 d = M.Nrm(up * gl + a), lean = M.Cross(L, d) / 1.0; if (lean.Len > .3) lean = lean * (.3 / lean.Len);
                    want = lean + up * M.Dot(want, up);
                }
            }
            if (turnOnly) want += up * (M.Dot(cmdW, up) * RateMax - M.Dot(want, up));
            V3 al = (want - w) / Tc; if (al.Len > AlphaMax) al = al * (AlphaMax / al.Len);
            tq = Propulsion.Mul(Iw, al);
        }
        if (!hovering) Hover.Remove(v);
        // collective and cyclic for all of them: twice, the second time with the reaction torque of the first's powers
        for (int pass = 0; pass < 2; pass++)
        {
            V3 qs = new(); for (int i = 0; i < n; i++) { var c = inf.Rotors[i]; qs += dirW[i] * (-c.Hand * c.Power / c.D.Omega); }
            Allocate(inf.Rotors, dirW, e1, e2, r, lo, hi, full, tilt, L, ask, tq - qs);
            for (int i = 0; i < n; i++) { var c = inf.Rotors[i]; c.Power = PowerFor(c.Thrust, vn[i], vt[i], rho[i], c.D.Area); }
        }
        double push = 0;
        for (int i = 0; i < n; i++)
        {
            var c = inf.Rotors[i]; V3 across = e1[i] * c.S1 + e2[i] * c.S2, f = dirW[i] * c.Thrust + across;
            F += f; T += M.Cross(r[i], f) + M.Cross(dirW[i], across) * (HubArm * c.D.Diameter) + dirW[i] * (-c.Hand * c.Power / c.D.Omega);
            c.Fw = f; push += f.Len;
            if (ents[i] is { } e)
            {
                double Pmax = c.D.Power * WaterMachines.JoulesPerE; e.SetNum("load", Math.Clamp(c.Power / Pmax, 0, 1));
                if (c.Power > 0) e.SetNum("angle", (e.Num("angle") + c.Hand * Spin * h) % (2 * Math.PI));
            }
        }
        return push;
    }
    /// <summary>Is the SAS holding it still over the ground on its rotors (held level)?</summary>
    public static bool Hovering(Vessel v) => hoverBox.TryGetValue(v, out _);
    /// <summary>A hovering vessel's trim (world, m/s^2: the lean that holds it against a steady push, the tail rotor's).</summary>
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Vessel, StrongBox> hoverBox = new();
    sealed class StrongBox { public V3 V; }
    static class Hover
    {
        public static bool TryGetValue(Vessel v, out V3 t) { if (hoverBox.TryGetValue(v, out var b)) { t = b.V; return true; } t = new V3(); return false; }
        public static void Set(Vessel v, V3 t) => hoverBox.GetOrCreateValue(v).V = t;
        public static void Remove(Vessel v) => hoverBox.Remove(v);
    }

    /// <summary>Each rotor's push along its axis (Thrust, lo..hi) and across (S1, S2: at most its tilt x its push): their push along L as
    /// asked, none across it, and their torque (r x f and their hubs' moments) as asked, by weighted least squares (the tilt before the rest: <see
    /// cref="WTilt"/>), the least change from last step's that does it (a damped pseudo-inverse in the seven numbers asked for), those that
    /// reach a limit held there and the rest solved again.</summary>
    static void Allocate(List<RotorCell> rs, V3[] dirW, V3[] e1, V3[] e2, V3[] r, double[] lo, double[] hi, double[] full, double[] tilt, V3 L, double ask, V3 tq)
    {
        int n = rs.Count, m = 3 * n; double sw = Math.Sqrt(WTilt), sy = Math.Sqrt(WYaw), sf = Math.Sqrt(WSide);
        // the columns (7: their lift along L, their push across it and their torque, weighted), for each rotor's push, its push along E1
        // and along E2
        var g = new double[m, 7]; var x = new double[m]; var pin = new bool[m];
        void Col(int k, V3 f, V3 t)
        {
            double y = M.Dot(t, L), l = M.Dot(f, L); V3 fp = (f - L * l) * sf, tw = (t - L * y) * sw + L * (y * sy);
            g[k, 0] = l; g[k, 1] = fp.X; g[k, 2] = fp.Y; g[k, 3] = fp.Z; g[k, 4] = tw.X; g[k, 5] = tw.Y; g[k, 6] = tw.Z;
        }
        for (int i = 0; i < n; i++)
        {
            double hub = HubArm * rs[i].D.Diameter;
            Col(3 * i, dirW[i], M.Cross(r[i], dirW[i]));
            Col(3 * i + 1, e1[i], M.Cross(r[i], e1[i]) + M.Cross(dirW[i], e1[i]) * hub);
            Col(3 * i + 2, e2[i], M.Cross(r[i], e2[i]) + M.Cross(dirW[i], e2[i]) * hub);
            x[3 * i] = rs[i].Thrust; x[3 * i + 1] = rs[i].S1; x[3 * i + 2] = rs[i].S2;
            if (tilt[i] <= 0) { pin[3 * i + 1] = pin[3 * i + 2] = true; x[3 * i + 1] = x[3 * i + 2] = 0; }
        }
        // no more turning asked for than they can give at full power (each push from the middle of its range to its end, its tilt's at
        // half its push): what can't be had would only be bought with what can (a quick turn asked of a tandem's cyclic tilted it over)
        double capP = 0, capY = 0, ty = M.Dot(tq, L), pushY = 0; // (pushY: what turns it about their lift by their own pushes, a tail rotor's: all of it, the way asked)
        for (int i = 0; i < n; i++)
        {
            double hub = HubArm * rs[i].D.Diameter, mm = tilt[i] * .5 * full[i];
            void Cap(V3 t, double range) { double y = M.Dot(t, L); capP += (t - L * y).Len * range; capY += Math.Abs(y) * range; }
            { V3 t = M.Cross(r[i], dirW[i]); double y = M.Dot(t, L); capP += (t - L * y).Len * .5 * full[i] * (1 + rs[i].D.Reverse); pushY += Math.Abs(y) * full[i] * (y * ty >= 0 ? 1 : rs[i].D.Reverse); }
            Cap(M.Cross(r[i], e1[i]) + M.Cross(dirW[i], e1[i]) * hub, mm); Cap(M.Cross(r[i], e2[i]) + M.Cross(dirW[i], e2[i]) * hub, mm);
        }
        V3 tp = tq - L * ty;
        if (tp.Len > CapShare * capP) tp = tp * (CapShare * capP / tp.Len);
        double mostY = CapShare * capY + pushY; ty = Math.Clamp(ty, -mostY, mostY);
        V3 tqw = tp * sw + L * (ty * sy);
        var want = new double[] { ask, 0, 0, 0, tqw.X, tqw.Y, tqw.Z };
        double Mm(int k) => tilt[k / 3] * Math.Abs(x[k - k % 3]); // (a push across: at most its tilt x its push)
        double Lo(int k) => k % 3 == 0 ? lo[k / 3] : -Mm(k);
        double Hi(int k) => k % 3 == 0 ? hi[k / 3] : Mm(k);
        for (int k = 0; k < m; k++) x[k] = Math.Clamp(x[k], Lo(k), Hi(k)); // (each push before its two across)
        var A = new double[7, 8]; var dx = new double[m]; var res = new double[7];
        for (int it = 0; it < m + 2; it++)
        {
            for (int a = 0; a < 7; a++) { res[a] = want[a]; for (int j = 0; j < m; j++) res[a] -= g[j, a] * x[j]; }
            Array.Clear(A); double tr = 0;
            for (int j = 0; j < m; j++) { if (pin[j]) continue; for (int a = 0; a < 7; a++) { double ga = g[j, a]; if (ga == 0) continue; for (int b = a; b < 7; b++) A[a, b] += ga * g[j, b]; } }
            for (int a = 0; a < 7; a++) for (int b = 0; b < a; b++) A[a, b] = A[b, a];
            for (int a = 0; a < 7; a++) tr += A[a, a];
            if (tr <= 1e-12) break;
            for (int a = 0; a < 7; a++) { A[a, a] += tr * 1e-6; A[a, 7] = res[a]; }
            var d = Solve(A, 7); double big = 0;
            for (int j = 0; j < m; j++) { double s = 0; if (!pin[j]) for (int a = 0; a < 7; a++) s += g[j, a] * d[a]; dx[j] = s; big = Math.Max(big, Math.Abs(s)); }
            if (big < 1e-6) break;
            // as far along it as the first limit (each push's own; those across within what their push allows now): that one held there
            double step = 1; int hit = -1;
            for (int j = 0; j < m; j++)
            {
                if (pin[j] || dx[j] == 0) continue; double room = ((dx[j] > 0 ? Hi(j) : Lo(j)) - x[j]) / dx[j];
                if (room < step) { step = Math.Max(0, room); hit = j; }
            }
            for (int j = 0; j < m; j++) x[j] += dx[j] * step;
            if (hit >= 0) { x[hit] = dx[hit] > 0 ? Hi(hit) : Lo(hit); pin[hit] = true; }
            for (int k = 0; k < m; k++) if (k % 3 != 0) { double c = Math.Clamp(x[k], Lo(k), Hi(k)); if (c != x[k]) { x[k] = c; pin[k] = true; } }
            if (hit < 0) break;
        }
        for (int i = 0; i < n; i++) { rs[i].Thrust = x[3 * i]; rs[i].S1 = x[3 * i + 1]; rs[i].S2 = x[3 * i + 2]; }
    }
    /// <summary>Solves an n x n system (its right side in column n) by Gaussian elimination with partial pivoting.</summary>
    static double[] Solve(double[,] A, int n)
    {
        for (int c = 0; c < n; c++)
        {
            int p = c; for (int q = c + 1; q < n; q++) if (Math.Abs(A[q, c]) > Math.Abs(A[p, c])) p = q;
            if (p != c) for (int k = 0; k <= n; k++) (A[c, k], A[p, k]) = (A[p, k], A[c, k]);
            double piv = A[c, c]; if (Math.Abs(piv) < 1e-300) continue;
            for (int q = c + 1; q < n; q++) { double f = A[q, c] / piv; if (f == 0) continue; for (int k = c; k <= n; k++) A[q, k] -= f * A[c, k]; }
        }
        var d = new double[n];
        for (int c = n - 1; c >= 0; c--) { double s = A[c, n]; for (int k = c + 1; k < n; k++) s -= A[c, k] * d[k]; d[c] = Math.Abs(A[c, c]) < 1e-300 ? 0 : s / A[c, c]; }
        return d;
    }
}

/// <summary>A rotor (<see cref="Rotors"/>): it asks its network for the power it used last step and a little more (what it may take next),
/// and keeps the share of its rating it got ("supply") for the next step's physics. Right click: it turns the other way ("cw": two rotors
/// turning opposite ways cancel each other's torque).</summary>
public sealed class RotorBehavior : BlockBehavior, IEnergyMachine
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override bool Usable => true;
    public override bool OnUse(BlockPos p, int id, int state)
    {
        var e = BlockStates.EntityOrNew(p, id); e.SetNum("cw", e.Num("cw") > .5 ? 0 : 1);
        UI.Note($"Rotor: turns {Way(e, id)} (its torque turns the vessel the other way)", 2.5); return true;
    }
    /// <summary>Which way it turns, seen from where it pushes to (above a helicopter's rotor).</summary>
    static string Way(BlockEntity e, int id) => (DEFS[id]?.Vessel?.Rotor?.Hand ?? 1) * (e.Num("cw") > .5 ? -1 : 1) > 0 ? "anticlockwise" : "clockwise";
    static double Want(BlockEntity e) => e.Pos.V != 0 && e.Pos.Vessel is { } v && DEFS[e.BlockId]?.Vessel?.Rotor is { } d && (v.Throttle > 0 || e.Num("load") > 0) ? d.Power * Math.Min(1, e.Num("load") + Rotors.Headroom) : 0;
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p) { double w = Want(e); if (w > 0) p.Demand = w * dt; }
    public void Settle(BlockEntity e, double dt, double made, double got)
    {
        double w = Want(e), d = DEFS[e.BlockId]?.Vessel?.Rotor?.Power ?? 1;
        e.SetNum("supply", w > 0 ? Math.Clamp(got / (w * dt), 0, 1) * w / d : 0); e.SetNum("powered", w > 0 ? Math.Clamp(got / (w * dt), 0, 1) : 0);
    }
    public override void OnTick(BlockEntity e, double dt) { if (!EnergyNet.NetOf.ContainsKey(e.Pos.Key)) { e.SetNum("supply", 0); e.SetNum("powered", 0); } }
    public override string Describe(BlockEntity e)
    {
        var d = DEFS[e.BlockId]?.Vessel?.Rotor; double P = (d?.Power ?? 0) * WaterMachines.JoulesPerE;
        return $"ROTOR ({Way(e, e.BlockId).ToUpperInvariant()}): {(e.Num("load") > 0 ? $"TURNING, {e.Num("load") * 100:0} % OF ITS POWER" : "STOPPED")}  UP TO {Units.P(d?.Power ?? 0)} FROM ITS NETWORK, {d?.Diameter ?? 0:0.0} M ACROSS" +
               (e.Pos.Vessel != null && e.Num("load") > 0 && e.Num("powered") < .99 ? $"  (POWERED {e.Num("powered") * 100:0} %)" : "");
    }
}

/// <summary>A gas turbine (VESSELS.md section 51): up to its power for its network when it is used (made on demand), burning its fuel from
/// the tanks its fuel lines reach (as an engine's) with the oxygen of the air outside: as much as that oxygen allows (Earth's at sea level
/// its rating, at most 1.2 times), none in a vacuum or under water. Its fuel's heat x its efficiency is what it makes.</summary>
public sealed class GasTurbineBehavior : BlockBehavior, IEnergyMachine
{
    const double Earth02 = .2095;
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public static double EPerKg(VesselPart.TurbineDef d) => Propellants.Lhv(d.Fuel) * d.Efficiency / WaterMachines.JoulesPerE;
    static bool Find(BlockEntity e, out Vessel v, out VesselPhysics.Info inf, out VesselPhysics.EngineCell c, out VesselPart.TurbineDef d)
    {
        v = null; inf = null; c = null; d = DEFS[e.BlockId]?.Vessel?.Turbine; if (d == null || e.Pos.V == 0 || e.Pos.Vessel is not { } vv) return false;
        v = vv; inf = VesselPhysics.Get(v); long k = Vessel.CellKey(e.Pos.X, e.Pos.Y, e.Pos.Z);
        foreach (var t in inf.Turbines) if (t.Key == k) { c = t; return true; }
        return false;
    }
    /// <summary>The share of its rating the air there lets it make (its oxygen against Earth's at sea level, at most 1.2; none under water).</summary>
    static double AirShare(Vessel v, VesselPhysics.EngineCell c)
    {
        double o2 = VesselPhysics.BarOverride is double b ? b * Earth02 : Atmosphere.Outside(v.ToWorld(c.At).Len).O2Bar;
        var hs = v.Hydro; double wet = hs is { InLiquid: true } ? Math.Clamp(hs.Level - M.Dot(c.At, hs.UpL) + .5, 0, 1) : 0;
        if (wet > 0 && Buoyancy.DryAt(v.ToWorld(c.At))) wet = 0; // (under the waterline in a dry hull: a ship's engine room is not under water)
        return Math.Min(1.2, o2 / (VesselPart.SeaBar * Earth02)) * (1 - wet);
    }
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p)
    {
        if (e.Pos.V == 0)
        {   // on the ground: methane from tanks touching it or on its liquid pipes, oxygen as every fire takes it
            if (DEFS[e.BlockId]?.Vessel?.Turbine is not { } g || !e.Pos.Loaded) return; double has = LiquidLines.Has(e, g.Fuel); bool can = Fire.Can(e); double share = Atmosphere.CanBurn(e) ? Math.Min(1.2, Atmosphere.At(e.Pos).O2Bar / (VesselPart.SeaBar * Earth02)) : can ? 1 : 0; e.SetNum("fuel", has); e.SetNum("air", share); if (has > 0 && share > .01) p.DispatchStore = Math.Min(g.Power * share * dt, has * EPerKg(g)); return;
        }
        if (!Find(e, out var v, out var inf, out var c, out var d)) { e.SetNum("fuel", 0); return; }
        double kg = VesselPhysics.Available(v, inf, c, d.Fuel), air = AirShare(v, c); e.SetNum("fuel", kg); if (air <= .01 && Fire.Tank(e) > .01) { air = 1; e.SetNum("tank_o2", 1); } else e.Numbers.Remove("tank_o2"); e.SetNum("air", air);
        if (kg > 0 && air > .01) p.DispatchStore = Math.Min(d.Power * air * dt, kg * EPerKg(d));
    }
    public void Settle(BlockEntity e, double dt, double made, double got)
    {
        WaterMachines.Show(e, "power", made / dt);
        if (made > 0 && e.Pos.V == 0 && DEFS[e.BlockId]?.Vessel?.Turbine is { } g) { double kg0 = LiquidLines.Take(e, g.Fuel, made / EPerKg(g)); Fire.Use(e, kg0 * Fire.PerKgMethane, .5); e.SetNum("burned", e.Num("burned") + kg0); e.SetNum("made", e.Num("made") + made); return; }
        if (made > 0 && Find(e, out var v, out var inf, out var c, out var d)) { double kg = made / EPerKg(d); if (e.Num("tank_o2") > 0 || GasRooms.Around(e.Pos) != null) Fire.Use(e, kg * Fire.PerKgMethane, .5); VesselPhysics.Drain(v, inf, c, d.Fuel, kg); e.SetNum("burned", e.Num("burned") + kg); e.SetNum("made", e.Num("made") + made); }
    }
    public override string Describe(BlockEntity e)
    {
        var d = DEFS[e.BlockId]?.Vessel?.Turbine; if (d == null) return "";
        if (e.Num("fuel") <= 0) return $"GAS TURBINE: NO FUEL ({d.Fuel.Replace('_', ' ').ToUpperInvariant()} IN A TANK TOUCHING IT OR ON ITS LIQUID PIPES)";
        if (e.Num("air") <= .01) return "GAS TURBINE: " + Fire.Why(e.Pos);
        return $"GAS TURBINE: {Units.P(e.Num("power"))} / {Units.P(d.Power * Math.Min(1.2, e.Num("air")))} ON DEMAND  FUEL {Mass.Text(e.Num("fuel"))} ({Units.E(EPerKg(d))} A KG)";
    }
}
