namespace CubePlanet;

/// <summary>
/// What the flight computer shows of a vessel (VESSELS.md section 35): its masses, its propellant by kind, its stages with their engines,
/// its rooms and its power. Only numbers, nothing drawn (UI/FlightComputer.cs draws them). A ship docked into a station is part of the
/// station's vessel: it can be taken alone (<see cref="Make"/>'s shipOnly: the cells of the docking seam the pod is in).
/// </summary>
public sealed class FlightData
{
    /// <summary>One kind of propellant: kg there is and what its tanks hold. Thrusters: in tanks no main engine reaches (RCS).</summary>
    public sealed class Prop { public string Id, Name; public double Kg, Cap; public bool Thrusters; public double Full => Cap > 0 ? Kg / Cap : 0; }
    /// <summary>What these engines burn: of each kind so many kg are in the tanks their fuel lines reach, blocks and sealed spaces of a hull alike, and so many fit in (an empty one too).</summary>
    public static List<(string prop, double kg, double cap)> InTanks(Vessel v, IEnumerable<VesselPhysics.EngineCell> engines)
    {
        var inf = VesselPhysics.Get(v); var l = new List<(string prop, double kg, double cap)>(); var es = engines.ToList(); foreach (string prop in es.Select(e => e.D.Fuel).Concat(es.Where(e => e.D.Mix > 0).Select(e => e.D.Oxidizer)).Where(p => p != null).Distinct())
        {
            var reach = es.Where(e => e.D.Fuel == prop || e.D.Mix > 0 && e.D.Oxidizer == prop).SelectMany(e => e.Fuel).ToHashSet(); double kg = 0, cap = 0; foreach (var t in inf.Tanks) if (t.Prop == prop && reach.Contains(t.Fuel)) { kg += v.Entity(t.X, t.Y, t.Z)?.Num("fill") ?? 0; cap += DEFS[v.Get(t.X, t.Y, t.Z)]?.Vessel?.Tank?.Capacity ?? 0; }
            var seen = new HashSet<GasRoom>(); foreach (var (x, y, z, g) in inf.FuelPorts) if (reach.Contains(g) && TankPortBehavior.Tank(v.At(x, y, z)) is { } r && (r.Holds == TankPortBehavior.LiquidOf(prop) || r.Holds == 0 && v.Entity(x, y, z) is { } e && TankPortBehavior.Prop(e) == prop) && seen.Add(r)) { kg += TankPortBehavior.Kg(r); cap += r.Free * Propellants.Density(prop); }
            if (cap > 0) l.Add((prop, kg, cap));
        }
        return l;
    }
    /// <summary>The engines of the stage that burns (the lowest of those lit; none lit: the stage lit next).</summary>
    public static List<VesselPhysics.EngineCell> Burning(Vessel v)
    {
        var first = SideBoosters.First(v); var lit = first.Where(e => v.Engines.Contains(e.Key)).ToList(); if (lit.Count > 0) return lit; lit = VesselPhysics.Get(v).Main.Where(e => v.Engines.Contains(e.Key)).ToList(); return lit.Count > 0 ? lit : first;
    }
    public sealed class EngineType { public string Name; public int Count, Lit, Out; public bool Rcs; public double Thrust, ThrustVac, Isp; }
    /// <summary>A stage: what is between two decouplers. Below: the stages let go before it lights.</summary>
    public sealed class Stage
    {
        public int No; public string Name; public int MinY, MaxY; public double Mass, PropKg, PropCap; public readonly List<Prop> Props = new(); public readonly List<EngineType> Engines = new();
        /// <summary>Full thrust of its main engines here and in a vacuum (N), propellant flow (kg/s).</summary>
        public double Thrust, ThrustVac, Flow;
        /// <summary>Mass it lifts when lit: itself and every stage over it.</summary>
        public double MassLit, Burnable;
        public double Twr, TwrVac, BurnTime, Dv; public bool HasEngines; public int Lit;
        /// <summary>Its thrusters' own propellant (kg), in tanks no main engine reaches.</summary>
        public double ThrusterKg;
        public double Dry => Mass - PropKg - ThrusterKg; public double Full => PropCap > 0 ? PropKg / PropCap : 0;
        internal readonly HashSet<int> Segs = new();
        /// <summary>The boosters at the sides: they burn with the stage after them in the list and go first.</summary>
        public bool Side;
    }
    public Vessel V; public bool ShipOnly, CanSplit; public string Name;
    public double Mass, PropKg, PropCap, ThrusterKg, Dv; public double Dry => Mass - PropKg - ThrusterKg;
    /// <summary>Its lowest block.</summary>
    public int Foot => Stages.Count > 0 ? Stages.Min(s => s.MinY) : V.MinY;
    /// <summary>A ring station's two halves together (0: not one).</summary>
    public double PairMass;
    public readonly List<Prop> Props = new(); public readonly List<Stage> Stages = new(); public int Blocks;
    /// <summary>Thrust to weight now and at full throttle, of the engines lit (or lit next), with everything it carries now.</summary>
    public double TwrNow, TwrFull;

