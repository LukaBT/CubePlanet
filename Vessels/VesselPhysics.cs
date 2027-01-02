namespace CubePlanet;

/// <summary>
/// Rigid-body flight of vessels (VESSELS.md section 4): fixed steps of <see cref="Step"/> s in the planet-centred frame, double precision.
/// Forces: gravity (PlanetBody, at the centre of mass), engine thrust at each burning engine (off-centre engines turn the vessel), flat-plate
/// drag on each of the six local face directions at its centre of pressure (fins behind the centre of mass keep it straight), steering torque
/// (reaction wheels and engine gimbal; SAS damps rotation). Ground contact: the vessel's outer corners against the planet's blocks, with
/// impulses (bounce 0.1, friction 0.8) at the touching points so it can tip over; an impact faster than a block's crash_speed breaks it.
/// </summary>
public static class VesselPhysics
{
    public const double Step = .02, Bounce = .1, Friction = .8;
    /// <summary>A vessel on the ground rocking slower than RockDamped (rad/s) loses its rock at RockDamp (1/s) per contact step.</summary>
    public const double RockDamped = .12, RockDamp = 3;
    /// <summary>Contacts bounce only when they hit faster than this (m/s): one resting on the ground settles (it doesn't rock on its corners).</summary>
    public const double BounceFrom = .5;
    /// <summary>Seconds over which the ground's push is smoothed into what is felt aboard (Vessel.ContactAcc).</summary>
    public const double ContactSmooth = .15;
    /// <summary>Test hooks: gravity as a function of the world point, air density (kg/m^3) and pressure (bar); no ground contact.</summary>
    public static Func<V3, V3> GravityOverride; public static double? DensityOverride, BarOverride; public static bool NoContacts;
    /// <summary>Tests with GravityOverride: its mu when it is an inverse-square pull (orbits on rails); null: never on rails.</summary>
    public static double? MuOverride;

    /// <summary>An engine or RCS thruster. Fuel: the fuel groups it touches (Info.FuelOf: tanks and the liquid pipes between them).</summary>
    public sealed class EngineCell { public int X, Y, Z; public long Key; public VesselPart.EngineDef D; public V3 Dir, At; public int Seg; public bool Out; public double Fire; public int[] Fuel = Array.Empty<int>(); }
    public sealed class TankCell { public int X, Y, Z; public string Prop; public int Seg, Fuel = -1; }
    public sealed class DecouplerCell { public int X, Y, Z; public V3 North; public double Impulse, Feed; public bool Even; } // (Feed: the propellant its pump line carries across, kg/s; Even: pistons that share the push so that what goes doesn't tumble)
    /// <summary>What a vessel is made of, worked out again whenever its cells change (Vessel.Ver). The parts (engines, tanks, ports...) at
    /// once; the drag silhouettes and the outer corners when first asked for (only in air, only near the ground: a big station placing a
    /// block need not work them out); segments only with decouplers (without, it is all one).</summary>
    public sealed class Info
    {
        public int Ver, PartVer; internal Vessel V; bool dragDone, shellDone;
        /// <summary>Only plain blocks changed since (Vessel.PartVer the same): the drag and the shell are made again when next asked for.</summary>
        internal void Reshaped(int ver) { Ver = ver; dragDone = false; shellDone = false; shell.Clear(); shellSeen = null; shellLeft = null; shellGrid = null; gridAt = 0; shellBoxes = null; if (Fins.Count > 0) Propulsion.Panels(V, Fins); } // (a wing's root put on or taken off)
        public readonly List<EngineCell> Engines = new(); public readonly List<TankCell> Tanks = new(); public readonly List<DecouplerCell> Decouplers = new();
        /// <summary>The engines it is flown with: all but its thrusters, and but those that push the other way (of a ship docked to it nose to nose), unless it has no others.</summary>
        public List<EngineCell> Main { get { if (main == null) { main = Engines.Where(e => !e.D.Rcs && e.Dir.Y > -.5).ToList(); if (main.Count == 0) main = Engines.Where(e => !e.D.Rcs).ToList(); } return main; } } List<EngineCell> main;
        /// <summary>Tank ports (their tanks are rooms: TankPortBehavior) and the fuel group each is in.</summary>
        public readonly List<(int x, int y, int z, int g)> FuelPorts = new();
        /// <summary>Ices that don't last in the warm (Frost).</summary>
        public readonly List<(int x, int y, int z)> Ices = new();
        /// <summary>Segment of each cell: the parts the vessel would fall into if every decoupler fired (a decoupler stays with its south side).</summary>
        public readonly Dictionary<long, int> Seg = new(); public readonly List<int> SegMinY = new();
        /// <summary>The boosters at its sides (<see cref="SideBoosters.Of"/>), found when first asked for.</summary>
        internal SideBoosters.Set Sides; internal bool SidesDone;
        /// <summary>Per local face direction (+x, -x, +y, -y, +z, -z): sum of drag_cd x 1 m^2 over the faces seen from that side, and their centre.</summary>
        public double[] CdA { get { EnsureDrag(); return cda; } }
        public V3[] Cp { get { EnsureDrag(); return cp; } }
        readonly double[] cda = new double[6]; readonly V3[] cp = new V3[6];
        /// <summary>Per face direction: sum of drag_cd (|d|^2 1 - d d^T) over those faces, d from the centre of pressure: the drag of a
        /// turning vessel spread along it (one end into the air, the other away), which damps its rotation.</summary>
        public double[][,] Spread { get { EnsureDrag(); return spread; } }
        readonly double[][,] spread = new double[6][,];
        /// <summary>Per face direction: each face of the silhouette (its middle, local) and its drag_cd: how much of it is in a liquid (Buoyancy.Under).</summary>
        public List<(V3 p, double cd)>[] Faces { get { EnsureDrag(); return faces; } }
        readonly List<(V3 p, double cd)>[] faces = { new(), new(), new(), new(), new(), new() };
        /// <summary>Per face direction: the same faces' cells as the vessel keeps them (a hull's skin in its band), and how squarely each faces that way (cos): what the air heats (Reentry).</summary>
        public List<(int x, int y, int z, double slope)>[] Skins { get { EnsureDrag(); return skins; } }
        readonly List<(int x, int y, int z, double slope)>[] skins = { new(), new(), new(), new(), new(), new() };
        /// <summary>Outer corners (local) and the cell each belongs to: what touches the ground.</summary>
        public List<(V3 p, int x, int y, int z)> Shell { get { if (!shellDone) { shellDone = true; shellSeen ??= new(); if (shellLeft == null) foreach (var c in V.Chunks.Values) MakeShell(V, c, shell, shellSeen); else foreach (var (c, _) in shellLeft) MakeShell(V, c, shell, shellSeen); shellSeen = null; shellLeft = null; } return shell; } }
        /// <summary>The corners <see cref="ShellNear"/>'s indices are of: all of them, or of a big vessel those round the places asked about so far.</summary>
        public List<(V3 p, int x, int y, int z)> ShellPart => V.Count > BigShell ? shell : Shell;
        /// <summary>From this many blocks on the shell is made by the chunks something is near (a ship beside a ring station of 1.1 million blocks had all
        /// of its shell made, 0.65 s, when the world opened and again after every block placed on it).</summary>
        const int BigShell = 20000;
        HashSet<(int, int, int)> shellSeen; List<(VesselChunk c, V3 mid)> shellLeft; int gridAt;
        void ShellRound(V3 c, double r)
        {
            if (shellDone) return; shellSeen ??= new(); shellLeft ??= V.Chunks.Values.Where(q => q.Count > 0).Select(q => (q, V.Point(q.CX * 16 + 8, q.CY * 16 + 8, q.CZ * 16 + 8))).ToList();
            for (int i = shellLeft.Count - 1; i >= 0; i--) { if ((shellLeft[i].mid - c).Len > r + 22) continue; MakeShell(V, shellLeft[i].c, shell, shellSeen); shellLeft[i] = shellLeft[^1]; shellLeft.RemoveAt(shellLeft.Count - 1); } // (22: a chunk's half diagonal, its cells round a ring up to 1.25 m wide, and a box)
            if (shellLeft.Count == 0) { shellDone = true; shellSeen = null; shellLeft = null; }
        }
        /// <summary>Is the shell made already (since the vessel's last change)?</summary>
        public bool HasShell => shellDone;
        readonly List<(V3 p, int x, int y, int z)> shell = new();
        /// <summary>The shell's corners within r of local point c (a superset: those in the 8 m boxes the sphere reaches; all of a small
        /// shell): what can touch another vessel there (VesselContacts). Ring cells' corners by where they are, bent onto the ring.</summary>
        public IEnumerable<int> ShellNear(Vessel v, V3 c, double r)
        {
            if (V.Count > BigShell) ShellRound(c, r);
            var sh = ShellPart;
            if (sh.Count < 600) { for (int i = 0; i < sh.Count; i++) yield return i; yield break; }
            MakeGrid(sh);
            int x0 = (int)Math.Floor((c.X - r) / 8), x1 = (int)Math.Floor((c.X + r) / 8), y0 = (int)Math.Floor((c.Y - r) / 8), y1 = (int)Math.Floor((c.Y + r) / 8), z0 = (int)Math.Floor((c.Z - r) / 8), z1 = (int)Math.Floor((c.Z + r) / 8);
            if ((double)(x1 - x0 + 1) * (y1 - y0 + 1) * (z1 - z0 + 1) > shellGrid.Count)
            {   // a sphere bigger than the shell's boxes: go through the boxes there are
                foreach (var (k, list) in shellGrid)
                {
                    int bx = (int)(k >> 42 & 0x1FFFFF), by = (int)(k >> 21 & 0x1FFFFF), bz = (int)(k & 0x1FFFFF);
                    if (bx >= 0x100000) bx -= 0x200000; if (by >= 0x100000) by -= 0x200000; if (bz >= 0x100000) bz -= 0x200000;
                    if (bx < x0 || bx > x1 || by < y0 || by > y1 || bz < z0 || bz > z1) continue;
                    foreach (int i in list) yield return i;
                }
                yield break;
            }
            for (int bx = x0; bx <= x1; bx++) for (int by = y0; by <= y1; by++) for (int bz = z0; bz <= z1; bz++)
                        if (shellGrid.TryGetValue(Vessel.CellKey(bx, by, bz), out var list)) foreach (int i in list) yield return i;
        }
        Dictionary<long, List<int>> shellGrid;
        void MakeGrid(List<(V3 p, int x, int y, int z)> sh)
        {
            if (shellGrid != null && gridAt >= sh.Count) return; shellGrid ??= new();
            for (int i = gridAt; i < sh.Count; i++)
            {
                V3 l = sh[i].p; long k = Vessel.CellKey((int)Math.Floor(l.X / 8), (int)Math.Floor(l.Y / 8), (int)Math.Floor(l.Z / 8));
                if (!shellGrid.TryGetValue(k, out var list)) shellGrid[k] = list = new(); list.Add(i);
            }
            gridAt = sh.Count;
        }
        /// <summary>Is all that a step asks for there (<see cref="Ready"/>)?</summary>
        internal bool IsReady(bool air, bool ground) => (!air || dragDone) && (!ground || V.Count > BigShell || shellDone && shellBoxes != null && (shell.Count < 600 || shellGrid != null));
        /// <summary>Works out now what its next step would ask for: the drag in air, the shell near the ground or another vessel.</summary>
        internal void Ready(bool air, bool ground) { if (air) EnsureDrag(); if (ground && V.Count <= BigShell) { _ = ShellBoxes; if (shell.Count >= 600) MakeGrid(shell); } }
        /// <summary>Can other threads look in its shell at the same time (made whole, nothing added as it is asked)?</summary>
        internal bool Whole => V.Count <= BigShell && shellDone && (shell.Count < 600 || shellGrid != null);
        /// <summary>The shell's corners by 8 m boxes (the lowest and highest of its corners along each axis, local: no further than they go, a
        /// hull's edge beside a quay; and their indices): Contacts passes a box in open sea or air by its own corners.</summary>
        public List<(V3 lo, V3 hi, List<int> idx)> ShellBoxes
        {
            get
            {
                if (shellBoxes != null && shellBoxesOf == Shell) return shellBoxes;
                var sh = Shell; var g = new Dictionary<(int, int, int), List<int>>();
                for (int i = 0; i < sh.Count; i++) { V3 l = sh[i].p; var k = ((int)Math.Floor(l.X / 8), (int)Math.Floor(l.Y / 8), (int)Math.Floor(l.Z / 8)); if (!g.TryGetValue(k, out var list)) g[k] = list = new(); list.Add(i); }
                shellBoxes = g.Values.Select(li => (new V3(li.Min(i => sh[i].p.X), li.Min(i => sh[i].p.Y), li.Min(i => sh[i].p.Z)), new V3(li.Max(i => sh[i].p.X), li.Max(i => sh[i].p.Y), li.Max(i => sh[i].p.Z)), li)).ToList(); shellBoxesOf = sh; return shellBoxes;
            }
        }
        List<(V3 lo, V3 hi, List<int> idx)> shellBoxes; object shellBoxesOf;
        void EnsureDrag() { if (!dragDone) { dragDone = true; MakeDrag(V, cda, cp, spread, faces, skins); } }
        public double WheelTorque;
        /// <summary>Propellers and fins (Propulsion): where each is and which way it pushes or faces (the vessel's frame).</summary>
        public readonly List<Propulsion.PropCell> Props = new(); public readonly List<Propulsion.FinCell> Fins = new();
        /// <summary>Wheels (WheelPhysics), and by cell (their tyres' corners are left out of the ground contacts while they stand on them).</summary>
        public readonly List<WheelPhysics.WheelCell> Wheels = new(); public readonly Dictionary<long, WheelPhysics.WheelCell> WheelAt = new();
        /// <summary>Rotors (Rotors), and gas turbines (GasTurbineBehavior: as engines, for the tanks their fuel lines reach).</summary>
        public readonly List<CubePlanet.Rotors.RotorCell> Rotors = new(); public readonly List<EngineCell> Turbines = new();
        /// <summary>Couplers (cell, the way its face looks, its strength in N) and pivots (cell, its facing): Joints.</summary>
        public readonly List<(int x, int y, int z, V3 n, double strength)> Couplers = new(); public readonly List<(int x, int y, int z, V3 n)> Pivots = new();
        /// <summary>Ballast tanks (CubePlanet.Ballast).</summary>
        public readonly List<CubePlanet.Ballast.Cell> Ballast = new(); public readonly List<CubePlanet.Balloons.Cell> Balloons = new();
        /// <summary>Tail hooks (Carriers).</summary>
        public readonly List<Carriers.HookCell> Hooks = new();
        /// <summary>Parachutes (Parachutes).</summary>
        public readonly List<Parachutes.Cell> Chutes = new();
        public (int x, int y, int z)? Pod;
        /// <summary>Docking ports: cell (a Docking Hatch: its main part), the local direction of the docking face, the middle of the cells
        /// of its face (cell coordinates; a 1 m port: its own cell) and its size (m).</summary>
        public readonly List<(int x, int y, int z, V3 n, V3 c, int size)> Ports = new();
        /// <summary>Most acceleration RCS gives along +x, -x, +y, -y, +z, -z per kg of vessel (N; divide by the mass).</summary>
        public readonly double[] RcsForce = new double[6];
    }
    public static Info Get(Vessel v)
    {
        var c = v.InfoCache; if (c != null && c.Ver == v.Ver) return c;
        if (c != null && c.PartVer == v.PartVer && c.Decouplers.Count == 0) { c.Reshaped(v.Ver); return c; } // (only plain blocks changed: the parts are as they were)
        return v.InfoCache = Analyse(v);
    }
    /// <summary>Does physics read this block as a part (Info: engines, tanks, decouplers, the pod, docking ports, wheels, and the fuel lines
    /// joining them)? Any other block placed or broken changes only the vessel's shape (drag, the shell), not its analysis.</summary>
    public static bool IsPart(int id) => id > 0 && DEFS[id] is { } d && (d.Vessel != null || BEH[id] is TankPortBehavior or HullFrameBehavior || IsFuelLine(id) || IsFeedthrough(id));

