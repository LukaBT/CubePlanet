namespace CubePlanet;

/// <summary>The gases machines make, use and store. Ids: 1 hydrogen, 2 oxygen, 3 air (what a compressor takes in on Earth), 4 carbon dioxide
/// (the air of Mars- and Venus-like planets).</summary>
public static class Gas
{
    public const int Hydrogen = 1, Oxygen = 2, Air = 3, CarbonDioxide = 4;
    public static readonly string[] Names = { "", "hydrogen", "oxygen", "air", "carbon dioxide" };
    /// <summary>kg per mol.</summary>
    public static readonly double[] MolarMass = { 0, .002016, .032, .02897, .04401 };
    /// <summary>Share of oxygen in it (by mol).</summary>
    public static readonly double[] O2Fraction = { 0, 0, 1, .2095, 0 };
    public static string Name(int g) => g > 0 && g < Names.Length ? Names[g] : "nothing";
    public const double R = 8.314;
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
/// Somewhere gas is kept: a gas tank block (1 m^3) or a big gas tank (a sealed room, <see cref="GasRoom"/>). One gas at a time, ideal gas at a
/// fixed temperature (pV = nRT). MaxBar is the highest absolute pressure it takes.
/// </summary>
public abstract class GasStore
{
    public abstract long Key { get; }
    public abstract int Gas { get; set; }
    public abstract double Mol { get; set; }
    public abstract double Volume { get; }
    public abstract double MaxBar { get; }
    /// <summary>Which gas it is set to take (0 = any).</summary>
    public abstract int Filter { get; }
    public virtual double T => 293;
    public double Bar => Volume > 0 ? Mol * CubePlanet.Gas.R * T / Volume / 1e5 : 0;
    public double MolAt(double bar) => bar * 1e5 * Volume / (CubePlanet.Gas.R * T);
    /// <summary>Counts as empty, so another gas may go in (what little is left is let out first: a purge).</summary>
    public virtual bool Empty => Mol <= 1e-9;
    /// <summary>May this gas go in (right gas or empty, the filter allows it, not full)?</summary>
    public bool Accepts(int gas, double upTo = double.MaxValue) => (Filter == 0 || Filter == gas) && (Gas == gas || Gas == 0 || Empty) && Mol < MolAt(Math.Min(MaxBar, upTo)) - 1e-6;
    /// <summary>Mol of this gas that still fit, up to a pressure (and its own limit).</summary>
    public double Room(int gas, double upTo = double.MaxValue) => Accepts(gas, upTo) ? MolAt(Math.Min(MaxBar, upTo)) - (Gas == gas ? Mol : 0) : 0;
    public double Put(int gas, double mol, double upTo = double.MaxValue)
    {
        double m = Math.Min(mol, Room(gas, upTo)); if (m <= 0) return 0;
        if (Gas != gas) { Gas = gas; Mol = 0; } // empty enough: what was left goes out (purge)
        Mol += m; return m;
    }
    public double Take(double mol)
    {
        double m = Math.Min(mol, Mol); if (m <= 0) return 0;
        Mol -= m; if (Mol <= 1e-9) { Mol = 0; if (Filter == 0) Gas = 0; }
        return m;
    }
    public double Kg => Gas > 0 ? Mol * CubePlanet.Gas.MolarMass[Gas] : 0;
}

/// <summary>A gas tank block (its block entity: numbers "gas", "mol", "filter").</summary>
public sealed class TankStore : GasStore
{
    public readonly BlockEntity E;
    public TankStore(BlockEntity e) => E = e;
    public override long Key => E.Pos.Key;
    public override int Gas { get => (int)E.Num("gas"); set => E.SetNum("gas", value); }
    public override double Mol { get => E.Num("mol"); set => E.SetNum("mol", value); }
    public override double Volume => GasTankBehavior.SpecOf(E.BlockId).Volume;
    public override double MaxBar => GasTankBehavior.SpecOf(E.BlockId).MaxBar;
    public override int Filter => (int)E.Num("filter");
}

/// <summary>
/// Gas pipes (group tag "gas_pipe", no block entity) join machines to gas stores: gas tanks, and big gas tanks through their gas tank valves.
/// Machines push what they make into the stores reachable through the pipes (or one touching them) and pull what they use out of them.
/// Gas goes where the pressure is lowest first, the way real gas flows.
/// </summary>
public static class GasNet
{
    /// <summary>Machines deliver their gas at up to this pressure (bar): PEM electrolyzers and air separation plants really give ~30 bar.
    /// Anything higher needs a compressor.</summary>
    public const double MachineBar = 30;
    public static bool IsPipe(int id) => id > 0 && (DEFS[id]?.HasTag("gas_pipe") ?? false) && (BEH[id] == null || BEH[id] is ConnectingBehavior);
    static readonly (int x, int y, int z)[] N6 = { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
    /// <summary>The store at a cell: a gas tank block, or the big gas tank whose valve this is.</summary>
    public static GasStore StoreAt(BlockPos p)
    {
        if (!BlockStates.entities.TryGetValue(p.Key, out var t)) return null;
        if (BEH[t.BlockId] is GasTankBehavior) return new TankStore(t);
        if (BEH[t.BlockId] is GasRoomValveBehavior) return GasRooms.Of(p);
        return null;
    }
    public static bool IsStore(BlockPos p) => StoreAt(p) != null;
    /// <summary>Gas stores reachable from 'start' (the cell next to a machine: a store, or a pipe) for this gas, each with the pipes on its path.</summary>
    public static List<(GasStore store, List<BlockPos> path)> Reach(BlockPos start, BlockPos machine, int gas)
    {
        if (!start.Loaded) return new();
        var s0 = StoreAt(start); if (s0 != null) return new() { (s0, new List<BlockPos>()) };
        if (!IsPipe(start.Id) || !PipeContents.CanCarry(start, 10000 + gas)) return new();
        return NetOf(start, gas).From(start);
    }
    /// <summary>A connected gas pipe network (for one gas): its pipes as a tree (each pipe's parent toward where the search began) and the
    /// stores at its ends. Every machine on it shares one search, done again when a block, a pipe's content or a big gas tank changes and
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
        var stores = new HashSet<long>(); var q = new Queue<BlockPos>(); q.Enqueue(start); net.Tree[start.Key] = (start, start.Key);
        while (q.Count > 0 && net.Tree.Count < 4096)
        {
            var p = q.Dequeue();
            foreach (var (dx, dy, dz) in N6)
            {
                if (!p.TryOffset(dx, dy, dz, out var n) || !n.Loaded || net.Tree.ContainsKey(n.Key)) continue;
                var st = StoreAt(n);
                if (st != null) { if (stores.Add(st.Key)) net.Stores.Add((st, p.Key)); continue; }
                if (!IsPipe(n.Id) || !PipeContents.CanCarry(n, 10000 + gas)) continue;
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
    /// <summary>Puts up to mol of a gas into the reachable stores (lowest pressure first, up to upTo bar); returns what went in.</summary>
    public static double Push(BlockPos start, BlockPos machine, int gas, double mol, double upTo = MachineBar)
    {
        double put = 0;
        foreach (var (t, path) in Reach(start, machine, gas).Where(r => r.store.Accepts(gas, upTo)).OrderBy(r => r.store.Bar))
        {
            if (mol - put <= 1e-12) break;
            double m = t.Put(gas, mol - put, upTo); if (m <= 0) continue;
            put += m; Claim(path, gas);
        }
        return put;
    }
    /// <summary>Takes up to mol of a gas out of the reachable stores (highest pressure first); returns what came out.</summary>
    public static double Pull(BlockPos start, BlockPos machine, int gas, double mol)
    {
        double got = 0;
        foreach (var (t, path) in Reach(start, machine, gas).Where(r => r.store.Gas == gas).OrderByDescending(r => r.store.Bar))
        {
            if (mol - got <= 1e-12) break;
            double m = t.Take(mol - got); if (m <= 0) continue;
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
        string what = s.Mol <= 1e-9 ? "EMPTY" : $"{Gas.Name(g).ToUpperInvariant()} {s.Kg:0.000} KG ({s.Mol:0} MOL)";
        string extra = g == Gas.Hydrogen && s.Mol > 0 ? $"  FUEL CELL ENERGY ~{s.Mol * Gas.MolarMass[1] * Hydrogen.Lhv * FuelCellBehavior.Efficiency / Tank.JoulesPerE:0} E" : "";
        return $"{what}  {s.Bar:0.0} / {s.MaxBar:0} BAR  {s.Volume:0.##} M3  TAKES {(f == 0 ? "ANY GAS" : Gas.Name(f).ToUpperInvariant())}{extra}";
    }
}
