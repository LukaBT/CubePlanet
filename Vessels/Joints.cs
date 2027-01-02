namespace CubePlanet;

/// <summary>
/// A joint between two vessels (VESSELS.md section 52): the ring station's bearing made general. Each vessel stays a rigid body of its own;
/// the joint holds a point of one on a point of the other (a ball joint: a train's coupling, a trailer's hitch), and a hinge holds their
/// axes in line as well (a pivot: a bogie under a carriage, a turntable, a door), so all they can do is turn about it.
/// </summary>
public sealed class Joint
{
    public enum Kinds { Ball, Hinge }
    public Kinds Kind; public Vessel A, B;
    /// <summary>The point it holds, in A's frame and in B's; a hinge's axis likewise, and a direction across it in each (how far B has
    /// turned: <see cref="Angle"/>).</summary>
    public V3 La, Lb, Aa, Ab, RefA, RefB;
    /// <summary>The blocks that make it: a coupler on each side; a pivot (in A) and the cell on its face (in B). Gone: so is the joint.</summary>
    public int AX, AY, AZ, BX, BY, BZ;
    /// <summary>The most force it takes (N) before it breaks; 0: it never does.</summary>
    public double Strength;
    /// <summary>Last step: the force through it (N) and how far apart its two points were (m).</summary>
    public double Force, Error;
    public Vessel Other(Vessel v) => v == A ? B : A;
    /// <summary>A hinge: how far B has turned about the axis from where it was made (rad, -pi..pi).</summary>
    public double Angle
    {
        get
        {
            V3 ax = A.DirToWorld(Aa), ra = A.DirToWorld(RefA), rb = B.DirToWorld(RefB); rb -= ax * M.Dot(rb, ax);
            return Math.Atan2(M.Dot(M.Cross(ra, rb), ax), M.Dot(ra, rb));
        }
    }
}

/// <summary>
/// Every joint between vessels, and how vessels joined move: as a group, a step at a time together (VesselPhysics.StepGroup), the joints'
/// impulses each step after their forces and contacts and before they move (<see cref="Solve"/>): equal and opposite on the two sides, so
/// momentum and angular momentum are kept.
/// <list type="bullet">
/// <item>A ball joint takes the two vessels' velocities at its point to the same, and pulls its two points together (a fifth of the way a
/// step: no jolt); a hinge also turns their axes into line. Twelve rounds through a group's joints in turn (a train of many carriages).</item>
/// <item>A vessel asleep in a group is a wall that doesn't give, till the other side moves at its joint or wants to (an engine, a motor):
/// then it wakes. A vessel held up by a joint on something standing (a carriage on its bogies) stands too: it can sleep.</item>
/// <item>A coupling breaks past its strength.</item>
/// <item>The controls go through joints: a vessel with a seat (the pilot's, else the first) gives the ones joined to it its throttle and
/// its brakes, as a train's control line does (its wagons brake with it).</item>
/// </list>
/// Couplers couple on their own when two meet face to face (<see cref="Couple"/>); a pivot cuts its vessel in two at its face as soon as there
/// is something past it (<see cref="Engage"/>). Joined vessels don't collide with each other (VesselContacts).
/// </summary>
public static class Joints
{
    public static readonly List<Joint> All = new();
    public static bool Any => All.Count > 0;
    /// <summary>How much of a joint's gap is closed each step; how close (m) two couplers' faces must come to couple (touching), and how far
    /// off each other's line they may be (a knuckle gathers the other in); rounds of the solver.</summary>
    public const double Beta = .2, CoupleGap = .15, Gather = .5; const int Rounds = 12;
    public static void Clear() { All.Clear(); push.Clear(); rest.Clear(); speed.Clear(); }
    public static bool Joined(Vessel a, Vessel b) { foreach (var j in All) if (j.A == a && j.B == b || j.A == b && j.B == a) return true; return false; }
    public static bool In(Vessel v) { foreach (var j in All) if (j.A == v || j.B == v) return true; return false; }
    /// <summary>The joint made by v's block at (x, y, z) (a coupler or pivot, or the cell past a pivot's face), or null.</summary>
    public static Joint AtCell(Vessel v, int x, int y, int z)
    {
        foreach (var j in All) if (j.A == v && (j.AX, j.AY, j.AZ) == (x, y, z) || j.B == v && (j.BX, j.BY, j.BZ) == (x, y, z)) return j;
        return null;
    }
    /// <summary>The vessels joined to v, through other vessels too (v first).</summary>
    public static List<Vessel> Group(Vessel v)
    {
        var g = new List<Vessel> { v };
        for (int i = 0; i < g.Count; i++) foreach (var j in All) { if (j.A == g[i] && !g.Contains(j.B)) g.Add(j.B); else if (j.B == g[i] && !g.Contains(j.A)) g.Add(j.A); }
        return g;
    }
    /// <summary>Every group of joined vessels by its vessels (each group's list starting with the first of them in Vessels.All).</summary>
    public static Dictionary<Vessel, List<Vessel>> Groups()
    {
        var map = new Dictionary<Vessel, List<Vessel>>();
        foreach (var v in Vessels.All)
        {
            if (map.ContainsKey(v) || !In(v)) continue;
            var g = Group(v); g.Sort((a, b) => Vessels.All.IndexOf(a).CompareTo(Vessels.All.IndexOf(b)));
            foreach (var u in g) map[u] = g;
        }
        return map;
    }

