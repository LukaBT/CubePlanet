namespace CubePlanet;

/// <summary>
/// Light aboard a vessel, baked into its mesh per face (from the empty cell in front of it):
/// - <b>outside</b> (not in a sealed room): lit as the world is, by the real sun (with the vessels' shadows and the planet's: the shader's
///   eclipse test) and the sky; shade word 108 (0.9, the old value) and the block light in its top 4 bits;
/// - <b>inside a sealed room</b> (GasRooms.Around): no sky light from outside; in a ring's hall the faces open up to its sky (sky panels,
///   sun strips: BlockDefinition.RingSky) are lit by the ring's day (<see cref="RingDay"/>), a little round the edges of a roof; shade word
///   120..174 (1.0 + 0.45 x how open). Its sky's own faces glow with its day: 177.
/// - <b>block light</b>: blocks with a "light_level" (Sea Lantern, Ceiling Light, Street Light, lava) and lit lamps (LampBehavior) give level L
///   at themselves, one less a block through cells light passes (air, or not opaque and not airtight), as the planet's lamps do.
/// The shader (terrain.frag, flag 128 on a vessel's vertices) picks the lighting from the shade word.
/// </summary>
public static class VesselLight
{
    public const int Reach = 15, Exterior = 108, InteriorBase = 120, InteriorSpan = 54, SkyGlow = 177;
    public const int FlagVessel = 128;
    public sealed class Data
    {
        /// <summary>Cells giving off light (block light level), by chunk for the edits' look round.</summary>
        public readonly Dictionary<(int x, int y, int z), int> Emit = new();
        public readonly Dictionary<long, HashSet<(int x, int y, int z)>> EmitByChunk = new();
        /// <summary>Lit lamps (LampBehavior) aboard: their level.</summary>
        public readonly Dictionary<(int x, int y, int z), int> Lamps = new();
        /// <summary>Block light: a chunk's 4096 levels.</summary>
        public readonly Dictionary<long, byte[]> Field = new();
        /// <summary>A ring's columns: open to its sky from layer lo up to (not with) hi.</summary>
        public readonly Dictionary<(int x, int z), (int lo, int hi)> SkyCols = new();
        public bool Built;
    }
    static Data D(Vessel v) => v.Light ??= new Data();

    /// <summary>Light passes the cell (block light and a ring's sky): the same rule as the planet's (<see cref="BlockLight.Pass"/>: air,
    /// glass, a block neither opaque nor airtight; plates and walls stop it).</summary>
    public static bool Pass(int id) => BlockLight.Pass(id);
    /// <summary>A vessel's block light field as the shared flood (<see cref="BlockLight.Spread"/>) sees it; the cells it changes noted.</summary>
    readonly struct Field : ILightCells<(int x, int y, int z)>
    {
        readonly Vessel v; readonly Data d; readonly List<(int x, int y, int z)> changed;
        public Field(Vessel v, Data d, List<(int x, int y, int z)> changed) { this.v = v; this.d = d; this.changed = changed; }
        public bool Ok(in (int x, int y, int z) c) => true;
        public (int x, int y, int z) Next(in (int x, int y, int z) c, int face) => (v.Wrap(c.x + DX[face]), c.y + DY[face], c.z + DZ[face]);
        public bool Pass(in (int x, int y, int z) c) => VesselLight.Pass(v.Get(c.x, c.y, c.z));
        public int Get(in (int x, int y, int z) c) => VesselLight.Get(d, c.x, c.y, c.z);
        public void Set(in (int x, int y, int z) c, int level) { Put(d, c.x, c.y, c.z, level); changed?.Add(c); }
    }

