namespace CubePlanet;

/// <summary>
/// Docking (VESSELS.md section 8). Two docking ports of different vessels join when, for <see cref="Hold"/> s, their docking faces are within
/// <see cref="MaxGap"/> m of each other and <see cref="MaxSide"/> m sideways, both vessels' grids line up within <see cref="MaxAngle"/>
/// degrees (facing opposite and roll a multiple of 90 degrees: the merged grid has to be one of the 24 turns of the other), and they move
/// alike (<see cref="MaxRelV"/> m/s, <see cref="MaxRelW"/> degrees/s). Then the smaller one's blocks go into the other's grid (turned, block
/// facings turned with them), momentum and angular momentum kept. Undocking (right-click a docked port, or U in the seat) splits at the
/// two ports with a small push. The docking autopilot (<see cref="Assist"/>, Y in the seat) flies a vessel with RCS and reaction wheels
/// onto the nearest free port of another vessel.
/// </summary>
public static class VesselDocking
{
    public const double MaxGap = .3, MaxSide = .2, MaxAngle = 5, MaxRelV = .3, MaxRelW = 2, Hold = .5, UndockImpulse = 150;
    static readonly Dictionary<(int, int, long, long), double> held = new();
    /// <summary>Vessel pairs just undocked: they can't dock again until their ports are a metre apart.</summary>
    static readonly HashSet<(int, int)> apart = new();
    public static string LastMessage;

    public sealed class Port { public Vessel V; public int X, Y, Z; public V3 N; public V3 Face => V.ToWorld(new V3(X + .5, Y + .5, Z + .5) + N * .5); public V3 NW => V.DirToWorld(N); }
    public static IEnumerable<Port> Ports(Vessel v) => VesselPhysics.Get(v).Ports.Select(p => new Port { V = v, X = p.x, Y = p.y, Z = p.z, N = p.n });
    /// <summary>A port whose docking face touches another port of the same vessel (a docked pair).</summary>
    public static bool Docked(Vessel v, int x, int y, int z, V3 n)
    {
        int ox = x + (int)Math.Round(n.X), oy = y + (int)Math.Round(n.Y), oz = z + (int)Math.Round(n.Z);
        var d = DEFS[v.Get(ox, oy, oz)]; if (d?.Vessel is not { DockingPort: true }) return false;
        return (VesselPhysics.NorthDir(d, v.StateAt(ox, oy, oz)) + n).Len2 < 1e-6;
    }