    public static string PropName(string id) => id switch { "liquid_hydrogen" => "LIQUID HYDROGEN", "liquid_oxygen" => "LIQUID OXYGEN", "liquid_methane" => "LIQUID METHANE", "liquid_argon" => "LIQUID ARGON", _ => id.Replace('_', ' ').ToUpperInvariant() };

    // ---------- the blocks' own mass by segment: counted once per change of the vessel (and again every few seconds: chests fill) ----------
    sealed class Shape
    {
        /// <summary>The segment each segment goes with: VesselPhysics' segments are parted by air too (a hull's frames and pods inside and on its
        /// skin, held by it); what holds together when the decouplers fire is one.</summary>
        public readonly Dictionary<int, int> Goes = new();
        public int One(int s) { while (Goes.TryGetValue(s, out int t) && t != s) s = t; return s; }
        public readonly List<(int x, int y, int z)> Legs = new(), Shields = new();
        public int Ver, Count; public bool Ship; public long At; public readonly Dictionary<int, double> SegKg = new(); public readonly Dictionary<int, (int lo, int hi)> SegY = new();
        public Picture Pic;
    }
    static readonly Dictionary<int, Shape> shapes = new();
    /// <summary>A side view: cells of a small grid, each the number of the segment seen there + 1 (0: nothing), rows from the bottom.</summary>
    public sealed class Picture
    {
        public int W, H; public double Scale; public int[,] Seg; public readonly List<Tank> Tanks = new();
        /// <summary>A tank in it: its place on the grid and its room.</summary>
        public sealed class Tank { public double X0, Y0, X1, Y1; public GasRoom Room; public string Prop; }
    }
    public Picture Pic;
    Func<int, int, int, bool> mine;
    /// <summary>Is this block part of what is shown (the docked ship alone: not the station's)?</summary>
    public bool Shows(BlockPos p) => !ShipOnly || p.V == V.Id && mine(p.X, p.Y, p.Z);
    /// <summary>The segment each stage number covers, for the side view.</summary>
    public Stage StageOfSeg(int seg) { if (one != null) seg = one(seg); return Stages.FirstOrDefault(s => s.Segs.Contains(seg)); } Func<int, int> one;

    /// <summary>The docking seam whose smaller side holds the pod's cell, when it has one: the docked ship's own cells.</summary>
    static HashSet<long> ShipCells(Vessel v, (int x, int y, int z)? pod, out bool other)
    {
        other = false; if (v.Seams.Count == 0 || pod is not { } p) return null; long k = Vessel.CellKey(p.x, p.y, p.z);
        var mine = v.Seams.Where(s => s.Cells.Contains(k)).OrderBy(s => s.Cells.Count).FirstOrDefault(); if (mine != null) return mine.Cells;
        other = true; return v.Seams[0].Cells;
    }

