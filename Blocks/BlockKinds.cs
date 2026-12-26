using System.Collections.Concurrent;

namespace CubePlanet;

/// <summary>
/// One thing in the hand, a few kinds of it in the world (definition key "kind_of": the item that places it): a pipe carries liquid, gas or steam, a propellant tank holds one propellant. What is put down finds out by itself which
/// kind it is: a pipe from what it is put against, or, where nothing there says so, from the first thing that flows through it; a tank is of the kind last chosen, or picked with the middle button.
/// A right click with an empty hand makes the whole line, or the whole tank, the next kind; sneaking, that one block.
/// </summary>
public static class BlockKinds
{
    public const string Pipe = "pipe", Tank = "propellant_tank";
    static readonly string[] PipeTags = { "liquid_pipe", "gas_pipe", "steam_pipe" }; static int[] pipes, tanks; static int open, last;
    static void Load()
    {
        if (pipes != null) return; int Id(string n) => GameAssets.BlockReg.Id(n); tanks = GameAssets.BlockReg.All.Where(d => d.KindOf == Tank).OrderBy(d => d.Id).Select(d => d.Id).ToArray(); open = Id(Pipe); last = Id("liquid_oxygen_tank"); pipes = PipeTags.Select(Id).ToArray();
    }
    /// <summary>A block that comes in kinds.</summary>
    public static bool Is(int id) => id > 0 && DEFS[id]?.KindOf != null;
    /// <summary>A pipe that does not know yet what it carries: it joins anything.</summary>
    public static bool IsOpen(int id) { if (id <= 0 || DEFS[id]?.KindOf != Pipe) return false; Load(); return id == open; }
    /// <summary>The cell clicked to put the block down (while it is being put down).</summary>
    public static BlockPos? Clicked;

    /// <summary>What was just put down: which kind it is.</summary>
    public static void Placed(BlockPos p, int id)
    {
        Load(); if (id == open) { int k = PipeFor(p); if (k > 0) Run(p, k); return; }
        if (DEFS[id]?.KindOf == Tank && last != id) Turn(p, last);
    }
    /// <summary>Something else changed beside a pipe that joins anything.</summary>
    public static void Beside(BlockPos p, BlockPos from) { if (from.Loaded && Says(from) is > 0 and var k) Run(p, k); }
    static IEnumerable<BlockPos> Touching(BlockPos p)
    {
        if (Clicked is { } c && c.Loaded) yield return c; var l = new List<(BlockPos n, int face)>(); p.Touching(l); foreach (var (n, _) in l) if (n.Loaded) yield return n;
    }
    static int PipeFor(BlockPos p)
    {
        if (Clicked is { } c && c.Loaded && Says(c) is > 0 and var k) return k; int machine = 0; foreach (var q in Touching(p)) { int s = Says(q); if (s <= 0) continue; if (Array.IndexOf(pipes, q.Id) >= 0) return s; if (machine == 0) machine = s; } return machine;
    }
    /// <summary>The kind of pipe this block takes, when it takes only one (0: any, or none).</summary>
    static int Says(BlockPos p)
    {
        Load(); int id = p.Id; if (id <= 0 || id == open) return 0; var d = DEFS[id]; if (Array.IndexOf(pipes, id) >= 0) return id;
        if (GasRooms.IsValve(id) && GasRooms.Of(p) is { Holds: > 0, Water: >= 1 }) return pipes[0];
        bool liquid = d.HasTag("liquid_pipe") || d.HasTag("fuel"), gas = d.HasTag("gas_pipe"), steam = d.HasTag("steam_pipe"); return (liquid ? 1 : 0) + (gas ? 1 : 0) + (steam ? 1 : 0) != 1 ? 0 : liquid ? pipes[0] : gas ? pipes[1] : pipes[2];
    }
    /// <summary>The line of the same kind this cell is part of.</summary>
    static List<BlockPos> Line(BlockPos p)
    {
        int id = p.Id; var l = new List<BlockPos> { p }; var seen = new HashSet<long> { p.Key }; var touch = new List<(BlockPos n, int face)>(); for (int i = 0; i < l.Count && l.Count < 20000; i++) { touch.Clear(); l[i].Touching(touch); foreach (var (n, _) in touch) if (n.Loaded && n.Id == id && seen.Add(n.Key)) l.Add(n); } return l;
    }
    static void Run(BlockPos p, int kind, bool one = false)
    {
        var l = one ? new List<BlockPos> { p } : Line(p); foreach (var q in l) Turn(q, kind); foreach (var q in l) { BEH[kind]?.OnNeighborChanged(q, kind, q); BlockActions.NotifyNeighbors(q); }
    }
    static void Turn(BlockPos p, int kind)
    {
        double share = DEFS[p.Id]?.Vessel?.Tank is { } t ? Math.Clamp((BlockStates.Entity(p)?.Num("fill") ?? t.Capacity) / t.Capacity, 0, 1) : -1; BlockStates.entities.Remove(p.Key);
        if (p.Vessel is { } v) v.Set(p.X, p.Y, p.Z, kind, 0, DEFS[kind].State.Entity.Count > 0 ? new BlockEntity(default, kind, DEFS[kind].State) : null); else p.Set(kind, 0);
        if (share >= 0 && DEFS[kind].Vessel?.Tank is { } n) { var e = BlockStates.EntityOrNew(p, kind); double was = e.Num("fill"); e.SetNum("fill", n.Capacity * share); p.Vessel?.AdjustMass(p.X, p.Y, p.Z, n.Capacity * share - was); }
    }

    // ---- a pipe that joins anything, and something flows through it (told by machines, which may work beside the game's own thread)
    static readonly ConcurrentQueue<(BlockPos p, bool gas)> flowed = new();
    public static void Flows(BlockPos p, bool gas) => flowed.Enqueue((p, gas));
    public static void Step() { while (flowed.TryDequeue(out var f)) if (f.p.Loaded && IsOpen(f.p.Id)) Run(f.p, pipes[f.gas ? 1 : 0]); }

    /// <summary>A right click with an empty hand: the next kind for the whole line, or the whole tank.</summary>
    public static bool CanTurn(int id) => Is(id) && PlayerInventory.Held is not { IsEmpty: false };
    public static void Next(BlockPos p, bool one = false)
    {
        Load(); int id = p.Id; bool pipe = DEFS[id].KindOf == Pipe; var all = pipe ? pipes : tanks; int to = all[(Array.IndexOf(all, id) + 1) % all.Length], n = 0; if (pipe) { n = one ? 1 : Line(p).Count; Run(p, to, one); }
        else { var l = one ? new List<BlockPos> { p } : Line(p); n = l.Count; foreach (var q in l) Turn(q, to); foreach (var q in l) BlockActions.NotifyNeighbors(q); last = to; if (p.Vessel is { } v) { v.RefreshContents(); VesselPhysics.WeighTanks(v); foreach (var e in VesselPhysics.Get(v).Engines) e.Out = false; } }
        EnergyNet.Changed(); UI.Note($"{(n == 1 ? "" : $"{n} blocks: ")}{DEFS[to].Name}. Right click again: another kind{(n > 1 ? $", {Keybinds.Name("sneak")} + right click: only this block" : "")}", 3);
    }
    /// <summary>Picked with the middle button: the next ones put down are like it.</summary>
    public static void Picked(int id) { Load(); if (Array.IndexOf(tanks, id) >= 0) last = id; }
}
