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
    /// After cells were taken out: the blocks next to them still hold together when a flood fill from one of them reaches all the others,
    /// which next to a hole in a big station takes a few cells, not all of them. Only when it can't (something came loose) the whole
    /// <see cref="Split"/>. Returns the vessels (v first).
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
        var seen = new HashSet<long> { Vessel.CellKey(seeds[0].x, seeds[0].y, seeds[0].z) }; var q = new Queue<(int x, int y, int z)>(); q.Enqueue(seeds[0]);
        want.Remove(Vessel.CellKey(seeds[0].x, seeds[0].y, seeds[0].z));
        while (q.Count > 0 && want.Count > 0)
        {
            var (x, y, z) = q.Dequeue(); v.AroundHold(x, y, z, nb);
            foreach (var (nx, ny, nz) in nb)
            {
                long nk = Vessel.CellKey(nx, ny, nz);
                if (v.Get(nx, ny, nz) == 0 || !seen.Add(nk)) continue;
                want.Remove(nk); q.Enqueue((nx, ny, nz));
            }
        }
        return want.Count == 0 ? new List<Vessel> { v } : Split(v, null);
    }

    /// <summary>Splits v into its connected parts, the decouplers in fired cut on their north side. Returns the vessels (v first).</summary>
    public static List<Vessel> Split(Vessel v, List<VesselPhysics.DecouplerCell> fired)
    {
        var cutSet = new HashSet<(long, long)>();
        if (fired != null)
            foreach (var d in fired)
            {
                var (bx, by, bz) = v.Next(d.X, d.Y, d.Z, Vessel.FaceOf(d.North)); // the cell on its north face (a ring's: across the seam too)
                long a = Vessel.CellKey(d.X, d.Y, d.Z), b = Vessel.CellKey(bx, by, bz);
                cutSet.Add((a, b)); cutSet.Add((b, a));
            }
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
                    if (v.Get(nx, ny, nz) == 0 || part.ContainsKey(nk) || cutSet.Contains((k, nk))) continue;
                    part[nk] = pi; q.Enqueue((nx, ny, nz));
                }
            }
        }
        var result = new List<Vessel> { v };
        V3 com0 = v.ToWorld(v.CoM), vel0 = v.Vel, w0 = v.AngVel;
        if (parts.Count > 1)
        {
            // a ring station's spine: the part at the bearing keeps the vessel (the joint is the spine's); else the part with the pilot's seat
            // (else the biggest)
            int keep = 0, seatPart = -1; long seatKey = Vessel.CellKey(Pilot.PX, Pilot.PY, Pilot.PZ);
            if (Pilot.Seated && Pilot.V == v && part.TryGetValue(seatKey, out int pp)) seatPart = pp;
            if (Bearings.Of(v) is { } br && br.Spine == v) keep = AtJoint(v, br, parts);
            else if (seatPart >= 0) keep = seatPart;
            else for (int i = 1; i < parts.Count; i++) if (parts[i].Count > parts[keep].Count) keep = i;
            for (int i = 0; i < parts.Count; i++)
            {
                if (i == keep) continue;
                var nv = new Vessel { Pos = v.Pos, Ex = v.Ex, Ey = v.Ey, Ez = v.Ez, Throttle = v.Throttle, Sas = false, Asleep = false, Home = false, Name = v.Name + " part", Ring = parts[i].Any(c => v.InRing(c.x)) ? v.Ring : null }; // a part with no ring cells is no ring
                foreach (var (x, y, z, id, st) in parts[i])
                {
                    long k = Vessel.CellKey(x, y, z);
                    nv.Set(x, y, z, id, st, v.Entity(x, y, z));
                    if (v.Engines.Remove(k)) nv.Engines.Add(k);
                    v.Set(x, y, z, 0);
                }
                Vessels.Add(nv); result.Add(nv);
                if (i == seatPart) { double kg = v.RiderMass; v.SetRider(0, 0, 0, 0); Pilot.V = nv; nv.SetRider(kg, Pilot.PX, Pilot.PY, Pilot.PZ); } // (the pilot goes with their seat)
            }
            if (v.RingCount == 0) v.Ring = null; // the ring went with another part
            v.RecomputeBounds(); v.Home = false; VesselEditing.Reconnect(v); // its cables let go of the parts that left
        }
        foreach (var p in result) p.TrimHull(); // (a part with the hull's top and none of its skin: no band; the rest's ends lower)
        foreach (var p in result) { p.Vel = vel0 + M.Cross(w0, p.ToWorld(p.CoM) - com0); p.AngVel = w0; p.Asleep = false; p.SleepT = 0; }
        // the decouplers' push, equal and opposite on the two sides
        if (fired != null)
            foreach (var d in fired)
            {
                Vessel Holder(int x, int y, int z) => result.FirstOrDefault(p => p.Get(x, y, z) != 0);
                var (bx, by, bz) = v.Next(d.X, d.Y, d.Z, Vessel.FaceOf(d.North));
                var a = Holder(d.X, d.Y, d.Z); var b = Holder(bx, by, bz);
                if (a == null || b == null || a == b) continue;
                // at the face between them, so the pair's angular momentum is kept too
                V3 n = v.DirToWorld(v.CellDir(d.X, d.Y, d.Z, d.North)), at = v.ToWorld(new V3(d.X + .5, d.Y + .5, d.Z + .5) + d.North * .5); // in the cell's own axes (ring cell coordinates map onto the ring)
                foreach (var (q, sgn) in new[] { (a, -1.0), (b, 1.0) })
                {
                    V3 j = n * (sgn * d.Impulse); q.Vel += j * (1 / q.Mass);
                    q.AngVel += VesselPhysics.Mul(VesselPhysics.Inv(VesselPhysics.WorldInertia(q)), M.Cross(at - q.ToWorld(q.CoM), j));
                }
            }
        return result;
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
        var inf = VesselPhysics.Get(v);
        string ignite = Ignite(v, inf); if (ignite != null) return ignite;
        if (inf.Decouplers.Count == 0) return "No more stages";
        int low = inf.Decouplers.Min(d => d.Y); var fire = inf.Decouplers.Where(d => d.Y == low).ToList();
        var parts = Split(v, fire);
        string next = Ignite(v, VesselPhysics.Get(v));
        return $"Stage: {parts.Count - 1} part(s) let go" + (next != null ? "; " + next : "");
    }
    static string Ignite(Vessel v, VesselPhysics.Info inf)
    {
        var withEngines = inf.Engines.Where(e => !e.D.Rcs).Select(e => e.Seg).Distinct().ToList(); if (withEngines.Count == 0) return null;
        int seg = withEngines.OrderBy(s => inf.SegMinY[s]).First();
        var lit = inf.Engines.Where(e => e.Seg == seg && !e.D.Rcs && !v.Engines.Contains(e.Key)).ToList(); if (lit.Count == 0) return null;
        foreach (var e in lit) v.Engines.Add(e.Key);
        if (v.Throttle <= 0) v.Throttle = 1;
        v.Asleep = false;
        return $"Stage: {lit.Count} engine(s) ignited";
    }
}
