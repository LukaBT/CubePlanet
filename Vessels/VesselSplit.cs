namespace CubePlanet;

/// <summary>
/// Blocks leaving a vessel (VESSELS.md section 5): a decoupler fired, blocks broken in a crash. The rest is flood filled; every part that is no
/// longer connected becomes its own vessel with the same frame, moving as it moved at that point: v + w x (its centre of mass - the old one),
/// the same w (momentum and angular momentum are conserved). A fired decoupler stays with its south side and pushes both parts apart with
/// its impulse, equal and opposite. Staging (Space) is worked out from the vessel's shape: see <see cref="Stage"/>.
/// </summary>
public static class VesselSplit
{
    /// <summary>Removes the cells (broken in a crash: their contents are lost) and splits off what is no longer attached.</summary>
    public static void Break(Vessel v, IEnumerable<(int x, int y, int z)> cells)
    {
        foreach (var (x, y, z) in cells)
        {
            if (Pilot.Seated && Pilot.V == v && (x, y, z) == (Pilot.PX, Pilot.PY, Pilot.PZ)) Pilot.Leave();
            v.Engines.Remove(Vessel.CellKey(x, y, z)); v.Set(x, y, z, 0);
        }
        if (v.Count == 0) { Vessels.Remove(v); return; }
        SplitAround(v, cells.ToList());
    }

