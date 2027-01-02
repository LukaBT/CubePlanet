namespace CubePlanet;

/// <summary>
/// Fast collisions (VESSELS.md section 62): vessels meeting each other, or the ground, at over <see cref="From"/> m/s. VesselContacts tests
/// corners where a step ends: at 3 km/s a step is 60 m, and ships on crossing orbits went through each other. Here all of the way a vessel
/// goes in the tick is looked along, and worked out along lines half a metre apart:
/// <list type="bullet">
/// <item>On each line, bits of both (what a block has there of its mass and toughness) meet in the order they come. Two blocks: what the
/// meeting sets free breaks either, or the weaker gives way to the push of all that is behind the other. Broken bits fly on as rubble with the
/// momentum both had, which breaks what it meets next or is stopped by it (and spreads: a thin plate some way before a hull shields it).</item>
/// <item>So how deep one goes into the other follows from their masses: a bolt through a plate, a block a few blocks into a hull, two
/// ships through and through. Momentum goes to the vessel that stops the rubble, or on with it.</item>
/// <item>What is set free goes off as an explosion there (Explosions.Detonate): little of it at a few hundred m/s (it bends and tears), half from
/// 2 km/s up (it melts and boils). Rubble that came through goes on as a few loose blocks, as fast as it was: they hit too.</item>
/// </list>
/// </summary>
public static class FastImpacts
{
    /// <summary>From this speed against each other (m/s) collisions are worked out here; slower ones by the corners (VesselContacts, and the
    /// ground's contacts).</summary>
    public const double From = 100;
    /// <summary>Along a line: how far apart its samples are (m); how far apart the lines are (doubled for two huge ones).</summary>
    const double Ds = .5, Line = .5; const int MostLines = 60000;
    /// <summary>The share of a block's toughness (to a blast) that crushing it takes, as in slower crashes.</summary>
    const double CrushShare = .15;
    /// <summary>Tests: none.</summary>
    public static bool Off;

    public sealed class Report { public string A = "", B = ""; public double Speed, Energy, Kg, Ms, LineMs, Through; public int BrokeA, BrokeB, Fragments; public V3 At; }
    public static Report Last = new(); public static int Count;

    /// <summary>Are these two worked out here now?</summary>
    public static bool Fast(Vessel a, Vessel b) => !Off && (a.Vel - b.Vel).Len2 > From * From;

    /// <summary>Do two spheres moving against each other at u (m/s) touch within dt s (slack: m)?</summary>
    public static bool Meet(V3 o, V3 u, double reach, double dt)
    {
        double t = u.Len2 > 0 ? Math.Clamp(M.Dot(o, u) / u.Len2, 0, dt) : 0; return (o - u * t).Len2 <= reach * reach;
    }

