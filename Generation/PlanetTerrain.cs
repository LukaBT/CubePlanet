using System.Runtime.CompilerServices;

namespace CubePlanet;

/// <summary>
/// The ground of a planet from what it is (<see cref="PlanetDef"/>): its relief from its plates (<see cref="Plates"/>), continents with
/// shelves and sea floors, mountain belts with ridges and valleys as water cuts them, volcanoes, craters where nothing wears them down, rivers
/// (<see cref="Rivers"/>); then its climate (warm by latitude and height, wet by the belts of rain and dryness and by how far the sea is), and by that its
/// surface. Results go in <see cref="TerrainGen"/>'s slots, as the older versions' do. Heights are life-size ones x <see cref="PlanetDef.High"/>.
/// </summary>
public static class PlanetTerrain
{
    static PlanetDef P; static PlanetLook look; static bool sea, life, plates; static double hm, hv, abyss, shelf, landH, rel, bias, lift, mean, spread, lapse, craters, ridgeL, small; public static double Top, Low;
    // moons: how lumpy, the mean radius, its axes and great hollows; kneaded into volcanoes; a skin of ice, how dirty, cracked
    static bool moon, hot, icy; static double lump, mid, axA, axB, axC, dirt, cracks; static (V3 at, double r, double deep)[] pits = Array.Empty<(V3, double, double)>();
    // the ground follows what the body is made of (Composition); seas of methane; the cold at which carbon dioxide and nitrogen lie frozen (K)
    /// <summary>How thick a frozen sea's ice is, in blocks for each e-fold it is colder on top than where it melts: ice lets 567 W/m ln(T under / T over) through, and that is what comes up from
    /// within (<see cref="PlanetDef.Within"/>). Only where the sea is frozen all over: open water anywhere carries its warmth under the ice (a block thick then).</summary>
    static double iceDeep;
    /// <summary>Is there a sea shut in under its ice (<see cref="PlanetDef.Buried"/>)?</summary>
    public static bool Ocean => ocean; static bool ocean; static double shell, floor, onTop;
    /// <summary>The ice over a sea at u (m; 0: none to speak of), from where to where (heights against the ground's level), and the sea's floor: one shut in, or one frozen all over.</summary>
    public static double IceOver(V3 u, out double from, out double to, out double bottom)
    {
        from = to = bottom = 0; if (!Ocean && !(sea && iceDeep > 0)) return 0; TerrainGen.Terrain(u.X, u.Y, u.Z, 0); double H = gH; int ice = gI;
        if (Ocean) { Under(u, H, out to, out bottom); from = H; } else { if (H >= 0) return 0; to = Math.Max(H, -ice); bottom = H; } return from - to;
    }
    static V3 lookedAt; static double topThere;
    /// <summary>Is p in a sea shut in under the ice, or under it? (Asked each frame: looked up anew every few metres.)</summary>
    public static bool Inside(V3 p)
    {
        if (!Ocean || p.Len > R - 24) return false; if ((p - lookedAt).Len > 6) { IceOver(M.Nrm(p), out _, out topThere, out _); lookedAt = p; } return p.Len - R < topThere;
    }
    /// <summary>How high (m from the middle) the ice over that sea begins near p, in it.</summary>
    public static double Roof(V3 p) => Inside(p) ? R + topThere : double.PositiveInfinity;
    /// <summary>No higher than this does that sea stand near u: without looking at the ground there (Columns.Nothing asks for every chunk under one's feet).</summary>
    public static double Highest(V3 u)
    {
        double warm = Math.Clamp(mean + 273.15 + spread * .25 + 12, 15, 265), thick = shell * Math.Log(273.15 / warm) / onTop * .88; if (cracks > 0) thick *= .65; if (blows == GeyserKind.Water && VentsBy(u) is { } l) foreach (int i in l) if ((Vents[i] - u).Len * R < 170) { thick *= .25; break; } return -Math.Max(thick, 24);
    }
    /// <summary>The top and the floor of that sea under u, whose ground is at H (heights against the ground's level): the ice is thicker where it is colder, thinner under the long cracks, and
    /// under a geyser the water stands high in it: there one drills.</summary>
    public static void Under(V3 u, double H, out double top, out double bottom)
    {
        double x = u.X * R, y = u.Y * R, z = u.Z * R, K = Math.Clamp(Warmth(u, Math.Max(0, H), 0) + 273.15, 15, 265), thick = shell * Math.Log(273.15 / K) / onTop * (1 + .1 * Fb(x, y, z, Math.Max(200, R * .02), 3, 46, 0));
        if (cracks > 0) thick *= 1 - .35 * M.Sm(.1, .6, Crack(x, y, z, 0)); if (blows == GeyserKind.Water && VentNear(u, out double d) >= 0) thick *= 1 - .75 * Math.Exp(-d * d / 1600);
        top = Math.Min(H, 0) - Math.Max(thick, 24); bottom = Math.Min(top - 12, -floor + Fb(x, y, z, Math.Max(300, R * .03), 4, 47, 0) * Math.Min(300, (floor - shell) * .25));
    }
    static bool haze; static Composition.CrustKind crust; static double dryIce; const double Nitrogen = 42;
    /// <summary>Is there water (or methane) to make rivers and lakes of?</summary>
    public static bool Wet => sea && (look == PlanetLook.Temperate || haze) && !plain; static bool plain;
    /// <summary>Where geysers blow (PlanetDef.Vents): the way to each from the middle. <see cref="Geysers"/> makes them blow.</summary>
    public static V3[] Vents = Array.Empty<V3>(); static List<int>[] ventAt; static GeyserKind blows;
    struct Cone { public V3 At; public double R, H, Calm; }
    static Cone[] cones = Array.Empty<Cone>(); static List<int>[] coneAt; const int CG = 24;

