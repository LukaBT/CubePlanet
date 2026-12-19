namespace CubePlanet;

/// <summary>
/// A set of block positions stored as bits, 4096 to a 16 x 16 x 16 chunk of a grid (a planet band's face, the core, a vessel): 512 bytes a
/// chunk, so a room of millions of cells (a ring station's hall) takes a few MB, where a hash set of keys took ~100 bytes a cell. What a
/// room's flood fill finds (its cells, its walls, the blocks inside it) and the rooms' index by chunk.
/// </summary>
public sealed class CellSet : IEnumerable<BlockPos>
{
    /// <summary>A chunk of a grid: K the band (planet), int.MinValue (the core) or -id (a vessel); F the face; chunk coordinates.</summary>
    public readonly record struct Chunk(int K, int F, int X, int Y, int Z);
    readonly Dictionary<Chunk, ulong[]> chunks = new();
    public int Count { get; private set; }
    public IEnumerable<Chunk> Chunks => chunks.Keys;

    public static Chunk ChunkOf(BlockPos p, out int bit)
    {
        bit = (p.X & 15) | (p.Y & 15) << 4 | (p.Z & 15) << 8;
        return new Chunk(p.V != 0 ? -p.V : p.Core ? int.MinValue : p.B, p.V != 0 || p.Core ? 0 : p.F, p.X >> 4, p.Y >> 4, p.Z >> 4);
    }
    static BlockPos At(Chunk c, int bit)
    {
        int x = c.X * 16 + (bit & 15), y = c.Y * 16 + (bit >> 4 & 15), z = c.Z * 16 + (bit >> 8);
        return c.K < 0 && c.K != int.MinValue ? BlockPos.InVessel(-c.K, x, y, z) : new BlockPos(c.K == int.MinValue, c.K == int.MinValue ? 0 : c.K, c.F, x, y, z);
    }
    /// <summary>Adds p; false if it was there.</summary>
    public bool Add(BlockPos p)
    {
        var c = ChunkOf(p, out int bit);
        if (!chunks.TryGetValue(c, out var w)) chunks[c] = w = new ulong[64];
        ulong m = 1UL << (bit & 63); if ((w[bit >> 6] & m) != 0) return false;
        w[bit >> 6] |= m; Count++; return true;
    }
    public bool Contains(BlockPos p) => chunks.Count > 0 && chunks.TryGetValue(ChunkOf(p, out int bit), out var w) && (w[bit >> 6] & 1UL << (bit & 63)) != 0;
    public bool Remove(BlockPos p)
    {
        var c = ChunkOf(p, out int bit); if (!chunks.TryGetValue(c, out var w)) return false;
        ulong m = 1UL << (bit & 63); if ((w[bit >> 6] & m) == 0) return false;
        w[bit >> 6] &= ~m; Count--; return true;
    }
    /// <summary>Does any of its cells in chunk c pass test (x, y, z within the chunk, 0..15)?</summary>
    public bool AnyIn(Chunk c, Func<int, int, int, bool> test)
    {
        if (!chunks.TryGetValue(c, out var w)) return false;
        for (int i = 0; i < 64; i++)
            for (ulong m = w[i]; m != 0; m &= m - 1)
            {
                int bit = i * 64 + System.Numerics.BitOperations.TrailingZeroCount(m);
                if (test(bit & 15, bit >> 4 & 15, bit >> 8)) return true;
            }
        return false;
    }
    /// <summary>Has a cell of o.</summary>
    public bool Overlaps(CellSet o)
    {
        var (a, b) = chunks.Count <= o.chunks.Count ? (this, o) : (o, this);
        foreach (var (c, w) in a.chunks) if (b.chunks.TryGetValue(c, out var v)) for (int i = 0; i < 64; i++) if ((w[i] & v[i]) != 0) return true;
        return false;
    }
    /// <summary>How many of its cells o has.</summary>
    public int CountIn(CellSet o)
    {
        int n = 0;
        foreach (var (c, w) in chunks) if (o.chunks.TryGetValue(c, out var v)) for (int i = 0; i < 64; i++) n += System.Numerics.BitOperations.PopCount(w[i] & v[i]);
        return n;
    }
    /// <summary>Takes out the cells o has.</summary>
    public void ExceptWith(CellSet o)
    {
        foreach (var (c, v) in o.chunks)
            if (chunks.TryGetValue(c, out var w))
                for (int i = 0; i < 64; i++) { ulong both = w[i] & v[i]; if (both != 0) { Count -= System.Numerics.BitOperations.PopCount(both); w[i] &= ~v[i]; } }
    }
    public CellSet Clone()
    {
        var s = new CellSet(); foreach (var (c, w) in chunks) s.chunks[c] = (ulong[])w.Clone(); s.Count = Count; return s;
    }
    public IEnumerator<BlockPos> GetEnumerator()
    {
        foreach (var (c, w) in chunks)
            for (int i = 0; i < 64; i++)
                for (ulong b = w[i]; b != 0; b &= b - 1) yield return At(c, i * 64 + System.Numerics.BitOperations.TrailingZeroCount(b));
    }
    /// <summary>Its cells with Y under y (where a pool's liquid reaches), the rest passed over a chunk or 4 rows at a time (a ring's hall is
    /// millions of cells, its pool a layer on the floor: going through them all took a quarter of a second).</summary>
    public IEnumerable<BlockPos> Under(double y)
    {
        foreach (var (c, w) in chunks)
        {
            if (c.Y * 16 >= y) continue;
            for (int i = 0; i < 64; i++)
            {
                if (w[i] == 0 || c.Y * 16 + (i & 3) * 4 >= y) continue; // (a word holds 4 rows of 16 at one z: y from (i & 3) * 4)
                for (ulong b = w[i]; b != 0; b &= b - 1)
                {
                    int bit = i * 64 + System.Numerics.BitOperations.TrailingZeroCount(b);
                    if (c.Y * 16 + (bit >> 4 & 15) < y) yield return At(c, bit);
                }
            }
        }
    }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    /// <summary>Looks in a set and remembers the chunk it last looked in: for going from cell to cell (a flood fill), most steps stay in it, and finding a chunk
    /// is most of the work. One for each who looks (nothing shared: threads each have their own).</summary>
    internal struct Cursor
    {
        readonly CellSet s; Chunk at; ulong[] w; bool have;
        public Cursor(CellSet s) { this.s = s; at = default; w = null; have = false; }
        void Go(in Chunk c) { if (have && at == c) return; at = c; have = true; s.chunks.TryGetValue(c, out w); }
        public bool Contains(in Chunk c, int bit) { Go(c); return w != null && (w[bit >> 6] & 1UL << (bit & 63)) != 0; }
        public bool Add(in Chunk c, int bit)
        {
            Go(c); if (w == null) s.chunks[c] = w = new ulong[64]; ulong m = 1UL << (bit & 63); if ((w[bit >> 6] & m) != 0) return false;
            w[bit >> 6] |= m; s.Count++; return true;
        }
    }
    /// <summary>Its cells in chunk c (null: none).</summary>
    internal ulong[] In(Chunk c) => chunks.GetValueOrDefault(c);
}
