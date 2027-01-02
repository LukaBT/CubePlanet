namespace CubePlanet;

/// <summary>
/// Vessels against each other (VESSELS.md section 21): the outer corners of each (VesselPhysics.Info.Shell) tested against the other's
/// blocks (Vessel.SolidAt: its straight cells, a ring's band, a hull's skin), both ways, for pairs whose bounds come near each other
/// this tick. Impulses at the touching points on both, by their masses and inertias (momentum and angular momentum kept), with
/// friction, a bounce when they hit fast, and the overlap pushed out gently; a hit faster than a block's crash_speed breaks it, on
/// either side. A ring station's two halves (moving as one: Bearings) and a vessel asleep are walls that don't give (a ring station
/// weighs a hundred times a rocket); a hit faster than <see cref="WakeFrom"/> wakes a sleeping one. The two halves of
/// one bearing never collide with each other.
/// </summary>
public static class VesselContacts
{
    /// <summary>Tests: no contacts between vessels.</summary>
    public static bool Off;
    /// <summary>Pairs whose bounds may meet this tick, and the vessels in them.</summary>
    static readonly List<(Vessel a, Vessel b)> pairs = new(); static readonly HashSet<Vessel> near = new();
    /// <summary>What the last <see cref="Step"/>s saw (tests, HUD): contacts, the hardest hit (m/s).</summary>
    public static int LastCount; public static double LastImpact;
    /// <summary>Benches: corners tested, hits, and the time finding corners, working out their way out, and solving (Stopwatch ticks).</summary>
    public static long ProfCorners, ProfHits, ProfFind, ProfOut, ProfSolve, ProfSteps;

    /// <summary>Is v in a pair that may touch this tick (it must step, not coast on rails)?</summary>
    public static bool Near(Vessel v) => near.Contains(v);
    /// <summary>A vessel this small next to a big one is tested by its own corners only, unless the big one's shell is made already.</summary>
    public const int Debris = 64;
    public static bool Any => pairs.Count > 0;
    public static IReadOnlyList<(Vessel a, Vessel b)> Pairs => pairs;

