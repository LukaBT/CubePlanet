namespace CubePlanet;

/// <summary>Trees and plants (one at most on every 4 x 4 blocks, by the place alone), and putting them and the buildings (<see cref="Structures"/>) into a chunk. What grows where, and how it looks: <see cref="WorldStructures"/>.</summary>
public static class Features
{
    // ground blocks trees and plants grow on; flower lists of the ground cover
    internal static readonly int[] GR = { Grass, JungleGrass, SavannaGrass, TaigaGrass, SwampGrass, Snow, LushGrass, MossBlock, Podzol };
    internal static readonly int[] FLW = { Dandelion, Poppy, Cornflower, Allium }, FL2 = { Dandelion, Poppy, Cornflower, Allium, PinkTulip, Bluebell, Lavender };

    public static void ClearFeatCaches() { WGEN++; colCache.Clear(); }

    public static double HH(int a, int b, int c, int d)
    {
        unchecked
        {
            int h = a * 374761393 ^ b * 668265263 ^ c * 2147483647 ^ d * 1274126177 ^ SEEDV * 1103515245;
            h = (h ^ (int)((uint)h >> 13)) * 1274126177;
            return (uint)(h ^ (int)((uint)h >> 16)) / 4294967296.0;
        }
    }
    internal static int GyOf(Band B, double h) => (int)Math.Ceiling(R + h - B.inner - .5) - 1;
    internal static void ColT(Band B, int f, int bx, int bz)
    {
        V3 t = GpA(f, -PI / 4 + (bz + .5) * B.d, -PI / 4 + (bx + .5) * B.d, 1);
        Terrain(t.X, t.Y, t.Z, 0);
    }
    internal static Feat PlantAt(Band B, int f, int qx, int qz)
    {
        int px = qx * 4 + (int)Math.Floor(HH(f, qx, qz, 1) * 4), pz = qz * 4 + (int)Math.Floor(HH(f, qx, qz, 2) * 4), edge = WorldStructures.Reach + 4;
        if (px < edge || pz < edge || px >= B.cols - edge || pz >= B.cols - edge) return null;
        long key = ((long)(B.b * 6 + f) * 8388608 + qx + 8) * 8388608 + qz + 8;
        if (PLC.TryGetValue(key, out var F)) return F;
        F = null; if (PLC.Count > 30000) PLC.Clear();
        double u = HH(f, qx, qz, 3), v = HH(f, qx, qz, 4);
        ColT(B, f, px, pz);
        if (gI == 0 && double.IsNaN(Lakes.gLS) && WorldStructures.PlantsAt(gB, gH) is { } p && u < p.Cover) // (no trees in lakes, none on ice)
        {
            int i = 0; while (v >= p.Kinds[i].upTo) i++; var k = p.Kinds[i].kind; int gy = GyOf(B, gH); bool sea = gH < 0;
            if (gy >= 0 && (k.On == null || k.On[gT]))
            {
                var s = k.Pick(HH(f, px, pz, 100), HH(f, px, pz, 101)); int y = gy + 1, top = sea ? gy + (int)Math.Floor(-gH) - 1 : int.MaxValue; // (under water never taller than the water over it: nothing breaks the surface)
                if (top >= y) { F = new Feat { x = px, y = y, z = pz, L = s.L, a = px + s.X0, b = px + s.X1, c = pz + s.Z0, e = pz + s.Z1, g = y, h = Math.Min(y + s.Top, top), uw = sea }; if (F.h >= B.rows) F = null; }
            }
        }
        PLC[key] = F; return F;
    }


    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)] internal static List<Feat> FeatsR(Band B, int f, int xa, int za, int xb, int zb, int ya, int yb)
    {
        var o = new List<Feat>(); int reach = WorldStructures.Reach;
        bool Ht(Feat F) => F.a <= xb && F.b >= xa && F.c <= zb && F.e >= za && F.g <= yb && F.h >= ya;
        for (int qz = (int)Math.Floor((za - reach) / 4.0); qz <= (int)Math.Floor((zb + reach) / 4.0); qz++)
            for (int qx = (int)Math.Floor((xa - reach) / 4.0); qx <= (int)Math.Floor((xb + reach) / 4.0); qx++)
            { var F = PlantAt(B, f, qx, qz); if (F != null && Ht(F)) o.Add(F); }
        for (int qz = (int)Math.Floor((za - 110) / 96.0); qz <= (int)Math.Floor((zb + 110) / 96.0); qz++)
            for (int qx = (int)Math.Floor((xa - 110) / 96.0); qx <= (int)Math.Floor((xb + 110) / 96.0); qx++)
            {
                if (StructAt(B, f, qx, qz) is not { } F) continue; if (F.a <= xb + reach && F.b >= xa - reach && F.c <= zb + reach && F.e >= za - reach) for (int i = o.Count - 1; i >= 0; i--) if (!o[i].st && F.on.Contains((o[i].x, o[i].z))) o.RemoveAt(i); // (no tree where something was built)
                if (Ht(F)) o.Add(F);
            }
        return o;
    }
    // trees & structures belong to the band that holds their ground; anything that would cross the band's bottom or top is not generated
    internal static List<Feat> Feats(Chunk ch, Band B, int f)
    {
        int x0 = ch.cx * CS, z0 = ch.cz * CS, y0 = ch.cy * CS;
        return FeatsR(B, f, x0, z0, x0 + CS - 1, z0 + CS - 1, y0, y0 + CS - 1);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)] internal static void ApplyFeats(Chunk ch, ushort[] d, List<Feat> fl)
    {
        int x0 = ch.cx * CS, z0 = ch.cz * CS, y0 = ch.cy * CS;
        foreach (var F in fl)
        {
            var L = F.L; int fx = F.x - x0, fz = F.z - z0, fy = F.y - y0, high = Math.Min(CS, F.h - y0 + 1);
            for (int i = 0; i < L.Length; i += 4)
            {
                int x = fx + L[i], z = fz + L[i + 1], y = L[i + 2] + fy;
                if (x < 0 || x >= CS || z < 0 || z >= CS || y < 0 || y >= high) continue;
                int j = x + CS * (z + CS * y), v = L[i + 3], id = v & 0xFFFF;
                if (!F.st) { int c = d[j]; if (ATT[id] != 0 ? c != 0 : !(c == 0 || LEAFS[c] || (F.uw && c == Water))) continue; }
                d[j] = (ushort)id; BlockStates.Store(ch, j, v >>> 16);
            }
        }
    }
}
