namespace CubePlanet;

/// <summary>What a machine offers / wants in one energy step (amounts in E for this step, not per second).</summary>
public struct EnergyPlan
{
    /// <summary>Made no matter what (a turbine set to "on"); surplus charges batteries, then runs pumps, else it is wasted.</summary>
    public double Fixed;
    /// <summary>Can be made on demand (a turbine set to "auto"): used only when the fixed production does not cover the demand.</summary>
    public double Dispatch;
    /// <summary>Wanted (an oxygen generator, a pump set to "on"); shared out proportionally when there is not enough.</summary>
    public double Demand;
    /// <summary>Takes surplus only (a pump set to "auto": pumped storage charges from spare energy).</summary>
    public double Flexible;
    /// <summary>Can be made on demand and also to fill batteries (a coal generator: it burns only when the energy is used or stored).</summary>
    public double DispatchStore;
    /// <summary>Storage (batteries): how much it can take in / give out this step.</summary>
    public double StoreIn, StoreOut;
}

/// <summary>A block whose behaviour takes part in energy networks.</summary>
public interface IEnergyMachine
{
    void Plan(BlockEntity e, double dt, ref EnergyPlan p);
    /// <summary>made = energy it produced (fixed + dispatched + discharged), got = energy it received (demand + flexible + charged).</summary>
    void Settle(BlockEntity e, double dt, double made, double got);
}