    /// <summary>Start of a tick of dt s: the pairs whose bounding spheres come within reach (what they close in dt, and 0.5 m).</summary>
    public static void Find(double dt)
    {
        pairs.Clear(); near.Clear(); pose.Clear(); PruneNear(); if (Off || Vessels.All.Count < 2) return;
        var all = Vessels.All;
        for (int i = 0; i < all.Count; i++)
            for (int j = i + 1; j < all.Count; j++)
            {
                Vessel a = all[i], b = all[j]; if (a.Count == 0 || b.Count == 0 || a.Asleep && b.Asleep || a.Carrier != null || b.Carrier != null) continue; // (one still being built goes with its builder's ship)
                var ba = Bearings.All.Count > 0 ? Bearings.Of(a) : null; if (ba != null && ba == Bearings.Of(b)) continue; // one station's halves
                if (Joints.Any && Joints.Joined(a, b)) continue; // (joined: their joint holds them)
                double ra = a.BoundsRadius, rb = b.BoundsRadius, close = (a.Vel - b.Vel).Len + a.AngVel.Len * ra + b.AngVel.Len * rb;
                V3 apart = b.BoundsCentre - a.BoundsCentre; if (apart.Len > ra + rb + close * dt + .5) continue;
                // (fast ones: only those whose ways come together, with what gravity may bend them: ships passing 5 km off at 3 km/s stay on their orbits)
                if (FastImpacts.Fast(a, b) && !FastImpacts.Meet(apart, a.Vel - b.Vel, ra + rb + 1 + dt * dt + (a.AngVel.Len * ra + b.AngVel.Len * rb) * dt, dt)) continue;
                // a ring station's ring is a short wide cylinder, not its 300 m sphere: what is outside the cylinder it sweeps turning can't
                // be touched by it (a ship backed off its still part was "near" the ring for half an hour, stepped in 0.02 s steps)
                if (OutsideRing(a, b, dt) || OutsideRing(b, a, dt)) continue;
                pairs.Add((a, b)); near.Add(a); near.Add(b);
            }
        foreach (var v in near) pose[v] = (v.Pos, v.Ex, v.Ey, v.Ez);
    }
    /// <summary>Vessel o (a sphere round its bounds) is clear of ring r's cylinder (the band's outer radius round its axis, its width
    /// along it) by more than they close in dt: the ring can't touch it whichever way it turns.</summary>
    /// <summary>Vessel o is clear of ring r's cylinder (r is a ring station's ring), however long: for the landing autopilot backing off.</summary>
    public static bool OutsideRingOf(Vessel r, Vessel o) => r.Ring is { Hull: false } && OutsideRing(r, o, 0);
    static bool OutsideRing(Vessel r, Vessel o, double dt)
    {
        if (r.Ring is not { Hull: false } rg) return false;
        V3 l = r.ToLocal(o.BoundsCentre); double dx = l.X - rg.Cx, dy = l.Y - rg.Cy, radial = Math.Max(0, Math.Sqrt(dx * dx + dy * dy) - rg.Rout - 1);
        double along = Math.Max(0, Math.Max(rg.Z0 - l.Z, l.Z - (rg.Z0 + rg.W))), gap = Math.Sqrt(radial * radial + along * along);
        double close = (o.Vel - r.Vel).Len + o.AngVel.Len * o.BoundsRadius; // (the ring's own turning stays inside its cylinder)
        return gap > o.BoundsRadius + close * dt + .5;
    }
    /// <summary>
    /// Where each vessel near another was at the start of this step: vessels step one after another (a ring station's two halves in one
    /// go), so when one tests its corners against another, the other may already be a step ahead: in orbit, at 1.5 km/s, 30 m along. Both
    /// are taken where they were at the step's start (a rocket stopped 8 m short of a station's hatch, held off by a tank 30 m to its side
    /// where the station would be after the step).
    /// </summary>
    static readonly Dictionary<Vessel, (V3 pos, V3 ex, V3 ey, V3 ez)> pose = new();
    static V3 W(Vessel v, V3 l) => pose.TryGetValue(v, out var p) ? p.pos + p.ex * l.X + p.ey * l.Y + p.ez * l.Z : v.ToWorld(l);
    static V3 L(Vessel v, V3 w) { if (!pose.TryGetValue(v, out var p)) return v.ToLocal(w); V3 d = w - p.pos; return new V3(M.Dot(d, p.ex), M.Dot(d, p.ey), M.Dot(d, p.ez)); }
    static V3 Centre(Vessel v) => W(v, new V3((v.MinX + v.MaxX + 1) * .5, (v.MinY + v.MaxY + 1) * .5, (v.MinZ + v.MaxZ + 1) * .5));

    /// <summary>A vessel's cell hit something at so many m/s: a charge there or beside it goes off if that is enough for it.</summary>
    public static void Struck(Vessel v, (int x, int y, int z) c, double speed)
    {
        if (v != null && Sounds.On) Sounds.Knock(v.Get(c.x, c.y, c.z), v.ToWorld(v.Point(c.x + .5, c.y + .5, c.z + .5)), .5 * Math.Min(v.Mass, 20000) * speed * speed * .02, v); // (a fiftieth of what the nearest 20 t bring)
        for (int k = -1; k < 6; k++)
        {
            int x = c.x, y = c.y, z = c.z; if (k >= 0) (x, y, z) = v.Next(x, y, z, k, out _);
            int id = v.Get(x, y, z); if (ChargeBehavior.Is(id) && speed >= DEFS[id].Vessel.Charge.Impact && BlockStates.EntityOrNew(Electric.MainPart(v.At(x, y, z)), id) is { } e) pending.Add((e, v.ToWorld(v.Point(x + .5, y + .5, z + .5))));
        }
    }
    static readonly List<(BlockEntity e, V3 at)> pending = new();
    /// <summary>Those struck go off (after the step: they leave their vessel).</summary>
    public static void FireStruck() { if (pending.Count == 0) return; var l = pending.GroupBy(q => q.e).Select(q => q.First()).ToList(); pending.Clear(); foreach (var (e, at) in l) if (e.Pos.Id == e.BlockId) ChargeBehavior.Fire(e); else Explosions.Set(DEFS[e.BlockId].Vessel.Charge.Kg, 0, at, what: DEFS[e.BlockId].Name); } // (or the hit broke it: there)

