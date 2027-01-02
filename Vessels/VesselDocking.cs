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
    /// <summary>The pairs just undocked, for saving (a world saved the moment after undocking docked again on loading: the two still touched).</summary>
    public static System.Text.Json.Nodes.JsonArray SaveApart() => new(apart.Select(p => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonArray(p.Item1, p.Item2)).ToArray());
    public static void LoadApart(System.Text.Json.Nodes.JsonNode j) { apart.Clear(); if (j is System.Text.Json.Nodes.JsonArray a) foreach (var p in a.OfType<System.Text.Json.Nodes.JsonArray>()) apart.Add(((int)p[0], (int)p[1])); }
    public static string LastMessage;

    /// <summary>A docking port: its cell (a Docking Hatch's main part), the local direction of its docking face, the middle of its face's
    /// cells C (a Docking Hatch docks on the middle of its square) and its size (only the same size docks).</summary>
    public sealed class Port
    {
        public Vessel V; public int X, Y, Z, Size = 1; public V3 N, C;
        public V3 Face => V.ToWorld(C + new V3(.5, .5, .5) + N * .5); public V3 NW => V.DirToWorld(N);
    }
    public static IEnumerable<Port> Ports(Vessel v) => VesselPhysics.Get(v).Ports.Select(p => new Port { V = v, X = p.x, Y = p.y, Z = p.z, N = p.n, C = p.c, Size = p.size });
    /// <summary>Why the last <see cref="Undock"/> left a docked pair joined (null: it didn't).</summary>
    public static string UndockRefused;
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
        if (pa.Size != pb.Size) { why = $"the ports differ in size ({pa.Size} m and {pb.Size} m)"; return false; }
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
        var list = Vessels.All.Where(v => v.Build == null && VesselPhysics.Get(v).Ports.Count > 0).ToList();
        for (int i = 0; i < list.Count; i++)
            for (int j = i + 1; j < list.Count; j++)
            {
                Vessel a = list[i], b = list[j];
                if ((a.BoundsCentre - b.BoundsCentre).Len > a.BoundsRadius + b.BoundsRadius + 2) { apart.Remove(Key(a, b)); continue; }
                if (apart.Contains(Key(a, b)))
                {   // just undocked: not again till the nearest two ports are a metre apart (each pair alone: a station's other hatches were, at
                    // once, and the pair just undocked docked again the next moment: a Starship flew home with the station on it)
                    double near = double.MaxValue;
                    foreach (var pa in Ports(a)) foreach (var pb in Ports(b)) near = Math.Min(near, (pa.Face - pb.Face).Len);
                    if (near > 1) apart.Remove(Key(a, b)); else continue;
                }
                foreach (var pa in Ports(a))
                {
                    if (Docked(a, pa.X, pa.Y, pa.Z, pa.N)) continue;
                    foreach (var pb in Ports(b))
                    {
                        if (Docked(b, pb.X, pb.Y, pb.Z, pb.N)) continue;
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

    /// <summary>Every cell of b comes into a's grid: turned by r, then moved by tx, ty, tz; with what is in it (tanks, rooms, engine groups, the seams of what is docked to it).</summary>
    static void Bring(Vessel a, Vessel b, List<(int x, int y, int z, int id, int state)> cells, int[,] r, int tx, int ty, int tz, bool docking)
    {
        V3 h = new(.5, .5, .5);
        // B's multiblocks (a Docking Hatch), where their cells land: their part names are put right after the move (Relabel)
        var groups = new List<List<(int x, int y, int z)>>(); var grouped = new HashSet<long>();
        foreach (var c in cells)
        {
            if (DEFS[c.id] is not { Parts.Length: > 0 } || grouped.Contains(Vessel.CellKey(c.x, c.y, c.z))) continue;
            var g = VesselEditing.Parts(b, c.x, c.y, c.z); foreach (var q in g) grouped.Add(Vessel.CellKey(q.x, q.y, q.z));
            groups.Add(g.Select(q => { var (x, y, z) = Mul(r, q.x, q.y, q.z); return (x + tx, y + ty, z + tz); }).ToList());
        }
        // B's lumps (its tanks' liquid: not blocks) come along at once, turned and moved like its cells: they were weighed again only when
        // its tank rooms formed again in A's grid, and meanwhile a ring station's pair, its momentum shared over a mass without its 133 kt
        // of hydrogen, sped up by 28 % (418 m/s: a docked Starship then flew home on an orbit up to 1,400 km)
        foreach (var (lk, lm, lc, lq) in b.LumpList())
        {
            var (kx, ky, kz) = Vessel.Unkey(lk); var (mx, my, mz) = Mul(r, kx, ky, kz);
            V3 d = new V3(tx, ty, tz) + h - Mul(r, h); // (point p goes to r p + d: cell centres to cell centres)
            double[,] R3 = { { r[0, 0], r[0, 1], r[0, 2] }, { r[1, 0], r[1, 1], r[1, 2] }, { r[2, 0], r[2, 1], r[2, 2] } };
            double[,] Q = { { lq.xx, lq.xy, lq.xz }, { lq.xy, lq.yy, lq.yz }, { lq.xz, lq.yz, lq.zz } }, Qn = new double[3, 3];
            double[] cc = { lc.X, lc.Y, lc.Z }, dd = { d.X, d.Y, d.Z }, rc = new double[3];
            for (int i = 0; i < 3; i++) for (int k = 0; k < 3; k++) rc[i] += R3[i, k] * cc[k];
            for (int i = 0; i < 3; i++) for (int j2 = 0; j2 < 3; j2++)
                {   // E[p' p'^T] = R E[p p^T] R^T + (R c) d^T + d (R c)^T + d d^T
                    double s = 0; for (int k = 0; k < 3; k++) for (int l2 = 0; l2 < 3; l2++) s += R3[i, k] * Q[k, l2] * R3[j2, l2];
                    Qn[i, j2] = s + rc[i] * dd[j2] + dd[i] * rc[j2] + dd[i] * dd[j2];
                }
            a.SetLump(Vessel.CellKey(mx + tx, my + ty, mz + tz), lm, new V3(rc[0] + dd[0], rc[1] + dd[1], rc[2] + dd[2]), (Qn[0, 0], Qn[1, 1], Qn[2, 2], Qn[0, 1], Qn[0, 2], Qn[1, 2]));
        }
        foreach (var c in cells)
        {
            var (x, y, z) = Mul(r, c.x, c.y, c.z);
            a.Set(x + tx, y + ty, z + tz, c.id, TurnState(c.id, c.state, r), b.Entity(c.x, c.y, c.z));
            if (b.Engines.Contains(Vessel.CellKey(c.x, c.y, c.z)) && (!docking || Mul(r, VesselPhysics.PushDir(c.id, c.state)).Y > -.5)) a.Engines.Add(Vessel.CellKey(x + tx, y + ty, z + tz)); // (docked nose to nose: its engines would push against the ship's)
        }
        foreach (var g in groups) Relabel(a, g);
        EngineGroups.Join(a, b, k => { var (x, y, z) = Vessel.Unkey(k); var (mx, my, mz) = Mul(r, x, y, z); return Vessel.CellKey(mx + tx, my + ty, mz + tz); });
        long Moved(long k) { var (x, y, z) = Vessel.Unkey(k); var (mx, my, mz) = Mul(r, x, y, z); return Vessel.CellKey(mx + tx, my + ty, mz + tz); }
        foreach (var bs in b.Seams) a.Seams.Add(new Vessel.DockSeam { Name = bs.Name, Other = bs.Other, HadBearing = bs.HadBearing, Cells = bs.Cells.Select(Moved).ToHashSet(),
            Touch = bs.Touch?.Select(t => (Moved(t.cell), Vessel.FaceOf(Mul(r, new V3(DX[t.k], DY[t.k], DZ[t.k]))))).ToHashSet() });
    }

    /// <summary>A ship that comes off another keeps the grid the two had, which is the other's when they were docked nose to nose: its own up is then down there, and everything that flies it (the
    /// autopilots, staging, the flight computer) takes the grid's up for its nose. Turned back to what its pod says is up; it stays where it is. Returns the vessel (another one when it was turned).</summary>
    public static Vessel Upright(Vessel v)
    {
        if (v.Ring != null || v.Rock != null || Bearings.Of(v) != null || VesselPhysics.Get(v).Pod is not { } pod) return v; bool mine = Pilot.V == v; if (mine && Pilot.Seated) pod = (Pilot.PX, Pilot.PY, Pilot.PZ); int id = v.Get(pod.x, pod.y, pod.z); if (!ORIENT[id]) return v;
        V3 up = BlockOrient.Turn(BlockOrient.Of(v.StateAt(pod.x, pod.y, pod.z)), new V3(0, 1, 0)); if (up.Y > .5) return v;
        // the turn that takes its up to +y: half round its x, or a quarter
        var r = new int[3, 3]; int ux = (int)Math.Round(up.X), uz = (int)Math.Round(up.Z);
        if (ux != 0) { r[1, 0] = ux; r[0, 1] = -ux; r[2, 2] = 1; } else if (uz != 0) { r[1, 2] = uz; r[2, 1] = -uz; r[0, 0] = 1; } else { r[0, 0] = 1; r[1, 1] = r[2, 2] = -1; }
        V3 h = new(.5, .5, .5), d = h - Mul(r, h); V3 Row(int i) => v.Ex * r[i, 0] + v.Ey * r[i, 1] + v.Ez * r[i, 2]; // (a point p of its grid goes to r p + d)
        var n = new Vessel { Name = v.Name, Ex = Row(0), Ey = Row(1), Ez = Row(2), Vel = v.Vel, AngVel = v.AngVel, Throttle = v.Throttle, Sas = v.Sas, Asleep = false, Home = false }; n.Pos = v.Pos - n.DirToWorld(d);
        double rider = v.RiderMass; v.SetRider(0, 0, 0, 0); Vessels.Add(n); Bring(n, v, v.Cells().ToList(), r, 0, 0, 0, false); VesselEditing.Reconnect(n);
        if (mine) { Pilot.V = n; (Pilot.PX, Pilot.PY, Pilot.PZ) = Mul(r, Pilot.PX, Pilot.PY, Pilot.PZ); if (Pilot.Seated) n.SetRider(rider, Pilot.PX, Pilot.PY, Pilot.PZ); }
        Riding.Turned(v, n, p => Mul(r, p) + d, q => Mul(r, q)); Vessels.Remove(v); return n;
    }

    /// <summary>Joins the vessels of ports pa and pb: the one with the pilot (else the heavier) keeps its grid and takes the other's blocks.
    /// Returns the joined vessel, or null with why (the blocks would overlap, the grids mirror each other).</summary>
    public static Vessel Dock(Port pa, Port pb, out string why)
    {
        why = null;
        if (Pilot.V == pb.V || (Pilot.V != pa.V && pb.V.Mass > pa.V.Mass)) (pa, pb) = (pb, pa);
        // a curved band (a ring's, a hull's skin) can't be turned into another grid, and a bearing's ring or spine keeps its grid (the joint
        // holds their frames): such a one keeps it and the other comes into it. Both such: only a ship with a hull skin and a ring station's
        // spine (no band of its own) can join: the spine comes into the ship's grid and the bearing's joint goes with it (MoveSpine).
        static bool Fixed(Vessel x) => x.Ring != null || Bearings.Of(x) != null;
        static bool BareSpine(Vessel x) => Bearings.Of(x) is { } bx && bx.Spine == x && x.Ring == null;
        bool fa = Fixed(pa.V), fb = Fixed(pb.V);
        if (fb && !fa) (pa, pb) = (pb, pa);
        else if (fa && fb)
        {
            if (BareSpine(pb.V) && pa.V.Ring != null && Bearings.Of(pa.V) == null) { } // the spine (pb) comes into the hull's grid
            else if (BareSpine(pa.V) && pb.V.Ring != null && Bearings.Of(pb.V) == null) (pa, pb) = (pb, pa);
            else { why = Bearings.Of(pa.V) != null && Bearings.Of(pb.V) != null ? "Can't dock: both are parts of a ring station's bearing" : "Can't dock: two curved bands (rings or hull skins) can't share one grid yet"; return null; }
        }
        Vessel a = pa.V, b = pb.V; V3 met = pa.Face; double meet = Math.Min(a.Mass, b.Mass); var r = GridTurn(a, b, out _); var movedPair = Bearings.Of(b); V3 aSpin = movedPair != null ? b.AngVel : a.AngVel;
        var pair = Bearings.Of(a) ?? movedPair; Vessel other = movedPair != null ? a : b; // (the ship joining the pair)
        V3 pairP = pair != null ? pair.Vcom * (pair.Ring.Mass + pair.Spine.Mass) + other.Vel * other.Mass : new V3(); // a ring station's momentum and the ship's
        if (Det(r) != 1) { why = "Can't dock: the two grids mirror each other"; return null; }
        // B's cell c goes to r c + t, with the middle of B's port landing on the middle of the cells in front of A's port
        V3 tt = pa.C + pa.N - Mul(r, pb.C); int tx = (int)Math.Round(tt.X), ty = (int)Math.Round(tt.Y), tz = (int)Math.Round(tt.Z);
        var cells = b.Cells().ToList();
        foreach (var c in cells) { var (x, y, z) = Mul(r, c.x, c.y, c.z); if (a.Get(x + tx, y + ty, z + tz) != 0) { why = "Can't dock: the vessels would overlap"; return null; } }
        bool aSmaller = a.Count <= cells.Count, aSpine = Bearings.Of(a) is { } ab0 && ab0.Spine == a, bSpine = Bearings.Of(b) is { } bb0 && bb0.Spine == b; var aCells = aSmaller ? a.Cells().Select(c => Vessel.CellKey(c.x, c.y, c.z)).ToHashSet() : null; // (the seam's side, when A's is the smaller)
        // momentum and angular momentum (about the planet's centre) of both, kept through the join; B counted where the snap puts it (at
        // orbital speed even a few cm of snap would otherwise read as a fast spin)
        V3 p = a.Vel * a.Mass + b.Vel * b.Mass, h = new(.5, .5, .5), cb = a.ToWorld(Mul(r, b.CoM - h) + h + new V3(tx, ty, tz)); // cell centres map to cell centres
        V3 l = M.Cross(a.ToWorld(a.CoM), a.Vel * a.Mass) + VesselPhysics.SpinMomentum(a) + M.Cross(cb, b.Vel * b.Mass) + VesselPhysics.SpinMomentum(b);
        double rider = 0; (int x, int y, int z) seat = default; bool moveSeat = Pilot.V == b;
        if (moveSeat) { rider = b.RiderMass; b.SetRider(0, 0, 0, 0); var (sx, sy, sz) = Mul(r, Pilot.PX, Pilot.PY, Pilot.PZ); seat = (sx + tx, sy + ty, sz + tz); }
        Bring(a, b, cells, r, tx, ty, tz, true);
        // the seam: the smaller side's cells, so undocking parts these two along it and not a vessel joined earlier (a station's own hull
        // across the docking plane round a hatch deep in it was cut through: its drive came off with the ship); B's own seams come along
        {
            HashSet<long> side = aSmaller ? aCells : cells.Select(c => { var (x, y, z) = Mul(r, c.x, c.y, c.z); return Vessel.CellKey(x + tx, y + ty, z + tz); }).ToHashSet();
            // and what touched across the join as it was made: only these come apart again on undocking (blocks built across later hold)
            var touch = new HashSet<(long cell, int k)>();
            foreach (long k in side) { var (x, y, z) = Vessel.Unkey(k); if (a.Get(x, y, z) == 0) continue; for (int f = 0; f < 6; f++) { var (nx, ny, nz) = a.Next(x, y, z, f); if (a.Get(nx, ny, nz) != 0 && !side.Contains(Vessel.CellKey(nx, ny, nz))) touch.Add((k, f)); } }
            a.Seams.Add(new Vessel.DockSeam { Cells = side, Name = aSmaller ? a.Name : b.Name, Other = aSmaller ? b.Name : a.Name, HadBearing = aSmaller ? aSpine : bSpine, Touch = touch });
        }
        if (movedPair != null) MoveSpine(movedPair, a, r, new V3(tx, ty, tz));
        VesselEditing.Reconnect(a); // cables: the moved ones' links were in B's grid, and the two ships' cables may meet at the join
        if (moveSeat) { Pilot.V = a; (Pilot.PX, Pilot.PY, Pilot.PZ) = seat; a.SetRider(rider, seat.x, seat.y, seat.z); }
        Vessels.Remove(b);
        double m = a.Mass; V3 com = a.ToWorld(a.CoM); a.Vel = p * (1 / m);
        a.AngVel = VesselPhysics.Mul(VesselPhysics.Inv(VesselPhysics.WorldInertia(a)), l - M.Cross(com, p));
        if (pair != null) { a.AngVel = aSpin; pair.Vcom = pairP / (pair.Ring.Mass + pair.Spine.Mass); } // part of a bearing's pair: its turning is the pair's (a ship's share of it is small); the pair's speed with the ship's momentum
        if (a.HoldSpin) a.SpinL = VesselPhysics.SpinNow(a); // a station holding its spin: the joined spin
        a.Asleep = false; a.Home = false; a.SleepT = 0;
        a.Trans = new V3(); a.RcsTurn = new V3(); // (docked: the RCS the approach left on goes off: it pushed the whole station on)
        if (Assist == b || Assist == a) Assist = null;
        Sounds.Play("dock", met, 92 + 4 * Math.Log10(Math.Max(1, meet / 1000)), a, 88 + 4 * Math.Log10(Math.Max(1, meet / 1000)));
        if (movedPair != null) GasRooms.BearingChanged(); // (the station's rooms run through the joint into cells that are now the ship's)
        return a;
    }

    /// <summary>A ring station's spine moved into a ship's grid by docking (its cell c now at r c + t in a's): the bearing's joint, kept in the
    /// spine's frame, is put in a's (the axis, the point on it, the ring's axes at angle 0), and a is the spine from now on.</summary>
    static void MoveSpine(Bearing br, Vessel a, int[,] r, V3 t)
    {
        V3 h = new(.5, .5, .5); V3 Dir(V3 d) => Mul(r, d); V3 Pt(V3 p) => Mul(r, p - h) + h + t;
        br.AxisR = br.AxisR; /* (kept in the ring's frame as it was) */ br.AxisS = Dir(br.AxisS); br.PointS = Pt(br.PointS); br.Rx0 = Dir(br.Rx0); br.Ry0 = Dir(br.Ry0); br.Rz0 = Dir(br.Rz0); br.Spine = a;
    }

    /// <summary>The cells beside a docked port's face (in its plane, reached from it cell by cell, at most 4096) that touch a block across
    /// the docking plane: where the two hulls press together. With the docking's <paramref name="seam"/> (Vessel.Seams) only cells whose
    /// block across came from the other vessel (without one, a docking from before seams were kept: any block across).</summary>
    internal static List<(int x, int y, int z)> Contact(Vessel v, List<(int x, int y, int z)> face, V3 n, HashSet<long> seam = null)
    {
        int nx = (int)Math.Round(n.X), ny = (int)Math.Round(n.Y), nz = (int)Math.Round(n.Z);
        var seen = new HashSet<(int, int, int)>(face); var q = new Queue<(int x, int y, int z)>(face); var o = new List<(int, int, int)>();
        while (q.Count > 0 && seen.Count < 4096)
        {
            var (x, y, z) = q.Dequeue();
            for (int k = 0; k < 6; k++)
            {
                if (DX[k] * nx + DY[k] * ny + DZ[k] * nz != 0) continue; // in the plane only
                var c = (x: x + DX[k], y: y + DY[k], z: z + DZ[k]);
                if (seen.Contains(c) || v.Get(c.x, c.y, c.z) == 0 || v.Get(c.x + nx, c.y + ny, c.z + nz) == 0) continue;
                if (seam != null && seam.Contains(Vessel.CellKey(c.x, c.y, c.z)) == seam.Contains(Vessel.CellKey(c.x + nx, c.y + ny, c.z + nz))) continue; // (one vessel's own hull)
                seen.Add(c); q.Enqueue(c); o.Add(c);
            }
        }
        return o;
    }

    /// <summary>A multiblock moved into a turned grid: its facing turned with it, but a turn about its facing (a roll) its state can't hold,
    /// so its cells get the part names its facing lays out over the same cells (when its shape allows: a square hatch always does); the
    /// block entity goes to the new main part.</summary>
    static void Relabel(Vessel v, List<(int x, int y, int z)> g)
    {
        if (g.Count < 2) return;
        var (x0, y0, z0) = g[0]; int id = v.Get(x0, y0, z0); var d = DEFS[id]; if (d == null || d.Parts.Length != g.Count) return;
        var set = g.ToHashSet(); string face = d.State.Find("facing") is { } f ? f.Values[f.Index((uint)v.StateAt(x0, y0, z0))] : "north";
        var offs = d.Parts.Select(p => BlockActions.PartOffset(face, 0, p)).ToArray();
        foreach (var (mx, my, mz) in g)
        {
            var at = offs.Select(o => (x: mx + o.x - offs[0].x, y: my + o.y - offs[0].y, z: mz + o.z - offs[0].z)).ToArray();
            if (!at.All(set.Contains)) continue;
            if (at.Select((q, i) => d.PartOf((uint)v.StateAt(q.x, q.y, q.z)) == i).All(b => b)) return; // already right
            var ent = g.Select(q => v.Entity(q.x, q.y, q.z)).FirstOrDefault(e => e != null);
            var st = at.Select((q, i) => (int)d.State.Apply((uint)v.StateAt(q.x, q.y, q.z), d.Parts[i].State)).ToArray();
            for (int i = 0; i < at.Length; i++) v.Set(at[i].x, at[i].y, at[i].z, id, st[i], i == 0 ? ent : null);
            return;
        }
    }

    /// <summary>After v (parts[0]) split into parts (blocks mined away, a decoupler fired): a seam of v whose two sides went apart goes (v holds
    /// under half of what the parts hold of one side), and v and the part with most of the other side get their sides' names back. A ship cut
    /// free by hand left its station with the old seam: "docked, but the hatch is broken" for ever.</summary>
    internal static void Parted(List<Vessel> parts)
    {
        if (parts.Count < 2 || parts[0].Seams.Count == 0) return; var v = parts[0];
        foreach (var s in v.Seams.ToList())
        {
            (int ins, int outs) Count(Vessel o) { int i = 0, n = 0; foreach (var c in o.Cells()) { n++; if (s.Cells.Contains(Vessel.CellKey(c.x, c.y, c.z))) i++; } return (i, n - i); }
            var counts = parts.Select(Count).ToList(); int allIn = counts.Sum(c => c.ins), allOut = counts.Sum(c => c.outs);
            if (counts[0].ins * 2 >= allIn && counts[0].outs * 2 >= allOut) continue; // (it still has both sides: something else came off)
            v.Seams.Remove(s); bool vIn = counts[0].ins * 2 >= allIn;
            if (!string.IsNullOrEmpty(vIn ? s.Name : s.Other)) v.Name = vIn ? s.Name : s.Other;
            int best = -1; for (int i = 1; i < parts.Count; i++) if ((vIn ? counts[i].outs : counts[i].ins) > (best < 0 ? 0 : vIn ? counts[best].outs : counts[best].ins)) best = i;
            if (best > 0 && !string.IsNullOrEmpty(vIn ? s.Other : s.Name)) parts[best].Name = vIn ? s.Other : s.Name;
        }
    }
    /// <summary>Docked to something, but with the hatch there broken (no whole pair of ports holds them)?</summary>
    public static bool Broken(Vessel v) => v.Seams.Count > 0 && !VesselPhysics.Get(v).Ports.Any(p => Docked(v, p.x, p.y, p.z, p.n));

    /// <summary>Undocks every docked port pair of v (right-click on a docked 1 m port: just that pair). A pair with a hatch open stays
    /// (<see cref="UndockRefused"/> says why). Only docking ports let go: what is cut is their faces and what touched across the docking
    /// when it was made (<see cref="Vessel.DockSeam.Touch"/>); blocks built across it since, or a broken hatch, keep the two together.
    /// Returns how many vessels came off.</summary>
    public static int Undock(Vessel v, (int x, int y, int z)? only = null)
    {
        var cuts = new List<VesselPhysics.DecouplerCell>(); UndockRefused = null; var usedSeams = new List<Vessel.DockSeam>();
        foreach (var p in VesselPhysics.Get(v).Ports)
        {
            if (!Docked(v, p.x, p.y, p.z, p.n)) continue;
            var other = (p.x + (int)Math.Round(p.n.X), p.y + (int)Math.Round(p.n.Y), p.z + (int)Math.Round(p.n.Z));
            if (only is { } o && o != (p.x, p.y, p.z) && o != other) continue;
            if (cuts.Any(c => (c.X, c.Y, c.Z) == other)) continue; // the pair once
            var seam = v.Seams.FirstOrDefault(s => s.Cells.Contains(Vessel.CellKey(p.x, p.y, p.z)) != s.Cells.Contains(Vessel.CellKey(other.Item1, other.Item2, other.Item3)));
            var here = v.At(p.x, p.y, p.z); var there = v.At(other.Item1, other.Item2, other.Item3);
            if (HatchBehavior.IsHatch(here.Id) && HatchBehavior.IsOpen(here) || HatchBehavior.IsHatch(there.Id) && HatchBehavior.IsOpen(there))
            { UndockRefused = "Can't undock: close the hatches first"; continue; }
            // a Docking Hatch comes apart along its whole face, its push shared out; and so does hull pressed against hull round it as the
            // two docked (a hatch in a wall: the two walls touch). A docking from before that was kept: what touches in the docking plane now
            var face = VesselEditing.Parts(v, p.x, p.y, p.z);
            foreach (var (x, y, z) in face) cuts.Add(new VesselPhysics.DecouplerCell { X = x, Y = y, Z = z, North = p.n, Impulse = UndockImpulse / face.Count });
            if (seam?.Touch is { } tc) { if (!usedSeams.Contains(seam)) foreach (var (k, f) in tc) { var (x, y, z) = Vessel.Unkey(k); cuts.Add(new VesselPhysics.DecouplerCell { X = x, Y = y, Z = z, North = new V3(DX[f], DY[f], DZ[f]) }); } }
            else foreach (var (x, y, z) in Contact(v, face, p.n, seam?.Cells)) cuts.Add(new VesselPhysics.DecouplerCell { X = x, Y = y, Z = z, North = p.n });
            if (seam != null && !usedSeams.Contains(seam)) usedSeams.Add(seam);
        }
        if (cuts.Count == 0)
        {
            if (UndockRefused == null && Broken(v)) UndockRefused = "Can't undock: the docking hatch is broken and only docking ports let go. Build a new hatch, or mine the blocks that hold the two";
            return 0;
        }
        GasRooms.Settle(v, 1500);
        if (LaunchAutopilot.V == null && LaunchAutopilot.Phase == LaunchAutopilot.Done) LaunchAutopilot.Phase = LaunchAutopilot.Pad; // (its "DOCKED" line goes: it stayed on the HUD all the way down to the pad)
        // a ring station's bearing stays with the station: the part on the side that had it when they docked (the one nearest the joint
        // could be the ship: docked at the axial hatch, on the bearing's axis, it flew off with the whole ring on it)
        var bs0 = usedSeams.FirstOrDefault();
        Func<List<(int x, int y, int z, int id, int st)>, bool> bearingPart = bs0 == null ? null : pc => { int ins = 0; foreach (var c in pc) if (bs0.Cells.Contains(Vessel.CellKey(c.x, c.y, c.z))) ins++; return bs0.HadBearing ? ins * 2 > pc.Count : ins * 2 < pc.Count; };
        var parts = VesselSplit.Split(v, cuts, hullCuts: false, bearingPart: bearingPart);
        if (parts.Count == 1) UndockRefused = "Can't undock: blocks built across the docking hold the two together (only docking ports let go): take them off first";
        else { Sounds.Play("undock", parts[0].ToWorld(parts[0].Point(cuts[0].X + .5, cuts[0].Y + .5, cuts[0].Z + .5)), 96, Hearing.Ship != null && parts.Contains(Hearing.Ship) ? Hearing.Ship : parts[0], 90); foreach (var s in usedSeams) v.Seams.Remove(s); } // (parted along it; the pieces that came off start with none)
        foreach (var pc in parts) { pc.Trans = pc.RcsTurn = new V3(); pc.Pitch = pc.Yaw = pc.Roll = 0; } // (nobody's hand on either: a trace of steering left kept the station from coasting)
        for (int i = 1; i < parts.Count; i++) parts[i].Name = "Vessel " + parts[i].Id;
        // each piece its own name back: the one mostly of the seam's side cells its side's, the other the other's
        foreach (var s in usedSeams)
            foreach (var pc in parts)
            {
                int inSide = 0, n = 0; foreach (var c in pc.Cells()) { n++; if (s.Cells.Contains(Vessel.CellKey(c.x, c.y, c.z))) inSide++; if (n >= 4096) break; }
                string nm = inSide * 2 > n ? s.Name : s.Other; if (!string.IsNullOrEmpty(nm)) pc.Name = nm;
            }
        if (parts.Count > 1) for (int i = 0; i < parts.Count; i++) parts[i] = Upright(parts[i]);
        for (int i = 1; i < parts.Count; i++) apart.Add(Key(parts[0], parts[i]));
        return parts.Count - 1;
    }

    // ---------- docking autopilot ----------
    /// <summary>The vessel the autopilot flies (null: off), and the ports it flies to.</summary>
    public static Vessel Assist; static Port aMine, aTarget; public static string AssistState = "";
    /// <summary>Turns the autopilot on for v toward the nearest free port of another vessel within 500 m (false if there is none).</summary>
    /// <param name="of">Only this vessel's ports.</param><param name="at">This one of them, when it is free.</param>
    public static bool StartAssist(Vessel v, Vessel of = null, (int x, int y, int z)? at = null)
    {
        Port best = null, mine = null; double bd = of != null ? 1500 : 500;
        foreach (var o in Vessels.All)
        {
            if (o == v || of != null && o != of) continue; bool only = at is { } a0 && Ports(o).Any(q => (q.X, q.Y, q.Z) == a0 && !Docked(o, q.X, q.Y, q.Z, q.N));
            foreach (var q in Ports(o))
            {
                if (Docked(o, q.X, q.Y, q.Z, q.N) || only && (q.X, q.Y, q.Z) != at) continue;
                foreach (var m in Ports(v)) { if (m.Size != q.Size || Docked(v, m.X, m.Y, m.Z, m.N)) continue; double d = (q.Face - m.Face).Len; if (d < bd) { bd = d; best = q; mine = m; } }
            }
        }
        if (best == null) return false;
        Assist = v; v.RcsTurn = new V3(); aMine = mine; aTarget = best; return true;
    }
    public static void StopAssist() { if (Assist != null) { Assist.Trans = new V3(); Assist.RcsTurn = new V3(); Assist.Pitch = Assist.Yaw = Assist.Roll = 0; } Assist = null; AssistState = ""; }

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
        var Iw = VesselPhysics.WorldInertia(v); double tmax = Math.Max(1, inf.WheelTorque);
        // the turn rate wanted, no more than its wheels can stop in the angle left (a heavy ship's wheels turn it slowly: asked for 0.6 x
        // the angle a second, a 2,000 t ship swung 20 to 40 degrees past and back while it closed in)
        double rl = rotErr.Len, alpha = rl > 1e-9 ? tmax / Math.Max(1, M.Dot(rotErr / rl, VesselPhysics.Mul(Iw, rotErr / rl))) : 1;
        double wMax = .7 * Math.Sqrt(2 * alpha * Math.Asin(Math.Min(1, rl)));
        V3 wWant = t.AngVel + (rl * .6 > wMax && rl > 1e-9 ? rotErr * (wMax / rl) : rotErr * .6), dw = wWant - v.AngVel;
        V3 torque = VesselPhysics.Mul(Iw, dw) * (1 / .4); V3 u = new V3(M.Dot(torque, v.Ex), M.Dot(torque, v.Ey), M.Dot(torque, v.Ez)) * (1 / tmax);
        double ul = Math.Max(Math.Abs(u.X), Math.Max(Math.Abs(u.Y), Math.Abs(u.Z))); if (ul > 1) u = u * (1 / ul);
        v.Pitch = u.X; v.Roll = u.Y; v.Yaw = u.Z; if (u.Len2 < 1e-10) v.Pitch = 1e-6; // keep SAS from fighting it
        double aligned = Math.Asin(Math.Min(1, rotErr.Len)) * 180 / Math.PI;
        // ---- translation: where my port face is against the target's
        V3 fa = aTarget.Face, fb = aMine.Face, d = fb - fa; double gap = M.Dot(d, nT); V3 lat = d - nT * gap;
        V3 va = t.Vel + M.Cross(t.AngVel, fa - t.ToWorld(t.CoM)), vb = v.Vel + M.Cross(v.AngVel, fb - v.ToWorld(v.CoM)), vr = vb - va;
        double approach = aligned > 3 || lat.Len > .5 ? Math.Min(Math.Clamp(gap / 120, .5, 1.5), Math.Max(0, gap - 3) * .1) : Math.Min(Math.Clamp(gap / 120, .5, 1.5), .08 + .15 * Math.Max(0, gap - 1)); // (over 60 m out faster: in from a ring station's gate)
        // no faster than its RCS can stop it in half the gap (a heavy ship's thrusters push it a few mm/s^2: at 0.5 m/s it would sail past)
        double m0 = v.Mass; double[] f0 = inf.RcsForce; V3 nL = new(Math.Abs(M.Dot(nT, v.Ex)), Math.Abs(M.Dot(nT, v.Ey)), Math.Abs(M.Dot(nT, v.Ez)));
        int axn = nL.X >= nL.Y && nL.X >= nL.Z ? 0 : nL.Y >= nL.Z ? 1 : 2; double brake = Math.Min(f0[2 * axn], f0[2 * axn + 1]) / m0;
        if (brake > 0) approach = Math.Min(approach, .02 + Math.Sqrt(brake * Math.Max(0, gap - .1)));
        // sideways: no faster than its RCS can stop in the way left (asked for a quarter of the offset a second, a heavy ship got metres a
        // second it could never have, and closed in with them), and no closing in faster than the offset can be taken out on the way (a
        // 2,000 t ship came in 15 m off the axis and pressed on the station beside the hatch)
        double latBrake = double.MaxValue;
        for (int k = 0; k < 3; k++) if (k != axn) latBrake = Math.Min(latBrake, Math.Min(f0[2 * k], f0[2 * k + 1]) / m0);
        double latL = lat.Len, vLat = latL < 1e-9 ? 0 : Math.Min(latL * .25, latBrake < 1e9 ? .7 * Math.Sqrt(latBrake * latL) + .005 : latL * .25);
        bool lean = LaunchAutopilot.V == v && LaunchAutopilot.Lean; if (lean) vLat = Math.Min(vLat, .1 + latL / 120); // (little in its thrusters' tanks)
        if (latBrake is > 0 and < 1e9 && latL > .3)
        {
            V3 vLatNow = vr - nT * M.Dot(vr, nT); double tLat = 2 * Math.Sqrt(latL / latBrake) + vLatNow.Len / latBrake;
            approach = Math.Min(approach, Math.Max(0, gap - 3) / Math.Max(1, tLat));
        }
        if (gap < .05) approach = gap < -.2 ? -Math.Min(.3, -gap * .1) : 0; // (past the port's face: back out)
        V3 vWant = -nT * Math.Min(approach, Math.Max(0, gap) * 2 + .02) - (latL < 1e-9 ? new V3() : lat * (vLat / latL));
        V3 acc = (vWant - vr) * 1.0, accL = new(M.Dot(acc, v.Ex), M.Dot(acc, v.Ey), M.Dot(acc, v.Ez));
        double m = v.Mass; double[] f = inf.RcsForce;
        double Axis(double a, double fp, double fn) => a >= 0 ? (fp > 0 ? Math.Clamp(a * m / fp, 0, 1) : 0) : (fn > 0 ? -Math.Clamp(-a * m / fn, 0, 1) : 0);
        v.Trans = new V3(Axis(accL.X, f[0], f[1]), Axis(accL.Y, f[2], f[3]), Axis(accL.Z, f[4], f[5]));
        if (v.Trans.Len2 < 1e-6 || lean && aligned > 8 && gap > 100 && vr.Len < 2) v.Trans = new V3(); // (first the turn, then the push: pushing while it turned took a third of all it had)
        AssistState = $"DOCKING: GAP {gap:0.00} M  OFF AXIS {lat.Len:0.00} M  CLOSING {-M.Dot(vr, nT):0.00} M/S  ALIGN {aligned:0.0} DEG";
    }
    static readonly int[][] Perms = { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } };
}
