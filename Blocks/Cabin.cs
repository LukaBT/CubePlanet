using System.Text.Json;
using static CubePlanet.DefinitionFile;

namespace CubePlanet;

/// <summary>
/// A cabin one sits in: one part many blocks big, round about its axis, with a wall, a hatch in its side, one in its top, windows, seats and what else stands in it (VESSELS.md section 70). All of it comes
/// from the block's definition, key "cabin" (metres; x and z from the axis, y from the bottom; its front, where the side hatch is, toward -z):
/// <list type="bullet">
/// <item>"profile": [[y, radius], ...] its outline from the bottom up; "wall": how thick; "floor", "roof": the heights between which it is hollow;</item>
/// <item>"door": {"width", "from", "to"} the hatch in its side; "top": the radius of the hatch in its top (0: none);</item>
/// <item>"windows": [{"at": degrees round from the front, "width": degrees, "from", "to"}]; "seats": [[x, y, z], ...] whole cells, the first the pilot's;</item>
/// <item>"fittings": [{"box": [x0, y0, z0, x1, y1, z1], "texture": slot, "solid"}] what stands inside; "supplies": what it carries (<see cref="CabinBehavior"/>).</item>
/// </list>
/// From these are worked out: the cells it takes (its multiblock parts), what is solid in each (<see cref="Boxes"/>), which hold the air (<see cref="Sealed"/>) and how it looks, a smooth round shell outside and
/// inside (<see cref="Look"/>). Its cells are whole cells of the grid, so rooms, clicks, docking and breaking treat it as any other part.
/// </summary>
public sealed class Cabin
{
    public enum Role { Shell, Door, Top, Seat, Fitting }
    public readonly record struct Cell(int X, int Y, int Z, Role Role);
    public sealed class Window { public double At, Width, From, To; }
    public sealed class Fitting { public BlockBox Box; public string Tex; public bool Solid; }
    /// <summary>What it carries: its battery (kWh) and how fast it takes and gives (kW), oxygen and nitrogen (kg), the power its air machines, its heater and its cooler take (kW).</summary>
    public sealed class Supply { public double Kwh, Kw, O2, N2, LifeKw, HeatKw, CoolKw; }

    public (double y, double r)[] Profile; public double Wall, Floor, Roof, DoorW, Door0, Door1, TopR; public Window[] Windows; public Fitting[] Fittings; public Supply Has;
    /// <summary>Its cells, the first the one its block entity is in (the middle of its floor); the seats (cells), the pilot's first.</summary>
    public readonly List<Cell> Cells = new(); public (int x, int y, int z)[] Seats;
    /// <summary>The room in it (m^3).</summary>
    public double Volume { get; private set; }
    /// <summary>What of it the count of its blocks leaves out (a block of air counts as 1 m^3, a seat or a console as half).</summary>
    public double Uncounted { get; private set; }
    /// <summary>How high over the middle of a seat's block one's eyes are (m).</summary>
    public const double Eyes = .4;
    public double Height => Profile[^1].y;
    readonly Dictionary<(int, int, int), int> at = new();
    public const string CellField = "cell", DoorField = "door", TopField = "top";

    // ---------- its shape ----------
    /// <summary>Its outside radius at a height.</summary>
    public double R(double y)
    {
        if (y <= Profile[0].y) return Profile[0].r; for (int i = 1; i < Profile.Length; i++) if (y <= Profile[i].y) { var (y0, r0) = Profile[i - 1]; var (y1, r1) = Profile[i]; return y1 - y0 < 1e-9 ? r1 : r0 + (r1 - r0) * (y - y0) / (y1 - y0); } return Profile[^1].r;
    }
    /// <summary>Is a point (from the axis, m) in the hollow of it?</summary>
    public bool Hollow(double x, double y, double z) => y > Floor && y < Roof && Math.Sqrt(x * x + z * z) < R(y) - Wall;
    bool InDoor(double x, double y, double z) => DoorW > 0 && Math.Abs(x) < DoorW / 2 && z < 0 && y > Door0 && y < Door1 && y > Floor && y < Roof;
    bool InTop(double x, double y, double z) => TopR > 0 && y >= Roof && Math.Sqrt(x * x + z * z) < TopR;
    /// <summary>What is at a point: 0 nothing, 1 its shell, 2 the side hatch, 3 the top hatch.</summary>
    int What(double x, double y, double z) => y < 0 || y > Height || Math.Sqrt(x * x + z * z) > R(y) || Hollow(x, y, z) ? 0 : InTop(x, y, z) ? 3 : InDoor(x, y, z) ? 2 : 1;

