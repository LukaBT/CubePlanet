namespace CubePlanet;

/// <summary>
/// Rockets hung at a rocket's sides: parts held by nothing but decouplers that face sideways, with engines that blow past the rest of it.
/// They burn together with the stage they hang on and go first, when their tanks are dry; it burns on. Everything here is null or empty for a
/// vessel without any: stages stacked on each other are as they were.
/// </summary>
public static class SideBoosters
{
    public sealed class Booster
    {
        public readonly List<VesselPhysics.EngineCell> Engines = new(); public readonly List<VesselPhysics.DecouplerCell> Holds = new();
        /// <summary>Its number among the parts (<see cref="Set.Part"/>).</summary>
        public int No;
        /// <summary>What its way home is worked out from; the propellant that takes (kg; 0: not known yet); looked at again once it has no more than this (kg).</summary>
        /// <summary>What it may give away yet (kg; looked at anew every quarter of a second), and what it gives now (kg/s).</summary>
        internal double Spare, SpareAt, Gives;
        internal BoosterReturn.Facts Facts; internal double Keep, Guess = -1, LookAt = double.MaxValue;
        /// <summary>Lit and burnt out: nothing left to wait for.</summary>
        public bool Spent(Vessel v) { bool any = false; foreach (var e in Engines) if (v.Engines.Contains(e.Key)) { if (!e.Out) return false; any = true; } return any; }
    }
    public sealed class Set
    {
        public readonly List<Booster> Boosters = new();
        /// <summary>The engines of the stage they hang on (none: that stage's blow against something under them); a cell of the part the vessel is flown from: what stays when they go.</summary>
        public List<VesselPhysics.EngineCell> Core = new(); public long Pod;
        /// <summary>Which part each cell is in, once every decoupler has let go.</summary>
        internal Dictionary<long, int> Part;
        /// <summary>All that burn at liftoff.</summary>
        public IEnumerable<VesselPhysics.EngineCell> First => Boosters.SelectMany(b => b.Engines).Concat(Core);
        public Booster Of(long cell) => Part.TryGetValue(cell, out int p) ? Boosters.FirstOrDefault(b => b.No == p) : null;
    }

    /// <summary>The boosters at its sides; null: none.</summary>
    public static Set Of(Vessel v) { var inf = VesselPhysics.Get(v); if (!inf.SidesDone) { inf.SidesDone = true; inf.Sides = v.Rock != null ? null : Find(v, inf); } return inf.Sides; }

    static bool Sideways(Vessel v, VesselPhysics.DecouplerCell d) => Math.Abs(d.North.Y) < .5 && !v.InRing(d.X);

