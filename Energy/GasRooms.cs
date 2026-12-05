using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// A sealed room (FLUIDS.md section 3): the space behind a Valve that air cannot leave, found by a flood fill from the valve through every
/// cell air can pass (up to <see cref="GasRoom.MaxCells"/>): its walls are airtight blocks, faces sealed by slabs, plates and closed doors
/// count (<see cref="Blocks.SealedFaces"/>). Any shape, blocks inside are fine (a cell with a block that lets air through counts half). It
/// holds <see cref="Contents"/> (its gas) and a pool of a liquid at the bottom, and is what the machines inside breathe
/// (<see cref="Atmosphere.At"/>): a habitat, a vacuum chamber, a water tank, a big gas tank, a Mars chamber are the same thing with
/// different contents.
/// <list type="bullet">
/// <item>When it closes it holds the outside air that was in it (a vacuum if there is none), and the liquid in it becomes its pool.</item>
/// <item>The pool (water, oil, lava, liquid oxygen; 1 unit = 125 l) fills it from its lowest cells up; its gas is in the space above, so
/// pumping liquid into a sealed room squeezes the gas (Boyle), and the gas pushes the liquid out to a turbine. VENTED (the valve open to
/// the outside) its gas is the outside's at the outside's pressure, and it fills to the brim.</item>
/// <item>Every wall block holds some pressure difference (<see cref="GasRooms.Rating"/>: tank blocks 20 bar, glass, windows and doors
/// 0.3, other airtight blocks 1.5); the liquid above a wall adds its weight (rho g h). Only walls with something open behind them carry
/// it; a thick wall of earth holds whatever it must. Machines fill and empty it only within what its weakest wall holds; past that (the
/// air outside changes, a weaker block goes in) that block blows out.</item>
/// <item>A hole (a wall broken or opened) spills the pool and lets the gas leak out, or the air in, over seconds (choked flow through the
/// hole); when the pressure is the outside's the room is gone.</item>
/// <item>Another gas can go in once it is nearly empty (under 0.05 bar): the rest is let out (a purge).</item>
/// </list>
/// </summary>
public sealed class GasRoom : GasStore
{
    public const int MaxCells = 20000; public const double PurgeBar = .05, MaxRating = 200, Unit = .125;
    /// <summary>The valve that formed it (its key is the room's key) and a cell inside where the flood fill starts.</summary>
    public BlockPos Valve, Start;
    int filter; Contents c = new();
    /// <summary>Room for gas and liquid (m^3).</summary>
    public double Free;
    /// <summary>What its weakest load-carrying wall holds (bar of difference, less the liquid's weight on it) and where it is (none: dug
    /// into the ground).</summary>
    public double WeakRating = MaxRating; public BlockPos Weak; public bool HasWeak;
    /// <summary>What its weakest wall holds against a lower pressure inside (no liquid helps there).</summary>
    public double WeakIn = MaxRating;
    /// <summary>Open somewhere: the gas goes out (or the air in) through Holes m^2 of holes.</summary>
    public bool Leaking; public int Holes;
    /// <summary>The pool: units of liquid (125 l each) and which liquid (a liquid block; 0 = water).</summary>
    public double Water; public int Liquid;
    /// <summary>VENTED: the valve open to the outside (the outside's gas at its pressure; liquid fills to the brim).</summary>
    public bool Vent;
    /// <summary>REGULATED (a habitat): the valve holds the total pressure and the oxygen's partial pressure (bar) from the gas tanks on its
    /// pipes (see <see cref="Regulator"/>).</summary>
    public bool Regulate; public double RegBar = Regulator.Bar, RegO2 = Regulator.O2;
    /// <summary>Water given off into its air (units of 125 kg; crops on a vessel): a regulator condenses it into a water tank.</summary>
    public double Vapour;
    internal GasRooms.Fill Cells;   // null until filled (after loading)
    internal GasRooms.Box Box; internal long Seen;
    internal List<(BlockPos p, int face, double h)> DrawFaces; internal object DrawKey; // the pool's faces to draw (MovingParts)
    internal int[] LayerY; internal double[] LayerA; // room per layer of cells, from the bottom up (for the pool's surface)
    internal (int b, int f, int x0, int y0, int z0, int x1, int y1, int z1)? Legacy; // an old save's cuboid tank until it is loaded
    public override long Key => Valve.Key;
    public override Contents C => c;
    public override void Write(Contents n) => c = n;
    /// <summary>The gas's space: what the pool leaves.</summary>
    public override double Volume => Math.Max(Free - PoolVolume, 1e-3);
    public override int Filter => filter;
    public void SetFilter(int f) => filter = f;
    /// <summary>Pressure outside the walls (bar).</summary>
    public double Outside => Atmosphere.Outside(Valve).Bar;
    public override double MaxBar => Leaking || Vent ? Outside : Outside + WeakRating;
    public override double MinBar => Leaking ? 0 : Vent ? Outside : Math.Max(0, Outside - WeakIn);
    public override bool Empty => Mol <= 1e-9 || Bar < PurgeBar;
    /// <summary>A cell of it, or one of its walls (the valve's room).</summary>
    public bool Contains(BlockPos p) => Cells != null ? Cells.Keys.Contains(p.Key) || Cells.Walls.ContainsKey(p.Key) : p.Key == Valve.Key;
    /// <summary>Inside it: a cell of it, or a block with only the room around it.</summary>
    public bool Inside(BlockPos p) => Cells != null && (Cells.Keys.Contains(p.Key) || Cells.Inner.Contains(p.Key));
    public int CellCount => Cells?.List.Count ?? 0;