    internal static readonly V3[] Dirs = { new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1) };
    /// <summary>Local direction of a block's north face in its state (the engine nozzle, the decoupler's letting-go side).</summary>
    public static V3 NorthDir(BlockDefinition d, int state)
    {
        var f = d.State.Find("facing"); string s = f == null ? "north" : f.Values[f.Index((uint)state)];
        return s switch { "east" => Dirs[0], "west" => Dirs[1], "up" => Dirs[2], "down" => Dirs[3], "south" => Dirs[4], _ => Dirs[5] };
    }
    /// <summary>Which way an engine pushes (local; 0: it is none).</summary>
    public static V3 PushDir(int id, int state) => DEFS[id]?.Vessel?.Engine != null ? NorthDir(DEFS[id], state) * -1 : new V3();
    static (int, int, int) I3(V3 d) => ((int)Math.Round(d.X), (int)Math.Round(d.Y), (int)Math.Round(d.Z));
    /// <summary>Is the face between cells a and b (neighbours) cut by a decoupler (a decoupler lets go of the cell on its north side)?</summary>
    public static bool Cut(Vessel v, int ax, int ay, int az, int bx, int by, int bz)
    {
        bool C(int x, int y, int z, int nx, int ny, int nz)
        {
            int id = v.Get(x, y, z); var d = id > 0 ? DEFS[id] : null; if (d?.Vessel is not { Decoupler: true }) return false;
            return v.Next(x, y, z, Vessel.FaceOf(NorthDir(d, v.StateAt(x, y, z)))) == (nx, ny, nz); // its north face's neighbour (a ring's: across the seam too)
        }
        return C(ax, ay, az, bx, by, bz) || C(bx, by, bz, ax, ay, az);
    }

    /// <summary>
    /// A decoupler inside a hull's skin with its north face along the hull's axis cuts the whole hull across at that face: every hold
    /// across the plane (skin panels, plates, pipes, all of it), like the hot-staging ring between a big booster and its ship. Returns the
    /// plane's height in the vessel's y, or NaN for any other decoupler (it cuts only at its own north face).
    /// </summary>
    public static double HullCut(Vessel v, int x, int y, int z, V3 north)
    {
        if (v.Ring is not { Hull: true } r || v.InRing(x) || Math.Abs(north.Y) < .9) return double.NaN;
        int up = north.Y > 0 ? 1 : -1; if (!r.Inside(new V3(x + .5, y + .5, z + .5)) && !r.Inside(new V3(x + .5, y + up + .5, z + .5))) return double.NaN; // (in it, or on its end)
        if (v.Get(x, y + up, z) != 0 && !(OnSkin(v, r, x, y, z) && OnSkin(v, r, x, y + up, z))) return double.NaN; // (what only stands or hangs in the hull, a lander in its tube: the hull stays whole)
        return north.Y > 0 ? y + 1 : y;
    }
    /// <summary>Is this block, or what it holds together with (not past a decoupler), fixed to the hull's skin?</summary>
    static bool OnSkin(Vessel v, RingBand r, int x0, int y0, int z0)
    {
        var seen = new HashSet<long> { Vessel.CellKey(x0, y0, z0) }; var q = new Queue<(int x, int y, int z)>(); q.Enqueue((x0, y0, z0));
        while (q.Count > 0)
        {
            var (x, y, z) = q.Dequeue();
            if ((y == (int)Math.Round(r.Z0 + r.W) || y == (int)Math.Round((double)r.Z0) - 1) && HullFrameBehavior.Reach(r, x, z) is var (near, far) && near < r.Rout && far > r.Rin) return true; // (on the skin's end)
            for (int k = 0; k < 6; k++)
            {
                var (nx, ny, nz) = v.Next(x, y, z, k); if (v.Get(nx, ny, nz) == 0 || Cut(v, x, y, z, nx, ny, nz)) continue; if (v.InRing(nx)) return true;
                if (seen.Add(Vessel.CellKey(nx, ny, nz))) q.Enqueue((nx, ny, nz));
            }
        }
        return false;
    }
    /// <summary>Is a cell below a hull cut's plane (a skin panel by where its layer starts along the axis)?</summary>
    public static bool BelowCut(Vessel v, int x, int y, int z, double plane) => (v.InRing(x) && v.Ring != null ? v.Ring.Z0 + z : y) < plane - .5;
    /// <summary>The hull cuts of these decouplers (their planes; empty for ordinary decouplers).</summary>
    public static List<double> HullCuts(Vessel v, IEnumerable<DecouplerCell> ds)
    {
        var o = new List<double>(); if (v.Ring is not { Hull: true }) return o;
        foreach (var d in ds) { double c = HullCut(v, d.X, d.Y, d.Z, d.North); if (!double.IsNaN(c)) o.Add(c); }
        return o;
    }
    internal static bool Crosses(Vessel v, List<double> planes, int ax, int ay, int az, int bx, int by, int bz)
    {
        foreach (double pl in planes) if (BelowCut(v, ax, ay, az, pl) != BelowCut(v, bx, by, bz, pl)) return true;
        return false;
    }

    /// <summary>A fuel line: a liquid pipe (single, dual, large; the arms join it to tanks and engines: tag "fuel").</summary>
    public static bool IsFuelLine(int id) => id > 0 && DEFS[id] is { } d && d.HasTag("liquid_pipe") && d.Behavior == "connecting";
    /// <summary>A Pipe Feedthrough: an airtight wall block that fuel lines and gas pipes go through (tag "feedthrough").</summary>
    public static bool IsFeedthrough(int id) => id > 0 && (DEFS[id]?.HasTag("feedthrough") ?? false);
    /// <summary>
    /// Fuel lines: an engine (or RCS thruster) burns only what reaches it. Tanks pass propellant to tanks they touch and along liquid pipes
    /// (a run of pipe carries hydrogen and oxygen both); an engine takes from the tanks and pipes touching it. Each such connected set of
    /// tanks and pipes is a fuel group (TankCell.Fuel); an engine burns from the groups it touches (EngineCell.Fuel). A decoupler is
    /// neither, so stages stay apart.
    /// </summary>
    /// <summary>Does this cell pass propellant on (FuelGroups): a tank, a fuel line, a tank port, a hull frame (its hull's fuel manifold), or a
    /// docking port or hatch (two docked ships' lines join through theirs: a depot refuels a ship through a Propellant Pump), or a Pipe
    /// Feedthrough (a fuel line through a wall).</summary>
    public static bool ConductsFuel(Vessel v, int x, int y, int z)
    {
        int id = v.Get(x, y, z); if (id <= 0) return false; var d = DEFS[id];
        return d?.Vessel?.Tank != null || d?.Vessel is { DockingPort: true } || IsFuelLine(id) || BEH[id] is TankPortBehavior or HullFrameBehavior || IsFeedthrough(id);
    }
    static void FuelGroups(Vessel v, Info inf)
    {
        var group = new Dictionary<long, int>(); var nb = new List<(int x, int y, int z)>(); int n = 0;
        bool Conducts(int x, int y, int z) => ConductsFuel(v, x, y, z);
        var seeds = inf.Tanks.Select(t => (t.X, t.Y, t.Z)).Concat(inf.FuelPorts.Select(p => (p.x, p.y, p.z))).ToList();
        foreach (var (sx0, sy0, sz0) in seeds)
        {
            if (group.ContainsKey(Vessel.CellKey(sx0, sy0, sz0))) continue;
            var q = new Queue<(int, int, int)>(); q.Enqueue((sx0, sy0, sz0)); group[Vessel.CellKey(sx0, sy0, sz0)] = n;
            while (q.Count > 0)
            {
                var (cx, cy, cz) = q.Dequeue(); v.Around(cx, cy, cz, nb); // (across a ring's seam from either side)
                foreach (var (nx, ny, nz) in nb) { long nk = Vessel.CellKey(nx, ny, nz); if (!group.ContainsKey(nk) && Conducts(nx, ny, nz)) { group[nk] = n; q.Enqueue((nx, ny, nz)); } }
            }
            n++;
        }
        foreach (var t in inf.Tanks) t.Fuel = group[Vessel.CellKey(t.X, t.Y, t.Z)];
        for (int i = 0; i < inf.FuelPorts.Count; i++) { var p = inf.FuelPorts[i]; inf.FuelPorts[i] = (p.x, p.y, p.z, group[Vessel.CellKey(p.x, p.y, p.z)]); }
        foreach (var e in inf.Engines.Concat(inf.Turbines))
        {
            v.Around(e.X, e.Y, e.Z, nb); var gs = new HashSet<int>();
            foreach (var (nx, ny, nz) in nb) if (group.TryGetValue(Vessel.CellKey(nx, ny, nz), out int g)) gs.Add(g);
            e.Fuel = gs.ToArray();
        }
    }

    static Info Analyse(Vessel v)
    {
        var inf = new Info { Ver = v.Ver, PartVer = v.PartVer, V = v };
        foreach (var (x, y, z, id, st) in v.Made())
        {
            if (Frost.Is[id]) inf.Ices.Add((x, y, z)); if (BEH[id] is TankPortBehavior) inf.FuelPorts.Add((x, y, z, -1)); // (a tank port has no vessel part: before the parts)
            var d = DEFS[id]; var p = d?.Vessel; if (p == null) continue;
            // its place and push in the vessel's frame (a ring cell's bent onto the ring)
            if (p.Engine != null) inf.Engines.Add(new EngineCell { X = x, Y = y, Z = z, Key = Vessel.CellKey(x, y, z), D = p.Engine, Dir = -v.CellDir(x, y, z, NorthDir(d, st)), At = v.Point(x + .5, y + .5, z + .5) });
            if (p.Tank != null) inf.Tanks.Add(new TankCell { X = x, Y = y, Z = z, Prop = p.Tank.Propellant });
            if (p.Decoupler) inf.Decouplers.Add(new DecouplerCell { X = x, Y = y, Z = z, North = NorthDir(d, st), Impulse = p.DecouplerImpulse, Feed = p.DecouplerFeed, Even = p.DecouplerEven });
            if (p.Command && inf.Pod == null) { inf.Pod = (x, y, z); if (d.Cabin != null) { var q = Cabin.Seat(v.At(x, y, z)); inf.Pod = (q.X, q.Y, q.Z); } } // (a cabin: its pilot's seat)
            if (p.DockingPort && !v.InRing(x) && (d.Parts.Length == 0 || d.PartOf((uint)st) == 0)) // none on a ring's curved band (VesselEditing.Place)
            {
                V3 c = new(x, y, z);
                if (d.Parts.Length > 0) { var ps = VesselEditing.Parts(v, x, y, z); c = new V3(ps.Average(q => q.x), ps.Average(q => q.y), ps.Average(q => q.z)); }
                inf.Ports.Add((x, y, z, NorthDir(d, st), c, Math.Max(1, (int)Math.Round(p.DockingSize))));
            }
            inf.WheelTorque += p.WheelTorque;
            if (p.Prop != null || p.Fin != null)
            {
                V3 at = v.Point(x + .5, y + .5, z + .5);
                if (p.Prop != null) inf.Props.Add(new Propulsion.PropCell { X = x, Y = y, Z = z, D = p.Prop, Dir = -Propulsion.Turned(v, x, y, z, id, st, new V3(0, 0, -1)), At = at }); // (it pushes away from its north face, as an engine; Ahead: whichever way round it was put on)
                if (p.Fin != null) { var (fnn, hinge) = Propulsion.FinAxes(v, x, y, z, id, st, p.Fin); inf.Fins.Add(new Propulsion.FinCell { X = x, Y = y, Z = z, D = p.Fin, N = fnn, Hinge = hinge, At = at }); }
            }
            if (p.Wheel != null) { var wc = WheelPhysics.Make(v, x, y, z, id, st, p.Wheel); inf.Wheels.Add(wc); inf.WheelAt[wc.Key] = wc; }
            if (p.Rotor != null) inf.Rotors.Add(CubePlanet.Rotors.Make(v, x, y, z, id, st, p.Rotor));
            if (p.Turbine != null) inf.Turbines.Add(new EngineCell { X = x, Y = y, Z = z, Key = Vessel.CellKey(x, y, z), At = v.Point(x + .5, y + .5, z + .5) });
            if (p.Coupler && !v.InRing(x)) inf.Couplers.Add((x, y, z, NorthDir(d, st), p.CouplerStrength));
            if (p.Pivot && !v.InRing(x)) inf.Pivots.Add((x, y, z, NorthDir(d, st)));
            if (p.Ballast != null) inf.Ballast.Add(CubePlanet.Ballast.Make(v, x, y, z, p.Ballast)); if (p.Balloon != null) inf.Balloons.Add(new() { X = x, Y = y, Z = z, D = p.Balloon });
            if (p.Parachute != null) inf.Chutes.Add(Parachutes.Make(v, x, y, z, id, st, p.Parachute));
            if (p.Hook != null) inf.Hooks.Add(Carriers.MakeHook(v, x, y, z, p.Hook));
        }
        // (which way ahead is, somebody at a helm knows: its propellers and driven wheels push that way with the throttle up, whichever way round they were put on)
        if ((inf.Props.Count > 0 || inf.Wheels.Count > 0) && inf.Pod is { } hp && DEFS[v.Get(hp.x, hp.y, hp.z)]?.Vessel is { NoseForward: true })
        {
            V3 nose = Propulsion.Axes(v, hp.x, hp.y, hp.z, v.Get(hp.x, hp.y, hp.z), v.StateAt(hp.x, hp.y, hp.z)).north; foreach (var w in inf.Props) if (M.Dot(w.Dir, nose) < -.7) w.Dir = w.Dir * -1; foreach (var w in inf.Wheels) if (M.Dot(w.Front, nose) < -.7) w.Front = w.Front * -1;
        }
        // segments: flood fill with every decoupler's north face cut (none: one segment)
        var planes = HullCuts(v, inf.Decouplers); // (a decoupler on a hull's axis: the whole hull apart there)
        if (inf.Decouplers.Count == 0 || v.Rock != null) inf.SegMinY.Add(v.MinY); // (on a loose moon: VesselSplit.LetGo)
        else foreach (var (x, y, z, _, _) in v.Cells())
        {
            if (inf.Seg.ContainsKey(Vessel.CellKey(x, y, z))) continue;
            int s = inf.SegMinY.Count; inf.SegMinY.Add(y); var q = new Queue<(int, int, int)>(); q.Enqueue((x, y, z)); inf.Seg[Vessel.CellKey(x, y, z)] = s;
            while (q.Count > 0)
            {
                var (cx, cy, cz) = q.Dequeue(); inf.SegMinY[s] = Math.Min(inf.SegMinY[s], cy);
                for (int k = 0; k < 6; k++)
                {
                    int nx = v.Wrap(cx + DX[k]), ny = cy + DY[k], nz = cz + DZ[k]; long nk = Vessel.CellKey(nx, ny, nz); // around a ring: back to its start
                    if (v.Get(nx, ny, nz) == 0 || inf.Seg.ContainsKey(nk) || Cut(v, cx, cy, cz, nx, ny, nz) || planes.Count > 0 && Crosses(v, planes, cx, cy, cz, nx, ny, nz)) continue;
                    inf.Seg[nk] = s; q.Enqueue((nx, ny, nz));
                }
            }
        }
        foreach (var e in inf.Engines) e.Seg = inf.Seg.GetValueOrDefault(e.Key);
        foreach (var e in inf.Engines) if (e.D.Rcs) for (int k = 0; k < 6; k++) inf.RcsForce[k] += e.D.ThrustVac * Math.Max(0, M.Dot(e.Dir, Dirs[k]));
        foreach (var t in inf.Tanks) t.Seg = inf.Seg.GetValueOrDefault(Vessel.CellKey(t.X, t.Y, t.Z));
        FuelGroups(v, inf);
        if (inf.Fins.Count > 0) Propulsion.Panels(v, inf.Fins);
        return inf;
    }

    /// <summary>The drag area (m^2) of blocks put together that are no vessel of the world, seen from the direction k.</summary>
    internal static double DragArea(Vessel v, int k)
    {
        var a = new double[6]; var f = new List<(V3, double)>[6]; var s = new List<(int, int, int, double)>[6]; for (int i = 0; i < 6; i++) { f[i] = new(); s[i] = new(); }
        MakeDrag(v, a, new V3[6], new double[6][,], f, s); return a[k];
    }
    /// <summary>Drag: for each face direction the outermost cell of every line of cells along it (the silhouette from that side). A face
    /// in a staircase (the lines on both sides of it one or two blocks further out on one side and in on the other: a stepped bow, a
    /// stepped nose) is a slope: the air or water meets it at a slant and it takes cos^2 of it (Newton's: 1 / (1 + g^2), g the steps per
    /// block; at least 0.1).</summary>
    static void MakeDrag(Vessel v, double[] CdA, V3[] Cp, double[][,] Spread, List<(V3 p, double cd)>[] Faces, List<(int x, int y, int z, double slope)>[] Skins)
    {
        // (a direction a core, for more than a few hundred blocks: each has its own)
        if (v.Count > 400) Parallel.For(0, 6, Side); else for (int k = 0; k < 6; k++) Side(k);
        void Side(int k)
        {
            int ax = k / 2; bool pos = k % 2 == 0; var ends = new Dictionary<(int, int), (int x, int y, int z, double cd, (int x, int y, int z) raw, double sq)>(); var bent = new HashSet<(int, int)>();
            foreach (var (x0, y0, z0, cid, _) in v.Cells())
            {
                int x = x0, y = y0, z = z0; double noseK = 1;
                if (v.InRing(x))
                {
                    if (!v.Ring.Hull) continue; // a ring's band: no air drag (it lives in vacuum)
                    V3 m = v.Point(x + .5, y + .5, z + .5); x = (int)Math.Floor(m.X); y = (int)Math.Floor(m.Y); z = (int)Math.Floor(m.Z); // a hull's skin: as the straight cell its middle is in
                    if (ax == v.Ring.Axis && v.Ring.Nose > 0) { double sl = M.Dot(v.CellAxes(x0, y0, z0).y, Dirs[k]); noseK = Math.Max(.1, sl * sl); } // up its nose, along the axis: a slanted face (Newton's sin^2: a pointed nose cuts the air)
                }
                int along = ax == 0 ? x : ax == 1 ? y : z; var line = ax == 0 ? (y, z) : ax == 1 ? (x, z) : (x, y);
                double ccd = (DEFS[cid]?.DragCd ?? 1.05) * noseK;
                if (noseK != 1) bent.Add(line);
                if (!ends.TryGetValue(line, out var e)) { ends[line] = (x, y, z, ccd, (x0, y0, z0), noseK); continue; }
                int ea = ax == 0 ? e.x : ax == 1 ? e.y : e.z;
                if (pos ? along > ea : along < ea) ends[line] = (x, y, z, ccd, (x0, y0, z0), noseK);
            }
            // staircases: how far out each line's end is, against its neighbours' on both sides
            int Out((int x, int y, int z, double cd, (int x, int y, int z) raw, double sq) e) { int a = ax == 0 ? e.x : ax == 1 ? e.y : e.z; return pos ? a : -a; }
            var slanted = new List<((int, int) line, double k)>();
            foreach (var (line, e) in ends)
            {
                if (bent.Contains(line)) continue; // (a hull's nose: slanted already)
                int o = Out(e); double g2 = 0;
                for (int s = 0; s < 2; s++)
                {
                    var lo = s == 0 ? (line.Item1 - 1, line.Item2) : (line.Item1, line.Item2 - 1); var hi = s == 0 ? (line.Item1 + 1, line.Item2) : (line.Item1, line.Item2 + 1);
                    if (!ends.TryGetValue(lo, out var el) || !ends.TryGetValue(hi, out var eh)) continue;
                    int dl = o - Out(el), dh = Out(eh) - o;
                    if (dl * dh <= 0 || Math.Abs(dl) > 2 || Math.Abs(dh) > 2) continue; // (no step, a peak or a hollow, or a cliff: not a slope)
                    double g = (dl + dh) / 2.0; g2 += g * g;
                }
                if (g2 > 0) slanted.Add((line, Math.Max(.1, 1 / (1 + g2))));
            }
            foreach (var (line, sk) in slanted) { var e = ends[line]; ends[line] = (e.x, e.y, e.z, e.cd * sk, e.raw, e.sq * sk); }
            double sum = 0; V3 c = new(); Faces[k].Clear(); Skins[k].Clear();
            foreach (var (x, y, z, cd, raw, sq) in ends.Values) { Skins[k].Add((raw.x, raw.y, raw.z, Math.Sqrt(sq))); sum += cd; V3 fp = new V3(x + .5, y + .5, z + .5) + Dirs[k] * .5; c += fp * cd; Faces[k].Add((fp, cd)); }
            CdA[k] = sum; V3 mid = Cp[k] = sum > 0 ? c / sum : new V3();
            // a dished heat shield (a pod's underside): the air presses square onto it everywhere, so all of its push goes through the middle of the ball it is a piece of, far behind it: that keeps a pod
            // shield first (with the push at the shield itself, ahead of the ship's weight, it turned over and came down on its parachutes)
            double dished = 0, bend = 0; int nd = 0; foreach (var e in ends.Values) if (DEFS[v.Get(e.raw.x, e.raw.y, e.raw.z)]?.Heat is { Round: > 0 } hd && Reentry.Faces(v, e.raw.x, e.raw.y, e.raw.z, k)) { nd++; dished += e.cd; bend = Math.Max(bend, hd.Round); }
            if (nd > 0) Cp[k] -= Dirs[k] * (bend * 2 * Math.Sqrt(nd / Math.PI) * dished / sum);
            var J = new double[3, 3];
            foreach (var (x, y, z, cd, _, _) in ends.Values)
            {
                V3 d = new V3(x + .5, y + .5, z + .5) + Dirs[k] * .5 - mid;
                double[] a = { d.X, d.Y, d.Z }; double d2 = d.Len2;
                for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) J[i, j] += cd * ((i == j ? d2 : 0) - a[i] * a[j]);
            }
            Spread[k] = J;
        }
    }
    /// <summary>Shell: the corners of every cell with an open face, where they are in the vessel's frame: a band's (a ring's, a hull's
    /// skin) bent onto it. (They were its cells' raw coordinates, 524 km out along x for band cells: a hull ship's skin never touched the
    /// ground, and once every turn of a ring its corners lined up with the ring's own band and "hit" it at hundreds of m/s, breaking
    /// blocks and holding a ship just undocked to the station.)</summary>
    static void MakeShell(Vessel v, VesselChunk c0, List<(V3 p, int x, int y, int z)> shell, HashSet<(int, int, int)> seen)
    {
        for (int ci = 0; ci < c0.Ids.Length; ci++)
        {
            if (c0.Ids[ci] == 0) continue; int x = c0.CX * 16 + (ci & 15), y = c0.CY * 16 + (ci >> 8), z = c0.CZ * 16 + ((ci >> 4) & 15);
            bool open = false; for (int k = 0; k < 6 && !open; k++) open = v.Get(x + DX[k], y + DY[k], z + DZ[k]) == 0;
            if (!open) continue;
            bool band = v.Ring != null && v.InRing(x);
            for (int i = 0; i < 8; i++) { var c = (x + (i & 1), y + ((i >> 1) & 1), z + ((i >> 2) & 1)); if (seen.Add(c)) { var raw = new V3(c.Item1, c.Item2, c.Item3); shell.Add((band ? v.Point(raw) : raw, x, y, z)); } }
        }
    }
    /// <summary>A shell corner moved a share f of the way into its own cell (toward the cell's middle, bent like it on a band).</summary>
    public static V3 Inward(Vessel v, (V3 p, int x, int y, int z) s, double f)
    {
        V3 mid = v.Ring != null && v.InRing(s.x) ? v.Point(s.x + .5, s.y + .5, s.z + .5) : new V3(s.x + .5, s.y + .5, s.z + .5);
        return s.p + (mid - s.p) * f;
    }

    // ---------- 3 x 3 helpers (world inertia = R I R^T, R = the frame's axes as columns) ----------
    public static double[,] WorldInertia(Vessel v)
    {
        var I = v.Inertia(); var R = new[,] { { v.Ex.X, v.Ey.X, v.Ez.X }, { v.Ex.Y, v.Ey.Y, v.Ez.Y }, { v.Ex.Z, v.Ey.Z, v.Ez.Z } };
        var o = new double[3, 3];
        for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) { double s = 0; for (int a = 0; a < 3; a++) for (int b = 0; b < 3; b++) s += R[i, a] * I[a, b] * R[j, b]; o[i, j] = s; }
        return o;
    }
    public static V3 Mul(double[,] A, V3 x) => new(A[0, 0] * x.X + A[0, 1] * x.Y + A[0, 2] * x.Z, A[1, 0] * x.X + A[1, 1] * x.Y + A[1, 2] * x.Z, A[2, 0] * x.X + A[2, 1] * x.Y + A[2, 2] * x.Z);
    public static double[,] Inv(double[,] a)
    {
        double det = a[0, 0] * (a[1, 1] * a[2, 2] - a[1, 2] * a[2, 1]) - a[0, 1] * (a[1, 0] * a[2, 2] - a[1, 2] * a[2, 0]) + a[0, 2] * (a[1, 0] * a[2, 1] - a[1, 1] * a[2, 0]);
        if (Math.Abs(det) < 1e-30) return new double[3, 3];
        double k = 1 / det; var o = new double[3, 3];
        o[0, 0] = (a[1, 1] * a[2, 2] - a[1, 2] * a[2, 1]) * k; o[0, 1] = (a[0, 2] * a[2, 1] - a[0, 1] * a[2, 2]) * k; o[0, 2] = (a[0, 1] * a[1, 2] - a[0, 2] * a[1, 1]) * k;
        o[1, 0] = (a[1, 2] * a[2, 0] - a[1, 0] * a[2, 2]) * k; o[1, 1] = (a[0, 0] * a[2, 2] - a[0, 2] * a[2, 0]) * k; o[1, 2] = (a[0, 2] * a[1, 0] - a[0, 0] * a[1, 2]) * k;
        o[2, 0] = (a[1, 0] * a[2, 1] - a[1, 1] * a[2, 0]) * k; o[2, 1] = (a[0, 1] * a[2, 0] - a[0, 0] * a[2, 1]) * k; o[2, 2] = (a[0, 0] * a[1, 1] - a[0, 1] * a[1, 0]) * k;
        return o;
    }
    /// <summary>Angular momentum about the vessel's own centre of mass (world).</summary>
    public static V3 SpinMomentum(Vessel v) => Mul(WorldInertia(v), v.AngVel);

    // ---------- stepping ----------
    /// <summary>Runs every awake vessel for dt seconds of game time (time warp included) in steps of at most Step (at most 250 a frame).</summary>
    public static void Tick(double dt)
    {
        if (Vessels.All.Count == 0 || dt <= 0) { Sky.Coast(Math.Max(0, dt)); return; }
        if (dt > LongestTick) { LongTick(dt); return; }
        double most = Math.Min(LongestTick, Math.Min(Math.Min(LaunchAutopilot.MaxDt, OrbitAutopilot.MaxDt), Math.Min(Math.Min(LandingAutopilot.MaxDt, DockAutopilot.MaxDt), Math.Min(MoonPilot.MaxDt, Math.Min(AirlessPilot.MaxDt, Math.Min(CapsuleReturn.MaxDt, Math.Min(BurnPlan.MaxDt, Math.Min(PlacePilot.MaxDt, Pointing.MaxDt)))))))); // the autopilots steer in short steps (time warp would give them one long one a frame)
        if (dt > most * 1.0001) { int k = Math.Min((int)Math.Ceiling(dt / most), 400); for (int i = 0; i < k; i++) { TickOnce(dt / k); if (TimeWarp.Come) break; } return; }
        VesselContacts.Find(dt); // vessels near each other step together, a step at a time (each would take all its steps before the next moved)
        if (VesselContacts.Any && dt > Step * 1.0001) { int k = Math.Min((int)Math.Ceiling(dt / Step), 400); for (int i = 0; i < k; i++) { TickOnce(dt / k); if (TimeWarp.Come) break; } return; }
        TickOnce(dt);
    }
    /// <summary>A frame of high time warp: tick after tick, each as long as what happens next allows (an autopilot's burn, the edge of a sphere of influence), and
    /// when all vessels only coast no shorter than that. What doesn't fit in so many ticks is left out: the clock goes by the ticks.</summary>
    static void LongTick(double dt)
    {
        for (int i = 0; i < 400 && dt > 1e-9; i++)
        {
            double most = Math.Min(Math.Min(Math.Min(LaunchAutopilot.MaxDt, OrbitAutopilot.MaxDt), Math.Min(LandingAutopilot.MaxDt, DockAutopilot.MaxDt)), Math.Min(Math.Min(MoonPilot.MaxDt, Math.Min(AirlessPilot.MaxDt, Math.Min(CapsuleReturn.MaxDt, Math.Min(BurnPlan.MaxDt, Math.Min(PlacePilot.MaxDt, Pointing.MaxDt))))), Travel.MaxDt));
            if (most > LongestTick) { VesselContacts.Find(Math.Min(dt, most)); if (VesselContacts.Any || Vessels.All.Any(v => v.Count > 0 && !v.Asleep && v.Carrier == null && !(CanCoast(v) && Clear(v)))) most = LongestTick; } // (one that may meet another, turns, or comes down into the air or onto the ground: stepped)
            double t = dt / Math.Ceiling(dt / Math.Min(dt, most)); BurnPlan.Near = false; TickOnce(t); dt -= t; if (Travel.Due || BurnPlan.Near || TimeWarp.Come) return;
        }
    }
    /// <summary>Its tanks' liquid in its mass (TankPortBehavior.Lumps: unchanged, nothing is done). It was weighed only as its engines
    /// burned: a loaded ring station, its halves stepping through their bearing, weighed 478 kt without its 133 kt of hydrogen (the pod
    /// said 7.85 kt for its still part; its engines pushed it 28 % too hard; a ship docking at it sped it up).</summary>
    internal static void WeighTanks(Vessel v)
    {
        var inf = Get(v); if (inf.FuelPorts.Count > 0 || v.LumpMass > 0) TankPortBehavior.Lumps(v, inf.FuelPorts.Select(p => (p.x, p.y, p.z)));
    }
    /// <summary>Benches: each part of a tick timed and printed (CP_TICK_PROF).</summary>
    public static bool TickProf = Environment.GetEnvironmentVariable("CP_TICK_PROF") != null;
    /// <summary>Block entities a vessel weighs again each step (Vessel.RefreshContents).</summary>
    public const int MassSlice = 256;
    /// <summary>The longest tick taken in one go (s): a vessel that can't coast moves at most 250 steps of 0.1 s in one, and a longer tick's
    /// rest was lost (a ring station stepping through its bearing fell 52 km behind in each 60 s of a landing autopilot's wait).</summary>
    const double LongestTick = 20;
    /// <summary>What the steps of all that changed since the last tick will ask for, worked out side by side first (a ship blown into thirty pieces: each
    /// one's parts, drag, shell and which of its corners are near another were worked out one after the other as they were stepped, 60 ms and more).
    /// Each vessel's is its own, made only from its blocks.</summary>
    static void MakeReady()
    {
        List<(Vessel v, bool air, bool ground)> l = null;
        foreach (var v in Vessels.All)
        {
            if (v.Count == 0 || v.Asleep || !Finite(v)) continue; V3 c = v.ToWorld(v.CoM); bool ground = !OnRails(c, v.BoundsRadius * 2) || VesselContacts.Near(v), air = DensityAt(c) > 0;
            if (v.InfoCache is { } i && i.Ver == v.Ver && i.IsReady(air, ground)) continue; (l ??= new()).Add((v, air, ground));
        }
        if (l != null && (l.Count > 1 || l[0].v.Count > 400)) { l.Sort((a, b) => b.v.Count.CompareTo(a.v.Count)); VesselMesh.SideBySide(l.Count, double.PositiveInfinity, i => Get(l[i].v).Ready(l[i].air, l[i].ground)); }
        VesselContacts.MakeReady();
    }
    /// <summary>Does its orbit, as it flies now, stay over the ground and the air all the way round?</summary>
    internal static bool Clear(Vessel v) { double mu = RailMu; V3 c = v.ToWorld(v.CoM); if (mu <= 0 || !OnRails(c, v.BoundsRadius * 2)) return false; return Kepler.Shape(c, Turning.Seen(c, v.Vel), mu).peri - v.BoundsRadius * 2 > R + Math.Max(HMAX + 64, World.Void ? 0 : LaunchAutopilot.AirTop); }
    static void TickOnce(double dt)
    {
        bool prof = TickProf; long T() => System.Diagnostics.Stopwatch.GetTimestamp(); double Ms(long t0) => (T() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        long tp = T(); LaunchAutopilot.Step(dt); OrbitAutopilot.Step(dt); MoonPilot.Step(dt); TripPilot.Step(dt); AirlessPilot.Step(dt); CapsuleReturn.Step(dt); DockAutopilot.Step(dt); LandingAutopilot.Step(dt); PlacePilot.Step(dt); Pointing.Step(dt); VesselDocking.AssistStep(dt);
        Sky.Coast(dt); // (the ground turns on under the ships while they take this tick: the autopilots have seen it as it was before)
        if (prof) Console.WriteLine($"  TICKPROF autopilots {Ms(tp):0.0} ms");
        if (Bearings.All.Count > 0) Bearings.Prune();
        Joints.Tick(); var groups = Joints.Any ? Joints.Groups() : null; // (pivots cut, couplers meeting couple; vessels joined step together)
        tp = T(); VesselContacts.Find(dt); if (FastImpacts.Tick(VesselContacts.Pairs, dt)) VesselContacts.Find(dt); MakeReady(); if (prof) Console.WriteLine($"  TICKPROF contacts.find {Ms(tp):0.0} ms, near {VesselContacts.Any}");
        foreach (var v in Vessels.All.ToList())
        {
            if (!Vessels.All.Contains(v)) continue; if (v.Hot != null && (v.Asleep || CanCoast(v))) Reentry.Rest(v, dt);
            if (groups != null && groups.TryGetValue(v, out var grp)) { if (grp[0] == v) { tp = T(); StepGroup(grp, dt); if (prof) Console.WriteLine($"  TICKPROF group of {v.Name} ({grp.Count}) {Ms(tp):0.0} ms"); } continue; }
            tp = T(); string what = "";
            if (!Finite(v)) { Console.WriteLine($"VESSEL {v.Name} ({v.Count} blocks) lost: its place or speed was no number (pos {v.Pos.X}, vel {v.Vel.X}, turning {v.AngVel.X}, mass {v.Mass})"); Vessels.Remove(v); continue; } // (never a crash of the game)
            v.RefreshContents(dt > 1 ? MassSlice * 16 : MassSlice); if (Pilot.V == v) Pilot.UpdateMass(); // (at a high time warp there are few ticks: what a burn used was weighed days later)
            WeighTanks(v); // (every vessel: a ring station's halves step through their bearing, and one asleep doesn't step at all)
            if (prof) what += $"refresh {Ms(tp):0.0} ";
            if (Bearings.Of(v) is { } br) { if (br.Spine == v) { br.Ring.RefreshContents(MassSlice); Bearings.Step(br, dt); } if (prof) Console.WriteLine($"  TICKPROF {v.Name} ({v.Count}) {what}bearing {Ms(tp):0.0} ms"); continue; } // a ring and its spine move as one (Bearings)
            if (v.Carrier != null) { v.Rail = null; continue; } // (still being built: it goes along, below)
            if (v.Rock != null) { v.Vel = v.AngVel = v.Accel = v.AngAcc = new V3(); continue; } /* (a loose moon stays where it is) */ if (v.Asleep && !Wakes(v)) { Buoyancy.Keep(v); if (prof) Console.WriteLine($"  TICKPROF {v.Name} ({v.Count}) asleep {Ms(tp):0.0} ms"); continue; }
            v.Asleep = false;
            if (CanCoast(v)) { Coast(v, dt); if (prof) Console.WriteLine($"  TICKPROF {v.Name} ({v.Count}) coast {Ms(tp):0.0} ms"); continue; }
            int n = Math.Clamp((int)Math.Ceiling(dt / Step), 1, 250); double h = Math.Min(dt / n, .1);
            for (int i = 0; i < n && !v.Asleep && Vessels.All.Contains(v); i++) StepOnce(v, h);
            if (prof) Console.WriteLine($"  TICKPROF {v.Name} ({v.Count}) {what}{n} steps {Ms(tp):0.0} ms");
        }
        BuilderBehavior.Carry(); BurnPlan.After(dt); Pointing.After(); VesselContacts.FireStruck(); tp = T(); VesselDocking.Tick(dt); if (prof) Console.WriteLine($"  TICKPROF docking.tick {Ms(tp):0.0} ms");
    }

    /// <summary>Does it want to move (an engine burning, its RCS, a propeller, rotor or wheel motor with the throttle open): it wakes.</summary>
    internal static bool Wakes(Vessel v) => (v.Engines.Count > 0 && v.Throttle > 0) || v.Trans.Len2 != 0 || (v.Throttle != 0 && (Get(v).Props.Count > 0 || Get(v).Rotors.Count > 0 || Get(v).Wheels.Any(w => w.D.Power > 0)))
        || Carried(v);
    /// <summary>Asleep on a vessel (its wheels or its blocks on it) that is awake and moving: it wakes, to go with it.</summary>
    static bool Carried(Vessel v)
    {
        if (!v.Asleep) return false;
        foreach (var w in Get(v).Wheels) if (w.On is { Asleep: false } o && Vessels.All.Contains(o) && (o.Vel.Len2 > .0025 || o.AngVel.Len2 > 1e-6)) return true;
        return VesselContacts.RestsOn.TryGetValue(v, out var u) && !u.Asleep && Vessels.All.Contains(u) && (u.Vel.Len2 > .0025 || u.AngVel.Len2 > 1e-6);
    }
    /// <summary>Vessels joined (Joints) for dt s: together, a step at a time, each step their forces and contacts (the first halves of their
    /// steps), then the joints' impulses, then their moving; asleep all of them unless one wants to move (or moves at a joint: Joints.Wake
    /// wakes the other side). They fall asleep together: one that would sleep
    /// while another of them still moves stays awake, ready to (a carriage asleep on its bogies would hold them up as a wall: its weight
    /// gone from their wheels).</summary>
    static void StepGroup(List<Vessel> grp, double dt)
    {
        foreach (var u in grp) { u.RefreshContents(MassSlice); if (Pilot.V == u) Pilot.UpdateMass(); WeighTanks(u); }
        foreach (var u in grp) if (u.Asleep && Wakes(u)) u.Asleep = false;
        if (grp.All(u => u.Asleep)) { foreach (var u in grp) Buoyancy.Keep(u); return; }
        int n = Math.Clamp((int)Math.Ceiling(dt / Step), 1, 250); double h = Math.Min(dt / n, .1);
        for (int i = 0; i < n; i++)
        {
            var live = grp.Where(u => Vessels.All.Contains(u) && u.Count > 0).ToList(); if (live.Count == 0) break;
            Joints.Wake(live);
            var awake = live.Where(u => !u.Asleep).ToList(); var halves = new List<IEnumerator<int>>();
            foreach (var u in awake) { var it = StepParts(u, h).GetEnumerator(); if (it.MoveNext()) halves.Add(it); } // (forces and contacts)
            Joints.Solve(live, h);
            foreach (var it in halves) { it.MoveNext(); it.Dispose(); } // (moving)
            if (live.All(u => u.Asleep)) break;
            foreach (var u in awake) if (u.Asleep) { u.Asleep = false; u.SleepT = .5; } // (not yet: when all of them can)
        }
        foreach (var u in grp) if (u.Asleep) Buoyancy.Keep(u);
    }
    /// <summary>Coasting on rails: no engine, RCS, steering or autopilot, no air, and either not turning or spinning cleanly: about a principal
    /// axis (w along I w: no wobble, so the spin stays the same however long) with nothing for the SAS to do (off, or holding this spin).</summary>
    internal static bool CanCoast(Vessel v)
    {
        if ((v.Engines.Count > 0 && v.Throttle > 0) || v.Trans.Len2 > 0 || v.RcsTurn.Len2 > 0 || v.SpinTurn.Len2 > 0 || v.Pitch != 0 || v.Yaw != 0 || v.Roll != 0 || VesselDocking.Assist == v) return false;
        if (VesselContacts.Near(v) || Joints.Any && Joints.In(v)) return false; // another vessel within reach: stepped, to touch it (or joined to one)
        if (v.Count == 0 || v.Mass <= 0) return false;
        V3 w = v.AngVel + Turning.W; // (its turning among the stars)
        if (w.Len2 > 1e-12)
        {
            if (v.Sas && Get(v).WheelTorque > 0 && !(v.HoldSpin && (v.DirToWorld(v.SpinL) - w).Len <= 1e-6 + 1e-6 * w.Len)) return false; // the SAS would brake or change it
            V3 Lw = Mul(WorldInertia(v), w); if (M.Cross(w, Lw).Len > 1e-4 * w.Len * Lw.Len) return false; // wobbling: stepped
        }
        V3 c = v.ToWorld(v.CoM); return OnRails(c, v.BoundsRadius * 2) && DensityAt(c) == 0;
    }
    /// <summary>A coasting vessel moves along its orbit in one step however long (time warp), turning at its spin (exact for a clean spin).</summary>
    static void Coast(Vessel v, double dt)
    {
        V3 comL = v.CoM, comW = v.ToWorld(comL); v.Accel = new V3(); v.AngAcc = new V3();
        Kepler.Advance(ref v.Rail, ref comW, ref v.Vel, new V3(), dt, RailMu);
        V3 w = v.AngVel + Turning.W; double ang = w.Len * dt;
        if (ang > 1e-14) { V3 ax = w / w.Len; v.Ex = M.Rot(v.Ex, ax, ang); v.Ey = M.Rot(v.Ey, ax, ang); v.Ez = M.Rot(v.Ez, ax, ang); }
        if (Turning.W.Len2 > 0) { Turning.Back(ref v.Ex, ref v.Ey, ref v.Ez, dt); v.AngVel = Turning.Back(w, dt) - Turning.W; }
        Orthonormalise(v); v.Pos = comW - v.DirToWorld(comL); v.Home = false;
        foreach (var e in Get(v).Engines) e.Fire = 0;
    }

    /// <summary>What the last step saw (HUD, tests): outside pressure (bar), air density, thrust (N), ground contacts.</summary>
    public sealed class Telemetry { public double Bar, Rho, Thrust, Drag; public int Contacts; }
    public static readonly Telemetry Last = new();

    /// <summary>Gravity (m/s^2) at a world point: what vessels and the player in free flight fall with.</summary>
    /// <summary>Gravity felt aboard at world point w (m/s^2, world frame): a vessel at rest on the ground feels the planet's pull, a flying
    /// one only what its thrust and drag add (minus a tiny tidal part): nothing in orbit.</summary>
    /// A spinning vessel adds its spin's part (<see cref="Spin"/>): rel is the velocity relative to the vessel's material at w (world frame;
    /// zero for something resting aboard), which gives the Coriolis part.
    public static V3 FeltAt(Vessel v, V3 w, V3 rel = default)
    {
        if (v.Asleep) return GravityAt(w);
        V3 com = v.ToWorld(v.CoM);
        return GravityAt(w) - GravityAt(com) - v.Accel + Spin(v, w - com, rel);
    }
    /// <summary>
    /// The part of the felt gravity a turning vessel adds (world frame, m/s^2) at r from its centre of mass, for something moving at rel
    /// relative to the vessel there: what its own frame turning makes things do. Outward from the spin axis -w x (w x r) (w^2 times the
    /// distance from the axis: a ring's floor), sideways -2 w x rel (Coriolis: running along the spin makes you heavier, against it lighter;
    /// jumps and drops curve) and -a x r while the spin changes (spinning up pushes you back along the floor). Zero when not turning.
    /// </summary>
    public static V3 Spin(Vessel v, V3 r, V3 rel)
    {
        V3 w = v.AngVel + Turning.W; if (w.Len2 < 1e-18 && v.AngAcc.Len2 < 1e-18) return new V3();
        return -M.Cross(w, M.Cross(w, r)) - M.Cross(w, rel) * 2 - M.Cross(v.AngAcc, r);
    }
    /// <summary>Spin rate (rad/s), the gravity it makes at the vessel's outermost corner (m/s^2) and that corner's distance from the spin axis
    /// through the centre of mass (m): the HUD's spin line.</summary>
    public static (double w, double g, double r) SpinInfo(Vessel v)
    {
        V3 com = v.CoM, comW = v.ToWorld(com), spin = v.AngVel + (Outside(comW) ? Turning.W : new V3()); double w = spin.Len; if (w < 1e-9) return (0, 0, 0);
        V3 ax = spin / w; double far = 0;
        foreach (var (p, _, _, _) in Get(v).Shell) { V3 d = v.ToWorld(p) - comW; far = Math.Max(far, (d - ax * M.Dot(d, ax)).Len); }
        return (w, w * w * far, far);
    }
    /// <summary>What a body moving with vel against the ground falls with there: gravity, and what the ground's turning makes of its path.</summary>
    public static V3 FallAt(V3 p, V3 vel) => GravityAt(p) + Turning.Pull(p, vel);
    public static V3 GravityAt(V3 p) => GravityOverride?.Invoke(p) ?? p / -p.Len * PlanetBody.Gravity(p.Len);
    /// <summary>mu (m^3/s^2) of the gravity orbits follow; 0 when gravity is not mu / r^2 (a test's uniform pull).</summary>
    public static double RailMu => GravityOverride == null ? PlanetBody.Mu : MuOverride ?? 0;
    /// <summary>Above the highest ground (plus the body's size and a margin), gravity is exactly mu / r^2 and nothing can touch the
    /// ground: the centre of mass follows its orbit (Kepler.Advance) instead of steps. Lower, the steps of before (ground contacts).</summary>
    public static bool OnRails(V3 com, double size) => RailMu > 0 && com.Len - size > R + HMAX + 64;
    /// <summary>The spin the SAS would hold (its own axes): over the air the one among the stars.</summary>
    internal static V3 SpinNow(Vessel v) { V3 w = v.AngVel + (Outside(v.ToWorld(v.CoM)) ? Turning.W : new V3()); return new(M.Dot(w, v.Ex), M.Dot(w, v.Ey), M.Dot(w, v.Ez)); }
    /// <summary>Out of the thick air: what holds its attitude there does so among the stars.</summary>
    static bool Outside(V3 p) => p.Len - R > (World.Void ? 0 : LaunchAutopilot.AirTop * .75);
    /// <summary>Air density (kg/m^3) at a world point.</summary>
    public static double DensityAt(V3 p) => DensityOverride ?? Atmosphere.Outside(p.Len).Density;
    /// <summary>Air pressure (bar) at a world point.</summary>
    public static double BarAt(V3 p) => BarOverride ?? Atmosphere.Outside(p.Len).Bar;
    /// <summary>This world's ground, for what lands and lifts off on it: gravity (m/s^2) at the surface under p, and the air's pressure (bar) and
    /// density (kg/m^3) at the surface. Never a planet's numbers by name: Earth's 9.81 and 1.013 bar are only what these give on Earth.</summary>
    public static double SurfaceG(V3 p) => GravityAt(p.Len > 0 ? p / p.Len * R : new V3(0, R, 0)).Len;
    public static double SurfaceBar => BarOverride ?? Atmosphere.Outside(R).Bar;
    public static double SurfaceDensity => DensityOverride ?? Atmosphere.Outside(R).Density;

    /// <summary>The engines and RCS thrusters of v this step (their propellant drained): the force (world, N), its torque about the world
    /// point `about` (v's centre of mass, or a bearing pair's), the burning engines' thrust (N: RCS left out) and the turn their gimbals
    /// give (N m).</summary>
    /// <summary>Oxygen's share of Earth's air (by mol).</summary>
    const double Earth02 = .2095;
    internal static (V3 F, V3 T, double thrust, double gimbal) Burn(Vessel v, Info inf, V3 about, double bar, double h)
    {
        if (inf.FuelPorts.Count > 0 || v.LumpMass > 0) TankPortBehavior.Lumps(v, inf.FuelPorts.Select(p => (p.x, p.y, p.z))); // its tanks' liquid: its mass
        V3 comL = v.CoM, F = new(), T = new(); double thrustSum = 0, gimbalTorque = 0;
        // ---- engines: propellant from the tanks of their own segment, thrust at the engine
        bool rcs = v.Trans.Len2 > 1e-12 || v.RcsTurn.Len2 > 1e-12 || v.SpinTurn.Len2 > 1e-12;
        V3 turnW = v.DirToWorld(v.RcsTurn); double turnL = turnW.Len;
        V3 spinW = v.DirToWorld(v.SpinTurn); double spinL = spinW.Len; double o2 = -1;
        // moving by thrusters that are not even about its middle would turn it, more than its wheels can hold: those that turn it are throttled till they don't
        Dictionary<long, double> even = null; if (v.Trans.Len2 > 1e-12 && turnL < 1e-6 && spinL < 1e-6)
        {
            V3 all = new(); foreach (var e in inf.Engines) if (e.D.Rcs) all += M.Cross(e.At - comL, e.Dir) * (e.D.ThrustVac * Math.Clamp(M.Dot(e.Dir, v.Trans), 0, 1));
            for (int pass = 0; pass < 3 && all.Len > .3 * inf.WheelTorque && all.Len > 1; pass++)
            {
                V3 way = M.Nrm(all), left = new(); double with = 0; double Turns(EngineCell e) => M.Dot(M.Cross(e.At - comL, e.Dir), way) * e.D.ThrustVac * Math.Clamp(M.Dot(e.Dir, v.Trans), 0, 1) * (even?.GetValueOrDefault(e.Key, 1) ?? 1);
                foreach (var e in inf.Engines) if (e.D.Rcs) with += Math.Max(0, Turns(e)); if (with < 1e-6) break; double keep = Math.Max(0, 1 - all.Len / with); var next = new Dictionary<long, double>();
                foreach (var e in inf.Engines) if (e.D.Rcs) { double k = even?.GetValueOrDefault(e.Key, 1) ?? 1; if (Turns(e) > 0) k *= keep; next[e.Key] = k; left += M.Cross(e.At - comL, e.Dir) * (e.D.ThrustVac * Math.Clamp(M.Dot(e.Dir, v.Trans), 0, 1) * k); } even = next; all = left;
            }
            // (all of them on one side of its middle, as on a ship still on its booster: nothing would be left)
            if (even != null) { double was = 0, now = 0; foreach (var e in inf.Engines) if (e.D.Rcs) { double f = e.D.ThrustVac * Math.Clamp(M.Dot(e.Dir, v.Trans), 0, 1); was += f; now += f * even.GetValueOrDefault(e.Key, 1); } if (now < .3 * was) even = null; }
        }
        if ((v.Engines.Count > 0 && v.Throttle > 0) || rcs)
            foreach (var e in inf.Engines)
            {
                // RCS: in proportion to how much the commanded translation points its way, plus how well its push turns the vessel the
                // commanded way (only thrusters whose push is mostly a turn that way: not those that would mostly shove it); engines: lit
                // ones at the throttle
                double thr = e.D.Rcs ? Math.Clamp(M.Dot(e.Dir, v.Trans), 0, 1) * (even?.GetValueOrDefault(e.Key, 1) ?? 1) : v.Engines.Contains(e.Key) ? Math.Clamp(v.Throttle, 0, 1) * EngineGroups.LimitNow(v, e.Key) : 0;
                if (e.D.Rcs && EngineGroups.ThrusterOff(v, e.Key)) { e.Fire = 0; continue; } // (switched off with its group)
                if (e.D.Rcs && turnL > 1e-6)
                {
                    V3 arm = v.DirToWorld(e.At - comL), tq = M.Cross(arm, v.DirToWorld(e.Dir)); double tl = tq.Len, c = tl > 1e-9 ? M.Dot(tq / tl, turnW / turnL) : 0;
                    if (c > .5 && tl > .5) thr = Math.Min(1, thr + c * Math.Min(1, turnL));
                }
                if (spinL > 1e-6)
                {   // a ring's spin-up: any engine whose push turns it the commanded way, RCS or not
                    V3 arm = v.DirToWorld(e.At - comL), tq = M.Cross(arm, v.DirToWorld(e.Dir)); double tl = tq.Len, c = tl > 1e-9 ? M.Dot(tq / tl, spinW / spinL) : 0;
                    if (c > .5 && tl > .5) thr = Math.Min(1, thr + c * Math.Min(1, spinL));
                }
                if (e.D.Power > 0) thr *= Math.Clamp(v.Entity(e.X, e.Y, e.Z)?.Num("powered") ?? 0, 0, 1); // an ion engine: as far as its network powers it
                if (e.D.AirBreathing && thr > 0)
                {   // a jet: as much fuel and thrust as the oxygen it takes in (Earth's air at sea level: its rating), none under water
                    if (o2 < 0) o2 = BarOverride.HasValue ? bar * Earth02 : Atmosphere.Outside(v.ToWorld(comL).Len).O2Bar;
                    var hs = v.Hydro; double wet = hs is { InLiquid: true } ? Math.Clamp(hs.Level - M.Dot(e.At, hs.UpL) + .5, 0, 1) : 0;
                    thr *= Math.Min(1.2, o2 / (VesselPart.SeaBar * Earth02)) * (1 - wet);
                }
                e.Fire = 0; if (thr <= 0) continue;
                double needF = e.D.FuelFlow * thr * h, needO = e.D.OxidizerFlow * thr * h;
                double frac = Math.Min(Available(v, inf, e, e.D.Fuel) / Math.Max(needF, 1e-12), needO > 0 ? Available(v, inf, e, e.D.Oxidizer) / needO : 1);
                frac = Math.Clamp(frac, 0, 1); e.Out = frac <= 0;
                if (frac <= 0) continue;
                Drain(v, inf, e, e.D.Fuel, needF * frac); if (needO > 0) Drain(v, inf, e, e.D.Oxidizer, needO * frac);
                double f = (e.D.AirBreathing ? e.D.ThrustVac : e.D.Thrust(bar)) * thr * frac; e.Fire = thr * frac; if (!e.D.Rcs) thrustSum += f;
                V3 dirW = v.DirToWorld(e.Dir), at = v.ToWorld(e.At); F += dirW * f; T += M.Cross(at - about, dirW * f);
                gimbalTorque += f * Math.Sin(e.D.Gimbal * Math.PI / 180) * (e.At - comL).Len;
            }
        else foreach (var e in inf.Engines) e.Fire = 0;
        if (v.BoostersFeed && thrustSum > 0) SideBoosters.Feed(v, inf, h);
        return (F, T, thrustSum, gimbalTorque);
    }

    /// <summary>Profiling (--vesselprof): the time each part of the steps took, by its name (null: not measured).</summary>
    public static Dictionary<string, long> Sections; static long sectAt;
    static void Sect(string name) { if (Sections == null) return; long t = System.Diagnostics.Stopwatch.GetTimestamp(); if (name != null) Sections[name] = Sections.GetValueOrDefault(name) + t - sectAt; sectAt = System.Diagnostics.Stopwatch.GetTimestamp(); }
    public static void StepOnce(Vessel v, double h) { foreach (var _ in StepParts(v, h)) { } }
    /// <summary>One step in two halves (StepOnce takes both): its forces and its contacts (the ground, its wheels, other vessels) on its
    /// velocity; then (after the first yield) it moves. Vessels joined (StepGroup) take their first halves, then their joints' impulses, then
    /// their second halves: the joints last before they move, so they hold exactly what the contacts leave (a carriage's weight goes through
    /// its pivots onto its bogies' wheels).</summary>
    /// <summary>What the air pushes a vessel with as it goes now (N), the wind counted: each side it meets, as a step does it.</summary>
    internal static V3 AirPush(Vessel v)
    {
        V3 com = v.ToWorld(v.CoM), a = v.Vel - WeatherWork.Mean(com), F = new(); double rho = DensityAt(com), s = a.Len; if (rho <= 0 || s < 1e-3) return F; var inf = Get(v); V3 h = a / s;
        for (int k = 0; k < 6; k++) { double c = M.Dot(v.DirToWorld(Dirs[k]), h); if (c > 0) F += h * (-.5 * rho * s * s * inf.CdA[k] * c); } return F;
    }
    /// <summary>How the air moves where the vessel is that takes its step now (the wind, m/s): drag, wings, propellers, rotors and parachutes go by their speed through it, not over the ground.</summary>
    internal static V3 AirVel;
    internal static IEnumerable<int> StepParts(Vessel v, double h)
    {
        Sect(null); var inf = Get(v); double m = v.Mass; if (m <= 0 || v.Count == 0) yield break; Sect("info");
        V3 comL = v.CoM, comW = v.ToWorld(comL); double r = comW.Len; V3 up = comW / r;
        V3 g = GravityAt(comW);
        if (inf.Ballast.Count > 0) CubePlanet.Ballast.Step(v, inf, comW, g, h); // (its ballast tanks flooding or pumped out: its mass)
        if (inf.Balloons.Count > 0) CubePlanet.Balloons.Step(v, inf, comW, g, h); // (its envelopes made heavier or lighter)
        double rho, bar;
        if (DensityOverride.HasValue && BarOverride.HasValue) { rho = DensityOverride.Value; bar = BarOverride.Value; }
        else { var air = Atmosphere.Outside(r); rho = DensityOverride ?? air.Density; bar = BarOverride ?? air.Bar; }
        AirVel = rho > 0 ? WeatherWork.Blow(comW) : default;
        // F: every force but gravity (gravity is the orbit's, or added when integrating below)
        if (Reentry.Step(v, inf, comW, rho, h)) yield break; // (blocks burnt off it: the step again from the next with what is left)
        V3 w = v.AngVel; double dragSum = 0;
        var (F, T, thrustSum, gimbalTorque) = Burn(v, inf, comW, bar, h); Sect("burn");
        // ---- a liquid it is in (Buoyancy, VESSELS.md section 47): held up by its dry cells under the surface, its bobbing soaked up; and
        //      the air's lift (its blocks, its sealed rooms less their gas)
        Buoyancy.Advance(h);
        bool wet = Buoyancy.Step(v, comW, g, h, out V3 Fb, out V3 Tb, out double held) && v.Hydro is { InLiquid: true };
        if (v.Hydro is { Crushed.Count: > 0 } crushed)
        {   // walls the water's pressure crushed (Buoyancy.Crush): out, and the step taken again from the next with what is left
            var cells = crushed.Crushed.ToList(); crushed.Crushed.Clear();
            UI.Note($"{v.Name}: the water crushed {cells.Count} block{(cells.Count == 1 ? "" : "s")} of its hull, {Buoyancy.LastCrush.depth:0} m down ({Buoyancy.LastCrush.bar:0.0} bar)", 5);
            VesselSplit.Break(v, cells); yield break;
        }
        Sect("buoyancy"); F += Fb; T += Tb; double rhoW = wet ? v.Hydro.Rho : 0;
        Geysers.On(v, inf.CdA, k => v.DirToWorld(Dirs[k]), comW, ref F, ref T); if (rho > 0) Buoyancy.Air(v, comW, g + Turning.Pull(comW, new V3()), rho, ref F, ref T); /* (against the weight felt on ground that turns, as the air there lies: straight from the planet's middle a balloon slid off sideways at a quarter of a metre a second) */ Sect("air lift");
        // ---- drag: each face direction the flow meets, at its centre of pressure (its own velocity there), and the damping of the drag
        //      spread along the vessel: -1/2 rho |v| c Spread w (limited so it never more than halves the spin in one step)
        V3 wl = new(M.Dot(w, v.Ex), M.Dot(w, v.Ey), M.Dot(w, v.Ez)), Td = new();
        if (rho > 0 || wet)
            for (int k = 0; k < 6; k++)
            {
                if (inf.CdA[k] <= 0) continue;
                // the share of this side's faces in the liquid: the liquid's drag there (with a little more at low speed, 0.3 m/s: the waves
                // it makes), the air's on the rest
                double share = 0; V3 atW = new();
                if (wet && Buoyancy.Under(v, inf.Faces[k], out share, out V3 atL)) atW = v.ToWorld(atL);
                V3 nW = v.DirToWorld(Dirs[k]);
                if (rho > 0 && share < 1)
                {
                    V3 cpW = v.ToWorld(inf.Cp[k]), vcp = v.Vel - AirVel + M.Cross(w, cpW - comW);
                    double s2 = vcp.Len2, s = Math.Sqrt(s2); V3 vh = s > 1e-6 ? vcp / s : new V3(); double c = M.Dot(nW, vh);
                    if (s2 >= 1e-12 && c > 0)
                    {
                        V3 f = vh * (-.5 * rho * s2 * inf.CdA[k] * (1 - share) * c); F += f; T += M.Cross(cpW - comW, f); dragSum += f.Len;
                        if (wl.Len2 > 1e-12) Td += v.DirToWorld(Mul(inf.Spread[k], wl)) * (-.5 * rho * (1 - share) * s * c);
                    }
                }
                if (share > 0)
                {
                    V3 vcp = v.Vel + M.Cross(w, atW - comW); double s2 = vcp.Len2, s = Math.Sqrt(s2); V3 vh = s > 1e-6 ? vcp / s : new V3(); double c = M.Dot(nW, vh);
                    if (s2 >= 1e-12 && c > 0)
                    {
                        // (at most half the speed there in a step: a light boat hitting the water fast would bounce back out)
                        double mag = Math.Min(.5 * rhoW * s * (s + .3) * inf.CdA[k] * share * c, .5 * m * s / h);
                        V3 f = vh * -mag; F += f; T += M.Cross(atW - comW, f); dragSum += mag;
                        if (wl.Len2 > 1e-12) Td += v.DirToWorld(Mul(inf.Spread[k], wl)) * (-.5 * rhoW * share * (s + .3) * c);
                    }
                }
            }
        // ---- steering: reaction wheels + engine gimbal; SAS holds the attitude (or, in HoldSpin mode, the spin) when nothing is pressed
        Sect("drag"); var Iw = WorldInertia(v); var Ii = Inv(Iw);
        // ---- propellers and fins in the air or water they are in (Propulsion)
        if (inf.Props.Count > 0 || inf.Fins.Count > 0) { Propulsion.Apply(v, inf, comW, rho, h, Iw, ref F, ref T); foreach (var pc in inf.Props) thrustSum += Math.Abs(pc.Thrust); }
        if (inf.Chutes.Count > 0) { Parachutes.Apply(v, inf, comW, rho, h, Ii, ref F, ref T); foreach (var pc in inf.Chutes) dragSum += pc.Pull; }
        if (inf.Rotors.Count > 0) thrustSum += CubePlanet.Rotors.Apply(v, inf, comW, rho, h, Iw, ref F, ref T); // (its rotors: lifting and turning it)
        Sect("propellers, fins, rotors"); if (Td.Len2 > 0) { double dw = (Mul(Ii, Td) * h).Len, lim = .5 * w.Len; T += dw > lim ? Td * (lim / dw) : Td; }
        double tmax = inf.WheelTorque + gimbalTorque; V3 u = new(v.Pitch, v.Roll, v.Yaw);
        bool steering = u.Len2 > 1e-9 || v.RcsTurn.Len2 > 1e-12;
        if (tmax > 0)
        {
            if (u.Len2 > 1e-9) T += v.DirToWorld(u) * tmax;
            else if (v.Sas && !steering)
            {
                V3 want = (v.HoldSpin ? v.DirToWorld(v.SpinL) : new V3()) - (Outside(comW) ? Turning.W : new V3()); // (over the air it holds still among the stars, low down over the ground)
                V3 damp = Mul(Iw, want - w) * (1 / .3); double dl = damp.Len; T += dl > tmax ? damp * (tmax / dl) : damp;
            }
        }
        V3 w0 = w, velWas = v.Vel;
        v.Accel = F / m;
        // ---- integrate: on rails the centre of mass follows its orbit exactly (the other forces change the orbit); lower, semi-implicit Euler
        V3 turns = Turning.W, fall = g + (wet || v.ContactAcc.Len2 > 0 ? M.Cross(turns, v.Vel) * -2 : Turning.Pull(comW, v.Vel)); // (on the ground or afloat: the sea and the ground lie level to gravity and the turning's outward pull together, or ships would drift to the equator)
        bool rails = OnRails(comW, v.BoundsRadius * 2); V3 velPre = v.Vel; int contacts = 0, resting = 0;
        if (rails) Kepler.Advance(ref v.Rail, ref comW, ref v.Vel, F * (h / m), h, RailMu);
        else { v.Rail = null; v.Vel += (fall * m + F) * (h / m); }
        w += Mul(Ii, T) * h; v.AngVel = w; V3 dwT = w - w0; // (its turning over, free of torque: below, as it turns)
        if (!rails)
        {   // ---- the ground, before it moves: the contacts take out the speed into the ground first, so it doesn't sink a little every step
            // (and get lifted out again: that fed a tall rocket's rocking on its corners)
            velPre = v.Vel; Sect("steering");
            if (!NoContacts && inf.Wheels.Count > 0) { contacts = WheelPhysics.Step(v, inf, comL, Ii, h, out resting, out double drive); thrustSum += drive; } // (its wheels: they hold it off the ground)
            Sect("wheels"); int ups = 0, cn = NoContacts ? 0 : Contacts(v, inf, comL, Iw, Ii, h, out ups); contacts += cn; resting += ups; // (resting: held up, not only against a wall)
            Sect("ground contacts");
            if (!Vessels.All.Contains(v) || v.Count == 0) yield break; // (broken up on the ground)
            if (wet && !NoContacts && velWas.Len2 > SlamFrom * SlamFrom) { Slam(v, inf, velWas, h); if (!Vessels.All.Contains(v) || v.Count == 0) yield break; }
            contacts += VesselContacts.Step(v, h, out int rv); resting += rv; Sect("vessel contacts"); // other vessels likewise
            if (!Vessels.All.Contains(v) || v.Count == 0) yield break;
            v.Standing = resting > 0; if (inf.Chutes.Count > 0) Parachutes.After(v, inf, contacts > 0 || wet, h);
            if (inf.Hooks.Count > 0) Carriers.Hooks(v, inf, comL, Ii, h); // (its tail hook: an arresting wire under it)
        }
        else if (VesselContacts.Near(v))
        {   // in orbit: other vessels (the orbit's step is taken: the impulses count from the next; the overlap pushed out moves it now)
            V3 pos0 = v.Pos; velPre = v.Vel; contacts = VesselContacts.Step(v, h, out resting);
            if (!Vessels.All.Contains(v) || v.Count == 0) yield break;
            comW += v.Pos - pos0; w = v.AngVel;
        }
        yield return 0; // (joined to other vessels: their joints now: StepGroup)
        if (!Vessels.All.Contains(v) || v.Count == 0) yield break;
        if (!rails) { w = v.AngVel; comW = v.ToWorld(comL) + v.Vel * h; } else w = v.AngVel;
        if (w.Len2 > MostSpin * MostSpin) { w = w * (MostSpin / w.Len); v.AngVel = w; } // (a splinter a few blocks long, hit over and over, spun up without end)
        if (steering && v.HoldSpin) v.SpinL = SpinNow(v); // let go: the SAS holds the spin there is then
        if (!rails) turns = new V3(); w += turns; // (in flight: its turning among the stars, and the ground's taken off again after)
        V3 Lw = Mul(Iw, w), wb = w; // (its angular momentum: kept while it turns)
        if (w.Len2 > .0025) // over half a turn a minute: turned at the spin it has halfway (a midpoint step: a tumbling body keeps its turning energy too)
        {
            V3 x0 = v.Ex, y0 = v.Ey, z0 = v.Ez, a0 = w / w.Len; double half = w.Len * h / 2;
            v.Ex = M.Rot(x0, a0, half); v.Ey = M.Rot(y0, a0, half); v.Ez = M.Rot(z0, a0, half);
            w = Mul(Inv(WorldInertia(v)), Lw); v.Ex = x0; v.Ey = y0; v.Ez = z0;
        }
        double ang = w.Len * h;
        if (ang > 1e-14) { V3 ax = w / w.Len; v.Ex = M.Rot(v.Ex, ax, ang); v.Ey = M.Rot(v.Ey, ax, ang); v.Ez = M.Rot(v.Ez, ax, ang); }
        Orthonormalise(v);
        if (ang > 1e-14)
        {   // the angular momentum stays the same while the body turns: the spin is what it gives with the body as it is now. (The gyroscopic
            // torque -w x I w added by plain Euler steps fed a tumbling wreck energy: 31 rpm grew to 221 and on until its place was no number)
            w = Mul(Inv(WorldInertia(v)), Lw); v.AngVel = w; dwT += w - wb;
        }
        if (turns.Len2 > 0) { Turning.Back(ref v.Ex, ref v.Ey, ref v.Ez, h); w = Turning.Back(w, h) - turns; v.AngVel = w; }
        v.AngAcc = dwT * (1 / h); // (the contacts' knocks are not in it)
        v.Pos = comW - v.DirToWorld(comL);
        if (v.Vel.Len2 > 1e-8 || w.Len2 > 1e-8) v.Home = false;
        Last.Bar = bar; Last.Rho = rho; Last.Thrust = thrustSum; Last.Drag = dragSum;
        Last.Contacts = contacts;
        // the ground's push is felt aboard like thrust (a vessel resting on it: its weight, not free fall), smoothed over a few steps (the
        // contacts' impulses come step by step)
        // (and a joint's push likewise: a carriage on its bogies' pivots feels its weight)
        V3 jp = Joints.Any ? Joints.TakePush(v) : new V3(); bool pushed = contacts > 0 || jp.Len2 > 0;
        V3 push = contacts > 0 ? (v.Vel - velPre) * (1 / h) : jp; // (with contacts the joints' push is in the change already)
        if (pushed && v.ContactAcc.Len2 == 0) { V3 weight = FallAt(comW, v.Vel) * -1; v.ContactAcc = v.Vel.Len2 < .01 && (push - weight).Len < weight.Len * .6 ? weight : push; } // (woken resting: its weight at once, not a moment of free fall, nor what one corner took of it in the first step)
        else v.ContactAcc += (push - v.ContactAcc) * Math.Min(1, h / ContactSmooth);
        v.Accel += v.ContactAcc;
        bool burning = thrustSum > 0;
        if (wet && Math.Abs(held - 1) < .005 && v.Hydro.Flooding == 0) resting++; // afloat in balance (not mid-bob, not filling): it may sleep like one resting on the ground
        if (wet && v.Hydro.Flooding > 0) resting = 0;
        if (inf.Balloons.Count > 0 && CubePlanet.Balloons.Rests(v, inf)) resting++; // (still in the air at the height it holds)
        if (inf.Ballast.Count > 0 && CubePlanet.Ballast.Busy(v)) resting = 0; // (its ballast at work: not asleep in the water)
        if (Joints.Any) { Joints.NoteResting(v, resting); if (resting == 0 && Joints.Holds(v)) resting = 1; } // (held up by a joint on something standing: standing too)
        // the ground under it gives a little and takes up what is left of its rocking: without that a Starship on its base rocked by a tenth of a degree for ever, and crept round while it did
        // (only what just stands there: nothing afloat, nothing that is being driven)
        if (resting > 0 && contacts > 0 && !wet && !burning && v.Throttle <= 0 && v.Vel.Len < .3 && v.AngVel.Len < .03) { double soak = Math.Exp(-h * GroundSoak); v.Vel = v.Vel * soak; v.AngVel = v.AngVel * soak; }
        // resting: slow for half a second, or (a tall one jiggling on its corners by millimetres) staying put for a second: it sleeps
        V3 comNow = v.ToWorld(comL);
        if (resting > 0 && !burning)
        {
            if (v.SteadyT == 0) { v.SteadyAt = comNow; v.SteadyUp = v.Ey; }
            if ((comNow - v.SteadyAt).Len > .03 || M.Dot(v.Ey, v.SteadyUp) < Math.Cos(.004)) v.SteadyT = 0; else v.SteadyT += h;
        }
        else v.SteadyT = 0;
        if (resting > 0 && !burning && v.Vel.Len < .08 && v.AngVel.Len < .03) v.SleepT += h; else v.SleepT = 0; // (on the ground or a vessel asleep on it: never in orbit against a station)
        // stuck: held by something (the ground, a wall, the water), it hasn't moved 5 cm or turned a quarter of a degree in 3 s though its
        // engines, propellers or rotors run (or it only leans on something), and nobody flies it: at rest too (a helicopter on its back, a ship
        // against a quay, a submarine on the sea's bed: each stepped for ever, left with its throttle open)
        bool stuck = false;
        if (!rails && (contacts > 0 || resting > 0 || wet) && !Flown(v))
        {
            if (v.StuckT == 0) { v.StuckAt = comNow; v.StuckUp = v.Ey; v.StuckFwd = v.Ez; }
            if ((comNow - v.StuckAt).Len > .05 || M.Dot(v.Ey, v.StuckUp) < StuckTurn || M.Dot(v.Ez, v.StuckFwd) < StuckTurn) v.StuckT = 0; else v.StuckT += h;
            stuck = v.StuckT > 3 && !(inf.Ballast.Count > 0 && CubePlanet.Ballast.Busy(v)) && !(v.Hydro is { InLiquid: true, Flooding: > 0 });
        }
        else v.StuckT = 0;
        if (v.SleepT > .5 || v.SteadyT > 1 || stuck) { v.StuckT = 0; v.Asleep = true; if (!Flown(v)) v.Throttle = 0; /* (somebody at the controls keeps the throttle where they put it: with an empty tank it fell back to nothing half a second later, and nobody knew why; a booster burnt dry came down with it open: it was woken every step for ever, and its 2,300 blocks stepped) */ v.Vel = new V3(); v.AngVel = new V3(); v.SleepT = v.SteadyT = 0; v.ContactAcc = new V3(); }
    }

    static bool Finite(Vessel v) => double.IsFinite(v.Pos.X + v.Pos.Y + v.Pos.Z + v.Vel.X + v.Vel.Y + v.Vel.Z + v.AngVel.X + v.AngVel.Y + v.AngVel.Z + v.Ex.X + v.Ey.X + v.Ez.X);
    /// <summary>The fastest a vessel turns (rad/s: eight turns a second).</summary>
    const double MostSpin = 50;
    /// <summary>How fast the ground takes up the last slow rocking of what stands on it (a second). One that really falls over is faster than that in no time.</summary>
    const double GroundSoak = 1;
    static readonly double StuckTurn = Math.Cos(.0045);
    /// <summary>Is somebody or an autopilot at its controls?</summary>
    static bool Flown(Vessel v) => Pilot.V == v || LaunchAutopilot.V == v || OrbitAutopilot.V == v || LandingAutopilot.Flies(v) || DockAutopilot.V == v || VesselDocking.Assist == v || Joints.Any && Joints.In(v);

    internal static void Orthonormalise(Vessel v)
    {
        double hand = M.Dot(M.Cross(v.Ex, v.Ey), v.Ez) < 0 ? -1 : 1;
        V3 ey = M.Nrm(v.Ey), ex = M.Nrm(v.Ex - ey * M.Dot(v.Ex, ey)); v.Ey = ey; v.Ex = ex; v.Ez = M.Cross(ex, ey) * hand;
    }

    /// <summary>A propellant (kg) in the tanks an engine's fuel lines reach (its fuel groups).</summary>
    public static double Available(Vessel v, Info inf, EngineCell en, string prop)
    {
        double s = 0; foreach (var t in inf.Tanks) if (t.Prop == prop && Array.IndexOf(en.Fuel, t.Fuel) >= 0) s += v.Entity(t.X, t.Y, t.Z)?.Num("fill") ?? 0;
        foreach (var r in PortTanks(v, inf, en, prop)) s += TankPortBehavior.Kg(r);
        return s;
    }
    /// <summary>The tanks (rooms) behind the tank ports an engine's fuel lines reach that hold this propellant.</summary>
    static IEnumerable<GasRoom> PortTanks(Vessel v, Info inf, EngineCell en, string prop)
    {
        if (inf.FuelPorts.Count == 0) yield break;
        int liquid = TankPortBehavior.LiquidOf(prop);
        foreach (var (x, y, z, g) in inf.FuelPorts)
            if (Array.IndexOf(en.Fuel, g) >= 0 && TankPortBehavior.Tank(v.At(x, y, z)) is { } r && r.Holds == liquid && r.Water > 0) yield return r;
    }
    /// <summary>Takes kg of a propellant from the tanks an engine's fuel lines reach, from each in proportion to what it holds.</summary>
    internal static void Drain(Vessel v, Info inf, EngineCell en, string prop, double kg)
    {
        double have = Available(v, inf, en, prop); if (have <= 0 || kg <= 0) return; double k = Math.Min(1, kg / have);
        foreach (var r in PortTanks(v, inf, en, prop).ToList()) r.Water -= r.Water * k; // (its mass: TankPortBehavior.Lumps, next step)
        foreach (var t in inf.Tanks)
        {
            if (t.Prop != prop || Array.IndexOf(en.Fuel, t.Fuel) < 0) continue;
            var e = v.Entity(t.X, t.Y, t.Z); if (e == null) continue;
            double was = e.Num("fill"), take = was * k; e.SetNum("fill", was - take); v.AdjustMass(t.X, t.Y, t.Z, -take);
        }
    }

    /// <summary>Per loaded planet chunk (by key, as of its version): a bit for each of its 32 layers with something in it a corner can hit
    /// (a fence counts in the layer over it too, a fence at the top of the chunk below in its layer 0).</summary>
    static readonly Dictionary<long, (int ver, uint mask, uint[] rows)> solidLayers = new();
    /// <summary>Is one of a chunk's cells xa..xb, ya..yb, za..zb (0..31 each) solid (rows: a bit a cell along x, for each z and y)?</summary>
    static bool AnySolid(uint layers, uint[] rows, int xa, int xb, int ya, int yb, int za, int zb)
    {
        uint bits = uint.MaxValue >> 31 - xb & uint.MaxValue << xa;
        for (int y = ya; y <= yb; y++) if ((layers >> y & 1) != 0) for (int z = za; z <= zb; z++) if ((rows[y * 32 + z] & bits) != 0) return true;
        return false;
    }
    /// <summary>Is everything between these corners of a box clear of solid blocks, by its chunks' cells? False
    /// too where that can't be told (chunks not loaded, two faces of the planet, two bands): ClearBox and the corners themselves then.</summary>
    static bool ClearCells(Span<V3> corners)
    {
        int b = -1, f = 0, xa = 0, xb = 0, ya = 0, yb = 0, za = 0, zb = 0;
        foreach (var w in corners)
        {
            int bi = P2b(w.X, w.Y, w.Z); if (bi < 0 || !Norm(bi, PF, PX, PY, PZ)) return false;
            if (b < 0) { b = NB; f = NF; xa = xb = NX; ya = yb = NY; za = zb = NZ; continue; }
            if (NB != b || NF != f) return false;
            xa = Math.Min(xa, NX); xb = Math.Max(xb, NX); ya = Math.Min(ya, NY); yb = Math.Max(yb, NY); za = Math.Min(za, NZ); zb = Math.Max(zb, NZ);
        }
        for (int cy = ya >> 5; cy <= yb >> 5; cy++) for (int cz = za >> 5; cz <= zb >> 5; cz++) for (int cx = xa >> 5; cx <= xb >> 5; cx++)
                {
                    var q = SolidsAt(b, f, cx, cy, cz);
                    if (AnySolid(q.mask, q.rows, Math.Max(xa - cx * 32, 0), Math.Min(xb - cx * 32, 31), Math.Max(ya - cy * 32, 0), Math.Min(yb - cy * 32, 31), Math.Max(za - cz * 32, 0), Math.Min(zb - cz * 32, 31))) return false;
                }
        return true;
    }
    /// <summary>The same for any chunk: one not loaded (a ship sailing on with nobody near) as it was last seen, else as saved or generated, once (each
    /// corner asked the generator for its block, every step: 3 ms a step for the carrier).</summary>
    static (int ver, uint mask, uint[] rows) SolidsAt(int b, int f, int cx, int cy, int cz)
    {
        long key = ck(b, f, cx, cy, cz); if (chunkMap.TryGetValue(key, out var ch) && ch.d != null) return Solids(ch);
        if (solidLayers.TryGetValue(key, out var c)) return c;
        bool saved = WorldSave.TryGetSaved(key, out _);
        if (!saved && bands[b].inner + cy * 32.0 > R + HMAX + 1) return (0, 0, null); // (over the highest ground, nobody built there)
        var tmp = new Chunk { key = key, band = b, face = f, cx = cx, cy = cy, cz = cz, ver = -1 }; ChunkGenerator.Ensure(tmp); return Solids(tmp);
    }
    /// <summary>A chunk's solid layers and cells, as of its version.</summary>
    static (int ver, uint mask, uint[] rows) Solids(Chunk ch)
    {
        if (solidLayers.TryGetValue(ch.key, out var c) && c.ver == ch.ver) return c;
        uint m = 0; var d = ch.d; var rows = new uint[1024];
        for (int i = 0; i < d.Length; i++)
        {
            int id = d[i]; if (id == 0 || LIQ[id] || COLL[id] is { Length: 0 } && !VARG[id]) continue; // (water, its level a state: never hit)
            int y = i >> 10; uint bit = 1u << (i & 31); m |= 1u << y; rows[i >> 5] |= bit; if (TALL[id] && y < 31) { m |= 1u << (y + 1); rows[(i >> 5) + 32] |= bit; }
        }
        if (AnyTall && TallUnder(ck(ch.band, ch.face, ch.cx, ch.cy - 1, ch.cz))) { m |= 1; Array.Fill(rows, uint.MaxValue, 0, 32); }
        if (solidLayers.Count > 50000) solidLayers.Clear();
        return solidLayers[ch.key] = (ch.ver, m, rows);
    }
    /// <summary>World point w's planet chunk (key), its layer there (0..31) and the chunk's solid layers (false: not loaded, or the core).</summary>
    internal static bool LayersAt(V3 w, out long key, out int layer, out uint mask)
    {
        key = 0; layer = 0; mask = uint.MaxValue; int bi = P2b(w.X, w.Y, w.Z); if (bi < 0 || !Norm(bi, PF, PX, PY, PZ)) return false;
        key = ck(NB, NF, NX >> 5, NY >> 5, NZ >> 5); layer = NY & 31;
        if (!chunkMap.TryGetValue(key, out var ch) || ch.d == null)
        {   // not loaded: a chunk wholly over the highest ground that nobody built in holds nothing (none are made up there: a balloon, a
            // rocket just off its pad)
            if (bands[NB].inner + (NY >> 5) * 32.0 > R + HMAX + 1 && !WorldSave.TryGetSaved(key, out _)) { mask = 0; return true; }
            return false;
        }
        mask = Solids(ch).mask; return true;
    }
    /// <summary>Does that chunk have a fence in its top layer (reaching into the one over it)? Not loaded: as saved (nature makes none).</summary>
    static bool TallUnder(long key) => chunkMap.TryGetValue(key, out var cb) && cb.d != null ? HasTallTop(cb.d) : WorldSave.TryGetSaved(key, out var sd) && HasTallTop(sd);
    static bool HasTallTop(ushort[] d) { for (int i = 31 * 1024; i < 32 * 1024; i++) if (TALL[d[i]]) return true; return false; }
    /// <summary>Is everything between these world points (an 8 m box's corners) in loaded planet layers with nothing solid?</summary>
    static bool ClearBox(Span<V3> corners)
    {
        Span<long> keys = stackalloc long[8]; Span<int> lo = stackalloc int[8], hi = stackalloc int[8]; Span<uint> masks = stackalloc uint[8];
        Span<double> rlo = stackalloc double[8], rhi = stackalloc double[8]; int n = 0; double r0 = double.MaxValue, r1 = 0;
        foreach (var w in corners)
        {
            if (!LayersAt(w, out long k, out int y, out uint m)) return false;
            double r = w.Len; r0 = Math.Min(r0, r); r1 = Math.Max(r1, r);
            int j = 0; while (j < n && keys[j] != k) j++;
            if (j == n) { keys[n] = k; lo[n] = hi[n] = y; masks[n] = m; rlo[n] = rhi[n] = r; n++; }
            else { lo[j] = Math.Min(lo[j], y); hi[j] = Math.Max(hi[j], y); rlo[j] = Math.Min(rlo[j], r); rhi[j] = Math.Max(rhi[j], r); }
        }
        for (int j = 0; j < n; j++)
        {
            // (the box reaching on down or up out of this chunk: this chunk's layers to its bottom or top)
            int a = r0 < rlo[j] - .5 ? 0 : lo[j], b = r1 > rhi[j] + .5 ? 31 : hi[j];
            ulong bits = ((1UL << (b + 1)) - 1) & ~((1UL << a) - 1);
            if ((masks[j] & bits) != 0) return false;
        }
        return true;
    }

    /// <summary>
    /// Hitting the water fast (over <see cref="SlamFrom"/> m/s): the speed its drag takes off the vessel in a step goes partly into breaking it, its
    /// foremost blocks first, each at what it takes to crush it (at 80 m/s the water's push is 30 bar: a jet dived into the sea stopped in two
    /// lengths, whole).
    /// </summary>
    static void Slam(Vessel v, Info inf, V3 was, double h)
    {
        double lost = .5 * v.Mass * (was.Len2 - v.Vel.Len2) * SlamShare; if (lost <= 0) return; V3 go = M.Nrm(was), gl = new(M.Dot(go, v.Ex), M.Dot(go, v.Ey), M.Dot(go, v.Ez));
        var cells = new List<(int, int, int)>();
        foreach (var (x, y, z, id, _) in v.Cells().OrderByDescending(q => M.Dot(v.Point(q.x + .5, q.y + .5, q.z + .5), gl)).Take(400))
        {
            double need = Explosions.Toughness(id) * CrushShare; if (lost < need) break; lost -= need; cells.Add((x, y, z)); VesselContacts.Struck(v, (x, y, z), was.Len);
        }
        if (cells.Count > 0) Explosions.Wreck(v, cells, false);
    }
    const double SlamFrom = 30, SlamShare = .4;
    /// <summary>
    /// The way out of the planet's blocks for a corner at w inside them, moving at vp, whose way up is dUp long: the face it came in by (the
    /// one its velocity crossed last, by how far back it is; hardly moving, the nearest): the top (false), or a side of its column or the
    /// underside (true: n out of it, d how deep). A side is a way out only where the next cell is open: in the middle of flat ground there is
    /// none. (Every corner went out upward: a boat that hit a quay at 3.5 m/s climbed 4 m over it.)
    /// </summary>
    static bool SideOut(V3 w, V3 vp, double dUp, double h, out V3 n, out double d)
    {
        n = new V3(); d = 0; if (!BlockPos.TryAt(w.X, w.Y, w.Z, out var bp) || bp.Core) return false;
        var (ax, up, az) = bp.Axes(); V3 nx = M.Nrm(M.Cross(up, az)), nz = M.Nrm(M.Cross(up, ax)); // (the faces' ways out: the grid may be at a slant)
        double reach = Math.Min(4, 1 + vp.Len * h * 1.5), best = dUp / (Math.Max(0, -M.Dot(vp, up)) + SideEase);
        foreach (V3 q in new[] { nx, -nx, nz, -nz, -up })
        {
            double into = Math.Max(0, -M.Dot(vp, q)) + SideEase;
            for (double s = .05; s <= reach && (s - .05 + SideSlack) / into < best; s += .05)
            {
                V3 t = w + q * s; if (Collision.TerrainSolidAt(t.X, t.Y, t.Z)) continue;
                double lo = s - .05, hi = s; for (int b = 0; b < 6; b++) { double mid = (lo + hi) * .5; V3 tm = w + q * mid; if (Collision.TerrainSolidAt(tm.X, tm.Y, tm.Z)) lo = mid; else hi = mid; }
                double at = (hi + SideSlack) / into; if (at < best) { best = at; n = q; d = hi; }
                break;
            }
        }
        return d > 0;
    }
    /// <summary>A corner this little under a top goes up whatever it does (m: standing, landing; of a vessel rolling on its wheels); a side counts this much further off than it
    /// is (m), and every speed into a face this much higher (m/s: hardly moving, the nearest face).</summary>
    const double CrushShare = .15, UpSurely = .05, WheelLip = .35, SideSlack = .04, SideEase = .3;

    /// <summary>Shell corners inside the planet's blocks: impulses that stop them going in (and friction), pushed back out; returns how many
    /// touch. ups: how many of them are held up (the others are against a wall or under a ceiling: SideOut).</summary>
    static int Contacts(Vessel v, Info inf, V3 comL, double[,] Iw, double[,] Ii, double h, out int ups)
    {
        ups = 0;
        V3 comW = v.ToWorld(comL); if (comW.Len - R > HMAX + v.BoundsRadius + 2 && comW.Len > R) return 0;
        var cs = new List<(V3 r, V3 n, double depth, int x, int y, int z)>(); var shell = inf.Shell; List<(V3 n, double depth)> sides = null; double deepest = 0;
        double lip = UpSurely; foreach (var wh in inf.Wheels) if (wh.Touch) { lip = WheelLip; break; }
        // (by 8 m boxes of its corners: a box in layers of planet chunks with nothing solid in them, open sea or air, is passed by at
        // once: a Starship afloat tested its 5,000 corners against the blocks every step, 140 ms a second)
        foreach (var (bl, bh, idx) in inf.ShellBoxes)
        {
            Span<V3> bc = stackalloc V3[8];
            for (int q = 0; q < 8; q++) bc[q] = v.ToWorld(new V3((q & 1) == 0 ? bl.X - .15 : bh.X + .15, (q & 2) == 0 ? bl.Y - .15 : bh.Y + .15, (q & 4) == 0 ? bl.Z - .15 : bh.Z + .15)); // (a little over: the ground curves between its corners)
            if (ClearCells(bc) || ClearBox(bc)) continue;
            foreach (int si in idx)
            {
            var (p, x, y, z) = shell[si];
            if (inf.Wheels.Count > 0 && WheelPhysics.Tyre(inf, p, x, y, z)) continue; // (a tyre standing on its wheel: its spring holds it)
            V3 w = v.ToWorld(p); if (!Collision.TerrainSolidAt(w.X, w.Y, w.Z)) continue;
            V3 n = M.Nrm(w); double d = 1.5; bool top = false;
            for (double s = .05; s <= 1.5; s += .05)
            {
                V3 q = w + n * s; if (Collision.TerrainSolidAt(q.X, q.Y, q.Z)) continue;
                double lo = s - .05, hi = s; for (int b = 0; b < 6; b++) { double mid = (lo + hi) * .5; V3 qm = w + n * mid; if (Collision.TerrainSolidAt(qm.X, qm.Y, qm.Z)) lo = mid; else hi = mid; }
                d = hi; top = true; break;
            }
            // (a wheel goes up a step a block high, as it did, and what hangs on wheels over its edge, its springs in: without it a car could
            // cross no natural ground)
            if (d > lip && !(top && d < 1.1 && inf.WheelAt.ContainsKey(Vessel.CellKey(x, y, z))) && SideOut(w, v.Vel + M.Cross(v.AngVel, w - comW), top ? d : 4, h, out V3 sn, out double sd))
            { n = sn; d = sd; (sides ??= new()).Add((n, d)); }
            else { ups++; deepest = Math.Max(deepest, d); }
            cs.Add((w - comW, n, d, x, y, z));
            }
        }
        if (cs.Count == 0) return 0;
        // a corner that hits faster than its block takes gives way: it pushes only as much as breaking it takes (its toughness over its speed),
        // so the rest of the vessel comes on, row after row, till its speed is used up (a jet at 60 m/s lost one block and stood still)
        var most = new double[cs.Count];
        double m = v.Mass; V3 vel = v.Vel, om = v.AngVel; var impact = new double[cs.Count]; var jn = new double[cs.Count]; var jf = new double[cs.Count];
        for (int it = 0; it < 12; it++)
            for (int i = 0; i < cs.Count; i++)
            {
                var (r, n, _, _, _, _) = cs[i];
                V3 vp = vel + M.Cross(om, r); double vn = M.Dot(vp, n); if (it == 0) { impact[i] = Math.Max(0, -vn); int cid = v.Get(cs[i].x, cs[i].y, cs[i].z); most[i] = impact[i] > (DEFS[cid]?.CrashSpeed ?? 10) ? Explosions.Toughness(cid) * CrushShare / impact[i] : double.MaxValue; }
                if (vn < 0)
                {
                    double k = 1 / m + M.Dot(n, M.Cross(Mul(Ii, M.Cross(r, n)), r)), j = -(1 + (it == 0 && impact[i] > BounceFrom ? Bounce : 0)) * vn / k; // (resting: no bounce)
                    j = Math.Min(j, most[i] - jn[i]); if (j <= 0) continue;
                    vel += n * (j / m); om += Mul(Ii, M.Cross(r, n * j)); jn[i] += j;
                }
                if (jn[i] <= 0) continue; // (friction only where it presses)
                V3 vp2 = vel + M.Cross(om, r), vt = vp2 - n * M.Dot(vp2, n); double vtl = vt.Len;
                if (vtl > 1e-6)
                {
                    // (friction up to Friction x all this point has pushed so far, not this pass's push alone: a landed Starship slid and turned
                    // on its pad for half a minute)
                    V3 t = vt / vtl; double kt = 1 / m + M.Dot(t, M.Cross(Mul(Ii, M.Cross(r, t)), r)), jt = Math.Max(0, Math.Min(vtl / kt, Friction * jn[i] - jf[i])); jf[i] += jt;
                    vel -= t * (jt / m); om -= Mul(Ii, M.Cross(r, t * jt));
                }
            }
        // resting on the ground and rocking slowly on its base (a tall rocket on its engines): the ground and its gear soak the rock up
        // (lifting it out by its deepest corner each step fed the rock: a landed Starship rocked 3 to 8 degrees for good); a topple, which
        // speeds up, is left alone
        if (ups > 0) { V3 up = M.Nrm(comW); V3 rock = om - up * M.Dot(om, up); if (rock.Len < RockDamped) om -= rock * (1 - Math.Exp(-RockDamp * Step)); }
        v.Vel = vel; v.AngVel = om;
        V3 upC = M.Nrm(comW); if (deepest > .01) v.Pos += upC * ((deepest - .01) * .3); // (gently: lifting it by its deepest corner raises the rest)
        if (sides != null)
        {   // out of the walls likewise, each only by what the others didn't move it already
            V3 off = new(); foreach (var (n, depth) in sides) { double need = (depth - .01) * .3 - M.Dot(off, n); if (need > 0) off += n * need; }
            v.Pos += off;
        }
        // crashes: a corner that hit faster than its block can take breaks that block
        var broken = new HashSet<(int, int, int)>();
        for (int i = 0; i < cs.Count; i++) { var c = cs[i]; int id = v.Get(c.x, c.y, c.z); if (id != 0 && impact[i] > (DEFS[id]?.CrashSpeed ?? 10)) broken.Add((c.x, c.y, c.z)); if (impact[i] > 2) VesselContacts.Struck(v, (c.x, c.y, c.z), impact[i]); }
        if (broken.Count > 0) Explosions.Wreck(v, broken, false);
        return cs.Count;
    }
}