    static Set Find(Vessel v, VesselPhysics.Info inf)
    {
        if (!inf.Decouplers.Any(d => Sideways(v, d)) || inf.Main.Count == 0) return null;
        var (parts, part) = VesselSplit.Apart(v, inf.Decouplers); if (parts.Count < 2) return null;
        // which parts hang together, and by which decouplers
        var links = new Dictionary<(int, int), List<VesselPhysics.DecouplerCell>>();
        foreach (var d in inf.Decouplers)
        {
            var (x, y, z) = v.Next(d.X, d.Y, d.Z, Vessel.FaceOf(d.North)); if (!part.TryGetValue(Vessel.CellKey(x, y, z), out int b)) continue; int a = part[Vessel.CellKey(d.X, d.Y, d.Z)]; if (a == b) continue;
            var k = (Math.Min(a, b), Math.Max(a, b)); if (!links.TryGetValue(k, out var l)) links[k] = l = new(); l.Add(d);
        }
        // from the part it is flown from (none: the biggest) outward: what each part hangs on
        int root = 0; if (inf.Pod is { } p && part.TryGetValue(Vessel.CellKey(p.x, p.y, p.z), out int pp)) root = pp; else for (int i = 1; i < parts.Count; i++) if (parts[i].Count > parts[root].Count) root = i;
        var on = new Dictionary<int, int> { [root] = root }; var q = new Queue<int>(); q.Enqueue(root);
        while (q.Count > 0) { int s = q.Dequeue(); foreach (var (a, b) in links.Keys) { int o = a == s ? b : b == s ? a : -1; if (o >= 0 && on.TryAdd(o, s)) q.Enqueue(o); } }
        var found = new List<Booster>();
        foreach (var (s, holder) in on)
        {
            if (s == root) continue; var hold = links[(Math.Min(s, holder), Math.Max(s, holder))]; if (!hold.All(d => Sideways(v, d))) continue;
            var es = inf.Main.Where(e => part.GetValueOrDefault(e.Key, -1) == s).ToList(); if (!es.Any(e => e.Dir.Y > .5 && Clear(v, e))) continue; // (a lander packed in a stage blows on its floor: no booster)
            var b = new Booster { No = s }; b.Engines.AddRange(es); b.Holds.AddRange(hold); found.Add(b);
        }
        if (found.Count == 0) return null;
        // the lowest stage that is none of them, and what stands on it up to the pod: only what hangs on those burns at liftoff
        var side = found.Select(b => b.No).ToHashSet(); double Foot(int i) => parts[i].Min(c => v.InRing(c.x) ? v.Ring.Z0 + c.z : c.y);
        int low = root; double at = Foot(root); foreach (int s in on.Keys) if (!side.Contains(s) && Foot(s) is double y && y < at) { at = y; low = s; }
        var stack = new List<int> { low }; while (stack[^1] != root) stack.Add(on[stack[^1]]);
        found.RemoveAll(b => !stack.Contains(on[b.No])); if (found.Count == 0) return null;
        var res = new Set { Part = part, Pod = Vessel.CellKey(parts[root][0].x, parts[root][0].y, parts[root][0].z) }; res.Boosters.AddRange(found);
        foreach (int s in stack)
        {
            var es = inf.Main.Where(e => part.GetValueOrDefault(e.Key, -1) == s).ToList(); if (es.Count == 0) continue;
            if (s == low || es.Any(e => e.Dir.Y > .5 && Clear(v, e))) res.Core = es; break;
        }
        return res;
    }
    /// <summary>Does this engine blow past the rest of the vessel (nothing of it under its bell)?</summary>
    static bool Clear(Vessel v, VesselPhysics.EngineCell e)
    {
        int dx = -(int)Math.Round(e.Dir.X), dy = -(int)Math.Round(e.Dir.Y), dz = -(int)Math.Round(e.Dir.Z); if (dx == 0 && dy == 0 && dz == 0) return true;
        for (int k = 1; ; k++) { int x = e.X + dx * k, y = e.Y + dy * k, z = e.Z + dz * k; if (y < v.MinY || y > v.MaxY || x < v.MinX || x > v.MaxX || z < v.MinZ || z > v.MaxZ) return true; if (v.Get(x, y, z) != 0) return false; }
    }

    /// <summary>The engines lit at liftoff, or by the next stage: the lowest stage's, and with boosters at its sides theirs too.</summary>
    public static List<VesselPhysics.EngineCell> First(Vessel v, List<VesselPhysics.EngineCell> main = null)
    {
        var inf = VesselPhysics.Get(v); main ??= inf.Main; if (main.Count == 0) return new();
        if (Of(v) is { } set) { var f = set.First.Where(main.Contains).ToList(); if (f.Count > 0) return f; }
        int seg = main.OrderBy(e => inf.SegMinY[e.Seg]).First().Seg; return main.Where(e => e.Seg == seg).ToList();
    }
    /// <summary>The boosters to let go now: those burnt out when others still burn, else all.</summary>
    internal static List<Booster> Next(Vessel v, Set set) { var dry = set.Boosters.Where(b => b.Spent(v)).ToList(); return dry.Count > 0 ? dry : set.Boosters; }