    /// <summary>Is u above v, against the gravity there (resting on it)?</summary>
    static bool OnTopOf(Vessel u, Vessel v)
    {
        V3 cu = W(u, u.CoM), cv = W(v, v.CoM), g = VesselPhysics.GravityAt(cv); if (g.Len2 < 1e-6) return false;
        return M.Dot(cu - cv, -g) > 0;
    }
    /// <summary>Does v give when hit (false: a wall: asleep, or half of a ring station)?</summary>
    static bool Moves(Vessel v) => !v.Asleep && (Bearings.All.Count == 0 || Bearings.Of(v) == null);

    /// <summary>A body in the solve: its velocities as they change, centre of mass, inverse mass and world inverse inertia (zero: a wall).</summary>
    sealed class Body { public Vessel V; public V3 Vel, W, Com; public double InvM; public double[,] Ii = new double[3, 3]; public bool Moves; }
    static Body Make(Vessel v)
    {
        var b = new Body { V = v, Vel = v.Vel, W = v.AngVel, Com = W(v, v.CoM), Moves = Moves(v) };
        if (b.Moves && v.Mass > 0) { b.InvM = 1 / v.Mass; b.Ii = VesselPhysics.Inv(VesselPhysics.WorldInertia(v)); }
        if (!b.Moves && v.Asleep) { b.Vel = new V3(); b.W = new V3(); }
        return b;
    }
    static V3 VelAt(Body b, V3 w) => b.Vel + M.Cross(b.W, w - b.Com);
    static double K(Body b, V3 r, V3 n) => b.InvM + M.Dot(n, M.Cross(VesselPhysics.Mul(b.Ii, M.Cross(r, n)), r));
    static void Push(Body b, V3 r, V3 j) { if (!b.Moves) return; b.Vel += j * b.InvM; b.W += VesselPhysics.Mul(b.Ii, M.Cross(r, j)); }

    /// <summary>A touching point: p pushed along n (out of q's blocks), q the other way; the corner's cell (on its owner) and the other's
    /// cell there; how deep it is in.</summary>
    struct Hit { public V3 W, N; public Body P, Q; public double Depth, Impact; public Vessel Owner, Other; public (int x, int y, int z) OwnCell, OtherCell; }

