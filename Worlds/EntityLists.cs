namespace CubePlanet;

/// <summary>
/// Short lists of the block entities a job needs, picked out of all of them (BlockStates.entities): a ring station's town has tens of
/// thousands, mostly crops and farmland, and going through them all every machine step (the rotation networks, the ticks) cost a few ms.
/// A list is made again when the number of block entities changes, when a job finds one in it gone (<see cref="Gone"/>: a block replaced
/// by another of the same count), and every 2 s.
/// </summary>
public static class EntityLists
{
    sealed class L { public readonly List<BlockEntity> Items = new(); public int Count = -1; public long At; public bool Stale; }
    static readonly Dictionary<string, L> lists = new();
    /// <summary>Bench: lists made again, and the time it took (Stopwatch ticks).</summary>
    public static long Rebuilds, RebuildTicks;
    public static List<BlockEntity> Get(string key, Func<BlockEntity, bool> keep)
    {
        if (!lists.TryGetValue(key, out var l)) lists[key] = l = new L();
        long now = Environment.TickCount64; int n = BlockStates.entities.Count;
        if (l.Stale || n != l.Count || now - l.At > 2000)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            l.Items.Clear(); foreach (var e in BlockStates.entities.Values) if (keep(e)) l.Items.Add(e);
            l.Count = n; l.At = now; l.Stale = false; Rebuilds++; RebuildTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
        }
        return l.Items;
    }
    /// <summary>Is e still the block entity of its cell? (A job going through a list asks; one gone makes its list be made again.)</summary>
    public static bool Alive(string key, BlockEntity e)
    {
        if (BlockStates.entities.TryGetValue(e.Pos.Key, out var x) && x == e) return true;
        if (lists.TryGetValue(key, out var l)) l.Stale = true; return false;
    }
    /// <summary>Every list made again at its next use (a world loaded or cleared).</summary>
    public static void Reset() { foreach (var l in lists.Values) l.Stale = true; }
}