    // ---------- each tick: joints gone, pivots, couplers ----------
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Vessel, System.Runtime.CompilerServices.StrongBox<int>> pivotsSeen = new();
    /// <summary>Start of a tick: joints whose vessels or blocks are gone go; pivots with something past them cut it off; couplers that meet couple.</summary>
    public static void Tick()
    {
        foreach (var d in new System.Collections.IDictionary[] { push, rest, speed }) // (vessels gone)
            foreach (var k in d.Keys.Cast<Vessel>().Where(k => !k.Listed).ToList()) d.Remove(k);
        for (int i = All.Count - 1; i >= 0; i--)
        {
            var j = All[i];
            if (!Vessels.All.Contains(j.A) || !Vessels.All.Contains(j.B) || j.A.Get(j.AX, j.AY, j.AZ) == 0 || j.B.Get(j.BX, j.BY, j.BZ) == 0) All.RemoveAt(i);
        }
        foreach (var v in Vessels.All.ToList())
        {
            if (v.Build != null) continue; // (not whole yet)
            if (v.Count == 0 || !Vessels.All.Contains(v)) continue;
            var box = pivotsSeen.GetOrCreateValue(v); if (box.Value == v.Ver + 1) continue; box.Value = v.Ver + 1; // (once for each shape it has)
            foreach (var pc in VesselPhysics.Get(v).Pivots.ToList()) if (Vessels.All.Contains(v)) Engage(v, pc.x, pc.y, pc.z, pc.n);
        }
        Couple();
    }

    /// <summary>A pivot at (x, y, z) of v facing n (its cell's frame): what is past its face, if it is held to the rest by the pivot alone,
    /// becomes a vessel of its own joined to it by a hinge about n through the middle of its face.</summary>
    public static Joint Engage(Vessel v, int x, int y, int z, V3 n)
    {
        int bx = x + (int)Math.Round(n.X), by = y + (int)Math.Round(n.Y), bz = z + (int)Math.Round(n.Z);
        if (v.Get(bx, by, bz) == 0 || v.InRing(x) || AtCell(v, x, y, z) != null) return null;
        // a dry run: from the cell past its face, never through the pivot; reaching the pivot's own side another way: it holds nothing
        var seen = new HashSet<long> { Vessel.CellKey(x, y, z), Vessel.CellKey(bx, by, bz) }; var q = new Queue<(int, int, int)>(); q.Enqueue((bx, by, bz)); var nb = new List<(int x, int y, int z)>();
        bool pivotSide = false;
        while (q.Count > 0 && !pivotSide)
        {
            var (cx, cy, cz) = q.Dequeue(); v.Around(cx, cy, cz, nb);
            foreach (var c in nb)
            {
                if (v.Get(c.x, c.y, c.z) == 0 || !seen.Add(Vessel.CellKey(c.x, c.y, c.z))) continue;
                if (Math.Abs(c.x - x) + Math.Abs(c.y - y) + Math.Abs(c.z - z) == 1) { pivotSide = true; break; } // (beside the pivot: joined to its side another way)
                q.Enqueue(c);
            }
        }
        if (pivotSide) return null;
        var parts = VesselSplit.Split(v, new List<VesselPhysics.DecouplerCell> { new() { X = x, Y = y, Z = z, North = n, Impulse = 0 } }, hullCuts: false);
        var a = parts.FirstOrDefault(p => p.Get(x, y, z) != 0); var b = parts.FirstOrDefault(p => p.Get(bx, by, bz) != 0);
        if (a == null || b == null || a == b) return null;
        if (b != v && b.Name == v.Name + " part") b.Name = v.Name + " (past its pivot)";
        if (a != v && a.Name == v.Name + " part") a.Name = v.Name + " (under its pivot)";
        V3 at = new V3(x + .5, y + .5, z + .5) + n * .5, across = Math.Abs(n.X) < .9 ? new V3(1, 0, 0) : new V3(0, 1, 0);
        V3 wAt = v.ToWorld(at), wn = v.DirToWorld(n), wr = v.DirToWorld(across);
        var j = new Joint { Kind = Joint.Kinds.Hinge, A = a, B = b, AX = x, AY = y, AZ = z, BX = bx, BY = by, BZ = bz,
                            La = a.ToLocal(wAt), Lb = b.ToLocal(wAt), Aa = Loc(a, wn), Ab = Loc(b, wn), RefA = Loc(a, wr), RefB = Loc(b, wr) };
        All.Add(j); return j;
    }
    static V3 Loc(Vessel v, V3 d) => new(M.Dot(d, v.Ex), M.Dot(d, v.Ey), M.Dot(d, v.Ez));