    /// <summary>Everything about the planet that its columns are made from: the plates, how high the sea stands, volcanoes, rivers.</summary>
    public static void Make(PlanetDef p, bool map = false)
    {
        plain = map; // (for its picture in another world's sky: without rivers)
        haze = p.Lakes > 0; crust = Composition.Of(p).Kind; { var air = Atmosphere.Of(p); dryIce = air.Bar > 1e-4 ? Frost.DryIceAt(Math.Max(1e-9, air.Bar * air.Make[Substance.CO2])) : 80; if (air.Bar > 1e-4 && air.Make[Substance.CO2] <= 0) dryIce = 0; }
        P = p; look = p.Look; sea = p.Sea > 0 || haze; life = p.Life; plates = p.Plates; double v = p.High; hm = Math.Max(24, p.Mountains * v); hv = p.Volcanoes * v; abyss = Math.Max(20, 4300 * v * Math.Clamp(Math.Sqrt(Math.Max(p.Water, .2)), .5, 2.5)); shelf = Math.Max(5, 140 * v); landH = hm * .085; rel = hm / 1920; small = Math.Min(1, R / 60000);
        mean = p.Temp - 273.15; spread = p.Spread; lapse = 6.5 / 1000 * Math.Min(1.4, p.Gravity / PlanetBody.G0) / v; craters = p.Craters; ridgeL = Math.Max(260, hm * 2.8); Plates.Make(p.Seed, plates); Rivers.Clear(); cones = Array.Empty<Cone>(); coneAt = null;
        iceDeep = p.Sea > 0 ? 567 / p.Within * v * M.Sm(-11, -25, p.Temp - 273.15 + p.Spread * .25) : 0;
        moon = p.Small; lump = p.Lump; hot = moon && p.Volcanic && look != PlanetLook.Lava; icy = moon && (p.Kind == PlanetKind.Ice || p.Temp < 180 && p.Kneaded is > .02 and <= .3); cracks = icy && (p.Kneaded > .02 || p.Cracked) ? 1 : 0; pits = Array.Empty<(V3, double, double)>(); Vents = Array.Empty<V3>(); ventAt = null; blows = p.Vents; if (blows != GeyserKind.None) Mouths(p);
        if (moon) { hm = Math.Max(6, p.Mountains * v); abyss = Math.Min(abyss, hm * .5); rel = Math.Max(hm, 24) / 1920; dirt = new Random(p.Seed ^ 0xD127).NextDouble() * .6 - (cracks > 0 ? .5 : .3); }
        { var (ice, water) = p.Buried; ocean = water > 0; lookedAt = default; shell = ice; floor = ice + water; onTop = Math.Log(273.15 / Math.Min(p.Temp, 270)); }
        if (lump > 0) { Lumps(p); return; }
        // how high the sea stands: so much of the planet under it as it has water for
        const int n = 6000; var l = new double[n]; double ga = PI * (3 - Math.Sqrt(5)); V3 Dir(int i) { double y = 1 - 2 * (i + .5) / n, q = Math.Sqrt(1 - y * y); return new V3(q * Math.Cos(ga * i), y, q * Math.Sin(ga * i)); }
        bias = 0; Parallel.For(0, n, i => l[i] = Crust(Dir(i), R * .01, out _)); Array.Sort(l); bias = l[(int)Math.Clamp((haze ? p.Lakes : sea ? p.Sea : .55) * n, 0, n - 1)];
        lift = sea ? 0 : 4 + abyss * .34 + (craters > 0 ? hm * .2 : 0); // (dry: its low plains are its lowest ground, over the level water would have)
        Volcanoes(p, Dir);
        Top = Math.Ceiling(Math.Max(hm, hv) * 1.04 + lift + 40); Low = sea ? -Math.Ceiling(abyss * 2.7) : 0;
        if (Wet) Rivers.Build((u, lw) => { double h = Ground(u, lw, out var g); return (h, Rain(u, h, g.l, lw)); });
    }
    /// <summary>Where the geysers are: along the cracks of a skin of ice, anywhere on a frozen nitrogen world, on Io and on a comet.</summary>
    static void Mouths(PlanetDef p)
    {
        var r = new Random(p.Seed ^ 0x6E75); int want = blows switch { GeyserKind.Water => 110, GeyserKind.Nitrogen => 70, GeyserKind.Sulphur => 60, _ => 12 }; var l = new List<V3>(); double apart = Math.Min(.12, 60 / R);
        for (int i = 0; i < 60000 && l.Count < want; i++)
        {
            double y = r.NextDouble() * 2 - 1, a = r.NextDouble() * 2 * PI, q = Math.Sqrt(1 - y * y); V3 u = new(q * Math.Cos(a), y, q * Math.Sin(a)); if (blows == GeyserKind.Water && Crack(u.X * R, u.Y * R, u.Z * R, 0) < .8 || l.Any(o => (o - u).Len < apart)) continue; l.Add(u);
        }
        Vents = l.ToArray(); ventAt = new List<int>[6 * CG * CG]; double a0 = PI / 2 / CG, far = VentWide * 1.5 / R + a0;
        for (int f = 0; f < 6; f++) for (int i = 0; i < CG; i++) for (int j = 0; j < CG; j++) { V3 c = GpA(f, -PI / 4 + (i + .5) * a0, -PI / 4 + (j + .5) * a0, 1); for (int q = 0; q < Vents.Length; q++) if ((Vents[q] - c).Len < far) (ventAt[(f * CG + i) * CG + j] ??= new()).Add(q); }
    }
    /// <summary>How far fresh snow lies round a geyser (m).</summary>
    const double VentWide = 70;
    static List<int> VentsBy(V3 u) { int f = FaceOf(u.X, u.Y, u.Z); double pn = M.Dot(u, Cube.N[f]), a0 = PI / 2 / CG; return ventAt[(f * CG + Math.Clamp((int)((Math.Atan2(M.Dot(u, Cube.U[f]), pn) + PI / 4) / a0), 0, CG - 1)) * CG + Math.Clamp((int)((Math.Atan2(M.Dot(u, Cube.V[f]), pn) + PI / 4) / a0), 0, CG - 1)]; }
    /// <summary>The geyser nearest to u, if one is near (-1: none), and how far (m along the ground).</summary>
    public static int VentNear(V3 u, out double d)
    {
        d = 1e9; int best = -1; if (ventAt == null || VentsBy(u) is not { } l) return -1; foreach (int i in l) { double q = (Vents[i] - u).Len * R; if (q < d) { d = q; best = i; } } return best;
    }
    /// <summary>How wide the columns are at this world's ground (m): 1 to 2, by its band.</summary>
    static double Cell => PI / 2 * R / (((long)FC0 << bandOf(R)) * CS);
    /// <summary>Round a geyser's mouth: a low cone of what it threw out, fresh over everything else.</summary>
    static void Mouth(V3 u, double x, double y, double z, double lw, ref double H)
    {
        if (VentNear(u, out double d) < 0 || d > VentWide) return; H += 4.5 * Math.Exp(-d * d / 110) + 1.5 * Math.Exp(-d * d / 900);
        if (d < .8 * Cell) { gB = 51; gT = GeyserVent; gF = PackedIce; gFD = 12; return; } if (d > VentWide * (.62 + .5 * Fb(x, y, z, 24, 3, 32, lw))) return; gB = 51;
        gT = blows switch { GeyserKind.Sulphur => SulphurFrost, GeyserKind.Nitrogen => Fb(x, y, z, 14, 2, 33, lw) > .12 ? Tholin : NitrogenIce, GeyserKind.Comet => d < 20 ? DryIce : Snow, _ => Snow }; if (d < 12) { gF = gT; gFD = 3; }
    }
    /// <summary>Is there one of the long cracks here (over .35: in it)?</summary>
    static double Crack(double x, double y, double z, double lw) => Math.Max(1 - Math.Abs(Fb(x, y, z, R * .3, 3, 36, lw)) * 32, 1 - Math.Abs(Fb(x, y, z, R * .13, 3, 37, lw)) * 48);
    /// <summary>A moon too small to pull itself round: longest towards its planet, shortest along its axis (so the tides turn it), lumps, up to three hollows
    /// nearly as wide as it is where something almost broke it.</summary>
    static void Lumps(PlanetDef p)
    {
        var r = new Random(p.Seed ^ 0x10C7); mid = p.GameRadius; axA = 1 + lump * (.1 + .1 * r.NextDouble()); axB = 1 - lump * .05 * r.NextDouble(); axC = 1 - lump * (.07 + .09 * r.NextDouble()); bias = lift = Low = 0;
        pits = new (V3, double, double)[r.Next(1, 4)]; for (int i = 0; i < pits.Length; i++) { double y = r.NextDouble() * 1.6 - .8, a = r.NextDouble() * 2 * PI, q = Math.Sqrt(1 - y * y), w = (.46 - .1 * i) * (.75 + .5 * r.NextDouble()); pits[i] = (new V3(q * Math.Cos(a), y, q * Math.Sin(a)), w, w * .2 * lump * mid); }
        Top = Math.Ceiling(mid * (1 + .34 * lump) - R + hm + 20);
    }
    static double Lumpy(V3 u, double lw, out Lay g)
    {
        g = default; double x = u.X * R, y = u.Y * R, z = u.Z * R, H = mid / Math.Sqrt(u.Z * u.Z / (axA * axA) + u.X * u.X / (axB * axB) + u.Y * u.Y / (axC * axC)) - R;
        H += Fb(x, y, z, mid * .8, 3, 1, lw) * mid * .2 * lump + Fb(x, y, z, mid * .17, 5, 2, lw) * hm * .9 + Fb(x, y, z, 30, 3, 12, lw) * 1.6;
        foreach (var (at, r, deep) in pits) { double d = (u - at).Len / r; if (d > 2) continue; d *= 1 + .12 * Fb(x, y, z, mid * .3, 3, 5, lw); if (d < 1) { H += (d * d - 1) * deep; g.crater = .5; } H += deep * .22 * Math.Exp(-Math.Pow((d - 1) / .2, 2)); }
        Craters(u, x, y, z, lw, ref H, ref g); double s = Math.Max(1.5, mid * .015); H = H > s * 30 ? H : s * Math.Log(1 + Math.Exp(H / s)); return Math.Min(H + 2, Top - 2);
    }
    static void Volcanoes(PlanetDef p, Func<int, V3> dir)
    {
        if (hv <= 0) return; var r = new Random(p.Seed ^ 0x5EED); var l = new List<Cone>(); V3 Any() { double y = r.NextDouble() * 2 - 1, a = r.NextDouble() * 2 * PI, q = Math.Sqrt(1 - y * y); return new V3(q * Math.Cos(a), y, q * Math.Sin(a)); }
        double flat = plates ? 5.2 : 11; void Add(V3 at, double h, double calm) { at = M.Nrm(at); double rad = Math.Min(h * flat / R, .12); if (h > 8) l.Add(new Cone { At = at, R = rad, H = h, Calm = calm }); }
        if (plates)
        {   // over hot spots: a chain carried off by the plate, the older ones lower; and along trenches, a row of them on the side that stays up
            for (int k = 0; k < 14; k++) { V3 at = Any(), go = Plates.Drift(at); double h = hv * (.55 + .45 * r.NextDouble()), gap = h * flat / R * 1.25; if (go.Len > 1e-6) go = M.Nrm(go); else go = new(); for (int i = 0; i < 6; i++) { Add(at, (h + (sea ? Depth(at) : 0)) * Math.Pow(.78, i), i); at = M.Nrm(at + go * (gap * (.8 + .5 * r.NextDouble())) + Any() * gap * .25); } }
            for (int i = 0, got = 0; i < 24000 && got < 150; i++) { V3 at = Any(); Plates.At(at); if (Plates.Push < .16 || Plates.Push > .34 || Plates.Trench > .02) continue; got++; double d = sea ? Depth(at) : 0; Add(at, hv * (.22 + .45 * r.NextDouble() * r.NextDouble()) + d * .95, r.Next(3)); }
        }
        else { int k = look == PlanetLook.Lava ? 60 : hot ? 110 : 16; for (int i = 0; i < k; i++) Add(Any(), hv * Math.Pow(1 - i / (double)k, 1.6) * (.75 + .25 * r.NextDouble()), hot || look is PlanetLook.Lava or PlanetLook.Hothouse ? r.Next(2) : 3); }
        cones = l.ToArray(); coneAt = new List<int>[6 * CG * CG]; double a0 = PI / 2 / CG;
        for (int f = 0; f < 6; f++) for (int i = 0; i < CG; i++) for (int j = 0; j < CG; j++) { V3 c = GpA(f, -PI / 4 + (i + .5) * a0, -PI / 4 + (j + .5) * a0, 1); for (int q = 0; q < cones.Length; q++) if ((cones[q].At - c).Len < cones[q].R + a0) (coneAt[(f * CG + i) * CG + j] ??= new()).Add(q); }
    }
    /// <summary>How much of a mountain range is at u (0..1), and its ground (for pictures).</summary>
    public static (double uplift, double h) RangeAt(V3 u) { double h = Ground(u, 60, out var g); return (g.cone > 0 ? 0 : g.uplift, h); }
    static double Depth(V3 at) { double l = Crust(at, R * .01, out _) - bias; return l < 0 ? -Floor(-l) : 0; }