    /// <summary>Lets these go, their engines shut. Returns what happened; rest: the vessel that flies on.</summary>
    internal static string Drop(Vessel v, List<Booster> which, out Vessel rest)
    {
        var set = Of(v); long pod = set.Pod; int n = which.Count; bool fall = v.BoostersFall, feed = v.BoostersFeed; var from = v.LiftedFrom; var parts = VesselSplit.Fire(v, which.SelectMany(b => b.Holds).ToList(), pod);
        var (x, y, z) = Vessel.Unkey(pod); var stay = parts.FirstOrDefault(p => p.Get(x, y, z) != 0) ?? parts[0]; rest = stay;
        int no = 0; var gone = parts.Where(p => p != stay).ToList(); foreach (var p in gone) { p.Throttle = 0; p.Name = stay.Name + " booster" + (gone.Count > 1 ? $" {++no}" : ""); }
        stay.BoostersFall = fall; stay.BoostersFeed = feed; stay.LiftedFrom = from; int home = BoosterReturn.Send(gone, stay);
        return $"{n} side booster{(n == 1 ? "" : "s")} let go{(home == 0 ? "" : BoosterReturn.Landing == home ? $", {(home == n ? "" : home + " ")}landing down range" : home == n ? ", flying home" : $", {home} flying home")}";
    }
    /// <summary>For the autopilots: lets the burnt out boosters go (with them those within a second of it, so that a pair goes as a pair); null: none is.</summary>
    internal static string DropSpent(Vessel v, out Vessel rest)
    {
        rest = v; if (Of(v) is not { } set) return null; var due = set.Boosters.Where(b => b.Spent(v) || BoosterReturn.Due(v, set, b)).ToList(); if (due.Count == 0) return null;
        if (due.Any(b => !b.Spent(v))) return Drop(v, set.Boosters.Where(b => due.Contains(b) || BoosterReturn.Wanted(v, set, b) && b.Keep > 0 && b.Engines.Any(e => v.Engines.Contains(e.Key)) && b.Facts.Kg - b.Keep < b.Facts.Flow * 3).ToList(), out rest); // (with what they need to fly home)
        return Drop(v, set.Boosters.Where(b => b.Spent(v) || b.Engines.Any(e => v.Engines.Contains(e.Key)) && Seconds(v, b.Engines) < 1).ToList(), out rest);
    }