    /// <summary>
    /// After cells were taken out: what next to them came off. From each of their neighbours a flood fill: the first stops as soon as it has
    /// reached all the others (they still hold together: the usual case, a few cells); one that runs out of cells is a piece that came loose and
    /// goes off as its own vessel; one that reaches <see cref="Big"/> cells is the vessel's main body (a fill reaching a cell of it joins it).
    /// Only the pieces around the cut leave: a big station's other loose bits (a pitched roof's stairs, touching only at their edges) stay as
    /// they were. (The whole <see cref="Split"/> after one floor plate was cut loose in a ring station turned 443 roof stairs, ladders and
    /// lights into vessels, each then counted as big as the whole ring: the game froze.) Returns the vessels (v first).
    /// </summary>
    public static List<Vessel> SplitAround(Vessel v, List<(int x, int y, int z)> removed)
    {
        if (removed.Any(c => v.InRing(c.x))) v.TrimHull(); // a hull's skin broken off at its top: its curved band ends lower
        var seeds = new List<(int x, int y, int z)>(); var want = new HashSet<long>(); var nb = new List<(int x, int y, int z)>();
        foreach (var (x, y, z) in removed)
        {
            v.AroundHold(x, y, z, nb); // its neighbours, across the seam between straight cells and a ring's band too
            foreach (var (nx, ny, nz) in nb)
                if (v.Get(nx, ny, nz) != 0 && want.Add(Vessel.CellKey(nx, ny, nz))) seeds.Add((nx, ny, nz));
        }
        if (seeds.Count <= 1) return new List<Vessel> { v };
        if (v.Ring is { Hull: true })
        {   // a hull's welds hold one way (a deck's edge to the skin, not back: AroundHold): one fill from the first, as it always was
            var seen = new HashSet<long> { Vessel.CellKey(seeds[0].x, seeds[0].y, seeds[0].z) }; var hq = new Queue<(int x, int y, int z)>(); hq.Enqueue(seeds[0]);
            want.Remove(Vessel.CellKey(seeds[0].x, seeds[0].y, seeds[0].z));
            while (hq.Count > 0 && want.Count > 0)
            {
                var (x, y, z) = hq.Dequeue(); v.AroundHold(x, y, z, nb);
                foreach (var (nx, ny, nz) in nb) { long nk = Vessel.CellKey(nx, ny, nz); if (v.Get(nx, ny, nz) == 0 || !seen.Add(nk)) continue; want.Remove(nk); hq.Enqueue((nx, ny, nz)); }
            }
            return want.Count == 0 ? new List<Vessel> { v } : Split(v, null);
        }
        // each seed's part (Around holds both ways: a fill that ran out met no other part, and none reaches into it): -1 not reached yet; comps[i]: its cells, and whether it is the big body (stopped at Big, or joined to one that did)
        var of = new Dictionary<long, int>(); var comps = new List<(List<(int x, int y, int z)> cells, bool big)>();
        for (int si = 0; si < seeds.Count; si++)
        {
            var s = seeds[si]; long sk = Vessel.CellKey(s.x, s.y, s.z); if (of.ContainsKey(sk)) continue;
            int ci = comps.Count; var cells = new List<(int x, int y, int z)> { s }; of[sk] = ci; want.Remove(sk);
            var q = new Queue<(int x, int y, int z)>(); q.Enqueue(s); bool big = false;
            while (q.Count > 0)
            {
                if (ci == 0 && want.Count == 0) { return new List<Vessel> { v }; } // the first reached all the others: nothing came off
                var (x, y, z) = q.Dequeue(); v.AroundHold(x, y, z, nb);
                foreach (var (nx, ny, nz) in nb)
                {
                    if (v.Get(nx, ny, nz) == 0) continue;
                    long nk = Vessel.CellKey(nx, ny, nz);
                    if (of.TryGetValue(nk, out int oc)) { if (oc != ci) { big = true; q.Clear(); break; } continue; } // into a part filled before (one that ran out never meets another: it is the big body)
                    of[nk] = ci; want.Remove(nk); cells.Add((nx, ny, nz)); q.Enqueue((nx, ny, nz));
                    if (cells.Count >= Big) { big = true; q.Clear(); break; }
                }
            }
            if (ci == 0 && want.Count == 0 && !big) return new List<Vessel> { v };
            comps.Add((cells, big));
        }
        if (v.Rock != null && comps.All(c => c.big)) return new List<Vessel> { v }; // (a loose moon is one body: what is that big belongs to it)
        var loose = comps.Where(c => !c.big).Select(c => c.cells).ToList();
        int bigs = comps.Count(c => c.big);
        if (bigs == 0 && v.Rock == null) return loose.Count <= 1 ? new List<Vessel> { v } : Split(v, null); // a small vessel: all of it was filled, the usual whole split
        if (bigs > 1 && v.Rock == null)
        {   // more than one fill grew big: they may meet far off (round a ring) or not; the first's whole body says (rare: one fill of the vessel)
            var body = new HashSet<long>(); var q = new Queue<(int x, int y, int z)>();
            var b0 = comps.First(c => c.big).cells[0]; body.Add(Vessel.CellKey(b0.x, b0.y, b0.z)); q.Enqueue(b0);
            while (q.Count > 0) { var (x, y, z) = q.Dequeue(); v.AroundHold(x, y, z, nb); foreach (var (nx, ny, nz) in nb) if (v.Get(nx, ny, nz) != 0 && body.Add(Vessel.CellKey(nx, ny, nz))) q.Enqueue((nx, ny, nz)); }
            foreach (var c in comps.Where(c => c.big))
            {
                var c0 = c.cells[0]; if (body.Contains(Vessel.CellKey(c0.x, c0.y, c0.z))) continue;
                var part = new List<(int x, int y, int z)>(); var seen = new HashSet<long> { Vessel.CellKey(c0.x, c0.y, c0.z) }; q.Enqueue(c0);
                while (q.Count > 0) { var cur = q.Dequeue(); part.Add(cur); v.AroundHold(cur.x, cur.y, cur.z, nb); foreach (var (nx, ny, nz) in nb) if (v.Get(nx, ny, nz) != 0 && seen.Add(Vessel.CellKey(nx, ny, nz))) q.Enqueue((nx, ny, nz)); }
                loose.Add(part);
            }
        }
        return loose.Count == 0 ? new List<Vessel> { v } : SplitOff(v, loose);
    }
    /// <summary>Cells a flood fill from next to a cut goes through before it takes its part for the vessel's main body.</summary>
    public const int Big = 50000;