    const int Vox = 8; const double Least = .08;
    public static Cabin Parse(JsonElement e, string who)
    {
        if (Get(e, "properties.definition.cabin") is not { ValueKind: JsonValueKind.Object } o) return null;
        double[] Nums(JsonElement a) => a.EnumerateArray().Select(v => v.GetDouble()).ToArray(); IEnumerable<JsonElement> List(string k) => Get(o, k) is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray() : Enumerable.Empty<JsonElement>();
        var c = new Cabin
        {
            Profile = List("profile").Select(p => { var q = Nums(p); return (q[0], q[1]); }).ToArray(), Wall = Num(o, "wall", .2), Floor = Num(o, "floor", 1), TopR = Num(o, "top"),
            DoorW = Num(o, "door.width"), Door0 = Num(o, "door.from"), Door1 = Num(o, "door.to"), Seats = List("seats").Select(s => { var q = Nums(s); return ((int)q[0], (int)q[1], (int)q[2]); }).ToArray(),
            Windows = List("windows").Select(w => new Window { At = Num(w, "at"), Width = Num(w, "width"), From = Num(w, "from"), To = Num(w, "to") }).ToArray(),
            Fittings = List("fittings").Select(f => { var q = Nums(Get(f, "box").Value); return new Fitting { Box = new BlockBox(q[0], q[1], q[2], q[3], q[4], q[5]), Tex = Str(f, "texture", "all"), Solid = Bool(f, "solid", true) }; }).ToArray(),
            Has = new Supply { Kwh = Num(o, "supplies.battery_kwh"), Kw = Num(o, "supplies.battery_kw", 20), O2 = Num(o, "supplies.oxygen_kg"), N2 = Num(o, "supplies.nitrogen_kg"), LifeKw = Num(o, "supplies.life_kw", .3), HeatKw = Num(o, "supplies.heat_kw", 2), CoolKw = Num(o, "supplies.cool_kw", 2) },
        };
        if (c.Profile.Length < 2 || c.Seats.Length == 0) throw new InvalidDataException($"{who}: a cabin needs a profile of two or more [height, radius] and a seat");
        c.Roof = Num(o, "roof", c.Height - c.Wall); c.Lay(who); return c;
    }

