using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// A sealed room (FLUIDS.md section 3): the space behind a Valve that air cannot leave, found by a flood fill from the valve through every
/// cell air can pass (up to <see cref="GasRoom.MaxCells"/>): its walls are airtight blocks, faces sealed by slabs, plates and closed doors
/// count (<see cref="Blocks.SealedFaces"/>). Any shape, blocks inside are fine (a cell with a block that lets air through counts half). It
/// holds <see cref="Contents"/>, and is what the machines inside breathe (<see cref="Atmosphere.At"/>): a habitat, a vacuum chamber, a
/// big tank, a Mars chamber are the same thing with different contents.
/// <list type="bullet">
/// <item>When it closes it holds the outside air that was in it (a vacuum if there is none).</item>
/// <item>Every wall block holds some pressure difference (<see cref="GasRooms.Rating"/>: tank blocks 20 bar, glass, windows and doors
/// 0.3, other airtight blocks 1.5). Only walls with something open behind them carry it; a thick wall of earth holds whatever it must.
/// Machines fill and empty it only within what its weakest wall holds; past that (the air outside changes, a weaker block goes in) that
/// block blows out.</item>
/// <item>A hole (a wall broken or opened) lets the gas leak out, or the air in, over seconds (choked flow through the hole); when the
/// pressure is the outside's the room is gone.</item>
/// <item>Another gas can go in once it is nearly empty (under 0.05 bar): the rest is let out (a purge).</item>
/// </list>
/// </summary>
public sealed class GasRoom : GasStore
{
    public const int MaxCells = 20000; public const double PurgeBar = .05, MaxRating = 200;
    /// <summary>The valve that formed it (its key is the room's key) and a cell inside where the flood fill starts.</summary>
    public BlockPos Valve, Start;
    int filter; Contents c = new();
    /// <summary>Room for gas (m^3).</summary>
    public double Free;
    /// <summary>What its weakest load-carrying wall holds (bar of difference) and where it is (none: dug into the ground).</summary>
    public double WeakRating = MaxRating; public BlockPos Weak; public bool HasWeak;
    /// <summary>Open somewhere: the gas goes out (or the air in) through Holes m^2 of holes.</summary>
    public bool Leaking; public int Holes;
    internal GasRooms.Fill Cells;   // null until filled (after loading)
    internal GasRooms.Box Box; internal long Seen;
    internal (int b, int f, int x0, int y0, int z0, int x1, int y1, int z1)? Legacy; // an old save's cuboid tank until it is loaded
    public override long Key => Valve.Key;
    public override Contents C => c;
    public override void Write(Contents n) => c = n;
    public override double Volume => Math.Max(Free, .5);
    public override int Filter => filter;
    public void SetFilter(int f) => filter = f;
    /// <summary>Pressure outside the walls (bar).</summary>
    public double Outside => Atmosphere.Outside(Valve).Bar;
    public override double MaxBar => Leaking ? Outside : Outside + WeakRating;
    public override double MinBar => Leaking ? 0 : Math.Max(0, Outside - WeakRating);
    public override bool Empty => Mol <= 1e-9 || Bar < PurgeBar;
    /// <summary>A cell of it, or one of its walls (the valve's room).</summary>
    public bool Contains(BlockPos p) => Cells != null ? Cells.Keys.Contains(p.Key) || Cells.Walls.ContainsKey(p.Key) : p.Key == Valve.Key;
    /// <summary>Inside it: a cell of it, or a block with only the room around it.</summary>
    public bool Inside(BlockPos p) => Cells != null && (Cells.Keys.Contains(p.Key) || Cells.Inner.Contains(p.Key));
    public int CellCount => Cells?.List.Count ?? 0;
    public string Describe()
    {
        string what = Mol <= 1e-9 || Gas == 0 ? "VACUUM" : $"{What} ({Mol:0} MOL)";
        string weak = HasWeak ? $"WEAKEST WALL {DEFS[Weak.Id]?.Name.ToUpperInvariant() ?? "?"} HOLDS {WeakRating:0.0##} BAR" : "WALLS HOLD ANY PRESSURE";
        if (Leaking) return $"ROOM LEAKING ({Holes} M2 OF HOLES)  {what}  {Bar:0.000} BAR  OUTSIDE {Outside:0.000} BAR";
        return $"ROOM {Free:0} M3  {what}  {Bar:0.000} BAR ({MinBar:0.00}..{MaxBar:0.00})  OUTSIDE {Outside:0.000} BAR  {weak}  TAKES {(Filter == 0 ? "ANY GAS" : CubePlanet.Gas.Name(Filter).ToUpperInvariant())}";
    }
}

