namespace CubePlanet;

/// <summary>
/// Water (or any liquid) and air around a vessel (VESSELS.md section 47): the same rules for every vessel, whatever it was built as.
/// The planet's water stays where it is (a ship does not push the sea aside); the vessel works out which of its own cells are dry.
/// <list type="bullet">
/// <item>Its cells are a graph: every cell of its blocks' box (and a hull's skin and inside), joined across each face neither cell
/// seals (Blocks.SealedFaces, as the air rooms: water goes where air goes), and to the outside where a face opens onto open space.</item>
/// <item>The liquid's surface is found under the vessel (one column through its middle: the sea, a lake, lava). Water reaches a cell
/// whose bottom is under the surface if a path of such cells joins it to the outside: under a hull, round it, into a hole below the
/// waterline. An open boat's hold stays dry until its rim goes under (the path would have to climb over the rim); a sealed hull stays
/// dry inside; a hole floods what is behind it.</item>
/// <item>Cells water reaches with the open sky above them in a straight line (open water round the vessel, a hold swamped) are wet at
/// once. The rest is compartments (joined cells under a deck or a hull): each fills from the bottom up as fast as its openings let water
/// in, 0.6 sqrt(2 g d) m^3/s through each 1 m^2 face, d the depth of the water outside over the water inside, so a hole floods what is
/// behind it over seconds to minutes. A compartment's water drains at once when the surface outside drops below it.</item>
/// <item>Buoyancy: the liquid's weight for every dry cell under the surface (its share under it), at their centre: a ship floats as deep
/// as its weight needs and rights itself when its weight is low; holed, it fills and sinks.</item>
/// <item>Air: the air's weight for its blocks and its sealed rooms, less the rooms' gas: a room of hydrogen lifts.</item>
/// </list>
/// What the shaders hide: the planet's water inside dry cells near the surface (<see cref="Masks"/>), so a hull is dry inside.
/// </summary>
public static class Buoyancy
{
    /// <summary>Most cells a vessel's water graph has (bigger: no water rules: a ring station lives in space).</summary>
    public const int MaxNodes = 1_500_000;
    /// <summary>How far (m) above and below the surface cells are looked at each step; the rest is summed at each look (Tick).</summary>
    public const double Margin = 2;
    /// <summary>Seconds between looks at which cells are wet (and sooner when the surface moved more than half the margin on it).</summary>
    public const double TickS = .1;
    /// <summary>Discharge coefficient of a 1 m^2 opening.</summary>
    public const double Cd = .6;
    /// <summary>Time spent (Stopwatch ticks: the benches): making graphs, looks, steps, the drag's faces; and how many of each.</summary>
    public static long TBuild, TTick, TStep, TUnder, NBuild, NTick, NStep;
    static long Now => System.Diagnostics.Stopwatch.GetTimestamp();
    /// <summary>Test hooks: a liquid surface at this radius (m) everywhere, of this liquid (a block id); null: the planet's.</summary>
    public static double? LevelOverride; public static int LiquidOverride;

    public sealed class Space
    {
        public int Ver; public bool TooBig; public double Age;
        // ---- the graph (made when the vessel changes)
        public int X0, Y0, Z0, SX, SY, SZ; public int[] SIdx;   // straight cells' box: node index or -1 (open space)
        public int BN, BT, BW; public int[] BIdx;               // a hull's skin (band) cells
        public int N; public V3[] P; public int[] Nb; public bool[] Open; public int[] Seeds;
        /// <summary>Per cell, a bit for each side (face order) it is open to in a straight line from outside: with the sky on that side
        /// (up), water reaching it there is open water, wet at once.</summary>
        public byte[] Sky;
        public double RMax; public V3[] Corners = new V3[16]; public int NCorner;
        // ---- the liquid under it
        public double LevelR = double.NaN, Rho; public int Liquid; public double ProbeAge = 1e9; public V3 ProbeAt;
        // ---- the last look
        public bool[] Wet, Reach; public float[] Fill; public double[] H; public int[] Seen; public int Stamp; public int[] Reached; public int ReachedN; public double TickAge = 1e9; public V3 TickUp; public double TickL;
        public double DeepV; public V3 DeepM; public readonly List<int> Near = new();
        public int MaskVer; public uint[] Mask; public int MX0, MY0, MZ0, MSX, MSY, MSZ;
        // ---- the last step (HUD, tests)
        /// <summary>Compartments filling at the last look.</summary>
        public bool InLiquid; public double Disp, Awp, Level, Held; public V3 UpL; public int WetN, Flooding;
        /// <summary>Gravity there (m/s^2, for the water's pressure), and the wall blocks the water crushed at the last look (Crush).</summary>
        public double G, Over; /* (the weight of the ice over a sea shut in under it, Pa) */ public readonly List<(int x, int y, int z)> Crushed = new();
    }