    /// <summary>Works out which cells it takes and what each is.</summary>
    void Lay(string who)
    {   // (a wall cell with next to nothing in it is left out, unless the cabin would then hang together only by its edges)
        for (double least = Least; ; least /= 2) { Cells.Clear(); at.Clear(); Lay(who, least); if (InOne()) return; if (least < 1e-3) throw new InvalidDataException($"{who}: the cabin's cells don't hang together"); }
    }
    bool InOne()
    {
        var left = Cells.Select(c => (c.X, c.Y, c.Z)).ToHashSet(); var q = new Queue<(int x, int y, int z)>(); q.Enqueue((0, 0, 0)); left.Remove((0, 0, 0));
        while (q.Count > 0) { var (x, y, z) = q.Dequeue(); for (int k = 0; k < 6; k++) { var n = (x + DX[k], y + DY[k], z + DZ[k]); if (left.Remove(n)) q.Enqueue(n); } } return left.Count == 0;
    }
    void Lay(string who, double least)
    {
        double most = Profile.Max(p => p.r); int n = (int)Math.Ceiling(most - .5), h = (int)Math.Ceiling(Height); var hollow = new HashSet<(int, int, int)>(); double free = 0; const double S = 1.0 / Vox;
        for (int y = 0; y < h; y++) for (int z = -n; z <= n; z++) for (int x = -n; x <= n; x++)
                {
                    int shell = 0, door = 0, top = 0, room = 0;
                    for (int i = 0; i < Vox * Vox * Vox; i++)
                    {
                        double px = x - .5 + ((i & 7) + .5) * S, py = y + ((i >> 6) + .5) * S, pz = z - .5 + ((i >> 3 & 7) + .5) * S; switch (What(px, py, pz)) { case 1: shell++; break; case 2: door++; break; case 3: top++; break; default: if (Hollow(px, py, pz)) room++; break; }
                    }
                    double all = Vox * Vox * Vox; free += room / all; bool seat = Seats.Contains((x, y, z));
                    if (door / all >= Least / 4) Cells.Add(new Cell(x, y, z, Role.Door)); else if (top > 0) Cells.Add(new Cell(x, y, z, Role.Top)); else if (!seat && (shell / all) >= least) Cells.Add(new Cell(x, y, z, Role.Shell));
                    else if (seat) { Cells.Add(new Cell(x, y, z, Role.Seat)); hollow.Add((x, y, z)); }
                    else if (room / all > .5) { hollow.Add((x, y, z)); if (Fittings.Any(f => f.Solid && Cut(f.Box, x, y, z) != null)) Cells.Add(new Cell(x, y, z, Role.Fitting)); }
                }
        foreach (var f in Fittings) if (f.Solid) free -= (f.Box.X1 - f.Box.X0) * (f.Box.Y1 - f.Box.Y0) * (f.Box.Z1 - f.Box.Z0); Volume = Math.Max(.5, free); Uncounted = Volume - hollow.Count + .5 * Cells.Count(c => c.Role is Role.Seat or Role.Fitting);
        // the cell its block entity is in first: the middle of its floor
        int m = Cells.FindIndex(c => (c.X, c.Y, c.Z) == (0, 0, 0)); if (m < 0) throw new InvalidDataException($"{who}: a cabin has a cell in the middle of its bottom"); (Cells[0], Cells[m]) = (Cells[m], Cells[0]);
        for (int i = 0; i < Cells.Count; i++) at[(Cells[i].X, Cells[i].Y, Cells[i].Z)] = i;
        foreach (var (x, y, z) in hollow) for (int k = 0; k < 6; k++) { var q = (x + DX[k], y + DY[k], z + DZ[k]); if (!hollow.Contains(q) && !at.ContainsKey(q)) throw new InvalidDataException($"{who}: the cabin's room is open at {q}: a thicker wall there"); }
        foreach (var s in Seats) if (!hollow.Contains(s)) throw new InvalidDataException($"{who}: the seat at {s} is not inside the cabin");
    }
    /// <summary>The multiblock parts of its cells, and the state fields it needs (added to the block's own).</summary>
    public BlockDefinition.Part[] Parts(StateSchema s)
    {
        void Add(StateSchema.Field f) { f.Packed = true; f.Bits = Math.Max(1, (int)Math.Ceiling(Math.Log2(f.Count))); f.Shift = s.Bits; s.Bits += f.Bits; s.Packed.Add(f); }
        Add(new StateSchema.Field { Name = CellField, Type = "integer", Count = Cells.Count }); Add(new StateSchema.Field { Name = DoorField, Type = "boolean", Count = 2 }); Add(new StateSchema.Field { Name = TopField, Type = "boolean", Count = 2 });
        return Cells.Select((c, i) => { using var d = JsonDocument.Parse($"{{\"{CellField}\": {i}}}"); return new BlockDefinition.Part { X = c.X, Y = c.Y, Z = c.Z, State = d.RootElement.Clone() }; }).ToArray();
    }

