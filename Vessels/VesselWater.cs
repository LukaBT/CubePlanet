namespace CubePlanet;

/// <summary>
/// Loose water on vessels (VESSELS.md section 22): lakes in a ring station, a pond in a ship's garden. The planet's water simulation does not
/// reach vessel cells, so a vessel's water is whole cells (1 m^3, 8 units, 1,000 kg: its mass is the vessel's like any block's) moved here.
/// <list type="bullet">
/// <item>It falls the way the gravity felt there pulls (a ring's band: outward, its cells' -y; straight cells: the vessel's felt gravity
/// at its centre of mass, along the axis nearest it), into empty cells only. It runs off sideways where it can fall again, and the top of
/// a pile (or a puddle) goes to the nearest place within <see cref="Reach"/> cells where it can fall, so a lake fills its basin level to within a
/// cell. Under <see cref="MinG"/> m/s^2 (free fall, a ring not spinning) it stays where it is.</item>
/// <item>What it is follows its room (GasRooms: the room's temperature and pressure; outside any room, the outside's): under 0 C it
/// freezes to ice, giving its heat to the room (334 MJ a cell), so a lake freezes only as fast as its room loses heat, and the room stays
/// at 0 C while it does. Ice over 0 C melts, taking that heat back. Below water's triple point (0.006 bar: a vacuum, a room open to space)
/// it boils, and the boiling cools the rest until it freezes: an eighth goes off as vapour (into the room's air), the rest is ice; ice in
/// a vacuum stays ice. Over its boiling point at the room's pressure it boils off into the room's air.</item>
/// </list>
/// Water moving into an empty cell does not change any room (both let air through): those edits are kept from the rooms' updates.
/// </summary>
public static class VesselWater
{
    /// <summary>A vessel's water and ice cells (by cell key) and the water cells that may move.</summary>
    internal sealed class Wet
    {
        public readonly HashSet<long> Water = new(), Ice = new(), Active = new();
        /// <summary>Water that could not move (its way blocked, maybe by water on the move: tried again each second while any moved) and
        /// water with no gravity to fall by (tried again when there is).</summary>
        public readonly HashSet<long> Waiting = new(), Floating = new();
        public bool MovedLately; public double WaitClock;
        public List<long> Scan; public int ScanAt;
    }
    /// <summary>Set while water trades places with an empty cell: the vessel does not tell the rooms (nothing changes for them).</summary>
    public static bool Quiet;
    /// <summary>Least felt gravity (m/s^2) water flows by.</summary>
    public const double MinG = .5;
    /// <summary>How far (cells) the top of a pile looks along its layer for a place to fall.</summary>
    public const int Reach = 16;
    /// <summary>Water cells moved and cells that changed state (tests).</summary>
    public static long Moved, Froze, Melted, Boiled;
    /// <summary>Most water cells moved a step on one vessel, and cells changed state a second.</summary>
    public const int MoveBudget = 20000, PhaseBudget = 2000, ScanBudget = 6000;
    public const double TripleBar = .00612, Fusion = 3.34e8, Vaporise = 2.26e9; // J a cell (1,000 kg)
    static int W => Blocks.Water;
    static int I => Blocks.Ice;

    static Wet Of(Vessel v)
    {
        if (v.Wet != null) return v.Wet;
        var w = new Wet();
        foreach (var (x, y, z, id, _) in v.Cells())
        {
            if (id == W) { long k = Vessel.CellKey(x, y, z); w.Water.Add(k); w.Active.Add(k); }
            else if (id == I) w.Ice.Add(Vessel.CellKey(x, y, z));
        }
        return v.Wet = w;
    }

    /// <summary>A cell of a listed vessel changed (Vessel.Set): its water and ice are kept count of, and water that may move now is woken.</summary>
    public static void Changed(Vessel v, int x, int y, int z, int old, int id)
    {
        var w = v.Wet; if (w == null) return;
        long k = Vessel.CellKey(x, y, z);
        if (old == W) { w.Water.Remove(k); w.Active.Remove(k); w.Waiting.Remove(k); w.Floating.Remove(k); } else if (old == I) w.Ice.Remove(k);
        if (id == W) { w.Water.Add(k); w.Active.Add(k); } else if (id == I) w.Ice.Add(k);
        if (w.Water.Count == 0) return;
        for (int d = 0; d < 6; d++)
        {
            int nx = v.Wrap(x + Cube.DX[d]), ny = y + Cube.DY[d], nz = z + Cube.DZ[d];
            if (v.Get(nx, ny, nz) == W) w.Active.Add(Vessel.CellKey(nx, ny, nz));
        }
    }