    /// <summary>The numbers of v now. pod: the seat's cell (which side of a docking seam is the ship); shipOnly: only that side.</summary>
    public static FlightData Make(Vessel v, (int x, int y, int z)? pod, bool shipOnly)
    {
        var inf = VesselPhysics.Get(v); var ship = ShipCells(v, pod, out bool others); bool split = ship != null; shipOnly &= split;
        bool Mine(int x, int y, int z) => !shipOnly || ship.Contains(Vessel.CellKey(x, y, z)) != others;
        var fd = new FlightData { V = v, ShipOnly = shipOnly, CanSplit = split, mine = Mine };
        fd.Name = !shipOnly ? v.Name : others ? v.Seams[0].Other : v.Seams.First(s => ReferenceEquals(s.Cells, ship)).Name; if (string.IsNullOrEmpty(fd.Name)) fd.Name = v.Name;
        if (inf.FuelPorts.Count > 0 || v.LumpMass > 0) TankPortBehavior.Lumps(v, inf.FuelPorts.Select(p => (p.x, p.y, p.z)));
        int Seg(int x, int y, int z) => inf.Seg.GetValueOrDefault(Vessel.CellKey(x, y, z));

        // ---- propellant: tank blocks and the rooms behind tank ports, by stage and by kind; a tank no main engine reaches feeds thrusters
        var mainGroups = new HashSet<int>(); foreach (var e in inf.Engines) if (!e.D.Rcs) foreach (int g in e.Fuel) mainGroups.Add(g);
        var tanks = new List<(int seg, int group, string prop, double kg, double cap, bool block)>();
        double blockFill = 0; var fillSeg = new Dictionary<int, double>();
        foreach (var t in inf.Tanks)
        {
            if (!Mine(t.X, t.Y, t.Z)) continue; int id = v.Get(t.X, t.Y, t.Z); var d = DEFS[id]; if (d?.Vessel?.Tank == null) continue;
            double kg = v.Entity(t.X, t.Y, t.Z)?.Num("fill") ?? d.State.Find("fill")?.DefNumber ?? 0; blockFill += kg; fillSeg[t.Seg] = fillSeg.GetValueOrDefault(t.Seg) + kg;
            tanks.Add((t.Seg, t.Fuel, t.Prop, kg, d.Vessel.Tank.Capacity, true));
        }
        foreach (var (x, y, z, g) in inf.FuelPorts)
        {
            if (!Mine(x, y, z) || TankPortBehavior.Tank(v.At(x, y, z)) is not { } room) continue;
            string prop = room.Holds > 0 ? TankPortBehavior.Props.FirstOrDefault(p => TankPortBehavior.LiquidOf(p) == room.Holds) : null; prop ??= v.Entity(x, y, z) is { } pe ? TankPortBehavior.Prop(pe) : TankPortBehavior.Props[0];
            tanks.Add((Seg(x, y, z), g, prop, TankPortBehavior.Kg(room), room.Free * Propellants.Density(prop), false));
        }
        static void Add(List<Prop> to, string id, double kg, double cap, bool thr)
        {
            var p = to.FirstOrDefault(q => q.Id == id && q.Thrusters == thr); if (p == null) to.Add(p = new Prop { Id = id, Name = PropName(id), Thrusters = thr }); p.Kg += kg; p.Cap += cap;
        }

        // ---- the blocks
        shapes.TryGetValue(v.Id, out var sh); long now = Environment.TickCount64;
        if (sh == null || sh.Ver != v.Ver || sh.Ship != shipOnly || v.Count < 20000 && now - sh.At > 5000)
        {
            sh = new Shape { Ver = v.Ver, Ship = shipOnly, At = now };
            if (!shipOnly && inf.Seg.Count == 0 && v.Count > 60000)
            {   // a big station in one piece: its mass is known, none of its cells need looking at
                sh.Count = v.Count; sh.SegKg[0] = v.Mass - v.LumpMass - blockFill - v.RiderMass; sh.SegY[0] = (v.MinY, v.MaxY);
            }
            else
            {
                if (inf.SegMinY.Count > 1)
                {
                    var planes = VesselPhysics.HullCuts(v, inf.Decouplers); var nb = new List<(int x, int y, int z)>();
                    foreach (var (x, y, z, _, _) in v.Made())
                    {
                        int s = sh.One(Seg(x, y, z)); v.AroundHold(x, y, z, nb);
                        foreach (var (nx, ny, nz) in nb)
                        {
                            if (v.Get(nx, ny, nz) == 0) continue; int t = sh.One(Seg(nx, ny, nz)); if (t == s || VesselPhysics.Cut(v, x, y, z, nx, ny, nz) || planes.Count > 0 && VesselPhysics.Crosses(v, planes, x, y, z, nx, ny, nz)) continue;
                            sh.Goes[Math.Max(s, t)] = Math.Min(s, t); s = Math.Min(s, t);
                        }
                    }
                }
                foreach (var (x, y, z, id, st) in v.Made())
                {
                    if (!Mine(x, y, z)) continue; int s = sh.One(Seg(x, y, z)); var ent = v.Entity(x, y, z); double m = Vessel.CellMass(id, ent, st);
                    if (DEFS[id]?.Vessel?.Tank != null) m -= ent?.Num("fill") ?? DEFS[id].State.Find("fill")?.DefNumber ?? 0;
                    sh.SegKg[s] = sh.SegKg.GetValueOrDefault(s) + m; sh.Count++; if (BEH[id] is LandingLegBehavior) sh.Legs.Add((x, y, z)); if (DEFS[id].Heat.Ablates && DEFS[id].PartOf((uint)v.StateAt(x, y, z)) <= 0) sh.Shields.Add((x, y, z));
                    int py = v.InRing(x) ? (int)Math.Floor(v.Point(x + .5, y + .5, z + .5).Y) : y;
                    sh.SegY[s] = sh.SegY.TryGetValue(s, out var r) ? (Math.Min(r.lo, py), Math.Max(r.hi, py)) : (py, py);
                }
            }
            sh.Pic = v.Count <= 250000 ? Draw(v, Mine, (x, y, z) => sh.One(Seg(x, y, z)), inf) : null; shapes[v.Id] = sh; if (shapes.Count > 40) shapes.Clear();
        }
        fd.Pic = sh.Pic; fd.Blocks = sh.Count; fd.one = sh.One; fd.Legs = sh.Legs; fd.Shields = (sh.Shields.Count, sh.Shields.Count == 0 ? 1 : sh.Shields.Min(c => 1 - Reentry.Worn(v, DEFS[v.Get(c.x, c.y, c.z)], c.x, c.y, c.z)));

        // ---- stages: the segments by where they start, from the bottom (side boosters start together: one stage)
        var sides = shipOnly ? null : SideBoosters.Of(v); var sideSegs = sides == null ? new HashSet<int>() : inf.Seg.Where(q => sides.Of(q.Key) != null).Select(q => sh.One(q.Value)).ToHashSet();
        foreach (var (s, y) in sh.SegY.OrderBy(q => sideSegs.Contains(q.Key) ? 0 : 1).ThenBy(q => q.Value.lo))
        {
            var st = fd.Stages.LastOrDefault(); if (sideSegs.Contains(s)) { if (st == null) fd.Stages.Add(st = new Stage { Side = true, MinY = y.lo, MaxY = y.hi }); }
            else if (st == null || st.Side || y.lo - st.MinY > 1) fd.Stages.Add(st = new Stage { MinY = y.lo, MaxY = y.hi });
            st.Segs.Add(s); st.MaxY = Math.Max(st.MaxY, y.hi); st.Mass += sh.SegKg[s];
        }
        double rider = pod is { } pc && Mine(pc.x, pc.y, pc.z) ? v.RiderMass : 0;
        if (rider > 0 && fd.StageOfSeg(Seg(pod.Value.x, pod.Value.y, pod.Value.z)) is { } ps) ps.Mass += rider;
        foreach (var t in tanks)
        {
            var st = fd.StageOfSeg(t.seg); bool thr = t.block && !mainGroups.Contains(t.group);
            Add(fd.Props, t.prop, t.kg, t.cap, thr); if (st == null) continue;
            st.Mass += t.kg; Add(st.Props, t.prop, t.kg, t.cap, thr); if (!thr) { st.PropKg += t.kg; st.PropCap += t.cap; } else st.ThrusterKg += t.kg;
        }
        double r0 = v.ToWorld(v.CoM).Len, bar = Atmosphere.Outside(r0).Bar, grav = PlanetBody.Gravity(r0);
        if (Bearings.Of(v) is { } br) fd.PairMass = br.Ring.Mass + br.Spine.Mass;
        double alsoPushed = fd.PairMass > 0 && !shipOnly ? fd.PairMass - v.Mass : 0; // (its engines push the station's other half too)
        foreach (var st in fd.Stages)
        {
            var es = inf.Engines.Where(e => st.Segs.Contains(sh.One(e.Seg)) && Mine(e.X, e.Y, e.Z)).ToList();
            foreach (var g in es.GroupBy(e => v.Get(e.X, e.Y, e.Z)))
            {
                var d = g.First().D; int n = g.Count();
                st.Engines.Add(new EngineType { Name = DEFS[g.Key]?.Name ?? "ENGINE", Count = n, Rcs = d.Rcs, Lit = g.Count(e => v.Engines.Contains(e.Key)), Out = g.Count(e => v.Engines.Contains(e.Key) && e.Out), Thrust = d.Thrust(bar) * n, ThrustVac = d.Thrust(0) * n, Isp = d.IspVac });
                if (d.Rcs) continue;
                st.Thrust += d.Thrust(bar) * n; st.ThrustVac += d.Thrust(0) * n; st.Flow += d.MassFlow * n;
            }
            st.Engines.Sort((a, b) => a.Rcs != b.Rcs ? (a.Rcs ? 1 : -1) : b.ThrustVac.CompareTo(a.ThrustVac));
            st.HasEngines = st.Flow > 0; st.Lit = st.Engines.Where(e => !e.Rcs).Sum(e => e.Lit); st.MassLit = fd.Stages.Where(q => st.Side || !q.Side && q.MinY >= st.MinY).Sum(q => q.Mass) + alsoPushed;
            if (!st.HasEngines) continue;
            // what its engines can burn: the two propellants run out together only in the engines' own ratio. Engines of different propellants
            // (a station's nuclear ones and its docked ship's methane ones) one kind after the other
            double left = st.MassLit;
            foreach (var kind in es.Where(e => !e.D.Rcs).GroupBy(e => (e.D.Fuel, Ox: e.D.Mix > 0 ? e.D.Oxidizer : null)).OrderByDescending(k => k.Sum(e => e.D.ThrustVac)))
            {
                var groups = new HashSet<int>(kind.SelectMany(e => e.Fuel)); double ff = kind.Sum(e => e.D.FuelFlow), of = kind.Sum(e => e.D.OxidizerFlow), fl = ff + of, ve = kind.Sum(e => e.D.ThrustVac) / fl;
                double Has(string prop) => tanks.Where(t => groups.Contains(t.group) && t.prop == prop).Sum(t => t.kg);
                double burn = of > 0 ? Math.Min(Has(kind.Key.Fuel) * fl / ff, Has(kind.Key.Ox) * fl / of) : Has(kind.Key.Fuel); if (burn <= 0 || left <= burn) continue;
                st.Burnable += burn; st.BurnTime += burn / fl; st.Dv += ve * Math.Log(left / (left - burn)); left -= burn;
            }
            st.Twr = st.MassLit > 0 ? st.Thrust / (st.MassLit * grav) : 0; st.TwrVac = st.MassLit > 0 ? st.ThrustVac / (st.MassLit * grav) : 0;
        }
        if (sides != null && fd.Stages.Count > 1 && fd.Stages[0].Side)
        {   // boosters and the stage between them burn together: what that gives until they go, and what is left for it alone
            var (bo, co) = (fd.Stages[0], fd.StageOfSeg(sides.Core.Count > 0 ? sides.Core[0].Seg : -1)); var c = SideBoosters.Burn(v, sides, fd.Mass0(alsoPushed)); bo.Dv = c.With; bo.BurnTime = c.WithTime;
            if (co != null && !co.Side) { co.Dv = c.After; co.BurnTime = c.WithTime + c.AfterTime; bo.Twr = (bo.Thrust + co.Thrust) / (bo.MassLit * grav); bo.TwrVac = (bo.ThrustVac + co.ThrustVac) / (bo.MassLit * grav); }
        }
        int no = 0; foreach (var st in fd.Stages) if (!st.Side && (st.HasEngines || fd.Stages.Count > 1)) st.No = ++no;
        foreach (var st in fd.Stages) st.Name = fd.Stages.Count == 1 ? fd.Name.ToUpperInvariant() : st.Side ? (sides.Boosters.Count == 1 ? "SIDE BOOSTER" : $"{sides.Boosters.Count} SIDE BOOSTERS") : st.HasEngines ? $"STAGE {st.No}" : $"PART {st.No}";
        fd.Mass = fd.Stages.Sum(s => s.Mass); foreach (var p in fd.Props) if (!p.Thrusters) { fd.PropKg += p.Kg; fd.PropCap += p.Cap; } else fd.ThrusterKg += p.Kg;
        fd.Props.Sort((a, b) => a.Thrusters != b.Thrusters ? (a.Thrusters ? 1 : -1) : b.Cap.CompareTo(a.Cap)); fd.Dv = fd.Stages.Sum(s => s.Dv);
        double lit = inf.Engines.Where(e => !e.D.Rcs && v.Engines.Contains(e.Key) && !e.Out && Mine(e.X, e.Y, e.Z)).Sum(e => e.D.Thrust(bar) * EngineGroups.LimitNow(v, e.Key)), w = (fd.Mass + alsoPushed) * grav;
        if (w > 0) { if (lit > 0) { fd.TwrNow = lit * Math.Clamp(v.Throttle, 0, 1) / w; fd.TwrFull = lit / w; } else fd.TwrFull = fd.Stages.FirstOrDefault(s => s.HasEngines)?.Twr ?? 0; }
        return fd;
    }