/// <summary>
/// Energy networks: machines (block entities whose behaviour is an <see cref="IEnergyMachine"/>) joined by cable blocks (group tag
/// "energy_cable") or touching each other. Every 0.1 s each network is balanced:
/// <list type="number">
/// <item>fixed production (turbines "on") against demand (machines, pumps "on");</item>
/// <item>surplus: batteries charge, then flexible consumers (pumps "auto": pumped storage) take the rest, anything left is wasted;</item>
/// <item>deficit: dispatchable production (turbines "auto": a dam opens its turbine) covers it, then batteries; if still short, every consumer
/// gets the same share of what it asked for.</item>
/// </list>
/// Then the energy is routed through the network (<see cref="CableFlow"/>): each cable block carries at most its capacity (definition key
/// "cable": {"capacity": E/s at LV, "loss"}) times the voltage level of its part of the grid (<see cref="Voltage"/>); transformers join
/// levels, wires (<see cref="Wires"/>) join pylons. A machine makes / takes only what actually gets through, the rest is not made (fixed
/// production) or not delivered; line and transformer losses come off what the consumers get. Unloaded land takes part too: its grid
/// blocks come from <see cref="GridCache"/>.
/// </summary>
public static class EnergyNet
{
    /// <summary>Most blocks a network takes (cables, machines, anchors): past that it ends. A ring station's grid (a main round the ring,
    /// trunks down its spokes, its halls, the still part's solar deck) is several thousand.</summary>
    public const int MaxBlocks = 16384;
    /// <summary>A network's last step, for the HUD and the multimeter (E/s unless noted).</summary>
    public sealed class Net
    {
        public readonly List<BlockEntity> Machines = new(); public double Supply, Demand, Stored, Capacity, Loss;
        public double Available, FromStore, Made, Wanted, Got, Unused, DemandMet = 1; public int Cables, Wires, Transformers, Levels;
        public int CablesAtLimit, CablesOver, TransformersAtLimit, TransformersFighting, WiresAtLimit, BatteriesAtRate, BatteriesFull, BatteriesEmptying, Generators30, WrongV;
        public readonly SortedSet<string> LimitCables = new(); public double LineMore;
        /// <summary>A step's numbers, worked out on the side, are this network's now.</summary>
        public void Take(Net q)
        {
            (Supply, Demand, Stored, Capacity, Loss, Available, FromStore, Made, Wanted, Got, Unused, LineMore, DemandMet) = (q.Supply, q.Demand, q.Stored, q.Capacity, q.Loss, q.Available, q.FromStore, q.Made, q.Wanted, q.Got, q.Unused, q.LineMore, q.DemandMet);
            (Cables, Wires, Transformers, Levels, CablesAtLimit, CablesOver, TransformersAtLimit, TransformersFighting, WiresAtLimit) = (q.Cables, q.Wires, q.Transformers, q.Levels, q.CablesAtLimit, q.CablesOver, q.TransformersAtLimit, q.TransformersFighting, q.WiresAtLimit);
            (BatteriesAtRate, BatteriesFull, BatteriesEmptying, Generators30, WrongV) = (q.BatteriesAtRate, q.BatteriesFull, q.BatteriesEmptying, q.Generators30, q.WrongV); LimitCables.Clear(); LimitCables.UnionWith(q.LimitCables);
        }
        /// <summary>Clears this step's numbers (the network itself is kept between steps).</summary>
        public void Reset()
        {
            Supply = Demand = Stored = Capacity = Loss = Available = FromStore = Made = Wanted = Got = Unused = LineMore = 0; DemandMet = 1;
            Cables = Wires = Transformers = Levels = CablesAtLimit = CablesOver = TransformersAtLimit = TransformersFighting = WiresAtLimit = 0;
            BatteriesAtRate = BatteriesFull = BatteriesEmptying = Generators30 = WrongV = 0; LimitCables.Clear();
        }
    }
    // ---- the networks are kept between steps and rebuilt only after something that can change them: a grid block placed or broken, a
    // transformer / anchor changing state, a machine appearing or going, a wire added or removed (building them was 60 % of the step)
    static int topoVer, builtVer = -1, builtEntities = -1, builtWires = -1;
    static readonly List<Step> built = new(); public static readonly long[] PP = new long[4]; public static bool SerialSolve;
    /// <summary>Something changed that can change the networks: they are rebuilt on the next step.</summary>
    public static void Changed() => Interlocked.Increment(ref topoVer);
    /// <summary>The networks of the last step (for the HUD): by machine.</summary>
    public static readonly Dictionary<long, Net> NetOf = new();
    /// <summary>... and by every block in them (cables, transformers, anchors too): the multimeter.</summary>
    public static readonly Dictionary<long, Net> NodeNet = new();
    public static int LastNetworks; /** <summary>Quarters of a second, for when a machine last had its energy.</summary> */ internal static int Clock => (int)(Environment.TickCount64 >> 8);
    /// <summary>Energy through each cable block in the last step: flow and capacity (E/s), its voltage level, its loss and cooling (E/s), and
    /// whether the level is above its rating (then it carries nothing), for the HUD.</summary>
    public readonly record struct Load(double Flow, double Cap, double Level, double Loss, double Upkeep = 0, bool Over = false);
    public static readonly Dictionary<long, Load> CableLoad = new();
    /// <summary>Machines on a part of the grid above LV (they do nothing), with that level (HUD).</summary>
    public static readonly Dictionary<long, double> WrongVoltage = new();
    /// <summary>A cable: capacity in E/s at LV, loss at full current per block, the highest voltage its insulation takes, cooling E/s per block.</summary>
    public readonly record struct CableInfo(double Cap, double Loss, double MaxV, double Upkeep);
    static readonly Dictionary<int, CableInfo> cableOf = new();
    /// <summary>Definition key "cable": {"kw" (or "capacity" in E/s), "loss", "max_voltage": "LV" / "MV" / "HV", "upkeep_kw"}. Copper of 12 kg a metre carries 2.7 kA at 400 V, 1.9 MW, and loses 0.017 % a
    /// metre at that; aluminium of 4 kg 1.2 MW; keeping a superconductor cold takes 20 W a metre.</summary>
    public static CableInfo CableSpec(int id)
    {
        lock (cableOf)
        {
            if (cableOf.TryGetValue(id, out var c)) return c;
            c = DEFS[id] != null && DefinitionFile.Get(DEFS[id].Json, "properties.definition.cable") is { ValueKind: System.Text.Json.JsonValueKind.Object } j
                ? new CableInfo(DefinitionFile.Num(j, "kw") is > 0 and var kw ? EnergyRules.Kw(kw) : DefinitionFile.Num(j, "capacity", 64), DefinitionFile.Num(j, "loss"), Voltage.Of(DefinitionFile.Str(j, "max_voltage", "LV")), EnergyRules.Kw(DefinitionFile.Num(j, "upkeep_kw")))
                : new CableInfo(64, .00017, 1, 0);
            return cableOf[id] = c;
        }
    }
    public static double Capacity(int id) => CableSpec(id).Cap;
    public static string DescribeCable(BlockPos p)
    {
        var c = CableSpec(p.Id); string rated = $"RATED UP TO {Voltage.Name(c.MaxV)}" + (c.Upkeep > 0 ? $", COOLING {Units.P(c.Upkeep)}" : "");
        if (!CableLoad.TryGetValue(p.Key, out var l))
            return $"CARRIES UP TO {Units.P(c.Cap)} AT LV" + (c.MaxV >= 8 ? $", {Units.P(c.Cap * 8)} AT MV" : "") + (c.MaxV >= 64 ? $", {Units.P(c.Cap * 64)} AT HV" : "") + $"  {rated}  NOTHING FLOWING";
        if (l.Over) return $"{Voltage.Name(l.Level)} LINE BUT THIS CABLE IS {rated}: ITS INSULATION FAILS, IT CARRIES NOTHING";
        return $"{Voltage.Name(l.Level)}  {Units.P(l.Flow)} / {Units.P(l.Cap)}  LOSS {Units.P(l.Loss + l.Upkeep)}" + (l.Upkeep > 0 ? " (COOLING)" : "")
             + (l.Flow >= l.Cap * .995 ? "  AT ITS LIMIT (A BETTER CABLE, A SECOND LINE OR A HIGHER VOLTAGE)" : "");
    }