    // ---------- the pool ----------
    /// <summary>The liquid it holds (0 when none).</summary>
    public int Holds => Water >= 1e-9 ? (Liquid > 0 ? Liquid : CubePlanet.Blocks.Water) : 0;
    public double Rho => Holds > 0 ? LiquidDensity[Holds] : 1000;
    public double PoolVolume => Water * Unit;
    /// <summary>Its lowest layer of cells (block Y).</summary>
    public double BottomY => LayerY is { Length: > 0 } ? LayerY[0] : Start.Y;
    /// <summary>The pool's surface (block Y): its layers filled from the bottom up.</summary>
    public double SurfaceY
    {
        get
        {
            if (LayerY is not { Length: > 0 }) return Start.Y + Math.Min(1, PoolVolume / Math.Max(Free, 1e-9));
            double left = PoolVolume;
            for (int i = 0; i < LayerY.Length; i++) { if (left <= LayerA[i]) return LayerY[i] + left / LayerA[i]; left -= LayerA[i]; }
            return LayerY[^1] + 1;
        }
    }
    public double Depth => SurfaceY - BottomY;
    /// <summary>Pressure on the pool's surface above the outside (Pa): what pushes the liquid out of a valve besides its height.</summary>
    public double Gauge => (Bar - Outside) * 1e5;
    public double G => WaterMachines.G(Valve);
    /// <summary>The level a turbine / pump effectively sees (block Y): the surface plus the gas pressure's head.</summary>
    public double Level => SurfaceY + Gauge / (Rho * Math.Max(G, 1e-6));
    public bool AcceptsLiquid(int liquid) => Holds == 0 || Holds == liquid; // on a vessel the pool settles toward its -y (in free fall it has no head: G = 0)
    /// <summary>Units of liquid that still fit: vented to the brim; sealed until the gas above is squeezed to what the walls hold.</summary>
    public int LiquidRoom()
    {
        if (Leaking || Cells == null) return 0;
        double gasMin = Vent || Mol <= 1e-12 ? 0 : Mol * CubePlanet.Gas.R * T / (Math.Max(MaxBar, 1e-6) * 1e5);
        return Math.Max(0, (int)Math.Floor((Free - gasMin) / Unit - Water + 1e-9));
    }
    public int TakeLiquid(int n)
    {
        int t = Math.Max(0, Math.Min(n, (int)Math.Floor(Water + 1e-9))); if (t <= 0) return 0;
        Water -= t; if (Water < 1e-9) { Water = 0; Liquid = 0; } PoolChanged(); return t;
    }
    public int PutLiquid(int n, int liquid = 0)
    {
        if (liquid <= 0) liquid = CubePlanet.Blocks.Water; if (!AcceptsLiquid(liquid)) return 0;
        int t = Math.Max(0, Math.Min(n, LiquidRoom())); if (t <= 0) return 0;
        Liquid = liquid; Water += t; PoolChanged(); return t;
    }
    /// <summary>The gas space changed: vented, the outside's air fills it; sealed, the same gas at a new pressure.</summary>
    public void PoolChanged() { if (Vent) Breathe(); else { var cc = C; cc.Equilibrate(Volume); Write(cc); } }
    /// <summary>Vented: its gas is the outside's at the outside's pressure.</summary>
    public void Breathe()
    {
        var air = Atmosphere.Outside(Valve);
        if (air.IsVacuum || air.Gas <= 0) Set(0, 0); else Set(air.Gas, MolAt(air.Bar), air.Comp);
    }
    /// <summary>Fills its gas space with air at this pressure (tests, demos).</summary>
    public void SetAir(double bar) => Set(CubePlanet.Gas.Air, MolAt(bar));

    public string Describe()
    {
        string what = Mol <= 1e-9 || Gas == 0 ? "VACUUM" : $"{What} ({Mol:0} MOL)";
        string vap = Vapour >= .01 ? $"  WATER VAPOUR {Vapour:0.00} UNITS" : "";
        string pool = Water >= 1e-9 ? $"  {DEFS[Holds]?.Name.ToUpperInvariant()} {Water:0} UNITS ({PoolVolume / Math.Max(Free, 1e-9) * 100:0}%) LEVEL Y {SurfaceY:0.0}" : "";
        string weak = HasWeak ? $"WEAKEST WALL {DEFS[Weak.Id]?.Name.ToUpperInvariant() ?? "?"} HOLDS {WeakRating:0.0##} BAR" : "WALLS HOLD ANY PRESSURE";
        if (Leaking) return $"ROOM LEAKING ({Holes} M2 OF HOLES)  {what}  {Bar:0.000} BAR  OUTSIDE {Outside:0.000} BAR";
        string mode = Vent ? "VENTED" : $"{(Regulate ? $"REGULATED TO {RegBar:0.000} BAR, OXYGEN {RegO2:0.00}: OXYGEN {C.PartialBar(Substance.O2, Volume):0.000}  CO2 {C.PartialBar(Substance.CO2, Volume):0.0000}  " : "")}SEALED {Bar:0.000} BAR ({MinBar:0.00}..{MaxBar:0.00})";
        return $"ROOM {Free:0} M3{pool}  {what}{vap}  {mode}  OUTSIDE {Outside:0.000} BAR  {weak}  TAKES {(Filter == 0 ? "ANY GAS" : CubePlanet.Gas.Name(Filter).ToUpperInvariant())}";
    }
}

public static class GasRooms
{
    public static readonly Dictionary<long, GasRoom> All = new();
    /// <summary>Goes up when a room forms, changes shape, opens or closes, or is loaded.</summary>
    public static int Ver;
    public static bool IsValve(int id) => BEH[id] is GasRoomValveBehavior or AirlockBehavior;

    // ---------- pressure ratings ----------
    static double[] rating;
    /// <summary>Pressure difference a block holds as a room's wall (bar): "pressure_rating" in its definition, else tank blocks 20, glass,
    /// windows and doors 0.3, other airtight blocks 1.5 (1 atm with a margin: a habitat of ordinary blocks holds air on a planet without),
    /// 0 for blocks air passes.</summary>
    public static double Rating(int id)
    {
        if (rating == null || rating.Length != DEFS.Length)
        {
            var r = new double[DEFS.Length];
            for (int i = 1; i < r.Length; i++)
            {
                var d = DEFS[i]; if (d == null || !AIRT[i]) continue;
                if (DefinitionFile.Get(d.Json, "properties.definition.pressure_rating") is { ValueKind: System.Text.Json.JsonValueKind.Number } v) r[i] = v.GetDouble();
                else if (d.HasTag("tank_wall") || IsValve(i)) r[i] = 20;
                else if (d.IdName.Contains("glass") || d.IdName.Contains("window") || d.IdName.Contains("door")) r[i] = .3;
                else r[i] = 1.5;
            }
            rating = r;
        }
        return id > 0 && id < rating.Length ? rating[id] : 0;
    }