    /// <summary>Its water graph (null: none worked out yet; made again at most twice a second while it changes).</summary>
    public static Space Of(Vessel v) => v.Hydro;
    /// <summary>A vessel asleep (afloat, or on the ground by the water): its cells worked out once, when first seen and when it changed, so
    /// its inside is dry for the player and the shaders (a world opens with every vessel asleep).</summary>
    public static void Keep(Vessel v)
    {
        if (v.Hydro is { } s && (s.Ver == v.Ver || s.P == null && s.ProbeAge < 5)) return;
        V3 c = v.ToWorld(v.CoM); if (c.Len2 <= 0) return;
        Step(v, c, VesselPhysics.GravityAt(c), 0, out _, out _, out _);
    }

    // ======================================================================= the graph
    static Space Build(Vessel v, Space old)
    {
        var s = new Space { Ver = v.Ver };
        if (old != null) { s.LevelR = old.LevelR; s.Rho = old.Rho; s.Liquid = old.Liquid; s.ProbeAge = old.ProbeAge; s.ProbeAt = old.ProbeAt; }
        var r = v.Ring; bool hull = r is { Hull: true };
        if (r != null && !hull || v.Count == 0) { s.TooBig = true; return s; }
        int x0 = v.SMinX, y0 = v.SMinY, z0 = v.SMinZ, x1 = v.SMaxX, y1 = v.SMaxY, z1 = v.SMaxZ;
        if (hull && v.RingCount > 0)
            foreach (var (x, y, z, _, _) in v.Cells())
            {
                if (!v.InRing(x)) continue;
                V3 p = v.Point(x + .5, y + .5, z + .5);
                x0 = Math.Min(x0, (int)Math.Floor(p.X) - 1); y0 = Math.Min(y0, (int)Math.Floor(p.Y) - 1); z0 = Math.Min(z0, (int)Math.Floor(p.Z) - 1);
                x1 = Math.Max(x1, (int)Math.Floor(p.X) + 1); y1 = Math.Max(y1, (int)Math.Floor(p.Y) + 1); z1 = Math.Max(z1, (int)Math.Floor(p.Z) + 1);
            }
        if (x1 < x0) { s.TooBig = true; return s; }
        s.X0 = x0; s.Y0 = y0; s.Z0 = z0; s.SX = x1 - x0 + 1; s.SY = y1 - y0 + 1; s.SZ = z1 - z0 + 1;
        long boxN = (long)s.SX * s.SY * s.SZ, bandN = hull ? (long)r.N * r.T * r.W : 0;
        if (boxN + bandN > MaxNodes) { s.TooBig = true; return s; }
        s.SIdx = new int[boxN]; Array.Fill(s.SIdx, -1);
        int n = 0;
        for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                    if (!v.Beyond(x, y, z)) s.SIdx[(x - x0) + s.SX * ((z - z0) + s.SZ * (y - y0))] = n++;
        if (hull) { s.BN = r.N; s.BT = r.T; s.BW = r.W; s.BIdx = new int[bandN]; for (int i = 0; i < bandN; i++) s.BIdx[i] = n++; }
        s.N = n; s.P = new V3[n]; s.Nb = new int[n * 6]; s.Open = new bool[n]; s.Sky = new byte[n];
        var cell = new (int x, int y, int z)[n]; var mask = new byte[n];
        for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                {
                    int i = s.SIdx[(x - x0) + s.SX * ((z - z0) + s.SZ * (y - y0))]; if (i < 0) continue;
                    cell[i] = (x, y, z); s.P[i] = new V3(x + .5, y + .5, z + .5);
                }
        if (hull)
            for (int y = 0; y < r.T; y++) for (int z = 0; z < r.W; z++) for (int x = 0; x < r.N; x++)
                    {
                        int i = s.BIdx[x + r.N * (z + r.W * y)]; cell[i] = (Vessel.RX + x, y, z); s.P[i] = v.Point(Vessel.RX + x + .5, y + .5, z + .5);
                    }
        for (int i = 0; i < n; i++)
        {
            var (x, y, z) = cell[i]; int id = v.Get(x, y, z);
            int m = id != 0 && AIRT[id] ? SealedFaces(id, v.StateAt(x, y, z)) : 0;
            // a hull's skin cut away: a straight block trimmed to the skin seals nothing past it (its cells are as they are)
            mask[i] = (byte)m; s.Open[i] = m != 63;
            s.RMax = Math.Max(s.RMax, s.P[i].Len);
        }
        var seeds = new List<int>();
        for (int i = 0; i < n; i++)
        {
            var (x, y, z) = cell[i]; bool seed = false;
            for (int k = 0; k < 6; k++)
            {
                var (nx, ny, nz) = v.Next(x, y, z, k, out int back);
                int j = v.Beyond(nx, ny, nz) ? -2 : IndexOf(s, v, nx, ny, nz);
                if (j == -1) j = -2;
                bool closed = (mask[i] >> k & 1) != 0 || j >= 0 && (mask[j] >> back & 1) != 0;
                s.Nb[i * 6 + k] = closed ? -1 : j;
                if (j == -2 && !closed) seed = true;
            }
            if (seed && s.Open[i]) seeds.Add(i);
        }
        s.Seeds = seeds.ToArray();
        // open in a straight line from outside, each way along each axis
        for (int k = 0; k < 6; k++)
        {
            int ax = k / 2; bool pos = k % 2 == 0;
            int la = ax == 0 ? s.SY : s.SX, lb = ax == 2 ? s.SY : s.SZ, len = ax == 0 ? s.SX : ax == 1 ? s.SY : s.SZ;
            for (int a = 0; a < la; a++) for (int b = 0; b < lb; b++)
                {
                    int prev = -2;
                    for (int t = 0; t < len; t++)
                    {
                        int u = pos ? len - 1 - t : t; // from the side face k looks out of, inward
                        int ix = ax == 0 ? u : a, iy = ax == 0 ? a : ax == 1 ? u : b, iz = ax == 2 ? u : b;
                        int i = s.SIdx[ix + s.SX * (iz + s.SZ * iy)];
                        if (i < 0) { prev = -2; continue; } // open space inside the box (past a hull's circle)
                        if (!s.Open[i] || s.Nb[i * 6 + k] != prev) break;
                        s.Sky[i] |= (byte)(1 << k); prev = i;
                    }
                }
        }
        if (hull) for (int i = s.BIdx[0]; i < n; i++) if (s.Open[i]) s.Sky[i] = 63; // (a hull's skin: a hole in it is open water)
        // the box's corners (local): the lowest any cell can be
        int c = 0;
        void Box(double ax0, double ay0, double az0, double ax1, double ay1, double az1) { for (int q = 0; q < 8; q++) s.Corners[c++] = new V3((q & 1) == 0 ? ax0 : ax1, (q & 2) == 0 ? ay0 : ay1, (q & 4) == 0 ? az0 : az1); }
        Box(x0, y0, z0, x1 + 1, y1 + 1, z1 + 1); s.NCorner = c;
        s.Wet = new bool[n]; s.Reach = new bool[n]; s.Fill = new float[n]; s.Reached = new int[n]; s.H = new double[n]; s.Seen = new int[n];
        // what was wet stays wet (by cell)
        if (old is { TooBig: false, Wet: not null })
            for (int i = 0; i < old.N; i++)
            {
                if (!old.Wet[i] && old.Fill[i] <= 0) continue;
                var (x, y, z) = CellOf(old, i, v); int j = IndexOf(s, v, x, y, z); if (j < 0) continue;
                s.Wet[j] = old.Wet[i]; s.Fill[j] = old.Fill[i];
            }
        if (old != null) s.TickAge = Math.Min(old.TickAge, 1);
        return s;
    }
    static int IndexOf(Space s, Vessel v, int x, int y, int z)
    {
        if (v.InRing(x)) { if (s.BIdx == null || y < 0 || y >= s.BT || z < 0 || z >= s.BW) return -1; int bx = v.Wrap(x) - Vessel.RX; return s.BIdx[bx + s.BN * (z + s.BW * y)]; }
        int ix = x - s.X0, iy = y - s.Y0, iz = z - s.Z0;
        if (ix < 0 || iy < 0 || iz < 0 || ix >= s.SX || iy >= s.SY || iz >= s.SZ) return -1;
        return s.SIdx[ix + s.SX * (iz + s.SZ * iy)];
    }
    static (int x, int y, int z) CellOf(Space s, int i, Vessel v)
    {
        if (s.BIdx != null && i >= s.BIdx[0]) { int b = i - s.BIdx[0]; int x = b % s.BN, z = b / s.BN % s.BW, y = b / (s.BN * s.BW); return (Vessel.RX + x, y, z); }
        V3 p = s.P[i]; return ((int)Math.Floor(p.X), (int)Math.Floor(p.Y), (int)Math.Floor(p.Z));
    }
    /// <summary>The node of a local point (a hull's skin cell there, else the straight cell), or -1.</summary>
    static int NodeAt(Space s, Vessel v, V3 l)
    {
        if (v.Ring != null && v.RingCellAt(l, out int rx, out int ry, out int rz, out _)) { int j = IndexOf(s, v, rx, ry, rz); if (j >= 0) return j; }
        return IndexOf(s, v, (int)Math.Floor(l.X), (int)Math.Floor(l.Y), (int)Math.Floor(l.Z));
    }

