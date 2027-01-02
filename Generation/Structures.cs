namespace CubePlanet;

/// <summary>Villages, ruins, wrecks: what somebody once built, out of the files in Assets/structures (<see cref="WorldStructures"/>). One at most on every 96 x 96 blocks; here it is fitted to the ground: how level it is, what goes under it, a village's plan and its paths.</summary>
public static class Structures
{
    /// <summary>The ground round an anchor column, looked at once.</summary>
    sealed class Land
    {
        readonly Dictionary<(int, int), (int y, double h)> seen = new(); public Band B; public int F, Px, Pz;
        public (int y, double h) At(int x, int z) { if (!seen.TryGetValue((x, z), out var v)) { ColT(B, F, Px + x, Pz + z); seen[(x, z)] = v = (GyOf(B, gH), gH); } return v; }
        /// <summary>The highest and lowest ground of a place by its corners and its middle; false: some of it lies too high or too low, or it is too uneven.</summary>
        public bool Level(int x0, int z0, int x1, int z1, int most, bool sea, out int hi, out int lo)
        {
            lo = int.MaxValue; hi = int.MinValue; foreach (var (x, z) in new[] { (x0, z0), (x1, z0), (x0, z1), (x1, z1), ((x0 + x1) >> 1, (z0 + z1) >> 1) }) { var g = At(x, z); if (sea ? g.h > -3 : g.h < 1) return false; lo = Math.Min(lo, g.y); hi = Math.Max(hi, g.y); } return hi - lo <= most;
        }
    }

    /// <summary>One file stood up at (x, z), its lowest layer at y: what goes under it down to the ground, the air in its box, its blocks.</summary>
    static void Stand(Sb S, Land G, WorldStructures.Shape s, int x, int y, int z, int foundation, bool air)
    {
        for (int a = s.FX0 - 1; a <= s.FX1 + 1; a++) for (int c = s.FZ0 - 1; c <= s.FZ1 + 1; c++) S.On.Add((x + a, z + c)); var foot = s.Foot; for (int i = 0; i < foot.Length; i += 3) { int v = foundation > 0 ? foundation : foot[i + 2], low = G.At(x + foot[i], z + foot[i + 1]).y; if (LIQ[v & 0xFFFF]) { v = Dirt; low = Math.Min(low, y - 1); } for (int k = low; k < y; k++) S.Put(x + foot[i], k, z + foot[i + 1], v); } // (water has a bottom: over a cave it hung in the air)
        if (air) for (int k = 1; k <= s.Top; k++) for (int a = s.X0; a <= s.X1; a++) for (int c = s.Z0; c <= s.Z1; c++) S.Put(x + a, y + k, z + c, 0);
        for (int i = 0; i < s.L.Length; i += 4) S.Put(x + s.L[i], y + s.L[i + 2], z + s.L[i + 1], s.L[i + 3]);
    }