    // ---------- where block edits happened (rooms fill again only when one touched them) ----------
    static readonly object editLock = new();
    static readonly (int b, int f, int x, int y, int z)[] ring = new (int, int, int, int, int)[8192]; static long seq;
    /// <summary>A block or its state changed (BlockAccess.SetCell, BlockStates.Set; a vessel's cells: b = -its id).</summary>
    public static void Edited(int b, int f, int x, int y, int z) { lock (editLock) { ring[seq & 8191] = (b, f, x, y, z); seq++; } }
    /// <summary>The band of a cell as the edit ring and boxes count it: a vessel's cells are "band" -its id.</summary>
    static int BandOf(BlockPos p) => p.V != 0 ? -p.V : p.B;
    static long Seq { get { lock (editLock) return seq; } }
    /// <summary>Cells a flood fill looked at: one band / face's box, or anywhere once it crossed a seam.</summary>
    internal struct Box { public int B, F, X0, Y0, Z0, X1, Y1, Z1; public bool Wide, Set; }
    static bool EditedIn(long since, Box b)
    {
        lock (editLock)
        {
            if (seq - since > ring.Length || b.Wide) return seq != since;
            for (long i = since; i < seq; i++)
            {
                var e = ring[i & 8191];
                if (e.b == b.B && e.f == b.F && e.x >= b.X0 - 1 && e.x <= b.X1 + 1 && e.y >= b.Y0 - 1 && e.y <= b.Y1 + 1 && e.z >= b.Z0 - 1 && e.z <= b.Z1 + 1) return true;
            }
            return false;
        }
    }

    // ---------- the flood fill ----------
    internal sealed class Fill
    {
        public readonly List<BlockPos> List = new(); public readonly HashSet<long> Keys = new(), Inner = new();
        public readonly Dictionary<long, BlockPos> Walls = new();
        /// <summary>0 closed, 1 open (too big, or reached the edge of the world). Cells not loaded are read too (the saved or generated
        /// block): a room is the same whether or not the player is near.</summary>
        public int State; public double Free; public Box Box;
        public double Weakest = GasRoom.MaxRating; public BlockPos Weak; public bool HasWeak, Done;
        public readonly List<(BlockPos p, double r)> Barriers = new(); // the walls that carry the difference, and what each holds
        public void Barrier(BlockPos p, double r) { Barriers.Add((p, r)); if (r < Weakest || !HasWeak) { Weakest = Math.Min(r, Weakest); Weak = p; HasWeak = true; } }
        public bool Has(Func<int, bool> kind) { foreach (var w in Walls.Values) if (kind(w.Id)) return true; return false; }
    }
    static int Mask(BlockPos p, int id) => id != 0 && AIRT[id] ? SealedFaces(id, p.State) : 0;
    /// <summary>Air can be in this cell (some face of it is not sealed).</summary>
    public static bool Passable(BlockPos p) => !p.InCore && Mask(p, p.Id) != 63;
    /// <summary>A vessel cell beyond its blocks' bounds: open space all around the vessel.</summary>
    static bool Beyond(BlockPos p) => p.V != 0 && (p.Vessel is not { } v || p.X < v.MinX || p.X > v.MaxX || p.Y < v.MinY || p.Y > v.MaxY || p.Z < v.MinZ || p.Z > v.MaxZ);

    /// <summary>Every cell air reaches from start (without crossing a sealed face), the walls around them and what they hold; all at once.</summary>
    internal static Fill Flood(BlockPos start) { var fl = new Fill(); var it = FloodSteps(fl, start); while (it.MoveNext()) { } return fl; }
    /// <summary>The flood fill a piece at a time: it stops after every <see cref="Slice"/> cells (or walls) looked at, until fl is done.</summary>
    internal static IEnumerator<bool> FloodSteps(Fill fl, BlockPos start)
    {
        var q = new Queue<BlockPos>(); var box = new Box { B = BandOf(start), F = start.F, X0 = start.X, Y0 = start.Y, Z0 = start.Z, X1 = start.X, Y1 = start.Y, Z1 = start.Z, Set = true };
        fl.Box = box;
        if (!Passable(start) || Beyond(start)) { fl.State = 1; yield break; }
        q.Enqueue(start); fl.Keys.Add(start.Key); fl.List.Add(start);
        int work = 0;
        while (q.Count > 0)
        {
            if (++work % Slice == 0) { fl.Box = box; yield return false; }
            var a = q.Dequeue(); int ida = a.Id, ma = Mask(a, ida);
            fl.Free += ida == 0 || LIQ[ida] ? 1 : .5;
            if (BandOf(a) != box.B || a.F != box.F) box.Wide = true;
            else { box.X0 = Math.Min(box.X0, a.X); box.X1 = Math.Max(box.X1, a.X); box.Y0 = Math.Min(box.Y0, a.Y); box.Y1 = Math.Max(box.Y1, a.Y); box.Z0 = Math.Min(box.Z0, a.Z); box.Z1 = Math.Max(box.Z1, a.Z); }
            for (int d = 0; d < 6; d++)
            {
                if (!a.TryOffset(DX[d], DY[d], DZ[d], out var b)) { fl.State = 1; fl.Box = box; yield break; } // the edge of the world
                if (fl.Keys.Contains(b.Key)) continue;
                if (b.InCore) { fl.Walls.TryAdd(b.Key, b); continue; } // the core: solid
                if (Beyond(b)) { fl.State = 1; fl.Box = box; yield break; } // out of a vessel into space
                int idb = b.Id, mb = Mask(b, idb);
                bool sa = (ma >> d & 1) != 0, sb = (mb >> (d ^ 1) & 1) != 0;
                if (!sa && !sb)
                {
                    if (fl.List.Count >= GasRoom.MaxCells) { fl.State = 1; fl.Box = box; yield break; }
                    fl.Keys.Add(b.Key); fl.List.Add(b); q.Enqueue(b); continue;
                }
                fl.Walls.TryAdd(b.Key, b);
                // a face sealed between the room and a cell air can be in: whichever block seals it carries the difference
                if (mb != 63) { double ra = sa ? Rating(ida) : 0, rb = sb ? Rating(idb) : 0; fl.Barrier(rb >= ra ? b : a, Math.Max(ra, rb)); }
            }
        }
        fl.Box = box;
        // a solid wall carries the difference only when something open is behind it; with only the room around it, it is inside
        foreach (var w in fl.Walls.Values.ToArray())
        {
            if (++work % Slice == 0) yield return false;
            if (w.InCore || fl.Keys.Contains(w.Key) || Mask(w, w.Id) != 63) continue;
            bool loaded = false;
            for (int d = 0; d < 6 && !loaded; d++)
            {
                if (!w.TryOffset(DX[d], DY[d], DZ[d], out var n)) { loaded = true; break; }
                if (n.InCore || fl.Keys.Contains(n.Key)) continue;
                if (Mask(n, n.Id) != 63) loaded = true;
            }
            if (loaded) fl.Barrier(w, Rating(w.Id)); else fl.Inner.Add(w.Key);
        }
        fl.Done = true;
    }
    /// <summary>Cells a flood fill looks at before it lets the game go on; <see cref="Budget"/> slices a step for all of them together
    /// (a flood of 20,000 cells in the open takes ~20 ms at once: spread over ten steps it is not felt).</summary>
    public const int Slice = 256, Budget = 8;