    // ======================================================================= the liquid's surface
    /// <summary>The liquid's surface (radius, m) in the column through world point c, looking from top down to bot (radii), and which liquid.</summary>
    public static bool Probe(V3 c, double top, double bot, out double surf, out int liquid)
    {
        surf = double.NaN; liquid = 0;
        if (LevelOverride is double lo) { liquid = LiquidOverride != 0 ? LiquidOverride : Blocks.Water; surf = lo; return bot < lo; }
        V3 up = M.Nrm(c); top = Math.Min(top, R + HMAX + 2); if (bot > top) return false;
        for (double rr = top; rr >= bot; rr -= 1)
        {
            V3 p = up * rr; if (!LIQ[GetAt(p.X, p.Y, p.Z)]) continue;
            if (!BlockPos.TryAt(p.X, p.Y, p.Z, out var bp) || bp.Core) return false;
            var tp = bp; int id = bp.Id;
            for (int i = 0; i < 400 && tp.TryOffset(0, 1, 0, out var u) && u.Id == id; i++) tp = u;
            int lvl = BlockStates.TryGet(tp.Key, out ushort st) ? WaterSim.LevelOf(st) : 8;
            surf = bands[tp.B].inner + tp.Y + lvl / 8.0; liquid = id; return true;
        }
        return false;
    }