    /// <summary>How much of a continent is here (over <see cref="bias"/>: land), from the plates and the shapes on them; sets Plates' slots.</summary>
    static double Crust(V3 u, double lw, out V3 q)
    {
        double x = u.X * R, y = u.Y * R, z = u.Z * R, a = R * .42, b = R * .045;
        q = new V3(u.X + Fb(x, y, z, a, 2, 8, lw) * .34 + Fb(x, y, z, b, 4, 8, lw) * .045, u.Y + Fb(x, y, z, a, 2, 9, lw) * .34 + Fb(x, y, z, b, 4, 9, lw) * .045, u.Z + Fb(x, y, z, a, 2, 10, lw) * .34 + Fb(x, y, z, b, 4, 10, lw) * .045);
        Plates.At(q); double k = Fb(x, y, z, R * 1.05, 5, 0, lw) * 1.5 + Plates.Kont * .3; if (haze) k -= .75 * Math.Abs(u.Y * u.Y * u.Y); return k; // (methane rains out and stays near the poles, as on Titan)
    }
    /// <summary>The sea floor's depth so far (in crust) from the coast: a shelf, the slope down, the deep plain.</summary>
    static double Floor(double q) => -(shelf * Math.Min(1, q / .035) * (.35 + .65 * Math.Min(1, q / .035)) + (abyss - shelf) * M.Sm(.035, .13, q));