    // ---------- feeding the stage they hang on ----------
    /// <summary>How much this booster's lines carry over to the stage between them (kg/s; 0: no line, or its tanks don't hold both of what that stage's engines burn).</summary>
    public static double Line(Vessel v, Set set, Booster b)
    {
        double rate = b.Holds.Sum(d => d.Feed); if (rate <= 0 || set.Core.Count == 0) return 0; var tanks = Reach(v, b.Engines, null).ToList(); foreach (var e in set.Core) if (!tanks.Any(t => t.prop == e.D.Fuel) || e.D.Mix > 0 && !tanks.Any(t => t.prop == e.D.Oxidizer)) return 0; return rate;
    }
    /// <summary>The tanks (and tank rooms behind their ports) these engines draw from: what each holds, has and could have (kg), and how more goes in or out. but: not those of the boosters.</summary>
    static IEnumerable<(string prop, double kg, double cap, Action<double> add)> Reach(Vessel v, List<VesselPhysics.EngineCell> es, Set but)
    {
        var inf = VesselPhysics.Get(v); var groups = es.SelectMany(e => e.Fuel).ToHashSet(); foreach (var t in inf.Tanks) if (groups.Contains(t.Fuel) && but?.Of(Vessel.CellKey(t.X, t.Y, t.Z)) == null && v.Entity(t.X, t.Y, t.Z) is { } e && DEFS[v.Get(t.X, t.Y, t.Z)].Vessel?.Tank is { } d) yield return (t.Prop, e.Num("fill"), d.Capacity, kg => { e.SetNum("fill", Math.Max(0, e.Num("fill") + kg)); v.AdjustMass(t.X, t.Y, t.Z, kg); });
        if (inf.FuelPorts.Count == 0) yield break; var seen = new HashSet<GasRoom>(); foreach (var (x, y, z, g) in inf.FuelPorts)
            if (groups.Contains(g) && but?.Of(Vessel.CellKey(x, y, z)) == null && TankPortBehavior.Tank(v.At(x, y, z)) is { Holds: > 0, Leaking: false } r && seen.Add(r)) { double per = GasRoom.Unit * LiquidDensity[r.Holds]; string prop = TankPortBehavior.Prop(BlockStates.EntityOrNew(v.At(x, y, z), v.Get(x, y, z))); yield return (prop, r.Water * per, r.Free * Propellants.Density(prop), kg => r.Water = Math.Max(0, r.Water + kg / per)); } // (its mass: TankPortBehavior.Lumps, next step)
    }
    /// <summary>Each step while something burns: what the stage in the middle has burnt comes over from the boosters, as fast as their lines carry it, from each as much as its share of what they can spare. So that stage is still full when they go. What they need to fly home they keep.</summary>
    internal static void Feed(Vessel v, VesselPhysics.Info inf, double h)
    {
        if (Of(v) is not { } set || !set.Core.Any(e => e.Fire > 0)) return; double all = 0, rate = 0; foreach (var b in set.Boosters)
        {
            if ((b.SpareAt -= h) <= 0) { b.SpareAt = .25; b.Spare = Line(v, set, b) > 0 && b.Engines.Any(e => !e.Out) ? Math.Max(0, Burnable(v, b.Engines) - BoosterReturn.Keeps(v, set, b)) : 0; } b.Gives = 0; all += b.Spare; if (b.Spare > 0) rate += b.Holds.Sum(d => d.Feed);
        }
        if (all <= 0) return; var core = Reach(v, set.Core, set).Where(t => set.Core.Any(e => t.prop == e.D.Fuel || e.D.Mix > 0 && t.prop == e.D.Oxidizer)).ToList(); double want = core.Sum(t => Math.Max(0, t.cap - t.kg)); if (want < 1e-6) return;
        // (as the engines burn them, or a stage short of one of the two would be filled with that alone and the boosters be left with the other)
        double part = Math.Min(1, Math.Min(all, rate * h) / want); foreach (var kind in core.GroupBy(t => t.prop))
        {
            double need = kind.Sum(t => Math.Max(0, t.cap - t.kg)) * part, came = 0; if (need <= 0) continue;
            foreach (var b in set.Boosters)
            {
                if (b.Spare <= 0) continue; var from = Reach(v, b.Engines, null).Where(t => t.prop == kind.Key && t.kg > 0).ToList(); double has = from.Sum(t => t.kg), give = Math.Min(has, need * b.Spare / all); if (give <= 0) continue; foreach (var t in from) t.add(-give * t.kg / has); came += give; b.Gives += give / h;
            }
            double room = kind.Sum(t => Math.Max(0, t.cap - t.kg)); if (came > 0) foreach (var t in kind) if (t.cap > t.kg) t.add(came * (t.cap - t.kg) / room);
        }
        foreach (var b in set.Boosters) b.Spare = Math.Max(0, b.Spare - (b.Gives + b.Engines.Sum(e => e.D.MassFlow * e.Fire)) * h);
    }

    // ---------- what they burn ----------
    /// <summary>The propellant these engines can burn from the tanks their fuel lines reach (kg): both kinds run out together only in the engines' own ratio.</summary>
    internal static double Burnable(Vessel v, List<VesselPhysics.EngineCell> es)
    {
        double all = 0; var inf = VesselPhysics.Get(v);
        foreach (var kind in es.GroupBy(e => (e.D.Fuel, Ox: e.D.Mix > 0 ? e.D.Oxidizer : null)))
        {
            var groups = kind.SelectMany(e => e.Fuel).ToHashSet(); double ff = kind.Sum(e => e.D.FuelFlow), of = kind.Sum(e => e.D.OxidizerFlow), fl = ff + of; if (fl <= 0) continue;
            double Has(string prop)
            {
                double kg = 0; foreach (var t in inf.Tanks) if (t.Prop == prop && groups.Contains(t.Fuel)) kg += v.Entity(t.X, t.Y, t.Z)?.Num("fill") ?? 0;
                foreach (var (x, y, z, g) in inf.FuelPorts) if (groups.Contains(g) && TankPortBehavior.Tank(v.At(x, y, z)) is { Holds: > 0 } room && room.Holds == TankPortBehavior.LiquidOf(prop)) kg += TankPortBehavior.Kg(room);
                return kg;
            }
            all += of > 0 ? Math.Min(Has(kind.Key.Fuel) * fl / ff, Has(kind.Key.Ox) * fl / of) : Has(kind.Key.Fuel);
        }
        return all;
    }
    static double Seconds(Vessel v, List<VesselPhysics.EngineCell> es) { double fl = es.Sum(e => e.D.MassFlow); return fl > 0 ? Burnable(v, es) / fl : 0; }
    internal static double Kg(Vessel v, Set set, int no) { double m = 0; foreach (var c in v.Cells()) if (set.Part.GetValueOrDefault(Vessel.CellKey(c.x, c.y, c.z), -1) == no) m += Vessel.CellMass(c.id, v.Entity(c.x, c.y, c.z), c.state); return m; }

