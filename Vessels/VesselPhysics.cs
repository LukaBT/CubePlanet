namespace CubePlanet;

/// <summary>
/// Rigid-body flight of vessels (VESSELS.md section 4): fixed steps of <see cref="Step"/> s in the planet-centred frame, double precision.
/// Forces: gravity (PlanetBody, at the centre of mass), engine thrust at each burning engine (off-centre engines turn the vessel), flat-plate
/// drag on each of the six local face directions at its centre of pressure (fins behind the centre of mass keep it straight), steering torque
/// (reaction wheels and engine gimbal; SAS damps rotation). Ground contact: the vessel's outer corners against the planet's blocks, with
/// impulses (bounce 0.1, friction 0.8) at the touching points so it can tip over; an impact faster than a block's crash_speed breaks it.
/// </summary>
public static class VesselPhysics
{
    public const double Step = .02, Bounce = .1, Friction = .8;
    /// <summary>Test hooks: gravity as a function of the world point, air density (kg/m^3) and pressure (bar); no ground contact.</summary>
    public static Func<V3, V3> GravityOverride; public static double? DensityOverride, BarOverride; public static bool NoContacts;
    /// <summary>Tests with GravityOverride: its mu when it is an inverse-square pull (orbits on rails); null: never on rails.</summary>
    public static double? MuOverride;

    public sealed class EngineCell { public int X, Y, Z; public long Key; public VesselPart.EngineDef D; public V3 Dir, At; public int Seg; public bool Out; public double Fire; }
    public sealed class TankCell { public int X, Y, Z; public string Prop; public int Seg; }
    public sealed class DecouplerCell { public int X, Y, Z; public V3 North; public double Impulse; }
    /// <summary>What a vessel is made of, worked out again whenever its cells change (Vessel.Ver).</summary>
    public sealed class Info
    {
        public int Ver;
        public readonly List<EngineCell> Engines = new(); public readonly List<TankCell> Tanks = new(); public readonly List<DecouplerCell> Decouplers = new();
        /// <summary>Segment of each cell: the parts the vessel would fall into if every decoupler fired (a decoupler stays with its south side).</summary>
        public readonly Dictionary<long, int> Seg = new(); public readonly List<int> SegMinY = new();
        /// <summary>Per local face direction (+x, -x, +y, -y, +z, -z): sum of drag_cd x 1 m^2 over the faces seen from that side, and their centre.</summary>
        public readonly double[] CdA = new double[6]; public readonly V3[] Cp = new V3[6];
        /// <summary>Per face direction: sum of drag_cd (|d|^2 1 - d d^T) over those faces, d from the centre of pressure: the drag of a
        /// turning vessel spread along it (one end into the air, the other away), which damps its rotation.</summary>
        public readonly double[][,] Spread = new double[6][,];
        /// <summary>Outer corners (local) and the cell each belongs to: what touches the ground.</summary>
        public readonly List<(V3 p, int x, int y, int z)> Shell = new();
        public double WheelTorque;
        public (int x, int y, int z)? Pod;
        /// <summary>Docking ports: cell (a Docking Hatch: its main part), the local direction of the docking face, the middle of the cells
        /// of its face (cell coordinates; a 1 m port: its own cell) and its size (m).</summary>
        public readonly List<(int x, int y, int z, V3 n, V3 c, int size)> Ports = new();
        /// <summary>Most acceleration RCS gives along +x, -x, +y, -y, +z, -z per kg of vessel (N; divide by the mass).</summary>
        public readonly double[] RcsForce = new double[6];
    }
    public static Info Get(Vessel v) => v.InfoCache != null && v.InfoCache.Ver == v.Ver ? v.InfoCache : v.InfoCache = Analyse(v);

