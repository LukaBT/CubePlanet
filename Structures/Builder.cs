using System.Runtime.CompilerServices;

namespace CubePlanet;

/// <summary>
/// The builder: a saved structure (<see cref="Blueprint"/>) built again in front of it, block by block, layer by layer from the ground up. Its drones do it: each flies to where the next block goes and makes it there, which takes the time of its
/// mass and <see cref="DroneKw"/> of power a drone; with less power it takes longer. The parts come out of the builder and the chests that touch it (and those that touch those); in creative they can be free. What lacks is left out till it is there,
/// what is there already is not built twice: so it also mends a building that lost some blocks.
/// <para>A building goes into the ground's grid; a vessel becomes a vessel from its first block on, held still till it is whole (<see cref="Vessel.Build"/>). Tanks, chests and batteries are empty.</para>
/// <para><b>Aboard a vessel</b> it builds onto that vessel, landed, flying or in an orbit: what it builds becomes part of it. It grows out from where it touches the ship, so that it holds together at every moment; what would touch nowhere is not built. Its parts
/// come out of every chest aboard, its power out of the ship's network; blocks that can't be on a vessel are left out. A whole vessel it builds beside its ship, as one of its own (a shipyard): held where it is against that ship, wherever it flies and however it
/// turns, and let go when it is done; or, when it has no round hull, as part of the ship if one likes ("join").</para>
/// Numbers of its state: "build" (on), "next", "done", "turn" (quarters), "far", "side", "up" (blocks), "drones", "free", "vessel" (the one it is at), "join" (aboard: a whole vessel becomes part of the ship), "show" (what it is to build is seen in the world all the time, not only with its page open); its text: the structure's name.
/// </summary>
public sealed class BuilderBehavior : BlockBehavior, IEnergyMachine
{
    public static readonly int[] DroneSteps = { 1, 2, 4, 8, 16 }; public const int Farthest = 100;
    /// <summary>The vessel it stands on and builds onto (null: it stands on the ground).</summary>
    internal static Vessel Host(BlockEntity e) => e.Pos.Vessel;
    /// <summary>It builds a vessel of its own beside it, not blocks into the grid it stands in.</summary>
    internal static bool Apart(BlockEntity e, Blueprint b) => b.Ship && (e.Pos.V == 0 || Round(b) || e.Num("join") < .5);
    /// <summary>A round hull: its skin lies on a grid of its own, and a vessel has only one such.</summary>
    internal static bool Round(Blueprint b) => b.Extra?["ring"] is System.Text.Json.Nodes.JsonObject;
    /// <summary>What a drone takes at work (kW), and how long it needs for a block so heavy (s).</summary>
    public const double DroneKw = 40; public static double Secs(double kg) => .6 + Math.Min(kg, 30000) / 3000;
    public static double DronePower => EnergyRules.Kw(DroneKw);

    /// <summary>A drone: which piece it is at (-1: none), how much of it is done (s), where it is, seen (Hologram moves it).</summary>
    internal sealed class Drone { public int Piece = -1; public double Done, Takes; /** <summary>Where it is: in the world, aboard in the ship's own frame (it flies along).</summary> */ public V3 At; public bool Out; public V3 Seen(BlockEntity e) => Host(e) is { } v ? v.ToWorld(At) : At; public void Goes(BlockEntity e, V3 w) => At = Host(e) is { } v ? v.ToLocal(w) : w; }
    /// <summary>What it is at: worked out from its numbers, not saved.</summary>
    internal sealed class Job
    {
        public string Name; public (int turn, int far, int side, int up) Key; public Blueprint B; public string Why; public Site On; public List<Drone> Drones = new(); public double Share, Look, Idle; public bool Any; public int Built, Blocked, Away, Loose, Banned; public long At; /** <summary>Aboard: its pieces from where they touch the ship outward (null: as they are in the structure).</summary> */ public int[] Order; public HashSet<int> Busy = new(); public int Ver;
        /// <summary>Which pieces stand, and which can't: something is in their way.</summary>
        public bool[] There = Array.Empty<bool>(), Shut = Array.Empty<bool>(); public Dictionary<int, int> Short = new(); public double Shown;
    }
    static readonly ConditionalWeakTable<BlockEntity, Job> jobs = new();

