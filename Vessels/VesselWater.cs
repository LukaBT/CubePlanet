namespace CubePlanet;

/// <summary>
/// Loose water on vessels (VESSELS.md sections 22, 24): lakes in a ring station, a pond in a ship's garden. The planet's water simulation
/// does not reach vessel cells, so a vessel's water is moved here, in cells of 1 to 8 levels (eighths of 1 m^3; the cell's state, 0 = full:
/// 1,000 kg a full cell, its mass the vessel's like any block's).
/// <list type="bullet">
/// <item>It falls the way the gravity felt there pulls (a ring's band: outward, its cells' -y; straight cells: the vessel's felt gravity
/// at its centre of mass, along the axis nearest it): into an empty cell whole, into a part full one as much as fits. Where it can't, it
/// runs off sideways over an edge (half of it a step), and evens out with lower water and empty cells beside it (half the difference
/// a step, when they differ by two levels or more), so a lake settles level to an eighth of a metre and a bucket poured on a floor spreads
/// into a thin sheet. A last level with nowhere lower beside it goes to the nearest place within <see cref="Reach"/> cells where it can fall.
/// Under <see cref="MinG"/> m/s^2 (free fall, a ring not spinning) it stays where it is.</item>
/// <item>What it is follows its room (GasRooms: the room's temperature and pressure; outside any room, the outside's): under 0 C it
/// freezes to ice as high as the water was (the ice cell keeps the levels: 3 levels of water, 3 of ice), giving its heat to the room
/// (334 MJ a full cell), so a lake freezes only as fast as its room loses heat, and the room stays at 0 C while it does. Ice over 0 C melts
/// into as many levels of water, taking that heat back. Below water's triple point (0.006 bar: a vacuum, a room open to space) it boils,
/// and the boiling cools it until it freezes: whole, as high as the water was (really an eighth goes off as vapour; the user wants none lost); ice in a vacuum
/// stays ice. Over its boiling point at the room's pressure it boils off into the room's air.</item>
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

    /// <summary>Finds a vessel's water and ice (while a world loads: the first step would go through every block of a station).</summary>
    public static void Find(Vessel v) => Of(v);
    static Wet Of(Vessel v)
    {
        if (v.Wet != null) return v.Wet;
        var w = new Wet();
        foreach (var (x, y, z, id, _) in v.Made())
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
    /// <summary>Time spent flowing and in phase changes (Stopwatch ticks; the benches).</summary>
    public static long ProfFlow, ProfPhase, ProfFlowMax, ProfPhaseMax; // (level searches: LiquidStep.ProfLower, LowerCalls)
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
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (flow && w.Active.Count > 0) Flow(v, w);
            long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (phase && w.Water.Count + w.Ice.Count > 0) Phase(v, w, phaseDt);
            long t2 = System.Diagnostics.Stopwatch.GetTimestamp(); ProfFlow += t1 - t0; ProfPhase += t2 - t1; ProfFlowMax = Math.Max(ProfFlowMax, t1 - t0); ProfPhaseMax = Math.Max(ProfPhaseMax, t2 - t1);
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
        budget.Reset(PressBudget, LowerBudget, LowerMs);
        long until = System.Diagnostics.Stopwatch.GetTimestamp() + (long)(FlowMs * System.Diagnostics.Stopwatch.Frequency / 1000);
        for (int li = 0; li < list.Count; li++)
        {
            // (within FlowMs a step, as the planet's water within its frame budget: the cells not reached wait for the next step)
            if ((li & 15) == 15 && System.Diagnostics.Stopwatch.GetTimestamp() > until) { for (int r = li; r < list.Count; r++) w.Active.Add(list[r]); break; }
            long k = list[li]; var c = Vessel.Unkey(k);
            if (v.Get(c.x, c.y, c.z) != W) continue;
            int d = v.InRing(c.x) ? ringD : straightD; if (d < 0) { w.Floating.Add(k); continue; } // weightless: it stays
            // a step by the liquid rules, the same as the planet's (LiquidStep), falling through face d
            var g = new Cells(v, d); int ro = (int)((uint)(c.x * 73856093 ^ c.z * 19349663 ^ (int)Moved) % 4);
            if (LiquidStep.Step(ref g, c, d, ro, budget)) w.MovedLately = true; else if (!Settled(v, c, d)) w.Waiting.Add(k); // (settled: only a change beside it wakes it)
        }
    }
    /// <summary>Water at c that nothing but a change beside it could move: no room below it, and beside it only blocks and water as high as
    /// it (a lake's inside and the flat top of a settled sheet). It isn't tried again each second with the water still moving (a ring's
    /// lake of 16,000 cells was, all at once: a frame of 84 ms a second while a spill ran); Changed wakes it when a cell beside it changes.</summary>
    static bool Settled(Vessel v, (int x, int y, int z) c, int d)
    {
        if (Room(v, Step(c, v, d)) > 0) return false;
        int L = Level(v, c);
        for (int s = 0; s < 6; s++)
        {
            if (s >> 1 == d >> 1) continue;
            var n = Step(c, v, s); int id = v.Get(n.x, n.y, n.z);
            if (id == W ? Level(v, n) != L : Free(v, n.x, n.y, n.z)) return false;
        }
        return true;
    }
    /// <summary>A water cell's level: 1..8 (state 0 = 8), 0 for any other cell.</summary>
    public static int Level(Vessel v, int x, int y, int z) { if (v.Get(x, y, z) != W) return 0; int st = v.StateAt(x, y, z); return st is > 0 and < 8 ? st : 8; }
    static int Level(Vessel v, (int x, int y, int z) c) => Level(v, c.x, c.y, c.z);
    /// <summary>An ice cell's level: 1..8 (state 0 = 8, ice frozen from water of so many levels), 0 for any other cell.</summary>
    public static int IceLevel(Vessel v, int x, int y, int z) { if (v.Get(x, y, z) != I) return 0; int st = v.StateAt(x, y, z); return st is > 0 and < 8 ? st : 8; }
    static int IceLevel(Vessel v, (int x, int y, int z) c) => IceLevel(v, c.x, c.y, c.z);
    /// <summary>Room for water in a cell (levels): 8 empty, 8 - level water, 0 anything else.</summary>
    static int Room(Vessel v, (int x, int y, int z) c) => Free(v, c.x, c.y, c.z) ? 8 : v.Get(c.x, c.y, c.z) == W ? 8 - Level(v, c) : 0;
    /// <summary>Sets the water in a cell to a level (0: none; it must be water or empty), the water around it woken.</summary>
    public static void SetLevel(Vessel v, int x, int y, int z, int level)
    {
        int id = v.Get(x, y, z);
        Quiet = true;
        try
        {
            if (level <= 0) { if (id == W) v.Set(x, y, z, 0); }
            else if (id == W) { v.SetWaterLevel(x, y, z, level); WakeAround(v, x, y, z); }
            else if (id == 0) v.Set(x, y, z, W, level >= 8 ? 0 : level);
        }
        finally { Quiet = false; }
    }
    static void WakeAround(Vessel v, int x, int y, int z)
    {
        var w = v.Wet; if (w == null) return;
        w.Active.Add(Vessel.CellKey(v.Wrap(x), y, z));
        for (int d = 0; d < 6; d++) { int nx = v.Wrap(x + Cube.DX[d]), ny = y + Cube.DY[d], nz = z + Cube.DZ[d]; if (v.Get(nx, ny, nz) == W) w.Active.Add(Vessel.CellKey(nx, ny, nz)); }
    }
    /// <summary>A vessel's cells as the liquid rules (<see cref="LiquidStep"/>, the same on the planet) see them: down through face
    /// <see cref="Down"/>; a cell past a ring's band (Vessel.Beyond) a wall.</summary>
    internal readonly struct Cells : ILiquidCells<(int x, int y, int z)>
    {
        readonly Vessel v; readonly int Down; readonly Look look;
        /// <summary>The last chunk looked at (the searches read hundreds of cells near each other: a dictionary lookup each was most of their
        /// time); forgotten at every change (a chunk made or dropped).</summary>
        sealed class Look { public long Key = long.MinValue; public VesselChunk C; }
        static readonly Look shared = new();
        public Cells(Vessel v, int down) { this.v = v; Down = down; look = shared; look.Key = long.MinValue; }
        int Cell(int x, int y, int z, out int st)
        {
            x = v.Wrap(x); long k = Vessel.CellKey(x >> 4, y >> 4, z >> 4);
            if (k != look.Key) { look.Key = k; look.C = v.ChunkByKey(k); }
            var c = look.C; if (c == null) { st = 0; return 0; }
            int i = VesselChunk.Index(x, y, z); st = c.St?[i] ?? 0; return c.Ids[i];
        }
        public bool Ok(in (int x, int y, int z) c) => true;
        public (int x, int y, int z) Next(in (int x, int y, int z) c, int face) => (v.Wrap(c.x + Cube.DX[face]), c.y + Cube.DY[face], c.z + Cube.DZ[face]);
        public int Id(in (int x, int y, int z) c) => Cell(c.x, c.y, c.z, out _);
        public int Level(in (int x, int y, int z) c) { int id = Cell(c.x, c.y, c.z, out int st); return !LIQ[id] ? 0 : st is > 0 and < 8 ? st : 8; }
        public bool Free(in (int x, int y, int z) c) => WaterSim.Wfree(Cell(c.x, c.y, c.z, out _)) && !v.Beyond(c.x, c.y, c.z);
        public void Put(in (int x, int y, int z) c, int level, int liquid) { look.Key = long.MinValue; VesselWater.Put(v, c.x, c.y, c.z, level, liquid); }
        public void Flowed(in (int x, int y, int z) from, int face, int units) { }
        public long Key(in (int x, int y, int z) c) => Vessel.CellKey(c.x, c.y, c.z);
        public int Height(in (int x, int y, int z) c) => -(Cube.DX[Down] * c.x + Cube.DY[Down] * c.y + Cube.DZ[Down] * c.z);
        public bool Comparable(in (int x, int y, int z) a, in (int x, int y, int z) b) => true;
    }
    /// <summary>Sets a cell's liquid to some levels (0: none; a plant there washed away), the water round it woken; rooms are not told
    /// (liquid and the air it trades places with both let air through).</summary>
    static void Put(Vessel v, int x, int y, int z, int level, int liquid)
    {
        int id = v.Get(x, y, z);
        Quiet = true;
        try
        {
            if (level <= 0) { if (LIQ[id]) v.Set(x, y, z, 0); }
            else if (id == liquid && liquid == W) { v.SetWaterLevel(x, y, z, level); WakeAround(v, x, y, z); }
            else v.Set(x, y, z, liquid, level >= 8 ? 0 : level);
        }
        finally { Quiet = false; }
        Moved++;
    }
    static readonly LiquidStep.Budget budget = new();
    /// <summary>A flow step's searches on one vessel: pressure searches, level searches (in all at most <see cref="LowerMs"/> ms).</summary>
    public const int PressBudget = 6, LowerBudget = 64; public const double LowerMs = 2;
    /// <summary>Most time a flow step takes on one vessel (ms): the cells it doesn't reach move in the next.</summary>
    public const double FlowMs = 3;
    // ---------- a vessel's water store: where its drains put water and its springs take it from (no water cycle aboard) ----------
    const long StoreLump = long.MinValue + 25;
    /// <summary>Sets a vessel's stored water (levels): its mass a lump at its centre of mass (125 kg a level).</summary>
    public static void SetStore(Vessel v, double levels)
    {
        v.WaterStore = Math.Max(0, levels); V3 c = v.CoM; double m = v.WaterStore * 125;
        v.SetLump(StoreLump, m, c, (c.X * c.X, c.Y * c.Y, c.Z * c.Z, c.X * c.Y, c.X * c.Z, c.Y * c.Z));
    }
    /// <summary>Water from the top of the column at (x, y, z) (its cells up the vessel's y): up to n levels; the levels taken.</summary>
    public static int TakeColumn(Vessel v, int x, int y, int z, int n)
    {
        int top = y; while (top - y < 64 && Level(v, x, top + 1, z) > 0) top++;
        int took = 0;
        for (int yy = top; yy >= y && took < n; yy--) took += Take(v, x, yy, z, n - took);
        return took;
    }
    /// <summary>Levels of water in the column from (x, y, z) up.</summary>
    public static int Column(Vessel v, int x, int y, int z) { int n = 0; for (int i = 0; i < 64; i++) { int l = Level(v, x, y + i, z); if (l <= 0) break; n += l; } return n; }
    /// <summary>The water's surface over (x, y, z) in the vessel's layers (y + the column's height; an empty cell: its floor).</summary>
    public static double Surface(Vessel v, int x, int y, int z) => y + Column(v, x, y, z) / 8.0;
    /// <summary>Room for water at (x, y, z) and up to 7 cells over it (empty or water).</summary>
    public static int RoomUp(Vessel v, int x, int y, int z)
    {
        int n = 0;
        for (int i = 0; i < 8; i++) { int r = Room(v, (v.Wrap(x), y + i, z)); if (r <= 0 && v.Get(x, y + i, z) != W) break; n += r; }
        return n;
    }
    /// <summary>Takes up to n levels of water from the cell (a bucket, an animal drinking): the levels taken.</summary>
    public static int Take(Vessel v, int x, int y, int z, int n)
    {
        int l = Level(v, x, y, z), t = Math.Min(l, n); if (t <= 0) return 0;
        SetLevel(v, x, y, z, l - t); return t;
    }
    /// <summary>Pours n levels of water into a cell (empty or water) and the cells over it: the levels that went in.</summary>
    public static int Pour(Vessel v, int x, int y, int z, int n, int up)
    {
        int put = 0; var c = (x: v.Wrap(x), y, z);
        for (int i = 0; i < 8 && n > 0; i++)
        {
            int room = Room(v, c); if (room <= 0) break;
            int t = Math.Min(room, n); SetLevel(v, c.x, c.y, c.z, Level(v, c) + t); n -= t; put += t;
            if (up < 0) break; c = Step(c, v, up);
        }
        return put;
    }
    /// <summary>The face water falls through at cell (x, y, z) of the vessel (-1: none, too little gravity).</summary>
    public static int DownAt(Vessel v, int x, int y, int z)
    {
        var (r, s) = Downs(v, new[] { Vessel.CellKey(v.Wrap(x), y, z) }); return v.InRing(x) ? r : s;
    }

    // ---------- freezing, melting, boiling ----------
    /// <summary>Water's boiling point (K) at a pressure (bar): Clausius-Clapeyron through 100 C at 1 atm (40.7 kJ/mol) and over it; under it Antoine's formula (0 C at 0.0061 bar, where the
    /// first is 5 K off).</summary>
    public static double BoilingK(double bar) => bar <= 0 ? 0 : bar < Atmosphere.Atm ? 1730.63 / Math.Max(1, 8.07131 - Math.Log10(bar * 750.062)) - 233.426 + 273.15 : 1 / (1 / 373.15 - Math.Log(bar / Atmosphere.Atm) * 8.314 / 40700);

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
        // just loaded, the vessel's rooms don't know their cells yet (a station's hall takes seconds to fill again): its water would find
        // no room round it, take itself for in a vacuum and freeze; it waits
        foreach (var r in GasRooms.All.Values) if (r.Valve.V == v.Id && r.Cells == null) return;
        if (w.Scan == null || w.ScanAt >= w.Scan.Count) { w.Scan = new List<long>(w.Water.Count + w.Ice.Count); w.Scan.AddRange(w.Water); w.Scan.AddRange(w.Ice); w.ScanAt = 0; }
        var (ringD, straightD) = Downs(v, w.Scan.Skip(w.ScanAt).Take(64));
        int budget = (int)Math.Max(1, PhaseBudget * Math.Min(dt, 5)), looked = 0;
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
                int lv = Level(v, c); double share = lv / 8.0; // (a part full cell: its share of a cell's heat)
                if (bar < TripleBar)
                {   // no liquid water in a vacuum: it freezes, all of it (its heat goes with what little boils off, which is not taken away from it)
                    v.Set(c.x, c.y, c.z, I, lv >= 8 ? 0 : lv);
                    Froze++; budget--;
                }
                else if (t >= BoilingK(bar))
                {
                    v.Set(c.x, c.y, c.z, 0); if (sealedRoom) { room.Vapour += lv; room.Temp -= Vaporise * share / room.HeatCap; }
                    Boiled++; budget--;
                }
                else if (t < 273.15)
                {   // ice as high as the water was (3 levels of water: 3 levels of ice)
                    v.Set(c.x, c.y, c.z, I, lv >= 8 ? 0 : lv); if (room != null) room.Temp += Fusion * share / room.HeatCap;
                    Froze++; budget--;
                }
            }
            else if (bar >= TripleBar && t > 273.15)
            {   // melts into as many levels of water
                int il = IceLevel(v, c); v.Set(c.x, c.y, c.z, W, il >= 8 ? 0 : il); if (room != null) room.Temp -= Fusion * il / 8.0 / room.HeatCap;
                Melted++; budget--;
            }
        }
    }
}