    /// <summary>The pieces (lists of v's cells) leave v, each its own vessel with v's frame, moving as v moved there (as <see cref="Split"/>).</summary>
    /// <summary>On a loose moon: what stands on decouplers is let go of, each a vessel of its own, with the pilot if their seat is on it (that is how a ship built there leaves).
    /// Space in its seat, or the flight computer's stage button.</summary>
    static string LetGo(Vessel v)
    {
        var inf = VesselPhysics.Get(v); if (inf.Decouplers.Count == 0) return "Built on the moon itself: put a decoupler under the ship, its arrow to the ship, then press Space"; var seen = new HashSet<long>(); var pieces = new List<List<(int x, int y, int z)>>(); var nb = new List<(int x, int y, int z)>();
        foreach (var d in inf.Decouplers)
        {
            var s = v.Next(d.X, d.Y, d.Z, Vessel.FaceOf(d.North)); if (v.Get(s.x, s.y, s.z) == 0 || !seen.Add(Vessel.CellKey(s.x, s.y, s.z))) continue; var cells = new List<(int x, int y, int z)> { s }; var q = new Queue<(int x, int y, int z)>(); q.Enqueue(s); bool ground = false;
            while (q.Count > 0 && !ground) { var (x, y, z) = q.Dequeue(); v.Around(x, y, z, nb); foreach (var (a, b, c) in nb) { if (v.Get(a, b, c) == 0 || VesselPhysics.Cut(v, x, y, z, a, b, c) || !seen.Add(Vessel.CellKey(a, b, c))) continue; cells.Add((a, b, c)); q.Enqueue((a, b, c)); if (cells.Count > Big) { ground = true; break; } } } if (!ground) pieces.Add(cells);
        }
        if (pieces.Count == 0) return "It stands fast on the moon: only a decoupler may join them"; var parts = SplitOff(v, pieces); foreach (var p in parts.Where(p => p != v)) { p.Name = VesselPhysics.Get(p).Pod != null ? "Ship from " + v.Name : v.Name + " part"; p.Sas = true; p.Throttle = 0; } return $"Let go of the moon: {pieces.Count} part(s)";
    }
    static List<Vessel> SplitOff(Vessel v, List<List<(int x, int y, int z)>> pieces)
    {
        V3 com0 = v.ToWorld(v.CoM), vel0 = v.Vel, w0 = v.AngVel;
        var result = new List<Vessel> { v }; long seatKey = Vessel.CellKey(Pilot.PX, Pilot.PY, Pilot.PZ); bool seated = Pilot.Seated && Pilot.V == v;
        foreach (var piece in pieces)
        {
            var nv = new Vessel { Pos = v.Pos, Ex = v.Ex, Ey = v.Ey, Ez = v.Ez, Throttle = v.Throttle, Sas = false, Asleep = false, Home = false, Name = v.Name + " part", Ring = piece.Any(c => v.InRing(c.x)) ? v.Ring : null };
            bool seat = false;
            foreach (var (x, y, z) in piece)
            {
                long k = Vessel.CellKey(x, y, z); int id = v.Get(x, y, z); if (id == 0) continue;
                nv.Set(x, y, z, id, v.StateAt(x, y, z), v.Entity(x, y, z));
                if (v.Engines.Remove(k)) nv.Engines.Add(k);
                v.Set(x, y, z, 0); if (seated && k == seatKey) seat = true;
            }
            EngineGroups.Part(v, nv, k => { var (x, y, z) = Vessel.Unkey(k); return nv.Get(x, y, z) != 0; });
            Vessels.Add(nv); result.Add(nv);
            if (seat) { double kg = v.RiderMass; v.SetRider(0, 0, 0, 0); Pilot.V = nv; nv.SetRider(kg, Pilot.PX, Pilot.PY, Pilot.PZ); (nv.Burns, v.Burns) = (v.Burns, null); } // (the pilot goes with their seat)
        }
        if (v.RingCount == 0) v.Ring = null;
        if (v.Count < Big * 4) v.RecomputeBounds(); // (a big station's bounds stay as they were: a piece off it shrinks them hardly at all)
        v.Home = false; VesselEditing.Reconnect(v);
        foreach (var p in result) p.TrimHull(); VesselDocking.Parted(result); // (a docking's two sides gone apart: its seam goes)
        foreach (var p in result) { p.Vel = vel0 + M.Cross(w0, p.ToWorld(p.CoM) - com0); p.AngVel = w0; p.Asleep = false; p.SleepT = 0; }
        return result;
    }