    /// <summary>B's local axes in A's local axes, rounded to whole numbers (a turn of the cube grid), and how far the real ones are off (sine).</summary>
    public static int[,] GridTurn(Vessel a, Vessel b, out double off)
    {
        var r = new int[3, 3]; off = 0; V3[] ea = { a.Ex, a.Ey, a.Ez }, eb = { b.Ex, b.Ey, b.Ez };
        for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) { double c = M.Dot(ea[i], eb[j]); r[i, j] = (int)Math.Round(c); off = Math.Max(off, Math.Abs(c - r[i, j])); }
        return r;
    }
    static (int, int, int) Mul(int[,] r, int x, int y, int z) => (r[0, 0] * x + r[0, 1] * y + r[0, 2] * z, r[1, 0] * x + r[1, 1] * y + r[1, 2] * z, r[2, 0] * x + r[2, 1] * y + r[2, 2] * z);
    static V3 Mul(int[,] r, V3 v) => new(r[0, 0] * v.X + r[0, 1] * v.Y + r[0, 2] * v.Z, r[1, 0] * v.X + r[1, 1] * v.Y + r[1, 2] * v.Z, r[2, 0] * v.X + r[2, 1] * v.Y + r[2, 2] * v.Z);
    static int Det(int[,] r) => r[0, 0] * (r[1, 1] * r[2, 2] - r[1, 2] * r[2, 1]) - r[0, 1] * (r[1, 0] * r[2, 2] - r[1, 2] * r[2, 0]) + r[0, 2] * (r[1, 0] * r[2, 1] - r[1, 1] * r[2, 0]);

    /// <summary>Are ports pa (of A) and pb (of B) ready to join? why: the first thing that is not.</summary>
    public static bool Ready(Port pa, Port pb, out string why)
    {
        Vessel a = pa.V, b = pb.V; V3 fa = pa.Face, fb = pb.Face, na = pa.NW, d = fb - fa; double gap = M.Dot(d, na), side = (d - na * gap).Len;
        why = null;
        if (gap > MaxGap || gap < -MaxGap) { why = $"gap {gap:0.00} m"; return false; }
        if (side > MaxSide) { why = $"{side:0.00} m off to the side"; return false; }
        if (M.Dot(na, pb.NW) > -Math.Cos(MaxAngle * Math.PI / 180)) { why = $"facing {Math.Acos(Math.Clamp(-M.Dot(na, pb.NW), -1, 1)) * 180 / Math.PI:0.0} degrees off"; return false; }
        var r = GridTurn(a, b, out double off);
        if (off > Math.Sin(MaxAngle * Math.PI / 180) || Math.Abs(Det(r)) != 1) { why = $"roll {Math.Asin(Math.Min(1, off)) * 180 / Math.PI:0.0} degrees off a quarter turn"; return false; }
        if (Det(r) != 1) { why = "the grids mirror each other"; return false; }
        V3 va = a.Vel + M.Cross(a.AngVel, fa - a.ToWorld(a.CoM)), vb = b.Vel + M.Cross(b.AngVel, fb - b.ToWorld(b.CoM));
        if ((va - vb).Len > MaxRelV) { why = $"closing at {(va - vb).Len:0.00} m/s"; return false; }
        if ((a.AngVel - b.AngVel).Len * 180 / Math.PI > MaxRelW) { why = "turning against each other"; return false; }
        return true;
    }

    /// <summary>Each frame: ports that stay ready for Hold seconds dock.</summary>
    public static void Tick(double dt)
    {
        if (Vessels.All.Count < 2 || dt <= 0) { held.Clear(); return; }
        var seen = new HashSet<(int, int, long, long)>();
        var list = Vessels.All.Where(v => VesselPhysics.Get(v).Ports.Count > 0).ToList();
        for (int i = 0; i < list.Count; i++)
            for (int j = i + 1; j < list.Count; j++)
            {
                Vessel a = list[i], b = list[j];
                if ((a.BoundsCentre - b.BoundsCentre).Len > a.BoundsRadius + b.BoundsRadius + 2) { apart.Remove(Key(a, b)); continue; }
                foreach (var pa in Ports(a))
                {
                    if (Docked(a, pa.X, pa.Y, pa.Z, pa.N)) continue;
                    foreach (var pb in Ports(b))
                    {
                        if (Docked(b, pb.X, pb.Y, pb.Z, pb.N)) continue;
                        if (apart.Contains(Key(a, b))) { if ((pa.Face - pb.Face).Len > 1) apart.Remove(Key(a, b)); continue; }
                        if (!Ready(pa, pb, out _)) continue;
                        var k = (a.Id, b.Id, Vessel.CellKey(pa.X, pa.Y, pa.Z), Vessel.CellKey(pb.X, pb.Y, pb.Z)); seen.Add(k);
                        held[k] = (held.TryGetValue(k, out double t) ? t : 0) + dt;
                        if (held[k] >= Hold)
                        {
                            held.Remove(k);
                            if (Dock(pa, pb, out string why) is { } m) { LastMessage = $"Docked: {m.Name}"; UI.Note(LastMessage, 3); }
                            else { LastMessage = why; UI.Note(why, 3); apart.Add(Key(a, b)); }
                            return; // the vessel list changed
                        }
                    }
                }
            }
        foreach (var k in held.Keys.ToList()) if (!seen.Contains(k)) held.Remove(k);
    }
    static (int, int) Key(Vessel a, Vessel b) => a.Id < b.Id ? (a.Id, b.Id) : (b.Id, a.Id);

    static readonly string[] FaceNames = { "east", "west", "up", "down", "south", "north" };
    static readonly V3[] FaceDirs = { new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1) };
    /// <summary>A block's state word turned by r: its facing (when the turned direction is one it can have) and, upside down, top / bottom halves.</summary>
    public static int TurnState(int id, int state, int[,] r)
    {
        var d = DEFS[id]; if (d == null || state == 0 && d.State.Find("facing") == null && !ORIENT[id]) return state;
        uint w = (uint)state;
        if (ORIENT[id])
        {   // any way up (BlockOrient): its top turned by r; its facing then found in its new frame
            int o = BlockOrient.Of(state); var (ux, uy, uz) = BlockOrient.Dir[o];
            V3 up = Mul(r, new V3(ux, uy, uz)); int o2 = BlockOrient.FromDir(up.X, up.Y, up.Z);
            if (d.State.Find("facing") is { } ff)
            {
                V3 n = BlockOrient.Back(o2, Mul(r, BlockOrient.Turn(o, VesselPhysics.NorthDir(d, state & ~BlockOrient.Mask))));
                int k = Array.FindIndex(FaceDirs, q => (q - n).Len2 < 1e-6), idx = k >= 0 ? Array.IndexOf(ff.Values, FaceNames[k]) : -1;
                if (idx >= 0) w = ff.With(w, idx);
            }
            return BlockOrient.With((int)w, o2);
        }
        if (d.State.Find("facing") is { } f)
        {
            V3 n = Mul(r, VesselPhysics.NorthDir(d, state)); int k = Array.FindIndex(FaceDirs, q => (q - n).Len2 < 1e-6);
            int idx = k >= 0 ? Array.IndexOf(f.Values, FaceNames[k]) : -1; if (idx >= 0) w = f.With(w, idx);
        }
        if (r[1, 1] == -1 && d.State.Find("half") is { Packed: true, Values: { } hv } h)
        {
            string now = hv[h.Index(w)], flip = now switch { "top" => "bottom", "bottom" => "top", "upper" => "lower", "lower" => "upper", _ => now };
            int fi = Array.IndexOf(hv, flip); if (fi >= 0) w = h.With(w, fi);
        }
        return (int)w;
    }

    /// <summary>Joins the vessels of ports pa and pb: the one with the pilot (else the heavier) keeps its grid and takes the other's blocks.
    /// Returns the joined vessel, or null with why (the blocks would overlap, the grids mirror each other).</summary>
    public static Vessel Dock(Port pa, Port pb, out string why)
    {
        why = null;
        if (Pilot.V == pb.V || (Pilot.V != pa.V && pb.V.Mass > pa.V.Mass)) (pa, pb) = (pb, pa);
        Vessel a = pa.V, b = pb.V; var r = GridTurn(a, b, out _);
        if (Det(r) != 1) { why = "Can't dock: the two grids mirror each other"; return null; }
        // B's cell c goes to r c + t, with B's port landing on the cell in front of A's port
        var (rx, ry, rz) = Mul(r, pb.X, pb.Y, pb.Z); int tx = pa.X + (int)Math.Round(pa.N.X) - rx, ty = pa.Y + (int)Math.Round(pa.N.Y) - ry, tz = pa.Z + (int)Math.Round(pa.N.Z) - rz;
        var cells = b.Cells().ToList();
        foreach (var c in cells) { var (x, y, z) = Mul(r, c.x, c.y, c.z); if (a.Get(x + tx, y + ty, z + tz) != 0) { why = "Can't dock: the vessels would overlap"; return null; } }
        // momentum and angular momentum (about the planet's centre) of both, kept through the join; B counted where the snap puts it (at
        // orbital speed even a few cm of snap would otherwise read as a fast spin)
        V3 p = a.Vel * a.Mass + b.Vel * b.Mass, h = new(.5, .5, .5), cb = a.ToWorld(Mul(r, b.CoM - h) + h + new V3(tx, ty, tz)); // cell centres map to cell centres
        V3 l = M.Cross(a.ToWorld(a.CoM), a.Vel * a.Mass) + VesselPhysics.SpinMomentum(a) + M.Cross(cb, b.Vel * b.Mass) + VesselPhysics.SpinMomentum(b);
        double rider = 0; (int x, int y, int z) seat = default; bool moveSeat = Pilot.V == b;
        if (moveSeat) { rider = b.RiderMass; b.SetRider(0, 0, 0, 0); var (sx, sy, sz) = Mul(r, Pilot.PX, Pilot.PY, Pilot.PZ); seat = (sx + tx, sy + ty, sz + tz); }
        foreach (var c in cells)
        {
            var (x, y, z) = Mul(r, c.x, c.y, c.z);
            a.Set(x + tx, y + ty, z + tz, c.id, TurnState(c.id, c.state, r), b.Entity(c.x, c.y, c.z));
            if (b.Engines.Contains(Vessel.CellKey(c.x, c.y, c.z))) a.Engines.Add(Vessel.CellKey(x + tx, y + ty, z + tz));
        }
        if (moveSeat) { Pilot.V = a; (Pilot.PX, Pilot.PY, Pilot.PZ) = seat; a.SetRider(rider, seat.x, seat.y, seat.z); }
        Vessels.Remove(b);
        double m = a.Mass; V3 com = a.ToWorld(a.CoM); a.Vel = p * (1 / m);
        a.AngVel = VesselPhysics.Mul(VesselPhysics.Inv(VesselPhysics.WorldInertia(a)), l - M.Cross(com, p));
        a.Asleep = false; a.Home = false; a.SleepT = 0;
        if (Assist == b || Assist == a) Assist = null;
        return a;
    }

    /// <summary>Undocks every docked port pair of v (right-click on a docked port: just that pair). Returns how many vessels came off.</summary>
    public static int Undock(Vessel v, (int x, int y, int z)? only = null)
    {
        var cuts = new List<VesselPhysics.DecouplerCell>();
        foreach (var p in VesselPhysics.Get(v).Ports)
        {
            if (!Docked(v, p.x, p.y, p.z, p.n)) continue;
            var other = (p.x + (int)Math.Round(p.n.X), p.y + (int)Math.Round(p.n.Y), p.z + (int)Math.Round(p.n.Z));
            if (only is { } o && o != (p.x, p.y, p.z) && o != other) continue;
            if (cuts.Any(c => (c.X, c.Y, c.Z) == other)) continue; // the pair once
            cuts.Add(new VesselPhysics.DecouplerCell { X = p.x, Y = p.y, Z = p.z, North = p.n, Impulse = UndockImpulse });
        }
        if (cuts.Count == 0) return 0;
        var parts = VesselSplit.Split(v, cuts);
        for (int i = 1; i < parts.Count; i++) { parts[i].Name = "Vessel " + parts[i].Id; apart.Add(Key(v, parts[i])); }
        return parts.Count - 1;
    }

    // ---------- docking autopilot ----------
    /// <summary>The vessel the autopilot flies (null: off), and the ports it flies to.</summary>
    public static Vessel Assist; static Port aMine, aTarget; public static string AssistState = "";
    /// <summary>Turns the autopilot on for v toward the nearest free port of another vessel within 500 m (false if there is none).</summary>
    public static bool StartAssist(Vessel v)
    {
        Port best = null, mine = null; double bd = 500;
        foreach (var o in Vessels.All)
        {
            if (o == v) continue;
            foreach (var q in Ports(o))
            {
                if (Docked(o, q.X, q.Y, q.Z, q.N)) continue;
                foreach (var m in Ports(v)) { if (Docked(v, m.X, m.Y, m.Z, m.N)) continue; double d = (q.Face - m.Face).Len; if (d < bd) { bd = d; best = q; mine = m; } }
            }
        }
        if (best == null) return false;
        Assist = v; aMine = mine; aTarget = best; return true;
    }
    public static void StopAssist() { if (Assist != null) { Assist.Trans = new V3(); Assist.Pitch = Assist.Yaw = Assist.Roll = 0; } Assist = null; AssistState = ""; }

    /// <summary>Each frame while on: turns the vessel so its grid lines up with the target's (port faces opposite), then RCS brings the port
    /// in along the target port's axis: sideways error closed first, then in at up to 0.5 m/s, slowing to 0.08 m/s for the last metre.</summary>
    public static void AssistStep(double dt)
    {
        var v = Assist; if (v == null) return;
        if (!Vessels.All.Contains(v) || !Vessels.All.Contains(aTarget.V)) { StopAssist(); return; }
        Vessel t = aTarget.V; var inf = VesselPhysics.Get(v);
        // ---- attitude: the turn of t's grid that puts my port's face against its port, nearest to how I am now
        V3 nT = aTarget.NW, want = -nT; // my port's face direction must become -nT
        V3[] et = { t.Ex, t.Ey, t.Ez }, ev = { v.Ex, v.Ey, v.Ez };
        // desired world directions of my axes: each my axis -> the t axis nearest to it, adjusted so my port normal maps onto want
        var best = (err: 1e9, axes: (V3[])null);
        foreach (var perm in Perms)
            foreach (int s in Enumerable.Range(0, 8))
            {
                var ax = new V3[3]; for (int j = 0; j < 3; j++) ax[j] = et[perm[j]] * (((s >> j) & 1) == 0 ? 1 : -1);
                if (M.Dot(M.Cross(ax[0], ax[1]), ax[2]) * M.Dot(M.Cross(ev[0], ev[1]), ev[2]) < 0) continue; // same handedness as mine
                V3 nMine = ax[0] * aMine.N.X + ax[1] * aMine.N.Y + ax[2] * aMine.N.Z; if ((nMine - want).Len2 > 1e-6) continue;
                double e = 0; for (int j = 0; j < 3; j++) e += 1 - M.Dot(ax[j], ev[j]);
                if (e < best.err) best = (e, ax);
            }
        if (best.axes == null) { AssistState = "No way to line up the grids"; StopAssist(); return; }
        V3 rotErr = new(); for (int j = 0; j < 3; j++) rotErr += M.Cross(ev[j], best.axes[j]); rotErr = rotErr * .5;
        V3 wWant = t.AngVel + rotErr * .6, dw = wWant - v.AngVel;
        var Iw = VesselPhysics.WorldInertia(v); V3 torque = VesselPhysics.Mul(Iw, dw) * (1 / .4);
        double tmax = Math.Max(1, inf.WheelTorque); V3 u = new V3(M.Dot(torque, v.Ex), M.Dot(torque, v.Ey), M.Dot(torque, v.Ez)) * (1 / tmax);
        double ul = Math.Max(Math.Abs(u.X), Math.Max(Math.Abs(u.Y), Math.Abs(u.Z))); if (ul > 1) u = u * (1 / ul);
        v.Pitch = u.X; v.Roll = u.Y; v.Yaw = u.Z; if (u.Len2 < 1e-10) v.Pitch = 1e-6; // keep SAS from fighting it
        double aligned = Math.Asin(Math.Min(1, rotErr.Len)) * 180 / Math.PI;
        // ---- translation: where my port face is against the target's
        V3 fa = aTarget.Face, fb = aMine.Face, d = fb - fa; double gap = M.Dot(d, nT); V3 lat = d - nT * gap;
        V3 va = t.Vel + M.Cross(t.AngVel, fa - t.ToWorld(t.CoM)), vb = v.Vel + M.Cross(v.AngVel, fb - v.ToWorld(v.CoM)), vr = vb - va;
        double approach = aligned > 3 || lat.Len > .5 ? Math.Min(.5, Math.Max(0, gap - 3) * .1) : Math.Min(.5, .08 + .15 * Math.Max(0, gap - 1));
        if (gap < .05) approach = 0;
        V3 vWant = -nT * Math.Min(approach, Math.Max(0, gap) * 2 + .02) - lat * .25;
        V3 acc = (vWant - vr) * 1.0, accL = new(M.Dot(acc, v.Ex), M.Dot(acc, v.Ey), M.Dot(acc, v.Ez));
        double m = v.Mass; double[] f = inf.RcsForce;
        double Axis(double a, double fp, double fn) => a >= 0 ? (fp > 0 ? Math.Clamp(a * m / fp, 0, 1) : 0) : (fn > 0 ? -Math.Clamp(-a * m / fn, 0, 1) : 0);
        v.Trans = new V3(Axis(accL.X, f[0], f[1]), Axis(accL.Y, f[2], f[3]), Axis(accL.Z, f[4], f[5]));
        if (v.Trans.Len2 < 1e-6) v.Trans = new V3();
        AssistState = $"DOCKING: GAP {gap:0.00} M  OFF AXIS {lat.Len:0.00} M  CLOSING {-M.Dot(vr, nT):0.00} M/S  ALIGN {aligned:0.0} DEG";
    }
    static readonly int[][] Perms = { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } };
}
