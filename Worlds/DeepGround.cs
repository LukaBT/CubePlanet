namespace CubePlanet;

/// <summary>
/// What the ground really is where it is not loaded: far down under the caves, where nobody sees it, no chunk is ever made, and <see cref="BlockPos.Id"/> there is the plain rock without its ores. A drill works down there all the
/// same, so the chunk it is in is made for it, as it would be if it were loaded, and the last few are kept.
/// </summary>
public static class DeepGround
{
    const int Keep = 12;
    static readonly Dictionary<long, (ushort[] d, long used)> kept = new(); static long turn; static object world;
    /// <summary>The block there, ores and all.</summary>
    public static int IdAt(BlockPos p)
    {
        if (p.V != 0 || p.Core || p.Loaded) return p.Id; if (!Norm(p.B, p.F, p.X, p.Y, p.Z)) return p.Id; var (b, f, x, y, z) = (NB, NF, NX, NY, NZ); lock (EditLock) if (edits.TryGetValue(ekOf(b, f, x, y, z), out ushort e)) return e;
        if (!ReferenceEquals(world, Ores.Here)) { kept.Clear(); world = Ores.Here; } // (another world)
        long k = ck(b, f, x >> 5, y >> 5, z >> 5); if (!kept.TryGetValue(k, out var c))
        {
            if (kept.Count >= Keep) kept.Remove(kept.MinBy(q => q.Value.used).Key); var ch = new Chunk { key = k, band = b, face = f, cx = x >> 5, cy = y >> 5, cz = z >> 5 }; ChunkGenerator.GenerateCore(ch); c = (ch.d, 0);
        }
        kept[k] = (c.d, ++turn); return c.d[(x & 31) + 32 * ((z & 31) + 32 * (y & 31))];
    }
}