    /// <summary>What a vessel falls apart into when these decouplers let go (none: what does not hold together any more), and which part each cell is in.</summary>
    internal static (List<List<(int x, int y, int z, int id, int st)>> parts, Dictionary<long, int> part) Apart(Vessel v, List<VesselPhysics.DecouplerCell> fired, bool hullCuts = true)
    {
        var cutSet = new HashSet<(long, long)>();
        if (fired != null)
            foreach (var d in fired)
            {
                var (bx, by, bz) = v.Next(d.X, d.Y, d.Z, Vessel.FaceOf(d.North)); // the cell on its north face (a ring's: across the seam too)
                long a = Vessel.CellKey(d.X, d.Y, d.Z), b = Vessel.CellKey(bx, by, bz);
                cutSet.Add((a, b)); cutSet.Add((b, a));
            }
        var planes = fired == null || !hullCuts ? new List<double>() : VesselPhysics.HullCuts(v, fired); // (a decoupler on a hull's axis cuts the whole hull)
        // connected parts
        var part = new Dictionary<long, int>(); var parts = new List<List<(int x, int y, int z, int id, int st)>>(); var nb = new List<(int x, int y, int z)>();
        foreach (var c in v.Cells())
        {
            long k0 = Vessel.CellKey(c.x, c.y, c.z); if (part.ContainsKey(k0)) continue;
            int pi = parts.Count; var list = new List<(int, int, int, int, int)>(); parts.Add(list); part[k0] = pi;
            var q = new Queue<(int x, int y, int z)>(); q.Enqueue((c.x, c.y, c.z));
            while (q.Count > 0)
            {
                var (x, y, z) = q.Dequeue(); list.Add((x, y, z, v.Get(x, y, z), v.StateAt(x, y, z))); long k = Vessel.CellKey(x, y, z);
                v.AroundHold(x, y, z, nb); // around a ring: back to its start; across the seam between straight cells and the band
                foreach (var (nx, ny, nz) in nb)
                {
                    long nk = Vessel.CellKey(nx, ny, nz);
                    if (v.Get(nx, ny, nz) == 0 || part.ContainsKey(nk) || cutSet.Contains((k, nk)) || planes.Count > 0 && VesselPhysics.Crosses(v, planes, x, y, z, nx, ny, nz)) continue;
                    part[nk] = pi; q.Enqueue((nx, ny, nz));
                }
            }
        }
        return (parts, part);
    }
    /// <summary>What a cell's part is once every decoupler has let go: its cells.</summary>
    internal static HashSet<long> PartOf(Vessel v, (int x, int y, int z) at)
    {
        var (_, part) = Apart(v, VesselPhysics.Get(v).Decouplers); return part.TryGetValue(Vessel.CellKey(at.x, at.y, at.z), out int mine) ? part.Where(q => q.Value == mine).Select(q => q.Key).ToHashSet() : new();
    }
    /// <summary>The decouplers between these cells and the rest.</summary>
    internal static List<VesselPhysics.DecouplerCell> Round(Vessel v, HashSet<long> cells)
    {
        bool In(int x, int y, int z) => cells.Contains(Vessel.CellKey(x, y, z)); return VesselPhysics.Get(v).Decouplers.Where(d => { var (x, y, z) = v.Next(d.X, d.Y, d.Z, Vessel.FaceOf(d.North)); return In(d.X, d.Y, d.Z) != In(x, y, z); }).ToList();
    }
    /// <summary>Lets everything go but these cells (<see cref="PartOf"/>); how many vessels there are then; kept: the one they are.</summary>
    internal static int LetAllGo(Vessel v, HashSet<long> cells, out Vessel kept)
    {
        var parts = Split(v, Round(v, cells)); long k = cells.First(); kept = parts.First(p => { var (x, y, z) = Vessel.Unkey(k); return p.Get(x, y, z) != 0; }); return parts.Count;
    }
    /// <summary>The decouplers that let the next stage go: those between the lowest stage and the part the ship is flown from. Not simply the lowest ones: a lander packed in the stage below has
    /// some of its own, lower down, and firing those left it loose in there. Where nothing hangs under the pod's own part (or there is no pod) the lowest decouplers, as ever.</summary>
    static List<VesselPhysics.DecouplerCell> NextStage(Vessel v, VesselPhysics.Info inf)
    {
        int low = inf.Decouplers.Min(d => d.Y); var lowest = inf.Decouplers.Where(d => d.Y == low).ToList(); var at = Pilot.Seated && Pilot.V == v ? (Pilot.PX, Pilot.PY, Pilot.PZ) : inf.Pod;
        if (lowest.Count == inf.Decouplers.Count || at is not { } p) return lowest;
        var (parts, part) = Apart(v, inf.Decouplers); if (!part.TryGetValue(Vessel.CellKey(p.Item1, p.Item2, p.Item3), out int mine)) return lowest;
        // which decouplers are between which two parts: those whose two sides they are, or whose cut through the hull runs between them
        var between = new Dictionary<(int, int), HashSet<VesselPhysics.DecouplerCell>>(); void Link(int a, int b, VesselPhysics.DecouplerCell d) { if (a == b) return; var k = (Math.Min(a, b), Math.Max(a, b)); if (!between.TryGetValue(k, out var s)) between[k] = s = new(); s.Add(d); }
        var nb = new List<(int x, int y, int z)>(); var hull = v.Ring is { Hull: true } ? v.Cells().Where(c => v.InRing(c.x)).ToList() : new();
        foreach (var d in inf.Decouplers)
        {
            var (x, y, z) = v.Next(d.X, d.Y, d.Z, Vessel.FaceOf(d.North)); int a = part[Vessel.CellKey(d.X, d.Y, d.Z)]; if (part.TryGetValue(Vessel.CellKey(x, y, z), out int b)) Link(a, b, d);
            double cut = VesselPhysics.HullCut(v, d.X, d.Y, d.Z, d.North); if (double.IsNaN(cut)) continue; var one = new List<double> { cut };
            foreach (var c in hull) { if (Math.Abs(v.Ring.Z0 + c.z + .5 - cut) > 1) continue; v.AroundHold(c.x, c.y, c.z, nb); foreach (var (nx, ny, nz) in nb) if (part.TryGetValue(Vessel.CellKey(nx, ny, nz), out int o) && VesselPhysics.Crosses(v, one, c.x, c.y, c.z, nx, ny, nz)) Link(part[Vessel.CellKey(c.x, c.y, c.z)], o, d); }
        }
        var next = new Dictionary<int, int> { [mine] = mine }; var q = new Queue<int>(); q.Enqueue(mine); // (each part: the next one on the way to the pod's)
        while (q.Count > 0) { int s = q.Dequeue(); foreach (var (a, b) in between.Keys) { int o = a == s ? b : b == s ? a : -1; if (o >= 0 && next.TryAdd(o, s)) q.Enqueue(o); } }
        double Foot(int i) => parts[i].Min(c => v.InRing(c.x) ? v.Ring.Z0 + c.z : c.y);
        int foot = -1; double at0 = Foot(mine); foreach (int s in next.Keys) if (s != mine && Foot(s) is double y && y < at0) { at0 = y; foot = s; } if (foot < 0) return lowest;
        return between[(Math.Min(foot, next[foot]), Math.Max(foot, next[foot]))].ToList();
    }