    /// <summary>
    /// v's contacts with the vessels near it, in its step (h s) after its velocity was integrated and before it moves: impulses on both,
    /// the overlap pushed out (v's share moves its Pos: the caller places it from there), broken blocks. Returns how many points touch;
    /// resting: how many of them are on a vessel that doesn't give and is asleep (for sleeping, like the ground).
    /// </summary>
    public static int Step(Vessel v, double h, out int resting)
    {
        resting = 0; if (pairs.Count == 0 || !near.Contains(v)) return 0;
        long tf0 = System.Diagnostics.Stopwatch.GetTimestamp(); ProfSteps++;
        var me = Make(v); var hits = new List<Hit>();
        foreach (var (a, b) in pairs)
        {
            if (a != v && b != v) continue;
            var u = a == v ? b : a; if (!Vessels.All.Contains(u) || u.Count == 0 || FastImpacts.Fast(u, v)) continue; // (fast: FastImpacts, all along their way)
            var them = Make(u); int n0 = hits.Count;
            Corners(v, u, me, them, hits); // v's corners in u: v pushed out of u
            Corners(u, v, them, me, hits); // u's corners in v: u pushed out of v
            if (hits.Count > n0 && u.Asleep && me.Moves && (v.Vel.Len2 > .0025 || v.AngVel.Len2 > 1e-6) && (Bearings.All.Count == 0 || Bearings.Of(u) == null) && OnTopOf(u, v))
            {   // moving under one asleep on it (a jet parked on a carrier's deck as it gets under way): it wakes and goes with it, not a wall
                // (the carrier stood still at full throttle against the jet and the lander asleep on its deck). One asleep under a vessel
                // that moves (set down on it) is still a wall: a landed vessel.
                u.Asleep = false; u.SleepT = u.SteadyT = 0; hits.RemoveRange(n0, hits.Count - n0); them = Make(u);
                Corners(v, u, me, them, hits); Corners(u, v, them, me, hits);
            }
        }
        ProfFind += System.Diagnostics.Stopwatch.GetTimestamp() - tf0; ProfHits += hits.Count;
        LastCount = hits.Count; if (hits.Count == 0) return 0;
        long ts0 = System.Diagnostics.Stopwatch.GetTimestamp(); try {
        // ---- impulses: each point's total impulse so far kept and never pulling (projected Gauss-Seidel, 16 rounds), toward parting at the
        //      bounce's share of how fast it hit (a hard hit) or not at all; friction up to its share of that point's push
        var acc = new double[hits.Count]; var target = new double[hits.Count];
        for (int i = 0; i < hits.Count; i++)
        {
            var c = hits[i]; double vn = M.Dot(VelAt(c.P, c.W) - VelAt(c.Q, c.W), c.N);
            c.Impact = Math.Max(0, -vn); hits[i] = c; LastImpact = Math.Max(LastImpact, c.Impact);
            if (Environment.GetEnvironmentVariable("CP_CONTACT_DBG") is string cdb && c.Impact > (double.TryParse(cdb, out double cdt) ? cdt : 5))
                Console.WriteLine($"CONTACT {c.P.V.Name} vs {c.Q.V.Name}: {c.Impact:0.0} m/s cells {c.OwnCell} {c.Owner?.Name} / {c.OtherCell}; P vel {c.P.Vel.Len:0.0} w {c.P.W.Len:0.000} r {(c.W - c.P.Com).Len:0.0} at {VelAt(c.P, c.W).Len:0.0}; Q vel {c.Q.Vel.Len:0.0} w {c.Q.W.Len:0.000} r {(c.W - c.Q.Com).Len:0.0} at {VelAt(c.Q, c.W).Len:0.0}; P-Q vel {(c.P.Vel - c.Q.Vel).Len:0.00}; depth {c.Depth:0.000}; moves {c.P.Moves}/{c.Q.Moves}");
            target[i] = c.Impact > VesselPhysics.BounceFrom ? VesselPhysics.Bounce * c.Impact : 0;
        }
        for (int it = 0; it < 16; it++)
            for (int i = 0; i < hits.Count; i++)
            {
                var c = hits[i]; V3 rp = c.W - c.P.Com, rq = c.W - c.Q.Com;
                double vn = M.Dot(VelAt(c.P, c.W) - VelAt(c.Q, c.W), c.N);
                double k = K(c.P, rp, c.N) + K(c.Q, rq, c.N); if (k <= 0) continue;
                double nj = Math.Max(0, acc[i] + (target[i] - vn) / k), j = nj - acc[i]; acc[i] = nj;
                if (j != 0) { Push(c.P, rp, c.N * j); Push(c.Q, rq, c.N * -j); }
                V3 vr = VelAt(c.P, c.W) - VelAt(c.Q, c.W), vt = vr - c.N * M.Dot(vr, c.N); double vtl = vt.Len;
                if (vtl > 1e-6 && acc[i] > 0)
                {
                    V3 t = vt / vtl; double kt = K(c.P, rp, t) + K(c.Q, rq, t); if (kt <= 0) continue;
                    double jt = Math.Min(vtl / kt, VesselPhysics.Friction * Math.Max(j, 0) + 1e-12);
                    Push(c.P, rp, t * -jt); Push(c.Q, rq, t * jt);
                }
            }
        // ---- back into the vessels; a vessel that doesn't give wakes when hit hard (it was asleep: next tick it moves)
        var bodies = hits.SelectMany(c => new[] { c.P, c.Q }).Distinct().ToList();
        foreach (var b in bodies)
        {
            if (b.Moves) { b.V.Vel = b.Vel; b.V.AngVel = b.W; b.V.Home = false; }
            else if (b.V.Asleep && hits.Any(c => (c.P == b || c.Q == b) && c.Impact > WakeFrom)) { b.V.Asleep = false; b.V.SleepT = b.V.SteadyT = 0; }
        }
        // ---- the overlap out, gently (a third of the deepest point's depth a step), shared by how much each gives
        foreach (var g in hits.GroupBy(c => (c.P, c.Q)))
        {
            var c = g.OrderByDescending(x => x.Depth).First(); double over = c.Depth - .005; if (over <= 0) continue;
            double sp = c.P.InvM, sq = c.Q.InvM, sum = sp + sq; if (sum <= 0) continue;
            V3 move = c.N * (over * .3);
            if (c.P.Moves) c.P.V.Pos += move * (sp / sum);
            if (c.Q.Moves) c.Q.V.Pos -= move * (sq / sum);
        }
        foreach (var c in hits) if ((c.P.V == v && !c.Q.Moves && c.Q.V.Asleep) || (c.Q.V == v && !c.P.Moves && c.P.V.Asleep)) { resting++; RestsOn.AddOrUpdate(v, c.P.V == v ? c.Q.V : c.P.V); }
        // ---- crashes: a corner that hit faster than its block (or the block it hit) can take breaks it
        var broken = new Dictionary<Vessel, HashSet<(int, int, int)>>();
        void Hurt(Vessel o, (int x, int y, int z) cell, double speed)
        {
            int id = o.Get(cell.x, cell.y, cell.z); if (id == 0 || speed <= (DEFS[id]?.CrashSpeed ?? 10)) return;
            if (!broken.TryGetValue(o, out var s)) broken[o] = s = new(); s.Add(cell);
        }
        foreach (var c in hits) { if (c.Impact > 2) { Struck(c.Owner, c.OwnCell, c.Impact); Struck(c.Other, c.OtherCell, c.Impact); } Hurt(c.Owner, c.OwnCell, c.Impact); Hurt(c.Other, c.OtherCell, c.Impact); }
        foreach (var (o, cells) in broken) if (Vessels.All.Contains(o)) Explosions.Wreck(o, cells, false);
        return hits.Count;
        } finally { ProfSolve += System.Diagnostics.Stopwatch.GetTimestamp() - ts0; }
    }