    // ======================================================================= a look: which cells are wet
    static readonly List<int> Comp = new();
    static void Tick(Vessel v, Space s, V3 upL, double L, double dt)
    {
        s.TickAge = 0; s.TickUp = upL; s.TickL = L; double g = VesselPhysics.GravityAt(v.ToWorld(v.CoM)).Len; // (the pull here: water runs in as fast as it falls)
        int n = s.N; var P = s.P; var Nb = s.Nb;
        // where water reaches from outside: cells whose bottom is under the surface, joined to the outside by such cells
        for (int q = 0; q < s.ReachedN; q++) s.Reach[s.Reached[q]] = false;
        int head = 0, tail = 0; var R_ = s.Reached;
        foreach (int i in s.Seeds) if (M.Dot(P[i], upL) - .5 < L && !s.Reach[i]) { s.Reach[i] = true; R_[tail++] = i; }
        while (head < tail)
        {
            int i = R_[head++];
            for (int k = 0; k < 6; k++)
            {
                int j = Nb[i * 6 + k]; if (j < 0 || s.Reach[j] || !s.Open[j]) continue;
                if (M.Dot(P[j], upL) - .5 >= L) continue;
                s.Reach[j] = true; R_[tail++] = j;
            }
        }
        s.ReachedN = tail;
        // wet: dried where water no longer reaches; open water (the sky above it in a straight line) at once
        var H = s.H; for (int i = 0; i < n; i++) H[i] = M.Dot(P[i], upL);
        for (int i = 0; i < n; i++) if ((s.Wet[i] || s.Fill[i] > 0) && !s.Reach[i]) { s.Wet[i] = false; s.Fill[i] = 0; }
        byte sky = (byte)(1 << Vessel.FaceOf(upL)); int flooding = 0;
        for (int q = 0; q < tail; q++) { int i = R_[q]; if ((s.Sky[i] & sky) != 0) { s.Wet[i] = true; s.Fill[i] = 0; } }
        // behind its openings, each compartment (joined cells water reaches that are not open water) fills from the bottom up, as fast as
        // its openings let water in: 0.6 sqrt(2 g d) m^3/s through each 1 m^2 face, d the depth of the water outside over the water in it
        s.Stamp++; var comp = Comp;
        for (int q = 0; q < tail; q++)
        {
            int i0 = R_[q]; if ((s.Sky[i0] & sky) != 0 || s.Seen[i0] == s.Stamp) continue;
            comp.Clear(); comp.Add(i0); s.Seen[i0] = s.Stamp; int faces = 0;
            for (int ci = 0; ci < comp.Count; ci++)
            {
                int i = comp[ci];
                for (int k = 0; k < 6; k++)
                {
                    int j = Nb[i * 6 + k]; if (j == -1) continue;
                    if (j == -2 || s.Reach[j] && (s.Sky[j] & sky) != 0) { faces++; continue; }
                    if (!s.Reach[j] || s.Seen[j] == s.Stamp) continue;
                    s.Seen[j] = s.Stamp; comp.Add(j);
                }
            }
            int cnt = 0; double frac = 0; foreach (int i in comp) { if (s.Wet[i]) cnt++; frac += s.Fill[i]; }
            if (cnt == comp.Count) continue;
            comp.Sort((x, y) => H[x].CompareTo(H[y]));
            double level = cnt > 0 ? H[comp[cnt - 1]] + .5 : H[comp[0]] - .5, inflow = faces * Cd * Math.Sqrt(2 * g * Math.Max(.05, L - level));
            double total = Math.Min(comp.Count, cnt + frac + inflow * dt); int nw = (int)total;
            for (int t = 0; t < comp.Count; t++) { s.Wet[comp[t]] = t < nw; s.Fill[comp[t]] = 0; }
            if (nw < comp.Count) { s.Fill[comp[nw]] = (float)(total - nw); if (faces > 0) flooding++; }
        }
        s.Flooding = flooding;
        // the dry cells deep under the surface, summed once; those near it looked at every step
        s.DeepV = 0; s.DeepM = new V3(); s.Near.Clear(); int wetN = 0;
        for (int i = 0; i < n; i++)
        {
            double h = M.Dot(P[i], upL);
            if (h - .5 > L + Margin) continue;
            if (s.Wet[i]) { wetN++; if (h + .5 > L - Margin) s.Near.Add(i); continue; }
            if (h + .5 <= L - Margin) { s.DeepV += 1; s.DeepM += P[i]; } else s.Near.Add(i);
        }
        s.WetN = wetN;
        Crush(v, s, upL, L);
        MakeMask(v, s, upL, L);
    }