    /// <summary>Splits v into its connected parts, the decouplers in fired cut on their north side. Returns the vessels (v first).
    /// <paramref name="hullCuts"/>: a decoupler on a hull's axis cuts the whole hull across (staging); undocking passes false (it cuts only
    /// what docked: with a ship docked into a station on its hull's axis, the plane cut the station's own body in two).</summary>
    public static List<Vessel> Split(Vessel v, List<VesselPhysics.DecouplerCell> fired, bool hullCuts = true, Func<List<(int x, int y, int z, int id, int st)>, bool> bearingPart = null, long? stays = null)
    {
        var (parts, part) = Apart(v, fired, hullCuts);
        var result = new List<Vessel> { v };
        V3 com0 = v.ToWorld(v.CoM), vel0 = v.Vel, w0 = v.AngVel;
        if (parts.Count > 1)
        {
            // a ring station's spine: the part at the bearing keeps the vessel (the joint is the spine's); else the part with the pilot's seat
            // (else the biggest)
            int keep = 0, seatPart = -1; long seatKey = Vessel.CellKey(Pilot.PX, Pilot.PY, Pilot.PZ);
            if (Pilot.Seated && Pilot.V == v && part.TryGetValue(seatKey, out int pp)) seatPart = pp;
            if (Bearings.Of(v) is { } br && br.Spine == v) { keep = AtJoint(v, br, parts); if (bearingPart != null) for (int i = 0; i < parts.Count; i++) if (bearingPart(parts[i])) { keep = i; break; } } // (undocking: the side that had the bearing)
            else if (seatPart >= 0) keep = seatPart;
            else if (stays is { } sk && part.TryGetValue(sk, out int kp)) keep = kp;
            else if (fired is { Count: > 0 } && VesselPhysics.Get(v).Pod is { } cp && part.TryGetValue(Vessel.CellKey(cp.x, cp.y, cp.z), out int ccp)) keep = ccp; // (a stage let go with nobody aboard: the part with the controls is still the ship. The biggest was: a Starship a little lighter than its booster was left dark, and the empty booster was the ship)
            else for (int i = 1; i < parts.Count; i++) if (parts[i].Count > parts[keep].Count) keep = i;
            if (v.Name.EndsWith(" part") && parts[keep].Select(c => DEFS[c.id]).FirstOrDefault(d => d.Cabin != null) is { } own) v.Name = own.Name; // (a cabin that comes off what was a part itself: its own name again)
            for (int i = 0; i < parts.Count; i++)
            {
                if (i == keep) continue;
                var nv = new Vessel { Pos = v.Pos, Ex = v.Ex, Ey = v.Ey, Ez = v.Ez, Throttle = v.Throttle, Sas = false, Asleep = false, Home = false, Name = parts[i].Select(c => DEFS[c.id]).FirstOrDefault(d => d.Cabin != null)?.Name ?? v.Name + " part", Ring = parts[i].Any(c => v.InRing(c.x)) ? v.Ring : null }; // a part with no ring cells is no ring
                foreach (var (x, y, z, id, st) in parts[i])
                {
                    long k = Vessel.CellKey(x, y, z);
                    nv.Set(x, y, z, id, st, v.Entity(x, y, z));
                    if (v.Engines.Remove(k)) nv.Engines.Add(k);
                    v.Set(x, y, z, 0);
                }
                EngineGroups.Part(v, nv, k => { var (x, y, z) = Vessel.Unkey(k); return nv.Get(x, y, z) != 0; });
                Vessels.Add(nv); result.Add(nv); Reentry.Part(v, nv);
                if (i == seatPart) { double kg = v.RiderMass; v.SetRider(0, 0, 0, 0); Pilot.V = nv; nv.SetRider(kg, Pilot.PX, Pilot.PY, Pilot.PZ); (nv.Burns, v.Burns) = (v.Burns, null); } // (the pilot goes with their seat)
            }
            if (v.RingCount == 0) v.Ring = null; // the ring went with another part
            v.RecomputeBounds(); v.Home = false; VesselEditing.Reconnect(v); // its cables let go of the parts that left
        }
        foreach (var p in result) p.TrimHull(); VesselDocking.Parted(result); // (a docking's two sides gone apart: its seam goes) // (a part with the hull's top and none of its skin: no band; the rest's ends lower)
        foreach (var p in result) { p.Vel = vel0 + M.Cross(w0, p.ToWorld(p.CoM) - com0); p.AngVel = w0; p.Asleep = false; p.SleepT = 0; }
        // the decouplers' push, equal and opposite on the two sides
        Vessel Holder(int x, int y, int z) => result.FirstOrDefault(p => p.Get(x, y, z) != 0);
        if (fired != null)
        {
            var share = Shares(v, fired, Holder);
            foreach (var d in fired)
            {
                var (bx, by, bz) = v.Next(d.X, d.Y, d.Z, Vessel.FaceOf(d.North));
                var a = Holder(d.X, d.Y, d.Z); var b = Holder(bx, by, bz);
                if (a == null || b == null || a == b) continue;
                // at the face between them, so the pair's angular momentum is kept too
                V3 n = v.DirToWorld(v.CellDir(d.X, d.Y, d.Z, d.North)), at = v.ToWorld(new V3(d.X + .5, d.Y + .5, d.Z + .5) + d.North * .5); // in the cell's own axes (ring cell coordinates map onto the ring)
                foreach (var (q, sgn) in new[] { (a, -1.0), (b, 1.0) })
                {
                    V3 j = n * (sgn * d.Impulse * share.GetValueOrDefault(d, 1)); q.Vel += j * (1 / q.Mass);
                    q.AngVel += VesselPhysics.Mul(VesselPhysics.Inv(VesselPhysics.WorldInertia(q)), M.Cross(at - q.ToWorld(q.CoM), j));
                }
            }
        }
        return result;
    }
    /// <summary>How hard each piston pushes (0..1): those over the middle of the mass of what goes and those under it turn it the opposite ways, and the side that would turn it more holds back. A booster
    /// held at its top and its foot goes straight out, though its engines are at the foot. (All on one side of the middle: nothing to balance, it turns.)</summary>
    static Dictionary<VesselPhysics.DecouplerCell, double> Shares(Vessel v, List<VesselPhysics.DecouplerCell> fired, Func<int, int, int, Vessel> holder)
    {
        var res = new Dictionary<VesselPhysics.DecouplerCell, double>(); var by = new Dictionary<Vessel, List<(VesselPhysics.DecouplerCell d, double turn)>>();
        foreach (var d in fired)
        {
            if (!d.Even) continue; var (x, y, z) = v.Next(d.X, d.Y, d.Z, Vessel.FaceOf(d.North)); var a = holder(d.X, d.Y, d.Z); var b = holder(x, y, z); if (a == null || b == null || a == b) continue;
            var go = a.Mass < b.Mass ? a : b; if (!by.TryGetValue(go, out var l)) by[go] = l = new(); l.Add((d, (d.Y + .5 - go.CoM.Y) * d.Impulse));
        }
        foreach (var l in by.Values)
        {
            double over = l.Sum(q => Math.Max(0, q.turn)), under = -l.Sum(q => Math.Min(0, q.turn)); if (over <= 0 || under <= 0) continue;
            foreach (var (d, turn) in l) res[d] = turn > 0 ? Math.Min(1, under / over) : Math.Min(1, over / under);
        }
        return res;
    }

