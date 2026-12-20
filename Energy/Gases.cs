namespace CubePlanet;

/// <summary>
/// What pipes and machines call a gas (its label): 1 hydrogen, 2 oxygen, 3 air, 4 carbon dioxide, 5 nitrogen, 6 argon, 7 mixed gas. A store
/// holds real substances (<see cref="Contents"/>); its label is the substance that makes up 95 % or more of it, else air when it is air
/// (78.08 % nitrogen, 20.95 % oxygen, 0.93 % argon, 0.04 % carbon dioxide), else mixed gas. A pipe carries one label at a time, a mixture
/// as it is.
/// </summary>
public static class Gas
{
    public const int Hydrogen = 1, Oxygen = 2, Air = 3, CarbonDioxide = 4, Nitrogen = 5, Argon = 6, Mixed = 7;
    public static readonly string[] Names = { "", "hydrogen", "oxygen", "air", "carbon dioxide", "nitrogen", "argon", "mixed gas" };
    /// <summary>Earth's dry air by mol (hydrogen, oxygen, nitrogen, argon, carbon dioxide).</summary>
    public static readonly double[] AirComp = { 0, .20946, .78084, .00934, .00036 };
    static double[] Pure(int i) { var c = new double[Substance.Count]; c[i] = 1; return c; }
    static readonly double[][] comps = { null, Pure(Substance.H2), Pure(Substance.O2), AirComp, Pure(Substance.CO2), Pure(Substance.N2), Pure(Substance.Ar), null };
    static readonly int[] labelOf = { Hydrogen, Oxygen, Nitrogen, Argon, CarbonDioxide };
    /// <summary>The make-up of a label (fractions by mol); null for mixed gas (it has none of its own).</summary>
    public static double[] CompOf(int g) => g > 0 && g < comps.Length ? comps[g] : null;
    /// <summary>The label of the substance i.</summary>
    public static int Of(int substance) => labelOf[substance];
    /// <summary>kg per mol (mixed gas: about air's; a mixture's own is Substance.MolarMass of its make-up).</summary>
    public static readonly double[] MolarMass = Enumerable.Range(0, 8).Select(g => comps[g] != null ? Substance.MolarMass(comps[g]) : g == Mixed ? .029 : 0).ToArray();
    /// <summary>Share of oxygen in it (by mol).</summary>
    public static readonly double[] O2Fraction = Enumerable.Range(0, 8).Select(g => comps[g]?[Substance.O2] ?? 0).ToArray();
    public static string Name(int g) => g > 0 && g < Names.Length ? Names[g] : "nothing";
    public const double R = 8.314;
    /// <summary>The label of a make-up (fractions by mol, any total).</summary>
    public static int LabelOf(double[] comp)
    {
        double s = comp.Sum(); if (s <= 0) return 0;
        int best = 0; for (int i = 1; i < comp.Length; i++) if (comp[i] > comp[best]) best = i;
        if (comp[best] / s >= .95) return labelOf[best];
        double d = 0; for (int i = 0; i < comp.Length; i++) d += Math.Abs(comp[i] / s - AirComp[i]);
        return d <= .03 ? Air : Mixed;
    }
}