    // ---------- lookups (an index swapped whole: readers on other threads see the old or the new one) ----------
    static Dictionary<long, GasRoom> inside = new(), walls = new();
    static void Reindex()
    {
        var ins = new Dictionary<long, GasRoom>(); var wl = new Dictionary<long, GasRoom>();
        foreach (var r in All.Values) wl[r.Valve.Key] = r; // a valve is its own room's first, also where it is a wall of another (a tank inside a room)
        foreach (var r in All.Values)
        {
            if (r.Cells == null) continue;
            foreach (var k in r.Cells.Keys) ins[k] = r; foreach (var k in r.Cells.Inner) ins[k] = r; foreach (var k in r.Cells.Walls.Keys) wl.TryAdd(k, r);
        }
        inside = ins; walls = wl; Ver++;
    }
    /// <summary>The room this block is part of: a wall of it (its valve) or inside it.</summary>
    public static GasRoom Of(BlockPos p) => walls.GetValueOrDefault(p.Key) ?? inside.GetValueOrDefault(p.Key);
    /// <summary>The room this block is inside of (not its walls), if any.</summary>
    public static GasRoom Around(BlockPos p) => inside.Count == 0 ? null : inside.GetValueOrDefault(p.Key);

    /// <summary>A room takes the shape a flood fill found: its layers (for the pool's surface), the liquid in it (it becomes its pool), its
    /// weakest wall.</summary>
    static void Apply(GasRoom r, Fill fl)
    {
        r.Cells = fl; r.Free = fl.Free; r.Box = fl.Box; r.Leaking = false; r.Holes = 0;
        var lay = new SortedDictionary<int, double>();
        foreach (var c in fl.List) { int id = c.Id; lay[c.Y] = lay.GetValueOrDefault(c.Y) + (id == 0 || LIQ[id] ? 1 : .5); }
        r.LayerY = lay.Keys.ToArray(); r.LayerA = lay.Values.ToArray();
        bool took = false;
        foreach (var c in fl.List)
        {
            int id = c.Id; if (!LIQ[id] || (r.Holds != 0 && r.Holds != id) || c.V != 0) continue;
            var w = Wcell(c.B, c.F, c.X, c.Y, c.Z); if (!w.ok || !LIQ[w.id]) continue;
            int u = Wl(w); if (u <= 0) continue;
            r.Liquid = w.id; r.Water += u; Wput(w, 0); took = true;
        }
        if (r.PoolVolume > r.Free) { double over = r.Water - r.Free / GasRoom.Unit; r.Water -= over; if (r.Holds == CubePlanet.Blocks.Water) WaterSim.Reservoir += over; } // no room for it all
        if (took) r.Seen = Seq; // its own edits
        UpdateWeak(r);
    }
    /// <summary>The weakest wall counting the liquid's weight on it: a wall under h blocks of liquid holds rho g h less against the gas.</summary>
    static void UpdateWeak(GasRoom r)
    {
        var fl = r.Cells; if (fl == null) return;
        if (!fl.HasWeak) { r.HasWeak = false; r.WeakRating = r.WeakIn = GasRoom.MaxRating; return; }
        double s = r.SurfaceY, bottom = r.BottomY, k = r.Water > 1e-9 ? r.Rho * r.G / 1e5 : 0, best = double.MaxValue, plain = double.MaxValue; BlockPos at = fl.Weak;
        foreach (var (p, rt) in fl.Barriers)
        {
            plain = Math.Min(plain, rt);
            double eff = rt - (k > 0 ? k * Math.Max(0, Math.Min(s - p.Y, s - bottom)) : 0);
            if (eff < best) { best = eff; at = p; }
        }
        r.WeakRating = Math.Max(0, best); r.Weak = at; r.HasWeak = true; r.WeakIn = plain;
    }
    /// <summary>Opened: the pool pours out into its cells, lowest first (what does not fit: water goes to the planet's reservoir).</summary>
    static void Spill(GasRoom r)
    {
        if (r.Water < 1e-9 || r.Cells == null) return;
        int liq = r.Holds; double left = r.Water;
        foreach (var c in r.Cells.List.OrderBy(c => c.Y))
        {
            if (left < 1 || c.V != 0) break;
            var w = Wcell(c.B, c.F, c.X, c.Y, c.Z); if (!w.ok || !(Wfree(w.id) || w.id == liq)) continue;
            int put = (int)Math.Min(8 - (w.id == liq ? Wl(w) : 0), Math.Floor(left)); if (put <= 0) continue;
            AddLiquid(w, put, liq); left -= put;
        }
        if (liq == CubePlanet.Blocks.Water) WaterSim.Reservoir += left;
        r.Water = 0; r.Liquid = 0;
    }

    // a valve that found no room remembers what its flood looked at, and tries again only after an edit there (a valve in the open would
    // otherwise flood 20,000 cells every second)
    static readonly Dictionary<long, (long seen, Box box)> failed = new();

    // ---------- flood fills under way: forming a room behind a valve (every open side at once, the first closed one wins), or filling
    // a room again after an edit near it (until it is done the room stays as it was) ----------
    sealed class Job
    {
        public GasRoom Room; public BlockPos Valve; public long Seq0; public Box Seen;
        public readonly List<(BlockPos start, Fill fl, IEnumerator<bool> it)> Parts = new();
        public long Key => Room?.Key ?? Valve.Key;
    }
    static readonly List<Job> jobs = new();
    /// <summary>Flood fills under way (tests, benches).</summary>
    public static int Jobs => jobs.Count;
    static bool Busy(long key) { foreach (var j in jobs) if (j.Key == key) return true; return false; }
    static bool Usable(Fill fl) => fl.State == 0; // closed
    static IEnumerable<BlockPos> Sides(BlockPos valve)
    {
        for (int d = 0; d < 6; d++) if (valve.TryOffset(DX[d], DY[d], DZ[d], out var s) && Passable(s) && !inside.ContainsKey(s.Key)) yield return s;
    }
    static GasRoom Create(BlockPos valve, BlockPos start, Fill fl, long s0)
    {
        var r = new GasRoom { Valve = valve, Start = start, Seen = s0 }; Apply(r, fl);
        var air = Atmosphere.Outside(valve);
        if (carried.Remove(valve.Key, out var was)) { r.Write(was.C.Clone()); r.SetFilter(was.Filter); r.Vent = was.Vent; r.Regulate = was.Regulate; r.RegBar = was.RegBar; r.RegO2 = was.RegO2; r.Vapour = was.Vapour; var cc = r.C; cc.Equilibrate(r.Volume); r.Write(cc); } // its gas came with the valve
        else if (!air.IsVacuum && air.Gas > 0) r.Set(air.Gas, r.MolAt(air.Bar), air.Comp);
        if (joined.Remove(valve.Key, out var jn)) { r.SetFilter(jn.Filter); r.Vent = jn.Vent; r.Regulate = jn.Regulate; r.RegBar = jn.RegBar; r.RegO2 = jn.RegO2; Claim(r, fl); } // parted from the room it was joined to
        else Claim(r, fl);
        failed.Remove(valve.Key); jobs.RemoveAll(j => j.Room == null && j.Valve.Key == valve.Key); All[r.Key] = r; Reindex(); return r;
    }