    /// <summary>Which of a bearing's spine's parts is at the joint: the one with a cell nearest the seal plane's middle on the spine's side.</summary>
    static int AtJoint(Vessel v, Bearing br, List<List<(int x, int y, int z, int id, int st)>> parts)
    {
        int best = 0; double bd = double.MaxValue;
        for (int i = 0; i < parts.Count; i++)
            foreach (var c in parts[i])
            {
                var (along, rho) = br.Where(v, new V3(c.x + .5, c.y + .5, c.z + .5)); double d = Math.Abs(along) + rho + (along < -.6 ? 100 : 0);
                if (d < bd) { bd = d; best = i; }
            }
        return best;
    }

    /// <summary>
    /// Space: the next stage. If the lowest segment (the part below the lowest decouplers) that has engines has some not burning, they are
    /// ignited (throttle to full if it was off); otherwise the lowest decouplers fire, and the engines of the new lowest segment ignite.
    /// Returns what happened (for the HUD).
    /// </summary>
    public static string Stage(Vessel v)
    {
        if (v.Rock != null) return LetGo(v);
        var inf = VesselPhysics.Get(v);
        // some of the bottom stage's engines burning already (a group of them): in flight that is the stage used, and it goes; standing still
        // the rest are lit
        bool flying = !v.Asleep && v.Throttle > 0 && inf.Decouplers.Count > 0 && BottomLit(v, inf);
        string ignite = flying ? null : Ignite(v, inf); if (ignite != null) return ignite;
        if (inf.Decouplers.Count == 0)
        {   // nothing to let go: one with engines (a plane) just goes
            if (v.Throttle < .05 && inf.Main.Any(e => v.Engines.Contains(e.Key))) { v.Throttle = 1; v.Asleep = false; return $"Full throttle ({Keybinds.Name("cut")}: off)"; } return "No more stages";
        }
        if (SideBoosters.Of(v) is { } sides)
        {   // the boosters at its sides first; the stage they hung on burns on (or is lit now)
            string gone = SideBoosters.Drop(v, SideBoosters.Next(v, sides), out var rest); string lights = SideBoosters.Of(rest) != null || BottomLit(rest, VesselPhysics.Get(rest)) ? null : Ignite(rest, VesselPhysics.Get(rest));
            return "Stage: " + gone + (lights != null ? "; " + lights : "");
        }
        var parts = Fire(v, NextStage(v, inf)); v = parts[0];
        string next = Ignite(v, VesselPhysics.Get(v));
        return $"Stage: {parts.Count - 1} part(s) let go" + (next != null ? "; " + next : "");
    }
    /// <summary>Fires these decouplers; with nothing but a hand at the controls what comes off is flown by its own pod from then on (<see cref="VesselDocking.Upright"/>): a command ship that docked with the lander in its rocket's
    /// last stage had that stage's grid, its own engines the wrong way round in it. The vessels, the one it was first.</summary>
    public static List<Vessel> Fire(Vessel v, List<VesselPhysics.DecouplerCell> cells, long? stays = null)
    {
        bool auto = new[] { LaunchAutopilot.V, OrbitAutopilot.V, MoonPilot.V, DockAutopilot.V, AirlessPilot.V, CapsuleReturn.V, LandingAutopilot.V }.Contains(v); if (cells.Count > 0) { V3 mid = new(); foreach (var c in cells) mid += v.Point(c.X + .5, c.Y + .5, c.Z + .5); Sounds.Play("decouple", v.ToWorld(mid / cells.Count), 138, v, 108); } var parts = Split(v, cells, stays: stays);
        if (parts.Count > 1 && !auto) for (int i = 0; i < parts.Count; i++) parts[i] = VesselDocking.Upright(parts[i]); return parts;
    }
    /// <summary>Lights the bottom stage's engines and never lets a stage go (liftoff). With them lit already and the throttle shut (P or Space,
    /// then X, on the pad) Stage dropped the full booster there and lit the ship on top of it, too weak to lift itself.</summary>
    public static string Light(Vessel v)
    {
        if (v.Rock != null) return "This is the moon itself";
        var inf = VesselPhysics.Get(v); string s = Ignite(v, inf) ?? "engines lit already"; v.Asleep = false;
        foreach (var e in inf.Engines) if (v.Engines.Contains(e.Key)) e.Out = false; // (found dry or not as they burn)
        return s;
    }
    /// <summary>Fires the lowest decouplers and nothing else: the bottom stage goes, the next one is not lit (the flight computer's button).</summary>
    public static string Drop(Vessel v)
    {
        if (v.Rock != null) return LetGo(v);
        var inf = VesselPhysics.Get(v); if (inf.Decouplers.Count == 0) return "No decouplers";
        if (SideBoosters.Of(v) is { } sides) return SideBoosters.Drop(v, SideBoosters.Next(v, sides), out _);
        return $"{Fire(v, NextStage(v, inf)).Count - 1} part(s) let go";
    }
    static bool BottomLit(Vessel v, VesselPhysics.Info inf)
    {
        var main = inf.Main; if (main.Count == 0) return false;
        return SideBoosters.First(v).Any(e => v.Engines.Contains(e.Key));
    }
    static string Ignite(Vessel v, VesselPhysics.Info inf)
    {
        var lit = SideBoosters.First(v).Where(e => !v.Engines.Contains(e.Key)).ToList(); if (lit.Count == 0) return null;
        if (OrbitAutopilot.OnGround(v)) v.LiftedFrom = Turning.ToGround(v.ToWorld(new V3(v.CoM.X, v.SMinY, v.CoM.Z)));
        foreach (var e in lit) v.Engines.Add(e.Key);
        if (v.Throttle <= 0) v.Throttle = 1;
        v.Asleep = false;
        return $"Stage: {lit.Count} engine(s) ignited";
    }
}