    static readonly (int x, int y, int z)[] N6 = { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
    public static bool IsCable(int id) => DEFS[id]?.HasTag("energy_cable") ?? false;
    public static IEnergyMachine MachineOf(BlockEntity e) => BEH[e.BlockId] as IEnergyMachine;
    static bool IsMachine(BlockPos p) => BlockStates.entities.TryGetValue(p.Key, out var e) && MachineOf(e) != null;
    static bool IsTransformer(int id) => BEH[id] is TransformerBehavior;
    /// <summary>A transformer's back (low side) and front (high side) neighbours.</summary>
    static (BlockPos back, BlockPos front, bool ok) Sides(BlockPos t)
    {
        var e = BlockStates.entities.TryGetValue(t.Key, out var te) ? te : null;
        var (fx, fy, fz) = e != null ? WaterMachines.Dir(e) : (0, 0, -1);
        bool a = t.TryOffset(-fx, -fy, -fz, out var back), b = t.TryOffset(fx, fy, fz, out var front);
        return (back, front, a && b);
    }

    enum Kind : byte { Machine, Cable, Transformer, Anchor, Wire }
    /// <summary>One network being built: the flow graph plus what each node is.</summary>
    sealed class Build
    {
        public readonly CableFlow.Graph G = new();
        public readonly List<Kind> K = new(); public readonly List<double> CapLv = new(), LossF = new(), Len = new();
        public readonly List<BlockPos> Pos = new(); public readonly List<Wires.Link> Wire = new(); public readonly List<int> Id = new();
        public readonly Dictionary<int, (double maxV, double upkeep)> Rating = new(); // cables / wires: highest voltage, cooling per block
        public int Add(long key, Kind k, BlockPos p, int id, double cap = 0, double loss = 0, double len = 1, Wires.Link w = null)
        {
            K.Add(k); Id.Add(id); CapLv.Add(cap); LossF.Add(loss); Len.Add(len); Pos.Add(p); Wire.Add(w); return G.Add(key, CableFlow.Inf);
        }
    }

    public static void Tick(double dt) { Begin(dt); Finish(); }

    // ---- the step in the window: spread over the frames till the next one is due. What the machines plan, a few at a time; the routing, which touches nothing of the world, on another core meanwhile; then what
    // each made and got, a few at a time. All in one frame it was a frame of 25 ms among frames of 5, ten times a second, beside a factory with 600 MW and a thousand machines.
    static int stage, at, all; static double stepDt, settleAt; static Side solving; static bool sliced;
    /// <summary>A step begins (the last one ends first): <see cref="Advance"/> takes it on.</summary>
    public static void Start(double dt) { Finish(); Begin(dt); sliced = true; }
    static void Begin(double dt)
    {
        Finish(); WrongVoltage.Clear(); Wires.Clean(); if (builtVer != topoVer || builtEntities != BlockStates.entities.Count || builtWires != Wires.Links.Count) Rebuild();
        stepDt = dt; all = 0; double warp = TimeWarp.Since(); foreach (var s in built) { StartPlan(s); s.dt = dt * (warp != 1 && Drives(s) ? warp : 1); all += s.net.Machines.Count; } stage = 1; at = 0; sliced = false; LastNetworks = built.Count;
    }
    /// <summary>How far the step should be by now (0..1 of its time).</summary>
    public static void Advance(double part)
    {
        if (stage == 0) return; long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        if (stage == 1) { PlanTo((int)Math.Ceiling(all * Math.Min(1, part / .4))); if (at >= all) { stage = 2; double dt = stepDt; var nets = built.ToArray(); solving = new Side(() => { long w = System.Diagnostics.Stopwatch.GetTimestamp(); foreach (var s in nets) SolveStep(s, s.dt); Interlocked.Add(ref Solved, System.Diagnostics.Stopwatch.GetTimestamp() - w); }); } }
        else if (stage == 2) { if (solving.IsCompleted) { Routed(); settleAt = part; } }
        else SettleTo((int)Math.Ceiling(all * Math.Min(1, (part - settleAt) / Math.Max(.02, .95 - settleAt))));
        BlockActions.Prof[2] += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
    }
    /// <summary>Time the routing took on another core (benches).</summary>
    public static long Solved;
    /// <summary>What is left of the step, now.</summary>
    public static void Finish()
    {
        if (stage == 0) return; long tb = System.Diagnostics.Stopwatch.GetTimestamp(); PlanTo(all); double dt = stepDt;
        if (stage == 1)
        {
            long ta = System.Diagnostics.Stopwatch.GetTimestamp(); if ((built.Count >= 128 || built.Count > 1 && built.Count(s => s.b.G.Keys.Count > 600) > 1) && !SerialSolve) Parallel.ForEach(built, s => SolveStep(s, s.dt)); else foreach (var s in built) SolveStep(s, s.dt);
            PP[1] += System.Diagnostics.Stopwatch.GetTimestamp() - ta; stage = 2;
        }
        else if (stage == 2) solving.Now();
        if (stage == 2) Routed(); SettleTo(all); BlockActions.Prof[4] += System.Diagnostics.Stopwatch.GetTimestamp() - tb;
    }
    /// <summary>The machines up to the upto-th of all networks' plan.</summary>
    static void PlanTo(int upto)
    {
        if (stage != 1) return; long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); int k = 0; foreach (var s in built) { int n = s.net.Machines.Count; for (int i = Math.Max(0, at - k); i < n && k + i < upto; i++, at++) PlanOne(s, i, s.dt); k += n; if (at < k) break; } PP[0] += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
    }
    /// <summary>The routing is done: its numbers are the networks' now.</summary>
    static void Routed()
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); solving = null; CableLoad.Clear(); foreach (var l in Wires.Links) l.Flow = l.LossNow = 0;
        foreach (var s in built) { Counted(s, s.dt); foreach (var (k, l) in s.loads) CableLoad[k] = l; } stage = 3; at = 0; PP[2] += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
    }
    static void SettleTo(int upto)
    {
        if (stage != 3) return; long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); int k = 0; if (at == 0) { bool watch = Environment.TickCount64 < WatchUntil; if (!watch && LastFlow.Count > 0) LastFlow.Clear(); }
        foreach (var s in built) { int n = s.net.Machines.Count; for (int i = Math.Max(0, at - k); i < n && k + i < upto; i++, at++) SettleOne(s, i, s.dt); k += n; if (at < k) break; } if (at >= all) stage = 0; PP[3] += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
    }
    /// <summary>Is the machine still there (a step spread over frames: it may have been broken meanwhile)?</summary>
    static bool There(BlockEntity m) => !sliced || BlockStates.entities.TryGetValue(m.Pos.Key, out var x) && x == m;

    /// <summary>Finds every network again: from each machine, a flood through cables, machines, transformers, anchors and wires.</summary>
    /// <summary>Bench: networks found again, and the time it took (Stopwatch ticks).</summary>
    public static long Rebuilds, RebuildTicks;
    static void Rebuild()
    {
        long rb0 = System.Diagnostics.Stopwatch.GetTimestamp(); try { RebuildAll(); } finally { Rebuilds++; RebuildTicks += System.Diagnostics.Stopwatch.GetTimestamp() - rb0; }
    }
    static void RebuildAll()
    {
        builtVer = topoVer; builtEntities = BlockStates.entities.Count; builtWires = Wires.Links.Count;
        NetOf.Clear(); NodeNet.Clear(); built.Clear();
        // wires by anchor (both ends)
        var wiresAt = new Dictionary<long, List<Wires.Link>>();
        foreach (var l in Wires.Links) { foreach (var p in new[] { l.A, l.B }) { if (!wiresAt.TryGetValue(p.Key, out var ls)) wiresAt[p.Key] = ls = new(); ls.Add(l); } l.Flow = l.LossNow = 0; }
        var q = new Queue<int>();
        Radiation.Known.Clear(); foreach (var e in BlockStates.entities.Values.ToArray())
        {
            if (BEH[e.BlockId] is IRadiant) Radiation.Known.Add(e);
            if (MachineOf(e) == null || NetOf.ContainsKey(e.Pos.Key)) continue; // machines in unloaded land take part too (GridCache)
            // the network this machine belongs to: flood through cables, machines, transformers (front / back only), anchors and their wires
            var net = new Net(); var b = new Build(); var node = new List<int>(); var done = new HashSet<int>();
            q.Clear(); q.Enqueue(b.Add(e.Pos.Key, Kind.Machine, e.Pos, e.BlockId));
            while (q.Count > 0)
            {
                int pi = q.Dequeue(); if (!done.Add(pi)) continue;
                var p = b.Pos[pi]; var kind = b.K[pi];
                if (kind == Kind.Wire)
                {
                    var l = b.Wire[pi];
                    foreach (var end in new[] { l.A, l.B })
                    {
                        if (!Wires.IsAnchor(end)) continue;
                        if (!b.G.Index.TryGetValue(end.Key, out int ei)) { if (b.G.Keys.Count >= MaxBlocks) continue; var (eid, est) = GridCache.At(end); if (end.Loaded) GridCache.Note(end, eid, est); ei = b.Add(end.Key, KindOf(end, eid), end, eid); q.Enqueue(ei); MaybeCable(b, ei); }
                        b.G.Edges.Add((pi, ei));
                    }
                    continue;
                }
                if (kind == Kind.Machine && BlockStates.entities.TryGetValue(p.Key, out var me) && MachineOf(me) != null) { net.Machines.Add(me); node.Add(pi); NetOf[p.Key] = net; }
                IEnumerable<BlockPos> Around()
                {
                    if (kind == Kind.Transformer) { var (bk, fr, ok) = Sides(p); if (ok) { yield return bk; yield return fr; } yield break; }
                    var touch = new List<(BlockPos n, int face)>(); p.Touching(touch); // (across a vessel's seam from either side)
                    foreach (var (n, _) in touch) yield return n;
                    // a ring station's slip ring: a contact on one half is joined to the other half's contacts across the turning joint
                    if (Bearings.All.Count > 0 && p.V != 0 && Bearings.IsContact(b.Id[pi]) && p.Vessel is { } pv && Bearings.Of(pv) is { } br)
                        foreach (var c in Bearings.Contacts(br, br.Other(pv))) yield return c;
                }
                foreach (var n in Around())
                {
                    if (!b.G.Index.TryGetValue(n.Key, out int ni))
                    {
                        // the live block where loaded (and remembered for when it unloads), the remembered block elsewhere
                        bool live = n.Loaded; var (id, st) = GridCache.At(n);
                        if (live) { if (GridCache.IsGridId(id)) GridCache.Note(n, id, st); else { GridCache.Forget(n); continue; } }
                        Kind nk;
                        if (IsTransformer(id)) { var (bk, fr, ok) = Sides(n); if (!ok || (bk.Key != p.Key && fr.Key != p.Key)) continue; nk = Kind.Transformer; }
                        else if (IsMachine(n)) nk = Kind.Machine; // before cables: a solar panel's main part is both
                        else if (IsCable(id)) nk = Kind.Cable;
                        else if (Wires.IsAnchor(id, st, out _)) nk = Kind.Anchor;
                        else continue;
                        if (b.G.Keys.Count >= MaxBlocks) continue; // a network ends after 4096 blocks
                        ni = b.Add(n.Key, nk, n, id); MaybeCable(b, ni); q.Enqueue(ni);
                    }
                    else if (b.K[ni] == Kind.Transformer && kind != Kind.Transformer) { var (bk, fr, ok) = Sides(b.Pos[ni]); if (!ok || (bk.Key != p.Key && fr.Key != p.Key)) continue; }
                    if (!done.Contains(ni)) b.G.Edges.Add((pi, ni));
                }
                // wires from this block (an anchor; cables and machines can be anchors too: wire connectors)
                if (wiresAt.TryGetValue(p.Key, out var wl) && Wires.IsAnchor(p))
                    foreach (var l in wl)
                    {
                        long wk = 0x7E00_0000_0000_0000L + Wires.Links.IndexOf(l);
                        if (!b.G.Index.TryGetValue(wk, out int wi))
                        {
                            if (b.G.Keys.Count >= MaxBlocks) continue;
                            wi = b.Add(wk, Kind.Wire, p, 0, Wires.WireSpec.Capacity, Wires.WireSpec.Loss, Math.Max(1, l.Length), l); q.Enqueue(wi); b.Rating[wi] = (Wires.WireSpec.MaxV, 0);
                        }
                        if (!done.Contains(wi)) b.G.Edges.Add((pi, wi));
                    }
            }
            foreach (var k in b.G.Keys) if (k < 0x7E00_0000_0000_0000L) NodeNet[k] = net;
            // voltage levels depend on the network's shape only: worked out once here
            var (level, tOk) = Levels(b); var lvSeen = new HashSet<double>(); for (int v = 0; v < b.G.Keys.Count; v++) if (b.K[v] != Kind.Transformer) lvSeen.Add(level[v]);
            built.Add(new Step { net = net, b = b, node = node.ToArray(), level = level, tOk = tOk, levels = lvSeen.Count });
        }
    }
    static Kind KindOf(BlockPos p, int id) => IsMachine(p) ? Kind.Machine : IsCable(id) ? Kind.Cable : Kind.Anchor;
    static void MaybeCable(Build b, int i)
    {
        if (b.K[i] == Kind.Cable) { var c = CableSpec(b.Id[i]); b.CapLv[i] = c.Cap; b.LossF[i] = c.Loss; b.Rating[i] = (c.MaxV, c.Upkeep); }
        else if (b.K[i] == Kind.Transformer) b.CapLv[i] = TransformerBehavior.SpecOf(b.Id[i]).Rating;
    }

    /// <summary>Voltage level of every node: parts of the grid between transformers get the level of the transformer sides touching them.
    /// Returns the level per node and whether each transformer works.</summary>
    static (double[] level, bool[] tOk) Levels(Build b)
    {
        int n = b.K.Count; var seg = new int[n]; for (int i = 0; i < n; i++) seg[i] = i;
        int Find(int x) { while (seg[x] != x) x = seg[x] = seg[seg[x]]; return x; }
        foreach (var (a, c) in b.G.Edges) if (b.K[a] != Kind.Transformer && b.K[c] != Kind.Transformer) seg[Find(a)] = Find(c);
        var lv = new Dictionary<int, double>(); var conflict = new HashSet<int>(); var tOk = new bool[n];
        var sides = new Dictionary<int, (int back, int front)>();
        for (int t = 0; t < n; t++)
        {
            if (b.K[t] != Kind.Transformer) continue;
            var (bk, fr, ok) = Sides(b.Pos[t]); int bi = -1, fi = -1;
            if (ok) { b.G.Index.TryGetValue(bk.Key, out bi); b.G.Index.TryGetValue(fr.Key, out fi); if (!b.G.Index.ContainsKey(bk.Key)) bi = -1; if (!b.G.Index.ContainsKey(fr.Key)) fi = -1; }
            sides[t] = (bi, fi); var s = TransformerBehavior.SpecOf(b.Id[t]);
            void Set(int node, double v) { if (node < 0 || b.K[node] == Kind.Transformer) return; int r = Find(node); if (lv.TryGetValue(r, out var o) && o != v) conflict.Add(r); lv[r] = Math.Max(o, v); }
            Set(bi, s.Low); Set(fi, s.High);
        }
        var level = new double[n];
        for (int i = 0; i < n; i++) level[i] = b.K[i] == Kind.Transformer ? 0 : lv.TryGetValue(Find(i), out var v) ? v : 1;
        foreach (var (t, (bi, fi)) in sides)
        {
            var s = TransformerBehavior.SpecOf(b.Id[t]);
            bool ok = (bi < 0 || (level[bi] == s.Low && !conflict.Contains(Find(bi)))) && (fi < 0 || (level[fi] == s.High && !conflict.Contains(Find(fi))));
            tOk[t] = ok; level[t] = s.High;
            if (BlockStates.entities.TryGetValue(b.Pos[t].Key, out var te)) te.SetNum("ok", ok ? 1 : -1);
        }
        return (level, tOk);
    }

    /// <summary>One network's step, in three phases: its machines plan (one thread, in a fixed order: plans touch the world), then the shares,
    /// routing and losses are worked out for every network at once on all cores (each touches only its own network), then each machine is told
    /// what it made / got (one thread again).</summary>
    sealed class Step
    {
        /// <summary>This network's step (s): the machines', but for one that drives a vessel under way, which goes by that vessel's time.</summary>
        public double dt;
        public Net net; public Build b; public int[] node; public double[] level; public bool[] tOk; public int levels;
        public EnergyPlan[] plans; public double fix, dis, dem, flex, sin, sout, dst; public double[] mo, go;
        public readonly List<(long key, Load load)> loads = new(); public readonly Net now = new(); public readonly List<(long key, double flow)> flows = new(); public readonly List<(Wires.Link w, double flow, double cap, double level, double loss)> wires = new(); public CableFlow.Solver solver;
    }
    /// <summary>Does it drive a vessel that is under way (propellers, rotors, wheels, ion engines, ballast pumps, balloons)? Time warp is for the vessels: a helicopter in ten times the time flew ten times as far on
    /// the fuel of one.</summary>
    static bool Drives(Step s) { foreach (var m in s.net.Machines) if (m.Pos.V != 0 && BEH[m.BlockId] is PropellerBehavior or RotorBehavior or WheelBehavior or IonEngineBehavior or BallastBehavior or BalloonBehavior && m.Pos.Vessel is { Asleep: false }) return true; return false; }
    static void StartPlan(Step s) { int n = s.net.Machines.Count; if (s.plans == null || s.plans.Length != n) s.plans = new EnergyPlan[n]; else Array.Clear(s.plans); s.fix = s.dis = s.dem = s.flex = s.sin = s.sout = s.dst = 0; }
    static void PlanOne(Step s, int i, double dt)
    {
        var m = s.net.Machines[i]; var plans = s.plans; if (!There(m)) return;
        if (s.level[s.node[i]] != 1 && BEH[m.BlockId] is not IAnyVoltage) { WrongVoltage[m.Pos.Key] = s.level[s.node[i]]; return; } // machines run on LV only (but those with a transformer of their own)
        long tp = TypeProf != null ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        if (m.Num(OffKey) < .5) MachineOf(m).Plan(m, dt, ref plans[i]); // (switched off from a flight computer: it makes and takes nothing)
        if (TypeProf != null) Note("plan " + DEFS[m.BlockId].IdName, tp);
        s.fix += plans[i].Fixed; s.dis += plans[i].Dispatch; s.dst += plans[i].DispatchStore; s.dem += plans[i].Demand; s.flex += plans[i].Flexible; s.sin += plans[i].StoreIn; s.sout += plans[i].StoreOut;
    }
    /// <summary>The pure part of a network's step (runs on any thread): shares, routing through the cables, losses, the multimeter's numbers.</summary>
    static void SolveStep(Step s, double dt)
    {
        var net = s.now; net.Reset(); s.loads.Clear(); s.flows.Clear(); s.wires.Clear(); var b = s.b; var node = s.node; var level = s.level; var tOk = s.tOk; var plans = s.plans; int n = s.net.Machines.Count;
        double fix = s.fix, dis = s.dis, dem = s.dem, flex = s.flex, sin = s.sin, sout = s.sout, dst = s.dst;
        // shares (0..1) of each kind that is actually used this step
        double fDis = 0, fDem = 1, fFlex = 0, fIn = 0, fOut = 0, fDst = 0;
        if (fix >= dem)
        {
            double surplus = fix - dem;
            double toStore = Math.Min(surplus, sin); surplus -= toStore;
            double toFlex = Math.Min(surplus, flex); fFlex = flex > 0 ? toFlex / flex : 0;
            // batteries still have room: generators that may fill storage (coal) run for it
            double d0 = Math.Min(sin - toStore, dst); fDst = dst > 0 ? d0 / dst : 0; fIn = sin > 0 ? (toStore + d0) / sin : 0;
        }
        else
        {
            double deficit = dem - fix;
            double d1 = Math.Min(deficit, dis); fDis = dis > 0 ? d1 / dis : 0; deficit -= d1;
            double dd = Math.Min(deficit, dst); deficit -= dd;
            // coal left after covering the deficit fills the batteries
            double room = Math.Min(sin, dst - dd); fDst = dst > 0 ? (dd + room) / dst : 0; fIn = sin > 0 ? room / sin : 0;
            double d2 = Math.Min(deficit, sout); fOut = sout > 0 ? d2 / sout : 0; deficit -= d2;
            fDem = dem > 0 ? (dem - deficit) / dem : 1;
        }
        net.Supply = (fix + dis * fDis + dst * fDst + sout * fOut) / dt; net.Demand = dem / dt;
        var made = new double[n]; var got = new double[n];
        for (int i = 0; i < n; i++)
        {
            var p = plans[i];
            made[i] = p.Fixed + p.Dispatch * fDis + p.DispatchStore * fDst + p.StoreOut * fOut; got[i] = p.Demand * fDem + p.Flexible * fFlex + p.StoreIn * fIn;
        }
        // node capacities this step: cables and wires carry their current x the level (nothing above their voltage rating: the insulation
        // fails), transformers their rating (nothing if fighting)
        var G = b.G; var over = new bool[G.Keys.Count];
        for (int v = 0; v < G.Keys.Count; v++)
        {
            if (b.Rating.TryGetValue(v, out var r) && level[v] > r.maxV) over[v] = true;
            G.Cap[v] = b.K[v] switch
            {
                Kind.Cable or Kind.Wire => over[v] ? 0 : b.CapLv[v] * level[v], // (a second's worth, whatever the step's length: the capacities stay the same from step to step, and so the last step's routing is a start for this one's)
                Kind.Transformer => tOk[v] ? b.CapLv[v] : 0,
                _ => CableFlow.Inf
            };
        }
        bool powered = made.Sum() > 0; // cooling (superconductors) runs while the network has a source
        net.Available = (fix + dis + dst) / dt; net.FromStore = sout / dt; net.Wanted = (dem + flex + sin) / dt; net.Levels = s.levels;
        // what actually gets through (and is used: surplus nobody takes is not made)
        s.solver ??= new CableFlow.Solver(G, node);
        for (int i = 0; i < n; i++) { made[i] /= dt; got[i] /= dt; } var (mo, go, th) = s.solver.Route(G, made, got); for (int i = 0; i < n; i++) { mo[i] *= dt; go[i] *= dt; }
        // losses: I^2 R in cables and wires (I = energy / level; a block at full current loses "loss" of what it carries), 2 % in transformers
        double loss = 0; var limitKinds = new HashSet<(int, double, double)>();
        for (int v = 0; v < G.Keys.Count; v++)
        {
            double flow = th[v], l = 0;
            if (b.K[v] is Kind.Cable or Kind.Wire)
            {
                if (b.K[v] == Kind.Cable) net.Cables++; else net.Wires++;
                if (over[v]) net.CablesOver++;
                else if (G.Cap[v] > 0 && th[v] >= G.Cap[v] * .995)
                {
                    if (b.K[v] == Kind.Cable) { net.CablesAtLimit++; if (limitKinds.Add((b.Id[v], b.CapLv[v] * level[v], level[v]))) net.LimitCables.Add($"{(DEFS[b.Id[v]]?.Name ?? "cable").ToUpperInvariant()} ({Units.P(b.CapLv[v] * level[v])} AT {Voltage.Name(level[v])})"); } // (each kind written once: a power main of 1,257 cables at its limit wrote 1,257 alike, 10 ms)
                    else net.WiresAtLimit++;
                }
                double cur = flow / level[v], cap = b.CapLv[v]; l = cap > 0 ? b.LossF[v] * cap * (cur / cap) * (cur / cap) * b.Len[v] : 0;
                double up = powered && b.Rating.TryGetValue(v, out var rr) ? rr.upkeep * b.Len[v] : 0;
                if (b.K[v] == Kind.Cable) s.loads.Add((G.Keys[v], new Load(flow, over[v] ? 0 : b.CapLv[v] * level[v], level[v], l, up, over[v])));
                else s.wires.Add((b.Wire[v], flow, over[v] ? 0 : b.CapLv[v] * level[v], level[v], l));
                l += up;
            }
            else if (b.K[v] == Kind.Transformer)
            {
                net.Transformers++; if (!tOk[v]) net.TransformersFighting++; else if (G.Cap[v] > 0 && th[v] >= G.Cap[v] * .995) net.TransformersAtLimit++;
                l = flow * TransformerBehavior.SpecOf(b.Id[v]).Loss;
                s.flows.Add((G.Keys[v], flow));
            }
            loss += l * dt;
        }
        double gotSum = go.Sum(); net.Loss = loss / dt;
        if (loss > 0 && gotSum > 0) { double k = Math.Max(0, 1 - loss / gotSum); for (int i = 0; i < n; i++) go[i] *= k; }
        // the multimeter's findings: what is made / used, what is wasted, what limits it
        net.Made = mo.Sum() / dt; net.Got = go.Sum() / dt; net.Unused = Math.Max(0, fix - mo.Sum()) / dt; net.WrongV = 0; s.mo = mo; s.go = go;
    }
    /// <summary>The rest of the multimeter's findings, which look at the machines themselves (so on the game's own thread), and all of them made known.</summary>
    static void Counted(Step s, double dt)
    {
        var net = s.now; var plans = s.plans; var mo = s.mo; var go = s.go; int n = s.net.Machines.Count; foreach (var (k, f) in s.flows) if (BlockStates.entities.TryGetValue(k, out var te)) te.SetNum("flow", f); foreach (var (w, f, c, lv, l) in s.wires) { w.Flow = f; w.Cap = c; w.Level = lv; w.LossNow = l; }
        double demW = 0, demG = 0;
        for (int i = 0; i < n; i++)
        {
            var me = s.net.Machines[i]; var pl = plans[i];
            if (WrongVoltage.ContainsKey(me.Pos.Key)) net.WrongV++;
            if (pl.Demand > 0) { demW += pl.Demand; demG += Math.Min(go[i], pl.Demand); }
            if (BEH[me.BlockId] is BatteryBehavior)
            {
                if (pl.StoreIn >= BatteryBehavior.Rate * dt * .999 && go[i] >= pl.StoreIn * .99 && net.Unused > 0) net.BatteriesAtRate++;
                if (pl.StoreIn <= 1e-9 && me.Num("energy") >= BatteryBehavior.Capacity - 1e-6) net.BatteriesFull++;
                if (pl.StoreOut > 0 && mo[i] >= pl.StoreOut * .99 && pl.StoreOut < BatteryBehavior.Rate * dt * .999) net.BatteriesEmptying++;
            }
            if (BEH[me.BlockId] is GeneratorBehavior && me.Num("input") >= GeneratorBehavior.MaxIn - 1e-6 && me.Num("line") > me.Num("line_load") + .5) { net.Generators30++; net.LineMore = Math.Max(net.LineMore, me.Num("line") - me.Num("line_load")); }
        }
        net.DemandMet = demW > 0 ? demG / demW : 1;
        // storage first (machines that look at it, like the grid status lamp, see this step's numbers)
        for (int i = 0; i < n; i++) if (BEH[s.net.Machines[i].BlockId] is BatteryBehavior && s.net.Machines[i].Numbers.TryGetValue("energy", out double st)) { net.Stored += st; net.Capacity += BatteryBehavior.Capacity; }
        s.net.Take(net);
    }
    /// <summary>A machine's number that switches it off (FlightData.Switch).</summary>
    public const string OffKey = "switched_off";
    /// <summary>What each machine made and got in the last step (E/s), kept only while someone looks (a flight computer's power page).</summary>
    public static readonly Dictionary<long, (double made, double got)> LastFlow = new(); public static long WatchUntil;
    static void SettleOne(Step s, int i, double dt)
    {
        var m = s.net.Machines[i]; if (!There(m)) return; if (Environment.TickCount64 < WatchUntil) LastFlow[m.Pos.Key] = (s.mo[i] / dt, s.go[i] / dt);
        long tp = TypeProf != null ? System.Diagnostics.Stopwatch.GetTimestamp() : 0; { float f = (float)(Math.Max(s.mo[i], s.go[i]) / dt); m.Flow = f >= m.Flow ? f : m.Flow + (f - m.Flow) * (float)(1 - Math.Exp(-dt / 1.2)); } /* (it runs down, it does not stop dead) */ m.FlowAt = Clock; MachineOf(m).Settle(m, dt, s.mo[i], s.go[i]); double asked = s.plans[i].Demand; if (asked > 1e-9 && s.go[i] < asked * .95) m.SetNum("short", s.go[i] / asked); else if (m.Numbers.ContainsKey("short")) m.Numbers.Remove("short");
        // what a machine uses ends up as heat in the room it stands in, on a vessel or on the ground (a battery stores it instead; a radiator's pump's goes out with its heat)
        if (s.go[i] > 0 && GasRooms.Any && BEH[m.BlockId] is not (BatteryBehavior or RadiatorBehavior or CoolingBlock)) GasRooms.AddHeat(m.Pos, s.go[i] * WaterMachines.JoulesPerE, BEH[m.BlockId] is HeaterBehavior);
        if (TypeProf != null) Note("settle " + DEFS[m.BlockId].IdName, tp);
    }
    /// <summary>Time per machine type (only --benchworld turns it on).</summary>
    public static Dictionary<string, long> TypeProf;
    public static void Note(string what, long t0) { long d = System.Diagnostics.Stopwatch.GetTimestamp() - t0; lock (TypeProf) TypeProf[what] = TypeProf.GetValueOrDefault(what) + d; }
}