    /// <summary>Forms a room behind a valve now: on one of its sides, a closed space (no liquid tank valve in its walls: that is a liquid
    /// tank). It starts with the outside's gas at the outside's pressure.</summary>
    public static GasRoom Form(BlockPos valve)
    {
        if (valve.InCore || !valve.Loaded) return null;
        var old = Of(valve); if (old != null && old.Key == valve.Key) return old; // a wall of another room: its own room is on its other side
        if (failed.TryGetValue(valve.Key, out var fd) && !EditedIn(fd.seen, fd.box)) return null;
        long s0 = Seq; Box seen = default; var looked = new List<Fill>();
        foreach (var start in Sides(valve))
        {
            if (looked.Exists(l => l.Keys.Contains(start.Key))) continue; // the same space as a side already looked at
            var fl = Flood(start); seen = Join(seen, fl.Box); looked.Add(fl);
            if (Usable(fl)) return Create(valve, start, fl, s0);
        }
        failed[valve.Key] = (s0, seen);
        return null;
    }
    /// <summary>Starts forming a room behind a valve, a piece every step (the valve asks every second while it has none).</summary>
    public static void Request(BlockPos valve)
    {
        if (valve.InCore || !valve.Loaded || Busy(valve.Key) || legacy > 0) return;
        if (Of(valve) is { } of && (of.Key == valve.Key || carried.ContainsKey(valve.Key))) { if (carried.Remove(valve.Key, out var was) && of.Key != valve.Key) Mix(of, was); return; } // two rooms joined (docked)
        foreach (var r in All.Values) if (r.Cells == null && r.Valve.Loaded) return; // a loaded room not filled yet: it may be this valve's
        if (failed.TryGetValue(valve.Key, out var fd) && !EditedIn(fd.seen, fd.box)) return;
        var j = new Job { Valve = valve, Seq0 = Seq };
        foreach (var s in Sides(valve)) { var fl = new Fill(); j.Parts.Add((s, fl, FloodSteps(fl, s))); }
        if (j.Parts.Count == 0) { failed[valve.Key] = (j.Seq0, new Box { B = BandOf(valve), F = valve.F, X0 = valve.X, Y0 = valve.Y, Z0 = valve.Z, X1 = valve.X, Y1 = valve.Y, Z1 = valve.Z, Set = true }); return; }
        jobs.Add(j);
    }
    /// <summary>Starts filling a room again (after an edit near it, or loading).</summary>
    static void StartRefill(GasRoom r)
    {
        var start = r.Start; bool ok = Passable(start);
        if (!ok && r.Cells != null) foreach (var c in r.Cells.List) if (Passable(c)) { start = c; ok = true; break; }
        if (!ok) { Remove(r); return; } // filled up with blocks: no room left
        var j = new Job { Room = r, Valve = r.Valve, Seq0 = Seq }; var fl = new Fill(); j.Parts.Add((start, fl, FloodSteps(fl, start))); jobs.Add(j);
    }
    /// <summary>A room filled again: it changed shape, or it is open now (it starts to leak), or closed again.</summary>
    static void Refilled(GasRoom r, BlockPos start, Fill fl, long s0)
    {
        if (!All.ContainsKey(r.Key)) return;
        r.Seen = s0; r.Start = start;
        if (fl.State == 0) { Part(r, fl); Join(r, fl); Apply(r, fl); r.PoolChanged(); Reindex(); Blowout(r); return; }
        if (r.Cells == null) { Remove(r); return; } // loaded, and open already
        // open: the walls that are gone are its holes (1 m^2 each)
        int holes = 0; foreach (var w in r.Cells.Walls.Values) if (Passable(w)) holes++;
        bool was = r.Leaking; r.Leaking = true; r.Holes = Math.Max(1, holes); r.Box = Join(r.Box, fl.Box);
        if (!was) { Spill(r); r.Seen = Seq; Ver++; }
    }
    /// <summary>Works on the flood fills under way: up to <see cref="Budget"/> slices in all, round the jobs and their parts in turn.</summary>
    static void RunJobs(int budget)
    {
        while (budget > 0 && jobs.Count > 0)
        {
            foreach (var j in jobs.ToArray())
            {
                if (!jobs.Contains(j)) continue;
                for (int i = 0; i < j.Parts.Count && budget > 0; i++)
                {
                    var (start, fl, it) = j.Parts[i]; budget--;
                    if (it.MoveNext())
                    {   // two sides in the same space: one flood is enough
                        for (int k = j.Parts.Count - 1; k >= 0; k--) if (k != i && fl.Keys.Contains(j.Parts[k].start.Key)) { j.Seen = Join(j.Seen, j.Parts[k].fl.Box); j.Parts.RemoveAt(k); if (k < i) i--; }
                        continue;
                    }
                    j.Parts.RemoveAt(i--); j.Seen = Join(j.Seen, fl.Box);
                    if (j.Room != null) { jobs.Remove(j); Refilled(j.Room, start, fl, j.Seq0); break; }
                    // (the valve may be a wall of another room too, on its other side: an airlock panel with a cable behind it)
                    if (Usable(fl) && !inside.ContainsKey(start.Key) && !All.ContainsKey(j.Valve.Key)) { jobs.Remove(j); Create(j.Valve, start, fl, j.Seq0); break; }
                    if (j.Parts.Count == 0) { jobs.Remove(j); failed[j.Valve.Key] = (j.Seq0, j.Seen); }
                }
                if (budget <= 0) break;
            }
        }
    }
    // ---------- a valve that moved (built on the ground and launched, docked, split off, put back): its room's gas goes with it and fills
    // the room it forms next (two rooms that are now one mix) ----------
    static readonly Dictionary<long, GasRoom> carried = new();
    /// <summary>A block entity changed cells (BlockEntity.Pos): a valve's room is let go and its gas waits for the valve's next room.</summary>
    public static void ValveMoved(BlockEntity e, BlockPos old)
    {
        if (!IsValve(e.BlockId)) return;
        jobs.RemoveAll(j => j.Valve.Key == old.Key); failed.Remove(old.Key); failed.Remove(e.Pos.Key);
        if (!All.TryGetValue(old.Key, out var r) || r.Valve.Key != old.Key) return;
        All.Remove(old.Key);
        if (!r.Leaking && r.Mol > 0) carried[e.Pos.Key] = r;
        Reindex();
    }
    static void Mix(GasRoom r, GasRoom with)
    {
        var cc = r.C; var w = with.C;
        for (int i = 0; i < cc.G.Length; i++) { cc.G[i] += w.G[i]; cc.L[i] += w.L[i]; }
        cc.Equilibrate(r.Volume); r.Write(cc); r.Vapour += with.Vapour;
    }