    struct Lay { public double l, uplift, steep, cone, calm, crater, crack; }
    /// <summary>Perlin noise and how it changes along x, y, z.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static double Noise3D(double x, double y, double z, out double dx, out double dy, out double dz)
    {
        int X = (int)Math.Floor(x), Y = (int)Math.Floor(y), Z = (int)Math.Floor(z); x -= X; y -= Y; z -= Z; X &= 255; Y &= 255; Z &= 255; var P = PERM;
        double u = x * x * x * (x * (x * 6 - 15) + 10), v = y * y * y * (y * (y * 6 - 15) + 10), w = z * z * z * (z * (z * 6 - 15) + 10), du = 30 * x * x * (x * (x - 2) + 1), dv = 30 * y * y * (y * (y - 2) + 1), dw = 30 * z * z * (z * (z - 2) + 1);
        int A = P[X] + Y, AA = P[A] + Z, AB = P[A + 1] + Z, B = P[X + 1] + Y, BA = P[B] + Z, BB = P[B + 1] + Z; double s = 0; dx = dy = dz = 0;
        for (int c = 0; c < 8; c++)
        {
            int i = c & 1, j = c >> 1 & 1, k = c >> 2; int h = (P[(i == 0 ? j == 0 ? AA : AB : j == 0 ? BA : BB) + k] & 15) * 3; double gx = G12[h], gy = G12[h + 1], gz = G12[h + 2], g = gx * (x - i) + gy * (y - j) + gz * (z - k);
            double wu = i == 0 ? 1 - u : u, wv = j == 0 ? 1 - v : v, ww = k == 0 ? 1 - w : w, W = wu * wv * ww; s += W * g; dx += W * gx + (i == 0 ? -du : du) * wv * ww * g; dy += W * gy + (j == 0 ? -dv : dv) * wu * ww * g; dz += W * gz + (k == 0 ? -dw : dw) * wu * wv * g;
        }
        return s;
    }
    static readonly double[] G12 = Grads(); static double[] Grads() { var g = new double[48]; for (int h = 0; h < 16; h++) { g[h * 3] = Grd(h, 1, 0, 0); g[h * 3 + 1] = Grd(h, 0, 1, 0); g[h * 3 + 2] = Grd(h, 0, 0, 1); } return g; }
    /// <summary>Mountains as water leaves them (0 to about 1): sharp ridges that branch, valleys that stay smooth (each finer ridge only as high as the one it is
    /// on); and how steep they are (per metre, for a height of 1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static double Ridges(V3 u, double x, double y, double z, double L, int oct, double lw, out double steep)
    {
        int m = NOct(oct, L, lw); double f = 1 / L, amp = 1, w = 1, s = 0, gx = 0, gy = 0, gz = 0;
        for (int i = 0; i < oct; i++)
        {
            if (i >= m) { s += amp * w * .3; amp *= .5; w *= .55; continue; }
            var o = OFF[(i * 5 + 4) % 48]; double n = Noise3D(x * f + o[0], y * f + o[1], z * f + o[2], out double dx, out double dy, out double dz), r = 1 - Math.Min(1, Math.Abs(n) * 1.75), r2 = r * r, k = -2 * r * 1.75 * Math.Sign(n) * f * amp * w;
            if (r <= 0) k = 0; s += amp * w * r2; gx += k * dx; gy += k * dy; gz += k * dz; w = Math.Min(1, r2 * 1.7); amp *= .5; f *= 2.04;
        }
        double up = gx * u.X + gy * u.Y + gz * u.Z; gx -= up * u.X; gy -= up * u.Y; gz -= up * u.Z; steep = Math.Sqrt(gx * gx + gy * gy + gz * gz) / 1.62; return s / 1.62;
    }
    /// <summary>The height (m over the sea's level) at u without its rivers.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static double Ground(V3 u, double lw, out Lay g)
    {
        if (lump > 0) return Lumpy(u, lw, out g);
        g = default; double x = u.X * R, y = u.Y * R, z = u.Z * R, l = Crust(u, lw, out _) - bias, push = Plates.Push, trench = Plates.Trench, pull = Plates.Pull, rift = Plates.Rift;
        double coast = Math.Exp(-l * l / .012); if (coast > .01) l += Fb(x, y, z, Math.Max(R * .02, 300), 6, 1, lw) * .085 * coast; g.l = l; double H;
        double rough = M.Sm(-.22, .3, Fb(x, y, z, Math.Max(R * .07, 900), 3, 2, lw));
        if (l < 0 && sea)
        {
            double q = -l; H = Floor(q); double deep = M.Sm(.03, .12, q); H += deep * (Fb(x, y, z, 2600 * small + 200, 4, 3, lw) * abyss * .16 + pull * abyss * .42 - M.Sm(.1, .55, trench) * abyss * 1.45); // (the ridges where plates part, the trenches where one goes under)
            H += Fb(x, y, z, 320, 3, 5, lw) * Math.Min(14, shelf * .5) * M.Sm(.002, .03, q); if (H > -.3) H = -.3;
        }
        else
        {
            double land = sea ? M.Sm(0, .05, l) : 1, inland = sea ? 1 - Math.Exp(-l * 6) : .5;
            // mountains: where plates push together, and worn ones where they once did; the rest low, with hills here and there
            double along = .62 + .9 * Fb(x, y, z, R * .06, 2, 6, lw), U = M.Sm(.06, .6, push * along * 1.35), old = M.Sm(.80, .97, Ridge(x, y, z, R * .55, 2, 7, lw)) * .42 * (.6 + .8 * rough); if (!plates) { U = 0; old = M.Sm(.1, .5, l) * .8 * rough + M.Sm(.86, .99, Ridge(x, y, z, R * .5, 2, 7, lw)) * .8; }
            U = (1 - (1 - U) * (1 - old)) * land;
            double hills = landH * .3 * (.25 + rough) / Math.Sqrt(Math.Max(rel, .05)) * Math.Min(1, Math.Sqrt(rel) + .35);
            double plateau = M.Sm(.02, .2, Fb(x, y, z, R * .2, 4, 29, lw)) * M.Sm(.05, .16, l + (sea ? 0 : .1)); // (uplands like Africa's)
            H = 1.2 * land + landH * inland * (.45 + 1.0 * rough + 1.35 * plateau) + Fb(x, y, z, Math.Min(1500, R * .12), 5, 11, lw) * hills * Math.Min(1, l * 14 + (sea ? 0 : 1)) * 1.5 + Fb(x, y, z, 170, 3, 12, lw) * 2.6 * Math.Min(1, l * 30 + (sea ? 0 : 1));
            if (U > .004)
            {
                double w = ridgeL * .3, e = Ridges(u, x + Fb(x, y, z, ridgeL * .9, 2, 13, lw) * w, y + Fb(x, y, z, ridgeL * .9, 2, 14, lw) * w, z + Fb(x, y, z, ridgeL * .9, 2, 15, lw) * w, ridgeL, 9, lw, out double st), k = hm * (.16 + .84 * U) * U * .95;
                H += hm * .15 * U * U + k * e; g.steep = k * st; g.uplift = U;
            }
            if (rift > .02) { double c = M.Sm(.06, .6, rift) * land; H -= c * Math.Min(H * .75, landH * .9); g.crack = c; }
            if (!sea) H += l < 0 ? -abyss * .34 * M.Sm(0, .16, -l) : 0;
            if (H > hm * .74) { double from = hm * .74; H = from + (hm - from) * (1 - Math.Exp((from - H) / (hm - from))); }
        }
        if (coneAt != null) Cones(u, x, y, z, lw, ref H, ref g);
        if (craters > 0) Craters(u, x, y, z, lw, ref H, ref g);
        { double most = Math.Max(hm, hv), from = most * .8; if (H > from) H = from + (most - from) * (1 - Math.Exp((from - H) / (most - from))); }
        H += lift; if (!sea && H < 2) H = 2 + .5 * Math.Tanh(H - 2); return H;
    }
    static void Cones(V3 u, double x, double y, double z, double lw, ref double H, ref Lay g)
    {
        int f = FaceOf(u.X, u.Y, u.Z); double pn = M.Dot(u, Cube.N[f]), a0 = PI / 2 / CG; int i = Math.Clamp((int)((Math.Atan2(M.Dot(u, Cube.U[f]), pn) + PI / 4) / a0), 0, CG - 1), j = Math.Clamp((int)((Math.Atan2(M.Dot(u, Cube.V[f]), pn) + PI / 4) / a0), 0, CG - 1);
        var l = coneAt[(f * CG + i) * CG + j]; if (l == null) return;
        foreach (int k in l)
        {
            ref Cone c = ref cones[k]; double d = (u - c.At).Len / c.R; if (d >= 1.12) continue; double wide = c.R * R; d *= 1 + .22 * Fb(x, y, z, wide * .5, 4, 16, lw) * M.Sm(.05, .4, d); if (d >= 1) continue;
            double up = Math.Pow(1 - d, plates ? 1.75 : 1.35), rim = plates ? .055 : .09, h = c.H * up + Fb(x, y, z, Math.Max(40, wide * .12), 4, 17, lw) * c.H * .07 * up;
            double bowl = M.Sm(rim, rim * .45, d); h -= bowl * c.H * .1; H += h; double s = M.Sm(1, .55, d); if (s > g.cone) { g.cone = s; g.calm = c.Calm; } if (bowl > .55 && c.Calm < 1) g.crater = 2; else if (bowl > .05) g.crater = Math.Max(g.crater, 1); g.steep += c.H * (plates ? 1.75 : 1.35) * Math.Pow(1 - d, .75) / wide;
        }
    }
    /// <summary>Craters of four sizes (on moons six), few big and many small: a bowl, a raised rim, and what was thrown out round it.</summary>
    static void Craters(V3 u, double x, double y, double z, double lw, ref double H, ref Lay g)
    {
        for (int s = 0; s < (moon ? 6 : 4); s++) // (on moons down to a few blocks wide)
        {
            double L = R * .34 * Math.Pow(.27, s); if (L < (moon ? 14 : 60) || lw > L) break; int gx = (int)Math.Floor(x / L), gy = (int)Math.Floor(y / L), gz = (int)Math.Floor(z / L);
            for (int a = -1; a <= 1; a++) for (int b = -1; b <= 1; b++) for (int c = -1; c <= 1; c++)
                    {
                        int qx = gx + a, qy = gy + b, qz = gz + c; if (Features.HH(qx, qy, qz, 81 + s) > craters * .75) continue;
                        V3 m = new((qx + Features.HH(qx, qy, qz, 91 + s)) * L, (qy + Features.HH(qx, qy, qz, 101 + s)) * L, (qz + Features.HH(qx, qy, qz, 111 + s)) * L); double ml = m.Len; if (Math.Abs(ml - R) > L * .5) continue; m = m * (R / ml);
                        double rad = L * (.12 + .3 * Math.Pow(Features.HH(qx, qy, qz, 121 + s), 2)), d = (new V3(x, y, z) - m).Len / rad; if (d > 2.2) continue;
                        double deep = Math.Min(rad * .34, lump > 0 ? hm * .9 : hm * .17 + rad * .03), bowl = d < 1 ? (d * d - 1) * deep * .8 : 0, rim = deep * .32 * Math.Exp(-Math.Pow((d - 1) / .22, 2)); if (rad > R * .02) bowl = Math.Max(bowl, -deep * .62); // (the big ones have flat floors)
                        H += bowl + rim; if (d < 1 && rad > L * .16) g.crater = Math.Max(g.crater, .5);
                    }
        }
    }