/// <summary>
/// What pipes carry. A single pipe network carries one liquid or gas at a time; a dual pipe has two channels, so two different liquids (or two
/// gases: hydrogen and oxygen) can share one line without mixing. The first thing to flow along a path claims its pipes (a dual pipe: one of its
/// two channels); a pipe that has carried nothing for <see cref="Idle"/> seconds of game time is free again (a line a vacuum pump
/// emptied takes another gas a minute after the pump stops).
/// </summary>
public static class PipeContents
{
    public const double Idle = 60;
    // key -> what its channels carry (a: first channel, b: second, 0 = free; gases are stored as 10000 + gas id) and when it last carried
    static readonly Dictionary<long, (int a, int b, double t)> claims = new();
    public static bool IsDual(int id) => DEFS[id]?.HasTag("dual_pipe") ?? false;
    static (int a, int b, double t) Get(long k)
    {
        if (!claims.TryGetValue(k, out var c)) return default;
        if (Kinetics.Clock - c.t > Idle || Kinetics.Clock < c.t) { claims.Remove(k); Ver++; return default; } // game time: the same in a fast headless run
        return c;
    }
    /// <summary>Can this pipe carry 'what' (a liquid block id, or 10000 + gas id) now?</summary>
    public static bool CanCarry(BlockPos p, int what)
    {
        var c = Get(p.Key); bool dual = IsDual(p.Id);
        if (c.a == what || c.b == what) return true;
        return dual ? c.a == 0 || c.b == 0 : c.a == 0;
    }
    public static void Claim(BlockPos p, int what)
    {
        var c = Get(p.Key); double now = Kinetics.Clock;
        if (c.a == what) claims[p.Key] = (c.a, c.b, now);
        else if (c.b == what) claims[p.Key] = (c.a, c.b, now);
        else if (c.a == 0) { claims[p.Key] = (what, c.b, now); NewClaim(what); }
        else if (IsDual(p.Id) && c.b == 0) { claims[p.Key] = (c.a, what, now); NewClaim(what); }
    }
    /// <summary>Goes up when a pipe stops carrying something (or everything is reset).</summary>
    public static int Ver;
    static int claimsTotal; static readonly Dictionary<int, int> claimsBy = new();
    static void NewClaim(int what) { claimsTotal++; claimsBy[what] = claimsBy.GetValueOrDefault(what) + 1; }
    /// <summary>Changes when what pipes can carry changes for 'what': a pipe starting to carry 'what' itself changes nothing for it.</summary>
    public static long VerFor(int what) => ((long)Ver << 32) + (claimsTotal - claimsBy.GetValueOrDefault(what));
    public static string Describe(BlockPos p)
    {
        var c = Get(p.Key); string N(int w) => w == 0 ? "-" : w >= 10000 ? Gas.Name(w - 10000).ToUpperInvariant() : DEFS[w]?.Name.ToUpperInvariant() ?? "?";
        return IsDual(p.Id) ? $"DUAL PIPE  CHANNEL 1: {N(c.a)}  CHANNEL 2: {N(c.b)}" : $"CARRIES: {(c.a == 0 ? "NOTHING" : N(c.a))}";
    }
    public static void Reset() { claims.Clear(); Ver++; }
}