    static double flowClock, phaseClock;
    /// <summary>Every machine step: water moves a cell every 0.1 s; once a second it freezes, melts or boils.</summary>
    public static void Tick(double dt)
    {
        if (Vessels.All.Count == 0) return;
        flowClock += dt; phaseClock += dt;
        bool flow = flowClock >= .1, phase = phaseClock >= 1; double phaseDt = phaseClock, flowDt = flowClock;
        if (flow) flowClock = 0; if (phase) phaseClock = 0;
        if (!flow && !phase) return;
        foreach (var v in Vessels.All.ToArray())
        {
            if (v.Count == 0) continue;
            var w = Of(v);
            if (flow) Wake(v, w, flowDt);
            if (flow && w.Active.Count > 0) Flow(v, w);
            if (phase && w.Water.Count + w.Ice.Count > 0) Phase(v, w, phaseDt);
        }
    }

    // ---------- flowing ----------
    /// <summary>The face (Cube order) water falls through in this vessel's ring cells and in its straight cells (-1: it stays).</summary>
    static (int ring, int straight) Downs(Vessel v, IEnumerable<long> sample)
    {
        int ring = -1, straight = -1;
        foreach (long k in sample)
        {
            var (x, y, z) = Vessel.Unkey(k); bool inRing = v.InRing(x);
            if (inRing ? ring != -1 : straight != -1) continue;
            V3 at = inRing ? v.ToWorld(v.Point(x + .5, y + .5, z + .5)) : v.ToWorld(v.CoM);
            V3 f = v.DirToCell(x, y, z, VesselPhysics.FeltAt(v, at));
            int d = f.Len < MinG ? -2 : Vessel.FaceOf(f);
            if (inRing) ring = d; else straight = d;
            if (ring != -1 && straight != -1) break;
        }
        return (ring, straight);
    }
    /// <summary>Water waiting goes back to moving: blocked water each second while some moved in it (none moved: it has settled, and
    /// is woken again by a change next to it); floating water once there is gravity again.</summary>
    static void Wake(Vessel v, Wet w, double dt)
    {
        if (w.Floating.Count > 0)
        {
            var (r, s) = Downs(v, w.Floating.Take(8));
            if (r >= 0 || s >= 0) { w.Active.UnionWith(w.Floating); w.Floating.Clear(); }
        }
        w.WaitClock += dt; if (w.WaitClock < 1) return; w.WaitClock = 0;
        if (w.MovedLately) w.Active.UnionWith(w.Waiting);
        w.Waiting.Clear(); w.MovedLately = false;
    }
    static bool Free(Vessel v, int x, int y, int z) => v.Get(x, y, z) == 0 && !v.Beyond(x, y, z);
    static (int x, int y, int z) Step((int x, int y, int z) c, Vessel v, int d) => (v.Wrap(c.x + Cube.DX[d]), c.y + Cube.DY[d], c.z + Cube.DZ[d]);

    static void Flow(Vessel v, Wet w)
    {
        var (ringD, straightD) = Downs(v, w.Active);
        var list = new List<long>(Math.Min(w.Active.Count, MoveBudget));
        foreach (long k in w.Active) { list.Add(k); if (list.Count >= MoveBudget) break; }
        foreach (long k in list) w.Active.Remove(k);
        foreach (long k in list)
        {
            var c = Vessel.Unkey(k);
            if (v.Get(c.x, c.y, c.z) != W) continue;
            int d = v.InRing(c.x) ? ringD : straightD; if (d < 0) { w.Floating.Add(k); continue; } // weightless: it stays
            var to = Target(v, c, d);
            if (to is { } t) { Move(v, c, t); w.MovedLately = true; } else w.Waiting.Add(k);
        }
    }
    /// <summary>Where water at c goes a step (null: it stays).</summary>
    internal static (int x, int y, int z)? Target(Vessel v, (int x, int y, int z) c, int d)
    {
        var below = Step(c, v, d);
        if (Free(v, below.x, below.y, below.z)) return below;
        int start = (int)((uint)(c.x * 73856093 ^ c.z * 19349663 ^ (int)Moved) % 4);
        Span<int> side = stackalloc int[4]; int n = 0;
        for (int s = 0; s < 6; s++) if (s >> 1 != d >> 1) side[n++] = s;
        for (int i = 0; i < 4; i++)
        {
            var s = Step(c, v, side[(start + i) & 3]);
            if (!Free(v, s.x, s.y, s.z)) continue;
            var sb = Step(s, v, d); if (Free(v, sb.x, sb.y, sb.z)) return s; // runs off an edge
        }
        // the nearest place along its layer (through empty cells) it can fall from, a step toward it: a pile's top spreads, a puddle runs
        // to the edge of a basin; a flat sheet with nowhere to fall stays
        var seen = new HashSet<long> { Vessel.CellKey(c.x, c.y, c.z) }; var q = new Queue<((int x, int y, int z) at, (int x, int y, int z) first, int r)>();
        for (int i = 0; i < 4; i++) { var s = Step(c, v, side[(start + i) & 3]); if (Free(v, s.x, s.y, s.z) && seen.Add(Vessel.CellKey(s.x, s.y, s.z))) q.Enqueue((s, s, 1)); }
        while (q.Count > 0)
        {
            var (at, first, r) = q.Dequeue();
            var ab = Step(at, v, d); if (Free(v, ab.x, ab.y, ab.z)) return first;
            if (r >= Reach) continue;
            for (int i = 0; i < 4; i++)
            {
                var s = Step(at, v, side[i]);
                if (Free(v, s.x, s.y, s.z) && seen.Add(Vessel.CellKey(s.x, s.y, s.z))) q.Enqueue((s, first, r + 1));
            }
        }
        return null;
    }
    static void Move(Vessel v, (int x, int y, int z) a, (int x, int y, int z) b)
    {
        int st = v.StateAt(a.x, a.y, a.z);
        Quiet = true;
        try { v.Set(b.x, b.y, b.z, W, st); v.Set(a.x, a.y, a.z, 0); }
        finally { Quiet = false; }
        Moved++;
    }