    // ---------- where it goes ----------
    /// <summary>Where a structure's cells lie: in the ground's grid, or in a vessel's that stands there.</summary>
    internal sealed class Site
    {
        public Blueprint B; public BlockPos Mid; public int Turn, Mx, My, Mz, Ox, Oz;
        /// <summary>A vessel of its own: where it stands, or will (without its blocks). Beside a ship it goes along with that one.</summary>
        public Vessel Ghost { get { if (Host is { } h && !(h.Pos.Equals(wasPos) && h.Ex.Equals(wasX) && h.Ey.Equals(wasY))) { (wasPos, wasX, wasY) = (h.Pos, h.Ex, h.Ey); ghost.Pos = h.ToWorld(lp); ghost.Ex = h.DirToWorld(lx); ghost.Ey = h.DirToWorld(ly); ghost.Ez = h.DirToWorld(lz); } return ghost; } set => ghost = value; } Vessel ghost; public Vessel Host; V3 wasPos, wasX, wasY, lp, lx, ly, lz;
        public Site Beside(Vessel h) { if (h == null) return this; Host = h; lp = h.ToLocal(ghost.Pos); lx = h.DirToLocal(ghost.Ex); ly = h.DirToLocal(ghost.Ey); lz = h.DirToLocal(ghost.Ez); (wasPos, wasX, wasY) = (h.Pos, h.Ex, h.Ey); return this; }
        /// <summary>A cell of it in the ground (false: over the edge of the grid).</summary>
        public bool Ground(Blueprint.Cell c, out BlockPos p) { var (x, z) = Blueprint.Turned(Turn, c.X - B.X0, c.Z - B.Z0); return Mid.TryOffset(Mx + x + Ox, My + c.Y - B.Y0, Mz + z + Oz, out p) && p.V == Mid.V && p.B == Mid.B && p.F == Mid.F; }
        /// <summary>A place in a cell of it (0..1 each way, in the cell as it stands there).</summary>
        public V3 Point(Blueprint.Cell c, double x, double y, double z) => Ghost != null ? Ghost.ToWorld(Ghost.Point(c.X + x, c.Y + y, c.Z + z)) : Ground(c, out var p) ? MovingParts.PointOf(p, x, y, z) : Mid.Center;
        public (V3 x, V3 y, V3 z) Axes(Blueprint.Cell c) { if (Ghost == null) return Ground(c, out var p) ? p.Axes() : Mid.Axes(); var (a, b, d) = Ghost.CellAxes(c.X, c.Y, c.Z); return (Ghost.DirToWorld(a), Ghost.DirToWorld(b), Ghost.DirToWorld(d)); }
        public int State(Blueprint.Cell c) => Ghost != null ? c.St : Blueprint.TurnedState(Turn, c.Id, c.St);
    }
    static (int x, int z) Ahead(BlockEntity e) { var f = DEFS[e.BlockId].State.Find("facing"); return (f == null ? "north" : f.Values[f.Index((uint)e.Pos.State)]) switch { "north" => (0, -1), "south" => (0, 1), "east" => (1, 0), _ => (-1, 0) }; }
    static Site Put(BlockEntity e, Blueprint b, (int turn, int far, int side, int up) k)
    {
        var (fx, fz) = Ahead(e); var (rx, rz) = Blueprint.Turned(1, fx, fz); int w = (k.turn & 1) == 0 ? b.W : b.L, l = (k.turn & 1) == 0 ? b.L : b.W; if (!Apart(e, b))
        {   // its near side so many blocks in front, its middle before the builder; after the turn its corner is at 0 again
            int One(int f, int r, int n) => f > 0 ? 2 + k.far : f < 0 ? -1 - k.far - n : -(n / 2) + r * k.side; return new Site { B = b, Mid = e.Pos, Turn = k.turn, Mx = One(fx, rx, w), Mz = One(fz, rz, l), My = k.up, Ox = k.turn is 1 or 2 ? w - 1 : 0, Oz = k.turn is 2 or 3 ? l - 1 : 0 };
        }
        var (ax, up, az) = e.Pos.Axes(); V3 ey = M.Nrm(up), ex = M.Nrm(ax - ey * M.Dot(ax, ey)), ez = M.Cross(ex, ey), fw = ex * fx + ez * fz, rt = ex * rx + ez * rz; double along = fx != 0 ? w : l; V3 at = e.Pos.Center + fw * (1.7 + k.far + along / 2) + rt * k.side; at = e.Pos.V != 0 ? at + ey * (k.up - .48) : M.Nrm(at) * (e.Pos.Center.Len - .5 + k.up + .02);
        var g = new Vessel { Name = b.Name }; if (b.Extra != null) VesselSave.LoadRing(g, b.Extra); (g.Ex, g.Ez) = (k.turn & 3) switch { 1 => (ez, -ex), 2 => (-ex, -ez), 3 => (-ez, ex), _ => (ex, ez) }; g.Ey = ey; g.Pos = at - (g.Ex * (b.X0 + b.W / 2.0) + g.Ey * b.Y0 + g.Ez * (b.Z0 + b.L / 2.0)); return new Site { B = b, Mid = e.Pos, Turn = k.turn, Ghost = g }.Beside(Host(e));
    }
    static (int, int, int, int) KeyOf(BlockEntity e) => ((int)e.Num("turn") & 3, (int)e.Num("far"), (int)e.Num("side"), (int)e.Num("up"));
    /// <summary>What it is set to, looked up again when something of it changed.</summary>
    internal static Job Of(BlockEntity e)
    {
        var j = jobs.GetOrCreateValue(e); string n = e.Text; var k = KeyOf(e); if (j.Name == n && j.Key == k && j.At == Spot(e) && (j.B != null || n.Length == 0 || Environment.TickCount64 < j.Look)) return j; j.Name = n; j.Key = k; j.At = Spot(e); j.Order = null; j.Look = Environment.TickCount64 + 3000; j.Drones.Clear(); j.Busy.Clear(); j.Why = null; j.B = n.Length > 0 ? Blueprint.Whole(n) : null; j.On = null; j.Ver++; j.Any = false;
        if (n.Length > 0 && j.B == null) j.Why = $"THERE IS NO STRUCTURE {n.ToUpperInvariant()} ANY MORE"; if (j.B == null) return j; j.On = Put(e, j.B, k); j.There = new bool[j.B.Pieces.Count]; j.Shut = new bool[j.B.Pieces.Count]; if (e.Pos.V == 0 && !j.B.Ship) foreach (var c in j.B.Cells) if (!j.On.Ground(c, out _)) { j.Why = "TOO NEAR THE EDGE OF THE PLANET'S GRID: BUILD IT SOMEWHERE ELSE"; break; } Survey(e, j); return j;
    }
    static long Spot(BlockEntity e) => e.Pos.Key + e.Pos.State + (e.Num("join") > .5 ? 1 << 20 : 0);
    /// <summary>After each step of the ships: those still being built aboard another go where it goes, as fast and turning as it does.</summary>
    internal static void Carry()
    {
        foreach (var v in Vessels.All) if (v.Carrier is { } h) { var e = v.Build; if (Of(e).On?.Ghost is not { } g || ShipOf(e) != v) { v.Build = null; continue; } (v.Pos, v.Ex, v.Ey, v.Ez) = (g.Pos, g.Ex, g.Ey, g.Ez); v.Vel = Vessels.PointVel(h, v.ToWorld(v.CoM)); v.AngVel = h.AngVel; v.Accel = h.Accel; v.AngAcc = h.AngAcc; v.Rail = null; v.SleepT = 0; v.Flies = !h.Asleep; }
    }
    /// <summary>Its vessel, from the first block on.</summary>
    internal static Vessel ShipOf(BlockEntity e) => e.Num("vessel") > 0 ? Vessels.ById((int)e.Num("vessel")) : null;