    double Mass0(double more) => Stages.Sum(s => s.Mass) + more;
    /// <summary>The side view: the vessel seen along its thinner way across, its longer way (or its height) up the picture, at most 96 cells.</summary>
    static Picture Draw(Vessel v, Func<int, int, int, bool> mine, Func<int, int, int, int> seg, VesselPhysics.Info inf)
    {
        double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9, z0 = 1e9, z1 = -1e9; var pts = new List<(double x, double y, double z, int s)>();
        foreach (var (x, y, z, _, _) in v.Made())
        {
            if (!mine(x, y, z)) continue; V3 p = v.InRing(x) ? v.Point(x + .5, y + .5, z + .5) : new V3(x + .5, y + .5, z + .5); pts.Add((p.X, p.Y, p.Z, seg(x, y, z)));
            x0 = Math.Min(x0, p.X); x1 = Math.Max(x1, p.X); y0 = Math.Min(y0, p.Y); y1 = Math.Max(y1, p.Y); z0 = Math.Min(z0, p.Z); z1 = Math.Max(z1, p.Z);
        }
        if (pts.Count == 0) return null;
        bool useX = x1 - x0 >= z1 - z0; double a0 = (useX ? x0 : z0) - .5, aw = (useX ? x1 - x0 : z1 - z0) + 1, h = y1 - y0 + 1, b0 = y0 - .5, cell = Math.Max(1, Math.Max(aw, h) / 96);
        var pic = new Picture { W = (int)Math.Ceiling(aw / cell), H = (int)Math.Ceiling(h / cell), Scale = cell }; pic.Seg = new int[pic.W, pic.H];
        foreach (var p in pts) pic.Seg[Math.Clamp((int)(((useX ? p.x : p.z) - a0) / cell), 0, pic.W - 1), Math.Clamp((int)((p.y - b0) / cell), 0, pic.H - 1)] = p.s + 1;
        foreach (var (x, y, z, _) in inf.FuelPorts)
        {
            if (!mine(x, y, z) || TankPortBehavior.Tank(v.At(x, y, z)) is not { Cells: not null } room || room.CellCount > 2_500_000) continue;
            double tx0 = 1e9, tx1 = -1e9, ty0 = 1e9, ty1 = -1e9;
            foreach (var c in room.Cells.List)
            {
                V3 p = v.InRing(c.X) ? v.Point(c.X + .5, c.Y + .5, c.Z + .5) : new V3(c.X + .5, c.Y + .5, c.Z + .5); double a = useX ? p.X : p.Z;
                tx0 = Math.Min(tx0, a - .5); tx1 = Math.Max(tx1, a + .5); ty0 = Math.Min(ty0, p.Y - .5); ty1 = Math.Max(ty1, p.Y + .5);
            }
            pic.Tanks.Add(new Picture.Tank { X0 = (tx0 - a0) / cell, X1 = (tx1 - a0) / cell, Y0 = (ty0 - b0) / cell, Y1 = (ty1 - b0) / cell, Room = room, Prop = v.Entity(x, y, z) is { } e ? TankPortBehavior.Prop(e) : "liquid_oxygen" });
        }
        return pic;
    }