    /// <summary>The year's mean temperature (C) at u, H over the sea.</summary>
    static double Warmth(V3 u, double H, double lw)
    {
        double s = Math.Abs(u.Y), x = u.X * R, y = u.Y * R, z = u.Z * R; return mean + spread * (.25 - s * s * s) - Math.Max(0, H - lift) * lapse + (Fb(x, y, z, R * .2, 2, 18, lw) * 7 + Fb(x, y, z, 1100 * small + 120, 3, 19, lw) * 2.4 + Fb(x, y, z, 110, 3, 30, lw) * 1.1) * Math.Min(1, spread / 30);
    }
    /// <summary>The year's mean (C) and how moist (0..1) it is there, for who asks from outside (Climate).</summary>
    internal static double YearMean(V3 u, double H) => Warmth(u, H, 40); internal static double Moist(V3 u, double H) => sea ? Rain(u, H, .1, 40) : 0;
    /// <summary>How wet (0..1): the belts air rises in (the equator, 60 degrees) and comes down dry in (30, the poles), drier far inland.</summary>
    static double Rain(V3 u, double H, double l, double lw)
    {
        double lat = Math.Asin(Math.Clamp(u.Y, -1, 1)), x = u.X * R, y = u.Y * R, z = u.Z * R, belt = .5 + .42 * Math.Cos(6 * (lat + .12 * Fb(x, y, z, R * .3, 2, 26, lw)));
        return Math.Clamp(belt * (1 - .38 * M.Sm(.04, .34, l)) + .1 + Fb(x, y, z, R * .16, 3, 27, lw) * .75 + Fb(x, y, z, 900 * small + 120, 3, 28, lw) * .16 + Fb(x, y, z, 100, 3, 31, lw) * .06, 0, 1);
    }