    /// <summary>What the burn gives while the boosters are on it, and after they have gone (m/s, s): each let go when it is dry, the stage in the middle burning on.</summary>
    public struct Climb { public double With, After, WithTime, AfterTime; }
    /// <summary>The climb of it as it is now. mass: what is pushed. Lit engines burn (none lit: all of them); a middle stage that is not lit yet lights when the last booster goes.</summary>
    public static Climb Burn(Vessel v, Set set, double mass)
    {
        bool none = !set.First.Any(e => v.Engines.Contains(e.Key)); List<VesselPhysics.EngineCell> On(IEnumerable<VesselPhysics.EngineCell> es) => none ? es.ToList() : es.Where(e => v.Engines.Contains(e.Key)).ToList();
        var left = new List<(double kg, double flow, double push, double dry, double line)>();
        foreach (var b in set.Boosters) { var es = On(b.Engines); double kg = es.Count > 0 ? Math.Max(0, Burnable(v, es) - BoosterReturn.Keeps(v, set, b)) : 0; left.Add((kg, es.Sum(e => e.D.MassFlow), es.Sum(e => e.D.ThrustVac), Kg(v, set, b.No) - kg, v.BoostersFeed && kg > 0 ? Line(v, set, b) : 0)); }
        var core = On(set.Core); bool later = core.Count == 0; if (later) core = set.Core; double ck = core.Count > 0 ? Burnable(v, core) : 0, cf = core.Sum(e => e.D.MassFlow), cp = core.Sum(e => e.D.ThrustVac); var res = new Climb(); double m = mass;
        while (true)
        {
            for (int i = left.Count - 1; i >= 0; i--) if (left[i].kg <= 1e-6 || left[i].flow <= 0) { m -= left[i].dry; left.RemoveAt(i); }
            bool with = left.Count > 0, mid = ck > 1e-6 && cf > 0 && !(later && with); if (!with && !mid || m <= 0) return res;
            double fl = left.Sum(b => b.flow) + (mid ? cf : 0), push = left.Sum(b => b.push) + (mid ? cp : 0), can = left.Sum(b => b.line > 0 ? b.kg : 0), fed = mid && can > 0 ? Math.Min(cf, left.Sum(b => b.line)) : 0; /* (what comes over from the boosters: they are dry the sooner, the stage between them the later) */ double Out(int i) => left[i].flow + (left[i].line > 0 && can > 0 ? fed * left[i].kg / can : 0);
            double t = mid && cf - fed > 1e-9 ? ck / (cf - fed) : 1e18; for (int i = 0; i < left.Count; i++) t = Math.Min(t, left[i].kg / Out(i)); double dv = push / fl * Math.Log(m / Math.Max(m - fl * t, 1e-3 * m));
            if (with) { res.With += dv; res.WithTime += t; } else { res.After += dv; res.AfterTime += t; }
            m -= fl * t; if (mid) ck -= (cf - fed) * t; var o = Enumerable.Range(0, left.Count).Select(Out).ToArray(); for (int i = 0; i < left.Count; i++) left[i] = left[i] with { kg = Math.Max(0, left[i].kg - o[i] * t) };
        }
    }
}
