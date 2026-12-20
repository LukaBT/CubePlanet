namespace CubePlanet;

/// <summary>
/// A loose moon (<see cref="MoonShape.Rock"/>: under 200 m in radius): a rock of plain cubes. Too small for the planets' round chunks, so it is a body of blocks as a vessel is
/// (<see cref="Vessel.Rock"/>), lying still in the middle of its own world (<see cref="World.Rock"/>): what works aboard a vessel works on it and in it: building, machines, sealed
/// rooms, power, ships touching down on it.
/// <para><b>Shape</b>: the same ground its picture in the sky is drawn from (<see cref="PlanetTerrain"/>'s lumpy moons), taken once as a map of how far out it goes in every direction.
/// <b>Size</b>: up to 33 million blocks. Chunks nobody changed are <see cref="VesselChunk.Natural"/>: worked out from the map when something first looks into them (the inside, when one
/// digs there), never saved, and passed over by all that looks for machines, lamps or water (<see cref="Vessel.Made"/>).</para>
/// <para><b>Ores</b>: no air or water ever sorted what it is made of, so metals lie in it from just under the dust, several times as thick as in a planet's crust.</para>
/// </summary>
public sealed class LooseMoon
{
    /// <summary>Its vessel's number, out of the way of every ship's (those of a world count from 1 or from a million).</summary>
    public const int Id = 900_000;
    readonly int n; readonly float[] far; readonly ushort[] top, under; readonly byte[] deep; readonly int seed; readonly bool icy;
    public readonly double Most, Least; public readonly PlanetDef Def;

    /// <summary>From the generator, set up for this moon (World.InitWorldData), whose heights count from World.R.</summary>
    public LooseMoon(PlanetDef d)
    {
        if (World.TerrainV >= 5) { (mine, places) = OreRules.Loose(d); mineAll = Math.Max(1, mine.Sum(o => o.often)); }
        Def = d; seed = d.Seed; icy = d.Kind == PlanetKind.Ice; n = Math.Clamp((int)(d.GameRadius * 2.2), 48, 480); int m = n + 1; far = new float[6 * m * m]; top = new ushort[far.Length]; under = new ushort[far.Length]; deep = new byte[far.Length]; double lw = d.GameRadius * 1.5 / n, r0 = World.R;
        Parallel.For(0, 6 * m, q =>
        {
            int f = q / m, i = q % m; for (int j = 0; j < m; j++)
            {
                V3 u = M.Nrm(GpA(f, -Math.PI / 4 + i * Math.PI / 2 / n, -Math.PI / 4 + j * Math.PI / 2 / n, 1)); TerrainGen.Terrain(u.X, u.Y, u.Z, lw); int k = (f * m + i) * m + j; far[k] = (float)(r0 + TerrainGen.gH); top[k] = (ushort)TerrainGen.gT; under[k] = (ushort)TerrainGen.gF; deep[k] = (byte)Math.Clamp(TerrainGen.gFD, 1, 30);
            }
        });
        Most = far.Max(); Least = far.Min();
    }
    int At(V3 p, out int f, out double a, out double b)
    {
        f = Cube.FaceOf(p.X, p.Y, p.Z); V3 N = Cube.N[f], U = Cube.U[f], V = Cube.V[f]; double pn = M.Dot(p, N); a = Math.Clamp((Math.Atan2(M.Dot(p, U), pn) + Math.PI / 4) / (Math.PI / 2) * n, 0, n - 1e-6); b = Math.Clamp((Math.Atan2(M.Dot(p, V), pn) + Math.PI / 4) / (Math.PI / 2) * n, 0, n - 1e-6); return (f * (n + 1) + (int)a) * (n + 1) + (int)b;
    }
    /// <summary>How far out the rock goes in the direction of p (m from its middle).</summary>
    public double Far(V3 p) { if (p.Len2 < 1) return Least; int k = At(p, out _, out double a, out double b); double x = a - (int)a, y = b - (int)b; int m = n + 1; return (far[k] * (1 - y) + far[k + 1] * y) * (1 - x) + (far[k + m] * (1 - y) + far[k + m + 1] * y) * x; }