    // ======================================================================= crushed
    /// <summary>Test hook: no crushing.</summary>
    public static bool NoCrush;
    static double minCrush = -1;
    static readonly (int x, int y, int z)[] Steps = { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
    /// <summary>The last crushing (tests, HUD): which vessel, how deep (m) the room was, the water's pressure there (bar), how many blocks.</summary>
    public static (Vessel v, double depth, double bar, int blocks) LastCrush;
    /// <summary>
    /// The water's pressure on a vessel's walls: a dry room (dry open cells) under the surface with water outside a wall of it: the wall's
    /// blocks (up to 4 thick, from the room out to the water along each axis) take the pressure of the water at the room's depth over the
    /// 1 bar inside (rho g d), together as much as their crush pressures added up (BlockDefinition.Crush: a thicker wall takes more). Past
    /// that they give in, all of them: they break (Crushed: Step's caller takes them out) and the water comes in through the hole.
    /// </summary>
    static void Crush(Vessel v, Space s, V3 upL, double L)
    {
        s.Crushed.Clear(); if (NoCrush || s.BIdx != null || s.Rho <= 0 || s.G <= 0) return;
        if (minCrush < 0) { minCrush = double.MaxValue; foreach (var d in DEFS) if (d != null) minCrush = Math.Min(minCrush, d.Crush); }
        double dMin = (minCrush * 1e5 - s.Over) / (s.Rho * s.G); var seen = new HashSet<long>(); var walls = new List<(int x, int y, int z)>();
        for (int i = 0; i < s.N; i++)
        {
            if (!s.Open[i] || s.Wet[i]) continue;
            double depth = L - s.H[i]; if (depth < dMin) continue;
            double pa = s.Rho * s.G * depth + s.Over; var (x, y, z) = CellOf(s, i, v);
            foreach (var (dx, dy, dz) in Steps)
            {
                walls.Clear(); double holds = 0; bool water = false;
                for (int t = 1; t <= 4; t++)
                {
                    int cx = x + dx * t, cy = y + dy * t, cz = z + dz * t, j = IndexOf(s, v, cx, cy, cz);
                    if (j < 0) { water = M.Dot(new V3(cx + .5, cy + .5, cz + .5), upL) < L; break; } // (past its box: the sea, if under the surface)
                    if (s.Open[j]) { water = s.Wet[j]; break; } // (open: the water, or another dry room: nothing pushes)
                    int id = v.Get(cx, cy, cz); if (id <= 0) break;
                    walls.Add((cx, cy, cz)); holds += DEFS[id].Crush * 1e5;
                }
                if (!water || walls.Count == 0 || pa <= holds) continue;
                foreach (var c in walls) if (seen.Add(Vessel.CellKey(c.x, c.y, c.z))) s.Crushed.Add(c);
                LastCrush = (v, depth, pa / 1e5, s.Crushed.Count);
            }
        }
    }

    // ======================================================================= every step
    /// <summary>Buoyancy and the liquid's damping for one step: force and torque (world, about the centre of mass), and how much of its
    /// weight the liquid holds up (0..; over 1: it floats). Returns false when no liquid is near.</summary>
    public static bool Step(Vessel v, V3 comW, V3 g, double h, out V3 F, out V3 T, out double held)
    {
        F = new V3(); T = new V3(); held = 0;
        var s = v.Hydro; double r = comW.Len;
        if (LevelOverride == null && r - v.BoundsRadius > R + HMAX + 2) { if (s != null) s.InLiquid = false; return false; }
        // the liquid under it first (a vessel on dry land never makes the graph)
        v.Hydro = s ??= new Space { Ver = -1 };
        s.Age += h; s.ProbeAge += h; s.TickAge += h; s.InLiquid = false; s.Held = 0;
        if (s.ProbeAge > .25 || (comW - s.ProbeAt).Len > 1)
        {
            s.ProbeAge = 0; s.ProbeAt = comW; V3 bc = v.BoundsCentre;
            if (Probe(bc, bc.Len + v.BoundsRadius + 1, bc.Len - v.BoundsRadius - 1, out double surf, out int liq)) { s.LevelR = surf; s.Liquid = liq; s.Rho = LiquidDensity[liq]; double ice = PlanetTerrain.IceOver(M.Nrm(bc), out _, out double under, out _); s.Over = ice > 2 && surf - World.R < under + 3 ? 917 * s.G * ice : 0; }
            else s.LevelR = double.NaN;
        }
        if (double.IsNaN(s.LevelR) || s.LevelR < v.BoundsCentre.Len - v.BoundsRadius) return false;
        if (s.P == null && !s.TooBig || s.Ver != v.Ver && (s.Age > .5 || s.TooBig || s.P == null)) { long tb = Now; v.Hydro = s = Build(v, s); TBuild += Now - tb; NBuild++; }
        if (s.TooBig) return false;
        V3 upW = comW / r, upL = new(M.Dot(upW, v.Ex), M.Dot(upW, v.Ey), M.Dot(upW, v.Ez)); V3 comL = v.CoM;
        double L = M.Dot(comL, upL) + (s.LevelR - r);
        double lo = double.MaxValue; for (int i = 0; i < s.NCorner; i++) lo = Math.Min(lo, M.Dot(s.Corners[i], upL));
        if (L < lo - .5) return false; // all of it over the surface
        s.InLiquid = true; s.Level = L; s.UpL = upL; s.G = g.Len;
        double tilt = Math.Acos(Math.Clamp(M.Dot(upL, s.TickUp), -1, 1)) * s.RMax;
        if (s.TickAge >= TickS || Math.Abs(L - s.TickL) > Margin * .5 || tilt > Margin * .5) { long tt = Now; Tick(v, s, upL, L, Math.Min(s.TickAge, 1)); TTick += Now - tt; NTick++; }
        long ts = Now; NStep++;
        double V = s.DeepV, awp = 0; V3 Mo = s.DeepM;
        foreach (int i in s.Near)
        {
            if (s.Wet[i]) continue;
            double hh = M.Dot(s.P[i], upL), sub = Math.Clamp(L - hh + .5, 0, 1); if (sub <= 0) continue;
            V += sub; Mo += s.P[i] * sub; awp += Math.Max(0, 1 - Math.Abs(L - hh));
        }
        s.Disp = V; s.Awp = awp; TStep += Now - ts;
        double gl = g.Len, m = v.Mass; if (V <= 0 || gl <= 0 || m <= 0) return true;
        V3 cbW = v.ToWorld(Mo / V), Fb = upW * (s.Rho * gl * V);
        F += Fb; T += M.Cross(cbW - comW, Fb); held = s.Held = s.Rho * V / m;
        // the liquid soaks up bobbing and rocking (waves carry it away): about a seventh of critical damping up and down, and the
        // rocking (not turning about the vertical) a share of the way each second as much as it is held up
        double vup = M.Dot(v.Vel, upW), c = .3 * Math.Sqrt(s.Rho * gl * Math.Max(awp, 1) * m), f = Math.Min(c * h / m, .5) * m / h;
        F -= upW * (vup * f);
        double kw = Math.Min(1, held) * .6; var Iw = VesselPhysics.WorldInertia(v);
        V3 rock = v.AngVel - upW * M.Dot(v.AngVel, upW); // (rocking only: turning about the vertical is the water's drag on the hull and its fins)
        T -= Mul(Iw, rock) * Math.Min(kw, .5 / h);
        return true;
    }
    static V3 Mul(double[,] A, V3 x) => new(A[0, 0] * x.X + A[0, 1] * x.Y + A[0, 2] * x.Z, A[1, 0] * x.X + A[1, 1] * x.Y + A[1, 2] * x.Z, A[2, 0] * x.X + A[2, 1] * x.Y + A[2, 2] * x.Z);

    /// <summary>The share of a drag silhouette's faces (local centres, cd) under the surface, and their centre (local), in the last step's
    /// liquid. False: not in a liquid.</summary>
    public static bool Under(Vessel v, List<(V3 p, double cd)> faces, out double share, out V3 at)
    {
        share = 0; at = new V3(); var s = v.Hydro; if (s == null || !s.InLiquid || faces == null || faces.Count == 0) return false;
        long tu = Now; try {
        V3 upL = s.UpL; double L = s.Level, sum = 0, w = 0; V3 c = new();
        foreach (var (p, cd) in faces) { double sub = Math.Clamp(L - M.Dot(p, upL) + .5, 0, 1); sum += cd; if (sub > 0) { w += cd * sub; c += p * (cd * sub); } }
        if (w <= 0 || sum <= 0) return false;
        share = w / sum; at = c / w; return true;
        } finally { TUnder += Now - tu; }
    }

    /// <summary>The air's lift (world force and torque about the centre of mass): its blocks' volume, and each sealed room's (less the gas
    /// in it: a room of hydrogen lifts, a room of air at the outside's pressure weighs what it holds up).</summary>
    public static void Air(Vessel v, V3 comW, V3 g, double rho, ref V3 F, ref V3 T)
    {
        if (rho <= 0 || v.Count == 0) return;
        V3 up = -g; double gl = g.Len; if (gl <= 0) return;
        var c = RoomsOf(v);
        if (c.Ver != v.Ver) { c.Ver = v.Ver; c.BlockV = 0; foreach (var (_, _, _, id, _) in v.Cells()) c.BlockV += SolidVolume(id); }
        F += up * (rho * c.BlockV); // its blocks' own volume (at about its centre of mass: no torque)
        var rooms = c.Rooms;
        foreach (var rm in rooms)
        {
            if (rm.Leaking || rm.Vent || rm.Cells == null || !rm.Box.Set) continue;
            double lift = rm.Envelope ? Balloons.Lift(rm, rho) : rho * rm.Free - rm.Kg; if (Math.Abs(lift) < 1e-6) continue;
            var b = rm.Box; V3 at = v.ToWorld(v.Point((b.X0 + b.X1 + 1) * .5, (b.Y0 + b.Y1 + 1) * .5, (b.Z0 + b.Z1 + 1) * .5));
            V3 f = up * lift; F += f; T += M.Cross(at - comW, f);
        }
    }
    sealed class RoomList { public double T = -1e9; public readonly List<GasRoom> Rooms = new(); public int Ver = -1; public double BlockV; }
    static double[] solidV;
    /// <summary>m^3 of a block's collision boxes (a full block 1, a plate a sixteenth, a torch nothing).</summary>
    public static double SolidVolume(int id)
    {
        solidV ??= new double[DEFS.Length]; if (id <= 0 || id >= solidV.Length) return 0;
        if (solidV[id] == 0) { var b = COLL[id]; double vol = 0; if (DEFS[id]?.Displaces is >= 0 and var said) vol = said; else if (b == null) vol = 1; else foreach (var x in b) vol += (x.X1 - x.X0) * (x.Y1 - x.Y0) * (x.Z1 - x.Z0); solidV[id] = Math.Min(1, vol) + 1e-9; }
        return solidV[id] - 1e-9;
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Vessel, RoomList> roomCache = new();
    static double clock;
    /// <summary>Adds physics time (the room lists are looked at again once a second).</summary>
    internal static void Advance(double dt) => clock += dt;
    static RoomList RoomsOf(Vessel v)
    {
        var c = roomCache.GetOrCreateValue(v); if (clock - c.T < 1 && clock >= c.T) return c;
        c.T = clock; c.Rooms.Clear(); foreach (var rm in GasRooms.All.Values) if (rm.Valve.V == v.Id) c.Rooms.Add(rm);
        return c;
    }

    // ======================================================================= dry inside: the player, the camera, the shaders
    /// <summary>Is world point w in a dry cell of a vessel in a liquid (a hull's inside, a boat's hold): not swimming there, and the
    /// planet's water there is not drawn.</summary>
    public static bool DryAt(V3 w)
    {
        foreach (var v in Vessels.All)
        {
            var s = v.Hydro; if (s == null || !s.InLiquid || s.TooBig) continue;
            if ((w - v.BoundsCentre).Len2 > v.BoundsRadius * v.BoundsRadius) continue;
            int i = NodeAt(s, v, v.ToLocal(w)); if (i >= 0 && !s.Wet[i]) return true;
        }
        return false;
    }

    /// <summary>Bits of the mask (all vessels together) the shaders get.</summary>
    public const int MaskBits = 2048 * 32;
    /// <summary>The dry cells of the box's layers near the surface, a bit each (1: hide the planet's water there).</summary>
    static void MakeMask(Vessel v, Space s, V3 upL, double L)
    {
        s.MaskVer++;
        // the axis nearest up, and the layers along it any cell of which comes within the margin of the surface
        int ax = Math.Abs(upL.X) >= Math.Abs(upL.Y) && Math.Abs(upL.X) >= Math.Abs(upL.Z) ? 0 : Math.Abs(upL.Y) >= Math.Abs(upL.Z) ? 1 : 2;
        double ua = ax == 0 ? upL.X : ax == 1 ? upL.Y : upL.Z;
        int[] lo = { s.X0, s.Y0, s.Z0 }, sz = { s.SX, s.SY, s.SZ };
        // the rest of the height: the other two axes over the box
        double restLo = 0, restHi = 0;
        for (int a = 0; a < 3; a++)
        {
            if (a == ax) continue; double u = a == 0 ? upL.X : a == 1 ? upL.Y : upL.Z, e0 = u * lo[a], e1 = u * (lo[a] + sz[a]);
            restLo += Math.Min(e0, e1); restHi += Math.Max(e0, e1);
        }
        int first = int.MaxValue, last = int.MinValue;
        for (int t = 0; t < sz[ax]; t++)
        {
            double c0 = ua * (lo[ax] + t), c1 = ua * (lo[ax] + t + 1);
            double hLo = Math.Min(c0, c1) + restLo, hHi = Math.Max(c0, c1) + restHi;
            if (hHi < L - Margin || hLo > L + Margin) continue;
            first = Math.Min(first, t); last = Math.Max(last, t);
        }
        if (first > last) { s.Mask = null; return; }
        int[] o = { s.X0, s.Y0, s.Z0 }, d = { s.SX, s.SY, s.SZ }; o[ax] += first; d[ax] = last - first + 1;
        long cells = (long)d[0] * d[1] * d[2]; if (cells > MaskBits) { s.Mask = null; return; }
        s.MX0 = o[0]; s.MY0 = o[1]; s.MZ0 = o[2]; s.MSX = d[0]; s.MSY = d[1]; s.MSZ = d[2];
        var bits = s.Mask is { } mk && mk.Length >= (cells + 31) / 32 ? mk : new uint[(cells + 31) / 32]; Array.Clear(bits);
        int k = 0;
        for (int z = 0; z < d[2]; z++) for (int y = 0; y < d[1]; y++) for (int x = 0; x < d[0]; x++, k++)
                {
                    int i = s.SIdx[(o[0] + x - s.X0) + s.SX * ((o[2] + z - s.Z0) + s.SZ * (o[1] + y - s.Y0))];
                    if (i >= 0 && !s.Wet[i]) bits[k >> 5] |= 1u << (k & 31);
                }
        s.Mask = bits;
    }
    /// <summary>Up to 4 vessels' masks for the shaders, nearest the camera first: (vessel, its mask).</summary>
    public static List<(Vessel v, Space s)> Masks(V3 cam)
    {
        var o = new List<(Vessel, Space)>();
        foreach (var v in Vessels.All)
        {
            var s = v.Hydro; if (s is not { InLiquid: true, TooBig: false, Mask: not null }) continue;
            if ((v.BoundsCentre - cam).Len - v.BoundsRadius > 3000) continue;
            o.Add((v, s));
        }
        o.Sort((a, b) => (a.Item1.BoundsCentre - cam).Len2.CompareTo((b.Item1.BoundsCentre - cam).Len2));
        if (o.Count > 4) o.RemoveRange(4, o.Count - 4);
        return o;
    }
}