public static class GasRooms
{
    public static readonly Dictionary<long, GasRoom> All = new();
    /// <summary>Goes up when a room forms, changes shape, opens or closes, or is loaded.</summary>
    public static int Ver;
    public static bool IsValve(int id) => BEH[id] is GasRoomValveBehavior;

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
    /// <summary>A block or its state changed (BlockAccess.SetCell, BlockStates.Set).</summary>
    public static void Edited(int b, int f, int x, int y, int z) { lock (editLock) { ring[seq & 8191] = (b, f, x, y, z); seq++; } }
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
        public void Barrier(BlockPos p, double r) { if (r < Weakest || !HasWeak) { Weakest = Math.Min(r, Weakest); Weak = p; HasWeak = true; } }
        public bool Has(Func<int, bool> kind) { foreach (var w in Walls.Values) if (kind(w.Id)) return true; return false; }
    }
    static int Mask(BlockPos p, int id) => id != 0 && AIRT[id] ? SealedFaces(id, p.State) : 0;
    /// <summary>Air can be in this cell (some face of it is not sealed).</summary>
    public static bool Passable(BlockPos p) => !p.Core && Mask(p, p.Id) != 63;

    /// <summary>Every cell air reaches from start (without crossing a sealed face), the walls around them and what they hold; all at once.</summary>
    internal static Fill Flood(BlockPos start) { var fl = new Fill(); var it = FloodSteps(fl, start); while (it.MoveNext()) { } return fl; }
    /// <summary>The flood fill a piece at a time: it stops after every <see cref="Slice"/> cells (or walls) looked at, until fl is done.</summary>
    internal static IEnumerator<bool> FloodSteps(Fill fl, BlockPos start)
    {
        var q = new Queue<BlockPos>(); var box = new Box { B = start.B, F = start.F, X0 = start.X, Y0 = start.Y, Z0 = start.Z, X1 = start.X, Y1 = start.Y, Z1 = start.Z, Set = true };
        fl.Box = box;
        if (!Passable(start)) { fl.State = 1; yield break; }
        q.Enqueue(start); fl.Keys.Add(start.Key); fl.List.Add(start);
        int work = 0;
        while (q.Count > 0)
        {
            if (++work % Slice == 0) { fl.Box = box; yield return false; }
            var a = q.Dequeue(); int ida = a.Id, ma = Mask(a, ida);
            fl.Free += ida == 0 ? 1 : .5;
            if (a.B != box.B || a.F != box.F) box.Wide = true;
            else { box.X0 = Math.Min(box.X0, a.X); box.X1 = Math.Max(box.X1, a.X); box.Y0 = Math.Min(box.Y0, a.Y); box.Y1 = Math.Max(box.Y1, a.Y); box.Z0 = Math.Min(box.Z0, a.Z); box.Z1 = Math.Max(box.Z1, a.Z); }
            for (int d = 0; d < 6; d++)
            {
                if (!a.TryOffset(DX[d], DY[d], DZ[d], out var b)) { fl.State = 1; fl.Box = box; yield break; } // the edge of the world
                if (fl.Keys.Contains(b.Key)) continue;
                if (b.Core) { fl.Walls.TryAdd(b.Key, b); continue; } // the core: solid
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
            if (w.Core || fl.Keys.Contains(w.Key) || Mask(w, w.Id) != 63) continue;
            bool loaded = false;
            for (int d = 0; d < 6 && !loaded; d++)
            {
                if (!w.TryOffset(DX[d], DY[d], DZ[d], out var n)) { loaded = true; break; }
                if (n.Core || fl.Keys.Contains(n.Key)) continue;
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
        foreach (var r in All.Values)
        {
            if (r.Cells == null) { wl[r.Valve.Key] = r; continue; }
            foreach (var k in r.Cells.Keys) ins[k] = r; foreach (var k in r.Cells.Inner) ins[k] = r; foreach (var k in r.Cells.Walls.Keys) wl.TryAdd(k, r);
        }
        inside = ins; walls = wl; Ver++;
    }
    /// <summary>The room this block is part of: a wall of it (its valve) or inside it.</summary>
    public static GasRoom Of(BlockPos p) => walls.GetValueOrDefault(p.Key) ?? inside.GetValueOrDefault(p.Key);
    /// <summary>The room this block is inside of (not its walls), if any.</summary>
    public static GasRoom Around(BlockPos p) => inside.Count == 0 ? null : inside.GetValueOrDefault(p.Key);

    static void Apply(GasRoom r, Fill fl)
    {
        r.Cells = fl; r.Free = fl.Free; r.Box = fl.Box; r.Leaking = false; r.Holes = 0;
        r.WeakRating = fl.HasWeak ? fl.Weakest : GasRoom.MaxRating; r.Weak = fl.Weak; r.HasWeak = fl.HasWeak;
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
    static bool Usable(Fill fl) => fl.State == 0 && !fl.Has(Tanks.IsValve); // closed, and not a liquid tank
    static IEnumerable<BlockPos> Sides(BlockPos valve)
    {
        for (int d = 0; d < 6; d++) if (valve.TryOffset(DX[d], DY[d], DZ[d], out var s) && Passable(s) && !inside.ContainsKey(s.Key)) yield return s;
    }
    static GasRoom Create(BlockPos valve, BlockPos start, Fill fl, long s0)
    {
        var r = new GasRoom { Valve = valve, Start = start, Seen = s0 }; Apply(r, fl);
        var air = Atmosphere.Outside(valve);
        if (!air.IsVacuum && air.Gas > 0) r.Set(air.Gas, r.MolAt(air.Bar), air.Comp);
        failed.Remove(valve.Key); jobs.RemoveAll(j => j.Room == null && j.Valve.Key == valve.Key); All[r.Key] = r; Reindex(); return r;
    }

    /// <summary>Forms a room behind a valve now: on one of its sides, a closed space (no liquid tank valve in its walls: that is a liquid
    /// tank). It starts with the outside's gas at the outside's pressure.</summary>
    public static GasRoom Form(BlockPos valve)
    {
        if (valve.Core || !valve.Loaded) return null;
        var old = Of(valve); if (old != null) return old;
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
        if (valve.Core || !valve.Loaded || Of(valve) != null || Busy(valve.Key)) return;
        if (failed.TryGetValue(valve.Key, out var fd) && !EditedIn(fd.seen, fd.box)) return;
        var j = new Job { Valve = valve, Seq0 = Seq };
        foreach (var s in Sides(valve)) { var fl = new Fill(); j.Parts.Add((s, fl, FloodSteps(fl, s))); }
        if (j.Parts.Count == 0) { failed[valve.Key] = (j.Seq0, new Box { B = valve.B, F = valve.F, X0 = valve.X, Y0 = valve.Y, Z0 = valve.Z, X1 = valve.X, Y1 = valve.Y, Z1 = valve.Z, Set = true }); return; }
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
        if (fl.State == 0) { Apply(r, fl); Reindex(); Blowout(r); return; }
        if (r.Cells == null) { Remove(r); return; } // loaded, and open already
        // open: the walls that are gone are its holes (1 m^2 each)
        int holes = 0; foreach (var w in r.Cells.Walls.Values) if (Passable(w)) holes++;
        bool was = r.Leaking; r.Leaking = true; r.Holes = Math.Max(1, holes); r.Box = Join(r.Box, fl.Box);
        if (!was) Ver++;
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
                    if (Usable(fl) && !inside.ContainsKey(start.Key) && Of(j.Valve) == null) { jobs.Remove(j); Create(j.Valve, start, fl, j.Seq0); break; }
                    if (j.Parts.Count == 0) { jobs.Remove(j); failed[j.Valve.Key] = (j.Seq0, j.Seen); }
                }
                if (budget <= 0) break;
            }
        }
    }
    static Box Join(Box a, Box b)
    {
        if (!a.Set) return b; if (!b.Set) return a;
        if (a.B != b.B || a.F != b.F) { a.Wide = true; return a; }
        return new Box { B = a.B, F = a.F, X0 = Math.Min(a.X0, b.X0), Y0 = Math.Min(a.Y0, b.Y0), Z0 = Math.Min(a.Z0, b.Z0), X1 = Math.Max(a.X1, b.X1), Y1 = Math.Max(a.Y1, b.Y1), Z1 = Math.Max(a.Z1, b.Z1), Wide = a.Wide || b.Wide, Set = true };
    }

    static void Remove(GasRoom r) { All.Remove(r.Key); failed.Remove(r.Key); jobs.RemoveAll(j => j.Room == r); Reindex(); }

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

    /// <summary>A pressure difference past what the weakest wall holds breaks it.</summary>
    static void Blowout(GasRoom r)
    {
        if (!r.HasWeak || r.Leaking || r.Cells == null) return;
        double d = r.Bar - r.Outside; if (Math.Abs(d) <= r.WeakRating * 1.0001 + 1e-9) return;
        var p = r.Weak; int id = p.Id; if (id == 0) return;
        string name = DEFS[id]?.Name ?? "a wall";
        p.Set(0); BlockActions.NotifyNeighbors(p); BlowOuts++;
        UI.Note($"{name} blew {(d > 0 ? "out" : "in")}: {Math.Abs(d):0.00} bar across it, it holds {r.WeakRating:0.0##}", 3);
        if (!Busy(r.Key)) StartRefill(r);
    }
    /// <summary>Walls that blew out (tests).</summary>
    public static int BlowOuts;

    static double clock;
    /// <summary>Every step open rooms leak (and look again at once after an edit: a hole plugged); once a second the others fill again
    /// after an edit near them and blow out a wall past its rating. Then the flood fills under way go on a piece.</summary>
    public static void Tick(double dt)
    {
        if (All.Count == 0 && jobs.Count == 0) return;
        foreach (var r in All.Values.ToArray())
            if (r.Leaking && r.Valve.Loaded && All.ContainsKey(r.Key)) { Leak(r, dt); if (All.ContainsKey(r.Key) && !Busy(r.Key) && EditedIn(r.Seen, r.Box)) StartRefill(r); }
        clock += dt;
        if (clock >= 1)
        {
            clock = 0;
            foreach (var r in All.Values.ToArray())
            {
                if (!All.ContainsKey(r.Key) || !r.Valve.Loaded) continue;
                if (r.Legacy is { } lg) { if (new BlockPos(false, lg.b, lg.f, lg.x1, lg.y1, lg.z1).Loaded) FromLegacy(r); continue; }
                if (!Busy(r.Key) && (r.Cells == null || EditedIn(r.Seen, r.Box))) StartRefill(r);
                if (All.ContainsKey(r.Key)) Blowout(r);
            }
        }
        RunJobs(Budget);
    }

    public static JsonArray Save()
    {
        var a = new JsonArray();
        static JsonArray P(BlockPos p) => new() { p.B, p.F, p.X, p.Y, p.Z };
        foreach (var r in All.Values) a.Add(new JsonObject { ["valve"] = P(r.Valve), ["start"] = P(r.Start), ["contents"] = r.C.ToJson(), ["filter"] = r.Filter, ["free"] = r.Free, ["leaking"] = r.Leaking, ["holes"] = r.Holes });
        return a;
    }
    public static void Load(JsonNode n)
    {
        All.Clear(); failed.Clear(); jobs.Clear();
        if (n is JsonArray a)
            foreach (var x in a)
            {
                static BlockPos P(JsonNode j) => new(false, (int)j[0], (int)j[1], (int)j[2], (int)j[3], (int)j[4]);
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
                All[r.Key] = r;
            }
        Reindex();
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
    public static void Reset() { All.Clear(); failed.Clear(); jobs.Clear(); Reindex(); }
}

/// <summary>Valve: in a room's wall it is where gas pipes, machines and compressors connect to the room; forms the room (right after
/// placing, then every second). Right click: which gas it takes. The HUD shows the room.</summary>
public sealed class GasRoomValveBehavior : BlockBehavior
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override bool Usable => true;
    public override bool OnUse(BlockPos p, int id, int state)
    {
        var r = GasRooms.Of(p) ?? GasRooms.Form(p);
        if (r == null) { UI.Note($"No room: the valve must be in a wall of a closed room (up to {GasRoom.MaxCells} m3) walled with airtight blocks, without liquid tank valves", 3); return true; }
        int f = (r.Filter + 1) % Gas.Names.Length; r.SetFilter(f);
        UI.Note(f == 0 ? "Room: takes any gas" : $"Room: takes only {Gas.Name(f)}", 1.5); return true;
    }
    public override void OnTick(BlockEntity e, double dt)
    {
        double c = e.Num("form_t") - dt; if (c > 0) { e.SetNum("form_t", c); return; }
        e.SetNum("form_t", 1); GasRooms.Request(e.Pos);
    }
    public override string Describe(BlockEntity e) => GasRooms.Of(e.Pos)?.Describe() ?? "NO ROOM: PUT ME IN A WALL OF A CLOSED ROOM (AIRTIGHT BLOCKS)";
}