    // ---------- block light ----------
    /// <summary>The block light (0..15) at a cell.</summary>
    public static int Level(Vessel v, int x, int y, int z)
    {
        var d = v.Light; if (d == null || d.Field.Count == 0) return 0; x = v.Wrap(x);
        return d.Field.TryGetValue(Vessel.CellKey(x >> 4, y >> 4, z >> 4), out var f) ? f[VesselChunk.Index(x, y, z)] : 0;
    }
    static int Get(Data d, int x, int y, int z) => d.Field.TryGetValue(Vessel.CellKey(x >> 4, y >> 4, z >> 4), out var f) ? f[VesselChunk.Index(x, y, z)] : 0;
    static void Put(Data d, int x, int y, int z, int l)
    {
        long k = Vessel.CellKey(x >> 4, y >> 4, z >> 4);
        if (!d.Field.TryGetValue(k, out var f)) { if (l == 0) return; d.Field[k] = f = new byte[4096]; }
        f[VesselChunk.Index(x, y, z)] = (byte)l;
    }
    static void AddEmit(Data d, (int x, int y, int z) c, int l)
    {
        if (l <= 0) { RemoveEmit(d, c); return; }
        d.Emit[c] = l; long k = Vessel.CellKey(c.x >> 4, c.y >> 4, c.z >> 4);
        if (!d.EmitByChunk.TryGetValue(k, out var s)) d.EmitByChunk[k] = s = new(); s.Add(c);
    }
    static void RemoveEmit(Data d, (int x, int y, int z) c)
    {
        if (!d.Emit.Remove(c)) return; long k = Vessel.CellKey(c.x >> 4, c.y >> 4, c.z >> 4);
        if (d.EmitByChunk.TryGetValue(k, out var s)) { s.Remove(c); if (s.Count == 0) d.EmitByChunk.Remove(k); }
    }
    static int EmitOf(Vessel v, Data d, (int x, int y, int z) c) => Math.Max(LIGHTL[v.Get(c.x, c.y, c.z)], d.Lamps.TryGetValue(c, out int l) ? l : 0);

    /// <summary>Everything lit from its emitters (before the first mesh: the whole vessel; a ring station's town in a fraction of a second).</summary>
    public static void Build(Vessel v)
    {
        var d = D(v); d.Field.Clear(); d.Emit.Clear(); d.EmitByChunk.Clear(); d.SkyCols.Clear();
        foreach (var (x, y, z, id, _) in v.Made()) if (LIGHTL[id] > 0) AddEmit(d, (x, y, z), LIGHTL[id]);
        foreach (var (c, l) in d.Lamps) AddEmit(d, c, Math.Max(l, d.Emit.TryGetValue(c, out int e) ? e : 0));
        // each emitter's level at itself, then spread (BlockLight: the same flood as the planet's): max of (L - steps) through cells light passes
        var q = new Queue<(int x, int y, int z)>();
        foreach (var (c, l) in d.Emit) if (Get(d, c.x, c.y, c.z) < l) { Put(d, c.x, c.y, c.z, l); q.Enqueue(c); }
        var fl = new Field(v, d, null); BlockLight.Spread(ref fl, q);
        d.Built = true;
    }