    // ---------- freezing, melting, boiling ----------
    /// <summary>Water's boiling point (K) at a pressure (bar): Clausius-Clapeyron through 100 C at 1 atm (40.7 kJ/mol).</summary>
    public static double BoilingK(double bar) => bar <= 0 ? 0 : 1 / (1 / 373.15 - Math.Log(bar / 1.01325) * 8.314 / 40700);

    /// <summary>The room water at cell c is in: its own cell's, a wall's (ice over it), or the first found going up through water and ice.</summary>
    static GasRoom RoomFor(Vessel v, (int x, int y, int z) c, int up)
    {
        for (int i = 0; i < 64; i++)
        {
            var p = v.At(c.x, c.y, c.z);
            if ((GasRooms.Around(p) ?? GasRooms.Of(p)) is { } r) return r;
            if (up < 0) return null;
            c = Step(c, v, up); int id = v.Get(c.x, c.y, c.z);
            if (id != W && id != I && id != 0) return null;
        }
        return null;
    }

    static void Phase(Vessel v, Wet w, double dt)
    {
        if (w.Scan == null || w.ScanAt >= w.Scan.Count) { w.Scan = new List<long>(w.Water.Count + w.Ice.Count); w.Scan.AddRange(w.Water); w.Scan.AddRange(w.Ice); w.ScanAt = 0; }
        var (ringD, straightD) = Downs(v, w.Scan.Skip(w.ScanAt).Take(64));
        int budget = (int)Math.Max(1, PhaseBudget * Math.Min(dt, 5)), looked = 0;
        var rnd = new Random((int)(Froze + Melted * 7 + Boiled * 13));
        while (w.ScanAt < w.Scan.Count && looked < ScanBudget && budget > 0)
        {
            var c = Vessel.Unkey(w.Scan[w.ScanAt++]); looked++;
            int id = v.Get(c.x, c.y, c.z); if (id != W && id != I) continue;
            int d = v.InRing(c.x) ? ringD : straightD, up = d >= 0 ? d ^ 1 : 2; // (no gravity: look along +y)
            var room = RoomFor(v, c, up); var p = v.At(c.x, c.y, c.z);
            double bar, t;
            if (room != null) { bar = room.Bar; t = room.Temp; }
            else { var air = Atmosphere.Outside(p); bar = air.IsVacuum ? 0 : air.Bar; t = GasRooms.OutsideT(p); }
            bool sealedRoom = room != null && !room.Leaking;
            if (id == W)
            {
                if (bar < TripleBar)
                {   // boils in a vacuum: the rest freezes
                    if (rnd.Next(8) == 0) { v.Set(c.x, c.y, c.z, 0); if (sealedRoom) room.Vapour += 8; }
                    else v.Set(c.x, c.y, c.z, I);
                    Boiled++; budget--;
                }
                else if (t >= BoilingK(bar))
                {
                    v.Set(c.x, c.y, c.z, 0); if (sealedRoom) { room.Vapour += 8; room.Temp -= Vaporise / room.HeatCap; }
                    Boiled++; budget--;
                }
                else if (t < 273.15)
                {
                    v.Set(c.x, c.y, c.z, I); if (room != null) room.Temp += Fusion / room.HeatCap;
                    Froze++; budget--;
                }
            }
            else if (bar >= TripleBar && t > 273.15)
            {
                v.Set(c.x, c.y, c.z, W); if (room != null) room.Temp -= Fusion / room.HeatCap;
                Melted++; budget--;
            }
        }
    }
}
