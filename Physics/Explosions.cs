namespace CubePlanet;

/// <summary>
/// Explosions (VESSELS.md section 61): one rule wherever they go off (the ground, a vessel, the air, under water, space).
/// <list type="bullet">
/// <item>An explosion is so many kg of TNT (4.184 MJ each). Its energy leaves it along rays spread evenly all round and thins out with the
/// square of the distance; the air takes up what is left of it over some <see cref="AirReach"/> x kg^1/3 m, water twice that.</item>
/// <item>A block takes what the rays through it carry: less than its toughness (<see cref="Toughness"/>, J) and it stands, and nothing goes on
/// behind it (a wall shields); more and it breaks, and the rest goes on. The planet's blocks and every vessel's alike, in one pass.</item>
/// <item>What stands is pushed: the blast's impulse on each face it meets (about 230 kg^2/3 / r Pa s in sea-level air; in a vacuum only the
/// explosive's own gas pushes, far less), so a vessel is thrown and turned by where it was hit; pieces it broke off fly apart. Animals,
/// items and the player likewise where nothing stands between; animals are hurt by its pressure.</item>
/// <item>What it sets off: other charges it reaches, and propellant tanks it opens (<see cref="Fuel"/>): what mixed of a fuel and oxygen (or the
/// air) before it burned goes off too, the rest burns as a fireball. A crash that opens a tank does the same.</item>
/// </list>
/// </summary>
public static class Explosions
{
    public const double Tnt = 4.184e6, AirReach = 8;
    /// <summary>The most kg of TNT whose breaking is worked out (bigger ones break as much; they push and look as big as they are).</summary>
    public const double MostBreaking = 60000;

    // ---------- what is about to go off, and what is left to take out of the ground ----------
    sealed class Due { public double In, Kg, Fire; public V3 At, L; public Vessel V; public string What; }
    static readonly List<Due> due = new(); static readonly Queue<(BlockPos p, int id)> todo = new();
    /// <summary>The last one (tests, HUD).</summary>
    public sealed class Report { public double Kg, Fire, Reach, Ms; public string What = ""; public int Ground, Aboard, Pieces, Set, Rays; public double RayMs, BreakMs; public V3 At; public double Air; }
    public static Report Last = new(); public static int Count;
    /// <summary>Charges set off that have yet to go off, and their kg in all (checks).</summary>
    public static int DueCount => due.Count; public static double DueKg => due.Sum(d => d.Kg);
    /// <summary>Wrecks are flying (an explosion these last seconds): the game lets vessels' time run slower rather than stand still catching up.</summary>
    public static bool Busy => clock - lastAt < 12; static double lastAt = -1e9;
    public static int Pending => due.Count + todo.Count;
    public static void Clear() { due.Clear(); todo.Clear(); Fx.Clear(); Shake.Clear(); spills.Clear(); Flash = 0; }

    /// <summary>An explosion of kg of TNT after so many seconds, at a world point or (v) a place on a vessel, going along with it. fire: kg of fuel
    /// burning with it as a fireball.</summary>
    public static void Set(double kg, double after, V3 at, Vessel v = null, V3 local = default, string what = "", double fire = 0) => due.Add(new Due { Kg = kg, In = after, At = at, V = v, L = local, What = what, Fire = fire });