    // ---------- what comes apart and joins ----------
    /// <summary>Its landing legs' cells.</summary>
    public List<(int x, int y, int z)> Legs = new();
    /// <summary>Its heat shields that char away: how many, what the most worn has left (0..1).</summary>
    public (int n, double left) Shields;
    /// <summary>Is a cell (by its key) on the pod's side of the docking (all of a vessel that is not docked)?</summary>
    public static Func<long, bool> MineOf(Vessel v, (int x, int y, int z) pod) { var ship = ShipCells(v, pod, out bool others); return ship == null ? _ => true : k => ship.Contains(k) != others; }
    /// <summary>Decouplers that let go the same way and hold the same two parts together, or stand side by side: fired together (one alone would part nothing). Up: m over the vessel's lowest block; A, B: what is on its two
    /// sides. Far: on the ship docked to it (a lander still in the stage it came up in: let go from the pod that has come for it).</summary>
    public sealed class Joint { public List<VesselPhysics.DecouplerCell> Cells = new(); public bool Hull, Far; public double Up; public string A, B; }
    public List<Joint> Joints()
    {
        var inf = VesselPhysics.Get(V); var res = new List<Joint>(); var left = inf.Decouplers.OrderBy(d => mine(d.X, d.Y, d.Z) ? 0 : 1).ThenBy(d => d.Y).ToList(); int foot = Foot;
        string Side(int x, int y, int z) => inf.Seg.TryGetValue(Vessel.CellKey(x, y, z), out int s) && StageOfSeg(s) is { } st ? st.Name : null;
        // the segments on a decoupler's two sides, and what a part of the docked ship is called: after its cabin, else its engines
        (int, int) Two(VesselPhysics.DecouplerCell d) { var (x, y, z) = V.Next(d.X, d.Y, d.Z, Vessel.FaceOf(d.North)); int a = inf.Seg.GetValueOrDefault(Vessel.CellKey(d.X, d.Y, d.Z), -1), b = inf.Seg.GetValueOrDefault(Vessel.CellKey(x, y, z), -1); return a < b ? (a, b) : (b, a); }
        string Other(int x, int y, int z)
        {
            if (!inf.Seg.TryGetValue(Vessel.CellKey(x, y, z), out int s)) return null; foreach (var (k, seg) in inf.Seg) if (seg == s) { var (cx, cy, cz) = Vessel.Unkey(k); if (!mine(cx, cy, cz) && Cabin.Of(V.Get(cx, cy, cz)) != null) return DEFS[V.Get(cx, cy, cz)].Name.ToUpperInvariant(); }
            var es = inf.Engines.Where(e => e.Seg == s && !e.D.Rcs && !mine(e.X, e.Y, e.Z)).ToList(); return es.Count == 0 ? "THE REST OF IT" : $"THE PART WITH {es.Count} {DEFS[V.Get(es[0].X, es[0].Y, es[0].Z)].Name.ToUpperInvariant()}{(es.Count > 1 ? "S" : "")}";
        }
        while (left.Count > 0)
        {
            var j = new Joint { Far = !mine(left[0].X, left[0].Y, left[0].Z) }; var two = Two(left[0]); j.Cells.Add(left[0]); left.RemoveAt(0);
            for (int i = 0; i < j.Cells.Count; i++)
                for (int k = left.Count - 1; k >= 0; k--)
                { var (a, b) = (j.Cells[i], left[k]); if ((Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) + Math.Abs(a.Z - b.Z) == 1 || two.Item1 >= 0 && two.Item1 != two.Item2 && Two(b) == two) && M.Dot(a.North, b.North) > .9) { j.Cells.Add(b); left.RemoveAt(k); } }
            var c = j.Cells[0]; double cut = VesselPhysics.HullCut(V, c.X, c.Y, c.Z, c.North); j.Hull = !double.IsNaN(cut); j.Up = j.Cells.Average(q => q.Y) - foot; var (nx, ny, nz) = V.Next(c.X, c.Y, c.Z, Vessel.FaceOf(c.North));
            (j.A, j.B) = j.Far ? (Other(c.X, c.Y, c.Z), Other(nx, ny, nz)) : (Side(c.X, c.Y, c.Z), Side(nx, ny, nz));
            if (j.Hull && !j.Far) { string lo = Stages.LastOrDefault(s => s.MinY < cut - .5)?.Name, hi = Stages.FirstOrDefault(s => s.MinY >= cut - 1.5 && s.Name != lo)?.Name; (j.A, j.B) = (lo ?? j.A, hi ?? j.B); }
            if (!j.Hull && j.Cells.All(q => { var (x, y, z) = V.Next(q.X, q.Y, q.Z, Vessel.FaceOf(q.North)); return V.Get(x, y, z) == 0; })) continue; /* (it has let go already) */ j.A ??= "NOTHING"; j.B ??= "NOTHING"; res.Add(j);
        }
        return res;
    }
    public sealed class Dock { public VesselDocking.Port P; public bool Docked, Hatch, Open; public string With; public double Up; }
    /// <summary>Its docking ports and hatches: free, or docked to what.</summary>
    public List<Dock> Docks()
    {
        var res = new List<Dock>(); int foot = Foot;
        foreach (var p in VesselDocking.Ports(V))
        {
            if (!mine(p.X, p.Y, p.Z)) continue; var at = V.At(p.X, p.Y, p.Z); bool dk = VesselDocking.Docked(V, p.X, p.Y, p.Z, p.N); string with = null;
            if (dk) { long a = Vessel.CellKey(p.X, p.Y, p.Z), b = Vessel.CellKey(p.X + (int)Math.Round(p.N.X), p.Y + (int)Math.Round(p.N.Y), p.Z + (int)Math.Round(p.N.Z)); if (V.Seams.FirstOrDefault(s => s.Cells.Contains(a) != s.Cells.Contains(b)) is { } sm) with = sm.Cells.Contains(a) ? sm.Other : sm.Name; }
            res.Add(new Dock { P = p, Docked = dk, With = with, Hatch = HatchBehavior.IsHatch(at.Id), Open = HatchBehavior.IsHatch(at.Id) && HatchBehavior.IsOpen(at), Up = p.Y - foot });
        }
        return res.OrderBy(d => d.Docked ? 0 : 1).ToList();
    }

    // ---------- rooms ----------
    /// <summary>A room aboard: a cabin (gas) or a tank (a tank port's, its liquid).</summary>
    public sealed class RoomInfo
    {
        public GasRoom Room; public string Name; public bool Tank, Mine; public double Bar, TempC, Volume, GasKg, LiquidKg, LiquidFull, O2Bar; public string Liquid, Gas; public List<(string name, double share)> Mix = new();
        /// <summary>Alive in it without a mask: enough oxygen and pressure.</summary>
        public bool Breathable => !Tank && O2Bar >= .16 && O2Bar <= .5 && Bar is > .5 and < 4;
    }
    /// <summary>The rooms of a vessel (a ring station's both halves'), cabins first; here: the pod's cell (the room it is in is marked).</summary>
    public static List<RoomInfo> Rooms(Vessel v, (int x, int y, int z)? pod, FlightData d = null)
    {
        var ids = Ids(v); var res = new List<RoomInfo>(); int n = 0; var here = pod is { } p ? GasRooms.Around(v.At(p.x, p.y, p.z)) : null;
        foreach (var r in GasRooms.All.Values.Where(r => ids.Contains(r.Valve.V) && (r == here || d == null || d.Shows(r.Valve))).OrderBy(r => r.Valve.V).ThenBy(r => r.Valve.Y).ThenBy(r => r.Valve.Z).ThenBy(r => r.Valve.X))
        {
            bool tank = BEH[r.Valve.Id] is TankPortBehavior; string own = BlockStates.entities.TryGetValue(r.Valve.Key, out var e) ? e.Text : ""; if (!tank && r != here) n++;
            var i = new RoomInfo { Room = r, Tank = tank, Mine = r == here, Bar = r.Bar, TempC = r.Temp - 273.15, Volume = r.Free, GasKg = r.Kg, LiquidKg = TankPortBehavior.Kg(r) };
            if (r.Holds > 0) { i.Liquid = DEFS[r.Holds]?.Name ?? "liquid"; i.LiquidFull = r.Free > 0 ? r.PoolVolume / r.Free : 0; }
            var comp = r.C.GasComp(); for (int k = 0; k < comp.Length; k++) if (comp[k] >= .0005) i.Mix.Add((Substance.Names[k], comp[k])); i.Mix.Sort((a, b) => b.share.CompareTo(a.share));
            i.Gas = Gas.Name(r.Gas); i.O2Bar = i.Bar >= Contents.Overfull ? 0 : r.C.PartialBar(Substance.O2, r.Volume);
            i.Name = !string.IsNullOrEmpty(own) ? own.Replace('\n', ' ') : tank ? $"{(r.Holds > 0 ? i.Liquid : e != null ? PropName(TankPortBehavior.Prop(e)) : "EMPTY").ToUpperInvariant()} TANK" : r == here ? "CABIN" : $"ROOM {n}";
            res.Add(i);
        }
        return res.OrderBy(i => i.Mine ? 0 : i.Tank ? 2 : 1).ToList();
    }
    /// <summary>Gives a room a name (kept in its valve's or tank port's block entity; empty: its own name back).</summary>
    public static void Rename(GasRoom r, string name) { if (r.Valve.Id != 0) BlockStates.EntityOrNew(r.Valve, r.Valve.Id).Text = name?.Trim() ?? ""; }
    /// <summary>The grids that count as one vessel: both halves of a ring station.</summary>
    static HashSet<int> Ids(Vessel v) { var s = new HashSet<int> { v.Id }; if (Bearings.Of(v) is { } b) { s.Add(b.Ring.Id); s.Add(b.Spine.Id); } return s; }

    // ---------- power ----------
    /// <summary>Machines of one kind on a network: E/s made and used in the last step.</summary>
    public sealed class Machines { public string Name; public int Id, Count, Off; public double Made, Used; public readonly List<BlockEntity> All = new(); }
    public sealed class Grid
    {
        /// <summary>How many idle networks this stands for (0: one of its own).</summary>
        public int Idle;
        public EnergyNet.Net Net; public double Made, Used, FromBatteries, ToBatteries, Stored, Capacity, Wanted; public int Batteries; public readonly List<Machines> Kinds = new();
        /// <summary>Seconds until its batteries are empty (or full) at this rate; infinity when they stay as they are.</summary>
        public double EmptyIn => FromBatteries - ToBatteries > 1e-6 ? Stored / (FromBatteries - ToBatteries) : double.PositiveInfinity;
        public double FullIn => ToBatteries - FromBatteries > 1e-6 ? (Capacity - Stored) / (ToBatteries - FromBatteries) : double.PositiveInfinity;
    }
    /// <summary>The power networks with machines aboard, the biggest first.</summary>
    public static List<Grid> Power(Vessel v, FlightData d = null)
    {
        var ids = Ids(v); var res = new Dictionary<EnergyNet.Net, Grid>(); EnergyNet.WatchUntil = Environment.TickCount64 + 2000;
        foreach (var (_, net) in EnergyNet.NetOf)
        {
            if (res.ContainsKey(net) || net.Machines.Count == 0 || !ids.Contains(net.Machines[0].Pos.V) || d is { ShipOnly: true } && !net.Machines.Any(m => d.Shows(m.Pos))) continue;
            var g = res[net] = new Grid { Net = net }; var kinds = new Dictionary<int, Machines>();
            foreach (var e in net.Machines)
            {
                var (made, used) = EnergyNet.LastFlow.GetValueOrDefault(e.Pos.Key);
                if (BEH[e.BlockId] is BatteryBehavior) { g.Batteries++; g.FromBatteries += made; g.ToBatteries += used; g.Stored += e.Num("energy"); g.Capacity += BatteryBehavior.Capacity; }
                else { g.Made += made; g.Used += used; }
                if (!kinds.TryGetValue(e.BlockId, out var k)) kinds[e.BlockId] = k = new Machines { Id = e.BlockId, Name = DEFS[e.BlockId]?.Name ?? "MACHINE" };
                k.Count++; k.Made += made; k.Used += used; k.All.Add(e); if (e.Num(EnergyNet.OffKey) > .5) k.Off++;
            }
            g.Wanted = net.Demand; g.Kinds.AddRange(kinds.Values.OrderByDescending(k => k.Made + k.Used).ThenByDescending(k => k.Count));
        }
        // networks with nothing on and no batteries (a station's dozens of farm pumps, each with its own line) together
        var idle = res.Values.Where(g => g.Batteries == 0 && g.Made + g.Used + g.Wanted < 1e-9).ToList();
        if (idle.Count > 1)
        {
            var all = new Grid { Net = idle[0].Net, Idle = idle.Count };
            foreach (var k in idle.SelectMany(g => g.Kinds)) { var t = all.Kinds.FirstOrDefault(q => q.Id == k.Id); if (t == null) all.Kinds.Add(t = new Machines { Id = k.Id, Name = k.Name }); t.Count += k.Count; t.Off += k.Off; t.All.AddRange(k.All); }
            foreach (var g in idle) res.Remove(g.Net); res[all.Net] = all;
        }
        return res.Values.OrderBy(g => g.Idle).ThenByDescending(g => g.Made + g.Used + g.FromBatteries).ThenByDescending(g => g.Net.Machines.Count).ToList();
    }
    /// <summary>Every machine of a kind off (it takes part in its network no more) or on again.</summary>
    public static void Switch(Machines k, bool off) { foreach (var e in k.All) { if (off) e.SetNum(EnergyNet.OffKey, 1); else e.Numbers.Remove(EnergyNet.OffKey); } }

    // ---------- alarms ----------
    /// <summary>What is wrong now, the worst first (empty: nothing); red: dangerous.</summary>
    public static List<(string text, bool red)> Alarms(Vessel v, FlightData d, List<RoomInfo> rooms, List<Grid> grids)
    {
        var a = new List<(string, bool)>(); V3 c = v.ToWorld(v.CoM); double r = c.Len, vs = M.Dot(v.Vel, c / r), alt = r - R;
        if (!v.Asleep && vs < -5 && LandingAutopilot.V != v && Kepler.Shape(c, Turning.Seen(c, v.Vel), PlanetBody.Mu).peri < R && alt / -vs < 120) a.Add(($"GROUND IN {alt / -vs:0} S", true));
        if (v.Hot is { Near: > .85 } hot && hot.Id > 0) a.Add(($"{DEFS[hot.Id].Name.ToUpperInvariant()} TOO HOT ({hot.Hot - 273.15:0} C)", true));
        foreach (var i in rooms) if (i.Room.Leaking) a.Add(($"{i.Name} LEAKS ({i.Room.Holes} M2)", true));
        if (rooms.FirstOrDefault(i => i.Mine) is { } me && !me.Breathable && !me.Room.Leaking) a.Add((me.Bar < .5 ? "LOW CABIN PRESSURE" : me.O2Bar < .16 ? "LOW OXYGEN" : me.Bar >= 4 ? $"CABIN PRESSURE TOO HIGH ({me.Bar:0} BAR)" : me.O2Bar > .5 ? "TOO MUCH OXYGEN" : "BAD CABIN AIR", true));
        foreach (var g in grids)
        {
            if (g.Net.DemandMet < .99) a.Add(($"POWER SHORT ({g.Net.DemandMet * 100:0}%)", true)); else if (g.EmptyIn < 600) a.Add(($"BATTERIES EMPTY IN {Time(g.EmptyIn)}", false));
        }
        if (d.Stages.FirstOrDefault(s => s.Lit > 0) is { } st && st.PropCap > 0 && st.Full < .05) a.Add(($"{st.Name} PROPELLANT {st.Full * 100:0}%", false));
        return a;
    }
    public static string Time(double s) => double.IsInfinity(s) || double.IsNaN(s) ? "-" : s < 100 ? $"{s:0} S" : s < 6000 ? $"{s / 60:0} MIN" : s < 172800 ? $"{s / 3600:0.0} H" : $"{s / 86400:0.0} D";
}