/// <summary>
/// Somewhere gas is kept: a tank block (1 m^3) or a sealed room (<see cref="GasRoom"/>). It holds <see cref="Contents"/>:
/// real substances as gas and liquid at its temperature (carbon dioxide squeezed past 57 bar at 20 C turns liquid). Machines and pipes
/// deal in one gas label at a time (<see cref="CubePlanet.Gas"/>): a store takes a label it holds, or any once it is empty. MaxBar is the
/// highest absolute pressure it takes.
/// </summary>
public abstract class GasStore
{
    public abstract long Key { get; }
    public abstract double Volume { get; }
    public abstract double MaxBar { get; }
    /// <summary>The lowest absolute pressure it may be pumped down to (a room: what its weakest wall holds against the outside).</summary>
    public virtual double MinBar => 0;
    /// <summary>Which gas it is set to take (0 = any).</summary>
    public abstract int Filter { get; }
    /// <summary>The contents now (for a tank block read from its numbers: change it through Put / Take / Set, or Write it back).</summary>
    public abstract Contents C { get; }
    public abstract void Write(Contents c);
    /// <summary>Its label (0 when empty).</summary>
    public int Gas => C.Label;
    /// <summary>Everything in it, gas and liquid (mol).</summary>
    public double Mol => C.Mol;
    public double T => C.T;
    public double Bar => C.Bar(Volume);
    public double Kg => C.Kg;
    /// <summary>Mol of an ideal gas that fill it (empty) to bar.</summary>
    public double MolAt(double bar) => bar * 1e5 * Volume / (CubePlanet.Gas.R * T);
    /// <summary>Counts as empty, so another gas may go in (what little is left is let out first: a purge).</summary>
    public virtual bool Empty => Mol <= 1e-9;
    static double[] CompFor(int gas, double[] comp) => comp ?? CubePlanet.Gas.CompOf(gas) ?? CubePlanet.Gas.AirComp;
    /// <summary>May this gas go in (right gas or empty, the filter allows it, not full)?</summary>
    public bool Accepts(int gas, double upTo = double.MaxValue, double[] comp = null) => gas > 0 && (Filter == 0 || Filter == gas) && (Gas == gas || Gas == 0 || Empty) && Fits(gas, upTo, comp) > 1e-6;
    double Fits(int gas, double upTo, double[] comp)
    {
        var c = C; double bar = Math.Min(MaxBar, upTo);
        if (Gas != gas) { c = new Contents { T = c.T }; } // empty enough: it is purged first
        return c.MolUntil(Volume, CompFor(gas, comp), bar);
    }
    /// <summary>Mol of this gas that still fit, up to a pressure (and its own limit).</summary>
    public double Room(int gas, double upTo = double.MaxValue, double[] comp = null) => Accepts(gas, upTo, comp) ? Fits(gas, upTo, comp) : 0;
    /// <summary>Puts mol of a gas in (its make-up: the label's own, or comp for a mixture), up to upTo bar; returns what went in.</summary>
    public double Put(int gas, double mol, double upTo = double.MaxValue, double[] comp = null)
    {
        double m = Math.Min(mol, Room(gas, upTo, comp)); if (m <= 0) return 0;
        var c = C; if (c.Label != gas) c.Clear(); // empty enough: what was left goes out (purge)
        c.Add(CompFor(gas, comp), m); c.Equilibrate(Volume); Write(c); return m;
    }
    /// <summary>Takes up to mol out of its gas (the liquid boils to make up for it); the substances taken are added to got when given.</summary>
    public double Take(double mol, double[] got = null)
    {
        if (MinBar > 0) mol = Math.Min(mol, Math.Max(0, Mol - MolAt(MinBar)));
        if (mol <= 0) return 0;
        var c = C; double m = c.Take(Volume, mol, got); if (c.Mol <= 1e-9) c.Clear(); Write(c); return m;
    }
    /// <summary>Holds just mol of this gas (tests, demos, a room closing around the outside air).</summary>
    public void Set(int gas, double mol, double[] comp = null)
    {
        var c = C; c.Clear(); if (gas > 0 && mol > 0) { c.Add(CompFor(gas, comp), mol); c.Equilibrate(Volume); } Write(c);
    }
    /// <summary>The safety valve: lets out what is above MaxBar.</summary>
    public void Settle() { var c = C; if (c.Bar(Volume) > MaxBar) { c.VentTo(Volume, MaxBar); Write(c); } }
    /// <summary>"OXYGEN 12.3 KG" and so on (<see cref="Contents.Text"/>).</summary>
    public string What => C.Text();
}

/// <summary>
/// A tank block (its block entity: the contents in numbers "fg0".."fl4", "ft"; "filter"). It also keeps "gas" (its label) and "mol" up to
/// date; a save from before the contents (or a test) that sets only "gas" and "mol" gets that much of that gas.
/// </summary>
public sealed class TankStore : GasStore
{
    public readonly BlockEntity E;
    public TankStore(BlockEntity e) => E = e;
    public override long Key => E.Pos.Key;
    public override double Volume => GasTankBehavior.SpecOf(E.BlockId).Volume;
    public override double MaxBar => GasTankBehavior.SpecOf(E.BlockId).MaxBar;
    public override int Filter => (int)E.Num("filter");
    public override Contents C
    {
        get
        {
            if (E.Num("gas") == E.Num("c_gas") && E.Num("mol") == E.Num("c_mol")) return Contents.LoadFrom(E);
            // only "gas" and "mol" (an old save, or set directly): that much of that gas
            var c = new Contents(); int g = (int)E.Num("gas"); double n = E.Num("mol");
            if (g > 0 && n > 0 && CubePlanet.Gas.CompOf(g) is { } comp) { c.Add(comp, n); c.Equilibrate(Volume); }
            return c;
        }
    }
    public override void Write(Contents c)
    {
        c.SaveTo(E); int g = c.Label; double n = c.Mol;
        E.SetNum("gas", g); E.SetNum("mol", n); E.SetNum("c_gas", g); E.SetNum("c_mol", n);
    }
}