    /// <summary>A column's ground, without its lakes (<see cref="TerrainGen.Terrain"/> has them too).</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void Land(double ux, double uy, double uz, double lw)
    {
        V3 u = new(ux, uy, uz); double H = Ground(u, lw, out var g), x = ux * R, y = uy * R, z = uz * R; Rivers.Level = double.NaN; Rivers.Edge = 1e9; gI = 0; gFD = 3;
        double T = Warmth(u, H, lw);
        if (sea) { if (Wet) { double was = H; H = Rivers.Cut(u, H, lw); if (H < was - 3) g.steep *= .6; } if (haze) Haze(u, x, y, z, lw, ref H, T, ref g); else Living(u, x, y, z, lw, ref H, T, ref g); } else if ((look is not (PlanetLook.Lava or PlanetLook.Hothouse) || look != PlanetLook.Lava && crust >= Composition.CrustKind.Carbon)) Made(u, x, y, z, lw, ref H, T, ref g); else Bare(u, x, y, z, lw, ref H, T, ref g);
        if (ventAt != null && lw < 40) Mouth(u, x, y, z, lw, ref H);
        gH = H;
    }
    /// <summary>Planets with seas.</summary>
    static void Living(V3 u, double x, double y, double z, double lw, ref double H, double T, ref Lay g)
    {
        double wet = Rain(u, H, g.l, lw), spot = Fb(x, y, z, 26, 2, 32, lw); gI = T < -11 ? 1 + (iceDeep > 0 ? (int)Math.Clamp(iceDeep * Math.Log(273.15 / Math.Max(20, T + 273.15)), 0, 30000) : 0) : 0; bool river = !double.IsNaN(Rivers.Level);
        if (g.cone > .3 && H > 0 && (g.crater > 0 || g.calm < 2 && g.cone > .55))
        {
            gB = 30; gFD = 8; gF = Basalt; if (g.crater > 1) gT = Lava; else if (g.crater > 0) gT = Obsidian; else if (T < -6 && g.steep < 1.1) { gT = Snow; gFD = 2; } else gT = g.cone > .8 || Fb(x, y, z, 30, 2, 33, lw) > .05 ? Basalt : VolcanicAsh; return;
        }
        if (H < 0 || river)
        {   // the sea's floor, a river's bed
            double dep = river ? Rivers.Level - H : -H; gFD = 2; gF = Sand;
            if (river) { gB = 0; gT = dep < 2 && spot > 0 || g.uplift > .2 ? Gravel : Sand; gF = gT; return; }
            if (gI > 0) { gB = 23; gT = dep < 12 ? Gravel : Dirt; gF = gT; return; }
            if (dep > 60) { gB = 24; gT = spot > .38 ? Clay : dep > abyss * .75 ? Gravel : Dirt; gF = Dirt; return; }
            if (g.l > .0) { gB = 0; gT = dep < 5 ? Sand : Gravel; return; }
            if (T > 22) { bool reef = dep > 2.2 && dep < 20 && Fb(x, y, z, 110, 2, 42, lw) > .06; gB = life && reef ? 21 : 31; gT = dep < 12 ? spot > .5 ? Clay : CoralSand : dep < 22 ? Sand : Gravel; return; }
            if (T < 9) { gB = life ? 22 : 0; gT = dep < 8 ? Gravel : spot > .42 ? Clay : Dirt; gF = dep < 8 ? Gravel : Dirt; return; }
            gB = dep > 34 ? 24 : 0; gT = spot > .5 && dep > 3 ? Clay : dep < 8 ? Sand : dep < 20 ? Gravel : Dirt; return;
        }
        double cliff = g.steep + .25 * Fb(x, y, z, 60, 2, 34, lw); bool high = g.uplift > .12 && H > hm * .07;
        if (T < (high ? -5 : -10.5 + spot * 1.5) && !(cliff > 1.12 && T > -26))
        {   // snow that stays: peaks, the ice of the poles
            if (high) { gB = T < -15 ? 20 : 13; double gl = Fb(x, y, z, 38, 2, 33, lw); gT = T < -15 && gl > .2 ? gl > .34 ? BlueIce : PackedIce : Snow; gF = T < -15 ? PackedIce : Stone; gFD = T < -15 ? 7 : 2; }
            else { gB = 5; gT = T < -17 && Fb(x, y, z, 420, 2, 33, lw) > .14 ? PackedIce : Snow; gF = T < -17 ? PackedIce : Dirt; gFD = T < -17 ? 12 : 3; }
            return;
        }
        if (cliff > .95 && (high || cliff > 1.2)) { gB = 11; gFD = 1; gT = gF = Fb(x, y, z, 40, 2, 12, lw) > .3 ? Gravel : Stone; return; } // (too steep for soil)
        if (!life)
        {   // ground nothing grows on
            gB = 37; gFD = 2; double k = Fb(x, y, z, 220, 3, 35, lw); if (T < -2) { gT = Snow; gF = Gravel; } else if (H < 3) gT = gF = Sand; else if (wet < .25 && T > 14) { gT = Sand; gF = Sandstone; gFD = 4; } else { gT = k > .18 ? Stone : k > -.08 ? Gravel : Dirt; gF = gT; } return;
        }
        if (H < 2.7 + spot && g.l < .03 && Rivers.Edge > 6)
        {   // beaches
            if (T > 22) { gB = 25; gT = Fb(x, y, z, 30, 2, 32, lw) > .1 ? CoralSand : Sand; gF = Sand; } else if (T < 4) { gB = 27; gT = gF = Gravel; } else { gB = 12; gT = gF = Sand; } return;
        }
        gF = Dirt;
        // deserts: warm ones under the dry belt, cold ones far inland
        double dry = M.Sm(.31, .22, wet) * M.Sm(5, 13, T); if (dry > .5)
        {
            double mesa = Fb(x, y, z, Math.Max(R * .03, 500), 3, 37, lw) + M.Sm(.02, .2, Fb(x, y, z, R * .14, 2, 40, lw)) * .24 - .16;
            if (mesa > .1 && T > 13 && g.uplift < .5) { gFD = 64; gF = FillBands; gB = mesa > .24 ? 17 : 9; double st = H / 12, fl = Math.Floor(st); H += ((fl + M.Sm(.3, .7, st - fl)) * 12 - H) * M.Sm(.1, .17, mesa) * M.Sm(6, 14, H) * M.Sm(.5, .7, dry) * M.Sm(13, 15, T) * M.Sm(.5, .35, g.uplift); gT = H < 5 ? RedSand : BANDS[(((int)Math.Floor(H) % 24) + 24) % 24]; if (st - fl is < .25 or > .8 && Fb(x, y, z, 48, 2, 38, lw) > -.1) gT = RedSand; return; }
            double d1 = 1 - Math.Abs(Fb(x, y, z, 95, 3, 36, lw) * 1.7); H += d1 * d1 * 14 * M.Sm(-.25, .3, Fb(x, y, z, 1300, 2, 43, lw)) * M.Sm(.5, .9, dry) * M.Sm(1, 6, H) * M.Sm(.4, .1, g.uplift) * M.Sm(4, 40, Rivers.Edge) * Math.Max(M.Sm(.1, .02, mesa), M.Sm(13, 11.5, T)) * M.Sm(.025, .06, g.l); gB = 8; gT = Sand; gF = Sandstone; gFD = 5; return;
        }
        double w2 = Fb(x, y, z, Math.Max(R * .012, 240), 5, 41, lw);
        if (T < -3.5 && !high)
        {   // tundra: moss, stones and snow left lying; before it the last, snowed-in woods
            if (T > -7 && wet > .34) { gB = 18; gT = Fb(x, y, z, 130, 3, 33, lw) > -.06 ? Snow : TaigaGrass; return; }
            double lie = Fb(x, y, z, 150, 3, 33, lw) + (T + 7.5) * -.06; gB = lie > 0 ? 5 : 1; gT = lie > .02 ? Snow : spot > .34 ? Gravel : TaigaGrass; return;
        }
        if (high && T < 2.5) { gB = w2 > 0 ? 29 : 1; gT = spot > .42 ? Stone : Grass; return; } // (over the trees: alpine meadows)
        if (T < 6) { if (wet > .36) { bool old = w2 > .14; gB = old ? 19 : 4; gT = old && lw < 12 && Fb(x, y, z, 16, 2, 33, lw) <= .25 ? Podzol : TaigaGrass; } else { gB = 1; gT = Grass; } return; }
        if (wet > .6 && T > 12 && H < 9 && g.uplift < .05 && w2 > -.05) { gB = 10; gT = SwampGrass; double pond = Fb(x, y, z, 24, 2, 7, lw); if (Rivers.Edge > 30) H += (Math.Min(H, -.6 - Math.Max(0, pond - .2) * 5) - H) * M.Sm(.12, .26, pond) * M.Sm(5, 2.5, H) * M.Sm(.6, .66, wet) * M.Sm(-.05, .05, w2) * M.Sm(12, 13.5, T); return; }
        if (T > 21.5) { if (wet > .58) { gB = w2 > .16 ? 28 : 6; gT = JungleGrass; } else if (wet > .24) { gB = 7; gT = SavannaGrass; } else { gB = 7; gT = SavannaGrass; } return; }
        if (T > 16) { if (wet > .62) { gB = 14; gT = Fb(x, y, z, 18, 2, 32, lw) > .2 ? MossBlock : LushGrass; } else if (wet > .4) { gB = 2; gT = Grass; } else if (wet > .3) { gB = 1; gT = Grass; } else { gB = 7; gT = SavannaGrass; } return; }
        gT = Grass; if (wet > .43) gB = w2 < -.2 && wet > .5 ? 15 : w2 > .1 ? 3 : 2; else gB = w2 > .17 ? 29 : 1;
    }
    /// <summary>A world of ice under thick cold air, with seas, lakes and rivers of methane (Titan): what the sun makes of methane high up falls as brown sand, in long dunes round the equator; ice as
    /// hard as rock stands out of it.</summary>
    static void Haze(V3 u, double x, double y, double z, double lw, ref double H, double T, ref Lay g)
    {
        double k = Fb(x, y, z, 260, 3, 35, lw), big = Fb(x, y, z, R * .25, 3, 39, lw), cliff = g.steep + .25 * Fb(x, y, z, 60, 2, 34, lw), spot = Fb(x, y, z, 26, 2, 32, lw); bool river = !double.IsNaN(Rivers.Level); gFD = 3;
        if (H < 0 || river) { gB = 44; gT = river && spot > 0 ? PackedIce : Tholin; gF = river ? PackedIce : Tholin; return; }
        if (cliff > .8) { gB = 46; gT = gF = k > .2 ? BlueIce : PackedIce; return; }
        if (H < 3.2 && g.l < .04 || Rivers.Edge < 5) { gB = 45; gT = spot > .3 ? PackedIce : Tholin; gF = PackedIce; return; }
        if (Math.Abs(u.Y) < .5 && big + k * .3 > -.12 && g.uplift < .3)
        {
            double d1 = 1 - Math.Abs(Fb(x, y * 3, z, 90, 2, 36, lw) * 1.7); H += d1 * d1 * 11 * M.Sm(-.12, .1, big + k * .3) * M.Sm(.5, .36, Math.Abs(u.Y)) * M.Sm(.3, .1, g.uplift) * M.Sm(3, 8, H) * M.Sm(5, 40, Rivers.Edge); gB = 43; gT = gF = Tholin; gFD = 9; return;
        }
        gB = k + big * .6 > .12 || g.uplift > .3 ? 46 : 43; gT = gB == 46 ? spot > .25 ? Tholin : PackedIce : Tholin; gF = gB == 46 ? PackedIce : Tholin;
    }
    /// <summary>Bodies without seas: their ground is what they are made of, and what freezes out on it lies where it is cold enough the year round.</summary>
    static void Made(V3 u, double x, double y, double z, double lw, ref double H, double T, ref Lay g)
    {
        double k = Fb(x, y, z, 260, 3, 35, lw), big = Fb(x, y, z, R * .25, 3, 39, lw), cliff = g.steep + .25 * Fb(x, y, z, 60, 2, 34, lw), K = T + 273.15, lat = Math.Abs(u.Y) + .03 * Fb(x, y, z, R * .06, 4, 40, lw), spot = Fb(x, y, z, 26, 2, 32, lw); gFD = 4;
        if (g.crater > 1 && (hot || look != PlanetLook.Barren)) { gB = 30; gT = Lava; gF = Basalt; gFD = 8; return; }
        if (crust == Composition.CrustKind.Carbon)
        {   // no oxygen was left to make rock of: graphite, silicon carbide where it broke open, and tar that ran into the low ground where it is warm enough to run
            if (K is > 200 and < 520 && big + k * .6 + (lift - H) / (hm * .35) > .16 && cliff < .6) { gB = 47; gT = gF = Tar; gFD = 5; return; }
            gB = 48; gT = cliff > .75 || k + spot * .25 > .2 || g.crater > 0 && spot > .3 ? SiliconCarbide : K < 200 && big > .05 ? Tholin : Graphite; gF = gT == SiliconCarbide ? SiliconCarbide : Graphite; return;
        }
        if (crust == Composition.CrustKind.Metal)
        {   // a core without its rock: bare metal, thin dust in its hollows
            gB = 49; gF = NickelIron; gFD = 3; gT = cliff > .55 || k + spot * .35 > -.02 ? NickelIron : P.Bar >= 1e-4 ? IronRegolith : DarkRegolith; return;
        }
        if (crust == Composition.CrustKind.Comet)
        {   // what the sun left when the ice went: a crust blacker than coal, the ice showing where it broke
            gB = 50; gF = cliff > .9 || k > .26 ? PackedIce : CarbonStone; gFD = 3; gT = cliff > .9 ? PackedIce : k > .26 ? spot > 0 ? DryIce : Snow : spot > .2 ? Tholin : spot < -.25 ? CarbonStone : DarkRegolith; return;
        }
        if (hot)
        {   // turned inside out by its volcanoes: sulphur, white where its smoke froze, black rock round the vents
            double p2 = Fb(x, y, z, R * .07, 4, 36, lw); gB = 39; gF = Basalt; gFD = 3; gT = cliff > .9 || g.cone > .3 + .3 * k ? k > .1 ? Basalt : VolcanicAsh : p2 < -.2 ? SulphurFrost : p2 + big * .5 > .3 ? OrangeTerracotta : Sulphur; if (gT == Sulphur) { gF = Sulphur; gFD = 5; } return;
        }
        if (crust == Composition.CrustKind.Ice)
        {
            gF = PackedIce; gFD = 12; if (K < Nitrogen && H < lift + hm * (blows == GeyserKind.Nitrogen ? .06 + .2 * k - .35 * big : .2 + .25 * k) && cliff < .7) { gB = 42; gT = gF = big > .34 && k > .1 ? Tholin : NitrogenIce; gFD = 10; if (gT == Tholin) gFD = 1; return; } // (nitrogen flows like a glacier and fills the low ground: Pluto's heart)
            if (K < 48) { gB = 46; gT = cliff > .8 ? PackedIce : big > .2 && spot > -.1 ? Tholin : H > lift + hm * .3 || k > .05 ? MethaneIce : k < -.22 ? DryIce : PackedIce; if (gT is var q && q != PackedIce) { gF = gT == Tholin ? PackedIce : gT; gFD = 2; } return; }
            if (K < dryIce && lat > .8 && k > -.05 && cracks == 0 && cliff < .8) { gB = 41; gT = DryIce; gFD = 3; return; }
            double ln = cracks > 0 ? Crack(x, y, z, lw) : 0; gB = cliff > .9 ? 46 : 34;
            gT = ln > .35 ? BrownTerracotta : cliff > .9 ? BlueIce : big * .9 + k * .5 + (moon ? dirt : 0) > .22 && g.crater == 0 ? DarkRegolith : k > .2 ? BlueIce : k > .02 ? PackedIce : Snow; if (gT == DarkRegolith) gFD = 2; return;
        }
        if (look == PlanetLook.Desert)
        {
            if (K < dryIce + 7) { gB = 41; gT = gF = k + spot * .3 > .34 ? PackedIce : DryIce; gFD = 5; return; } // (carbon dioxide frozen out of the air, over water ice)
            if (T < -12 && lat > .95 + .02 * k && K > 150 || T < -12 && K < dryIce + 14) { gB = 34; gT = k > .2 ? PackedIce : Snow; gF = PackedIce; gFD = 8; return; }
            if (cliff > .85) { gB = 33; gT = gF = T < 20 ? Basalt : Terracotta; return; }
            if (K < 150) { gB = 46; gT = k > .12 ? PackedIce : DarkRegolith; gF = gT; return; }
            if (k > .02 || big > .16) { double d1 = 1 - Math.Abs(Fb(x, y, z, 70, 2, 36, lw) * 1.7); H += d1 * d1 * 8 * M.Sm(.02, .2, Math.Max(k, big - .14)) * M.Sm(.5, .1, g.uplift); } gB = 33;
            // the wind has carried the dust into some regions and swept others down to dark basalt sand (what one sees of Mars from afar); within the dust, bare spots here and there
            double swept = -big + .45 * Fb(x, y, z, R * .055, 4, 43, lw) + .12 * k; bool bare = swept + .22 * spot + .18 * Fb(x, y, z, 900, 3, 44, lw) > .13 || swept > -.02 && k < -.26; // (its edges in streaks and drifts, dust lying on in it)
            (gT, gF) = T >= 20 && crust == Composition.CrustKind.Granite ? (Sand, Sandstone) : bare ? (spot > .4 ? Basalt : DarkRegolith, Basalt) : (IronRegolith, IronRegolith); if (bare) gB = 32; return;
        }
        // no air: dust from a thousand million years of small impacts over the rock they broke; in the pits at the poles, where the sun never shines, ice
        if (lat > .965 && K < 400 && (g.crater > 0 || k < -.12) && cliff < .8) { gB = 34; gT = spot > 0 ? PackedIce : Regolith; gF = PackedIce; gFD = 5; return; }
        bool mare = lump == 0 && big + (lift - H) / (hm * .4) + (P.IsMoon ? .3 * u.Z + .03 : 0) > .42, dark = mare || crust is Composition.CrustKind.Dark or Composition.CrustKind.Iron or Composition.CrustKind.Basalt; int rock = mare ? Basalt : Strata.Upper;
        gB = mare ? 32 : crust == Composition.CrustKind.Highlands ? 40 : 38; gT = cliff > .8 || k > .3 && spot > .1 ? rock : dark ? DarkRegolith : Regolith; gF = cliff > .8 ? rock : mare ? Basalt : gT; gFD = mare ? 6 : 5;
    }
    /// <summary>Planets without seas: rock, dust, sand, ice, lava.</summary>
    static void Bare(V3 u, double x, double y, double z, double lw, ref double H, double T, ref Lay g)
    {
        double k = Fb(x, y, z, 260, 3, 35, lw), big = Fb(x, y, z, R * .25, 3, 39, lw), cliff = g.steep + .25 * Fb(x, y, z, 60, 2, 34, lw); gFD = 4;
        if (g.crater > 1 && (hot || look != PlanetLook.Barren)) { gB = 30; gT = Lava; gF = Basalt; gFD = 8; return; }
        switch (look)
        {
            case PlanetLook.Lava:
                gB = 36; gF = Basalt; gFD = 12; if (H < lift * .62 + k * 14) { gT = Lava; H = Math.Max(2, Math.Floor(H / 6) * 6 + .5); } else gT = k > .22 ? Obsidian : Basalt; return;
            case PlanetLook.Hothouse:
                gB = 35; gF = Basalt; gT = cliff > .9 ? Basalt : k > .16 ? Basalt : big > .05 ? OrangeTerracotta : BrownTerracotta; if (gT != Basalt) gF = gT; return;
            case PlanetLook.Frozen:
                gB = 34; gF = PackedIce; gFD = 24; gT = cliff > .9 ? BlueIce : k > .12 ? PackedIce : Snow; return;
            case PlanetLook.Desert:
                if (T < -105 || T < -12 && Math.Abs(u.Y) + .05 * Fb(x, y, z, R * .06, 4, 40, lw) > .972) { gB = 34; gT = k > .2 ? PackedIce : Snow; gF = PackedIce; gFD = 8; return; } // (its caps)
                if (cliff > .85) { gB = 33; gT = gF = T < 20 ? RedTerracotta : Terracotta; return; }
                if (k > .02 || big > .16) { double d1 = 1 - Math.Abs(Fb(x, y, z, 70, 2, 36, lw) * 1.7); H += d1 * d1 * 8 * M.Sm(.02, .2, Math.Max(k, big - .14)) * M.Sm(.5, .1, g.uplift); } gB = 33; (gT, gF) = T < 20 ? (k < -.2 ? Gravel : RedSand, k < -.2 ? RedTerracotta : RedSand) : (Sand, Sandstone); return;
            default:
                if (hot)
                {   // kneaded by its planet's tides: yellow and orange with sulphur, white where its smoke froze, black round the volcanoes
                    double p2 = Fb(x, y, z, R * .07, 4, 36, lw); gB = 39; gF = Basalt; gFD = 3; gT = cliff > .9 || g.cone > .3 + .3 * k ? k > .1 ? Basalt : VolcanicAsh : p2 + big * .5 > .16 ? OrangeTerracotta : p2 < -.2 ? Snow : k > .25 ? Sandstone : YellowTerracotta; return;
                }
                if (icy)
                {   // a skin of ice: clean or dark with dust by its age, the ever new one of a kneaded moon crossed by brown cracks
                    double ln = cracks > 0 ? Crack(x, y, z, lw) : 0; gB = 34; gF = PackedIce; gFD = 24;
                    gT = ln > .35 ? BrownTerracotta : cliff > .9 ? BlueIce : big * .9 + k * .5 + dirt > .22 && g.crater == 0 ? VolcanicAsh : k > .2 ? BlueIce : k > .02 ? PackedIce : Snow; if (gT == VolcanicAsh) gFD = 2; return;
                }
                // dark plains of old lava in the low ground, grey dust elsewhere
                bool mare = lump == 0 && big + (lift - H) / (hm * .4) + (moon ? .3 * u.Z + .03 : 0) > .42; // (on a moon most of them face its planet)
                 gB = mare ? 32 : 31 + 7; gT = cliff > .8 ? Stone : mare ? Basalt : k > .24 ? Gravel : VolcanicAsh; gF = cliff > .8 ? Stone : mare ? Basalt : VolcanicAsh; return;
        }
    }
}
