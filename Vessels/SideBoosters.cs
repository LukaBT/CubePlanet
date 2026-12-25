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
        var set = Of(v); long pod = set.Pod; int n = which.Count; bool fall = v.BoostersFall; var from = v.LiftedFrom; var parts = VesselSplit.Fire(v, which.SelectMany(b => b.Holds).ToList(), pod);
        var (x, y, z) = Vessel.Unkey(pod); var stay = parts.FirstOrDefault(p => p.Get(x, y, z) != 0) ?? parts[0]; rest = stay;
        int no = 0; var gone = parts.Where(p => p != stay).ToList(); foreach (var p in gone) { p.Throttle = 0; p.Name = stay.Name + " booster" + (gone.Count > 1 ? $" {++no}" : ""); }
        stay.BoostersFall = fall; stay.LiftedFrom = from; int home = BoosterReturn.Send(gone, stay);
        return $"{n} side booster{(n == 1 ? "" : "s")} let go{(home == 0 ? "" : BoosterReturn.Landing == home ? $", {(home == n ? "" : home + " ")}landing down range" : home == n ? ", flying home" : $", {home} flying home")}";
    }
    /// <summary>For the autopilots: lets the burnt out boosters go (with them those within a second of it, so that a pair goes as a pair); null: none is.</summary>
    internal static string DropSpent(Vessel v, out Vessel rest)
    {
        rest = v; if (Of(v) is not { } set) return null; var due = set.Boosters.Where(b => b.Spent(v) || BoosterReturn.Due(v, set, b)).ToList(); if (due.Count == 0) return null;
        if (due.Any(b => !b.Spent(v))) return Drop(v, set.Boosters.Where(b => due.Contains(b) || BoosterReturn.Wanted(v, set, b) && b.Keep > 0 && b.Engines.Any(e => v.Engines.Contains(e.Key)) && b.Facts.Kg - b.Keep < b.Facts.Flow * 3).ToList(), out rest); // (with what they need to fly home)
        return Drop(v, set.Boosters.Where(b => b.Spent(v) || b.Engines.Any(e => v.Engines.Contains(e.Key)) && Seconds(v, b.Engines) < 1).ToList(), out rest);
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
        var left = new List<(double kg, double flow, double push, double dry)>();
        foreach (var b in set.Boosters) { var es = On(b.Engines); double kg = es.Count > 0 ? Math.Max(0, Burnable(v, es) - BoosterReturn.Keeps(v, set, b)) : 0; left.Add((kg, es.Sum(e => e.D.MassFlow), es.Sum(e => e.D.ThrustVac), Kg(v, set, b.No) - kg)); }
        var core = On(set.Core); bool later = core.Count == 0; if (later) core = set.Core; double ck = core.Count > 0 ? Burnable(v, core) : 0, cf = core.Sum(e => e.D.MassFlow), cp = core.Sum(e => e.D.ThrustVac); var res = new Climb(); double m = mass;
        while (true)
        {
            for (int i = left.Count - 1; i >= 0; i--) if (left[i].kg <= 1e-6 || left[i].flow <= 0) { m -= left[i].dry; left.RemoveAt(i); }
            bool with = left.Count > 0, mid = ck > 1e-6 && cf > 0 && !(later && with); if (!with && !mid || m <= 0) return res;
            double fl = left.Sum(b => b.flow) + (mid ? cf : 0), push = left.Sum(b => b.push) + (mid ? cp : 0), t = Math.Min(with ? left.Min(b => b.kg / b.flow) : 1e18, mid ? ck / cf : 1e18), dv = push / fl * Math.Log(m / Math.Max(m - fl * t, 1e-3 * m));
            if (with) { res.With += dv; res.WithTime += t; } else { res.After += dv; res.AfterTime += t; }
            m -= fl * t; if (mid) ck -= cf * t; for (int i = 0; i < left.Count; i++) left[i] = (Math.Max(0, left[i].kg - left[i].flow * t), left[i].flow, left[i].push, left[i].dry);
        }
    }
}