    /// <summary>The fast meetings of this tick (dt s), before the vessels move. True: some vessel changed (the pairs are to be found anew).</summary>
    public static bool Tick(IReadOnlyList<(Vessel a, Vessel b)> pairs, double dt)
    {
        if (Off) return false; bool any = false;
        if (pairs.Count > 0) foreach (var (a, b) in pairs.ToList())
            if (Fast(a, b) && Vessels.All.Contains(a) && Vessels.All.Contains(b)) any |= a.Count <= b.Count ? Collide(a, b, dt) : Collide(b, a, dt);
        if (!VesselPhysics.NoContacts) foreach (var v in Vessels.All.ToList())
            if (!v.Asleep && v.Carrier == null && v.Vel.Len2 > From * From && Vessels.All.Contains(v) && LowPath(v, dt)) any |= Collide(v, null, dt);
        return any;
    }
    /// <summary>Does the ground come into what v sweeps in dt?</summary>
    static bool LowPath(Vessel v, double dt)
    {
        if (dt > 1 && VesselPhysics.Clear(v)) return false; V3 c = v.BoundsCentre, e = c + v.Vel * dt; double rad = v.BoundsRadius + 1, len = (e - c).Len;
        V3 mid = (c + e) * .5; double near = Math.Min(Math.Min(c.Len, e.Len), mid.Len); if (near - rad - len * len / Math.Max(1, 8 * near) > R + HMAX) return false;
        return (Bearings.All.Count == 0 || Bearings.Of(v) == null) && GroundBy(v, mid, rad + len / 2);
    }
    /// <summary>Is there ground, or anything built or dug, in a ball round a vessel? (The highest mountain there is said only that there might be: a big rocket was looked along on 60,000 lines each tick, 35 ms, till it was 2 km up over
    /// flat land.) The land's height at places 32 m apart round it, as they were till it has moved on; between them the ground, trees and the world's buildings may stand this much higher.</summary>
    static bool GroundBy(Vessel v, V3 c, double rad)
    {
        const double Between = 32, Higher = 130; if (World.Rock || rad > 400) return true; V3 u = M.Nrm(c); var h = v.LandBelow; int gen = Columns.WGEN;
        if (h == null || h.Value.gen != gen || h.Value.rad < rad || (h.Value.at - u).Len * c.Len > Between / 2)
        {
            double far = rad + Between, top = -1e9; V3 e = M.Nrm(M.Cross(Math.Abs(u.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0), u)), s = M.Cross(u, e); int n = (int)Math.Ceiling(far / Between);
            for (int i = -n; i <= n; i++) for (int j = -n; j <= n; j++) { V3 d = M.Nrm(c + (e * i + s * j) * Between); PlanetTerrain.Land(d.X, d.Y, d.Z, 0); top = Math.Max(top, TerrainGen.gH); }
            v.LandBelow = h = (u, rad, Math.Max(top, 0), gen);
        }
        if (c.Len - rad <= R + h.Value.top + Higher) return true;
        // (what was built up here: any chunk that was changed)
        for (double x = -rad; x <= rad + 31; x += 32) for (double y = -rad; y <= rad + 31; y += 32) for (double z = -rad; z <= rad + 31; z += 32)
            { V3 q = c + new V3(Math.Min(x, rad), Math.Min(y, rad), Math.Min(z, rad)); int b = BlockAccess.P2b(q.X, q.Y, q.Z); if (b < 0) continue; long k = ck(b, BlockAccess.PF, BlockAccess.PX >> 5, BlockAccess.PY >> 5, BlockAccess.PZ >> 5); if (ecount.ContainsKey(k)) return true; }
        return false;
    }

    /// <summary>A bit of a block (or rubble) on a line: where (m along it), how fast, its mass, what breaking it takes (J), what it got of that; From0: where, as rubble, it last met something; Wide: the open way it has spread over (m); X0, W: where it was at first.</summary>
    struct Bit { public double X, V, M, Need, Got, Crash, From0, Wide; public byte Kind; /* 0 the moving one's, 1 the other's, 2 rubble */ public long Key; public BlockPos P; public V3 W; public double X0; public int Next, Prev; public bool Gone; }
    /// <summary>What a line came to.</summary>
    sealed class Result
    {
        public readonly Dictionary<long, int> A = new(); public readonly Dictionary<long, (int n, BlockPos p)> B = new();
        public double JA, JB, E, EX, ThroughM, ThroughP, ThroughX; public V3 EAt, ThroughAt;
    }