/// <summary>
/// Gas pipes (group tag "gas_pipe", no block entity) join machines to gas stores: tanks, and rooms through their valves.
/// Machines push what they make into the stores reachable through the pipes (or one touching them) and pull what they use out of them.
/// Gas goes where the pressure is lowest first, the way real gas flows.
/// </summary>
public static class GasNet
{
    /// <summary>Machines deliver their gas at up to this pressure (bar): PEM electrolyzers and air separation plants really give ~30 bar.
    /// Anything higher needs a compressor.</summary>
    public const double MachineBar = 30;
    public static bool IsPipe(int id) => id > 0 && (DEFS[id]?.HasTag("gas_pipe") ?? false) && (BEH[id] == null || BEH[id] is ConnectingBehavior);
    /// <summary>Does gas go along this block: a gas pipe, or a docking port or docking hatch (VESSELS.md section 28: docked ships are one grid,
    /// so a gas line run up to one's hatch goes on through the other's; undocked it ends at the port).</summary>
    public static bool Conducts(int id) => IsPipe(id) || id > 0 && DEFS[id]?.Vessel is { DockingPort: true };
    static readonly (int x, int y, int z)[] N6 = { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
    /// <summary>The store at a cell: a gas tank block, or the room whose valve this is.</summary>
    public static GasStore StoreAt(BlockPos p)
    {
        if (!BlockStates.entities.TryGetValue(p.Key, out var t)) return null;
        if (BEH[t.BlockId] is GasTankBehavior) return new TankStore(t);
        if (BEH[t.BlockId] is GasRoomValveBehavior) return GasRooms.Of(p);
        // an Airlock Panel: its chamber while that is a room of its own (not while it is joined to the room behind an open inner hatch)
        if (BEH[t.BlockId] is AirlockBehavior) return GasRooms.All.GetValueOrDefault(p.Key) is { Cells: not null, Leaking: false } r ? r : null;
        return null;
    }
    public static bool IsStore(BlockPos p) => StoreAt(p) != null;
    /// <summary>Gas stores reachable from 'start' (the cell next to a machine: a store, or a pipe) for this gas, each with the pipes on its path.</summary>
    public static List<(GasStore store, List<BlockPos> path)> Reach(BlockPos start, BlockPos machine, int gas)
    {
        if (!start.Loaded) return new();
        var s0 = StoreAt(start); if (s0 != null) return new() { (s0, new List<BlockPos>()) };
        if (!Conducts(start.Id) || !PipeContents.CanCarry(start, 10000 + gas)) return new();
        return NetOf(start, gas).From(start);
    }
    /// <summary>A connected gas pipe network (for one gas): its pipes as a tree (each pipe's parent toward where the search began) and the
    /// stores at its ends. Every machine on it shares one search, done again when a block, a pipe's content or a room changes and
    /// every 1-2 game seconds (claims run out with time); a machine's paths to the stores (the pipes its gas really goes through, which it
    /// claims) come from the tree and are kept per machine until then.</summary>
    sealed class PipeNet
    {
        public readonly Dictionary<long, (BlockPos pos, long parent)> Tree = new();
        public readonly List<(GasStore store, long pipe)> Stores = new();
        readonly Dictionary<long, List<(GasStore store, List<BlockPos> path)>> from = new();
        public int Edit, Rooms, Gas; public long PipeVer; public double T;
        public bool Valid(double now, long key) => Edit == BlockAccess.EditVer && PipeVer == PipeContents.VerFor(10000 + Gas) && Rooms == GasRooms.Ver && now >= T && now - T < 1 + (uint)key.GetHashCode() % 1000 / 1000.0;
        /// <summary>The stores and the pipes from this pipe to each (through the tree: up to where the two branches meet, then down).</summary>
        public List<(GasStore store, List<BlockPos> path)> From(BlockPos start)
        {
            lock (from)
            {
                if (from.TryGetValue(start.Key, out var r)) return r;
                r = new(); var up = new List<long>(); var upAt = new Dictionary<long, int>();
                for (long k = start.Key; ; k = Tree[k].parent) { upAt[k] = up.Count; up.Add(k); if (Tree[k].parent == k) break; }
                foreach (var (store, pipe) in Stores)
                {
                    var path = new List<BlockPos>(); long k = pipe;
                    while (!upAt.ContainsKey(k)) { path.Add(Tree[k].pos); k = Tree[k].parent; }
                    for (int n = upAt[k]; n >= 0; n--) path.Add(Tree[up[n]].pos);
                    r.Add((store, path));
                }
                return from[start.Key] = r;
            }
        }
    }
    static readonly Dictionary<(long pipe, int gas), PipeNet> nets = new();
    /// <summary>Pipe networks actually searched (the benchmark counts them).</summary>
    public static int Searches;
    static PipeNet NetOf(BlockPos start, int gas)
    {
        double now = Kinetics.Clock;
        lock (nets) if (nets.TryGetValue((start.Key, gas), out var known) && known.Valid(now, start.Key)) return known;
        Searches++;
        var net = new PipeNet { Edit = BlockAccess.EditVer, PipeVer = PipeContents.VerFor(10000 + gas), Rooms = GasRooms.Ver, T = now, Gas = gas };
        var stores = new HashSet<long>(); var q = new Queue<BlockPos>(); q.Enqueue(start); net.Tree[start.Key] = (start, start.Key); var touch = new List<(BlockPos n, int face)>();
        while (q.Count > 0 && net.Tree.Count < 4096)
        {
            var p = q.Dequeue();
            p.Touching(touch); // (across a vessel's seam from either side)
            foreach (var (n, _) in touch)
            {
                if (!n.Loaded || net.Tree.ContainsKey(n.Key)) continue;
                var st = StoreAt(n);
                if (st != null) { if (stores.Add(st.Key)) net.Stores.Add((st, p.Key)); continue; }
                if (!Conducts(n.Id) || !PipeContents.CanCarry(n, 10000 + gas)) continue;
                net.Tree[n.Key] = (n, p.Key); q.Enqueue(n);
            }
        }
        lock (nets)
        {
            if (nets.Count > 200000) nets.Clear();
            foreach (var k in net.Tree.Keys) nets[(k, gas)] = net;
        }
        return net;
    }
    /// <summary>Marks the pipes a gas went through as carrying it; a path that was claimed is only refreshed every few seconds (claims last a
    /// minute).</summary>
    static void Claim(List<BlockPos> path, int gas)
    {
        if (path.Count == 0) return; double now = Kinetics.Clock;
        var box = claimedAt.GetOrCreateValue(path); if (now - box.Value < 5 && now >= box.Value) return; box.Value = now;
        foreach (var p in path) PipeContents.Claim(p, 10000 + gas);
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<List<BlockPos>, System.Runtime.CompilerServices.StrongBox<double>> claimedAt = new();
    /// <summary>How many mol of this gas the reachable stores can still take (up to a pressure).</summary>
    public static double Room(BlockPos start, BlockPos machine, int gas, double upTo = MachineBar) => Reach(start, machine, gas).Sum(r => r.store.Room(gas, upTo));
    /// <summary>How many mol of this gas the reachable stores hold.</summary>
    public static double Stored(BlockPos start, BlockPos machine, int gas) => Reach(start, machine, gas).Where(r => r.store.Gas == gas).Sum(r => r.store.Mol);
    /// <summary>Make-up of what came out: mol of each substance (add up what Pull and Take give).</summary>
    public static double[] NewTally() => new double[Substance.Count];
    /// <summary>Puts up to mol of a gas into the reachable stores (lowest pressure first, up to upTo bar); returns what went in.</summary>
    public static double Push(BlockPos start, BlockPos machine, int gas, double mol, double upTo = MachineBar, double[] comp = null, bool onlySetToIt = false)
    {
        double put = 0;
        foreach (var (t, path) in Reach(start, machine, gas).Where(r => (!onlySetToIt || r.store.Filter == gas) && r.store.Accepts(gas, upTo, comp)).OrderBy(r => r.store.Bar))
        {
            if (mol - put <= 1e-12) break;
            double m = t.Put(gas, mol - put, upTo, comp); if (m <= 0) continue;
            put += m; Claim(path, gas);
        }
        return put;
    }
    /// <summary>Takes up to mol of a gas out of the reachable stores (highest pressure first); returns what came out.</summary>
    public static double Pull(BlockPos start, BlockPos machine, int gas, double mol, double[] tally = null, long except = long.MinValue)
    {
        double got = 0;
        foreach (var (t, path) in Reach(start, machine, gas).Where(r => r.store.Gas == gas && r.store.Key != except).OrderByDescending(r => r.store.Bar))
        {
            if (mol - got <= 1e-12) break;
            double m = t.Take(mol - got, tally); if (m <= 0) continue;
            got += m; Claim(path, gas);
        }
        return got;
    }
    /// <summary>Every side of a machine except the ones given (as offsets).</summary>
    public static IEnumerable<BlockPos> Sides(BlockEntity e, params (int x, int y, int z)[] except)
    {
        foreach (var d in N6) if (!except.Contains(d) && e.Pos.TryOffset(d.x, d.y, d.z, out var n)) yield return n;
    }
    /// <summary>The distinct stores reachable from these sides of a machine.</summary>
    public static List<GasStore> StoresAround(BlockEntity e, IEnumerable<BlockPos> sides, int gas)
    {
        var seen = new HashSet<long>(); var res = new List<GasStore>();
        foreach (var side in sides) foreach (var (t, _) in Reach(side, e.Pos, gas)) if (seen.Add(t.Key)) res.Add(t);
        return res;
    }
    /// <summary>Mol of a gas held by the stores reachable from any side of a machine.</summary>
    public static double StoredAround(BlockEntity e, int gas) => StoresAround(e, Sides(e), gas).Where(t => t.Gas == gas).Sum(t => t.Mol);
    /// <summary>Room for a gas in the stores reachable from any side of a machine (up to a pressure).</summary>
    public static double RoomAround(BlockEntity e, int gas, double upTo = MachineBar) => StoresAround(e, Sides(e), gas).Sum(t => t.Room(gas, upTo));
}

/// <summary>
/// Gas tank (key "gas_tank": {"volume": m^3, "max_bar": bar}): the plain one is 1 m^3 up to 30 bar (ideal gas at 20 C: ~1230 mol); the
/// high-pressure bottle takes 200 bar (6.7 times as much, but only a compressor fills it that far). One gas at a time. Right click: which
/// gas it takes (any / hydrogen / oxygen / air / carbon dioxide), so a line with two tanks can keep them apart. Machines fill and empty it
/// through gas pipes or by touching it.
/// </summary>
public sealed class GasTankBehavior : BlockBehavior
{
    public const double R = 8.314, T = 293, Volume = 1, MaxBar = 30;
    public sealed class Spec { public double Volume = 1, MaxBar = 30; }
    static readonly Dictionary<int, Spec> specs = new();
    public static Spec SpecOf(int id)
    {
        lock (specs)
        {
            if (specs.TryGetValue(id, out var s)) return s;
            s = new Spec();
            if (DEFS[id] != null && DefinitionFile.Get(DEFS[id].Json, "properties.definition.gas_tank") is { ValueKind: System.Text.Json.JsonValueKind.Object } j)
            { s.Volume = DefinitionFile.Num(j, "volume", 1); s.MaxBar = DefinitionFile.Num(j, "max_bar", 30); }
            return specs[id] = s;
        }
    }
    /// <summary>The plain 1 m^3 tank's capacity (mol at 30 bar).</summary>
    public static double MaxMol => MaxBar * 1e5 * Volume / (R * T);
    public static double Bar(BlockEntity t) => new TankStore(t).Bar;
    public static bool Accepts(BlockEntity t, int gas) => new TankStore(t).Accepts(gas);
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override bool Usable => true;
    public override bool OnUse(BlockPos p, int id, int state)
    {
        var e = BlockStates.EntityOrNew(p, id); if (e == null) return false;
        int f = ((int)e.Num("filter") + 1) % Gas.Names.Length; e.SetNum("filter", f);
        UI.Note(f == 0 ? $"{DEFS[id].Name}: takes any gas" : $"{DEFS[id].Name}: takes only {Gas.Name(f)}", 1.5); return true;
    }
    public override string Describe(BlockEntity e)
    {
        var s = new TankStore(e); int g = s.Gas, f = s.Filter;
        string what = s.Mol <= 1e-9 ? "EMPTY" : $"{s.What} ({s.Mol:0} MOL)";
        string extra = g == Gas.Hydrogen && s.Mol > 0 ? $"  FUEL CELL ENERGY ~{Units.E(s.Mol * Gas.MolarMass[1] * Hydrogen.Lhv * FuelCellBehavior.Efficiency / WaterMachines.JoulesPerE)}" : "";
        return $"{what}  {s.Bar:0.0} / {s.MaxBar:0} BAR  {s.Volume:0.##} M3  TAKES {(f == 0 ? "ANY GAS" : Gas.Name(f).ToUpperInvariant())}{extra}";
    }
}