    // ---------- blocks
    static uint Hash(int x, int y, int z, int s) { uint h = (uint)(x * 73856093 ^ y * 19349663 ^ z * 83492791 ^ s * 668265263); h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; h *= 3266489917u; return h ^ h >> 16; }
    /// <summary>Ores by how often: metals most, as in the iron and stony meteorites.</summary>
    static readonly (int id, int often)[] ores = { (Blocks.IronOre, 30), (Blocks.NickelOre, 22), (Blocks.CopperOre, 10), (Blocks.GoldOre, 8), (Blocks.TinOre, 7), (Blocks.ZincOre, 6), (Blocks.LeadOre, 5), (Blocks.RedstoneOre, 5), (Blocks.LapisOre, 3), (Blocks.DiamondOre, 4) }; static readonly int oftenAll = ores.Sum(o => o.often);
    /// <summary>This one's own (terrain version 5: by what it is made of).</summary>
    readonly (int id, int often)[] mine = ores; readonly int mineAll = oftenAll, places = 46;
    /// <summary>Veins: one round a place in most boxes of Box m, of 1 to 2.6 m in radius.</summary>
    const int Box = 7;
    struct Vein { public double X, Y, Z, R2; public ushort Id; }
    static int Div(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);
    /// <summary>The blocks of a chunk as it was before anybody came.</summary>
    internal void Fill(int cx, int cy, int cz, ushort[] d)
    {
        int x0 = cx * 16, y0 = cy * 16, z0 = cz * 16; var veins = new List<Vein>();
        for (int bx = Div(x0 - 3, Box); bx <= Div(x0 + 19, Box); bx++) for (int by = Div(y0 - 3, Box); by <= Div(y0 + 19, Box); by++) for (int bz = Div(z0 - 3, Box); bz <= Div(z0 + 19, Box); bz++)
                {
                    uint h = Hash(bx, by, bz, seed); if (h % 100 >= places) continue; uint g = Hash(bx, by, bz, seed + 1), w = Hash(bx, by, bz, seed + 2); int pick = (int)(g % (uint)mineAll), id = 0; foreach (var (o, t) in mine) { if (pick < t) { id = o; break; } pick -= t; } double r = 1 + 1.6 * (w % 1000) / 1000.0 * (w / 1000 % 1000) / 1000.0;
                    veins.Add(new Vein { X = (bx + (h / 100 % 1000) / 1000.0) * Box, Y = (by + (g / 100 % 1000) / 1000.0) * Box, Z = (bz + (w / 7 % 1000) / 1000.0) * Box, R2 = r * r, Id = (ushort)id });
                }
        // (well inside, no need to ask how far out it goes)
        double mid = new V3(x0 + 8, y0 + 8, z0 + 8).Len; bool inner = mid + 14 < Least - 32; ushort rock = (ushort)(World.TerrainV >= 4 ? Strata.Upper : icy ? Blocks.PackedIce : Blocks.Stone);
        for (int i = 0; i < 4096; i++)
        {
            double x = x0 + (i & 15) + .5, y = y0 + (i >> 8) + .5, z = z0 + (i >> 4 & 15) + .5; int id = rock; double down = 99;
            if (!inner) { double r = Math.Sqrt(x * x + y * y + z * z); if (r > Most) continue; V3 p = new(x, y, z); down = Far(p) - r; if (down < 0) continue; if (down < 31) { int k = At(p, out _, out _, out _); if (down < 1) id = top[k]; else if (down < deep[k] + 1) id = under[k]; } }
            if (down > 2) foreach (var v in veins) { double ax = x - v.X, ay = y - v.Y, az = z - v.Z; if (ax * ax + ay * ay + az * az < v.R2) { id = v.Id; break; } }
            d[i] = (ushort)id;
        }
    }