    // ---------- rooms joined through an opening (a hatch opened, a wall broken: VESSELS.md section 16) ----------
    /// <summary>A valve whose room another room took in: which room, and its own settings (it gets them back when they part).</summary>
    internal sealed class Joined { public long Into; public BlockPos Valve; public int Filter; public bool Vent, Regulate; public double RegBar = Regulator.Bar, RegO2 = Regulator.O2; }
    static readonly Dictionary<long, Joined> joined = new();
    /// <summary>The gas of cells a room gave up as it parted from a room it had taken in, until that room forms again and takes it.</summary>
    sealed class Parted { public GasRoom From; public HashSet<long> Cells; public Contents Gas; public double Vapour, Age; }
    static readonly List<Parted> parted = new();
    /// <summary>Seconds parted gas waits for its room to form again before it goes back to the room it came from.</summary>
    public const double PartedWait = 20;
    /// <summary>The valves joined into r.</summary>
    public static IEnumerable<BlockPos> JoinedInto(GasRoom r) => joined.Values.Where(j => j.Into == r.Key).Select(j => j.Valve);

    /// <summary>r's new shape reaches into other rooms: it takes them in (their gases mix; each valve keeps its settings for later).</summary>
    static void Join(GasRoom r, Fill fl)
    {
        foreach (var o in All.Values.ToArray())
        {
            if (o == r || o.Cells == null || !o.Cells.Keys.Overlaps(fl.Keys)) continue;
            Mix(r, o);
            joined[o.Valve.Key] = new Joined { Into = r.Key, Valve = o.Valve, Filter = o.Filter, Vent = o.Vent, Regulate = o.Regulate, RegBar = o.RegBar, RegO2 = o.RegO2 };
            foreach (var j in joined.Values) if (j.Into == o.Key) j.Into = r.Key; // what o had taken in is r's now
            Remove(o);
        }
    }
    /// <summary>r shrinks while rooms are joined into it (a hatch between them closed): the cells it gives up keep their share of its gas
    /// (by volume), so the pressure stays the same on both sides; the room that forms there again takes it (<see cref="Claim"/>).</summary>
    static void Part(GasRoom r, Fill fl)
    {
        if (r.Cells == null || r.Free <= 0 || fl.Free >= r.Free || !joined.Values.Any(j => j.Into == r.Key)) return;
        var lost = new HashSet<long>(r.Cells.Keys); lost.ExceptWith(fl.Keys); if (lost.Count == 0) return;
        double frac = Math.Clamp((r.Free - fl.Free) / r.Free, 0, 1); var cc = r.C; var g = new Contents { T = cc.T };
        for (int i = 0; i < cc.G.Length; i++) { g.G[i] = cc.G[i] * frac; cc.G[i] -= g.G[i]; }
        r.Write(cc); double vap = r.Vapour * frac; r.Vapour -= vap;
        parted.Add(new Parted { From = r, Cells = lost, Gas = g, Vapour = vap });
        foreach (var j in joined.Values) if (j.Into == r.Key) failed.Remove(j.Valve.Key); // they look for their rooms again now
    }
    /// <summary>A room forms: it takes the parted gas of the cells it covers.</summary>
    static void Claim(GasRoom r, Fill fl)
    {
        foreach (var pt in parted.ToArray())
        {
            int n = pt.Cells.Count(fl.Keys.Contains); if (n == 0) continue;
            double share = (double)n / pt.Cells.Count; var cc = r.C;
            for (int i = 0; i < cc.G.Length; i++) { double m = pt.Gas.G[i] * share; cc.G[i] += m; pt.Gas.G[i] -= m; }
            cc.Equilibrate(r.Volume); r.Write(cc); r.Vapour += pt.Vapour * share; pt.Vapour -= pt.Vapour * share;
            pt.Cells.ExceptWith(fl.Keys); if (pt.Cells.Count == 0) parted.Remove(pt);
        }
    }
    /// <summary>Parted gas nobody took within <see cref="PartedWait"/> s goes back to its room.</summary>
    static void AgeParted(double dt)
    {
        foreach (var pt in parted.ToArray())
        {
            pt.Age += dt; if (pt.Age < PartedWait) continue;
            parted.Remove(pt); if (!All.ContainsKey(pt.From.Key)) continue;
            var cc = pt.From.C; for (int i = 0; i < cc.G.Length; i++) cc.G[i] += pt.Gas.G[i]; cc.Equilibrate(pt.From.Volume); pt.From.Write(cc); pt.From.Vapour += pt.Vapour;
        }
    }

    static Box Join(Box a, Box b)
    {
        if (!a.Set) return b; if (!b.Set) return a;
        if (a.B != b.B || a.F != b.F) { a.Wide = true; return a; }
        return new Box { B = a.B, F = a.F, X0 = Math.Min(a.X0, b.X0), Y0 = Math.Min(a.Y0, b.Y0), Z0 = Math.Min(a.Z0, b.Z0), X1 = Math.Max(a.X1, b.X1), Y1 = Math.Max(a.Y1, b.Y1), Z1 = Math.Max(a.Z1, b.Z1), Wide = a.Wide || b.Wide, Set = true };
    }

    static void Remove(GasRoom r)
    {
        if (r.Holds == CubePlanet.Blocks.Water) WaterSim.Reservoir += r.Water; r.Water = 0;
        All.Remove(r.Key); failed.Remove(r.Key); jobs.RemoveAll(j => j.Room == r); Reindex();
        foreach (var k in joined.Where(j => j.Value.Into == r.Key).Select(j => j.Key).ToArray()) joined.Remove(k);
    }

