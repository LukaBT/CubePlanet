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
    /// <summary>Most cells a room on the planet has (a valve in the open floods this much of the landscape before it gives up); a vessel's
    /// rooms are bounded by the vessel itself (air past its blocks is open space), up to <see cref="MaxVesselCells"/>: a ring station's hall
    /// of millions of cells is one room.</summary>
    public static int MaxCells = 20000, MaxVesselCells = 100_000_000; public const double PurgeBar = .05, MaxRating = 200, Unit = .125;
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
    /// <summary>Where its holes are (cells that let its air out), while leaking: they are looked at again after every edit on its vessel,
    /// and it is closed the moment none of them reaches open space (null: not known, a fill decides).</summary>
    internal List<BlockPos> HoleCells;
    /// <summary>Loaded leaking: its holes as saved (empty: a save from before they were saved), until its first fill after loading finds
    /// it again with them plugged and opens them (it was dropped then, and a station's hall was a vacuum at once after a reload).</summary>
    internal List<BlockPos> LoadHoles; internal CellSet LoadOuts;
    /// <summary>The pool: units of liquid (125 l each) and which liquid (a liquid block; 0 = water).</summary>
    public double Water; public int Liquid;
    /// <summary>VENTED: the valve open to the outside (the outside's gas at its pressure; liquid fills to the brim).</summary>
    public bool Vent;
    /// <summary>A tank of rocket propellant (its valve is a Tank Port): the port is its relief valve too, both ways (<see cref="GasRooms.Relief"/>).</summary>
    public bool Propellant;
    /// <summary>Its gas and what its walls held when it was last looked at: did what is outside change, or what is in it?</summary>
    internal double LookedMol = double.NaN, LookedRating; internal double WeighIn;
    /// <summary>Liquid on its way out through its holes that is not a whole unit yet.</summary>
    internal double Running;
    /// <summary>REGULATED (a habitat): the valve holds the total pressure and the oxygen's partial pressure (bar) from the gas tanks on its
    /// pipes (see <see cref="Regulator"/>).</summary>
    public bool Regulate; public double RegBar = Regulator.Bar, RegO2 = Regulator.O2;
    /// <summary>Water given off into its air (units of 125 kg; crops on a vessel): a regulator condenses it into a water tank.</summary>
    public double Vapour;
    /// <summary>Its temperature (K): the air's and its walls' together (GasRooms.Heat). The gas law still counts its gas at its own (293 K):
    /// this one decides what water in it does (liquid, ice or vapour) and what a heater's thermostat sees.</summary>
    public double Temp = 293.15;
    /// <summary>Heat put in since the last heat step (J): electricity used inside it, water freezing (+) or melting (-).</summary>
    public double HeatIn;
    /// <summary>Its gas (mol) at the last heat step: what went out since takes its heat (GasRooms.Heat).</summary>
    public double HeatMol = -1;
    /// <summary>The last heat step (W): heat put in (machines, water freezing; melting takes it), lost through its outer walls (radiated
    /// away to space or to the outside air), and taken out by air leaving it (a hole, a vent, a pump).</summary>
    public double HeatInW, HeatOutW, AirOutW;
    /// <summary>A room on a planet: W/K through its walls to the outside air and to the ground, the ground's temperature (K), when that was looked at (<see cref="WallHeat"/>; NaN: not yet).</summary>
    public double UAir, UGround, TGround, Surveyed = double.NaN; internal object SurveyedFill;
    /// <summary>Its temperature is its own (saved, or set when it closed); a room on the planet that never had one takes the outside's.</summary>
    internal bool TempKnown;
    /// <summary>Of the heat put in, what heaters put in (J since the last heat step, and W at it: a thermostat counts the rest as the other
    /// machines'); heat radiators took out (J, W).</summary>
    public double HeaterIn, Cooled, HeaterInW, CoolW;
    /// <summary>Joules a kelvin: its air (1.2 kg/m^3, 1,005 J/kg K) and its walls and what is inside (250 kJ/K a block: a steel plate's
    /// half a tonne). A station's hall: about 10^11 J/K, so it cools by days, not minutes.</summary>
    public double HeatCap => EnvelopeCap > 0 ? EnvelopeCap : Free * 1206 + (Cells is { } c ? (c.Walls.Count + c.Inner.Count) * 2.5e5 : 0) + 1e5;
    /// <summary>A balloon's envelope (its valve is a Balloon Regulator, <see cref="Balloons"/>): cloth, that nothing pushes in, its air and cloth warmed by so many J a kelvin.</summary>
    public bool Envelope => BEH[Valve.Id] is BalloonBehavior; internal double EnvelopeCap, ClothCap; internal object ClothOf;
    internal GasRooms.Fill Cells;   // null until filled (after loading)
    internal GasRooms.Box Box; internal long Seen;
    internal List<(BlockPos p, int face, double h)> DrawFaces; internal object DrawKey; // the pool's faces to draw (MovingParts)
    internal object PoolWork; // the pool's faces being found again, a slice a frame (MovingParts)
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
    public bool Contains(BlockPos p) => Cells != null ? Cells.List.Contains(p) || Cells.Walls.Contains(p) : p.Key == Valve.Key;
    /// <summary>Inside it: a cell of it, or a block with only the room around it.</summary>
    public bool Inside(BlockPos p) => Cells != null && (Cells.List.Contains(p) || Cells.Inner.Contains(p));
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
        double gasMin = Vent || Propellant || Mol <= 1e-12 ? 0 : Mol * CubePlanet.Gas.R * T / (Math.Max(MaxBar, 1e-6) * 1e5);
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
        TakeAir(Atmosphere.Outside(Valve));
    }
    /// <summary>What the gas law counts air from outside at (K): air hotter than a room stays as hot as it came in. (Venus's, 464 C, was taken for 20 C: most of
    /// it turned liquid at once, 92 bar became 60, and the walls of a room just closed there were pushed in.)</summary>
    internal double AsWarm(in Atmosphere.Air air) => Math.Max(293, air.T * (Valve.InCore ? 1 : Atmosphere.Cooler(Valve.Center.Len))); // (as warm as it is that high up)
    /// <summary>Its gas space full of the outside's air, at the outside's pressure.</summary>
    internal void TakeAir(in Atmosphere.Air air)
    {
        if (air.IsVacuum || air.Gas <= 0) { Set(0, 0); return; } var n = new Contents { T = AsWarm(air) }; Write(n); Set(air.Gas, MolAt(air.Bar), air.Comp);
    }
    /// <summary>Lets the outside's air in up to bar, what is in there warmed by it.</summary>
    internal void LetIn(in Atmosphere.Air air, double bar)
    {
        var comp = air.Comp ?? CubePlanet.Gas.CompOf(air.Gas); if (comp == null) return; var n = C; double have = n.GasMol, t = AsWarm(air), v = Volume, more = bar * 1e5 * v / CubePlanet.Gas.R - have * n.T; if (more <= 0) return;
        more /= t; n.T = Math.Max(n.T, (have * n.T + more * t) / (have + more)); n.Add(comp, more); n.Equilibrate(v); Write(n);
    }
    /// <summary>Fills its gas space with air at this pressure (tests, demos). Where the air outside would push its walls in it is as much more as they need, and the oxygen in it no more
    /// than there would have been, as divers breathe: the rest is nitrogen.</summary>
    public void SetAir(double bar)
    {
        double least = HasWeak && Outside - bar > WeakIn ? Outside - .9 * WeakIn : 0; Write(new Contents()); if (least <= bar) { Set(CubePlanet.Gas.Air, MolAt(bar)); return; }
        double o2 = CubePlanet.Gas.AirComp[Substance.O2] * bar / least; Set(CubePlanet.Gas.Mixed, MolAt(least), new[] { 0, o2, 1 - o2, 0, 0 });
    }

    public string Describe()
    {
        string what = Mol <= 1e-9 || Gas == 0 ? "VACUUM" : $"{What} ({Mol:0} MOL)";
        string vap = (Vapour >= .01 ? $"  WATER VAPOUR {Vapour:0.00} UNITS" : "") + $"  {Temp - 273.15:0.0} C";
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
    public static bool IsValve(int id) => BEH[id] is GasRoomValveBehavior or AirlockBehavior or TankPortBehavior or CabinBehavior or BalloonBehavior;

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

    /// <summary>Has an edit since r was filled changed it? A vessel's room: an edit in its cells, its walls or the blocks inside it, or next to
    /// a wall (what is behind a wall decides whether it carries the difference); not one anywhere in its box (a ring's box is the whole
    /// station: every block placed would fill its hall of millions of cells again). A room on the planet: an edit in its box, as before.</summary>
    static bool Touched(GasRoom r)
    {
        if (r.Valve.V == 0 || r.Cells is not { } c) return EditedIn(r.Seen, r.Box);
        lock (editLock)
        {
            if (seq - r.Seen > ring.Length) return seq != r.Seen;
            for (long i = r.Seen; i < seq; i++)
            {
                var e = ring[i & 8191]; if (e.b >= 0) continue; // a vessel's cell (a room through a ring station's bearing has two vessels' cells)
                var p = BlockPos.InVessel(-e.b, e.x, e.y, e.z);
                if (c.List.Contains(p) || c.Walls.Contains(p) || c.Inner.Contains(p)) return true;
                for (int d = 0; d < 6; d++) if (p.TryStep(d, out var n, out _) && c.Walls.Contains(n)) return true;
            }
            return false;
        }
    }

    // ---------- local updates (vessels' rooms): an edit changes the room where it is, that frame, instead of a fill of the whole room ----------
    // A station's hall is millions of cells: filling it again takes seconds. Most edits change one cell: a block put in the room (it leaves
    // the room, if the room still hangs together round it), one broken in it (it joins), a wall broken or a door opened (air goes into what
    // is behind it: space, and the room leaks at once; a closed space, and that joins). Only what can't be settled near the edit (the room
    // may have come apart, it joins another room, it holds a pool) falls back to the whole fill.
    static long localSeq;
    /// <summary>Cells a local update looks at before it leaves the change to the whole fill.</summary>
    public const int LocalBudget = 20000;
    /// <summary>Local updates done, and those that fell back to the whole fill (tests, benches).</summary>
    public static int LocalDone, LocalFellBack;
    /// <summary>The edits since the last call, each settled in the rooms it touches (Work, every frame; Tick).</summary>
    static void LocalUpdates()
    {
        long end = Seq; if (end == localSeq) return;
        if (end - localSeq > ring.Length || All.Count == 0) { localSeq = end; return; } // too many at once: the rooms' own check fills them again
        HashSet<GasRoom> done = null, fell = null; var near = new List<GasRoom>(); HashSet<int> vessels = null;
        for (long i = localSeq; i < end; i++)
        {
            var e = ring[i & 8191]; if (e.b >= 0) continue; // a vessel's cell
            (vessels ??= new()).Add(-e.b);
            var p = BlockPos.InVessel(-e.b, e.x, e.y, e.z); RoomsNear(p, near);
            foreach (var r in near)
            {
                if (r.Seen > i || (fell != null && fell.Contains(r))) continue; // its fill saw this edit already; or it is being filled again
                if (Busy(r.Key) || r.Leaking && r.HoleCells == null || !LocalEdit(r, p)) { (fell ??= new()).Add(r); LocalFellBack++; if (!Busy(r.Key) && All.ContainsKey(r.Key)) StartRefill(r); continue; }
                (done ??= new()).Add(r); LocalDone++;
            }
        }
        localSeq = end;
        // leaking rooms on the vessels edited: a hole may be plugged (where it is, or anywhere between it and open space)
        if (vessels != null)
            foreach (var r in All.Values.ToArray())
            {
                // (one with a hole on a vessel edited: a ring station's hall is one room over both halves, its valve on the ring; a hole
                // plugged on its still part was never looked at, and the room said it leaked till the game was loaded again)
                if (!r.Leaking || r.HoleCells == null || !(vessels.Contains(r.Valve.V) || r.HoleCells.Exists(h => vessels.Contains(h.V))) || Busy(r.Key) || (fell != null && fell.Contains(r))) continue;
                if (!Recheck(r)) { (fell ??= new()).Add(r); LocalFellBack++; StartRefill(r); continue; }
                (done ??= new()).Add(r);
            }
        if (done == null) return;
        foreach (var r in done) if (fell == null || !fell.Contains(r)) { r.Seen = end; if (All.ContainsKey(r.Key) && !r.Leaking) { if (weakDirty.Remove(r)) UpdateWeak(r); Blowout(r); } }
        weakDirty.Clear(); weakKeys.Clear();
        Reindex();
    }
    /// <summary>The rooms an edit at p can change: p is one of their cells, walls or inner blocks, or next to one of their walls.</summary>
    static void RoomsNear(BlockPos p, List<GasRoom> o)
    {
        o.Clear(); var ix = index;
        void Look(BlockPos q)
        {
            var ck = CellSet.ChunkOf(q, out _);
            if (ix.In.TryGetValue(ck, out var a)) foreach (var r in a) if (!o.Contains(r) && r.Cells is { } c && (c.List.Contains(p) || c.Inner.Contains(p) || c.Walls.Contains(q))) o.Add(r);
            if (ix.Walls.TryGetValue(ck, out var b)) foreach (var r in b) if (!o.Contains(r) && r.Cells is { } c && (c.Walls.Contains(q) || c.List.Contains(p) || c.Inner.Contains(p))) o.Add(r);
        }
        Look(p); for (int d = 0; d < 6; d++) if (p.TryStep(d, out var n, out _)) Look(n);
    }
    /// <summary>What the cabins in a room hold more than their blocks count for: a command pod's round hollow reaches into its wall blocks, so it says itself how much room is in it.</summary>
    static double Cabins(Fill c) => Cabins(c.Half);
    static double Cabins(CellSet half, CellSet only = null) { double more = 0; foreach (var q in half) if ((only == null || only.Contains(q)) && Cabin.Of(q.Id) is { } cab && Cabin.IsPilots(q)) more += cab.Uncounted; return more; }
    static double Share(int id) => id == 0 || LIQ[id] ? 1 : .5;
    /// <summary>Rooms whose load-carrying walls changed in this frame's local updates (the weakest is looked for again only then: a
    /// station's hall has hundreds of thousands).</summary>
    static readonly HashSet<GasRoom> weakDirty = new(); static GasRoom localRoom;
    /// <summary>Settles an edit at p in room r; false: it needs the whole fill.</summary>
    static bool LocalEdit(GasRoom r, BlockPos p)
    {
        var c = r.Cells; if (c == null || r.Water > 1e-9 || parted.Count > 0) return false;
        localRoom = r;
        foreach (var j in joined.Values) if (j.Into == r.Key) return false; // rooms joined into it: parting them is the whole fill's
        int id = p.Id, m = Mask(p, id); bool pass = m != 63;
        Span<int> back = stackalloc int[6]; var nb = new BlockPos[6]; Span<bool> has = stackalloc bool[6], open = stackalloc bool[6]; bool anyOpen = false;
        for (int d = 0; d < 6; d++)
        {
            has[d] = p.TryStep(d, out nb[d], out back[d]);
            open[d] = pass && has[d] && (m >> d & 1) == 0 && c.List.Contains(nb[d]) && (Mask(nb[d], nb[d].Id) >> back[d] & 1) == 0; // a face open to the room
            anyOpen |= open[d];
        }
        if (c.List.Contains(p))
        {   // one of its cells changed: it stays if air still gets into it from the room; the room's cells round it must still hang together
            var round = new List<BlockPos>(); for (int d = 0; d < 6; d++) if (has[d] && c.List.Contains(nb[d])) round.Add(nb[d]);
            bool stays = pass && anyOpen;
            if (round.Count > 1 && !Connected(c, round, p, stays)) return false; // it may have come apart
            double was = c.Half.Contains(p) ? .5 : 1;
            if (stays)
            {
                double now = Share(id); if (now != was) { Add(c, p, now - was); if (now < 1) c.Half.Add(p); else c.Half.Remove(p); }
            }
            else { c.List.Remove(p); c.Half.Remove(p); Add(c, p, -was); c.Walls.Add(p); Classify(c, p); }
        }
        else if (pass && anyOpen && !Beyond(p))
        {   // air gets in (a wall broken, a door opened): into what it reaches
            var g = Grow(r, p);
            if (g.State == 2) return false; // another room's, or more than the budget: the whole fill
            if (g.State == 1) { Hole(r, p); return true; } // space: it leaks now
            Merge(r, g);
        }
        else if (c.Walls.Contains(p)) Classify(c, p); // a wall changed, still a wall: what it holds, or inside now
        // the room's walls next to it: whether something open is behind them may have changed
        for (int d = 0; d < 6; d++) if (has[d] && c.Walls.Contains(nb[d]) && !c.List.Contains(nb[d])) Classify(c, nb[d]);
        // and the blocks air passes among its own cells (a bulkhead's plate on the room's floor): another put in its place holds what that one does
        if (c.List.Contains(p)) Plate(c, p); for (int d = 0; d < 6; d++) if (has[d] && c.List.Contains(nb[d]) && Mask(nb[d], nb[d].Id) != 0) Plate(c, nb[d]);
        r.Free = c.Free + Cabins(c); var lay = new SortedDictionary<int, double>(c.Layers); r.LayerY = lay.Keys.ToArray(); r.LayerA = lay.Values.ToArray();
        r.PoolChanged(); return true;
    }
    /// <summary>A hole at p: the room leaks now (its pool spills), through every hole it has.</summary>
    static void Hole(GasRoom r, BlockPos p)
    {
        bool was = r.Leaking; r.Leaking = true; r.HoleCells ??= new();
        if (!r.HoleCells.Exists(h => h.Key == p.Key)) r.HoleCells.Add(p);
        r.Holes = Math.Max(1, r.HoleCells.Count); // (seen up to the frame's last edit when the frame's updates are done: other edits this frame still count)
        if (!was) { Spill(r); Ver++; LeakNote(r); }
    }
    /// <summary>A room starts to leak: said on the screen (it was only the HUD's second line, easily missed).</summary>
    static void LeakNote(GasRoom r) => UI.Note(r.Holds > 0 && r.Valve.V != 0 ? $"{DEFS[r.Holds].Name} is running out of a tank: {r.Holes} m2 of holes, {Mass.Text(TankPortBehavior.Kg(r))} in it" : $"Air is leaking out of a room ({r.Free:#,0} m3): {r.Holes} m2 of holes{(r.Free > 1e5 ? $", half gone in about {Math.Log(2) * r.Volume / (.6 * Math.Max(1, r.Holes) * 343 * .5787) / 60:0} min" : "")}", 4);
    /// <summary>The cells a Grow reached join the room, with their walls.</summary>
    static void Merge(GasRoom r, Fill g)
    {
        var c = r.Cells;
        foreach (var q in g.List)
        {
            c.List.Add(q); c.Walls.Remove(q); c.Inner.Remove(q); if (c.Barriers.Remove(q.Key)) WeakChanged(r, q.Key); // a wall that carried, gone
            double sh = g.Half.Contains(q) ? .5 : 1; Add(c, q, sh); if (sh < 1) c.Half.Add(q);
            r.Box = Join(r.Box, new Box { B = BandOf(q), F = q.F, X0 = q.X, Y0 = q.Y, Z0 = q.Z, X1 = q.X, Y1 = q.Y, Z1 = q.Z, Set = true });
        }
        foreach (var w in g.Walls) if (!c.List.Contains(w)) { c.Walls.Add(w); Classify(c, w); }
        foreach (var (k, b) in g.Barriers) if (!c.List.Contains(b.p)) { c.Barrier(b.p, b.r); WeakChanged(r, k); }
        r.Free = c.Free + Cabins(c); var lay = new SortedDictionary<int, double>(c.Layers); r.LayerY = lay.Keys.ToArray(); r.LayerA = lay.Values.ToArray();
    }
    /// <summary>A leaking room after edits on its vessel: each hole that air no longer gets out of goes (plugged where it is: a wall again;
    /// shut off further out: what is behind it joins the room); none left, it is closed again, the gas still in it kept. False: the whole fill
    /// decides (a hole leads into another room's cells, or into more than <see cref="LocalBudget"/> cells).</summary>
    static bool Recheck(GasRoom r)
    {
        var c = r.Cells; if (c == null || r.HoleCells == null) return false;
        localRoom = r; var still = new List<BlockPos>();
        foreach (var h in r.HoleCells)
        {
            if (!OpenTo(c, h)) { if (c.Walls.Contains(h)) Classify(c, h); continue; } // plugged where it was
            var g = Grow(r, h);
            if (g.State == 2) return false;
            if (g.State == 1) { still.Add(h); continue; } // still out to space
            Merge(r, g); // shut off further out: the pocket behind it is the room's now
        }
        r.HoleCells = still; r.Holes = Math.Max(1, still.Count);
        if (still.Count == 0) { r.Leaking = false; r.HoleCells = null; r.Holes = 0; r.PoolChanged(); Ver++; }
        return true;
    }
    /// <summary>Does air get from the room into cell h (not one of its cells): a face of h open to one of them, from both sides?</summary>
    static bool OpenTo(Fill c, BlockPos h)
    {
        int m = Mask(h, h.Id); if (m == 63 || c.List.Contains(h)) return false;
        for (int d = 0; d < 6; d++)
            if (h.TryStep(d, out var n, out int db) && (m >> d & 1) == 0 && c.List.Contains(n) && (Mask(n, n.Id) >> db & 1) == 0) return true;
        return false;
    }
    static void Add(Fill c, BlockPos q, double share) { c.Free += share; double l = c.Layers.GetValueOrDefault(q.Y) + share; if (Math.Abs(l) < 1e-9) c.Layers.Remove(q.Y); else c.Layers[q.Y] = l; }
    /// <summary>One of the room's cells with a block in it that air passes: what it carries now, if anything.</summary>
    static void Plate(Fill c, BlockPos p)
    {
        int id = p.Id, m = Mask(p, id); bool had = c.Barriers.Remove(p.Key, out var old), holds = m != 0 && m != 63 && !Within(c, p, m); double rt = holds ? Rating(id) : -1;
        if (holds) c.Barrier(p, rt); if (had != holds || had && old.r != rt) WeakChanged(localRoom, p.Key);
    }
    /// <summary>A block air passes (a deck's plate, a panel) whose sealed faces all have the room behind them too: the same air on both sides, it carries nothing. (A deck in a cabin was taken for one of its
    /// outer walls: behind thick ones its thin plates were what the cabin's air was made for.)</summary>
    static bool Within(Fill c, BlockPos p, int m)
    {
        if (!c.List.Contains(p)) return false;
        for (int d = 0; d < 6; d++)
        {
            if ((m >> d & 1) == 0) continue; if (!p.TryStep(d, out var n, out _)) return false;
            if (!n.InCore && !c.List.Contains(n) && Mask(n, n.Id) != 63) return false;
        }
        return true;
    }
    /// <summary>A wall of the room as the fill finds it: a solid block carries the difference when something open is behind it, else it is
    /// inside the room; a block air passes with a face sealed toward the room carries it.</summary>
    static void Classify(Fill c, BlockPos w)
    {
        bool had = c.Barriers.Remove(w.Key, out var old); c.Inner.Remove(w); double rt = -1; // -1: carries nothing
        if (!w.InCore && c.Walls.Contains(w))
        {
            int id = w.Id, m = Mask(w, id);
            if (m != 63) { if (m != 0 && !Within(c, w, m)) rt = Rating(id); }
            else
            {
                bool behind = false;
                for (int d = 0; d < 6 && !behind; d++)
                {
                    if (!w.TryStep(d, out var n, out _)) { behind = true; break; }
                    if (n.InCore || c.List.Contains(n)) continue;
                    if (Mask(n, n.Id) != 63) behind = true;
                }
                if (behind) rt = Rating(id); else c.Inner.Add(w);
            }
        }
        if (rt >= 0) c.Barrier(w, rt);
        if (had != rt >= 0 || had && old.r != rt) WeakChanged(localRoom, w.Key); // the weakest is looked for again only when a wall changed what it carries
    }
    /// <summary>Do the cells round still reach each other through the room (p in it only if it stays, through its open faces)?</summary>
    static bool Connected(Fill c, List<BlockPos> round, BlockPos p, bool pStays)
    {
        var want = new CellSet(); for (int i = 1; i < round.Count; i++) want.Add(round[i]);
        var seen = new CellSet(); var q = new Queue<BlockPos>(); seen.Add(round[0]); q.Enqueue(round[0]);
        while (q.Count > 0 && want.Count > 0 && seen.Count < LocalBudget)
        {
            var a = q.Dequeue(); int ma = Mask(a, a.Id);
            for (int d = 0; d < 6; d++)
            {
                if (!a.TryStep(d, out var b, out int db)) continue;
                bool isP = b.Key == p.Key; if (isP ? !pStays : !c.List.Contains(b)) continue;
                if ((ma >> d & 1) != 0 || (Mask(b, b.Id) >> db & 1) != 0 || !seen.Add(b)) continue;
                want.Remove(b); q.Enqueue(b);
            }
        }
        return want.Count == 0;
    }
    /// <summary>Air let into room r at p: the cells it reaches that are not the room's yet, their walls. State 1: it reached open space (or
    /// the edge of the world); 2: another room's cells, or more than <see cref="LocalBudget"/> cells (the whole fill decides).</summary>
    static Fill Grow(GasRoom r, BlockPos p)
    {
        var c = r.Cells; var fl = new Fill(); var q = new Queue<BlockPos>(); fl.List.Add(p); q.Enqueue(p);
        while (q.Count > 0)
        {
            var a = q.Dequeue(); int ida = a.Id, ma = Mask(a, ida);
            if (Share(ida) < 1) fl.Half.Add(a);
            for (int d = 0; d < 6; d++)
            {
                if (!a.TryStep(d, out var b, out int db)) { fl.State = 1; return fl; }
                if (fl.List.Contains(b) || c.List.Contains(b)) continue;
                if (b.InCore) { fl.Walls.Add(b); continue; }
                if (Beyond(b)) { fl.State = 1; return fl; }
                int idb = b.Id, mb = Mask(b, idb);
                bool sa = (ma >> d & 1) != 0, sb = (mb >> db & 1) != 0;
                if (!sa && !sb)
                {
                    if (fl.List.Count >= LocalBudget || Around(b) is { } other && other != r) { fl.State = 2; return fl; }
                    fl.List.Add(b); q.Enqueue(b); continue;
                }
                fl.Walls.Add(b);
                if (mb != 63) { double ra = sa ? Rating(ida) : 0, rb = sb ? Rating(idb) : 0; fl.Barrier(rb >= ra ? b : a, Math.Max(ra, rb)); }
            }
        }
        return fl;
    }

    /// <summary>A ring station's bearing engaged (or let go): the rooms of its vessels are filled again (through its passage now).</summary>
    public static void BearingChanged() { foreach (var r in All.Values.ToArray()) if (r.Valve.V != 0 && !Busy(r.Key)) StartRefill(r); }

    // ---------- the flood fill ----------
    internal sealed class Fill
    {
        /// <summary>Its cells, the walls round them, and the blocks with only the room round them (bits by chunk: CellSet).</summary>
        public readonly CellSet List = new(), Walls = new(), Inner = new();
        /// <summary>Room per layer of cells (block Y), counted as it fills (for the pool's surface).</summary>
        public readonly Dictionary<int, double> Layers = new();
        /// <summary>0 closed, 1 open (too big, or reached the edge of the world). Cells not loaded are read too (the saved or generated
        /// block): a room is the same whether or not the player is near.</summary>
        public int State; public double Free; public Box Box;
        /// <summary>Where it got out when open (the last cell in and the one past it: for finding a leak).</summary>
        public BlockPos OutFrom, OutTo;
        public double Weakest = GasRoom.MaxRating; public BlockPos Weak; public bool HasWeak, Done;
        /// <summary>The walls that carry the difference and what each holds (by key: a wall changed is put right in place).</summary>
        public readonly Dictionary<long, (BlockPos p, double r)> Barriers = new();
        /// <summary>The cells with a block air passes (half a cell of room each).</summary>
        public readonly CellSet Half = new();
        public void Barrier(BlockPos p, double r) { Barriers[p.Key] = Barriers.TryGetValue(p.Key, out var o) ? (p, Math.Min(o.r, r)) : (p, r); if (r < Weakest || !HasWeak) { Weakest = Math.Min(r, Weakest); Weak = p; HasWeak = true; } }
        public bool Has(Func<int, bool> kind) { foreach (var w in Walls) if (kind(w.Id)) return true; return false; }
    }
    static int Mask(BlockPos p, int id) => id != 0 && AIRT[id] ? SealedFaces(id, p.State) : 0;
    /// <summary>Air can be in this cell (some face of it is not sealed).</summary>
    public static bool Passable(BlockPos p) => !p.InCore && Mask(p, p.Id) != 63;
    /// <summary>A vessel cell beyond its blocks' bounds: open space all around the vessel.</summary>
    static bool Beyond(BlockPos p) => p.V != 0 && (p.Vessel is not { } v || v.Beyond(p.X, p.Y, p.Z));

    /// <summary>Every cell air reaches from start (without crossing a sealed face), the walls around them and what they hold; all at once.</summary>
    internal static Fill Flood(BlockPos start) { var fl = new Fill(); var it = FloodSteps(fl, start); while (it.MoveNext()) { } return fl; }
    /// <summary>The flood fill a piece at a time: it stops after every <see cref="Slice"/> cells (or walls) looked at, until fl is done.</summary>
    /// <summary>A cell with a face open to space (a vessel's outside, or the edge of the world).</summary>
    static bool OpenToSpace(BlockPos b, int mb)
    {
        for (int d = 0; d < 6; d++)
        {
            if ((mb >> d & 1) != 0) continue;
            if (!b.TryStep(d, out var n, out int dn)) return true;
            if (Beyond(n) && (Mask(n, n.Id) >> dn & 1) == 0) return true;
        }
        return false;
    }
    /// <param name="plug">cells taken as walls (a leaking room's holes, found again after loading)</param>
    /// <param name="outs">given: open space is a wall, and the cells it would have got out from (or a cell open to space it would have gone
    /// into) are put in it</param>
    internal static IEnumerator<bool> FloodSteps(Fill fl, BlockPos start, CellSet plug = null, CellSet outs = null)
    {
        var q = new Queue<BlockPos>(); var box = new Box { B = BandOf(start), F = start.F, X0 = start.X, Y0 = start.Y, Z0 = start.Z, X1 = start.X, Y1 = start.Y, Z1 = start.Z, Set = true };
        fl.Box = box;
        if (!Passable(start) || Beyond(start)) { fl.State = 1; yield break; }
        q.Enqueue(start); fl.List.Add(start);
        // (each set with the chunk it was last asked about, and the vessel's chunk its blocks were last read from: nearly every step stays in them.
        // Forgotten whenever the game goes on in between: blocks may change then)
        var list = new CellSet.Cursor(fl.List); var walls = new CellSet.Cursor(fl.Walls); VesselChunk vc = null; var home = start.Vessel; var layer = new double[256]; int layer0 = start.Y - 128;
        void Forget() { list = new CellSet.Cursor(fl.List); walls = new CellSet.Cursor(fl.Walls); vc = null; home = start.Vessel; }
        int IdOf(in BlockPos p)
        {
            if (home == null || p.V != start.V) return p.Id; int x = home.Wrap(p.X), cx = x >> 4, cy = p.Y >> 4, cz = p.Z >> 4;
            if (vc == null || vc.CX != cx || vc.CY != cy || vc.CZ != cz) vc = home.ChunkByKey(Vessel.CellKey(cx, cy, cz)); return vc == null ? 0 : vc.Ids[VesselChunk.Index(x, p.Y, p.Z)];
        }
        void Layers() { for (int i = 0; i < 256; i++) if (layer[i] != 0) { fl.Layers[layer0 + i] = fl.Layers.GetValueOrDefault(layer0 + i) + layer[i]; layer[i] = 0; } }
        int work = 0, limit = start.V != 0 ? GasRoom.MaxVesselCells : GasRoom.MaxCells;
        while (q.Count > 0)
        {
            if (++work % Slice == 0) { fl.Box = box; yield return false; Forget(); }
            var a = q.Dequeue(); int ida = IdOf(a), ma = Mask(a, ida);
            double room = ida == 0 || LIQ[ida] ? 1 : .5; fl.Free += room; if ((uint)(a.Y - layer0) < 256) layer[a.Y - layer0] += room; else fl.Layers[a.Y] = fl.Layers.GetValueOrDefault(a.Y) + room; if (room < 1) fl.Half.Add(a);
            if (BandOf(a) != box.B || a.F != box.F) box.Wide = true;
            else { box.X0 = Math.Min(box.X0, a.X); box.X1 = Math.Max(box.X1, a.X); box.Y0 = Math.Min(box.Y0, a.Y); box.Y1 = Math.Max(box.Y1, a.Y); box.Z0 = Math.Min(box.Z0, a.Z); box.Z1 = Math.Max(box.Z1, a.Z); }
            var band = home != null && a.V == start.V && home.InRing(a.X) ? home.Ring : null;
            for (int d = 0; d < 6; d++)
            {
                // within a ring's band a step is a step in its grid (nearly all of a station's tank: no need to ask about bearings and seams)
                int by = a.Y + DY[d], bz = a.Z + DZ[d], db; BlockPos b; bool within = band != null && by >= 0 && by < band.T && bz >= 0 && bz < band.W;
                if (within) { b = BlockPos.InVessel(a.V, home.Wrap(a.X + DX[d]), by, bz); db = d ^ 1; }
                else if (!a.TryStep(d, out b, out db)) { fl.State = 1; fl.Box = box; fl.OutFrom = a; Layers(); yield break; } // the edge of the world (db: b's face against a's; across a ring's seam not the opposite one)
                var cb = CellSet.ChunkOf(b, out int bit); if (list.Contains(cb, bit)) continue;
                if (b.InCore) { walls.Add(cb, bit); continue; } // the core: solid
                if (plug != null && plug.Contains(b)) { walls.Add(cb, bit); continue; }
                int idb = IdOf(b), mb = Mask(b, idb);
                bool sa = (ma >> d & 1) != 0, sb = (mb >> db & 1) != 0;
                if (!sa && !sb)
                {
                    if (outs != null && Beyond(b)) { outs.Add(a); continue; }
                    if (outs != null && OpenToSpace(b, mb)) { outs.Add(b); walls.Add(cb, bit); continue; } // a hole: not gone into (a floor plate's
                    // cells under a lawn are open to space below: going in, the fill took in a whole layer of them)
                    if (!within && Beyond(b)) { fl.State = 1; fl.Box = box; fl.OutFrom = a; fl.OutTo = b; Layers(); yield break; } // out of a vessel into space (not through a face this cell's block seals: a plate on its outer side)
                    if (fl.List.Count >= limit) { fl.State = 1; fl.Box = box; Layers(); yield break; }
                    list.Add(cb, bit); q.Enqueue(b); continue;
                }
                walls.Add(cb, bit);
                // a face sealed between the room and a cell air can be in: whichever block seals it carries the difference
                if (mb != 63) { double ra = sa ? Rating(ida) : 0, rb = sb ? Rating(idb) : 0; fl.Barrier(rb >= ra ? b : a, Math.Max(ra, rb)); }
            }
        }
        fl.Box = box; Layers();
        // a deck's plate with the room over and under it carries nothing
        List<long> inside = null; foreach (var (k, b) in fl.Barriers)
        {
            if (++work % Slice == 0) { yield return false; Forget(); }
            int m = Mask(b.p, IdOf(b.p)); if (m != 63 && Within(fl, b.p, m)) (inside ??= new()).Add(k);
        }
        if (inside != null) { foreach (long k in inside) fl.Barriers.Remove(k); fl.HasWeak = false; fl.Weakest = GasRoom.MaxRating; foreach (var b in fl.Barriers.Values) if (b.r < fl.Weakest || !fl.HasWeak) { fl.Weakest = Math.Min(b.r, fl.Weakest); fl.Weak = b.p; fl.HasWeak = true; } }
        // a solid wall carries the difference only when something open is behind it; with only the room around it, it is inside
        foreach (var w in fl.Walls) // (not changed while this goes through it)
        {
            if (++work % Slice == 0) { yield return false; Forget(); }
            if (w.InCore || Mask(w, IdOf(w)) != 63 || list.Contains(CellSet.ChunkOf(w, out int wb), wb)) continue;
            bool loaded = false;
            for (int d = 0; d < 6 && !loaded; d++)
            {
                if (!w.TryStep(d, out var n, out _)) { loaded = true; break; }
                if (n.InCore || list.Contains(CellSet.ChunkOf(n, out int nb), nb)) continue;
                if (Mask(n, IdOf(n)) != 63) loaded = true;
            }
            if (loaded) fl.Barrier(w, Rating(w.Id)); else fl.Inner.Add(w);
        }
        fl.Done = true;
    }
    /// <summary>Cells a flood fill looks at before it lets the game go on; <see cref="Budget"/> slices a step for all of them together
    /// (a flood of 20,000 cells in the open takes ~20 ms at once: spread over ten steps it is not felt).</summary>
    public const int Slice = 256, Budget = 8;

    // ---------- lookups (an index swapped whole: readers on other threads see the old or the new one) ----------
    // by chunk (CellSet.Chunk): the rooms with cells or walls in it; a room's sets answer for the cell. A valve is its own room's first, also
    // where it is a wall of another (a tank inside a room)
    sealed class Index { public readonly Dictionary<long, GasRoom> Valves = new(); public readonly Dictionary<CellSet.Chunk, List<GasRoom>> In = new(), Walls = new(); }
    static Index index = new();
    static void Reindex()
    {
        var ix = new Index();
        foreach (var r in All.Values) ix.Valves.TryAdd(r.Valve.Key, r);
        void Put(Dictionary<CellSet.Chunk, List<GasRoom>> d, CellSet s, GasRoom r) { foreach (var c in s.Chunks) { if (!d.TryGetValue(c, out var l)) d[c] = l = new(); if (!l.Contains(r)) l.Add(r); } }
        foreach (var r in All.Values)
        {
            if (r.Cells == null) continue;
            Put(ix.In, r.Cells.List, r); Put(ix.In, r.Cells.Inner, r); Put(ix.Walls, r.Cells.Walls, r);
        }
        index = ix; Ver++;
    }
    /// <summary>The room this block is part of: a wall of it (its valve) or inside it.</summary>
    public static GasRoom Of(BlockPos p)
    {
        var ix = index; if (ix.Valves.TryGetValue(p.Key, out var v)) return v;
        if (ix.Walls.TryGetValue(CellSet.ChunkOf(p, out _), out var l)) foreach (var r in l) if (r.Cells is { } c && c.Walls.Contains(p)) return r;
        return Around(p);
    }
    /// <summary>The room this block is inside of (not its walls), if any.</summary>
    public static GasRoom Around(BlockPos p)
    {
        var ix = index; if (ix.In.Count == 0 || !ix.In.TryGetValue(CellSet.ChunkOf(p, out _), out var l)) return null;
        GasRoom found = null; foreach (var r in l) if (r.Cells is { } c && (c.List.Contains(p) || c.Inner.Contains(p))) found = r; // the last, as before
        return found;
    }

    /// <summary>The liquid of a room's pool at a world point (0: none there): who gets into a tank swims in it.</summary>
    public static int PoolAt(V3 w)
    {
        foreach (var r in All.Values)
        {
            if (r.Water < 1 || r.Cells is not { } c) continue; BlockPos p; double y;
            if (r.Valve.V != 0) { if (r.Valve.Vessel is not { } v || !Riding.Near(v, w, 0)) continue; V3 l = v.ToLocal(w); v.CellAtLocal(l, out int x, out int cy, out int z); p = v.At(x, cy, z); y = v.InRing(x) ? cy + .5 : l.Y; }
            else { if (!BlockPos.TryAt(w.X, w.Y, w.Z, out p) || p.InCore) continue; y = p.Y + BlockAccess.PFY; }
            if (y < r.SurfaceY && c.List.Contains(p)) return r.Holds;
        }
        return 0;
    }

    /// <summary>A room takes the shape a flood fill found: its layers (for the pool's surface), the liquid in it (it becomes its pool), its
    /// weakest wall.</summary>
    static void Apply(GasRoom r, Fill fl)
    {
        if (r.Valve.Loaded && IsValve(r.Valve.Id)) r.Propellant = BEH[r.Valve.Id] is TankPortBehavior;
        r.Cells = fl; r.Free = fl.Free + Cabins(fl); r.Box = fl.Box; r.Leaking = false; r.Holes = 0; r.HoleCells = null;
        if (r.Valve.V == 0 && !r.TempKnown) r.Temp = OutsideT(r.Valve); r.TempKnown = true; // (closed on a planet: as warm as the air it closed round)
        var lay = new SortedDictionary<int, double>(fl.Layers); // counted as it filled: a station's hall of millions of cells is not gone through again
        r.LayerY = lay.Keys.ToArray(); r.LayerA = lay.Values.ToArray();
        bool took = false;
        if (r.Valve.V == 0) // the liquid in it becomes its pool (the planet's water cells; a vessel's cells hold none)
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
    /// <summary>The walls whose load changed in this frame's local updates, by room (null: too many, the whole room's are looked at again).</summary>
    static readonly Dictionary<GasRoom, HashSet<long>> weakKeys = new();
    static void WeakChanged(GasRoom r, long key)
    {
        if (r == null) return; weakDirty.Add(r);
        if (!weakKeys.TryGetValue(r, out var s)) weakKeys[r] = s = new();
        if (s != null) { s.Add(key); if (s.Count > 256) weakKeys[r] = null; }
    }
    static void UpdateWeak(GasRoom r)
    {
        var fl = r.Cells; if (fl == null) return;
        // without a pool every wall carries its own rating: only the walls that changed can be weaker, unless the weakest itself went or
        // got stronger (a station's hall has hundreds of thousands of walls: looking at them all was 5 ms a block placed in it)
        if (r.Water <= 1e-9 && r.HasWeak && fl.HasWeak && fl.Barriers.Count > 0 && weakKeys.TryGetValue(r, out var keys) && keys != null)
        {
            bool all = false; double best1 = r.WeakRating; BlockPos at1 = r.Weak;
            foreach (long key in keys)
            {
                bool has = fl.Barriers.TryGetValue(key, out var b);
                if (key == r.Weak.Key) { if (!has || b.r > r.WeakRating) { all = true; break; } }
                if (has && b.r < best1) { best1 = b.r; at1 = b.p; }
            }
            weakKeys.Remove(r);
            if (!all) { r.WeakRating = Math.Max(0, best1); r.Weak = at1; r.WeakIn = Math.Min(r.WeakIn, best1); return; }
        }
        weakKeys.Remove(r);
        if (!fl.HasWeak || fl.Barriers.Count == 0) { r.HasWeak = false; r.WeakRating = r.WeakIn = GasRoom.MaxRating; return; }
        double s = r.SurfaceY, bottom = r.BottomY, k = r.Water > 1e-9 ? r.Rho * r.G / 1e5 : 0, best = double.MaxValue, plain = double.MaxValue; BlockPos at = fl.Weak;
        foreach (var (p, rt) in fl.Barriers.Values)
        {
            plain = Math.Min(plain, rt);
            double eff = rt - (k > 0 ? k * Math.Max(0, Math.Min(s - p.Y, s - bottom)) : 0);
            if (eff < best) { best = eff; at = p; }
        }
        r.WeakRating = Math.Max(0, best); r.Weak = at; r.HasWeak = true; r.WeakIn = plain;
    }
    /// <summary>Opened: on the planet the pool pours out into its cells, lowest first, and runs from there as any liquid does (what does not fit: water goes to the planet's reservoir).
    /// Aboard a vessel it stays the pool it is, and runs out through the holes (<see cref="RunOut"/>).</summary>
    static void Spill(GasRoom r)
    {
        if (r.Water < 1e-9 || r.Cells == null) return;
        if (r.Valve.V != 0) return;
        int liq = r.Holds; double left = r.Water;
        foreach (var c in r.Cells.List.OrderBy(c => c.Y))
        {
            if (left < 1) break;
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
        /// <summary>The fill running on a background thread (null: on the main thread, a slice at a time); its result is taken up on the main thread
        /// when it is done, as one done in slices would be (edits since Seq0 make it fill again).</summary>
        public Task Bg;
        public long Key => Room?.Key ?? Valve.Key;
    }
    static readonly List<Job> jobs = new();
    /// <summary>Flood fills under way (tests, benches).</summary>
    public static int Jobs => jobs.Count;
    static bool Busy(long key) { foreach (var j in jobs) if (j.Key == key) return true; return false; }
    static bool Usable(Fill fl) => fl.State == 0; // closed
    static IEnumerable<BlockPos> Sides(BlockPos valve)
    {
        if (BEH[valve.Id] is CabinBehavior) { var seat = Cabin.Seat(valve); if (seat.Loaded && Passable(seat) && Around(seat) == null) yield return seat; yield break; } // (a command pod: its own room, not a tank under it)
        for (int d = 0; d < 6; d++) if (valve.TryStep(d, out var s, out _) && Passable(s) && Around(s) == null) yield return s;
    }
    static GasRoom Create(BlockPos valve, BlockPos start, Fill fl, long s0)
    {
        var r = new GasRoom { Valve = valve, Start = start, Seen = s0 }; Apply(r, fl);
        var air = Atmosphere.Outside(valve);
        if (carried.Remove(valve.Key, out var wc)) { var was = wc.room; r.Write(was.C.Clone()); r.SetFilter(was.Filter); r.Vent = was.Vent; r.Regulate = was.Regulate; r.RegBar = was.RegBar; r.RegO2 = was.RegO2; r.Vapour = was.Vapour; r.Temp = was.Temp; var cc = r.C; cc.Equilibrate(r.Volume); r.Write(cc); if (was.Water > 0) { r.Water = was.Water; r.Liquid = was.Liquid; r.PoolChanged(); } } // its gas (and a tank's liquid) came with the valve
        else if (BEH[valve.Id] is CabinBehavior && CabinBehavior.Fresh(valve)) r.SetAir(Regulator.Bar); // (a new one comes full of air, wherever it is put)
        else if (r.Envelope) Balloons.Limp(r, air);
        else if (!air.IsVacuum && air.Gas > 0) r.TakeAir(air);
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
            if (looked.Exists(l => l.List.Contains(start))) continue; // the same space as a side already looked at
            var fl = Flood(start); seen = Join(seen, fl.Box); looked.Add(fl);
            if (Usable(fl)) return Create(valve, start, fl, s0);
        }
        failed[valve.Key] = (s0, seen);
        return null;
    }
    /// <summary>Is the room a valve had before it moved (its gas and liquid) waiting for it to form one again?</summary>
    public static bool Carrying(BlockPos valve) => carried.ContainsKey(valve.Key);
    /// <summary>Starts forming a room behind a valve, a piece every step (the valve asks every second while it has none).</summary>
    public static void Request(BlockPos valve)
    {
        if (valve.InCore || !valve.Loaded || Busy(valve.Key) || legacy > 0) return;
        if (Of(valve) is { } of && (of.Key == valve.Key || carried.ContainsKey(valve.Key))) { if (carried.Remove(valve.Key, out var was) && of.Key != valve.Key) Mix(of, was.room); return; } // two rooms joined (docked)
        foreach (var r in All.Values) if (r.Cells == null && r.Valve.Loaded) return; // a loaded room not filled yet: it may be this valve's
        if (failed.TryGetValue(valve.Key, out var fd) && !EditedIn(fd.seen, fd.box)) return;
        var j = new Job { Valve = valve, Seq0 = Seq };
        foreach (var s in Sides(valve)) { var fl = new Fill(); j.Parts.Add((s, fl, FloodSteps(fl, s))); }
        if (j.Parts.Count == 0) { failed[valve.Key] = (j.Seq0, new Box { B = BandOf(valve), F = valve.F, X0 = valve.X, Y0 = valve.Y, Z0 = valve.Z, X1 = valve.X, Y1 = valve.Y, Z1 = valve.Z, Set = true }); return; }
        jobs.Add(j); JobsAsked++;
    }
    /// <summary>Starts filling a room again (after an edit near it, or loading).</summary>
    /// <summary>Vessels' rooms fill again on background threads (off: in slices on the main thread, as tests expect them).</summary>
    public static bool BackgroundFills;
    static void StartRefill(GasRoom r)
    {
        var start = r.Start; bool ok = Passable(start);
        if (!ok && r.Cells != null) foreach (var c in r.Cells.List) if (Passable(c)) { start = c; ok = true; break; }
        if (!ok) { Remove(r); return; } // filled up with blocks: no room left
        var j = new Job { Room = r, Valve = r.Valve, Seq0 = Seq }; var fl = new Fill();
        if (r.Cells == null && r.LoadHoles is { } lh)
        {   // loaded leaking: filled with its holes plugged (a save from before they were saved: open space is a wall, and where the
            // fill would have got out are its holes)
            var plug = new CellSet(); foreach (var h in lh) plug.Add(h); r.LoadOuts = lh.Count == 0 ? new CellSet() : null;
            j.Parts.Add((start, fl, FloodSteps(fl, start, plug, r.LoadOuts)));
        }
        else j.Parts.Add((start, fl, FloodSteps(fl, start)));
        // a vessel's room (a station's hall: 9.6 million cells, 2 ms a frame for half a minute after loading) fills on a background thread: it only
        // reads the vessel's blocks and writes its own fill. Not a planet room (the world's chunks come and go under it as the player moves)
        if (BackgroundFills && r.Valve.V != 0 && j.Parts.Count == 1) { var it0 = j.Parts[0].it; j.Bg = Task.Run(() => { while (it0.MoveNext()) { } }); }
        jobs.Add(j); JobsRefill++;
    }
    /// <summary>A room loaded from a save and not filled yet, filled now in one go (a hull's propellant tank: its liquid is the rocket's
    /// mass, which can't wait for the slices a station's hall shares the frames with: it took off weighing as if dry).</summary>
    public static void FillNow(GasRoom r)
    {
        if (r == null || r.Cells != null || !All.ContainsKey(r.Key)) return;
        jobs.RemoveAll(j => j.Room == r); var start = r.Start; if (!Passable(start)) return;
        long s0 = Seq; var fl = Flood(start); Refilled(r, start, fl, s0);
    }
    /// <summary>After loading: the propellant tanks aboard vessels filled (their cells found) and their liquid's shape weighed, side by side: the first
    /// step of their vessels needs them (one after the other in it they took the better part of a second for a ring station's hydrogen).</summary>
    /// <param name="meanwhile">other work a world's first frame needs that only reads it, done at the same time.</param>
    public static void FillTanks(params Action[] meanwhile)
    {
        var rs = All.Values.Where(r => r.Cells == null && r.Valve.V != 0 && r.Valve.Vessel != null && BEH[r.Valve.Id] is TankPortBehavior && Passable(r.Start)).ToList();
        foreach (var r in rs) jobs.RemoveAll(j => j.Room == r); long s0 = Seq; var fl = new Fill[rs.Count];
        Parallel.For(0, rs.Count + meanwhile.Length, i => { if (i < rs.Count) fl[i] = Flood(rs[i].Start); else meanwhile[i - rs.Count](); }); for (int i = 0; i < rs.Count; i++) if (rs[i].Cells == null) Refilled(rs[i], rs[i].Start, fl[i], s0);
        Parallel.ForEach(rs.Where(r => r.Cells != null && r.Valve.Vessel != null), r => TankPortBehavior.Weigh(r.Valve.Vessel, r));
    }
    /// <summary>A room filled again: it changed shape, or it is open now (it starts to leak), or closed again.</summary>
    static void Refilled(GasRoom r, BlockPos start, Fill fl, long s0)
    {
        if (!All.ContainsKey(r.Key)) return;
        r.Seen = s0; r.Start = start;
        if (r.Cells == null && r.LoadHoles is { } saved)
        {   // loaded leaking: found with its holes plugged; they open again (each looked at as after an edit: plugged since, or still out)
            var outs = r.LoadOuts; r.LoadHoles = null; r.LoadOuts = null;
            if (fl.State == 0 && (outs == null || outs.Count <= Math.Max(64, 4 * r.Holes)))
            {
                int holes = r.Holes; Part(r, fl); Join(r, fl); Apply(r, fl); localRoom = r;
                var holeList = new List<BlockPos>(saved); var c = r.Cells;
                if (outs != null) foreach (var q in outs) { if (!c.List.Contains(q)) { c.Walls.Add(q); holeList.Add(q); continue; } double share = c.Half.Contains(q) ? .5 : 1; c.List.Remove(q); c.Half.Remove(q); Add(c, q, -share); c.Walls.Add(q); holeList.Add(q); }
                r.Free = c.Free + Cabins(c); var lay = new SortedDictionary<int, double>(c.Layers); r.LayerY = lay.Keys.ToArray(); r.LayerA = lay.Values.ToArray();
                r.Leaking = true; r.HoleCells = holeList; r.Holes = Math.Max(1, holeList.Count > 0 ? holeList.Count : holes);
                bool ok = Recheck(r); r.PoolChanged(); Reindex(); weakDirty.Clear(); weakKeys.Clear();
                if (!ok) StartRefill(r); // a hole into another room or a big space: the whole fill decides, the room has its cells now
                return;
            }
        }
        if (fl.State == 0) { Part(r, fl); Join(r, fl); Apply(r, fl); r.PoolChanged(); Reindex(); Blowout(r); return; }
        if (r.Cells == null) { Remove(r); return; } // loaded, and open already
        // open: the walls that are gone are its holes (1 m^2 each)
        var hc = new List<BlockPos>(); foreach (var w in r.Cells.Walls) if (OpenTo(r.Cells, w)) hc.Add(w); // walls air gets into now (not every cell air could be in: a plate's cell seals only its face)
        bool was = r.Leaking; r.Leaking = true; r.Holes = Math.Max(1, hc.Count); r.HoleCells = hc; r.Box = Join(r.Box, fl.Box);
        if (!was) { Spill(r); r.Seen = Seq; Ver++; LeakNote(r); }
    }
    /// <summary>Every frame: the flood fills under way go on for up to ms milliseconds (a big station's hall of millions of cells fills in a
    /// few seconds instead of minutes of the ticks' slices, and no frame takes long).</summary>
    /// <summary>Bench: time in this frame's edits and in the flood fills (Stopwatch ticks), and the fills started (by valves asking, after edits).</summary>
    public static long ProfLocal, ProfJobs, JobsAsked, JobsRefill;
    public static void Work(double ms)
    {
        long tl = System.Diagnostics.Stopwatch.GetTimestamp();
        LocalUpdates(); // this frame's edits, settled where they are
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); ProfLocal += t0 - tl;
        if (jobs.Count == 0) return;
        long lim = (long)(ms * System.Diagnostics.Stopwatch.Frequency / 1000);
        while (jobs.Count > 0 && System.Diagnostics.Stopwatch.GetTimestamp() - t0 < lim && jobs.Exists(j => j.Bg == null || j.Bg.IsCompleted)) RunJobs(1); // (only background fills left: nothing to do here this frame)
        ProfJobs += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
    }
    /// <summary>Works on the flood fills under way: up to <see cref="Budget"/> slices in all, round the jobs and their parts in turn.</summary>
    static void RunJobs(int budget)
    {
        while (budget > 0 && jobs.Count > 0)
        {
            if (!jobs.Exists(j => j.Bg == null || j.Bg.IsCompleted)) return; // (only background fills under way: nothing to do here now)
            foreach (var j in jobs.ToArray())
            {
                if (!jobs.Contains(j)) continue;
                if (j.Bg != null)
                {
                    if (!j.Bg.IsCompleted) continue; // (still filling on its thread)
                    if (j.Bg.IsFaulted) { jobs.Remove(j); j.Bg = null; if (j.Room is { } fr && All.ContainsKey(fr.Key)) { bool was = BackgroundFills; BackgroundFills = false; StartRefill(fr); BackgroundFills = was; } continue; } // (the vessel changed under it: again here)
                }
                for (int i = 0; i < j.Parts.Count && budget > 0; i++)
                {
                    var (start, fl, it) = j.Parts[i]; budget--;
                    if (it.MoveNext())
                    {   // two sides in the same space: one flood is enough
                        for (int k = j.Parts.Count - 1; k >= 0; k--) if (k != i && fl.List.Contains(j.Parts[k].start)) { j.Seen = Join(j.Seen, j.Parts[k].fl.Box); j.Parts.RemoveAt(k); if (k < i) i--; }
                        continue;
                    }
                    j.Parts.RemoveAt(i--); j.Seen = Join(j.Seen, fl.Box);
                    if (j.Room != null) { jobs.Remove(j); Refilled(j.Room, start, fl, j.Seq0); break; }
                    // (the valve may be a wall of another room too, on its other side: an airlock panel with a cable behind it)
                    if (Usable(fl) && Around(start) == null && !All.ContainsKey(j.Valve.Key)) { jobs.Remove(j); Create(j.Valve, start, fl, j.Seq0); break; }
                    if (j.Parts.Count == 0) { jobs.Remove(j); failed[j.Valve.Key] = (j.Seq0, j.Seen); }
                }
                if (budget <= 0) break;
            }
        }
    }
    // ---------- a valve that moved (built on the ground and launched, docked, split off, put back): its room's gas goes with it and fills
    // the room it forms next (two rooms that are now one mix) ----------
    static readonly Dictionary<long, (BlockPos at, GasRoom room, BlockEntity of)> carried = new();
    /// <summary>A block entity changed cells (BlockEntity.Pos): a valve's room is let go and its gas waits for the valve's next room.</summary>
    public static void ValveMoved(BlockEntity e, BlockPos old)
    {
        if (!IsValve(e.BlockId)) return;
        jobs.RemoveAll(j => j.Valve.Key == old.Key); failed.Remove(old.Key); failed.Remove(e.Pos.Key);
        if (!All.TryGetValue(old.Key, out var r) || r.Valve.Key != old.Key)
        {   // (moved again before its room was found: what waits for it goes on with it)
            if (carried.TryGetValue(old.Key, out var w) && (w.of == null || w.of == e)) { carried.Remove(old.Key); carried[e.Pos.Key] = (e.Pos, w.room, e); } return;
        }
        All.Remove(old.Key);
        if (r.Leaking && r.Water > 0) Pouring.Dump(r.Holds, r.Water, e.Pos.Center); // (an open tank has no room to be found again: what is still in it runs out where it is)
        if (!r.Leaking && (r.Mol > 0 || r.Water > 0)) carried[e.Pos.Key] = (e.Pos, r, e); // (a tank's liquid too: a stage split off with its tanks full and no gas in them lost it all)
        Reindex();
    }
    static void Mix(GasRoom r, GasRoom with)
    {
        if (with.Water > 0 && r.AcceptsLiquid(with.Holds)) { r.Water += with.Water; r.Liquid = with.Liquid; r.PoolChanged(); } // (the same liquid pools together)
        else if (with.Water > 0)
        {   // two liquids run together (the wall between a fuel tank and an oxygen tank broken): there is one pool, the bigger one's; the other runs out where it was
            var (lost, units, at) = with.Water > r.Water ? (r.Holds, r.Water, r.Valve) : (with.Holds, with.Water, with.Valve); if (with.Water > r.Water) { r.Water = with.Water; r.Liquid = with.Liquid; r.PoolChanged(); }
            Pouring.Dump(lost, units, at.Center); UI.Note($"{DEFS[lost].Name} and {DEFS[r.Holds].Name.ToLowerInvariant()} run together: {Mass.Text(units * GasRoom.Unit * LiquidDensity[lost])} of {DEFS[lost].Name.ToLowerInvariant()} runs out", 5);
        }
        var cc = r.C; var w = with.C;
        for (int i = 0; i < cc.G.Length; i++) { cc.G[i] += w.G[i]; cc.L[i] += w.L[i]; }
        cc.Equilibrate(r.Volume); r.Write(cc); r.Vapour += with.Vapour;
        double a = r.HeatCap, b = with.HeatCap; r.Temp = (r.Temp * a + with.Temp * b) / (a + b); // the two mix their heat
    }

    // ---------- rooms joined through an opening (a hatch opened, a wall broken: VESSELS.md section 16) ----------
    /// <summary>A valve whose room another room took in: which room, and its own settings (it gets them back when they part).</summary>
    internal sealed class Joined { public long Into; public BlockPos Valve; public int Filter; public bool Vent, Regulate; public double RegBar = Regulator.Bar, RegO2 = Regulator.O2; }
    static readonly Dictionary<long, Joined> joined = new();
    /// <summary>The gas of cells a room gave up as it parted from a room it had taken in, until that room forms again and takes it.</summary>
    sealed class Parted { public GasRoom From; public CellSet Cells, Half; public Contents Gas; public double Vapour, Age; }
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
            if (o == r || o.Cells == null || !o.Cells.List.Overlaps(fl.List)) continue;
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
        double now = fl.Free + Cabins(fl); if (r.Cells == null || r.Free <= 0 || now >= r.Free || !joined.Values.Any(j => j.Into == r.Key)) return;
        var lost = r.Cells.List.Clone(); lost.ExceptWith(fl.List); if (lost.Count == 0) return;
        double frac = Math.Clamp((r.Free - now) / r.Free, 0, 1); var cc = r.C; var g = new Contents { T = cc.T };
        for (int i = 0; i < cc.G.Length; i++) { g.G[i] = cc.G[i] * frac; cc.G[i] -= g.G[i]; }
        r.Write(cc); double vap = r.Vapour * frac; r.Vapour -= vap;
        var halves = new CellSet(); foreach (var h in r.Cells.Half) if (lost.Contains(h)) halves.Add(h); // (a hatch's cells hold half)
        parted.Add(new Parted { From = r, Cells = lost, Half = halves, Gas = g, Vapour = vap });
        foreach (var j in joined.Values) if (j.Into == r.Key) failed.Remove(j.Valve.Key); // they look for their rooms again now
    }
    /// <summary>A room forms: it takes the parted gas of the cells it covers.</summary>
    static void Claim(GasRoom r, Fill fl)
    {
        foreach (var pt in parted.ToArray())
        {
            int n = pt.Cells.CountIn(fl.List); if (n == 0) continue;
            // (by volume, not by cells: an open hatch's cells count half, and a cabin shut off behind one got an eighth too little)
            double share = Math.Clamp((n - .5 * pt.Half.CountIn(fl.List) + Cabins(pt.Half, fl.List)) / (pt.Cells.Count - .5 * pt.Half.Count + Cabins(pt.Half)), 0, 1); var cc = r.C;
            for (int i = 0; i < cc.G.Length; i++) { double m = pt.Gas.G[i] * share; cc.G[i] += m; pt.Gas.G[i] -= m; }
            cc.Equilibrate(r.Volume); r.Write(cc); r.Vapour += pt.Vapour * share; pt.Vapour -= pt.Vapour * share;
            pt.Cells.ExceptWith(fl.List); pt.Half.ExceptWith(fl.List); if (pt.Cells.Count == 0) parted.Remove(pt);
        }
    }
    /// <summary>The valve (its room joined into the one pt's gas came from) with pt's cells on one of its sides.</summary>
    static Joined ValveOf(Parted pt) => joined.Values.FirstOrDefault(j => j.Into == pt.From.Key && Enumerable.Range(0, 6).Any(d => j.Valve.TryStep(d, out var s, out _) && pt.Cells.Contains(s)));
    /// <summary>A vessel's rooms settled now, before it comes apart (a hatch closed a moment ago: its cabin's air was still the station's, and a
    /// ship undocked within the second left without any). At most ms milliseconds.</summary>
    public static void Settle(Vessel v, double ms)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); bool Time() => System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds < ms; LocalUpdates();
        bool bgWas = BackgroundFills; BackgroundFills = false; // (here and now: undocking waits for them)
        try { foreach (var r in All.Values.ToArray()) if (r.Valve.V == v.Id && r.Cells != null && !Busy(r.Key) && Touched(r)) StartRefill(r); } finally { BackgroundFills = bgWas; }
        while (jobs.Exists(j => j.Room != null && j.Valve.V == v.Id && (j.Bg == null || j.Bg.IsCompleted)) && Time()) RunJobs(1);
        foreach (var pt in parted.ToArray()) if (ValveOf(pt) is { } j && j.Valve.V == v.Id && Time()) { failed.Remove(j.Valve.Key); Form(j.Valve); }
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
        var outAir = Atmosphere.Outside(r.Valve); if (r.Water > 0 && r.Valve.V != 0) RunOut(r, outAir, dt); double n = r.Mol, neq = outAir.IsVacuum ? 0 : r.MolAt(outAir.Bar);
        var cc = r.C; double[] comp = n > neq ? cc.GasComp() : outAir.Comp ?? CubePlanet.Gas.CompOf(outAir.Gas);
        double m = comp != null && comp.Sum() > 0 ? Substance.MolarMass(comp) : .029, snd = Math.Sqrt(1.4 * CubePlanet.Gas.R * r.T / m);
        double k = .6 * r.Holes * snd * .5787 / r.Volume, n2 = neq + (n - neq) * Math.Exp(-k * dt);
        if (n2 < n) { cc.Take(r.Volume, n - n2); if (cc.Mol <= 1e-9) cc.Clear(); r.Write(cc); }
        else if (n2 > n && comp != null) r.LetIn(outAir, r.Bar + (outAir.Bar - r.Bar) * (1 - Math.Exp(-k * dt)));
        if (r.Water > 0 && r.Valve.V != 0) return; // (open, and liquid still in it)
        if (Math.Abs(r.Bar - outAir.Bar) < .002 + .001 * outAir.Bar) Remove(r); // the same as outside: no room any more
    }

    /// <summary>What drives a liquid that boils out of a hole at the least (bar): it is kept at its boiling point under one atmosphere, so in a vacuum its own vapour pushes it out.</summary>
    static double Push(int liquid, GasRoom r) => LiquidBoil[liquid] > 0 ? Math.Max(r.Bar, Atmosphere.Atm) : r.Bar;
    /// <summary>A hole of a vessel's room: its middle in the world, the way out of it, and how high its lower edge is, as the pool's surface is counted (a round hull's wall cells count along the
    /// ring and up the hull, not by the vessel's own layers).</summary>
    internal static bool HoleOut(GasRoom r, BlockPos h, out V3 at, out V3 way, out double low)
    {
        at = way = default; low = h.Y; if (r.Cells is not { } c || h.Vessel is not { } v) return false; at = h.Center; if (v.InRing(h.X) && v.Ring is { Hull: true }) low = v.Point(h.X + .5, h.Y + .5, h.Z + .5).Y - .5;
        for (int d = 0; d < 6; d++) if (h.TryStep(d, out var n, out _) && c.List.Contains(n)) way += at - n.Center; way = way.Len > .1 ? M.Nrm(way) : v.Ey * -1; return true;
    }
    /// <summary>The pool of an open room aboard a vessel, over dt: through each hole under its surface it runs out as fast as its height and the pressure on it drive it (Torricelli:
    /// v^2 = 2 (g h + p / rho), .6 of the hole's square metre of it), as liquid that falls and lies where it lands (<see cref="Pouring"/>); weightless, by the pressure alone. What boils
    /// where it is open to the outside (<see cref="Frost.Boils(int, double, double)"/>) boils off at its surface meanwhile, as fast as it does lying on the ground.</summary>
    static void RunOut(GasRoom r, in Atmosphere.Air air, double dt)
    {
        if (r.Cells is not { } c || r.Valve.Vessel is not { } v) return; int liq = r.Holds; double g = r.G, s = r.SurfaceY, had = r.Water; bool falls = g >= VesselWater.MinG; double push = Math.Max(0, Push(liq, r) - air.Bar) * 1e5 / r.Rho;
        double Under(double y) { double b = 0; if (r.LayerY != null) for (int i = 0; i < r.LayerY.Length && r.LayerY[i] < y; i++) b += r.LayerA[i] * Math.Min(1, y - r.LayerY[i]); return b / GasRoom.Unit; }
        if (r.HoleCells is { Count: > 0 } holes)
            foreach (var h in holes)
            {
                if (!HoleOut(r, h, out V3 at, out V3 way, out double low)) continue; double wet = falls ? Math.Clamp(s - low, 0, 1) : Math.Clamp(r.PoolVolume / r.Free, 0, 1); if (wet <= 1e-3) continue;
                double speed = Math.Max(.6, Math.Sqrt(2 * (push + (falls ? g * (s - low - wet / 2) : 0)))) /* (the last of it, a film over the edge) */, units = Math.Min(.6 * Math.Max(wet, .1) * speed * dt / GasRoom.Unit, Math.Max(0, r.Water - (falls ? Under(low) : 0))); if (units <= 0) continue;
                r.Water -= units; Pouring.From(h, liq, units, at + way * .5, Vessels.PointVel(v, at) + way * speed);
            }
        if (LiquidBoil[liq] > 0 && r.Water > 0 && Frost.Boils(liq, air.Bar, OutsideT(r.Valve)))
        {
            double area = Math.Pow(r.Free, 2 / 3.0); if (falls && r.LayerY is { Length: > 0 }) { int i = r.LayerY.Length - 1; while (i > 0 && r.LayerY[i] > s - 1e-6) i--; area = r.LayerA[i]; }
            r.Water -= Math.Min(r.Water, LiquidBoil[liq] * area * dt); if (r.HoleCells is { Count: > 0 } hs) Pouring.Mist(hs[^1].Center, Vessels.PointVel(v, hs[^1].Center), dt * 6);
        }
        if (r.Water < 1e-6) { r.Water = 0; r.Liquid = 0; r.WeighIn = 0; } if (r.Water != had) r.PoolChanged();
        r.WeighIn -= dt; if (r.WeighIn <= 0 && v.Asleep) { r.WeighIn = 1; VesselPhysics.WeighTanks(v); } // (awake it weighs its tanks every step)
    }

    /// <summary>A propellant tank's port lets the outside's air in when the pressure in the tank is under the outside's, and gas out when it is over what its walls hold: thin walls round a
    /// tank that is emptied by engines, and carried up out of the air and down again, need no more than that. (Filled, a tank had nothing over its liquid: a vacuum, that the air outside
    /// pushed its walls in on wherever it was thicker than they hold, 1.5 bar for plates: on Venus every rocket's tanks burst the second they stood there.)</summary>
    internal static void Relief(GasRoom r)
    {
        var air = Atmosphere.Outside(r.Valve); double bar = r.Bar; if (!air.IsVacuum && air.Gas > 0 && bar < air.Bar) r.LetIn(air, air.Bar); else if (bar > (air.IsVacuum ? 0 : air.Bar) + r.WeakRating) r.Settle();
    }

    /// <summary>Walls hold their rating with a margin (<see cref="Margin"/>): a little more pressure than they are rated for is let out by
    /// the valve (a relief valve, like any pressure vessel's); past the margin (a weaker block put in, the outside's pressure gone at once)
    /// the weakest wall breaks.</summary>
    public const double Margin = 1.05;
    static void Blowout(GasRoom r)
    {
        if (!r.HasWeak || r.Leaking || r.Cells == null) return; if (r.Envelope) { Balloons.Relief(r); return; }
        if (r.Propellant) Relief(r); double d = r.Bar - r.Outside, looked = r.LookedMol, held = r.LookedRating; r.LookedMol = r.Mol; r.LookedRating = r.WeakRating;
        // (a ship going up through thick air: nothing more in it, its walls as strong as they were, the outside's pressure falling: its valve keeps up)
        if (r.Valve.V != 0 && d > r.WeakRating && r.Mol <= looked * (1 + 1e-6) && r.WeakRating >= held - 1e-9) { r.Settle(); r.LookedMol = r.Mol; return; }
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
    /// <summary>Bench: the room tick's parts (Stopwatch ticks): 0 edits, 1 leaks, 2 heat, 3 the once-a-second look, 4 fills under way.</summary>
    public static readonly long[] TickProf = new long[5];
    /// <summary>The rooms of vessels that are gone (blown up, a crumb tidied away) go before anything is reckoned for them: they stand nowhere, and the weather of nowhere brought the game down.</summary>
    static void DropGone() { List<GasRoom> gone = null; foreach (var r in All.Values) if (r.Valve.V != 0 && r.Valve.Vessel == null) (gone ??= new()).Add(r); if (gone != null) foreach (var r in gone) Remove(r); }
    public static void Tick(double dt)
    {
        long p0 = System.Diagnostics.Stopwatch.GetTimestamp(); DropGone();
        LocalUpdates(); TickProf[0] += System.Diagnostics.Stopwatch.GetTimestamp() - p0;
        if (All.Count == 0 && jobs.Count == 0) return;
        if (legacy > 0) // old saves' tanks: found as rooms as soon as they are loaded (before their valves look for rooms of their own)
        {
            legacy = 0;
            foreach (var r in All.Values.ToArray())
                if (r.Legacy is { } lg) { if (r.Valve.Loaded && new BlockPos(false, lg.b, lg.f, lg.x1, lg.y1, lg.z1).Loaded) FromLegacy(r); else legacy++; }
        }
        foreach (var r in All.Values.ToArray())
            if (r.Leaking && r.Valve.Loaded && All.ContainsKey(r.Key)) { Leak(r, dt); if (All.ContainsKey(r.Key) && !Busy(r.Key) && Touched(r)) StartRefill(r); }
        if (parted.Count > 0) AgeParted(dt);
        long p1 = System.Diagnostics.Stopwatch.GetTimestamp(); TickProf[1] += p1 - p0;
        Heat(dt);
        long p2 = System.Diagnostics.Stopwatch.GetTimestamp(); TickProf[2] += p2 - p1;
        clock += dt;
        if (clock >= 1)
        {
            clock = 0;
            foreach (var r in All.Values.ToArray())
            {
                if (r.Valve.V != 0 && r.Valve.Vessel == null) { Remove(r); continue; } // its vessel is gone (broken up)
                if (!All.ContainsKey(r.Key) || !r.Valve.Loaded) continue;
                if (r.Legacy != null) continue;
                if (!Busy(r.Key) && (r.Cells == null || Touched(r))) StartRefill(r);
                if (!All.ContainsKey(r.Key) || r.Cells == null || r.Leaking) continue;
                if (r.Vent) r.Breathe(); // the outside's air, at the outside's pressure now
                if (r.Water > 1e-9) UpdateWeak(r); // (its pool's level moves; without one its weakest wall changes only with its walls, and the
                Blowout(r);                        //  fills and local updates look again then: a station's hall has 600,000 of them, a 20 ms hitch a second)
            }
        }
        long p3 = System.Diagnostics.Stopwatch.GetTimestamp(); TickProf[3] += p3 - p2;
        RunJobs(Budget); TickProf[4] += System.Diagnostics.Stopwatch.GetTimestamp() - p3;
    }

    // ---------- heat (a vessel's rooms) ----------
    /// <summary>Heat lost through a block of hull a kelvin (W/m^2 K): insulated hull, multi-layer blankets outside it.</summary>
    public static double HullU = .02;
    /// <summary>What space round a vessel is to its hull, on average over sunlight and shadow (K).</summary>
    public const double SpaceT = 150;
    /// <summary>The temperature round a room's walls: the outside air's, or space's.</summary>
    public static double OutsideT(BlockPos p) { var a = Atmosphere.Outside(p); return a.IsVacuum ? SpaceT : p.InCore ? a.T : Climate.At(p.Center).T; }
    static double heatClock;
    /// <summary>What a block of hull lets through (W a kelvin).</summary>
    internal static double HullLoss(in Atmosphere.Air air, double tOut) => air.IsVacuum ? HullU : 1 / (1 / (HullU + 1.5 * Math.Min(1, air.Bar / .01)) + 1 / WallHeat.Out(air, tOut)); // (blankets keep heat only in a vacuum)
    /// <summary>Every second, each room's heat: what was put in (electricity used inside it, water freezing) less what goes out through its walls.
    /// On a vessel through the walls that hold its air against the outside (<see cref="HullU"/> a block a kelvin in a vacuum; in air its blankets
    /// let more through, and the air outside takes it as it can). On a planet or a moon through every face of its walls, block by block, to the
    /// outside air or into the ground (<see cref="WallHeat"/>, looked at again every 20 s). Open to space, its air goes and it takes the heat its
    /// air takes as it goes (n R T). (A room on the planet was the outside air's temperature, whatever was in it.)</summary>
    static void Heat(double dt) { heatClock += dt; if (heatClock < 1) return; double step = heatClock; heatClock = 0; HeatStep(step); }
    /// <summary>One heat step of so many seconds for every room (tests: hours at once; it settles toward where it is going, never past it).</summary>
    public static void HeatStep(double secs)
    {
        foreach (var r in All.Values)
        {
            if (r.Cells is not { } c || r.Valve.V != 0 && r.Valve.Vessel == null) continue; if (r.Envelope && r.Valve.Vessel is { Asleep: false }) continue; double step = r.Envelope ? secs * TimeWarp.Rate : secs; // (a balloon under way: with its own steps, Balloons.Heat)
            double tOut = OutsideT(r.Valve), cap = r.HeatCap, ua, warmth; // (W/K, and W/K x K: where it is going is warmth / ua)
            if (r.Valve.V == 0)
            {
                if (r.SurveyedFill != c || !(Kinetics.Clock - r.Surveyed is >= 0 and < 20)) { if (WallHeat.Survey(r)) r.SurveyedFill = c; }
                if (double.IsNaN(r.Surveyed)) { r.Temp = tOut; r.HeatIn = r.HeaterIn = r.Cooled = 0; continue; } // (its walls not in loaded land yet: as before)
                ua = r.UAir + r.UGround; warmth = r.UAir * tOut + r.UGround * r.TGround;
            }
            else
            {
                double u = HullLoss(Atmosphere.Outside(r.Valve), tOut);
                ua = u * Math.Max(1, c.Barriers.Count); warmth = ua * tOut;
            }
            double put = (r.HeatIn - r.Cooled) / step, was = r.Temp, toward = ua > 1e-9 ? (warmth + put) / ua : 0, k = ua * step / cap;
            r.Temp = ua > 1e-9 ? toward + (was - toward) * Math.Exp(-k) : was + put * step / cap;
            r.HeatInW = r.HeatIn / step; r.HeaterInW = r.HeaterIn / step; r.CoolW = r.Cooled / step; r.HeatOutW = r.HeatInW - r.CoolW - (r.Temp - was) * cap / step; r.HeatIn = r.HeaterIn = r.Cooled = 0;
            // air going out (a hole, a vent, a pump) takes the work that pushed it out (n R T) from the room's heat, the walls' with the air's:
            // a hall of millions of cells with a hole for a minute cools a few thousandths of a degree, a small room emptied to space a lot. (It
            // was cooled to the outside's within minutes whatever its size: a station's hall open for a minute lost 21 C and its lake froze.)
            double mol = r.Mol, airOut = r.HeatMol > mol ? (r.HeatMol - mol) * 8.314 * r.Temp : 0; r.Temp -= airOut / cap; r.HeatMol = mol;
            r.AirOutW = airOut / step;
            r.Temp = Math.Clamp(r.Temp, 3, 2000);
        }
    }
    /// <summary>Electricity used inside a room turns to heat there (J).</summary>
    public static void AddHeat(BlockPos p, double joules, bool heater = false)
    {
        if (joules <= 0) return;
        var r = Around(p) ?? Of(p); if (r != null) { r.HeatIn += joules; if (heater) r.HeaterIn += joules; HeatAdded += joules; }
    }
    /// <summary>Heat put into rooms by machines in all (J; tests).</summary>
    public static double HeatAdded;
    /// <summary>Is there any room (machines' heat looks for one only then).</summary>
    public static bool Any => All.Count > 0;

    public static JsonArray Save()
    {
        var a = new JsonArray();
        static JsonArray P(BlockPos p) => p.V != 0 ? new() { p.B, p.F, p.X, p.Y, p.Z, p.V } : new() { p.B, p.F, p.X, p.Y, p.Z }; // a vessel's: its id last
        JsonObject One(GasRoom r, BlockPos at, bool waits) => new JsonObject { ["valve"] = P(at), ["start"] = P(waits ? at : r.Start), ["contents"] = r.C.ToJson(), ["filter"] = r.Filter, ["free"] = r.Free, ["waits"] = waits, ["leaking"] = r.Leaking, ["holes"] = r.Holes, ["water"] = r.Water, ["liquid"] = r.Holds > 0 ? DEFS[r.Holds].FullName : "", ["vent"] = r.Vent, ["reg"] = r.Regulate, ["reg_bar"] = r.RegBar, ["reg_o2"] = r.RegO2, ["vapour"] = r.Vapour, ["temp"] = r.Temp, ["joined"] = JoinedJson(r, P), ["hole_cells"] = HolesJson(r, P) };
        // what a hatch just closed between left in no room yet: with the valve whose room it will be (none: back in the room it came from)
        var back = new Dictionary<GasRoom, Contents>(); var apart = new List<(BlockPos at, GasRoom r)>();
        foreach (var pt in parted)
        {
            if (ValveOf(pt) is { } jv) { var w = new GasRoom { Valve = jv.Valve, Start = jv.Valve, Vapour = pt.Vapour, Temp = pt.From.Temp, Vent = jv.Vent, Regulate = jv.Regulate, RegBar = jv.RegBar, RegO2 = jv.RegO2 }; w.Write(pt.Gas.Clone()); w.SetFilter(jv.Filter); apart.Add((jv.Valve, w)); continue; }
            if (!back.TryGetValue(pt.From, out var sum)) back[pt.From] = sum = new Contents { T = pt.Gas.T }; for (int i = 0; i < sum.G.Length; i++) sum.G[i] += pt.Gas.G[i];
        }
        foreach (var r in All.Values) { var o = One(r, r.Valve, false); if (back.TryGetValue(r, out var more)) { var cc = r.C.Clone(); for (int i = 0; i < cc.G.Length; i++) cc.G[i] += more.G[i]; o["contents"] = cc.ToJson(); } a.Add(o); }
        // (a ship just undocked: its tanks and its cabin waited here to be found again, and a world saved that moment loaded them empty)
        foreach (var (at, r, _) in carried.Values) a.Add(One(r, at, true));
        foreach (var (at, r) in apart) if (!carried.ContainsKey(at.Key)) a.Add(One(r, at, true));
        return a;
    }
    static JsonArray HolesJson(GasRoom r, Func<BlockPos, JsonArray> P)
    {
        var a = new JsonArray(); if (!r.Leaking) return a;
        foreach (var h in r.HoleCells ?? r.LoadHoles ?? new()) a.Add(P(h));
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
        All.Clear(); failed.Clear(); jobs.Clear(); carried.Clear(); joined.Clear(); parted.Clear(); legacy = 0; localSeq = Seq;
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
                r.Regulate = (bool?)x["reg"] ?? false; r.RegBar = (double?)x["reg_bar"] ?? Regulator.Bar; r.RegO2 = (double?)x["reg_o2"] ?? Regulator.O2; r.Vapour = (double?)x["vapour"] ?? 0; r.Temp = (double?)x["temp"] ?? 293.15; r.TempKnown = x["temp"] != null;
                if (x["joined"] is JsonArray ja)
                    foreach (var jj in ja) { var jv = P(jj["valve"]); joined[jv.Key] = new Joined { Into = r.Key, Valve = jv, Filter = (int?)jj["filter"] ?? 0, Vent = (bool?)jj["vent"] ?? false, Regulate = (bool?)jj["reg"] ?? false, RegBar = (double?)jj["reg_bar"] ?? Regulator.Bar, RegO2 = (double?)jj["reg_o2"] ?? Regulator.O2 }; }
                if ((bool?)x["waits"] == true) { r.Leaking = false; string wl = (string)x["liquid"] ?? ""; if (wl.Length > 0 && GameAssets.BlockReg.Has(wl)) r.Liquid = GameAssets.BlockReg.Id(wl); carried[r.Key] = (r.Valve, r, null); continue; } // (for its valve's next room)
                if (r.Leaking) { r.LoadHoles = new(); if (x["hole_cells"] is JsonArray ha) foreach (var h in ha) r.LoadHoles.Add(P(h)); }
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
    /// <summary>The rooms of a vessel that is taken out of the world for good, with what was in them.</summary>
    public static void Drop(Vessel v) { foreach (var r in All.Values.Where(r => r.Valve.V == v.Id).ToList()) { All.Remove(r.Key); jobs.RemoveAll(j => j.Room == r); } jobs.RemoveAll(j => j.Valve.V == v.Id); foreach (long k in failed.Keys.ToList()) if (v.Ents.Values.Any(e => e.Pos.Key == k)) failed.Remove(k); Reindex(); }
    public static void Reset() { All.Clear(); failed.Clear(); jobs.Clear(); carried.Clear(); joined.Clear(); parted.Clear(); legacy = 0; localSeq = Seq; Reindex(); }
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