    /// <summary>Two couplers of two vessels face to face (touching: their faces within <see cref="CoupleGap"/> of each other's plane, within
    /// <see cref="Gather"/> of each other across it, facing each other), neither open nor coupled: they couple (a ball joint pulling their
    /// faces together).</summary>
    static void Couple()
    {
        var all = Vessels.All;
        for (int i = 0; i < all.Count; i++)
        {
            var a = all[i]; if (a.Count == 0) continue; var ca = VesselPhysics.Get(a).Couplers; if (ca.Count == 0) continue;
            for (int k = i + 1; k < all.Count; k++)
            {
                var b = all[k]; if (b.Count == 0 || a.Asleep && b.Asleep) continue; var cb = VesselPhysics.Get(b).Couplers; if (cb.Count == 0) continue;
                if ((a.BoundsCentre - b.BoundsCentre).Len > a.BoundsRadius + b.BoundsRadius + 1) continue;
                foreach (var p in ca)
                {
                    if (Open(a, p.x, p.y, p.z) || AtCell(a, p.x, p.y, p.z) != null) continue;
                    V3 fa = a.ToWorld(new V3(p.x + .5, p.y + .5, p.z + .5) + p.n * .5), na = a.DirToWorld(p.n);
                    foreach (var o in cb)
                    {
                        if (Open(b, o.x, o.y, o.z) || AtCell(b, o.x, o.y, o.z) != null) continue;
                        V3 fb = b.ToWorld(new V3(o.x + .5, o.y + .5, o.z + .5) + o.n * .5), nbw = b.DirToWorld(o.n);
                        V3 d = fb - fa; double along = Math.Abs(M.Dot(d, na));
                        if (along > CoupleGap || (d - na * M.Dot(d, na)).Len > Gather || M.Dot(na, nbw) > -.9) continue;
                        All.Add(new Joint { Kind = Joint.Kinds.Ball, A = a, B = b, AX = p.x, AY = p.y, AZ = p.z, BX = o.x, BY = o.y, BZ = o.z,
                                            La = a.ToLocal(fa), Lb = b.ToLocal(fb), Strength = Math.Min(p.strength, o.strength) });
                        a.Asleep = b.Asleep = false; a.SleepT = b.SleepT = 0;
                        Coupled?.Invoke(a, b);
                        goto next;
                    }
                }
                next:;
            }
        }
    }
    /// <summary>Tests and the HUD: two vessels just coupled.</summary>
    public static Action<Vessel, Vessel> Coupled;
    public static bool Open(Vessel v, int x, int y, int z) => v.Entity(x, y, z)?.Num("open") > .5;