    /// <summary>Gas through the holes over dt: choked flow, n -> n outside with rate Cd A c 0.58 / V (c: the speed of sound in the gas that
    /// flows). Air coming in is the outside's.</summary>
    static void Leak(GasRoom r, double dt)
    {
        var outAir = Atmosphere.Outside(r.Valve); double n = r.Mol, neq = outAir.IsVacuum ? 0 : r.MolAt(outAir.Bar);
        var cc = r.C; double[] comp = n > neq ? cc.GasComp() : outAir.Comp ?? CubePlanet.Gas.CompOf(outAir.Gas);
        double m = comp != null && comp.Sum() > 0 ? Substance.MolarMass(comp) : .029, snd = Math.Sqrt(1.4 * CubePlanet.Gas.R * r.T / m);
        double k = .6 * r.Holes * snd * .5787 / r.Volume, n2 = neq + (n - neq) * Math.Exp(-k * dt);
        if (n2 < n) { cc.Take(r.Volume, n - n2); if (cc.Mol <= 1e-9) cc.Clear(); }
        else if (n2 > n && comp != null) { cc.Add(comp, n2 - n); cc.Equilibrate(r.Volume); }
        r.Write(cc);
        if (Math.Abs(r.Bar - outAir.Bar) < .002 + .001 * outAir.Bar) Remove(r); // the same as outside: no room any more
    }

    /// <summary>Walls hold their rating with a margin (<see cref="Margin"/>): a little more pressure than they are rated for is let out by
    /// the valve (a relief valve, like any pressure vessel's); past the margin (a weaker block put in, the outside's pressure gone at once)
    /// the weakest wall breaks.</summary>
    public const double Margin = 1.05;
    static void Blowout(GasRoom r)
    {
        if (!r.HasWeak || r.Leaking || r.Cells == null) return;
        double d = r.Bar - r.Outside;
        if (d <= r.WeakRating * Margin + 1e-9 && -d <= r.WeakIn * Margin + 1e-9)
        {
            if (d > r.WeakRating + 1e-9) r.Settle(); // the relief valve: down to what the walls are rated for
            return;
        }
        var p = r.Weak; int id = p.Id; if (id == 0) return;
        string name = DEFS[id]?.Name ?? "a wall";
        p.Set(0); BlockActions.NotifyNeighbors(p); BlowOuts++;
        UI.Note($"{name} blew {(d > 0 ? "out" : "in")}: {Math.Abs(d):0.00} bar across it, it holds {r.WeakRating:0.0##}", 3);
        if (!Busy(r.Key)) StartRefill(r);
    }
    /// <summary>Walls that blew out (tests).</summary>
    public static int BlowOuts;

    static double clock; static int legacy; // old saves' tanks not found yet
    /// <summary>Every step open rooms leak (and look again at once after an edit: a hole plugged); once a second the others fill again
    /// after an edit near them and blow out a wall past its rating. Then the flood fills under way go on a piece.</summary>
    public static void Tick(double dt)
    {
        if (All.Count == 0 && jobs.Count == 0) return;
        if (legacy > 0) // old saves' tanks: found as rooms as soon as they are loaded (before their valves look for rooms of their own)
        {
            legacy = 0;
            foreach (var r in All.Values.ToArray())
                if (r.Legacy is { } lg) { if (r.Valve.Loaded && new BlockPos(false, lg.b, lg.f, lg.x1, lg.y1, lg.z1).Loaded) FromLegacy(r); else legacy++; }
        }
        foreach (var r in All.Values.ToArray())
            if (r.Leaking && r.Valve.Loaded && All.ContainsKey(r.Key)) { Leak(r, dt); if (All.ContainsKey(r.Key) && !Busy(r.Key) && EditedIn(r.Seen, r.Box)) StartRefill(r); }
        if (parted.Count > 0) AgeParted(dt);
        clock += dt;
        if (clock >= 1)
        {
            clock = 0;
            foreach (var r in All.Values.ToArray())
            {
                if (r.Valve.V != 0 && r.Valve.Vessel == null) { Remove(r); continue; } // its vessel is gone (broken up)
                if (!All.ContainsKey(r.Key) || !r.Valve.Loaded) continue;
                if (r.Legacy != null) continue;
                if (!Busy(r.Key) && (r.Cells == null || EditedIn(r.Seen, r.Box))) StartRefill(r);
                if (!All.ContainsKey(r.Key) || r.Cells == null || r.Leaking) continue;
                if (r.Vent) r.Breathe(); // the outside's air, at the outside's pressure now
                UpdateWeak(r); Blowout(r);
            }
        }
        RunJobs(Budget);
    }