    /// <summary>The part of a box (from the axis, m) in one cell, in the cell's own 0..1 (null: none).</summary>
    static BlockBox? Cut(BlockBox b, int x, int y, int z)
    {
        double x0 = Math.Max(0, b.X0 - x + .5), x1 = Math.Min(1, b.X1 - x + .5), y0 = Math.Max(0, b.Y0 - y), y1 = Math.Min(1, b.Y1 - y), z0 = Math.Max(0, b.Z0 - z + .5), z1 = Math.Min(1, b.Z1 - z + .5);
        return x1 - x0 < 1e-6 || y1 - y0 < 1e-6 || z1 - z0 < 1e-6 ? null : new BlockBox(x0, y0, z0, x1, y1, z1);
    }
    /// <summary>What is solid in a cell, in eighths of a metre (the block's own way round); pick: what a click meets (an open hatch: its frame, to close it by).</summary>
    public BlockBox[] Boxes(int cell, bool door, bool top, bool pick = false)
    {
        var c = Cells[cell]; const double S = 1.0 / Vox; var grid = new bool[Vox, Vox, Vox]; var res = new List<BlockBox>();
        for (int y = 0; y < Vox; y++) for (int z = 0; z < Vox; z++) for (int x = 0; x < Vox; x++)
                    grid[x, y, z] = What(c.X - .5 + (x + .5) * S, c.Y + (y + .5) * S, c.Z - .5 + (z + .5) * S) switch { 1 => true, 2 => !door, 3 => !top, _ => false };
        for (int y = 0; y < Vox; y++) for (int z = 0; z < Vox; z++) for (int x = 0; x < Vox; x++)
                {   // the biggest box from here on: along x, then z, then up
                    if (!grid[x, y, z]) continue; int x1 = x, z1 = z, y1 = y; while (x1 + 1 < Vox && grid[x1 + 1, y, z]) x1++;
                    bool Row(int yy, int zz) { for (int i = x; i <= x1; i++) if (!grid[i, yy, zz]) return false; return true; }
                    while (z1 + 1 < Vox && Row(y, z1 + 1)) z1++; bool Slab(int yy) { for (int k = z; k <= z1; k++) if (!Row(yy, k)) return false; return true; }
                    while (y1 + 1 < Vox && Slab(y1 + 1)) y1++;
                    for (int j = y; j <= y1; j++) for (int k = z; k <= z1; k++) for (int i = x; i <= x1; i++) grid[i, j, k] = false; res.Add(new BlockBox(x * S, y * S, z * S, (x1 + 1) * S, (y1 + 1) * S, (z1 + 1) * S));
                }
        foreach (var f in Fittings) if ((f.Solid || pick) && Cut(f.Box, c.X, c.Y, c.Z) is { } b) res.Add(b);
        if (pick && (door && c.Role == Role.Door || top && c.Role == Role.Top)) { res.Add(new BlockBox(0, 0, 0, .1, 1, 1)); res.Add(new BlockBox(.9, 0, 0, 1, 1, 1)); if (c.Role == Role.Door && c.Y < Door0 + .5) res.Add(new BlockBox(0, 0, 0, 1, .1, 1)); }
        return res.ToArray();
    }
    /// <summary>Does the cell hold the air in (its shell, a shut hatch)?</summary>
    public bool Sealed(int cell, bool door, bool top) => Cells[cell].Role switch { Role.Shell => true, Role.Door => !door, Role.Top => !top, _ => false };