    // ---------- what stands already ----------
    enum Look { Free, There, Shut, Far }
    static Look See(BlockEntity e, Job j, Blueprint.Piece p)
    {
        bool all = true, apart = Apart(e, j.B); var v = apart ? ShipOf(e) : null; var host = Host(e); foreach (int i in p.Cells)
        {
            var c = j.B.Cells[i]; if (apart)
            {
                if (v != null && v.Get(c.X, c.Y, c.Z) == c.Id) continue; all = false; if (v != null && v.Get(c.X, c.Y, c.Z) is > 0 and var o && !LIQ[o]) return Look.Shut; V3 w = j.On.Point(c, .5, .5, .5); int g = GetAt(w.X, w.Y, w.Z); if (g > 0 && !BlockActions.Replaceable(g)) return Look.Shut; if (Vessels.At(w) is { } u && u != v) return Look.Shut; continue;
            }
            if (!j.On.Ground(c, out var q) || !q.Loaded) return Look.Far; int id = q.Id; if (id == c.Id) continue; all = false; if (host != null) { if (id > 0 && !LIQ[id] || !VesselAssembly.CanBeOnVessel(DEFS[c.Id]) || !VesselEditing.Room(host, q.X, q.Y, q.Z, DEFS[c.Id])) return Look.Shut; V3 w = q.Center; foreach (var u in Vessels.All) if (u != host && u.Count > 0 && (u.BoundsCentre - w).Len < u.BoundsRadius && u.SolidAt(w)) return Look.Shut; continue; } if (!BlockActions.Replaceable(id)) return Look.Shut; if (Vessels.All.Count > 0) { V3 m = q.Center; if (Vessels.SolidAt(m.X, m.Y, m.Z)) return Look.Shut; }
        }
        return all ? Look.There : Look.Free;
    }
    /// <summary>All of it looked through: what stands, what is in the way, what it lacks.</summary>
    static void Survey(BlockEntity e, Job j)
    {
        j.Shown = Environment.TickCount64; j.Built = j.Blocked = j.Away = j.Loose = j.Banned = 0; for (int i = 0; i < j.B.Pieces.Count; i++) { var s = See(e, j, j.B.Pieces[i]); j.There[i] = s == Look.There; j.Shut[i] = s == Look.Shut; if (j.There[i]) j.Built++; else if (j.Shut[i]) j.Blocked++; else if (s == Look.Far) j.Away++; } if (e.Pos.V != 0 && !Apart(e, j.B)) Reach(e, j); j.Ver++; Wants(e, j);
    }
    static readonly (int x, int y, int z)[] Six = { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
    /// <summary>Does a piece touch what stands of the ship?</summary>
    static bool Holds(Job j, Blueprint.Piece p)
    {
        foreach (int i in p.Cells) if (j.On.Ground(j.B.Cells[i], out var q)) foreach (var (x, y, z) in Six) if (q.TryOffset(x, y, z, out var n) && n.Id is > 0 and var id && !LIQ[id]) return true; return false;
    }
    /// <summary>Aboard: from the pieces that touch the ship outward, which can be built at all so that all of it holds (the rest is loose: not built), and in which order.</summary>
    static void Reach(BlockEntity e, Job j)
    {
        int n = j.B.Pieces.Count; var at = new Dictionary<long, int>(); for (int k = 0; k < n; k++) if (!j.Shut[k]) foreach (int i in j.B.Pieces[k].Cells) if (j.On.Ground(j.B.Cells[i], out var q)) at[q.Key] = k; var deep = new int[n]; Array.Fill(deep, -1); var go = new Queue<int>();
        for (int k = 0; k < n; k++) if (!j.Shut[k] && (j.There[k] || Holds(j, j.B.Pieces[k]))) { deep[k] = j.There[k] ? 0 : 1; go.Enqueue(k); }
        while (go.Count > 0) { int k = go.Dequeue(); foreach (int i in j.B.Pieces[k].Cells) if (j.On.Ground(j.B.Cells[i], out var q)) foreach (var (x, y, z) in Six) if (q.TryOffset(x, y, z, out var m) && at.TryGetValue(m.Key, out int o) && deep[o] < 0) { deep[o] = deep[k] + 1; go.Enqueue(o); } }
        j.Loose = j.Banned = 0; for (int k = 0; k < n; k++) { if (!VesselAssembly.CanBeOnVessel(DEFS[j.B.Cells[j.B.Pieces[k].Cells[0]].Id])) j.Banned++; if (deep[k] < 0 && !j.Shut[k]) { j.Shut[k] = true; j.Blocked++; j.Loose++; } } if (j.Order == null || e.Num("build") < .5) j.Order = Enumerable.Range(0, n).OrderBy(k => deep[k] < 0 ? int.MaxValue : deep[k]).ThenBy(k => k).ToArray();
    }
    /// <summary>For the page and the picture in the world: looked through again every now and then while nothing is built.</summary>
    internal static Job Fresh(BlockEntity e, bool open = true) { var j = Of(e); if (j.B != null && Environment.TickCount64 - j.Shown > (j.B.Cells.Length > 2000 ? 4000 : 1000) * (open ? 1 : 5)) Survey(e, j); return j; }

    // ---------- its parts ----------
    public static bool Free(BlockEntity e) => e.Num("free") > .5 && !GameMode.Survival;
    /// <summary>Its own slots, then the chests that touch it, and those that touch them.</summary>
    static IEnumerable<ItemStack[]> Stores(BlockEntity e)
    {
        if (e.Inv("slots") is { } own) yield return own; if (Host(e) is { } v) { foreach (var s in Aboard(v)) yield return s; yield break; } var seen = new HashSet<long> { e.Pos.Key }; var q = new Queue<BlockPos>(); q.Enqueue(e.Pos); while (q.Count > 0 && seen.Count < 400)
        { var p = q.Dequeue(); foreach (var (x, y, z) in ItemsUtil.N6) if (p.TryOffset(x, y, z, out var n) && n.Loaded && BEH[n.Id] is ContainerBehavior && seen.Add(n.Key)) { q.Enqueue(n); if (BlockStates.Entity(n)?.Inv("slots") is { } s) yield return s; } }
    }
    static (Vessel v, int n, long at, List<ItemStack[]> l) aboard;
    /// <summary>Every chest of a ship (looked for again every second).</summary>
    static List<ItemStack[]> Aboard(Vessel v) { if (aboard.v != v || aboard.n != v.Ents.Count || Environment.TickCount64 - aboard.at > 1000) aboard = (v, v.Ents.Count, Environment.TickCount64, v.Ents.Values.Where(q => BEH[q.BlockId] is ContainerBehavior && q.Inv("slots") != null).Select(q => q.Inv("slots")).ToList()); return aboard.l; }
    /// <summary>How many of everything are there.</summary>
    internal static Dictionary<int, int> Has(BlockEntity e) { var d = new Dictionary<int, int>(); foreach (var inv in Stores(e)) foreach (var s in inv) if (s is { IsEmpty: false }) d[s.Item] = d.GetValueOrDefault(s.Item) + s.Count; return d; }
    static bool Take(BlockEntity e, int item)
    {
        foreach (var inv in Stores(e)) for (int i = 0; i < inv.Length; i++) if (inv[i] is { IsEmpty: false } s && s.Item == item) { if (--s.Count <= 0) inv[i] = null; return true; } return false;
    }
    static void Wants(BlockEntity e, Job j)
    {
        j.Short.Clear(); if (Free(e)) return; var need = new Dictionary<int, int>(); for (int i = 0; i < j.B.Pieces.Count; i++) if (!j.There[i] && !j.Shut[i]) { var p = j.B.Pieces[i]; need[p.Item] = need.GetValueOrDefault(p.Item) + 1; if (p.More > 0) need[p.More] = need.GetValueOrDefault(p.More) + 1; } var has = Has(e); foreach (var (i, n) in need) if (n > has.GetValueOrDefault(i)) j.Short[i] = n - has.GetValueOrDefault(i);
    }
    /// <summary>All of a structure's parts one carries into the builder (as far as they fit).</summary>
    public static int Load(BlockEntity e)
    {
        var j = Of(e); if (j.B == null) return 0; Wants(e, j); int moved = 0; foreach (var inv in new[] { PlayerInventory.Main, PlayerInventory.Hotbar }) for (int i = 0; i < inv.Length; i++) if (inv[i] is { IsEmpty: false } s && j.Short.GetValueOrDefault(s.Item) is > 0 and var n)
                { var one = new ItemStack(s.Item, Math.Min(n, s.Count), s.State); int put = 0; foreach (var to in Stores(e)) { int k = ItemsUtil.Insert(to, one); put += k; one.Count -= k; if (one.Count <= 0) break; } if (put == 0) continue; s.Count -= put; if (s.Count <= 0) inv[i] = null; j.Short[s.Item] = n - put; moved += put; }
        Wants(e, j); return moved;
    }

    // ---------- at work ----------
    public override bool Usable => true;
    public override void OnPlace(BlockPos p, int id) { var e = BlockStates.EntityOrNew(p, id); if (e != null && !GameMode.Survival) e.SetNum("free", 1); }
    public override bool OnUse(BlockPos p, int id, int state) { BlockStates.EntityOrNew(p, id); UI.OpenStructures(p); return true; }
    public override void OnBreak(BlockPos p, int id, int state) { if (BlockStates.Entity(p) is { } e) LetGo(e); }
    /// <summary>It has no more to do with the vessel it was at: as far as it is built, it is one.</summary>
    static void LetGo(BlockEntity e) { if (ShipOf(e) is { } v && v.Build == e) { bool flies = v.Carrier is { Asleep: false }; v.Build = null; v.Home = false; if (flies) v.Asleep = false; } e.SetNum("vessel", 0); }
    /// <summary>Another structure to build (null: none).</summary>
    public static void Choose(BlockEntity e, string name) { if (e.Text == (name ?? "")) return; LetGo(e); e.Text = name ?? ""; foreach (string k in new[] { "build", "next", "done", "placed" }) e.SetNum(k, 0); }
    /// <summary>It begins, or goes on; what is in the way of that (null: nothing).</summary>
    public static string Start(BlockEntity e)
    {
        var j = Of(e); if (j.B == null) return j.Why ?? "CHOOSE A STRUCTURE FIRST"; if (j.Why != null) return j.Why; if (e.Num("vessel") > 0 && (ShipOf(e) is not { } v || v.Build != e && v.Build != null || e.Num("done") > 0)) e.SetNum("vessel", 0); Survey(e, j); if (j.Built == j.B.Pieces.Count) return "IT STANDS THERE ALREADY, WHOLE";
        if (e.Pos.V != 0 && !Apart(e, j.B) && j.Blocked == j.B.Pieces.Count - j.Built) return j.Loose > 0 ? "IT TOUCHES THE SHIP NOWHERE: MOVE IT AGAINST IT" : "THERE IS NO ROOM FOR IT"; if (Apart(e, j.B) && ShipOf(e) == null && j.Blocked > 0) return $"{j.Blocked} OF ITS BLOCKS HAVE NO ROOM THERE: MOVE IT OR CLEAR THE PLACE"; if (j.Blocked == j.B.Pieces.Count - j.Built) return "THERE IS NO ROOM FOR IT"; e.SetNum("build", 1); e.SetNum("next", 0); e.SetNum("done", 0); j.Any = false; j.Idle = 0; return null;
    }
    public static void Stop(BlockEntity e) { e.SetNum("build", 0); var j = Of(e); j.Drones.ForEach(d => d.Piece = -1); j.Busy.Clear(); }
    /// <summary>Drones of it that are out.</summary>
    internal static int Crewed(BlockEntity e) => jobs.TryGetValue(e, out var j) ? j.Drones.Count(d => d.Out) : 0;
    internal static int CrewOf(BlockEntity e) => Crew(e);
    static int Crew(BlockEntity e) => Math.Clamp((int)e.Num("drones"), 1, DroneSteps[^1]);

    public void Plan(BlockEntity e, double dt, ref EnergyPlan p) { if (e.Num("build") < .5 || !e.Pos.Loaded) return; var j = Of(e); if (j.B == null || j.Why != null) return; p.Demand = Math.Max(j.Drones.Count(d => d.Piece >= 0), j.Idle > 0 ? 0 : 1) * DronePower * dt; }
    public void Settle(BlockEntity e, double dt, double made, double got) { var j = Of(e); double want = Math.Max(1, j.Drones.Count(d => d.Piece >= 0)) * DronePower * dt; j.Share = e.Num("build") > .5 ? Math.Clamp(got / Math.Max(1e-9, want), 0, 1) : 0; WaterMachines.Show(e, "power", got / dt); }
    public override void OnTick(BlockEntity e, double dt)
    {
        if (e.Num("build") < .5 || !e.Pos.Loaded) return; var j = Of(e); if (j.B == null) { if (j.Why != null) e.SetNum("build", 0); return; } if (ShipOf(e) is { } mine && mine.Build == null && e.Num("done") < .5) mine.Build = e; // (loaded again in the middle of it)
        int crew = Crew(e); while (j.Drones.Count < crew) { var d0 = new Drone(); d0.Goes(e, e.Pos.Center); j.Drones.Add(d0); } while (j.Drones.Count > crew) { if (j.Drones[^1].Piece >= 0) j.Busy.Remove(j.Drones[^1].Piece); j.Drones.RemoveAt(j.Drones.Count - 1); }
        bool free = Free(e); Dictionary<int, int> has = null; bool work = false; if (Environment.TickCount64 - j.Shown > (j.B.Cells.Length > 2000 ? 10000 : 3000)) Survey(e, j); // (what was in the way may be gone, land far off loaded)
        if (j.Idle > 0) { j.Idle -= dt; if (j.Idle > 0) return; Survey(e, j); } foreach (var d in j.Drones)
        {
            if (d.Piece >= 0)
            {
                work = true; d.Done += dt * j.Share; if (d.Done < d.Takes) continue; var p = j.B.Pieces[d.Piece]; int n = d.Piece; d.Piece = -1; j.Busy.Remove(n); if (See(e, j, p) != Look.Free || !free && !(has ??= Has(e)).ContainsKey(p.Item)) continue; if (!Make(e, j, p)) continue;
                if (!free) { Take(e, p.Item); if (p.More > 0) Take(e, p.More); has = null; } j.There[n] = true; j.Built++; j.Any = true; j.Ver++; e.SetNum("placed", e.Num("placed") + 1);
            }
            Next(e, j, d, free, ref has); work |= d.Piece >= 0;
        }
        if (!work) Around(e, j);
    }
    /// <summary>The next piece for a drone: in turn, past what stands, has no room or lacks its part.</summary>
    static void Next(BlockEntity e, Job j, Drone d, bool free, ref Dictionary<int, int> has)
    {
        int at = (int)e.Num("next"); bool aboard = e.Pos.V != 0 && !Apart(e, j.B); for (int look = 0; at < j.B.Pieces.Count && look < 3000; at++, look++)
        {
            int n = j.Order != null && at < j.Order.Length ? j.Order[at] : at; if (j.There[n] || j.Busy.Contains(n)) continue; var p = j.B.Pieces[n]; if (See(e, j, p) is var s && s != Look.Free) { if (s == Look.There) { j.There[n] = true; j.Built++; j.Ver++; } else if (s == Look.Shut && !j.Shut[n]) { j.Shut[n] = true; j.Ver++; } continue; } if (aboard && !Holds(j, p)) continue; /* (what it hangs on is not there yet: the next time round) */ if (j.Shut[n]) { j.Shut[n] = false; j.Ver++; }
            if (!free) { has ??= Has(e); int i0 = p.Item, used = j.Busy.Count(b => j.B.Pieces[b].Item == i0); if (has.GetValueOrDefault(i0) <= used || p.More > 0 && has.GetValueOrDefault(p.More) <= 0) continue; } d.Piece = n; d.Done = 0; d.Takes = Secs(p.Mass); d.Out = true; j.Busy.Add(n); at++; break;
        }
        e.SetNum("next", at);
    }
    /// <summary>Once through: again for what was left out, or it is done, or it waits for what it lacks.</summary>
    static void Around(BlockEntity e, Job j)
    {
        if (e.Num("next") < j.B.Pieces.Count) return; e.SetNum("next", 0); bool any = j.Any; j.Any = false; Survey(e, j); if (any && j.Built + j.Blocked < j.B.Pieces.Count) return; if (j.Built + j.Blocked < j.B.Pieces.Count) { j.Idle = 2; return; } // (its parts are not there: it looks again in two seconds)
        e.SetNum("build", 0); e.SetNum("done", 1); Finish(e, j);
    }
    static V3 MiddleOf(Job j, Blueprint.Piece p) { V3 s = new(); foreach (int i in p.Cells) s += j.On.Point(j.B.Cells[i], .5, .5, .5); return s / p.Cells.Length; }
    /// <summary>A piece put where it goes, set as it was. False: somebody stands there.</summary>
    static bool Make(BlockEntity e, Job j, Blueprint.Piece p)
    {
        var b = j.B; V3 mid = MiddleOf(j, p); int id = b.Cells[p.Cells[0]].Id; bool me = P.on && !Pilot.Seated && (P.p - mid).Len < 4; var d = DEFS[id]; BlockPos main; bool apart = Apart(e, b); var host = Host(e); if (apart)
        {
            var v = ShipOf(e); if (v == null) { var g = j.On.Ghost; v = new Vessel { Name = Named(b.Name), Ex = g.Ex, Ey = g.Ey, Ez = g.Ez, Pos = g.Pos, Build = e, Home = false }; if (b.Extra != null) { VesselSave.LoadRing(v, b.Extra); VesselSave.LoadParts(v, b.Extra); v.Sas = (bool?)b.Extra["sas"] ?? true; v.BoostersFall = (bool?)b.Extra["boosters_fall"] ?? false; v.BoostersFeed = (bool?)b.Extra["boosters_feed"] ?? false; } } bool first = v.Count == 0;
            foreach (int i in p.Cells) { var c = b.Cells[i]; v.Set(c.X, c.Y, c.Z, c.Id, c.St, d.State.Entity.Count > 0 && d.Parts.Length == 0 ? Empty(new BlockEntity(default, id, d.State)) : null); } if (me && (P.ride == v ? Riding.Col(v, P.lp) : Pcol(P.p, HW))) { foreach (int i in p.Cells) { var c = b.Cells[i]; v.Set(c.X, c.Y, c.Z, 0); } return false; }
            if (first) { Vessels.Add(v); e.SetNum("vessel", v.Id); if (host != null) { v.Vel = Vessels.PointVel(host, mid); v.AngVel = host.AngVel; v.Flies = !host.Asleep; } } var c0 = b.Cells[p.Cells[0]]; main = v.At(c0.X, c0.Y, c0.Z);
        }
        else
        {
            var at = new List<BlockPos>(); foreach (int i in p.Cells) { if (!j.On.Ground(b.Cells[i], out var q)) return false; at.Add(q); } var was = at.Select(q => (q.Id, q.State)).ToList(); var st = p.Cells.Select(i => j.On.State(b.Cells[i])).ToArray(); if (d.Parts.Length > 0 && j.On.Turn != 0) st = Blueprint.PartStates(id, st[0], at.Select(q => (q.X, q.Y, q.Z)).ToList()) ?? st; for (int i = 0; i < at.Count; i++) if (host != null) host.Set(at[i].X, at[i].Y, at[i].Z, id, st[i], d.State.Entity.Count > 0 && d.Parts.Length == 0 ? Empty(new BlockEntity(default, id, d.State)) : null); else at[i].Set(id, st[i]); if (me && (host != null && P.ride == host ? Riding.Col(host, P.lp) : Pcol(P.p, HW))) { for (int i = 0; i < at.Count; i++) if (host != null) host.Set(at[i].X, at[i].Y, at[i].Z, was[i].Id, was[i].State); else at[i].Set(was[i].Id, was[i].State); host?.RecomputeBounds(); return false; } main = at[0]; if (host != null) { host.Asleep = false; host.SleepT = 0; }
        }
        // as if put down by hand: its machine, what it joins; then what was set on it (a drill rig doesn't begin to drill by itself)
        if (BEH[id] is not (DrillRigBehavior or BuilderBehavior)) BEH[id]?.OnPlace(main, id); foreach (int i in p.Cells) if (b.Set.TryGetValue(i, out var set)) { var q = apart ? ShipOf(e).At(b.Cells[i].X, b.Cells[i].Y, b.Cells[i].Z) : j.On.Ground(b.Cells[i], out var g) ? g : default; var be = BlockStates.EntityOrNew(d.Parts.Length > 0 ? Electric.MainPart(q) : q, id); Blueprint.Give(be, set); if (be != null && !apart && be.Num("car") > 0) { var (x, z) = Blueprint.Turned(j.On.Turn, (int)be.Num("cdx"), (int)be.Num("cdz")); be.SetNum("cdx", x); be.SetNum("cdz", z); } if (BEH[id] is SignBehavior && be != null) SignBehavior.Changed(be); }
        if (apart) { var v = ShipOf(e); VesselEditing.Neighbours(v, p.Cells.Select(i => (b.Cells[i].X, b.Cells[i].Y, b.Cells[i].Z)).ToList()); } else foreach (int i in p.Cells) if (j.On.Ground(b.Cells[i], out var q)) { if (host == null) Empty(d.Vessel?.Tank != null ? BlockStates.EntityOrNew(q, id) : null); BlockActions.NotifyNeighbors(q); }
        if (GridCache.IsGridId(id)) EnergyNet.Changed(); Sounds.Of(id, "place", main); Particles.Summon("block_built", mid, 1, ship: apart ? ShipOf(e) : host, block: id); return true;
    }
    /// <summary>A new tank comes full out of the creative window: one that is built is empty.</summary>
    static BlockEntity Empty(BlockEntity e) { if (e != null && DEFS[e.BlockId].Vessel?.Tank != null) e.SetNum("fill", 0); return e; }
    static string Named(string n) { string s = n; for (int i = 2; Vessels.All.Any(o => o.Name == s); i++) s = $"{n} {i}"; return s; }
    static void Finish(BlockEntity e, Job j)
    {
        var b = j.B; string left = j.Blocked > 0 ? $", {j.Blocked} blocks left out ({LeftOut(j).ToLowerInvariant()})" : ""; if (Apart(e, b))
        {
            if (ShipOf(e) is not { } v) return; BlockPos At(int i) => v.At(b.Cells[i].X, b.Cells[i].Y, b.Cells[i].Z); foreach (var (x, y) in b.Wires) Join(At(x), At(y)); v.Build = null; v.Home = false; v.RecomputeBounds(); VesselEditing.Reconnect(v); EnergyNet.Changed(); v.Asleep = false; v.SleepT = 0; e.SetNum("vessel", 0); UI.Note($"{v.Name} is built: {b.Blocks:N0} blocks, {Mass.Text(v.Mass)}{left}. Its tanks, chests and batteries are empty{(Host(e) is { } yard ? $". {yard.Name} has let go of it" : "")}", 7);
        }
        else
        {
            foreach (var c in b.Cells) if (BEH[c.Id] is ConnectingBehavior or StairsBehavior && j.On.Ground(c, out var q) && q.Id == c.Id) BEH[c.Id].OnPlace(q, c.Id); foreach (var (x, y) in b.Wires) if (j.On.Ground(b.Cells[x], out var p0) && j.On.Ground(b.Cells[y], out var p1)) Join(p0, p1); EnergyNet.Changed(); if (Host(e) is { } on) { on.RecomputeBounds(); UI.Note($"{b.Name} is built onto {on.Name}: {j.Built:N0} blocks{left}. {on.Name} weighs {Mass.Text(on.Mass)} now", 7); } else UI.Note($"{b.Name} is built: {b.Blocks:N0} blocks{left}", 7);
        }
        Sounds.Play("built", e.Pos.Center);
    }
    static void Join(BlockPos a, BlockPos b) { if (!Wires.At(a).Any(l => Wires.Same(l.A, b) || Wires.Same(l.B, b))) Wires.Connect(a, b); }

    /// <summary>How long it takes from here on (s), with all the power it wants.</summary>
    public static double Left(BlockEntity e) { var j = Of(e); if (j.B == null) return 0; double s = 0; for (int i = 0; i < j.B.Pieces.Count; i++) if (!j.There[i] && !j.Shut[i]) s += Secs(j.B.Pieces[i].Mass); return s / Crew(e); }
    /// <summary>What can't be built, and why.</summary>
    static string LeftOut(Job j) { int shut = j.Blocked - j.Loose - j.Banned; return string.Join(", ", new[] { (shut, "BLOCKS HAVE NO ROOM"), (j.Banned, "CAN'T BE ON A VESSEL"), (j.Loose, "WOULD HANG ON NOTHING") }.Where(q => q.Item1 > 0).Select(q => $"{q.Item1:N0} {q.Item2}")); }
    /// <summary>The vessel it built stands there still.</summary>
    internal static bool Stands(BlockEntity e, Job j) => j.B is { Ship: true } && Apart(e, j.B) && e.Num("done") > .5 && e.Num("build") < .5 && j.Blocked > 0;
    public static string State(BlockEntity e)
    {
        var j = Of(e); if (j.Why != null) return j.Why; if (j.B == null) return "CHOOSE A STRUCTURE"; int all = j.B.Pieces.Count; string so = $"{j.Built:N0} OF {all:N0} BLOCKS"; if (e.Num("build") > .5) return j.Idle > 0 && j.Short.Count > 0 ? $"{so}. IT WAITS FOR PARTS" : j.Idle > 0 && j.Away > 0 ? $"{so}. THE REST IS TOO FAR AWAY FROM YOU" : j.Share < .01 ? $"{so}. NO POWER: IT WANTS {Units.P(Crew(e) * DronePower)}" : $"BUILDING, {so}{(j.Share < .95 ? $", {j.Share * 100:0} % OF ITS POWER" : "")}";
        if (Stands(e, j)) return "IT IS BUILT. TAKE IT AWAY TO BUILD ANOTHER ONE"; return j.Built == all ? "IT STANDS, WHOLE" : j.Built > 0 ? so + (j.Loose + j.Banned > 0 ? ". " + LeftOut(j) : "") : j.Loose > 0 && j.Loose + j.Banned >= all ? "IT TOUCHES THE SHIP NOWHERE: MOVE IT AGAINST IT" : j.Blocked > 0 ? LeftOut(j) : "READY";
    }
    public override string Describe(BlockEntity e) => e.Text.Length == 0 ? "BUILDS SAVED STRUCTURES (RIGHT CLICK)" : $"{e.Text.ToUpperInvariant()}: {State(e)}";
}