    /// <summary>The moon as a body of blocks, at rest, its middle in the middle of the world.</summary>
    public Vessel Make()
    {
        var v = new Vessel { Id = Id, Name = Def.Name, Rock = this, Sas = false }; int c = (int)Math.Ceiling(Most / 16) + 1; var made = new System.Collections.Concurrent.ConcurrentBag<VesselChunk>();
        Parallel.For(-c, c, cy =>
        {
            for (int cz = -c; cz < c; cz++) for (int cx = -c; cx < c; cx++)
                {
                    double mid = new V3(cx * 16 + 8, cy * 16 + 8, cz * 16 + 8).Len; if (mid - 14 > Most) continue; bool full = mid + 14 < Least; if (!full)
                    {   // (by its corners and middle: the rock has no overhangs, and nothing on it is as steep as to change that in half a chunk but at its edge, which is looked at)
                        bool all = true; for (int q = 0; q < 27 && all; q++) { V3 p = new(cx * 16 + (q % 3) * 8, cy * 16 + (q / 3 % 3) * 8, cz * 16 + (q / 9) * 8); all = p.Len < Far(p) - 6; } full = all;
                    }
                    var ch = new VesselChunk(this, cx, cy, cz, full); if (!full) { int k = 0; foreach (ushort id in ch.Ids) if (id != 0) k++; if (k == 0) continue; ch.Count = k; } made.Add(ch);
                }
        });
        v.Grown(made, (int)Math.Ceiling(Most)); return v;
    }
    /// <summary>Is a cell out in the open over the rock, a little way up?</summary>
    public bool Over(int x, int y, int z) { V3 p = new(x + .5, y + .5, z + .5); double r = p.Len; return r > Least + 4 && (r > Most + 4 || r > Far(p) + 4); }

    /// <summary>The flattest place for a ship to stand, near the direction u: on one of the six sides its cubes lie level to, what was built on it counted as ground. Its middle, its
    /// way up; null: none flat enough.</summary>
    public (V3 top, V3 up)? Flat(Vessel moon, V3 u, Vessel ship)
    {
        const int Wide = 44, Foot = 6; (V3, V3)? best = null; double least = 1e9; int from = (int)Most + 40, side = 2 * (Wide + Foot) + 1; var h = new int[side * side];
        for (int k = 0; k < 6; k++)
        {
            V3 up = new(Cube.DX[k], Cube.DY[k], Cube.DZ[k]), a = new(up.Y != 0 ? 1 : 0, up.X != 0 ? 1 : up.Z != 0 ? 1 : 0, 0), b = M.Cross(up, a); if (M.Dot(up, u) < -.3) continue; int sign = k % 2 == 0 ? 1 : -1;
            Parallel.For(0, side, i => { for (int j = 0; j < side; j++) { V3 p = a * (i - Wide - Foot) + b * (j - Wide - Foot); int t = from; for (; t > 0; t--) { V3 q = p + up * t; if (moon.Get((int)q.X - (sign < 0 && up.X != 0 ? 1 : 0), (int)q.Y - (sign < 0 && up.Y != 0 ? 1 : 0), (int)q.Z - (sign < 0 && up.Z != 0 ? 1 : 0)) != 0) break; } h[i * side + j] = t; } });
            for (int i = Foot; i < side - Foot; i += 2) for (int j = Foot; j < side - Foot; j += 2)
                {
                    int lo = int.MaxValue, hi = 0; for (int x = -Foot; x <= Foot; x += 2) for (int y = -Foot; y <= Foot; y += 2) { int t = h[(i + x) * side + j + y]; lo = Math.Min(lo, t); hi = Math.Max(hi, t); } if (hi - lo > 4 || lo < Least * .4) continue;
                    V3 top = a * (i - Wide - Foot + .5) + b * (j - Wide - Foot + .5) + up * (hi + 1); double cost = (hi - lo) * 3 + Math.Acos(Math.Clamp(M.Dot(M.Nrm(top), u), -1, 1)) * 2; if (cost < least) { least = cost; best = (top, up); }
                }
        }
        return best;
    }
    /// <summary>The loose moon of this world (null: none).</summary>
    public static Vessel Here => World.Rock ? Vessels.ById(Id) : null;
    /// <summary>A place to begin: over the side its planet stands above, where the sun shines if it can.</summary>
    public (V3 at, V3 up) Begin() { V3 u = M.Nrm(new V3(.45, .35, 1)), s = Sky.SUN; if (M.Dot(u, s) < .2) u = M.Nrm(u + s * .8); return (u * (Far(u) + 2.5), u); }
}