    // ---------- a block of it in the world ----------
    public static Cabin Of(int id) => id > 0 && id < DEFS.Length ? DEFS[id]?.Cabin : null;
    static int Index(BlockDefinition d, int state) { int i = d.State.Find(CellField).Index((uint)state); return i < d.Cabin.Cells.Count ? i : 0; }
    public static Role RoleOf(int id, int state) => DEFS[id].Cabin.Cells[Index(DEFS[id], state)].Role;
    public static bool Open(int id, int state, string field) => DEFS[id].State.Find(field).Index((uint)state) == 1;
    /// <summary>The cabin's pilot's seat (a cell in its air) from any of its cells.</summary>
    public static BlockPos Seat(BlockPos p, int which = 0)
    {
        int id = p.Id, st = p.State; var d = DEFS[id]; var c = d.Cabin; var me = c.Cells[Index(d, st)]; var s = c.Seats[Math.Min(which, c.Seats.Length - 1)]; string face = d.State.Find("facing") is { } f ? f.Values[f.Index((uint)st)] : "north";
        var (x, y, z) = BlockVariant.TurnOffset(face, s.x - me.X, s.y - me.Y, s.z - me.Z); (x, y, z) = BlockOrient.Turn(BlockOrient.Of(st), x, y, z); return p.TryOffset(x, y, z, out var q) ? q : p;
    }
    /// <summary>Is a block of it the pilot's seat?</summary>
    public static bool IsPilots(BlockPos p) { int id = p.Id; var c = Of(id); var q = c.Cells[Index(DEFS[id], p.State)]; return (q.X, q.Y, q.Z) == c.Seats[0]; }
    /// <summary>The cell whose air a point (in world space, in block p) breathes: a cabin's wall cell holds both some of its room and some of what is outside.</summary>
    public static BlockPos AirOf(BlockPos p, V3 world) => Of(p.Id) != null && Inside(p, world) ? Seat(p) : p;
    /// <summary>Is a point (in world space) in the hollow of the cabin the block p is part of?</summary>
    public static bool Inside(BlockPos p, V3 world)
    {
        int id = p.Id, st = p.State; if (Of(id) is not { } c) return false; var (ax, ay, az) = p.Axes(); V3 l = world - p.Center; l = BlockOrient.Back(BlockOrient.Of(st), new V3(M.Dot(l, ax), M.Dot(l, ay), M.Dot(l, az)));
        string face = DEFS[id].State.Find("facing") is { } f ? f.Values[f.Index((uint)st)] : "north"; for (int i = face switch { "east" => 1, "south" => 2, "west" => 3, _ => 0 }; i > 0; i--) l = new V3(l.Z, l.Y, -l.X); // (turned back)
        var me = c.Cells[Index(DEFS[id], st)]; return c.Hollow(l.X + me.X, l.Y + .5 + me.Y, l.Z + me.Z);
    }