    /// <summary>
    /// Corners worth testing, per pair (a's corners in b): a full pass keeps those with a block of b within <see cref="Margin"/> m (any
    /// block in the cells round them: a superset of all that can touch); the steps after it test only those, until a and b may have
    /// moved <see cref="Margin"/> m against each other since (sliding and turning, for the farthest corner). Before, every step tested
    /// every corner within reach: a Starship resting against a ring station's still part, 22,000 corners for 110 touching, 14.5 ms a
    /// step, five steps each 0.1 s.
    /// </summary>
    sealed class NearSet { public int VerA, VerB; public List<(V3 p, int x, int y, int z)> Shell; public V3 T, C; public double[,] Rm; public double Far; public List<int> Keep = new(); }
    static readonly Dictionary<(Vessel, Vessel), NearSet> nearCache = new();
    /// <summary>How far (m) the corners kept round a pair reach, and so how far the two may move against each other before a full pass.</summary>
    public const double Margin = .5;
    /// <summary>Benches: each pair's corners kept.</summary>
    public static string KeptText() => string.Join(", ", nearCache.Select(kv => $"{kv.Key.Item1.Name} in {kv.Key.Item2.Name}: {kv.Value.Keep.Count} kept"));
    /// <summary>Benches: no kept corners, a full pass every step (CP_NO_CONTACT_CACHE).</summary>
    public static bool NoCache = Environment.GetEnvironmentVariable("CP_NO_CONTACT_CACHE") != null;
    /// <summary>Full passes made (benches).</summary>
    public static long FullPasses;
    /// <summary>b's frame as seen from a's: its rotation and the place of a's origin in b's local coordinates (the step-start poses).</summary>
    static (double[,] R, V3 t) Rel(Vessel a, Vessel b)
    {
        V3 ax = W(a, new V3(1, 0, 0)) - W(a, new V3()), ay = W(a, new V3(0, 1, 0)) - W(a, new V3()), az = W(a, new V3(0, 0, 1)) - W(a, new V3());
        V3 bx = L(b, W(b, new V3()) + ax) , by = L(b, W(b, new V3()) + ay), bz = L(b, W(b, new V3()) + az), o = L(b, W(a, new V3()));
        V3 b0 = L(b, W(b, new V3())); bx -= b0; by -= b0; bz -= b0;
        return (new[,] { { bx.X, by.X, bz.X }, { bx.Y, by.Y, bz.Y }, { bx.Z, by.Z, bz.Z } }, o);
    }
    /// <summary>Any block of b in the cells round local point l (within a cell: straight cells, and a band's by where l falls on it).</summary>
    static bool BlockNear(Vessel b, V3 l)
    {
        int x0 = (int)Math.Floor(l.X), y0 = (int)Math.Floor(l.Y), z0 = (int)Math.Floor(l.Z);
        for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) if (b.Get(x0 + dx, y0 + dy, z0 + dz) != 0) return true;
        if (b.Ring != null && b.RingCellAt(l, out int rx, out int ry, out int rz, out _))
            for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) if (b.Get(b.Wrap(rx + dx), ry + dy, rz + dz) != 0) return true;
        return false;
    }
    /// <summary>The outer corners of a (owner) inside b's blocks, near b: each a hit pushing a's body out of b.</summary>
    static bool Stale(Vessel a, Vessel b, VesselPhysics.Info inf, double[,] Rm, V3 T, out NearSet nc) =>
        !nearCache.TryGetValue((a, b), out nc) || nc.VerA != a.Ver || nc.VerB != b.Ver || !ReferenceEquals(nc.Shell, inf.ShellPart) || Moved(nc, Rm, T) > Margin * .9;
    /// <summary>The corners of a near b's blocks now (it only looks: several at once may).</summary>
    static NearSet FullPass(Vessel a, Vessel b, VesselPhysics.Info inf, double[,] Rm, V3 T)
    {
        V3 centre = L(a, Centre(b)); double reach = b.BoundsRadius + 1; var nc = new NearSet { VerA = a.Ver, VerB = b.Ver, Shell = inf.ShellPart, T = T, Rm = Rm };
        V3 sum = new(); int cnt = 0;
        foreach (int i in inf.ShellNear(a, centre, reach))
        {
            var (p0, _, _, _) = nc.Shell[i]; sum += p0; cnt++;
            if (BlockNear(b, L(b, W(a, p0)))) nc.Keep.Add(i);
        }
        Interlocked.Add(ref ProfCorners, cnt);
        // (turning measured about the middle of the corners looked at, not a's origin: a ring's is 200 m from the ship beside its hub)
        nc.C = cnt > 0 ? sum / cnt : new V3(); foreach (int i in inf.ShellNear(a, centre, reach)) nc.Far = Math.Max(nc.Far, (nc.Shell[i].p - nc.C).Len);
        return nc;
    }
    /// <summary>The pairs whose kept corners are out of date looked at again side by side, before the steps that use them (dozens of pieces of a ship
    /// blown up, hundreds of pairs: one after the other 10 to 20 ms a tick). Only where both shells are there already (VesselPhysics.MakeReady).</summary>
    public static void MakeReady()
    {
        if (pairs.Count < 4 || NoCache) return; var l = new List<(Vessel a, Vessel b, VesselPhysics.Info inf, double[,] R, V3 T)>();
        foreach (var (p, q) in pairs)
            for (int s = 0; s < 2; s++)
            {
                var (a, b) = s == 0 ? (p, q) : (q, p); if (a.InfoCache is not { } inf || inf.Ver != a.Ver || !inf.Whole || FastImpacts.Fast(a, b)) continue;
                var (R, T) = Rel(a, b); if (Stale(a, b, inf, R, T, out _)) l.Add((a, b, inf, R, T));
            }
        if (l.Count < 4) return; var made = new NearSet[l.Count];
        VesselMesh.SideBySide(l.Count, double.PositiveInfinity, i => made[i] = FullPass(l[i].a, l[i].b, l[i].inf, l[i].R, l[i].T));
        for (int i = 0; i < made.Length; i++) { nearCache[(l[i].a, l[i].b)] = made[i]; FullPasses++; }
    }
    static void Corners(Vessel a, Vessel b, Body ba, Body bb, List<Hit> hits)
    {
        var inf = VesselPhysics.Get(a); 
        // a few loose blocks by a big station (a plate broken off its floor): their own corners in it are enough; its shell, hundreds of
        // thousands of corners, is not made again after every edit for them (half a second each time)
        if (b.Count <= Debris && a.Count > 20000 && !inf.HasShell) return;
        // the corners kept for this pair, or a full pass now (a or b changed, or they may have moved Margin against each other since)
        var (Rm, T) = Rel(a, b);
        if (Stale(a, b, inf, Rm, T, out var nc)) { nearCache[(a, b)] = nc = FullPass(a, b, inf, Rm, T); FullPasses++; }
        foreach (int i in nc.Keep)
        {
            var (p, x, y, z) = nc.Shell[i]; ProfCorners++;
            if (inf.Wheels.Count > 0 && WheelPhysics.Tyre(inf, p, x, y, z)) continue; // (a tyre on its wheel: the wheel stands on the deck)
            V3 q = VesselPhysics.Inward(a, nc.Shell[i], .006); // 5 mm into its own cell: two faces flush against each other don't touch
            V3 w = W(a, q); V3 l = L(b, w); if (!b.SolidLocal(l)) continue;
            var open = new List<V3>(3); for (int k = 0; k < 6; k++) if (a.Get(a.Wrap(x + DX[k]), y + DY[k], z + DZ[k]) == 0) open.Add(a.DirToWorld(a.CellDir(x, y, z, new V3(DX[k], DY[k], DZ[k]))));
            long to0 = System.Diagnostics.Stopwatch.GetTimestamp(); var (n, depth) = Out(b, l, open); ProfOut += System.Diagnostics.Stopwatch.GetTimestamp() - to0;
            b.CellAtLocal(l, out int ox, out int oy, out int oz);
            hits.Add(new Hit { W = w, N = n, P = ba, Q = bb, Depth = depth, Owner = a, Other = b, OwnCell = (x, y, z), OtherCell = (ox, oy, oz) });
        }
    }

    /// <summary>The way a corner goes out of b's blocks from b's local point l (world direction) and how far: along b's six directions, the
    /// nearest free space among the ways back out of its own open faces (open: their outward directions, world; a corner on a cube's front
    /// face is pushed back, not out sideways at an edge, nor on through a thin plate's far side), else the nearest of all.</summary>
    /// <summary>How far a's farthest kept corner may have moved in b's frame since the pair's full pass (rotation and shift between).</summary>
    static double Moved(NearSet nc, double[,] Rm, V3 T)
    {
        if (NoCache) return double.PositiveInfinity; // (benches: a full pass every step, to compare)
        double f = 0; var dc = new double[3]; double[] c = { nc.C.X, nc.C.Y, nc.C.Z };
        for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) { double d = Rm[i, j] - nc.Rm[i, j]; f += d * d; dc[i] += d * c[j]; }
        // a corner p moves (dR) p + dT = (dR)(p - C) + (dR C + dT)
        return Math.Sqrt(f) * nc.Far + (new V3(dc[0], dc[1], dc[2]) + T - nc.T).Len;
    }
    /// <summary>Forgets the pairs of vessels gone (VesselPhysics: each tick).</summary>
    internal static void PruneNear() { if (nearCache.Count == 0) return; foreach (var k in nearCache.Keys.Where(k => !Vessels.All.Contains(k.Item1) || !Vessels.All.Contains(k.Item2)).ToList()) nearCache.Remove(k); }
    static (V3 n, double depth) Out(Vessel b, V3 l, List<V3> open)
    {
        V3 best = default; double bd = double.MaxValue; V3 any = default; double ad = double.MaxValue;
        foreach (var d in Dirs)
        {
            V3 dw = b.DirToWorld(d); double s = 1.5;
            for (double t = .002; t <= 1.5; t += t < .05 ? .002 : t < .3 ? .01 : .05) if (!b.SolidLocal(l + d * t)) { s = t; break; }
            if (s < ad) { ad = s; any = dw; }
            bool back = false; foreach (var o in open) if (M.Dot(dw, o) < -.5) back = true;
            if (back && s < bd) { bd = s; best = dw; }
        }
        return bd < double.MaxValue ? (best, bd) : (any, ad);
    }
    static readonly V3[] Dirs = { new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1) };
    /// <summary>A vessel that doesn't give because it sleeps wakes when hit faster than this (m/s): a landed vessel bumped hard moves.</summary>
    public const double WakeFrom = 1;
    /// <summary>The vessel each vessel last rested on (its blocks on the other's, the other asleep): when that one moves, it wakes
    /// (VesselPhysics: a car parked on a ship's deck, both asleep, stayed where it was in the world when the ship sailed off under it).</summary>
    public static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Vessel, Vessel> RestsOn = new();
}