    // ---------- a step of a group ----------
    sealed class Body { public Vessel V; public V3 Vel, W, Com; public double Im; public double[,] Ii; public bool Moves; }
    static readonly Dictionary<Vessel, V3> push = new(); static readonly Dictionary<Vessel, int> rest = new();
    static V3 Resp(Body b, V3 r, V3 j) => b.Moves ? j * b.Im + M.Cross(VesselPhysics.Mul(b.Ii, M.Cross(r, j)), r) : new V3();
    static void Apply(Body b, V3 r, V3 j) { if (!b.Moves) return; b.Vel += j * b.Im; b.W += VesselPhysics.Mul(b.Ii, M.Cross(r, j)); }
    static void Turn(Body b, V3 l) { if (b.Moves) b.W += VesselPhysics.Mul(b.Ii, l); }

    /// <summary>Before a group's step: the controls passed on, and the ones asleep woken if one of them wants to move or the other side of
    /// a joint moves.</summary>
    public static void Wake(List<Vessel> grp)
    {
        // the control line: the pilot's vessel, else the first with a seat, gives the rest its throttle and brakes
        Vessel ctl = Pilot.Seated && grp.Contains(Pilot.V) ? Pilot.V : grp.FirstOrDefault(u => VesselPhysics.Get(u).Pod != null);
        if (ctl != null) foreach (var u in grp) if (u != ctl) { u.Throttle = ctl.Throttle; u.Brake = ctl.Brake; }
        double fast = grp.Max(u => u.Vel.Len); foreach (var u in grp) speed[u] = fast;
        var js = All.Where(j => grp.Contains(j.A)).ToList(); if (js.Count == 0) return;
        // one of them wanting to move (an engine, a motor): all of them woken (a train starting: its wagons are not walls); else asleep beside
        // one that moves at the joint: woken
        if (grp.Any(u => !u.Asleep && VesselPhysics.Wakes(u))) foreach (var u in grp) if (u.Asleep) { u.Asleep = false; u.SleepT = 0; }
        for (int pass = 0; pass < 2; pass++)
            foreach (var j in js)
            {
                if (j.A.Asleep == j.B.Asleep) continue;
                var (s, m) = j.A.Asleep ? (j.A, j.B) : (j.B, j.A);
                V3 at = m.ToWorld(m == j.A ? j.La : j.Lb);
                if (VesselPhysics.Wakes(m) || Vessels.PointVel(m, at).Len > .03) { s.Asleep = false; s.SleepT = 0; }
            }
    }
    /// <summary>
    /// The impulses that hold a group's joints, after its vessels' forces and contacts and before they move (h s): their velocities at each
    /// joint the same, its gap closed a fifth a step.
    /// </summary>
    public static void Solve(List<Vessel> grp, double h)
    {
        var js = All.Where(j => grp.Contains(j.A)).ToList(); if (js.Count == 0) return;
        var bodies = new Dictionary<Vessel, Body>();
        Body B(Vessel v)
        {
            if (bodies.TryGetValue(v, out var b)) return b;
            b = new Body { V = v, Vel = v.Vel, W = v.AngVel, Com = v.ToWorld(v.CoM), Moves = !v.Asleep && v.Mass > 0 };
            b.Im = b.Moves ? 1 / v.Mass : 0; b.Ii = b.Moves ? VesselPhysics.Inv(VesselPhysics.WorldInertia(v)) : new double[3, 3];
            return bodies[v] = b;
        }
        var rows = js.Select(j =>
        {
            Body a = B(j.A), b = B(j.B); V3 pa = j.A.ToWorld(j.La), pb = j.B.ToWorld(j.Lb), ra = pa - a.Com, rb = pb - b.Com, err = pb - pa;
            var K = new double[3, 3];
            for (int c = 0; c < 3; c++) { V3 e = c == 0 ? new V3(1, 0, 0) : c == 1 ? new V3(0, 1, 0) : new V3(0, 0, 1), k = Resp(a, ra, e) + Resp(b, rb, e); K[0, c] = k.X; K[1, c] = k.Y; K[2, c] = k.Z; }
            V3 bias = err * (Beta / h); if (bias.Len > 1) bias = bias / bias.Len; // (a gap closed at most at 1 m/s)
            // a hinge: the axes, two directions across them, the turn between them, and how hard each is to turn about those
            V3 aa = j.A.DirToWorld(j.Aa), ab = j.B.DirToWorld(j.Ab), t1 = new(), t2 = new(), tb = new(); double k11 = 0, k12 = 0, k22 = 0;
            if (j.Kind == Joint.Kinds.Hinge)
            {
                t1 = M.Nrm(M.Cross(aa, Math.Abs(aa.X) < .9 ? new V3(1, 0, 0) : new V3(0, 1, 0))); t2 = M.Cross(aa, t1);
                V3 Ki(V3 t) => (a.Moves ? VesselPhysics.Mul(a.Ii, t) : new V3()) + (b.Moves ? VesselPhysics.Mul(b.Ii, t) : new V3());
                k11 = M.Dot(t1, Ki(t1)); k12 = M.Dot(t1, Ki(t2)); k22 = M.Dot(t2, Ki(t2));
                tb = M.Cross(aa, ab) * (Beta / h);
            }
            return (j, a, b, ra, rb, Kinv: a.Moves || b.Moves ? VesselPhysics.Inv(K) : null, bias, t1, t2, tb, k11, k12, k22, acc: new V3(), err);
        }).ToList();
        for (int it = 0; it < Rounds; it++)
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i]; if (r.Kinv == null) continue;
                V3 vrel = r.b.Vel + M.Cross(r.b.W, r.rb) - r.a.Vel - M.Cross(r.a.W, r.ra);
                V3 lam = VesselPhysics.Mul(r.Kinv, vrel + r.bias) * -1;
                Apply(r.b, r.rb, lam); Apply(r.a, r.ra, lam * -1); r.acc += lam;
                if (r.j.Kind == Joint.Kinds.Hinge)
                {
                    V3 wrel = r.b.W - r.a.W; double b1 = M.Dot(wrel + r.tb, r.t1), b2 = M.Dot(wrel + r.tb, r.t2), det = r.k11 * r.k22 - r.k12 * r.k12;
                    if (det > 1e-30)
                    {
                        double l1 = -(r.k22 * b1 - r.k12 * b2) / det, l2 = -(r.k11 * b2 - r.k12 * b1) / det; V3 L = r.t1 * l1 + r.t2 * l2;
                        Turn(r.b, L); Turn(r.a, L * -1);
                    }
                }
                rows[i] = r;
            }
        foreach (var b in bodies.Values)
        {
            if (!b.Moves) continue;
            push[b.V] = push.GetValueOrDefault(b.V) + (b.Vel - b.V.Vel) * (1 / h);
            b.V.Vel = b.Vel; b.V.AngVel = b.W;
        }
        foreach (var r in rows)
        {
            r.j.Force = r.acc.Len / h; r.j.Error = r.err.Len;
            if (r.j.Strength > 0 && r.j.Force > r.j.Strength) { All.Remove(r.j); Broke?.Invoke(r.j); UI.Note($"{r.j.A.Name} and {r.j.B.Name}: the coupling broke ({r.j.Force / 1000:0} kN)", 4); }
        }
    }
    static readonly Dictionary<Vessel, double> speed = new();
    /// <summary>The speed of the fastest vessel joined to v (this step; v's own if it is joined to none): a train is still only when all of it is.</summary>
    public static double Speed(Vessel v) => speed.TryGetValue(v, out double s) && In(v) ? Math.Max(s, v.Vel.Len) : v.Vel.Len;
    /// <summary>Tests: a joint just broken.</summary>
    public static Action<Joint> Broke;
    /// <summary>The push the joints gave v this step (m/s^2), felt aboard as the ground's is (VesselPhysics.StepOnce); taken once.</summary>
    public static V3 TakePush(Vessel v) { if (!push.Remove(v, out var p)) return new V3(); return p; }
    /// <summary>v's own contacts with the ground this step (before <see cref="Holds"/>).</summary>
    public static void NoteResting(Vessel v, int n) => rest[v] = n;
    /// <summary>Is v held by a joint on a vessel standing (asleep, or on the ground): it stands too (it may sleep)?</summary>
    public static bool Holds(Vessel v)
    {
        foreach (var j in All) { var o = j.A == v ? j.B : j.B == v ? j.A : null; if (o != null && (o.Asleep || rest.GetValueOrDefault(o) > 0)) return true; }
        return false;
    }

    // ---------- saving ----------
    public static System.Text.Json.Nodes.JsonArray Save()
    {
        static System.Text.Json.Nodes.JsonArray V(V3 v) => new() { v.X, v.Y, v.Z };
        var a = new System.Text.Json.Nodes.JsonArray();
        foreach (var j in All)
            a.Add(new System.Text.Json.Nodes.JsonObject
            {
                ["kind"] = j.Kind.ToString().ToLowerInvariant(), ["a"] = j.A.Id, ["b"] = j.B.Id, ["la"] = V(j.La), ["lb"] = V(j.Lb), ["aa"] = V(j.Aa), ["ab"] = V(j.Ab),
                ["ref_a"] = V(j.RefA), ["ref_b"] = V(j.RefB), ["cell_a"] = new System.Text.Json.Nodes.JsonArray { j.AX, j.AY, j.AZ }, ["cell_b"] = new System.Text.Json.Nodes.JsonArray { j.BX, j.BY, j.BZ }, ["strength"] = j.Strength,
            });
        return a;
    }
    public static void Load(System.Text.Json.Nodes.JsonNode n)
    {
        All.Clear(); if (n is not System.Text.Json.Nodes.JsonArray arr) return;
        static V3 V(System.Text.Json.Nodes.JsonNode j) => j == null ? new V3() : new((double)j[0], (double)j[1], (double)j[2]);
        foreach (var j in arr)
        {
            var a = Vessels.ById((int)j["a"]); var b = Vessels.ById((int)j["b"]); if (a == null || b == null) continue;
            All.Add(new Joint
            {
                Kind = (string)j["kind"] == "hinge" ? Joint.Kinds.Hinge : Joint.Kinds.Ball, A = a, B = b, La = V(j["la"]), Lb = V(j["lb"]), Aa = V(j["aa"]), Ab = V(j["ab"]), RefA = V(j["ref_a"]), RefB = V(j["ref_b"]),
                AX = (int)j["cell_a"][0], AY = (int)j["cell_a"][1], AZ = (int)j["cell_a"][2], BX = (int)j["cell_b"][0], BY = (int)j["cell_b"][1], BZ = (int)j["cell_b"][2], Strength = (double?)j["strength"] ?? 0,
            });
        }
    }
}