    static Sb Build(WorldStructures.Place p, Band B, int f, int px, int pz, int biome)
    {
        var S = new Sb(); int q = 0; double Rn() => HH(f, px, pz, 200 + q++); var G = new Land { B = B, F = f, Px = px, Pz = pz }; int way = p.Local ? WorldStructures.LocalIn(biome) : -1;
        if (p.Village != null) return Village(p, p.Village, S, G, way, Rn) ? S : null;
        var s = p.From.Pick(Rn(), Rn()).In(way); if (!G.Level(s.FX0, s.FZ0, s.FX1, s.FZ1, p.Level, p.Sea, out int hi, out int lo)) return null;
        Stand(S, G, s, 0, p.Sea ? lo + 1 : hi, 0, p.Foundation, !p.Sea); return S;
    }
    /// <summary>A village: its middle, the buildings round it with their fronts toward it, a path to each.</summary>
    static bool Village(WorldStructures.Place p, WorldStructures.Village v, Sb S, Land G, int way, Func<double> Rn)
    {
        var mid = v.Middle.Pick(Rn(), Rn()).In(way); Stand(S, G, mid, 0, G.At(0, 0).y, 0, p.Foundation, true); var taken = new List<(int x0, int z0, int x1, int z1)> { (mid.FX0, mid.FZ0, mid.FX1, mid.FZ1) }; var doors = new List<(int x, int z)>();
        bool InMiddle(int x, int z) => x >= mid.FX0 && x <= mid.FX1 && z >= mid.FZ0 && z <= mid.FZ1; int many = v.Least + (int)(Rn() * (v.Most - v.Least + 1));
        for (int i = 0; i < many * 2 && doors.Count < many; i++)
        {
            double ang = (double)i / many * 6.283 + Rn() * .5, far = v.Near + Rn() * (v.Far - v.Near), which = Rn(); int hx = (int)M.JsRound(Math.Cos(ang) * far), hz = (int)M.JsRound(Math.Sin(ang) * far);
            int dx = Math.Abs(hx) > Math.Abs(hz) ? (hx > 0 ? -1 : 1) : 0, dz = dx != 0 ? 0 : (hz > 0 ? -1 : 1), turn = dz > 0 ? 0 : dx < 0 ? 1 : dz < 0 ? 2 : 3; // (a file's front is its south side)
            var s = v.Buildings[doors.Count % v.Buildings.Length].Pick(which, turn / 4.0).In(way); int x0 = hx + s.FX0, x1 = hx + s.FX1, z0 = hz + s.FZ0, z1 = hz + s.FZ1;
            if (taken.Any(o => x0 - 2 <= o.x1 && x1 + 2 >= o.x0 && z0 - 2 <= o.z1 && z1 + 2 >= o.z0) || !G.Level(x0, z0, x1, z1, p.Level, false, out int hi, out _)) continue;
            Stand(S, G, s, hx, hi, hz, p.Foundation, true); taken.Add((x0, z0, x1, z1)); doors.Add((dx > 0 ? x1 + 1 : dx < 0 ? x0 - 1 : (x0 + x1) >> 1, dz > 0 ? z1 + 1 : dz < 0 ? z0 - 1 : (z0 + z1) >> 1));
        }
        int path = WorldStructures.Swap(way, v.Path); foreach (var (fx, fz) in doors)
        {   // along x until it is level with the middle, then along z: on the ground, as it goes up and down
            int x = fx, z = fz; while (!InMiddle(x, z))
            {
                if (!taken.Any(o => x >= o.x0 && x <= o.x1 && z >= o.z0 && z <= o.z1) && G.At(x, z) is { h: >= 1 } g) { S.On.Add((x, z)); S.Put(x, g.y, z, path); for (int k = 1; k <= 2; k++) S.Put(x, g.y + k, z, 0); }
                if (x != 0 && !(x >= mid.FX0 && x <= mid.FX1 && z == 0)) x -= Math.Sign(x); else if (z != 0) z -= Math.Sign(z); else break;
            }
        }
        return doors.Count >= 2;
    }

    internal static Feat StructAt(Band B, int f, int qx, int qz)
    {
        int px = qx * 96 + 20 + (int)Math.Floor(HH(f, qx, qz, 11) * 56), pz = qz * 96 + 20 + (int)Math.Floor(HH(f, qx, qz, 12) * 56);
        if (px < 44 || pz < 44 || px >= B.cols - 44 || pz >= B.cols - 44 || !Planet.Life) return null; // (nobody ever built where nothing lives)
        long key = ((long)(B.b * 6 + f) * 8388608 + qx + 8) * 8388608 + qz + 8;
        if (STC.TryGetValue(key, out var F)) return F;
        F = null; if (STC.Count > 3000) STC.Clear();
        ColT(B, f, px, pz); int b = gB; double H = gH, u = HH(f, qx, qz, 13); WorldStructures.Place p = null;
        if (b < WorldStructures.PlacesIn.Length && WorldStructures.PlacesIn[b] is { } l) foreach (var (upTo, one) in l) if (u < upTo) { if (H >= one.Lo && H <= one.Hi) p = one; break; }
        for (int i = 0; i < 9 && p != null; i++) { ColT(B, f, px + (i % 3 - 1) * 9, pz + (i / 3 - 1) * 9); if (!double.IsNaN(Lakes.gLS)) p = null; } // (nothing built stands in a lake)
        if (p != null && Build(p, B, f, px, pz, b) is { L.Count: > 0 } S)
        {
            var m = S.m; F = new Feat { x = px, z = pz, L = S.L.ToArray(), a = px + m[0], b = px + m[1], c = pz + m[2], e = pz + m[3], g = m[4], h = m[5], st = true, what = (p.From ?? p.Village.Middle).Name, on = S.On.Select(q => (px + q.x, pz + q.z)).ToHashSet() }; if (F.g < 0 || F.h >= B.rows || F.a < 0 || F.c < 0 || F.b >= B.cols || F.e >= B.cols) F = null;
        }
        STC[key] = F; return F;
    }
}