    static readonly V3[] Dirs = { new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1) };
    /// <summary>Local direction of a block's north face in its state (the engine nozzle, the decoupler's letting-go side).</summary>
    public static V3 NorthDir(BlockDefinition d, int state)
    {
        var f = d.State.Find("facing"); string s = f == null ? "north" : f.Values[f.Index((uint)state)];
        return s switch { "east" => Dirs[0], "west" => Dirs[1], "up" => Dirs[2], "down" => Dirs[3], "south" => Dirs[4], _ => Dirs[5] };
    }
    static (int, int, int) I3(V3 d) => ((int)Math.Round(d.X), (int)Math.Round(d.Y), (int)Math.Round(d.Z));
    /// <summary>Is the face between cells a and b (neighbours) cut by a decoupler (a decoupler lets go of the cell on its north side)?</summary>
    public static bool Cut(Vessel v, int ax, int ay, int az, int bx, int by, int bz)
    {
        bool C(int x, int y, int z, int nx, int ny, int nz)
        {
            int id = v.Get(x, y, z); var d = id > 0 ? DEFS[id] : null; if (d?.Vessel is not { Decoupler: true }) return false;
            var (dx, dy, dz) = I3(NorthDir(d, v.StateAt(x, y, z))); return x + dx == nx && y + dy == ny && z + dz == nz;
        }
        return C(ax, ay, az, bx, by, bz) || C(bx, by, bz, ax, ay, az);
    }

    static Info Analyse(Vessel v)
    {
        var inf = new Info { Ver = v.Ver }; var cells = v.Cells().ToList();
        foreach (var (x, y, z, id, st) in cells)
        {
            var d = DEFS[id]; var p = d?.Vessel; if (p == null) continue;
            if (p.Engine != null) inf.Engines.Add(new EngineCell { X = x, Y = y, Z = z, Key = Vessel.CellKey(x, y, z), D = p.Engine, Dir = -NorthDir(d, st), At = new V3(x + .5, y + .5, z + .5) });
            if (p.Tank != null) inf.Tanks.Add(new TankCell { X = x, Y = y, Z = z, Prop = p.Tank.Propellant });
            if (p.Decoupler) inf.Decouplers.Add(new DecouplerCell { X = x, Y = y, Z = z, North = NorthDir(d, st), Impulse = p.DecouplerImpulse });
            if (p.Command && inf.Pod == null) inf.Pod = (x, y, z);
            if (p.DockingPort && (d.Parts.Length == 0 || d.PartOf((uint)st) == 0))
            {
                V3 c = new(x, y, z);
                if (d.Parts.Length > 0) { var ps = VesselEditing.Parts(v, x, y, z); c = new V3(ps.Average(q => q.x), ps.Average(q => q.y), ps.Average(q => q.z)); }
                inf.Ports.Add((x, y, z, NorthDir(d, st), c, Math.Max(1, (int)Math.Round(p.DockingSize))));
            }
            inf.WheelTorque += p.WheelTorque;
        }
        // segments: flood fill with every decoupler's north face cut
        foreach (var (x, y, z, _, _) in cells)
        {
            if (inf.Seg.ContainsKey(Vessel.CellKey(x, y, z))) continue;
            int s = inf.SegMinY.Count; inf.SegMinY.Add(y); var q = new Queue<(int, int, int)>(); q.Enqueue((x, y, z)); inf.Seg[Vessel.CellKey(x, y, z)] = s;
            while (q.Count > 0)
            {
                var (cx, cy, cz) = q.Dequeue(); inf.SegMinY[s] = Math.Min(inf.SegMinY[s], cy);
                for (int k = 0; k < 6; k++)
                {
                    int nx = cx + DX[k], ny = cy + DY[k], nz = cz + DZ[k]; long nk = Vessel.CellKey(nx, ny, nz);
                    if (v.Get(nx, ny, nz) == 0 || inf.Seg.ContainsKey(nk) || Cut(v, cx, cy, cz, nx, ny, nz)) continue;
                    inf.Seg[nk] = s; q.Enqueue((nx, ny, nz));
                }
            }
        }
        foreach (var e in inf.Engines) e.Seg = inf.Seg[e.Key];
        foreach (var e in inf.Engines) if (e.D.Rcs) for (int k = 0; k < 6; k++) inf.RcsForce[k] += e.D.ThrustVac * Math.Max(0, M.Dot(e.Dir, Dirs[k]));
        foreach (var t in inf.Tanks) t.Seg = inf.Seg[Vessel.CellKey(t.X, t.Y, t.Z)];
        // drag: for each face direction the outermost cell of every line of cells along it (the silhouette from that side)
        for (int k = 0; k < 6; k++)
        {
            int ax = k / 2; bool pos = k % 2 == 0; var ends = new Dictionary<(int, int), (int x, int y, int z)>();
            foreach (var (x, y, z, _, _) in cells)
            {
                int along = ax == 0 ? x : ax == 1 ? y : z; var line = ax == 0 ? (y, z) : ax == 1 ? (x, z) : (x, y);
                if (!ends.TryGetValue(line, out var e)) { ends[line] = (x, y, z); continue; }
                int ea = ax == 0 ? e.x : ax == 1 ? e.y : e.z;
                if (pos ? along > ea : along < ea) ends[line] = (x, y, z);
            }
            double sum = 0; V3 c = new();
            foreach (var (x, y, z) in ends.Values) { double cd = DEFS[v.Get(x, y, z)]?.DragCd ?? 1.05; sum += cd; c += (new V3(x + .5, y + .5, z + .5) + Dirs[k] * .5) * cd; }
            inf.CdA[k] = sum; inf.Cp[k] = sum > 0 ? c / sum : new V3();
            var J = new double[3, 3];
            foreach (var (x, y, z) in ends.Values)
            {
                double cd = DEFS[v.Get(x, y, z)]?.DragCd ?? 1.05; V3 d = new V3(x + .5, y + .5, z + .5) + Dirs[k] * .5 - inf.Cp[k];
                double[] a = { d.X, d.Y, d.Z }; double d2 = d.Len2;
                for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) J[i, j] += cd * ((i == j ? d2 : 0) - a[i] * a[j]);
            }
            inf.Spread[k] = J;
        }
        // shell: the corners of every cell with an open face
        var seen = new HashSet<(int, int, int)>();
        foreach (var (x, y, z, _, _) in cells)
        {
            bool open = false; for (int k = 0; k < 6 && !open; k++) open = v.Get(x + DX[k], y + DY[k], z + DZ[k]) == 0;
            if (!open) continue;
            for (int i = 0; i < 8; i++) { var c = (x + (i & 1), y + ((i >> 1) & 1), z + ((i >> 2) & 1)); if (seen.Add(c)) inf.Shell.Add((new V3(c.Item1, c.Item2, c.Item3), x, y, z)); }
        }
        return inf;
    }

    // ---------- 3 x 3 helpers (world inertia = R I R^T, R = the frame's axes as columns) ----------
    public static double[,] WorldInertia(Vessel v)
    {
        var I = v.Inertia(); var R = new[,] { { v.Ex.X, v.Ey.X, v.Ez.X }, { v.Ex.Y, v.Ey.Y, v.Ez.Y }, { v.Ex.Z, v.Ey.Z, v.Ez.Z } };
        var o = new double[3, 3];
        for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) { double s = 0; for (int a = 0; a < 3; a++) for (int b = 0; b < 3; b++) s += R[i, a] * I[a, b] * R[j, b]; o[i, j] = s; }
        return o;
    }
    public static V3 Mul(double[,] A, V3 x) => new(A[0, 0] * x.X + A[0, 1] * x.Y + A[0, 2] * x.Z, A[1, 0] * x.X + A[1, 1] * x.Y + A[1, 2] * x.Z, A[2, 0] * x.X + A[2, 1] * x.Y + A[2, 2] * x.Z);
    public static double[,] Inv(double[,] a)
    {
        double det = a[0, 0] * (a[1, 1] * a[2, 2] - a[1, 2] * a[2, 1]) - a[0, 1] * (a[1, 0] * a[2, 2] - a[1, 2] * a[2, 0]) + a[0, 2] * (a[1, 0] * a[2, 1] - a[1, 1] * a[2, 0]);
        if (Math.Abs(det) < 1e-30) return new double[3, 3];
        double k = 1 / det; var o = new double[3, 3];
        o[0, 0] = (a[1, 1] * a[2, 2] - a[1, 2] * a[2, 1]) * k; o[0, 1] = (a[0, 2] * a[2, 1] - a[0, 1] * a[2, 2]) * k; o[0, 2] = (a[0, 1] * a[1, 2] - a[0, 2] * a[1, 1]) * k;
        o[1, 0] = (a[1, 2] * a[2, 0] - a[1, 0] * a[2, 2]) * k; o[1, 1] = (a[0, 0] * a[2, 2] - a[0, 2] * a[2, 0]) * k; o[1, 2] = (a[0, 2] * a[1, 0] - a[0, 0] * a[1, 2]) * k;
        o[2, 0] = (a[1, 0] * a[2, 1] - a[1, 1] * a[2, 0]) * k; o[2, 1] = (a[0, 1] * a[2, 0] - a[0, 0] * a[2, 1]) * k; o[2, 2] = (a[0, 0] * a[1, 1] - a[0, 1] * a[1, 0]) * k;
        return o;
    }
    /// <summary>Angular momentum about the vessel's own centre of mass (world).</summary>
    public static V3 SpinMomentum(Vessel v) => Mul(WorldInertia(v), v.AngVel);

    // ---------- stepping ----------
    /// <summary>Runs every awake vessel for dt seconds of game time (time warp included) in steps of at most Step (at most 250 a frame).</summary>
    public static void Tick(double dt)
    {
        if (Vessels.All.Count == 0 || dt <= 0) return;
        double most = LaunchAutopilot.MaxDt; // the launch autopilot steers in short steps (time warp would give it one long one a frame)
        if (dt > most * 1.0001) { int k = Math.Min((int)Math.Ceiling(dt / most), 400); for (int i = 0; i < k; i++) TickOnce(dt / k); return; }
        TickOnce(dt);
    }
    static void TickOnce(double dt)
    {
        LaunchAutopilot.Step(dt); VesselDocking.AssistStep(dt);
        foreach (var v in Vessels.All.ToList())
        {
            if (!Vessels.All.Contains(v)) continue;
            v.RefreshContents(); if (Pilot.V == v) Pilot.UpdateMass();
            if (v.Asleep && !(v.Engines.Count > 0 && v.Throttle > 0) && v.Trans.Len2 == 0) continue;
            v.Asleep = false;
            if (CanCoast(v)) { Coast(v, dt); continue; }
            int n = Math.Clamp((int)Math.Ceiling(dt / Step), 1, 250); double h = Math.Min(dt / n, .1);
            for (int i = 0; i < n && !v.Asleep && Vessels.All.Contains(v); i++) StepOnce(v, h);
        }
        VesselDocking.Tick(dt);
    }

    /// <summary>Coasting on rails: no engine, RCS, steering or autopilot, no air, not turning (nothing for SAS to do).</summary>
    static bool CanCoast(Vessel v)
    {
        if ((v.Engines.Count > 0 && v.Throttle > 0) || v.Trans.Len2 > 0 || v.Pitch != 0 || v.Yaw != 0 || v.Roll != 0 || VesselDocking.Assist == v) return false;
        if (v.AngVel.Len2 > 1e-12 || v.Count == 0 || v.Mass <= 0) return false;
        V3 c = v.ToWorld(v.CoM); return OnRails(c, v.BoundsRadius * 2) && DensityAt(c) == 0;
    }
    /// <summary>A coasting vessel moves along its orbit in one step however long (time warp), turning at its (tiny) spin.</summary>
    static void Coast(Vessel v, double dt)
    {
        V3 comL = v.CoM, comW = v.ToWorld(comL);
        Kepler.Advance(ref v.Rail, ref comW, ref v.Vel, new V3(), dt, RailMu);
        V3 w = v.AngVel; double ang = w.Len * dt;
        if (ang > 1e-14) { V3 ax = w / w.Len; v.Ex = M.Rot(v.Ex, ax, ang); v.Ey = M.Rot(v.Ey, ax, ang); v.Ez = M.Rot(v.Ez, ax, ang); }
        Orthonormalise(v); v.Pos = comW - v.DirToWorld(comL); v.Home = false;
        foreach (var e in Get(v).Engines) e.Fire = 0;
    }

    /// <summary>What the last step saw (HUD, tests): outside pressure (bar), air density, thrust (N), ground contacts.</summary>
    public sealed class Telemetry { public double Bar, Rho, Thrust, Drag; public int Contacts; }
    public static readonly Telemetry Last = new();

    /// <summary>Gravity (m/s^2) at a world point: what vessels and the player in free flight fall with.</summary>
    /// <summary>Gravity felt aboard at world point w (m/s^2, world frame): a vessel at rest on the ground feels the planet's pull, a flying
    /// one only what its thrust and drag add (minus a tiny tidal part): nothing in orbit.</summary>
    public static V3 FeltAt(Vessel v, V3 w) => v.Asleep ? GravityAt(w) : GravityAt(w) - GravityAt(v.ToWorld(v.CoM)) - v.Accel;
    public static V3 GravityAt(V3 p) => GravityOverride?.Invoke(p) ?? p / -p.Len * PlanetBody.Gravity(p.Len);
    /// <summary>mu (m^3/s^2) of the gravity orbits follow; 0 when gravity is not mu / r^2 (a test's uniform pull).</summary>
    public static double RailMu => GravityOverride == null ? PlanetBody.Mu : MuOverride ?? 0;
    /// <summary>Above the highest ground (plus the body's size and a margin), gravity is exactly mu / r^2 and nothing can touch the
    /// ground: the centre of mass follows its orbit (Kepler.Advance) instead of steps. Lower, the steps of before (ground contacts).</summary>
    public static bool OnRails(V3 com, double size) => RailMu > 0 && com.Len - size > R + HMAX + 64;
    /// <summary>Air density (kg/m^3) at a world point.</summary>
    public static double DensityAt(V3 p) => DensityOverride ?? Atmosphere.Outside(p.Len).Density;

    public static void StepOnce(Vessel v, double h)
    {
        var inf = Get(v); double m = v.Mass; if (m <= 0 || v.Count == 0) return;
        V3 comL = v.CoM, comW = v.ToWorld(comL); double r = comW.Len; V3 up = comW / r;
        V3 g = GravityAt(comW);
        double rho, bar;
        if (DensityOverride.HasValue && BarOverride.HasValue) { rho = DensityOverride.Value; bar = BarOverride.Value; }
        else { var air = Atmosphere.Outside(r); rho = DensityOverride ?? air.Density; bar = BarOverride ?? air.Bar; }
        // F: every force but gravity (gravity is the orbit's, or added when integrating below)
        V3 F = new(), T = new(); V3 w = v.AngVel; double thrustSum = 0, gimbalTorque = 0, dragSum = 0;
        // ---- engines: propellant from the tanks of their own segment, thrust at the engine
        bool rcs = v.Trans.Len2 > 1e-12;
        if ((v.Engines.Count > 0 && v.Throttle > 0) || rcs)
            foreach (var e in inf.Engines)
            {
                // RCS: in proportion to how much the commanded translation points its way; engines: lit ones at the throttle
                double thr = e.D.Rcs ? Math.Clamp(M.Dot(e.Dir, v.Trans), 0, 1) : v.Engines.Contains(e.Key) ? Math.Clamp(v.Throttle, 0, 1) : 0;
                e.Fire = 0; if (thr <= 0) continue;
                double needF = e.D.FuelFlow * thr * h, needO = e.D.OxidizerFlow * thr * h;
                double frac = Math.Min(Available(v, inf, e.Seg, e.D.Fuel) / Math.Max(needF, 1e-12), needO > 0 ? Available(v, inf, e.Seg, e.D.Oxidizer) / needO : 1);
                frac = Math.Clamp(frac, 0, 1); e.Out = frac <= 0;
                if (frac <= 0) continue;
                Drain(v, inf, e.Seg, e.D.Fuel, needF * frac); if (needO > 0) Drain(v, inf, e.Seg, e.D.Oxidizer, needO * frac);
                double f = e.D.Thrust(bar) * thr * frac; e.Fire = thr * frac; if (!e.D.Rcs) thrustSum += f;
                V3 dirW = v.DirToWorld(e.Dir), at = v.ToWorld(e.At); F += dirW * f; T += M.Cross(at - comW, dirW * f);
                gimbalTorque += f * Math.Sin(e.D.Gimbal * Math.PI / 180) * (e.At - comL).Len;
            }
        else foreach (var e in inf.Engines) e.Fire = 0;
        // ---- drag: each face direction the flow meets, at its centre of pressure (its own velocity there), and the damping of the drag
        //      spread along the vessel: -1/2 rho |v| c Spread w (limited so it never more than halves the spin in one step)
        V3 wl = new(M.Dot(w, v.Ex), M.Dot(w, v.Ey), M.Dot(w, v.Ez)), Td = new();
        if (rho > 0)
            for (int k = 0; k < 6; k++)
            {
                if (inf.CdA[k] <= 0) continue;
                V3 nW = v.DirToWorld(Dirs[k]), cpW = v.ToWorld(inf.Cp[k]), vcp = v.Vel + M.Cross(w, cpW - comW);
                double s2 = vcp.Len2; if (s2 < 1e-12) continue;
                double s = Math.Sqrt(s2); V3 vh = vcp / s; double c = M.Dot(nW, vh); if (c <= 0) continue;
                V3 f = vh * (-.5 * rho * s2 * inf.CdA[k] * c); F += f; T += M.Cross(cpW - comW, f); dragSum += f.Len;
                if (wl.Len2 > 1e-12) Td += v.DirToWorld(Mul(inf.Spread[k], wl)) * (-.5 * rho * s * c);
            }
        // ---- steering: reaction wheels + engine gimbal; SAS holds the attitude when nothing is pressed
        var Iw = WorldInertia(v); var Ii = Inv(Iw);
        if (Td.Len2 > 0) { double dw = (Mul(Ii, Td) * h).Len, lim = .5 * w.Len; T += dw > lim ? Td * (lim / dw) : Td; }
        double tmax = inf.WheelTorque + gimbalTorque; V3 u = new(v.Pitch, v.Roll, v.Yaw);
        if (tmax > 0)
        {
            if (u.Len2 > 1e-9) T += v.DirToWorld(u) * tmax;
            else if (v.Sas) { V3 damp = Mul(Iw, w) * (-1 / .3); double dl = damp.Len; T += dl > tmax ? damp * (tmax / dl) : damp; }
        }
        v.Accel = F / m;
        // ---- integrate: on rails the centre of mass follows its orbit exactly (the other forces change the orbit); lower, semi-implicit Euler
        if (OnRails(comW, v.BoundsRadius * 2)) Kepler.Advance(ref v.Rail, ref comW, ref v.Vel, F * (h / m), h, RailMu);
        else { v.Rail = null; v.Vel += (g * m + F) * (h / m); comW += v.Vel * h; }
        w += Mul(Ii, T - M.Cross(w, Mul(Iw, w))) * h; v.AngVel = w;
        double ang = w.Len * h;
        if (ang > 1e-14) { V3 ax = w / w.Len; v.Ex = M.Rot(v.Ex, ax, ang); v.Ey = M.Rot(v.Ey, ax, ang); v.Ez = M.Rot(v.Ez, ax, ang); }
        Orthonormalise(v);
        v.Pos = comW - v.DirToWorld(comL);
        if (v.Vel.Len2 > 1e-8 || w.Len2 > 1e-8) v.Home = false;
        Last.Bar = bar; Last.Rho = rho; Last.Thrust = thrustSum; Last.Drag = dragSum;
        // ---- the ground
        int contacts = NoContacts ? 0 : Contacts(v, inf, comL, Iw, Ii);
        Last.Contacts = contacts;
        bool burning = thrustSum > 0;
        if (contacts > 0 && !burning && v.Vel.Len < .08 && v.AngVel.Len < .03) { v.SleepT += h; if (v.SleepT > .5) { v.Asleep = true; v.Vel = new V3(); v.AngVel = new V3(); v.SleepT = 0; } }
        else v.SleepT = 0;
    }

    static void Orthonormalise(Vessel v)
    {
        double hand = M.Dot(M.Cross(v.Ex, v.Ey), v.Ez) < 0 ? -1 : 1;
        V3 ey = M.Nrm(v.Ey), ex = M.Nrm(v.Ex - ey * M.Dot(v.Ex, ey)); v.Ey = ey; v.Ex = ex; v.Ez = M.Cross(ex, ey) * hand;
    }

    static double Available(Vessel v, Info inf, int seg, string prop)
    {
        double s = 0; foreach (var t in inf.Tanks) if (t.Seg == seg && t.Prop == prop) s += v.Entity(t.X, t.Y, t.Z)?.Num("fill") ?? 0; return s;
    }
    /// <summary>Takes kg of a propellant from the segment's tanks, from each in proportion to what it holds.</summary>
    static void Drain(Vessel v, Info inf, int seg, string prop, double kg)
    {
        double have = Available(v, inf, seg, prop); if (have <= 0 || kg <= 0) return; double k = Math.Min(1, kg / have);
        foreach (var t in inf.Tanks)
        {
            if (t.Seg != seg || t.Prop != prop) continue;
            var e = v.Entity(t.X, t.Y, t.Z); if (e == null) continue;
            double was = e.Num("fill"), take = was * k; e.SetNum("fill", was - take); v.AdjustMass(t.X, t.Y, t.Z, -take);
        }
    }

    /// <summary>Shell corners inside the planet's blocks: impulses that stop them going in (and friction), pushed back out; returns how many touch.</summary>
    static int Contacts(Vessel v, Info inf, V3 comL, double[,] Iw, double[,] Ii)
    {
        V3 comW = v.ToWorld(comL); if (comW.Len - R > HMAX + v.BoundsRadius + 2 && comW.Len > R) return 0;
        var cs = new List<(V3 r, V3 n, double depth, int x, int y, int z)>();
        foreach (var (p, x, y, z) in inf.Shell)
        {
            V3 w = v.ToWorld(p); if (!Collision.TerrainSolidAt(w.X, w.Y, w.Z)) continue;
            V3 n = M.Nrm(w); double d = 1.5;
            for (double s = .05; s <= 1.5; s += .05)
            {
                V3 q = w + n * s; if (Collision.TerrainSolidAt(q.X, q.Y, q.Z)) continue;
                double lo = s - .05, hi = s; for (int b = 0; b < 6; b++) { double mid = (lo + hi) * .5; V3 qm = w + n * mid; if (Collision.TerrainSolidAt(qm.X, qm.Y, qm.Z)) lo = mid; else hi = mid; }
                d = hi; break;
            }
            cs.Add((w - comW, n, d, x, y, z));
        }
        if (cs.Count == 0) return 0;
        double m = v.Mass; V3 vel = v.Vel, om = v.AngVel; var impact = new double[cs.Count];
        for (int it = 0; it < 6; it++)
            for (int i = 0; i < cs.Count; i++)
            {
                var (r, n, _, _, _, _) = cs[i];
                V3 vp = vel + M.Cross(om, r); double vn = M.Dot(vp, n); if (it == 0) impact[i] = Math.Max(0, -vn);
                if (vn >= 0) continue;
                double k = 1 / m + M.Dot(n, M.Cross(Mul(Ii, M.Cross(r, n)), r)), j = -(1 + (it == 0 ? Bounce : 0)) * vn / k;
                vel += n * (j / m); om += Mul(Ii, M.Cross(r, n * j));
                V3 vp2 = vel + M.Cross(om, r), vt = vp2 - n * M.Dot(vp2, n); double vtl = vt.Len;
                if (vtl > 1e-6)
                {
                    V3 t = vt / vtl; double kt = 1 / m + M.Dot(t, M.Cross(Mul(Ii, M.Cross(r, t)), r)), jt = Math.Min(vtl / kt, Friction * j);
                    vel -= t * (jt / m); om -= Mul(Ii, M.Cross(r, t * jt));
                }
            }
        v.Vel = vel; v.AngVel = om;
        double deepest = cs.Max(c => c.depth); V3 upC = M.Nrm(comW); if (deepest > .01) v.Pos += upC * ((deepest - .01) * .8);
        // crashes: a corner that hit faster than its block can take breaks that block
        var broken = new HashSet<(int, int, int)>();
        for (int i = 0; i < cs.Count; i++) { var c = cs[i]; int id = v.Get(c.x, c.y, c.z); if (id != 0 && impact[i] > (DEFS[id]?.CrashSpeed ?? 10)) broken.Add((c.x, c.y, c.z)); }
        if (broken.Count > 0) VesselSplit.Break(v, broken);
        return cs.Count;
    }
}