/// <summary>A coupler: couples on its own with another vessel's coupler it meets face to face; right click opens it (uncoupling it if it
/// was coupled: it won't couple again till closed) or closes it.</summary>
public sealed class CouplerBehavior : BlockBehavior
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override bool Usable => true;
    public override bool OnUse(BlockPos p, int id, int state)
    {
        var e = BlockStates.EntityOrNew(p, id); bool open = e.Num("open") <= .5; e.SetNum("open", open ? 1 : 0);
        if (p.Vessel is { } v && Joints.AtCell(v, p.X, p.Y, p.Z) is { } j && open) { Joints.All.Remove(j); UI.Note($"Uncoupled: {j.A.Name} and {j.B.Name} part", 3); }
        else UI.Note(open ? "Coupler open: it won't couple (right click: close it)" : "Coupler closed: it couples with a coupler it meets face to face", 3);
        return true;
    }
    public override string Describe(BlockEntity e)
    {
        double kN = (DEFS[e.BlockId]?.Vessel?.CouplerStrength ?? 0) / 1000;
        if (e.Pos.Vessel is { } v && Joints.AtCell(v, e.Pos.X, e.Pos.Y, e.Pos.Z) is { } j)
            return $"COUPLER: COUPLED TO {j.Other(v).Name.ToUpperInvariant()}, {j.Force / 1000:0.0} KN THROUGH IT (BREAKS AT {kN:0} KN). RIGHT CLICK: UNCOUPLE";
        return e.Num("open") > .5 ? "COUPLER: OPEN (RIGHT CLICK: CLOSE)" : $"COUPLER: READY, COUPLES WITH ONE IT MEETS FACE TO FACE (TAKES {kN:0} KN)";
    }
}

/// <summary>A pivot: what is built on its face turns about it (a hinge through the middle of its face, along its facing).</summary>
public sealed class PivotBehavior : BlockBehavior
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override string Describe(BlockEntity e)
    {
        if (e.Pos.Vessel is { } v && Joints.AtCell(v, e.Pos.X, e.Pos.Y, e.Pos.Z) is { Kind: Joint.Kinds.Hinge } j)
            return $"PIVOT: {j.B.Name.ToUpperInvariant()} TURNS ON IT, {j.Angle * 180 / Math.PI:+0.0;-0.0} DEGREES ROUND, {j.Force / 1000:0.0} KN ON IT";
        return "PIVOT: WHAT IS BUILT ON ITS FACE TURNS ABOUT IT (ONLY THROUGH IT: NOTHING ELSE MAY HOLD IT)";
    }
}