    /// <summary>
    /// s (the one with fewer blocks) and o, or the ground (null), meeting within dt s: the line of their meeting is s's velocity against o's
    /// there. Works out what breaks and the push on both, breaks it, sets off what it sets free. True if anything touched.
    /// </summary>
    static bool Collide(Vessel s, Vessel o, double dt)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); V3 c = s.BoundsCentre, oVel = new(); double rep0;
        if (o != null) { V3 oc = o.ToWorld(o.CoM), d0 = c - oc; oVel = o.Vel + (d0.Len < o.BoundsRadius + s.BoundsRadius + 100 ? M.Cross(o.AngVel, d0) : new V3()); }
        V3 sVel = s.Vel, u = sVel - oVel; double speed = u.Len; if (speed < From) return false; V3 d = u / speed; double way = speed * dt;
        if (o != null && !Meet(o.BoundsCentre - c, u, s.BoundsRadius + o.BoundsRadius + .5, dt)) return false;
        V3 e1 = M.Nrm(Math.Abs(d.Y) < .9 ? M.Cross(d, new V3(0, 1, 0)) : M.Cross(d, new V3(1, 0, 0))), e2 = M.Cross(d, e1);
        // ---- the lines s's blocks lie on, and from where to where along them
        double rad = s.BoundsRadius + 1, gap = Line; while (Math.PI * rad * rad / (gap * gap) > MostLines * 4.0 && gap < 2) gap *= 2;
        int side = (int)Math.Ceiling(2 * rad / gap) + 4, half = side / 2, spread = (int)Math.Ceiling(.87 / gap); var lo = new float[side * side]; var hi = new float[side * side]; Array.Fill(lo, float.MaxValue); Array.Fill(hi, float.MinValue);
        var wheels = o == null && VesselPhysics.Get(s).Wheels.Count > 0 ? VesselPhysics.Get(s).WheelAt : null;
        V3 oc0 = o?.BoundsCentre ?? default; double orad = o?.BoundsRadius + 2 ?? 0;
        foreach (var (x, y, z, _, _) in s.Cells())
        {
            V3 q = s.ToWorld(s.Point(x + .5, y + .5, z + .5)) - c; double a = M.Dot(q, e1) / gap, b = M.Dot(q, e2) / gap, l = M.Dot(q, d); int ia = (int)Math.Round(a) + half, ib = (int)Math.Round(b) + half;
            for (int i = ia - spread; i <= ia + spread; i++) for (int j = ib - spread; j <= ib + spread; j++)
                { if (i < 0 || j < 0 || i >= side || j >= side) continue; int k = i * side + j; lo[k] = Math.Min(lo[k], (float)l - .9f); hi[k] = Math.Max(hi[k], (float)l + .9f); }
        }
        var lines = new List<int>();
        for (int k = 0; k < lo.Length; k++)
        {
            if (hi[k] < lo[k]) continue;
            if (o != null) { V3 q = c + e1 * ((k / side - half) * gap) + e2 * ((k % side - half) * gap) - oc0; if ((q - d * M.Dot(q, d)).Len2 > orad * orad) continue; } // (passes beside it)
            lines.Add(k);
        }
        if (lines.Count == 0) return false;
        double part = gap * gap * Ds; var res = new System.Collections.Concurrent.ConcurrentBag<Result>(); V3 up = M.Nrm(c); double intoTop = -M.Dot(u, up);
        System.Threading.Tasks.Parallel.ForEach(lines, () => (r: new Result(), bits: new List<Bit>()), (k, _, st) =>
        {
            var (r, bits) = st; bits.Clear(); V3 at = c + e1 * ((k / side - half) * gap) + e2 * ((k % side - half) * gap);
            // (half a metre's grid of samples: s's bits where it is now, the other's where s will pass: so before any of s's it can reach)
            int n0 = (int)Math.Floor(lo[k] / Ds), n1 = (int)Math.Ceiling((hi[k] + way) / Ds), ns = (int)Math.Ceiling(hi[k] / Ds); bool own = false, other = false;
            if (o != null)
            {   // (only where the line is in o's sphere)
                V3 q = at - oc0; double m0 = -M.Dot(q, d), h2 = orad * orad - (q + d * m0).Len2; if (h2 <= 0) return st; double hh = Math.Sqrt(h2); if ((m0 - hh) / Ds > n1 || (m0 + hh) / Ds < n0) return st;
            }
            int oid = 0; double lastOwn = double.NaN;
            for (int n = n0; n < ns; n++)
            {
                double x = (n + .5) * Ds; V3 w = at + d * x; s.CellAtLocal(s.ToLocal(w), out int cx, out int cy, out int cz); int id = s.Get(cx, cy, cz); if (id == 0) continue;
                long key = Vessel.CellKey(s.Wrap(cx), cy, cz); if (wheels != null && wheels.ContainsKey(key)) continue; // (a wheel rolls)
                bits.Add(new Bit { X = x, V = speed, M = DEFS[id].Mass * part, Need = Explosions.Toughness(id) * CrushShare * part, Crash = DEFS[id].CrashSpeed, Kind = 0, Key = key, W = w, X0 = x }); own = true; if (double.IsNaN(lastOwn)) lastOwn = x;
            }
            if (!own) return st; int nb0 = (int)Math.Floor(lastOwn / Ds); bool wasOpen = o != null;
            for (int n = nb0; n <= n1; n++)
            {
                double x = (n + .5) * Ds; V3 w = at + d * x; long key; BlockPos bp = default;
                if (o != null) { o.CellAtLocal(o.ToLocal(w), out int cx, out int cy, out int cz); oid = o.Get(cx, cy, cz); if (oid == 0) continue; key = Vessel.CellKey(o.Wrap(cx), cy, cz); }
                else
                {
                    if (!Collision.TerrainSolidAt(w.X, w.Y, w.Z)) { wasOpen = true; continue; }
                    if (!wasOpen) continue; // (it stands or slides on it)
                    // (gone in by its top: as fast as it goes down; skimming over flat ground is no crash)
                    if (!other) { V3 a = w + up * Math.Min(1, intoTop / speed * Ds * 2 + .55); if (!Collision.TerrainSolidAt(a.X, a.Y, a.Z) && intoTop < From * .6) return st; }
                    oid = GetAt(w.X, w.Y, w.Z); if (oid <= 0 || DEFS[oid] == null || !BlockPos.TryAt(w.X, w.Y, w.Z, out bp)) continue; key = bp.Key; if (n - nb0 > 4000) break;
                }
                bits.Add(new Bit { X = x + 1e-6, V = 0, M = DEFS[oid].Mass * part, Need = Explosions.Toughness(oid) * CrushShare * part, Crash = DEFS[oid].CrashSpeed, Kind = 1, Key = key, P = bp, W = w, X0 = x }); other = true;
            }
            if (other) Run(bits, dt, speed, r, d); return st;
        }, st => res.Add(st.r));

        // ---- all lines together
        var brokeS = new Dictionary<long, int>(); var brokeO = new Dictionary<long, (int n, BlockPos p)>(); double JS = 0, JO = 0, E = 0, TM = 0, TP = 0; V3 EAt = new(), TAt = new(); bool touched = false;
        foreach (var r in res)
        {
            foreach (var (k, n) in r.A) brokeS[k] = brokeS.GetValueOrDefault(k) + n;
            foreach (var (k, (n, p)) in r.B) brokeO[k] = (brokeO.GetValueOrDefault(k).n + n, p);
            JS += r.JA; JO += r.JB; E += r.E; EAt += r.EAt; TM += r.ThroughM; TP += r.ThroughP; TAt += r.ThroughAt; touched |= r.E > 0;
        }
        if (!touched) return false;
        // (a block goes when a third of it is broken: some eight samples lie in one)
        rep0 = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; double full = 1 / part; int least = Math.Max(1, (int)(full * .33)); var gs = brokeS.Where(q => q.Value >= least).Select(q => Vessel.Unkey(q.Key)).ToList(); V3 where = EAt / E; string sn = s.Name, on = o?.Name ?? "the ground";
        var rep = new Report { A = sn, B = on, Speed = speed, Energy = E, LineMs = rep0, At = where, BrokeA = gs.Count }; var ids = new List<int>(); var rnd = new Random(Count * 7919 + s.Count);
        foreach (var (x, y, z) in gs) if (ids.Count < 400) ids.Add(s.Get(x, y, z));
        void Hit(Vessel v, double j, List<(int x, int y, int z)> gone, double sign)
        {   // the push on what is left of it (at the meeting), then what broke out of it
            foreach (var g in gone) VesselContacts.Struck(v, g, speed);
            double lost = 0; foreach (var (x, y, z) in gone) lost += DEFS[v.Get(x, y, z)]?.Mass ?? 0; double m = Math.Max(v.Mass - lost, v.Mass * .05); bool held = Bearings.All.Count > 0 && Bearings.Of(v) != null;
            if (!held && j != 0)
            {
                V3 J = d * (sign * Math.Min(Math.Abs(j), m * speed)), r = where - v.ToWorld(v.CoM); if (r.Len > v.BoundsRadius) r = r * (v.BoundsRadius / r.Len);
                V3 dw = VesselPhysics.Mul(VesselPhysics.Inv(VesselPhysics.WorldInertia(v)), M.Cross(r, J)); if (dw.Len > 12) dw = dw * (12 / dw.Len); if (double.IsFinite(dw.X + dw.Y + dw.Z)) v.AngVel += dw; v.Vel += J / m; if (v.Rock != null) v.Vel = v.AngVel = new V3(); /* (a loose moon stays where it is) */
            }
            v.Asleep = false; v.SleepT = v.SteadyT = 0; v.Home = false; v.Rail = null; if (gone.Count > 0) Explosions.Wreck(v, gone, false);
        }
        // (momentum kept: what s loses, less what flies on, the other one gets; each line alone knows nothing of s slowing down as a whole)
        double goneS = gs.Sum(g => DEFS[s.Get(g.x, g.y, g.z)]?.Mass ?? 0), restS = Math.Max(s.Mass - goneS, s.Mass * .05); JS = Math.Min(JS, restS * speed); if (o != null) JO = Math.Max(0, goneS * speed + JS - TP);
        Hit(s, JS, gs, -1);
        if (o != null)
        {
            var go = brokeO.Where(q => q.Value.n >= least).Select(q => Vessel.Unkey(q.Key)).ToList(); rep.BrokeB = go.Count; foreach (var (x, y, z) in go) if (ids.Count < 800) ids.Add(o.Get(x, y, z));
            Hit(o, JO, go, 1);
        }
        else
        {
            foreach (var (k, (n, p)) in brokeO) if (n >= least && p.Loaded) { rep.BrokeB++; Explosions.Dig(p); }
        }
        // ---- what it set free goes off there; the rubble that came through goes on, some of it as loose blocks
        double boil = Math.Clamp((speed - 300) / 1700, 0, 1); rep.Kg = E * .5 * boil * boil / Explosions.Tnt; Count++; rep.Through = TM;
        if (TM > 5 && o != null && ids.Count > 0)
        {
            V3 outAt = TAt / TM, vel = oVel + d * (TP / TM); int n = Math.Clamp((int)(TM / 400), 1, 6); double mass = TM * .6; // (no more of it than there is: the rest is dust)
            for (int i = 0; i < n; i++)
            {
                ids.RemoveAll(q => q == 0 || DEFS[q] == null || DEFS[q].Mass > mass); if (ids.Count == 0) break; int fid = ids[rnd.Next(ids.Count)]; mass -= DEFS[fid].Mass;
                V3 j = e1 * (rnd.NextDouble() * 2 - 1) + e2 * (rnd.NextDouble() * 2 - 1); double share = .03 + .05 * rnd.NextDouble();
                var f = new Vessel { Name = sn + " part", Asleep = false, Sas = false, Home = false, Ex = s.Ex, Ey = s.Ey, Ez = s.Ez }; f.Set(0, 0, 0, fid);
                f.Pos = outAt + j * 2 + d * (1.5 * i) - f.DirToWorld(new V3(.5, .5, .5)); f.Vel = vel + j * ((TP / TM) * share); f.AngVel = j * 6; Vessels.Add(f); rep.Fragments++;
            }
        }
        if (rep.Kg > .05) Explosions.Detonate(where, rep.Kg, "impact"); else Explosions.Sparks(where, E, d);
        rep.Ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; Last = rep;
        if (!sn.EndsWith(" part") && (where - new V3(C.x, C.y, C.z)).Len < 20000 || Pilot.Seated && (Pilot.V == s || Pilot.V == o)) UI.Note($"{sn} hit {on} at {speed:#,0} m/s", 5);
        return true;
    }

    /// <summary>The bits of one line meeting, first things first, for dt s.</summary>
    static void Run(List<Bit> list, double dt, double v, Result r, V3 d)
    {
        // in order along the line, each knowing its neighbours; bits of one vessel never meet each other, so only where kinds or speeds differ
        list.Sort((p, q) => p.X.CompareTo(q.X)); var b = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list); int n = b.Length; for (int i = 0; i < n; i++) { b[i].Prev = i - 1; b[i].Next = i + 1 < n ? i + 1 : -1; }
        int first = 0; var q = new PriorityQueue<(int i, int j, double vi, double vj), double>(); double now = 0;
        void Due(Span<Bit> b, int i)
        {   // when i meets the next one ahead of it (X: where it would have been at t = 0)
            if (i < 0) return; int j = b[i].Next; if (j < 0) return; double rel = b[i].V - b[j].V; if (rel <= 1e-9) return; double t = Math.Max(now, (b[j].X - b[i].X) / rel); if (t <= dt) q.Enqueue((i, j, b[i].V, b[j].V), t);
        }
        void Out(Span<Bit> b, int i) { b[i].Gone = true; int p = b[i].Prev, x = b[i].Next; if (p >= 0) b[p].Next = x; else first = x; if (x >= 0) b[x].Prev = p; }
        void Speed(Span<Bit> b, int i, double nv) { b[i].X += (b[i].V - nv) * now; b[i].V = nv; }
        void Broken(Span<Bit> b, int i) { if (b[i].Kind == 0) r.A[b[i].Key] = r.A.GetValueOrDefault(b[i].Key) + 1; else r.B[b[i].Key] = (r.B.GetValueOrDefault(b[i].Key).n + 1, b[i].P); }
        for (int i = 0; i < n; i++) Due(b, i);
        int guard = n * 12 + 50;
        while (q.TryDequeue(out var ev, out double te) && guard-- > 0)
        {
            var (i, j, vi, vj) = ev; if (b[i].Gone || b[j].Gone || b[i].Next != j || b[i].V != vi || b[j].V != vj) continue; now = te;
            double w = vi - vj, mi = b[i].M, mj = b[j].M, mu = mi * mj / (mi + mj), free = .5 * mu * w * w; V3 at = b[j].W; int prev = b[i].Prev;
            void Freed(double e) { r.E += e; r.EAt += at * e; }
            bool ri = b[i].Kind == 2, rj = b[j].Kind == 2;
            if (ri && rj)
            {   // rubble into rubble: one
                Speed(b, i, (mi * vi + mj * vj) / (mi + mj)); b[i].M += mj; Freed(free); Out(b, j); Due(b, i); Due(b, prev); continue;
            }
            if (ri || rj)
            {   // rubble and a block (spread out over the open way it went, as wide as that is far: less of it meets the same block)
                int c = ri ? i : j, s = ri ? j : i; double here = b[c].X + b[c].V * now, open = Math.Abs(here - b[c].From0) - 1; if (open > 0) b[c].Wide += open; b[c].From0 = here; double thin = 1 / (1 + b[c].Wide * b[c].Wide * .3); double got = free * thin;
                if (b[s].Got + got >= b[s].Need)
                {   // it breaks and goes along
                    double e = got - Math.Max(0, b[s].Need - b[s].Got); Freed(Math.Max(0, e)); /* (what came spread out warms it, and sets nothing off) */ Broken(b, s); double nv = (mi * vi + mj * vj) / (mi + mj); int keep = c, off = s; Speed(b, keep, nv); b[keep].M = mi + mj; Out(b, off); Due(b, keep); Due(b, b[keep].Prev); continue;
                }
                // it stands: rubble before the moving one is pushed along by it; before the other it is stopped, and leaves it its momentum
                b[s].Got += got; Freed(got);
                if (b[s].Kind == 0) { r.JA += mj * w; Speed(b, j, vi); Due(b, j); } else { r.JB += mi * w; Out(b, i); Due(b, prev); }
                continue;
            }
            // two blocks: what it sets free, half to each; neither broken, the weaker gives way to what is behind the other
            b[i].Got += free / 2; b[j].Got += free / 2; bool bi = b[i].Got >= b[i].Need, bj = b[j].Got >= b[j].Need; double ej = 0;
            if (!bi && !bj) { double li = b[i].Need - b[i].Got, lj = b[j].Need - b[j].Got; ej = Math.Min(li, lj); if (li <= lj) bi = true; else bj = true; r.JA += ej / w; r.JB += ej / w; }
            Freed(free + ej);
            if (bi && bj)
            {
                Broken(b, i); Broken(b, j); Speed(b, i, (mi * vi + mj * vj) / (mi + mj)); b[i].M = mi + mj; b[i].Kind = 2; b[i].From0 = b[i].X + b[i].V * now; Out(b, j); Due(b, i); Due(b, prev);
            }
            else if (bi) { Broken(b, i); r.JB += mi * w; Out(b, i); Due(b, prev); } // (the other stands and stops it)
            else { Broken(b, j); r.JA += mj * w; Speed(b, j, vi); b[j].Kind = 2; b[j].From0 = b[j].X + b[j].V * now; Due(b, j); } // (pushed along before it)
        }
        // rubble left over: with a block of the other before it, it ends in that one; with one of the moving one's behind it, in front of that (it is
        // swept up); with neither it has come through
        bool standsAhead = false, comesBehind = false; int last = -1; for (int i = first; i >= 0; i = b[i].Next) last = i;
        for (int i = last; i >= 0; i = b[i].Prev) { if (b[i].Kind == 1) standsAhead = true; else if (b[i].Kind == 2 && standsAhead) b[i].Got = 1; else if (b[i].Kind == 2) b[i].Got = 0; }
        for (int i = first; i >= 0; i = b[i].Next)
        {
            if (b[i].Kind == 0) comesBehind = true; if (b[i].Kind != 2) continue; bool ahead = b[i].Got > 0; double half = ahead && comesBehind ? .5 : 1;
            if (ahead) r.JB += half * b[i].M * b[i].V; if (comesBehind) r.JA += half * b[i].M * (v - b[i].V);
            if (!ahead && !comesBehind) { double x = b[i].X + b[i].V * dt; r.ThroughM += b[i].M; r.ThroughP += b[i].M * b[i].V; r.ThroughAt += (b[i].W + d * (x - b[i].X0)) * b[i].M; }
        }
    }
}