    public static JsonArray Save()
    {
        var a = new JsonArray();
        static JsonArray P(BlockPos p) => p.V != 0 ? new() { p.B, p.F, p.X, p.Y, p.Z, p.V } : new() { p.B, p.F, p.X, p.Y, p.Z }; // a vessel's: its id last
        foreach (var r in All.Values) a.Add(new JsonObject { ["valve"] = P(r.Valve), ["start"] = P(r.Start), ["contents"] = r.C.ToJson(), ["filter"] = r.Filter, ["free"] = r.Free, ["leaking"] = r.Leaking, ["holes"] = r.Holes, ["water"] = r.Water, ["liquid"] = r.Holds > 0 ? DEFS[r.Holds].FullName : "", ["vent"] = r.Vent, ["reg"] = r.Regulate, ["reg_bar"] = r.RegBar, ["reg_o2"] = r.RegO2, ["vapour"] = r.Vapour, ["joined"] = JoinedJson(r, P) });
        return a;
    }
    static JsonArray JoinedJson(GasRoom r, Func<BlockPos, JsonArray> P)
    {
        var a = new JsonArray();
        foreach (var j in joined.Values.Where(j => j.Into == r.Key)) a.Add(new JsonObject { ["valve"] = P(j.Valve), ["filter"] = j.Filter, ["vent"] = j.Vent, ["reg"] = j.Regulate, ["reg_bar"] = j.RegBar, ["reg_o2"] = j.RegO2 });
        return a;
    }
    public static void Load(JsonNode n)
    {
        All.Clear(); failed.Clear(); jobs.Clear(); carried.Clear(); joined.Clear(); parted.Clear(); legacy = 0;
        if (n is JsonArray a)
            foreach (var x in a)
            {
                static BlockPos P(JsonNode j) => j.AsArray().Count > 5 ? BlockPos.InVessel((int)j[5], (int)j[2], (int)j[3], (int)j[4]) : new(false, (int)j[0], (int)j[1], (int)j[2], (int)j[3], (int)j[4]);
                GasRoom r;
                if (x["valve"] != null) r = new GasRoom { Valve = P(x["valve"]), Start = P(x["start"]), Leaking = (bool?)x["leaking"] ?? false, Holes = (int?)x["holes"] ?? 0 };
                else
                {   // saved as a cuboid big gas tank: its valve is in a face, the flood starts inside
                    int b = (int)x["b"], f = (int)x["f"], x0 = (int)x["min"][0], y0 = (int)x["min"][1], z0 = (int)x["min"][2], x1 = (int)x["max"][0], y1 = (int)x["max"][1], z1 = (int)x["max"][2];
                    r = new GasRoom { Valve = new(false, b, f, x0, y0, z0), Start = new(false, b, f, x0, y0, z0), Legacy = (b, f, x0, y0, z0, x1, y1, z1) };
                }
                r.Free = (double?)x["free"] ?? 1;
                if (x["contents"] != null) r.Write(Contents.FromJson(x["contents"]));
                else r.Set((int?)x["gas"] ?? 0, (double?)x["mol"] ?? 0); // saved before the contents: that much of that gas
                r.SetFilter((int?)x["filter"] ?? 0);
                r.Water = (double?)x["water"] ?? 0; r.Vent = (bool?)x["vent"] ?? false;
                r.Regulate = (bool?)x["reg"] ?? false; r.RegBar = (double?)x["reg_bar"] ?? Regulator.Bar; r.RegO2 = (double?)x["reg_o2"] ?? Regulator.O2; r.Vapour = (double?)x["vapour"] ?? 0;
                if (x["joined"] is JsonArray ja)
                    foreach (var jj in ja) { var jv = P(jj["valve"]); joined[jv.Key] = new Joined { Into = r.Key, Valve = jv, Filter = (int?)jj["filter"] ?? 0, Vent = (bool?)jj["vent"] ?? false, Regulate = (bool?)jj["reg"] ?? false, RegBar = (double?)jj["reg_bar"] ?? Regulator.Bar, RegO2 = (double?)jj["reg_o2"] ?? Regulator.O2 }; }
                string ln = (string)x["liquid"] ?? ""; if (ln.Length > 0 && GameAssets.BlockReg.Has(ln)) r.Liquid = GameAssets.BlockReg.Id(ln);
                All[r.Key] = r; if (r.Legacy != null) legacy++;
            }
        Reindex();
    }
    /// <summary>An old save's water tank (a cuboid of tank blocks holding a liquid and an air cushion of air bar x m^3): a room with that
    /// pool and that much air, found again once it is loaded.</summary>
    public static void AddLegacyTank(int b, int f, int x0, int y0, int z0, int x1, int y1, int z1, double water, int liquid, double air, bool vent)
    {
        var r = new GasRoom { Valve = new(false, b, f, x0, y0, z0), Start = new(false, b, f, x0, y0, z0), Legacy = (b, f, x0, y0, z0, x1, y1, z1),
            Free = (x1 - x0 + 1) * (y1 - y0 + 1) * (z1 - z0 + 1), Water = water, Liquid = liquid, Vent = vent };
        if (air > 0) r.Set(CubePlanet.Gas.Air, air * 1e5 / (CubePlanet.Gas.R * 293.15));
        All[r.Key] = r; legacy++; Reindex();
    }
    /// <summary>An old save's cuboid tank, until its chunks are loaded: then its valve is found in its faces.</summary>
    internal static void FromLegacy(GasRoom r)
    {
        var (b, f, x0, y0, z0, x1, y1, z1) = r.Legacy.Value;
        BlockPos v = default; bool found = false;
        foreach (var p in Tanks.Shell(b, f, x0, y0, z0, x1, y1, z1)) if (IsValve(p.Id)) { v = p; found = true; break; }
        BlockPos s = default; bool sf = false;
        for (int y = y0; y <= y1 && !sf; y++) for (int z = z0; z <= z1 && !sf; z++) for (int x = x0; x <= x1 && !sf; x++) { var p = new BlockPos(false, b, f, x, y, z); if (Passable(p)) { s = p; sf = true; } }
        All.Remove(r.Key); r.Legacy = null;
        if (!found || !sf) { Reindex(); return; }
        r.Valve = v; r.Start = s; All[r.Key] = r; Reindex();
    }
    public static void Reset() { All.Clear(); failed.Clear(); jobs.Clear(); carried.Clear(); joined.Clear(); parted.Clear(); legacy = 0; Reindex(); }
}

/// <summary>Valve: in a room's wall it is where gas and liquid pipes, machines, pumps, turbines and compressors connect to the room (a liquid
/// pipe draws from the pool, a gas pipe from the gas); forms the room (right after placing, then every second). Right click: SEALED / VENTED
/// and which gas it takes. The HUD shows the room.</summary>
public sealed class GasRoomValveBehavior : BlockBehavior
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override bool Usable => true;
    public override bool OnUse(BlockPos p, int id, int state)
    {
        var r = GasRooms.Of(p) ?? GasRooms.Form(p);
        if (r == null) { UI.Note($"No room: the valve must be in a wall of a closed room (up to {GasRoom.MaxCells} m3) walled with airtight blocks, without liquid tank valves", 3); return true; }
        // SEALED (any gas) -> VENTED -> REGULATED -> SEALED, only hydrogen -> only oxygen -> ...
        int n = Gas.Names.Length, mode = r.Vent ? 1 : r.Regulate ? 2 : r.Filter == 0 ? 0 : r.Filter + 2; mode = (mode + 1) % (n + 2);
        r.Vent = mode == 1; r.Regulate = mode == 2; r.SetFilter(mode >= 3 ? mode - 2 : 0); if (r.Vent) r.Breathe();
        UI.Note(r.Vent ? "Room VENTED: open to the outside air (liquid fills it to the brim)" : r.Regulate ? $"Room REGULATED: held at {r.RegBar:0.000} bar with {r.RegO2:0.00} bar of oxygen from the gas tanks on its pipes" :
            r.Filter == 0 ? "Room SEALED: takes any gas" : $"Room SEALED: takes only {Gas.Name(r.Filter)}", 2); return true;
    }
    public override void OnTick(BlockEntity e, double dt)
    {
        if (GasRooms.Of(e.Pos) is { Regulate: true } reg && reg.Valve.Key == e.Pos.Key) Regulator.Step(e, reg, dt);
        double c = e.Num("form_t") - dt; if (c > 0) { e.SetNum("form_t", c); return; }
        e.SetNum("form_t", 1); GasRooms.Request(e.Pos);
    }
    public override string Describe(BlockEntity e) => GasRooms.Of(e.Pos) is { } r ? r.Describe() + (r.Regulate ? Regulator.Status(e) : "") : "NO ROOM: PUT ME IN A WALL OF A CLOSED ROOM (AIRTIGHT BLOCKS)";
}