    /// <summary>A cell of v changed (Vessel.Set): the light round it is worked out again where it could have changed, and the mesh there
    /// marked to be made again (in the background, a few sections a frame: <see cref="VesselMesh"/>).</summary>
    public static void Changed(Vessel v, int x, int y, int z, int old, int id)
    {
        var d = v.Light; if (d == null || old == id) return;
        bool passWas = Pass(old), passNow = Pass(id);
        if (v.InRing(x) && (passWas != passNow || RINGSKY[old] != RINGSKY[id]))
        {   // its column's opening to the ring's sky: the faces up to 3 columns round it, in the layers where the open part's bottom or top
            // moved (water spreading over the ground moves its column's bottom a cell: before, all the way up was made again for every
            // water cell that moved, 27 sections, 6,800 in a 10 s spill)
            bool had = d.SkyCols.TryGetValue((x, z), out var was); d.SkyCols.Remove((x, z));
            var now = ColOf(v, v.Wrap(x), z);
            if (d.Built && (!had || was != now))
            {
                int y0 = 0, y1 = v.Ring.T - 1;
                if (had && was.hi == now.hi && was.lo != int.MaxValue && now.lo != int.MaxValue) { y0 = Math.Max(0, Math.Min(Math.Min(was.lo, now.lo), y) - 1); y1 = Math.Min(v.Ring.T - 1, Math.Max(Math.Max(was.lo, now.lo), y) + 1); }
                for (int cx = (x - 4) >> 4; cx <= (x + 4) >> 4; cx++) for (int cz = (z - 4) >> 4; cz <= (z + 4) >> 4; cz++) for (int cy = y0 >> 4; cy <= y1 >> 4; cy++) v.LightDirty.Add(Vessel.CellKey(v.Wrap(cx * 16) >> 4, cy, cz));
                MarkSky++;
            }
        }
        if (!d.Built) return;
        bool emits = LIGHTL[old] > 0 || LIGHTL[id] > 0 || d.Lamps.ContainsKey((x, y, z));
        if (!emits && passWas == passNow) return;
        if (emits) AddEmit(d, (x, y, z), EmitOf(v, d, (x, y, z)));
        Relight(v, d, x, y, z);
    }
    /// <summary>A lamp aboard lit (level) or out (0).</summary>
    /// <summary>The light a lamp there gives now (0: none, or out).</summary>
    public static int LampAt(BlockPos p) => p.Vessel is { Light: { } d } && d.Lamps.TryGetValue((p.X, p.Y, p.Z), out int l) ? l : 0;
    public static void SetLamp(BlockPos p, int level)
    {
        if (p.Vessel is not { } v) return; var d = D(v); var c = (p.X, p.Y, p.Z);
        int was = d.Lamps.TryGetValue(c, out int l) ? l : 0; if (was == level) return;
        if (level > 0) d.Lamps[c] = level; else d.Lamps.Remove(c);
        if (!d.Built) return;
        AddEmit(d, c, EmitOf(v, d, c)); Relight(v, d, p.X, p.Y, p.Z);
    }
    /// <summary>
    /// The block light after cell (x, y, z) changed (its block, or what it gives off), worked out where it changes and nowhere else: the
    /// light that came through or from the cell is taken away outward as far as it reached (a neighbour as bright or brighter is lit some
    /// other way: it is kept, and spreads again), then the cell's own light and its neighbours' spread back in. The same light as lighting it
    /// all again (VesselLightTest checks it), for a few hundred cells: the old way cleared the 31 x 31 x 31 cells round the change and
    /// flooded every emitter within 30 blocks again, 10 ms a block placed on the ring's lit street.
    /// </summary>
    /// <summary>Light spread again round an edit, and its time (Stopwatch ticks; the benches).</summary>
    public static long Relights, RelightTicks;
    static void Relight(Vessel v, Data d, int x, int y, int z)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); try { RelightNow(v, d, x, y, z); } finally { Relights++; RelightTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0; }
    }
    static void RelightNow(Vessel v, Data d, int x, int y, int z)
    {
        x = v.Wrap(x);
        var rem = new Queue<(int x, int y, int z, int l)>(); var add = new Queue<(int x, int y, int z)>(); var changed = new List<(int x, int y, int z)>();
        void Set(int px, int py, int pz, int l) { if (Get(d, px, py, pz) != l) { Put(d, px, py, pz, l); changed.Add((px, py, pz)); } }
        int l0 = Get(d, x, y, z);
        if (l0 > 0) { Set(x, y, z, 0); rem.Enqueue((x, y, z, l0)); }
        while (rem.Count > 0)
        {
            var (px, py, pz, lv) = rem.Dequeue();
            for (int k = 0; k < 6; k++)
            {
                int nx = v.Wrap(px + DX[k]), ny = py + DY[k], nz = pz + DZ[k], ln = Get(d, nx, ny, nz); if (ln == 0) continue;
                if (ln < lv)
                {   // lit from here: dark, and on outward (an emitter keeps its own light and spreads it again)
                    Set(nx, ny, nz, 0); rem.Enqueue((nx, ny, nz, ln));
                    if (d.Emit.TryGetValue((nx, ny, nz), out int en)) { Set(nx, ny, nz, en); add.Enqueue((nx, ny, nz)); }
                }
                else add.Enqueue((nx, ny, nz)); // lit some other way: it spreads into what went dark
            }
        }
        if (d.Emit.TryGetValue((x, y, z), out int e0) && e0 > Get(d, x, y, z)) { Set(x, y, z, e0); add.Enqueue((x, y, z)); }
        if (Pass(v.Get(x, y, z))) for (int k = 0; k < 6; k++) { int nx = v.Wrap(x + DX[k]), ny = y + DY[k], nz = z + DZ[k]; if (Get(d, nx, ny, nz) > 1) add.Enqueue((nx, ny, nz)); }
        var fl = new Field(v, d, changed); BlockLight.Spread(ref fl, add); // (the cells it lights noted: their mesh made again)
        // the mesh where a level changed (the faces in front of a cell are its neighbours')
        MarkSpread += changed.Count;
        foreach (var (lx, ly, lz) in changed)
        {
            Mark(v, lx >> 4, ly >> 4, lz >> 4);
            for (int k = 0; k < 6; k++) Mark(v, v.Wrap(lx + DX[k]) >> 4, (ly + DY[k]) >> 4, (lz + DZ[k]) >> 4);
        }
    }
    /// <summary>x1 - x0 round a ring (the shorter way).</summary>
    static int Dx(Vessel v, int x1, int x0)
    {
        int d = x1 - x0; if (!v.InRing(x0) || v.Ring == null) return d; int n = v.Ring.N;
        d %= n; if (d > n / 2) d -= n; if (d < -n / 2) d += n; return d;
    }

    // ---------- a ring's sky ----------
    const int SkyM = 4, CtxW = 16 + 2 * SkyM;
    // (each thread its own: sections are made side by side)
    [ThreadStatic] static Vessel ctxV; [ThreadStatic] static int ctxX0, ctxZ0; [ThreadStatic] static (int lo, int hi)[] ctxCol; [ThreadStatic] static bool[] ctxHave;
    /// <summary>While a mesh section is made: its columns (and 4 round it) kept at hand.</summary>
    public static void BeginSection(Vessel v, int cx, int cz) { ctxV = v; ctxX0 = cx * 16 - SkyM; ctxZ0 = cz * 16 - SkyM; ctxCol ??= new (int, int)[CtxW * CtxW]; if (ctxHave == null) ctxHave = new bool[CtxW * CtxW]; else Array.Clear(ctxHave); }
    public static void EndSection() => ctxV = null;
    static (int lo, int hi) Col(Vessel v, int x, int z)
    {
        int ix = x - ctxX0, iz = z - ctxZ0;
        if (ctxV == v && ix >= 0 && ix < CtxW && iz >= 0 && iz < CtxW)
        {
            int i = iz * CtxW + ix; if (ctxHave[i]) return ctxCol[i];
            ctxHave[i] = true; return ctxCol[i] = ColOf(v, v.Wrap(x), z);
        }
        return ColOf(v, v.Wrap(x), z);
    }
    static (int lo, int hi) ColOf(Vessel v, int x, int z)
    {
        var d = D(v); lock (d.SkyCols) if (d.SkyCols.TryGetValue((x, z), out var r)) return r;
        var col = MakeCol(v, x, z); lock (d.SkyCols) d.SkyCols[(x, z)] = col; return col;
    }
    static (int lo, int hi) MakeCol(Vessel v, int x, int z)
    {
        int T = v.Ring?.T ?? 0, hi = 0, lo = 1; bool found = false;
        if (v.Ring != null && z >= 0 && z < v.Ring.W)
            for (int y = T - 1; y >= 0; y--)
            {
                int id = v.Get(x, y, z);
                if (!found) { if (RINGSKY[id]) { found = true; hi = lo = y; } continue; }
                if (Pass(id)) lo = y; else break;
            }
        return found ? (lo, hi) : (int.MaxValue, int.MinValue);
    }
    static bool Open(Vessel v, int x, int y, int z) { var (lo, hi) = Col(v, x, z); return y >= lo && y < hi; }
    /// <summary>How open a ring's cell is to its sky (0..1): 1 with the sky straight up its column; round a roof's or a wall's edge less, a
    /// quarter less a column out to 3 (as the planet's sky light spreads under an overhang).</summary>
    public static double Sky(Vessel v, int x, int y, int z)
    {
        if (!v.InRing(x) || y < 0 || y >= v.Ring.T) return 0;
        if (Open(v, x, y, z)) return 1;
        for (int r = 1; r <= 3; r++)
            for (int a = -r; a <= r; a++)
                for (int b = -r; b <= r; b++)
                    if (Math.Max(Math.Abs(a), Math.Abs(b)) == r && Open(v, x + a, y, z + b)) return 1 - .25 * r;
        return 0;
    }

    // ---------- inside or out ----------
    /// <summary>Cell (x, y, z) of v is inside: under a ring's sky (its hall, the houses in it), or in a sealed room. (Not a cell beside one: a
    /// floor plate's cell is in its room, the plate sealing only its bottom, and the space under the hull beside it was taken for inside.)</summary>
    /// <summary>Is local point l of v in its ring's hall: in its band, under the ring's sky or in a sealed room (the faces there are lit
    /// inside)? From there no outside face is in sight near by (Shadows: the ships' shadows are left out).</summary>
    public static bool InRingHall(Vessel v, V3 l) => v.Ring is { Hull: false } && v.RingCellAt(l, out int x, out int y, out int z, out _) && Inside(v, x, y, z);
    public static bool Inside(Vessel v, int x, int y, int z)
    {
        if (v.InRing(x) && y >= 0 && y < v.Ring.T && y < Col(v, x, z).hi) return true; // a ring's hall under its sky (a closed house in its town too; opened to space, still under it)
        if (GasRooms.All.Count == 0 || !v.Listed) return false;
        return GasRooms.Around(v.At(v.Wrap(x), y, z)) is { } r && !Tank(r);
    }
    /// <summary>A chunk's section to be made again for its light; round a hull's straight cells the skin beside them too (its cells are the ring's: they take their light from the room inside).</summary>
    static void Mark(Vessel v, int cx, int cy, int cz)
    {
        v.LightDirty.Add(Vessel.CellKey(cx, cy, cz)); if (v.Ring is not { Hull: true } r || v.InRing(cx * 16)) return;
        int z0 = (int)Math.Floor(cy * 16 - r.Z0) - 2, z1 = z0 + 20; if (z1 < 0 || z0 >= r.W) return; for (int a = Vessel.RX >> 4; a <= (Vessel.RX + r.N - 1) >> 4; a++) for (int k = Math.Max(z0, 0) >> 4; k <= Math.Min(z1, r.W - 1) >> 4; k++) v.LightDirty.Add(Vessel.CellKey(a, 0, k));
    }
    static readonly (int i, int k)[] Beside = { (0, 0), (0, 1), (0, -1), (1, 0), (-1, 0), (1, 1), (-1, 1), (1, -1), (-1, -1), (0, 2), (0, -2), (2, 0), (-2, 0) };
    /// <summary>The shade word of a face whose front is cell (x, y, z) (a block's own cell for its inner faces): see the class summary.</summary>
    public static ushort Shade(Vessel v, int x, int y, int z, bool sky = false)
    {
        if (v.Ring is { Hull: true } hull && v.InRing(x) && y >= 1 && (y >= hull.T || !Inside(v, x, y, z)))
        {   // inward past a hull's skin: the ship's own straight cells begin there (looked for among the skin's, there was nothing, no room: the panels round a closed cabin shone in the daylight outside)
            // (behind a deck's edge or a chest: the free place nearest beside it)
            for (int n = 0; n < Beside.Length; n++) for (double deep = .4; deep < 2.5; deep += .4)
                { V3 l = v.Point(x + .5 + Beside[n].i, Math.Min(y, hull.T) + deep / hull.Th, z + .5 + Beside[n].k); int cx = (int)Math.Floor(l.X), cy = (int)Math.Floor(l.Y), cz = (int)Math.Floor(l.Z); if (Pass(v.Get(cx, cy, cz)) && Inside(v, cx, cy, cz)) return Shade(v, cx, cy, cz, sky); }
        }
        if (v.Ring is { Hull: true } && !v.InRing(x) && !Inside(v, x, y, z) && v.CutBySkin(x, y, z))
        {   // a corner cell the skin cuts is none of the room's: as the cell beside it, inward (the rims of the decks shone in the daylight)
            V3 ax = v.Ring.ToVessel(v.Ring.Cx, v.Ring.Cy, 0); int ix = Math.Sign(Math.Floor(ax.X) - x), iz = Math.Sign(Math.Floor(ax.Z) - z);
            foreach (var (a, b) in new[] { (ix, 0), (0, iz), (ix, iz) }) if ((a != 0 || b != 0) && Pass(v.Get(x + a, y, z + b)) && Inside(v, x + a, y, z + b)) return Shade(v, x + a, y, z + b, sky);
        }
        int bl = Level(v, x, y, z) << 12;
        if (!Inside(v, x, y, z)) return (ushort)(Exterior | bl);
        if (sky) return (ushort)(SkyGlow | bl);
        return (ushort)(InteriorBase + (int)Math.Round(InteriorSpan * Sky(v, x, y, z)) | bl);
    }
    /// <summary>The shade word at a world point aboard v (an entity, a moving part).</summary>
    public static ushort ShadeAt(Vessel v, V3 local)
    {
        v.CellAtLocal(local, out int x, out int y, out int z); return Shade(v, x, y, z);
    }
    /// <summary>The shade word as the float vertex format carries it (Mesher.Pack: sky + 100 x block light).</summary>
    public static float AsFloat(ushort sh) => (sh >> 12) * 100 + (sh & 4095) / 120f;

    // ---------- the rooms ----------
    /// <summary>For checks: set when a room aboard was found filled, changed or gone.</summary>
    public static bool RoomsChangedProbe;
    static int roomVer = int.MinValue; static Dictionary<long, GasRooms.Fill> roomCells = new();
    /// <summary>Once a frame (VesselMesh.Sections): a room aboard that filled, changed its cells or went: the sections its cells are in (and
    /// those beside them) are made again for their light (inside and out change there), in the background.</summary>
    public static void CheckRooms()
    {
        if (roomVer != GasRooms.Ver) { roomVer = GasRooms.Ver; FindRooms(); }
        if (marks.Count > 0 && markFrame != ChunkLoader.frameNo) { if (!double.IsPositiveInfinity(VesselMesh.MeshBudgetMs)) markFrame = ChunkLoader.frameNo; MarkOn(); }
    }
    static long markFrame = -1;
    static void FindRooms()
    {
        var now = new Dictionary<long, GasRooms.Fill>();
        foreach (var r in GasRooms.All.Values) if (r.Cells != null && !Tank(r) && HasVesselCells(r.Cells)) now[r.Valve.Key] = r.Cells;
        foreach (var (k, c) in now)
            if (!roomCells.TryGetValue(k, out var o) || !ReferenceEquals(o, c))
            {
                // a room measured again about the size it was (an edit in it): what is inside and out changed only round the edits, not
                // through all of it (a ring station's hall is 9.6 million cells: one edit in it made its whole town again for its light,
                // 6,800 sections over seconds at 4 ms a frame); a new room, one that went, or one much changed: all of it
                if (o != null && Math.Abs(c.List.Count - o.List.Count) < Math.Max(2000, o.List.Count / 100) && MarkEdits()) { RoomsChangedProbe = true; continue; }
                Mark(c); if (o != null) Mark(o); RoomsChangedProbe = true;
            }
        foreach (var (k, o) in roomCells) if (!now.ContainsKey(k)) { Mark(o); RoomsChangedProbe = true; }
        roomCells = now;
    }
    /// <summary>A propellant tank (a Tank Port's room): not a room for the light (no one is in it; full of liquid): its walls' inner faces
    /// are lit as outside, and its filling after a load doesn't make its sections again (the big station's hydrogen tank: about 600).</summary>
    static bool Tank(GasRoom r) => r.Valve.Loaded && BEH[r.Valve.Id] is TankPortBehavior;
    static bool HasVesselCells(GasRooms.Fill f) { foreach (var c in f.List.Chunks) return c.K < 0 && c.K != int.MinValue; return false; }
    /// <summary>Recent edits aboard (vessel, cell, when): the sections round them are made again for their light when a room is measured
    /// again after them (<see cref="CheckRooms"/>). Kept 60 s (a big room takes seconds to measure again); too many: all of the room.</summary>
    static readonly List<(int v, int x, int y, int z, double t)> edits = new(); static bool editsOverflow;
    internal static void NoteEdit(Vessel v, int x, int y, int z)
    {
        if (edits.Count >= 4096) { editsOverflow = true; return; }
        edits.Add((v.Id, x, y, z, Kinetics.Clock));
    }
    /// <summary>The sections round the recent edits marked for their light; false when they can't stand for the change (too many).</summary>
    static bool MarkEdits()
    {
        double now = Kinetics.Clock; edits.RemoveAll(e => now - e.t > 60 || now < e.t);
        if (editsOverflow) { editsOverflow = edits.Count >= 4096; return false; }
        MarkByEdits++;
        foreach (var (id, x, y, z, _) in edits)
        {
            if (Vessels.ById(id) is not { MeshByChunk: not null } v) continue;
            for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
                        Mark(v, v.Wrap(x + dx * 16) >> 4, (y >> 4) + dy, (z >> 4) + dz);
        }
        return true;
    }
    /// <summary>What marked sections for their light (the benches): sky columns, light spread again (cells), rooms marked whole, by edits.</summary>
    public static long MarkSky, MarkSpread, MarkRooms, MarkByEdits, DbgSkipped, DbgRing, DbgStraight;
    static void Mark(GasRooms.Fill f)
    {
        MarkRooms++;
        foreach (var set in new[] { f.List, f.Inner })
            foreach (var g in set.Chunks.Where(c => c.K < 0 && c.K != int.MinValue).GroupBy(c => (c.K, c.X, c.Z))) marks.Enqueue((f, g.ToArray()));
    }
    /// <summary>The rooms' chunks still to be looked at for <see cref="Mark"/>, those over one another together (they share a column of sky).</summary>
    static readonly Queue<(GasRooms.Fill f, CellSet.Chunk[] cs)> marks = new(); const double MarkMs = 2;
    /// <summary>Marks on, some a frame (a station's hall has 3,800 chunks: all in one frame held it up 0.1 s); all at once when nothing is drawn.</summary>
    static void MarkOn()
    {
        long end = double.IsPositiveInfinity(VesselMesh.MeshBudgetMs) ? long.MaxValue : System.Diagnostics.Stopwatch.GetTimestamp() + (long)(MarkMs * System.Diagnostics.Stopwatch.Frequency / 1000);
        do
        {
            var (f, cs) = marks.Dequeue(); if (Vessels.ById(-cs[0].K) is not { MeshByChunk: not null } v) continue;
            var lowest = new Dictionary<(int, int, int), int>(); BeginSection(v, cs[0].X, cs[0].Z);
            try
            {
                foreach (var c in cs)
                {
                    int sides = Changes(v, c, f, lowest); if (sides < 0) { DbgSkipped++; continue; } // (a room changes nothing in it)
                    if (v.InRing(c.X * 16)) DbgRing++; else DbgStraight++;
                    Mark(v, c.X, c.Y, c.Z);
                    for (int k = 0; k < 6; k++) if ((sides >> k & 1) != 0) Mark(v, v.Wrap((c.X + DX[k]) * 16) >> 4, c.Y + DY[k], c.Z + DZ[k]);
                }
            }
            finally { EndSection(); }
        } while (marks.Count > 0 && System.Diagnostics.Stopwatch.GetTimestamp() < end);
    }
    /// <summary>Does a room's filling, changing or going change the light in chunk c (its cells inside or out)? -1: no (a ring's cells
    /// under its sky are inside whatever the rooms are); else which of the six chunks beside it (Cube order bits) have faces in front of
    /// such a cell (on c's edge toward them): a straight chunk all six.</summary>
    static int Changes(Vessel v, CellSet.Chunk c, GasRooms.Fill f, Dictionary<(int, int, int), int> lowest)
    {
        if (!UnderSkyAll(v, c, lowest, out var hi)) return 63;
        if (hi == null) return -1;
        int sides = 0; bool any = false;
        bool Test(int x, int y, int z)
        {
            if (c.Y * 16 + y < hi[x * 16 + z]) return false;
            any = true;
            for (int k = 0; k < 6; k++)
                if (DX[k] == 1 && x == 15 || DX[k] == -1 && x == 0 || DY[k] == 1 && y == 15 || DY[k] == -1 && y == 0 || DZ[k] == 1 && z == 15 || DZ[k] == -1 && z == 0) sides |= 1 << k;
            return sides == 63;
        }
        f.List.AnyIn(c, Test); if (sides != 63) f.Inner.AnyIn(c, Test);
        return any ? sides : -1;
    }
    /// <summary>For a ring chunk: true, and hi null when all of it is under the sky; else hi: each of its 256 columns' sky top (the cells
    /// at and over it are inside only in a room). False for a straight chunk.</summary>
    static bool UnderSkyAll(Vessel v, CellSet.Chunk c, Dictionary<(int, int, int), int> lowest, out int[] hi)
    {
        hi = null; if (v.Ring == null || !v.InRing(c.X * 16)) return false;
        int top = Math.Min(c.Y * 16 + 15, v.Ring.T - 1);
        if (!lowest.TryGetValue((v.Id, c.X, c.Z), out int lo))
        {
            lo = int.MaxValue;
            for (int xx = 0; xx < 16; xx++)
                for (int zz = 0; zz < 16; zz++) { int z = c.Z * 16 + zz; if (z >= 0 && z < v.Ring.W) lo = Math.Min(lo, Col(v, c.X * 16 + xx, z).hi); }
            lowest[(v.Id, c.X, c.Z)] = lo;
        }
        if (top < lo) return true;
        hi = new int[256];
        for (int xx = 0; xx < 16; xx++) for (int zz = 0; zz < 16; zz++) { int z = c.Z * 16 + zz; hi[xx * 16 + zz] = z >= 0 && z < v.Ring.W ? Col(v, c.X * 16 + xx, z).hi : int.MinValue; }
        return true;
    }
}

/// <summary>A ring's day: its sky panels light its hall by the world's clock (Sky.SUNA: paused with the day, faster with time warp), the
/// same for every ring: 12:00 at sun angle 0, day from 6 to 19 with an hour's dawn and dusk.</summary>
public static class RingDay
{
    public static double Hour => ((((Turning.On ? 0 : Sky.SUNA) + Sky.Lost) / (2 * Math.PI) * 24 + 12) % 24 + 24) % 24;
    public static double Daylight(double h)
    {
        static double S(double a, double b, double t) { double k = Math.Clamp((t - a) / (b - a), 0, 1); return k * k * (3 - 2 * k); }
        return Math.Min(S(5.5, 6.5, h), 1 - S(18.5, 19.5, h));
    }
    public static double Now => Daylight(Hour);
    public static string Text() { double h = Hour; int hh = (int)h, mm = (int)((h - hh) * 60); double dl = Now; return $"{hh:00}:{mm:00} {(dl > .99 ? "DAY" : dl < .01 ? "NIGHT" : h < 12 ? "DAWN" : "DUSK")}"; }
}