    // ---------- how it looks ----------
    /// <summary>One face of it: its corners and the way it faces in the block's own frame (the main cell's 0..1), its texture slot, and whether it is lit by the cabin's own light.</summary>
    public struct Q { public V3 A, B, C, D, N; public string Tex; public bool In; public float U0, V0, U1, V1; }
    readonly Q[][] looks = new Q[4][];
    public Q[] Look(bool door, bool top) => looks[(door ? 1 : 0) + (top ? 2 : 0)] ??= Draw(door, top);
    Q[] Draw(bool door, bool top)
    {
        var o = new List<Q>(); const int Round = 36; bool hasDoor = DoorW > 0; int dc = hasDoor ? 2 : 0; // (the first two columns are the door's, their edges straight up)
        double Ang(int k, double y) { if (!hasDoor) return 2 * Math.PI * k / Round; double a = Math.Asin(Math.Min(.99, DoorW / 2 / R(y))); return k <= dc ? -a + a * k : a + (2 * Math.PI - 2 * a) * (k - dc) / (Round - dc); }
        V3 P(int k, double y, bool inner) { double a = Ang(k, y), r = R(y) - (inner ? Wall : 0); return new V3(.5 + r * Math.Sin(a), y, .5 - r * Math.Cos(a)); }
        void Put(V3 a, V3 b, V3 c, V3 d, V3 toward, string tex, bool inn, float u0 = 0, float v0 = 0, float u1 = 16, float v1 = 16)
        { V3 n = M.Cross(c - a, d - b); if (n.Len2 < 1e-14) return; n = M.Nrm(n); if (M.Dot(n, toward) < 0) n = -n; o.Add(new Q { A = a, B = b, C = c, D = d, N = n, Tex = tex, In = inn, U0 = u0, V0 = v0, U1 = u1, V1 = v1 }); }
        // the heights its outline, its hatch and its windows change at, none more than a metre apart
        var ys = new SortedSet<double>(Profile.Select(p => p.y)) { Floor, Roof }; if (hasDoor) { ys.Add(Door0); ys.Add(Door1); } foreach (var w in Windows) { ys.Add(w.From); ys.Add(w.To); }
        var rows = new List<double>(); foreach (double y in ys) { if (rows.Count > 0) { double a = rows[^1]; int n = (int)Math.Ceiling(y - a - 1e-9); for (int i = 1; i < n; i++) rows.Add(a + (y - a) * i / n); } if (rows.Count == 0 || y - rows[^1] > 1e-6) rows.Add(y); }
        double WinOf(int k, double y) { double a = (Ang(k, y) + Ang(k + 1, y)) / 2 * 180 / Math.PI; foreach (var w in Windows) { double d = Math.Abs(((a - w.At) % 360 + 540) % 360 - 180); if (d < w.Width / 2 && y > w.From && y < w.To) return w.From + 1; } return 0; }
        int Kind(int k, int j) { if (j < 0 || j + 1 >= rows.Count) return 0; double y = (rows[j] + rows[j + 1]) / 2; k = (k + Round) % Round; if (y < Floor || y > Roof) return 0; if (hasDoor && k < dc && y > Door0 && y < Door1) return 1; return WinOf(k, y) > 0 ? 2 : 0; }
        // (the side hatch hangs on its right edge, along the wall there: on an upright hinge the leaf of a cabin with slanting walls stood off it above and cut into it below)
        double my = (Door0 + Door1) / 2; V3 hinge = hasDoor ? P(dc, my, false) : default, along = hasDoor ? M.Nrm(P(dc, my + .02, false) - P(dc, my - .02, false)) : default; V3 Swing(V3 p) => door ? hinge + M.Rot(p - hinge, along, -115 * Math.PI / 180) : p;
        for (int k = 0; k < Round; k++) for (int j = 0; j + 1 < rows.Count; j++)
            {
                double y0 = rows[j], y1 = rows[j + 1], ym = (y0 + y1) / 2; int kind = Kind(k, j); V3 mid = (P(k, ym, false) + P(k + 1, ym, false)) * .5, outw = new(mid.X - .5, 0, mid.Z - .5); bool hollow = ym > Floor && ym < Roof;
                float u0 = k % 2 * 8, u1 = u0 + 8, v0 = (float)((y0 - Math.Floor(y0 + 1e-9)) * 16), v1 = v0 + (float)((y1 - y0) * 16); if (v1 > 16) { v1 -= v0; v0 = 0; }
                if (kind == 1)
                {   // the hatch's leaf, both its sides and its edges; swung out when it is open
                    v0 = (float)((y0 - Door0) / (Door1 - Door0) * 16); v1 = (float)((y1 - Door0) / (Door1 - Door0) * 16); V3 T(int kk, double y, bool inn) => Swing(P(kk, y, inn)); V3 on = Swing(mid) - Swing(mid - M.Nrm(outw));
                    Put(T(k, y0, false), T(k, y1, false), T(k + 1, y1, false), T(k + 1, y0, false), on, "door", door, u0, v0, u1, v1); Put(T(k, y0, true), T(k, y1, true), T(k + 1, y1, true), T(k + 1, y0, true), -on, "door", !door, u0, v0, u1, v1);
                    if (k == 0) Put(T(0, y0, false), T(0, y1, false), T(0, y1, true), T(0, y0, true), T(0, ym, false) - T(1, ym, false), "frame", false, 0, 0, 3, 16);
                    float w = (float)(Wall * 16); if (Kind(k, j - 1) != 1) Put(T(k, y0, false), T(k, y0, true), T(k + 1, y0, true), T(k + 1, y0, false), T(k, y0, false) - T(k, y1, false), "frame", false, 0, 0, 8, w); if (Kind(k, j + 1) != 1) Put(T(k, y1, false), T(k, y1, true), T(k + 1, y1, true), T(k + 1, y1, false), T(k, y1, false) - T(k, y0, false), "frame", false, 0, 0, 8, w);
                    if (k == dc - 1) Put(T(dc, y0, false), T(dc, y1, false), T(dc, y1, true), T(dc, y0, true), T(dc, ym, false) - T(1, ym, false), "frame", false, 0, 0, 3, 16);
                }
                else
                {
                    string skin = kind == 2 ? "window" : ym < Floor && R(y1) >= R(y0) - 1e-9 ? "shield" : "outer"; if (kind == 2) { u0 = 0; u1 = 16; v0 = 0; v1 = 16; }
                    Put(P(k, y0, false), P(k, y1, false), P(k + 1, y1, false), P(k + 1, y0, false), outw, skin, false, u0, v0, u1, v1);
                    if (hollow) Put(P(k, y0, true), P(k, y1, true), P(k + 1, y1, true), P(k + 1, y0, true), -outw, kind == 2 ? "window" : "inner", true, u0, v0, u1, v1);
                }
                if (kind == 0) continue; // the sides of the opening, where what is beside it is not the same opening
                if (Kind(k - 1, j) != kind) Put(P(k, y0, false), P(k, y1, false), P(k, y1, true), P(k, y0, true), mid - P(k, ym, false), "frame", true, 0, 0, 3, 16);
                if (Kind(k + 1, j) != kind) Put(P(k + 1, y0, false), P(k + 1, y1, false), P(k + 1, y1, true), P(k + 1, y0, true), mid - P(k + 1, ym, false), "frame", true, 0, 0, 3, 16);
                if (Kind(k, j - 1) != kind) Put(P(k, y0, false), P(k, y0, true), P(k + 1, y0, true), P(k + 1, y0, false), new V3(0, 1, 0), "frame", true, 0, 0, 8, 3);
                if (Kind(k, j + 1) != kind) Put(P(k, y1, false), P(k, y1, true), P(k + 1, y1, true), P(k + 1, y1, false), new V3(0, -1, 0), "frame", true, 0, 0, 8, 3);
            }
        // its flat faces, in strips across (whole textures a metre): the bottom, the floor, the roof inside and the top outside, a round hole in them for the top hatch
        void Disc(double y, double r, double hole, bool up, string tex, bool inn)
        {
            const int Rg = 3; for (int k = 0; k < Round; k++) for (int j = 0; j < Rg; j++)
                {
                    double a0 = 2 * Math.PI * k / Round, a1 = 2 * Math.PI * (k + 1) / Round, r0 = hole + (r - hole) * j / Rg, r1 = hole + (r - hole) * (j + 1) / Rg; V3 E(double a, double rr) => new(.5 + rr * Math.Sin(a), y, .5 - rr * Math.Cos(a));
                    float u0 = k % 2 * 8; Put(E(a0, r0), E(a0, r1), E(a1, r1), E(a1, r0), new V3(0, up ? 1 : -1, 0), tex, inn, u0, 0, u0 + 8, (float)Math.Min(16, (r1 - r0) * 16));
                }
        }
        Disc(Profile[0].y, Profile[0].r, 0, false, "shield", false); Disc(Floor, R(Floor) - Wall, 0, true, "floor", true); Disc(Roof, R(Roof) - Wall, TopR, false, "inner", true); Disc(Height, R(Height), TopR, true, "outer", false);
        if (TopR > 0)
        {
            const int N = 16; double y1 = Height, y0 = Roof, t = Math.Min(.12, y1 - y0); V3 E(double a, double r, double y) => new(.5 + r * Math.Sin(a), y, .5 - r * Math.Cos(a));
            V3 Drop(V3 p) { if (!top) return p; const double A = 100 * Math.PI / 180; double z = p.Z - (.5 + TopR), y = p.Y - (y1 - t), c = Math.Cos(A), s = Math.Sin(A); return new V3(p.X, y1 - t + y * c + z * s, .5 + TopR + z * c - y * s); } // (it hangs down into the cabin)
            for (int k = 0; k < N; k++)
            {
                double a0 = 2 * Math.PI * k / N, a1 = 2 * Math.PI * (k + 1) / N; Put(E(a0, TopR, y0), E(a0, TopR, y1), E(a1, TopR, y1), E(a1, TopR, y0), new V3(.5, 0, .5) - new V3(E(a0, TopR, 0).X, 0, E(a0, TopR, 0).Z), "frame", true, 0, 0, 8, 8);
                V3 up = Drop(new V3(.5, y1, .5)) - Drop(new V3(.5, y1 - t, .5)), cu = Drop(new V3(.5, y1, .5)), cd = Drop(new V3(.5, y1 - t, .5)); double rr = TopR - .01;
                Put(cu, Drop(E(a0, rr, y1)), Drop(E((a0 + a1) / 2, rr, y1)), Drop(E(a1, rr, y1)), up, "frame", top, 0, 0, 8, 8); Put(cd, Drop(E(a0, rr, y1 - t)), Drop(E((a0 + a1) / 2, rr, y1 - t)), Drop(E(a1, rr, y1 - t)), -up, "frame", true, 0, 0, 8, 8);
                Put(Drop(E(a0, rr, y1 - t)), Drop(E(a0, rr, y1)), Drop(E(a1, rr, y1)), Drop(E(a1, rr, y1 - t)), Drop(E((a0 + a1) / 2, 1, y1)) - Drop(E(0, 0, y1)), "frame", true, 0, 0, 8, 2);
            }
        }
        // what stands in it
        foreach (var f in Fittings)
        {
            var b = f.Box; V3 C(int i) => new(.5 + ((i & 1) != 0 ? b.X1 : b.X0), (i & 2) != 0 ? b.Y1 : b.Y0, .5 + ((i & 4) != 0 ? b.Z1 : b.Z0)); var F = new[] { new[] { 1, 3, 7, 5 }, new[] { 4, 6, 2, 0 }, new[] { 2, 6, 7, 3 }, new[] { 4, 0, 1, 5 }, new[] { 5, 7, 6, 4 }, new[] { 0, 2, 3, 1 } };
            for (int fc = 0; fc < 6; fc++) { V3 a = C(F[fc][0]), bb = C(F[fc][1]), cc = C(F[fc][2]), d = C(F[fc][3]); bool screen = f.Tex == "console" && fc != 5; Put(a, bb, cc, d, new V3(DX[fc], DY[fc], DZ[fc]), screen ? "frame" : f.Tex, true, 0, 0, screen ? (float)Math.Min(16, (d - a).Len * 16) : 16, screen ? (float)Math.Min(16, (bb - a).Len * 16) : 16); }
        }
        return o.ToArray();
    }
    /// <summary>A point of its look (the block's own frame, 0..1 the main cell) turned as the block stands, in the main cell's coordinates.</summary>
    public static Func<V3, V3> Turner(BlockDefinition d, int state)
    {
        int turns = d.State.Find("facing") is { } f ? f.Values[f.Index((uint)state)] switch { "east" => 1, "south" => 2, "west" => 3, _ => 0 } : 0, o = BlockOrient.Of(state);
        return p => { for (int i = 0; i < turns; i++) p = new V3(1 - p.Z, p.Y, p.X); return o == 0 ? p : BlockOrient.TurnPoint(o, p.X, p.Y, p.Z); };
    }
}
