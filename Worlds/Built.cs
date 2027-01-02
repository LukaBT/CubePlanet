namespace CubePlanet;

/// <summary>
/// Did somebody build this block, or is it part of the ground? What was changed since the world was opened is known (<see cref="World.edits"/>); what was built before that is in the chunks the world saved, and there it is told by what the
/// planet has in that place when nobody has touched it: the chunk is made once more as on the first day, and the last few are kept.
/// </summary>
public static class Built
{
    const int Keep = 48; static readonly Dictionary<long, (ushort[] d, long used)> kept = new(); static long turn; static object world;
    public static bool Is(BlockPos p)
    {
        int id = p.Id; if (id <= 0) return false; if (p.V != 0) return true; lock (EditLock) if (edits.TryGetValue(p.Key, out ushort e)) return e != 0; if (p.Core || LIQ[id]) return false;
        long k = ck(p.B, p.F, p.X >> 5, p.Y >> 5, p.Z >> 5); lock (EditLock) if (!WorldSave.IsSaved(k)) return false; int was = First(p, k); if (was == id) return false;
        return !(was > 0 && !LIQ[was] && SPC[was] == 0 && (id == Grass || id == Dirt || SnowCover.Is(id))); // (soil that grew over, or lost its grass)
    }
    /// <summary>The block that was there on the first day.</summary>
    static int First(BlockPos p, long k)
    {
        if (!ReferenceEquals(world, Ores.Here)) { kept.Clear(); world = Ores.Here; } if (!kept.TryGetValue(k, out var c))
        {
            if (kept.Count >= Keep) kept.Remove(kept.MinBy(q => q.Value.used).Key); var ch = new Chunk { key = k, band = p.B, face = p.F, cx = p.X >> 5, cy = p.Y >> 5, cz = p.Z >> 5, bare = true }; ChunkGenerator.GenerateCore(ch); c = (ch.d, 0);
        }
        kept[k] = (c.d, ++turn); return c.d[(p.X & 31) + 32 * ((p.Z & 31) + 32 * (p.Y & 31))];
    }
}