    /// <summary>Each frame: those whose time has come go off (the first few; the rest next frame), and some of what they broke is taken out.</summary>
    public static void Tick(double dt)
    {
        foreach (var d in due) d.In -= dt;
        for (int k = 0; k < 2; k++)
        {
            int i = due.FindIndex(d => d.In <= 0); if (i < 0) break; var d = due[i]; due.RemoveAt(i);
            V3 at = d.V != null && Vessels.All.Contains(d.V) ? d.V.ToWorld(d.L) : d.At; Detonate(at, d.Kg, d.What, d.Fire);
        }
        Remove(int.MaxValue, 6); TickFx(dt);
    }
    /// <summary>A block of the ground an impact broke: out over the next frames, like a blast's.</summary>
    public static void Dig(BlockPos p) { if (p.Id is > 0 and int id) todo.Enqueue((p, id)); }
    /// <summary>A hard hit with no blast to speak of: sparks, flying along d.</summary>
    public static void Sparks(V3 at, double J, V3 d)
    {
        int n = (int)Math.Clamp(Math.Cbrt(J) / 8, 4, 60); for (int i = 0; i < n; i++) Fx.Add(new Bit { P = at, V = (d * .5 + Any()) * (10 + 25 * rnd.NextDouble()), Life = .3 + .5 * rnd.NextDouble(), Size = .12 + .12 * rnd.NextDouble(), Spin = 5, Kind = 0 }); lastAt = clock;
    }
    /// <summary>Everything broken taken out now (tests).</summary>
    public static void Finish() { while (todo.Count > 0) Remove(int.MaxValue); }
    static void Remove(int most, double ms = 1e9)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int k = 0; k < most && todo.Count > 0; k++)
        {
            if ((k & 7) == 7 && (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency > ms) return; // (a crater opens over some frames, under the fire)
            var (p, id) = todo.Dequeue(); if (p.Id != id) continue; // (changed since)
            var parts = new List<(BlockPos pos, int part)>(); if (!BlockActions.Parts(p, id, p.State, parts)) parts = new() { (p, 0) };
            BEH[id]?.OnBreak(p, id, p.State);
            foreach (var (q, _) in parts) if (q.Id == id) { BlockStates.entities.Remove(q.Key); q.Set(0); }
            foreach (var (q, _) in parts) BlockActions.NotifyNeighbors(q);
        }
    }

    // ---------- how tough a block is ----------
    static double[] tough;
    /// <summary>What it takes to break a block (J): its definition's "blast" (kJ), else from its mass and the speed it breaks at: dirt 3.8 MJ, stone
    /// 13, concrete 15, a hull's skin 0.3 (most of a blast bounces off the ground: set so craters are as big as real ones). Walls give way sooner
    /// and have their own: planks 0.4, bricks 0.6, stone bricks 4, glass 0.004 (a wooden house is flattened at some 50 kPa).</summary>
    public static double Toughness(int id)
    {
        tough ??= new double[DEFS.Length]; if (id <= 0 || id >= tough.Length) return 0;
        if (tough[id] == 0) { var d = DEFS[id]; tough[id] = d == null ? 1 : d.Blast > 0 ? d.Blast * 1000 : Math.Max(500, 320 * d.Mass * d.CrashSpeed); }
        return tough[id];
    }
    /// <summary>The blast's peak overpressure (kPa) r m from kg of TNT in the air (Kinney and Graham's fit), air: its density over sea level's.</summary>
    public static double Overpressure(double kg, double r, double air)
    {
        double z = Math.Max(.05, r / Math.Cbrt(Math.Max(kg, 1e-6))); double q(double a) => Math.Sqrt(1 + z / a * (z / a));
        return air * 101.3 * 808 * (1 + z / 4.5 * (z / 4.5)) / (q(.048) * q(.32) * q(1.35));
    }
    /// <summary>Its impulse on a face it meets (Pa s): the blast wave's in air, and the explosive's own gas.</summary>
    public static double Impulse(double kg, double r, double air) { r = Math.Max(r, .5); return air * 230 * Math.Pow(kg, 2 / 3.0) / r * Math.Min(1, r / Math.Cbrt(kg) + .3) + 1500 * kg / (4 * Math.PI * r * r); }

    // ---------- one going off ----------
    sealed class Cell { public Vessel V; public int X, Y, Z, Id, Shell = -1; public BlockPos P; public double Got, Pass; public bool Broken; public V3 J, At; }

    /// <summary>It goes off now: kg of TNT at world point c, fire kg of fuel burning with it.</summary>
    public static Report Detonate(V3 c, double kg, string what = "", double fire = 0)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); var rep = new Report { Kg = kg, What = what, At = c, Fire = fire }; Last = rep; Count++; lastAt = clock;
        double air = Math.Clamp(VesselPhysics.DensityAt(c) / Atmosphere.StdDensity, 0, 1.2); bool wet = LIQ[GetAt(c.X, c.Y, c.Z)] && !Buoyancy.DryAt(c); rep.Air = air;
        double W = Math.Min(kg, MostBreaking), cbrt = Math.Cbrt(Math.Max(W, 1e-6)), soak = (wet ? 2 : 1) * AirReach * cbrt, E = W * Tnt * (wet ? 1 : air > .01 ? .5 + .5 * Math.Min(1, air) : .5);
        double Fluence(double r) => E / (4 * Math.PI * r * r) * (air > .01 || wet ? Math.Exp(-r / soak) : 1);
        double reach = 1; while (reach < 220 && Fluence(reach) > 2500) reach *= 1.05; double hard = 1; while (hard < 60 && Fluence(hard) > 300e3) hard *= 1.05; rep.Reach = reach;
        // who is near
        var near = new List<Vessel>(); foreach (var v in Vessels.All) if (v.Count > 0 && (v.BoundsCentre - c).Len < v.BoundsRadius + reach) near.Add(v);
        double dense = Math.Clamp(Math.Max(hard * 1.4, Math.Min(reach, 14)), 5, 24); int n = (int)(4 * Math.PI * dense * dense) /* (a ray a square metre out to there) */; rep.Rays = n; double e0 = E / n, golden = Math.PI * (3 - Math.Sqrt(5));
        var dir = new V3[n]; var e = new double[n]; var here = new Cell[n]; var cells = new Dictionary<(int, long), Cell>(); var touched = new List<Cell>();
        for (int i = 0; i < n; i++) { double y = 1 - 2 * (i + .5) / n, q = Math.Sqrt(1 - y * y), a = golden * i + .37; dir[i] = new V3(q * Math.Cos(a), y, q * Math.Sin(a)); e[i] = e0; }
        // the vessels each ray passes, and from where to where along it
        var pass = new List<(Vessel v, double a, double b)>[n];
        foreach (var v in near) { V3 o = v.BoundsCentre - c; double rr = v.BoundsRadius * v.BoundsRadius; for (int i = 0; i < n; i++) { double along = M.Dot(o, dir[i]), off = o.Len2 - along * along; if (off > rr) continue; double half = Math.Sqrt(rr - off); if (along + half > 0) (pass[i] ??= new()).Add((v, along - half, along + half)); } }
        // what each ray meets on its way, the solid cells in turn (on all cores: only looked up; the air between them costs nothing after)
        var steps = new List<(double r, double ds)>(); for (double r = .25, s0; r < reach; r += s0) { s0 = r < 12 ? .5 : r < 30 ? .8 : r < 80 ? 1.2 : 2; steps.Add((r, s0)); }
        var met = new List<(int step, Vessel v, BlockPos p, long key, int id)>[n];
        System.Threading.Tasks.Parallel.For(0, n, i =>
        {
            List<(int, Vessel, BlockPos, long, int)> l = null; (int, long) was = (0, 0); int deep = 0;
            for (int s = 0; s < steps.Count; s++)
            {
                double r = steps[s].r; V3 w = c + dir[i] * r; bool hit = false;
                if (pass[i] != null) foreach (var (v, from, to) in pass[i])
                {
                    if (r < from || r > to) continue; v.CellAtLocal(v.ToLocal(w), out int x, out int y, out int z); int id = v.Get(x, y, z); if (id == 0) continue;
                    var k = (v.Id, Vessel.CellKey(x, y, z)); hit = true; if (k != was) { was = k; (l ??= new()).Add((s, v, default, k.Item2, id)); } break;
                }
                if (hit) { deep++; continue; }
                int b = GetAt(w.X, w.Y, w.Z); if (b == 0 || LIQ[b] || !BlockPos.TryAt(w.X, w.Y, w.Z, out var p) || p.Core) { was = (0, 0); continue; }
                var kp = (-1, p.Key); if (kp != was) { was = kp; (l ??= new()).Add((s, null, p, kp.Item2, b)); if (!p.Loaded) break; }
                if (++deep > 90) break; // (so much ground: nothing goes through)
            }
            met[i] = l;
        });
        // by steps outward, all rays together: what a cell got from all of them breaks it, and what is left goes on
        var nth = new int[n]; var order = new List<int>[steps.Count]; for (int i = 0; i < n; i++) if (met[i] is { Count: > 0 } m0) (order[m0[0].step] ??= new()).Add(i);
        for (int s = 0; s < steps.Count; s++)
        {
            if (order[s] == null) continue; double r = steps[s].r, A = 4 * Math.PI * r * r / n, share = Math.Min(1, 1 / A), imp = Impulse(kg, r, air) * (wet ? 3 : 1), left = r > 1 && (air > .01 || wet) ? Math.Exp(-(r - 1) / soak) : 1; touched.Clear();
            foreach (int i in order[s])
            {
                here[i] = null; var (_, v, p, key, id) = met[i][nth[i]]; var k = (v?.Id ?? -1, key); V3 w = c + dir[i] * r;
                if (!cells.TryGetValue(k, out var cell)) { cell = new Cell { V = v, P = p, Id = id, At = w }; if (v != null) (cell.X, cell.Y, cell.Z) = Vessel.Unkey(key); cells[k] = cell; }
                if (v == null && !p.Loaded) { e[i] = 0; continue; }
                if (cell.Broken && cell.Shell < s) continue; // (gone when it came)
                here[i] = cell; cell.Got += e[i] * left * share; cell.J += dir[i] * (imp * Math.Min(A, 4)); if (cell.Shell != s) { cell.Shell = s; touched.Add(cell); }
            }
            foreach (var t in touched) { double need = Toughness(t.Id); if (!t.Broken && t.Got >= need) { t.Broken = true; t.Pass = (t.Got - need) / t.Got; } }
            foreach (int i in order[s])
            {
                if (here[i] is { } h) e[i] = h.Broken ? e[i] * h.Pass : 0;
                if (e[i] > e0 * 1e-6 && ++nth[i] < met[i].Count) (order[met[i][nth[i]].step] ??= new()).Add(i);
            }
        }

        rep.RayMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        // ---- the ground: broken blocks out (over the next frames); charges among what it reached go off too
        foreach (var t in cells.Values)
        {
            if (t.Id == 0 || t.V != null || t.Got <= 0) continue;
            if (DEFS[t.Id]?.Vessel?.Charge is { } ch && t.Got > ch.Sensitive) { if (t.P.Id == t.Id) { V3 mid = ChargeBehavior.TakeOut(t.P, t.Id); rep.Set++; Set(ch.Kg, .03 + (mid - c).Len / 3000, mid, what: DEFS[t.Id].Name); } continue; } // (out at once: another blast this moment doesn't set it off again)
            if (t.Broken) { rep.Ground++; todo.Enqueue((t.P, t.Id)); }
            else if (t.Id == Grass && t.Got > 60e3 && t.P.Id == Grass) t.P.Set(GameAssets.BlockReg.Id("dirt")); // (scorched)
        }
        if (rep.Ground > 0) Debris(c, cells.Values.Where(t => t.V == null && t.Broken), kg);
        // ---- vessels: what broke, then each piece that is left pushed by what hit it
        foreach (var g in cells.Values.Where(t => t.V != null && t.Got > 0).GroupBy(t => t.V).ToList())
        {
            var v = g.Key; if (!Vessels.All.Contains(v)) continue; var broke = new List<(int x, int y, int z)>(); HashSet<(int, int, int)> taken = null; // (a stack's blocks: one charge)
            foreach (var t in g)
            {
                if (DEFS[t.Id]?.Vessel?.Charge is { } ch && t.Got > ch.Sensitive) {
                    if (taken?.Contains((t.X, t.Y, t.Z)) == true) continue; taken ??= new(); V3 mid = new(); var ps = VesselEditing.Parts(v, t.X, t.Y, t.Z);
                    foreach (var (px, py, pz) in ps) { taken.Add((px, py, pz)); broke.Add((px, py, pz)); mid += v.Point(px + .5, py + .5, pz + .5); }
                    mid = v.ToWorld(mid / ps.Count); rep.Set++; Set(ch.Kg, .03 + (mid - c).Len / 3000, mid, what: DEFS[t.Id].Name);
                }
                else if (t.Broken) broke.Add((t.X, t.Y, t.Z));
            }
            int before = Vessels.All.Count; var was = new HashSet<Vessel>(Vessels.All); if (broke.Count > 0) { rep.Aboard += broke.Count; Debris(c, g.Where(t => t.Broken), kg); Wreck(v, broke, true); }
            var parts = new List<Vessel>(); if (Vessels.All.Contains(v)) parts.Add(v); parts.AddRange(Vessels.All.Where(o => !was.Contains(o))); rep.Pieces += Math.Max(0, parts.Count - 1);
            foreach (var part in parts)
            {
                if (part.Mass <= 0 || Bearings.All.Count > 0 && Bearings.Of(part) != null) continue; V3 J = new(), T = new(), com = part.ToWorld(part.CoM);
                foreach (var t in g) if (!t.Broken && part.Get(t.X, t.Y, t.Z) != 0) { V3 at = part.ToWorld(part.Point(t.X + .5, t.Y + .5, t.Z + .5)); J += t.J; T += M.Cross(at - com, t.J); }
                if (part != v && J.Len2 == 0) { V3 o = com - c; J = M.Nrm(o) * (Impulse(kg, o.Len, air) * Math.Pow(part.Count, 2 / 3.0)); }
                V3 dv = J / part.Mass; if (dv.Len > 250) dv = dv * (250 / dv.Len); V3 dw = VesselPhysics.Mul(VesselPhysics.Inv(VesselPhysics.WorldInertia(part)), T); if (dw.Len > 12) dw = dw * (12 / dw.Len);
                if (!double.IsFinite(dv.X + dv.Y + dv.Z + dw.X + dw.Y + dw.Z)) continue;
                if (part.Asleep && broke.Count == 0 && dv.Len < .03 && dw.Len < .003) continue; // (a ship hardly nudged sleeps on)
                if (part.Rock == null) { part.Vel += dv; part.AngVel += dw; } /* (a loose moon stays where it is) */ part.Home = false; part.Asleep = false;
            }
        }
        Tidy(); rep.BreakMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency - rep.RayMs;
        // ---- animals, items, the player: pushed, the animals hurt, where nothing stands between
        double body = Math.Max(reach, 12 * Math.Cbrt(kg));
        bool Open(V3 to) { V3 o = to - c; double len = o.Len; if (len < 1.5) return true; o = o / len; for (double s = 1; s < len - .6; s += .5) { V3 w = c + o * s; if (Collision.TerrainSolidAt(w.X, w.Y, w.Z) && !(cells.TryGetValue((-1, BlockPos.TryAt(w.X, w.Y, w.Z, out var q) ? q.Key : 0), out var cl) && cl.Broken)) return false; if (Vessels.SolidAt(w.X, w.Y, w.Z)) return false; } return true; }
        foreach (var en in Entities.All.ToList())
        {
            if (en.Removed || en == Entities.Player) continue; V3 at = en.Center, o = at - c; double r = Math.Max(.5, o.Len); if (r > body || !Open(at)) continue;
            double p = Overpressure(kg, r, air), m = en.Def.MaxHealth > 0 ? 60 : 8; if (en.Def.MaxHealth <= 0 && r < 1.6 * Math.Cbrt(kg)) { en.Removed = true; continue; } // (an item in the fireball)
            en.Vel += M.Nrm(M.Nrm(o) + EntityPhysics.Up(at) * .35) * Math.Min(40, Impulse(kg, r, air) * .6 / m); if (en.Def.MaxHealth > 0 && p > 35) { en.HurtT = 0; en.Beh.Hurt(en, en.Def.MaxHealth * Math.Min(2, (p - 35) / 130), c); }
        }
        var P = PlayerPhysics.P;
        if (P.on && !Pilot.Seated)
        {
            V3 up = PlayerPhysics.UpVec(P.p), at = P.p + up * .9, o = at - c; double r = Math.Max(.5, o.Len);
            if (r < body && Open(at))
            {
                V3 dv = M.Nrm(M.Nrm(o) + up * .4) * Math.Min(45, Impulse(kg, r, air) * .7 / 75);
                if (P.ride != null) P.lv += new V3(M.Dot(dv, P.ride.Ex), M.Dot(dv, P.ride.Ey), M.Dot(dv, P.ride.Ez)); else if (P.space) P.vel += dv; else { double u = M.Dot(dv, up); P.vh += dv - up * u; P.vu += u; if (u > 1) P.gnd = false; }
                if (dv.Len > 3) UI.Note($"The blast threw you ({Overpressure(kg, r, air):0} kPa{(Overpressure(kg, r, air) > 200 ? ": it would have killed you" : "")})", 4);
            }
        }
        Show(c, kg, fire, air, wet); if (!wet) Flames.Blast(c, kg, fire);
        rep.Ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        return rep;
    }
    /// <summary>Crumbs: of the loose pieces of at most three blocks, only the latest few dozen go on as vessels (each is stepped).</summary>
    static void Tidy()
    {
        var crumbs = Vessels.All.Where(v => v.Count <= 3 && v.Name.EndsWith(" part") && Pilot.V != v && !v.Cells().Any(q => DEFS[q.id]?.Vessel is { } p && (p.Charge != null || p.Command))).ToList();
        for (int i = 0; i < crumbs.Count - 14; i++) Vessels.Remove(crumbs[i]);
    }

    // ---------- tanks opened ----------
    /// <summary>Blocks of a vessel broken by a blast or a crash: what was in the tanks they opened goes off, then they are out (VesselSplit.Break).</summary>
    public static void Wreck(Vessel v, ICollection<(int x, int y, int z)> cells, bool blast, V3 vel = default)
    {
        V3 at = new(); foreach (var (x, y, z) in cells) at += v.Point(x + .5, y + .5, z + .5); at = cells.Count > 0 ? at / cells.Count : v.CoM; V3 w = v.ToWorld(at);
        var (kg, fire, name) = Fuel(v, cells, w);
        VesselSplit.Break(v, cells);
        if (kg > .5 || fire > 5) Set(kg, blast ? .12 : .05, w, Vessels.All.Contains(v) ? v : null, at, name, fire);
    }
    /// <summary>
    /// The propellants let out of the tanks those blocks open (tank blocks among them, a hull's tanks whose walls they are; emptied): the kg of TNT what
    /// mixed of them is worth, and the kg of fuel burning in the fireball. Of a fuel and the oxygen it needs a tenth has mixed when it lights, less of big
    /// tanks (they can't mix before it lights: a tonne's share falls with its fourth root); a fuel alone, in air, a fiftieth.
    /// </summary>
    static readonly List<(V3 at, double t, double ch4, double h2, double o2, HashSet<GasRoom> from)> spills = new();
    static double Tanks(HashSet<GasRoom> rooms) => rooms.Sum(TankPortBehavior.Kg);
    static (double kg, double fire, string what) Fuel(Vessel v, ICollection<(int x, int y, int z)> cells, V3 at)
    {
        double methane = 0, hydrogen = 0, oxygen = 0; void Add(string prop, double k) { if (k <= 0) return; if (prop == "liquid_methane") methane += k; else if (prop == "liquid_hydrogen") hydrogen += k; else if (prop == "liquid_oxygen") oxygen += k; }
        var rooms = new HashSet<GasRoom>(); var loose = new List<(string prop, double kg, V3 at)>(); bool ports = VesselPhysics.Get(v).FuelPorts.Count > 0;
        foreach (var (x, y, z) in cells)
        {
            int id = v.Get(x, y, z); if (id == 0) continue;
            if (DEFS[id]?.Vessel?.Tank is { } t && v.Entity(x, y, z) is { } e) { double k0 = e.Num("fill"); Add(t.Propellant, k0); if (k0 > 0) loose.Add((t.Propellant, k0, v.ToWorld(v.Point(x + .5, y + .5, z + .5)))); e.SetNum("fill", 0); }
            if (ports) for (int k = 0; k < 6; k++) { var (nx, ny, nz) = v.Next(x, y, z, k, out _); if (GasRooms.Of(v.At(nx, ny, nz)) is { Holds: not 0, Water: > 0 } r && r.Valve.V == v.Id) rooms.Add(r); }
        }
        // (nothing to light it: what was in the blocks runs out here; a hull's tank keeps what is in it, and that runs out through the hole)
        void Pour() { foreach (var (prop, k, w) in loose) if (GameAssets.BlockReg.Has(prop)) { int liq = GameAssets.BlockReg.Id(prop); Pouring.Dump(liq, k / (GasRoom.Unit * LiquidDensity[liq]), w); } }
        foreach (var r in rooms) Add(GameAssets.BlockReg.Get(r.Holds)?.IdName ?? "", TankPortBehavior.Kg(r));
        // (with what was let out round here these last seconds, not burnt: a tank of oxygen opened before the fuel's)
        for (int i = spills.Count - 1; i >= 0; i--) { var s = spills[i]; if (clock - s.t > 12) spills.RemoveAt(i); else if ((s.at - at).Len < 80) { methane += s.ch4; hydrogen += s.h2; oxygen += s.o2; foreach (var r in s.from) if (!rooms.Contains(r) && r.Holds > 0) { Add(GameAssets.BlockReg.Get(r.Holds)?.IdName ?? "", TankPortBehavior.Kg(r)); rooms.Add(r); } spills.RemoveAt(i); } }
        if (methane + hydrogen <= 0) { if (oxygen > 0) spills.Add((at, clock, 0, 0, oxygen - Tanks(rooms), rooms)); Pour(); return (0, 0, ""); }
        double air = Math.Clamp(VesselPhysics.DensityAt(at) / Atmosphere.StdDensity, 0, 1), mixM = Math.Min(methane, oxygen / 4), mixH = Math.Min(hydrogen, Math.Max(0, oxygen - mixM * 4) / 8);
        double Yield(double kg) => kg <= 0 ? 0 : .1 * Math.Min(1, Math.Pow(1000 / kg, .25));
        double J = (mixM * 50e6 + mixH * 120e6) * Yield(mixM + mixH) + ((methane - mixM) * 50e6 + (hydrogen - mixH) * 120e6) * .02 * air * Math.Min(1, Math.Pow(1000 / Math.Max(1, methane + hydrogen), .25));
        if (air < .05 && oxygen <= 0) { double inM = rooms.Where(r => r.Holds == LiquidMethane).Sum(TankPortBehavior.Kg); spills.Add((at, clock, methane - inM, hydrogen - (Tanks(rooms) - inM), 0, rooms)); Pour(); return (0, 0, ""); } // (space: it waits for oxygen)
        foreach (var r in rooms) { r.Water = 0; r.Liquid = 0; } // (gone in the fire)
        return (J / Tnt, air > .05 || oxygen > 0 ? (air > .05 ? methane + hydrogen : mixM + mixH) : 0, $"{v.Name}'s tanks");
    }

    // ---------- what it looks like ----------
    public class Bit { public V3 P, V; public double T, Life, Size, Spin; public int Kind, Id; } // (kind 0 fire, 1 smoke, 2 a block's bits, 3 spray, 4 liquid pouring, 5 cold mist)
    public static readonly List<Bit> Fx = new(); static readonly List<(double at, double size)> Shake = new(); static double clock; static readonly Random rnd = new(7);
    /// <summary>How bright the flash is on the screen (0..1), and how far the view shakes now (m).</summary>
    public static double Flash, Shaking;
    static V3 Any() { double y = rnd.NextDouble() * 2 - 1, a = rnd.NextDouble() * 2 * Math.PI, q = Math.Sqrt(1 - y * y); return new V3(q * Math.Cos(a), y, q * Math.Sin(a)); }
    static void Show(V3 c, double kg, double fire, double air, bool wet)
    {
        V3 up = VesselPhysics.GravityAt(c); up = up.Len > 0 ? -M.Nrm(up) : new V3(0, 1, 0);
        double ball = Math.Max(Math.Min(45, 1.4 * Math.Cbrt(Math.Max(kg, .2))), fire > 0 ? Math.Min(45, 1.6 * Math.Cbrt(fire)) : 0), life = Math.Min(5, .5 + .1 * ball + (fire > 0 ? .25 * Math.Pow(fire, 1 / 6.0) : 0)); int n = (int)Math.Clamp(24 + ball * 9, 24, 330); double big = Math.Min(ball, 14 + (ball - 14) * .35);
        if (Fx.Count > 1300) Fx.RemoveRange(0, Fx.Count - 1300);
        for (int i = 0; i < n; i++)
        {
            V3 d = Any(); double f = Math.Cbrt(rnd.NextDouble()), q = rnd.NextDouble();
            if (wet) { Fx.Add(new Bit { P = c + d * (ball * .3), V = (up * (6 + 10 * q) + d * 5) * Math.Min(3, Math.Sqrt(ball) * .6), Life = 1.5 + q * 1.5, Size = .25 + .08 * ball * q, Kind = 3 }); continue; }
            Fx.Add(new Bit { P = c + d * (ball * .15), V = d * (ball * f * (2.2 + 1.6 * q)), Life = life * (.6 + .6 * q), Size = big * (.16 + .16 * q), Spin = q * 6, Kind = 0 });
            if (air > .05) for (int k = 0; k < 2; k++) { V3 d2 = Any(); double q2 = rnd.NextDouble(); Fx.Add(new Bit { P = c + d2 * (ball * .45), V = d2 * (ball * .5 * f) + up * (1.5 + ball * (.2 + .35 * q2)), Life = life * 2 + 2 + 4 * q2, Size = big * (.09 + .14 * q2), Spin = q2 * 2, Kind = 1, T = -life * (.25 + .4 * q2) }); } // (smoke: rising, thinning out)
        }
        V3 eye = new(C.x, C.y, C.z); double r = Math.Max(1, (eye - c).Len); Flash = Math.Max(Flash, Math.Clamp(6 * Math.Cbrt(kg) / r - .05, 0, .85));
        double shake = air * 1.1 * Math.Cbrt(kg) / r; if (shake > .01) Shake.Add((clock + r / 340, Math.Min(.35, shake))); // (it arrives with the sound)
    }
    static void Debris(V3 c, IEnumerable<Cell> broken, double kg)
    {
        var l = broken.ToList(); int n = Math.Min(70, 12 + l.Count); V3 up = VesselPhysics.GravityAt(c); up = up.Len > 0 ? -M.Nrm(up) : new V3();
        for (int i = 0; i < n && l.Count > 0; i++)
        {
            var t = l[rnd.Next(l.Count)]; V3 o = t.At - c; double s = Math.Min(70, (6 + 14 * rnd.NextDouble()) * Math.Pow(Math.Max(1, kg), .12));
            Fx.Add(new Bit { P = t.At, V = M.Nrm(M.Nrm(o) + up * .7 + Any() * .5) * s + (t.V != null ? t.V.Vel : new V3()), Life = 3 + 4 * rnd.NextDouble(), Size = .12 + .3 * rnd.NextDouble(), Spin = 4 + 8 * rnd.NextDouble(), Kind = 2, Id = t.Id });
        }
    }
    static void TickFx(double dt)
    {
        clock += dt; Flash = Math.Max(0, Flash - dt * (1.2 + Flash)); Shaking = 0;
        for (int i = Shake.Count - 1; i >= 0; i--) { double a = clock - Shake[i].at; if (a > 1.2) Shake.RemoveAt(i); else if (a > 0) Shaking = Math.Max(Shaking, Shake[i].size * (1 - a / 1.2)); }
        if (Fx.Count == 0) return; double h = Math.Min(dt, .1);
        for (int i = Fx.Count - 1; i >= 0; i--)
        {
            var b = Fx[i]; b.T += h; if (b.T > b.Life) { Fx[i] = Fx[^1]; Fx.RemoveAt(Fx.Count - 1); continue; } if (b.T < 0) continue;
            double drag = VesselPhysics.DensityAt(b.P) / Atmosphere.StdDensity; b.V *= Math.Exp(-h * drag * (b.Kind == 0 ? 3.2 : b.Kind == 1 ? 1.2 : b.Kind == 5 ? 1.5 : .15));
            if (b.Kind is 2 or 3) { b.V += VesselPhysics.FallAt(b.P, b.V) * h; V3 q = b.P + b.V * h; if (b.V.Len2 > .01 && Collision.TerrainSolidAt(q.X, q.Y, q.Z)) { V3 u = M.Nrm(b.P); double vu = M.Dot(b.V, u); b.V = (b.V - u * vu) * .5 + u * Math.Abs(vu) * .25; b.Spin *= .5; if (b.V.Len < 1) { b.V = new V3(); b.Spin = 0; } } }
            b.P += b.V * h;
        }
    }
}

/// <summary>
/// An explosive charge ("charge": kg of TNT; fuse s; impact m/s: a hit this fast sets it off): right click lights its fuse (again: puts it out); a
/// detonator links it (Detonator); a blast that reaches it sets it off. On a vessel it goes along with it: a bomb is a charge dropped by a decoupler.
/// </summary>
public sealed class ChargeBehavior : BlockBehavior
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override bool Usable => true;
    public static bool Is(int id) => id > 0 && DEFS[id]?.Vessel?.Charge != null;
    public override bool OnUse(BlockPos p, int id, int state)
    {
        p = Electric.MainPart(p); var e = BlockStates.EntityOrNew(p, id); var d = DEFS[id].Vessel.Charge; if (e == null) return false;
        if (Detonator.Held) { bool on = e.Num("linked") < .5; e.SetNum("linked", on ? 1 : 0); UI.Note(on ? $"{DEFS[id].Name} linked to the detonator (right click away from a charge: fire)" : $"{DEFS[id].Name}: link undone", 3); return true; }
        if (e.Num("fuse") > 0) { e.SetNum("fuse", 0); UI.Note("The fuse is out", 2); }
        else { e.SetNum("fuse", d.Fuse); UI.Note($"The fuse burns: {d.Kg:N0} kg of TNT go off in {d.Fuse:0} s. Get {SafeFrom(d.Kg):0} m away, or behind something solid (right click: put it out)", 5); }
        return true;
    }
    /// <summary>How far off its pressure is under 20 kPa (m).</summary>
    public static double SafeFrom(double kg) { double r = 1; while (Explosions.Overpressure(kg, r, 1) > 20) r += .5; return r; }
    public override void OnTick(BlockEntity e, double dt)
    {
        double f = e.Num("fuse"); if (f <= 0) return; f -= dt; e.SetNum("fuse", Math.Max(f, 1e-6)); if (f <= 0) { e.SetNum("fuse", 0); Fire(e); }
    }
    /// <summary>The charge one of whose blocks is p (of the ground) out, all of it (a stack is several blocks); where its middle was.</summary>
    public static V3 TakeOut(BlockPos p, int id)
    {
        var l = new List<(BlockPos pos, int part)>(); if (!BlockActions.Parts(p, id, p.State, l) || l.Count == 0) l = new() { (p, 0) };
        V3 mid = new(); foreach (var (q, _) in l) mid += q.Center; foreach (var (q, _) in l) if (q.Id == id) { BlockStates.entities.Remove(q.Key); q.Set(0); }
        return mid / l.Count;
    }
    /// <summary>It goes off.</summary>
    public static void Fire(BlockEntity e, double after = 0)
    {
        var p = e.Pos; int id = e.BlockId; if (p.Id != id || !Is(id)) return; double kg = DEFS[id].Vessel.Charge.Kg; string n = DEFS[id].Name;
        if (p.Vessel is { } v)
        {
            var ps = VesselEditing.Parts(v, p.X, p.Y, p.Z); V3 l = new(); foreach (var (x, y, z) in ps) l += v.Point(x + .5, y + .5, z + .5); l = l / ps.Count; V3 at = v.ToWorld(l);
            VesselSplit.Break(v, ps); Explosions.Set(kg, after, at, Vessels.All.Contains(v) ? v : null, l, n);
        }
        else Explosions.Set(kg, after, TakeOut(p, id), what: n);
    }
    public override string Describe(BlockEntity e)
    {
        var d = DEFS[e.BlockId].Vessel.Charge; return $"{DEFS[e.BlockId].Name.ToUpperInvariant()}: {d.Kg:N0} KG OF TNT" + (e.Num("fuse") > 0 ? $"  FUSE BURNING: {e.Num("fuse"):0.0} S" : $"  RIGHT CLICK: LIGHT ITS {d.Fuse:0} S FUSE") + (e.Num("linked") > .5 ? "  LINKED TO THE DETONATOR" : "") + $"  (A HIT OVER {d.Impact:0} M/S SETS IT OFF)";
    }
}

/// <summary>The detonator (item behaviour "detonator"): right click a charge links it; right click anything else fires every charge linked within its range.</summary>
public static class Detonator
{
    public const double Range = 5000;
    public static bool Held => PlayerInventory.Held is { IsEmpty: false } s && s.Def?.Behavior == "detonator";
    /// <summary>Fires the linked charges; returns how many.</summary>
    public static int Fire(V3 from)
    {
        var l = new List<BlockEntity>(); foreach (var e in BlockStates.entities.Values) if (ChargeBehavior.Is(e.BlockId) && e.Num("linked") > .5 && (e.Pos.Center - from).Len < Range) l.Add(e);
        foreach (var e in l) ChargeBehavior.Fire(e); UI.Note(l.Count > 0 ? $"Fired {l.Count} charge{(l.Count == 1 ? "" : "s")}" : "No charge is linked to it (right click one with it in hand)", 2.5); return l.Count;
    }
}
