namespace CubePlanet;

/// <summary>
/// What stands behind the stars (VESSELS.md section 96). Every universe is one spiral galaxy: a flat disc of stars with arms, a thick yellow middle, dust in thin dark lanes. A star has its place in it (<see cref="Universe.Where"/>),
/// and from there its sky is worked out: the light of all stars along each way one can look, less what the dust on the way takes. From inside the disc that is a band right round the sky, brightest towards the middle; from far over it the
/// whole spiral. Nebulae and clusters have places in it too, so two near stars see the same ones from two sides; other galaxies are so far off that all stars of a universe see them alike. The Sun's sky is the real one.
/// </summary>
public static class Galaxy
{
    public const int Most = 12;
    public enum Kind { Glow, Blue, Shell, Cluster, Galaxy, Ring }
    /// <summary>Something in the sky: the way to it (Q's axes, as the planets' orbits), half its width (rad), how bright, its colour, which way its long side lies, how flat it looks (1: round).</summary>
    public sealed record Thing(string Name, Kind What, V3 Dir, double Wide, double Bright, V3 Colour, V3 Side, double Flat, double Seed);

    // ---------- the galaxy of a universe (light years)
    readonly record struct Shape(int Arms, double Pitch, double Start, double Dust, double Bulge, double Size, int Seed);
    static Shape Of(int universe)
    {
        var r = new Random(HashCode2(universe, 77)); return new(r.Next(3) == 0 ? 4 : 2, 11 + 9 * r.NextDouble(), 2 * Math.PI * r.NextDouble(), .8 + .5 * r.NextDouble(), .8 + .5 * r.NextDouble(), 9000 + 2500 * r.NextDouble(), universe * 7919 + 13);
    }
    static int HashCode2(long a, long b) { ulong h = (ulong)a * 0x9E3779B97F4A7C15UL ^ (ulong)b * 0xC2B2AE3D27D4EB4FUL; h = (h ^ h >> 30) * 0xBF58476D1CE4E5B9UL; h = (h ^ h >> 27) * 0x94D049BB133111EBUL; return (int)((h ^ h >> 31) & 0x7fffffff); }
    static double Hash(int x, int y, int z, int s) { uint h = (uint)(x * 374761393 + y * 668265263 + z * 1274126177 + s * 1103515245); h = (h ^ h >> 13) * 1274126177u; h = (h ^ h >> 16) * 2246822519u; return (h ^ h >> 13) / 4294967296.0; }
    static double Noise(double x, double y, double z, int s)
    {
        int a = (int)Math.Floor(x), b = (int)Math.Floor(y), c = (int)Math.Floor(z); double u = x - a, v = y - b, w = z - c; u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v); w = w * w * (3 - 2 * w); double L(double p, double q, double t) => p + (q - p) * t;
        return L(L(L(Hash(a, b, c, s), Hash(a + 1, b, c, s), u), L(Hash(a, b + 1, c, s), Hash(a + 1, b + 1, c, s), u), v), L(L(Hash(a, b, c + 1, s), Hash(a + 1, b, c + 1, s), u), L(Hash(a, b + 1, c + 1, s), Hash(a + 1, b + 1, c + 1, s), u), v), w);
    }
    /// <summary>How much light and dust there is at a place (from the middle, the disc across y): the old yellow stars, the young blue ones, the red gas, the dust.</summary>
    static void Here(in Shape g, V3 p, bool fine, out double old, out double young, out double gas, out double dust)
    {
        double r = Math.Sqrt(p.X * p.X + p.Z * p.Z), h = Math.Abs(p.Y), all = p.Len; old = young = gas = dust = 0; double end = 1 - M.Sm(g.Size * 5, g.Size * 6.5, r);
        old = g.Bulge * 9 * Math.Exp(-Math.Sqrt(r * r + p.Y * p.Y * 2.6) / 1700) + (all < 60000 ? .004 * Math.Exp(-all / 12000) : 0); if (end <= 0 || h > 4500) return;
        double disc = Math.Exp(-r / g.Size) * end; old += disc * .75 * Math.Exp(-h / 950);
        double turn = Math.Log(Math.Max(r, 300) / 3000) / Math.Tan(g.Pitch * Math.PI / 180) + g.Start, an = Math.Atan2(p.Z, p.X), arm = Math.Cos(g.Arms * (an - turn)), lane = Math.Cos(g.Arms * (an - turn) + .75), inner = M.Sm(1200, 4500, r); arm = Math.Pow(.5 + .5 * arm, 2.5); lane = Math.Pow(.5 + .5 * lane, 3);
        double thin = Math.Exp(-h / 330); young = disc * 1.9 * (.12 + arm * inner) * thin; if (h > 1100) return;
        double n = Noise(p.X / 1900, p.Y / 700, p.Z / 1900, g.Seed), m = Noise(p.X / 560, p.Y / 260, p.Z / 560, g.Seed + 1), f = fine ? Noise(p.X / 170, p.Y / 110, p.Z / 170, g.Seed + 2) : .5; double clump = M.Sm(.46, .82, n * .42 + m * .36 + f * .22);
        young *= .6 + .8 * m; gas = disc * arm * inner * 2.6 * M.Sm(.60, .85, m * .6 + n * .4) * Math.Exp(-h / 160); dust = g.Dust * disc * (.10 + .55 * lane * inner + .25 * arm) * Math.Exp(-h / 190) * (.18 + 3.4 * clump);
    }

    // ---------- where from
    /// <summary>The galaxy's axes as a star's planets see them (its disc across Y): the Sun's real ones, else from its number.</summary>
    static (V3 x, V3 y, V3 z) Axes(int universe, long star)
    {
        V3 mid = Universe.Where(universe, Universe.Middle) - Universe.Where(universe, star); V3 flat = M.Nrm(new V3(mid.X, 0, mid.Z)); // (the way to the middle, in the disc)
        if (star == Universe.Sun)
        {   // the real pole of the Milky Way and the way to its middle, by the Earth's orbit (longitude, latitude)
            V3 pole = Ecliptic(180.02, 29.81), to = Ecliptic(266.84, -5.54); to = M.Nrm(to - pole * M.Dot(to, pole)); return By(flat, pole, to);
        }
        var r = new Random(HashCode2(universe * 1000003L + 5, star)); double u = 2 * r.NextDouble() - 1, a = 2 * Math.PI * r.NextDouble(), s = Math.Sqrt(1 - u * u); V3 up = new(s * Math.Cos(a), u, s * Math.Sin(a)), t = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))); return By(flat, up, M.Rot(t, up, 2 * Math.PI * r.NextDouble()));
        static (V3, V3, V3) By(V3 f, V3 y, V3 to) { V3 side = M.Cross(y, to), fs = M.Cross(new V3(0, 1, 0), f); return (to * f.X + side * fs.X, y, to * f.Z + side * fs.Z); }
    }
    static V3 Ecliptic(double lon, double lat) { double l = lon * Math.PI / 180, b = lat * Math.PI / 180; return new(Math.Cos(b) * Math.Cos(l), Math.Sin(b), -Math.Cos(b) * Math.Sin(l)); }
    /// <summary>From the places in star books (right ascension, declination, degrees).</summary>
    static V3 Sky(double ra, double dec) { double a = ra * Math.PI / 180, d = dec * Math.PI / 180, e = 23.4393 * Math.PI / 180, x = Math.Cos(d) * Math.Cos(a), y = Math.Cos(d) * Math.Sin(a), z = Math.Sin(d); return new(x, -y * Math.Sin(e) + z * Math.Cos(e), -(y * Math.Cos(e) + z * Math.Sin(e))); }

    /// <summary>The glow of the galaxy all round (as the maps of the planets: longitude across, north up; the root of the light, so that faint light has steps enough; alpha: how thick the stars stand). Some 0.1 s on all cores.</summary>
    public static byte[] Map(int universe, long star, int w, int h)
    {
        var g = Of(universe); var (ax, ay, az) = Axes(universe, star); V3 at = Universe.Where(universe, star) - Universe.Where(universe, Universe.Middle); var px = new byte[w * h * 4]; double off = at.Len, near = Math.Max(0, off - 62000), far = off + 62000, outside = M.Sm(3000, 20000, Math.Max(Math.Abs(at.Y), off - g.Size * 5)); /* (from outside the whole disc lies thin before a dark sky: a longer look brings out its arms) */
        Parallel.For(0, h, j =>
        {
            double la = Math.PI / 2 - (j + .5) * Math.PI / h; for (int i = 0; i < w; i++)
            {
                double lo = (i + .5) * 2 * Math.PI / w - Math.PI; V3 q = new(Math.Cos(la) * Math.Sin(lo), Math.Sin(la), Math.Cos(la) * Math.Cos(lo)), d = new(M.Dot(q, ax), M.Dot(q, ay), M.Dot(q, az)); double cr = 0, cg = 0, cb = 0, tau = 0, many = 0, s = Math.Max(near, 40);
                while (s < far)
                {
                    double step = near > 0 ? 500 : Math.Clamp(s * .11, 40, 1500); V3 p = at + d * (s + step * .5); if (Math.Abs(p.Y) > 6000 && p.Y * d.Y > 0) break;
                    Here(g, p, s < 9000, out double old, out double young, out double gas, out double dust); double k = step / 1000; if (outside > 0) { old *= 1 - .55 * outside; young *= 1 + 5 * outside; gas *= 1 + 5 * outside; dust *= 1 + outside; } double tr = Math.Exp(-tau * .62), tg = Math.Exp(-tau * .84), tb = Math.Exp(-tau * 1.08);
                    cr += k * tr * (old * 1.0 + young * .66 + gas * 1.0); cg += k * tg * (old * .80 + young * .78 + gas * .30); cb += k * tb * (old * .55 + young * 1.0 + gas * .42); many += k * tg * (old + young); tau += dust * k * 2.6; if (tau > 9) break; s += step;
                }
                double all = (cr + cg + cb) * .037, soft = .11 / (1 + 1.5 * all); byte B(double v) => (byte)Math.Clamp(Math.Sqrt(v * soft) * 255, 0, 255); /* (the middle as bright as the picture bears, in its own colour) */ int o = (j * w + i) * 4; px[o] = B(cr); px[o + 1] = B(cg); px[o + 2] = B(cb); px[o + 3] = B(many);
            }
        });
        return px;
    }

    // ---------- what stands out of it
    /// <summary>Things are shown wider than they are, as the planets are: the eye behind a screen sees less than one in the dark.</summary>
    static double Shown(double wide) => wide * (1 + 1 / (1 + wide * 57.3 * .6)); // (small ones twice as wide, wide ones hardly)
    static readonly V3 red = new(1, .34, .36), blue = new(.42, .62, 1), pale = new(1, .88, .72), young = new(.75, .85, 1), teal = new(.35, .95, .85);
    /// <summary>The real ones of the Sun's sky (star books: place in degrees, half their width).</summary>
    static readonly (string name, Kind k, double ra, double dec, double deg, double bright, V3 c, double pos, double flat)[] Real =
    {
        ("Orion Nebula", Kind.Glow, 83.82, -5.39, .55, 1.6, red, 0, .9), ("Carina Nebula", Kind.Glow, 161.26, -59.87, 1, 1.3, red, 30, .9), ("Rosette Nebula", Kind.Glow, 97.95, 4.95, .65, .8, red, 0, 1), ("Lagoon Nebula", Kind.Glow, 270.9, -24.38, .75, 1.1, red, 90, .7),
        ("North America Nebula", Kind.Glow, 314.75, 44.3, 1, .7, red, 20, .85), ("Veil Nebula", Kind.Shell, 312.75, 30.67, 1.5, .7, teal, 0, 1), ("Pleiades", Kind.Cluster, 56.75, 24.12, .9, 1.5, young, 0, 1), ("Double Cluster", Kind.Cluster, 34.9, 57.13, .5, .9, young, 0, .7),
        ("Omega Centauri", Kind.Cluster, 201.7, -47.48, .45, 1, pale, 0, 1), ("Andromeda Galaxy", Kind.Galaxy, 10.68, 41.27, 1.55, 1, pale, 35, .32), ("Large Magellanic Cloud", Kind.Galaxy, 80.89, -69.76, 4.6, .8, young, 170, .8), ("Small Magellanic Cloud", Kind.Galaxy, 13.19, -72.83, 2.3, .6, young, 45, .6),
    };
    /// <summary>Those one sees from a star, the most to see first (at most <see cref="Most"/>).</summary>
    public static List<Thing> Seen(int universe, long star)
    {
        const double Deg = Math.PI / 180; var l = new List<Thing>();
        if (star == Universe.Sun)
        {
            V3 pole = Sky(0, 90); foreach (var (name, k, ra, dec, deg, bright, c, pos, flat) in Real) { V3 d = Sky(ra, dec), n = M.Nrm(pole - d * M.Dot(pole, d)), e = M.Cross(n, d) * -1; if (M.Dot(e, Sky(ra + 1, dec) - d) < 0) e = e * -1; l.Add(new(name, k, d, Shown(deg * Deg), bright, c, n * Math.Cos(pos * Deg) + e * Math.Sin(pos * Deg), flat, ra * .137)); }
            return l;
        }
        var (ax, ay, az) = Axes(universe, star); V3 Q(V3 p) => ax * p.X + ay * p.Y + az * p.Z; V3 at = Universe.Where(universe, star) - Universe.Where(universe, Universe.Middle); V3 Any(Random r) { double u = 2 * r.NextDouble() - 1, a = 2 * Math.PI * r.NextDouble(), s = Math.Sqrt(1 - u * u); return new(s * Math.Cos(a), u, s * Math.Sin(a)); }
        V3 Across(V3 d, Random r) { V3 a = Any(r); return M.Nrm(a - d * M.Dot(a, d)); }
        // other galaxies: far outside, the same from every star
        var o = new Random(HashCode2(universe, 991)); int others = 2 + o.Next(3); for (int i = 0; i < others; i++) { V3 d = Q(Any(o)); bool big = o.Next(2) == 0; l.Add(new($"Galaxy {i + 1}", Kind.Galaxy, d, Shown((big ? 1.2 + 2.2 * o.NextDouble() : .4 + .8 * o.NextDouble()) * Deg), .5 + .6 * o.NextDouble(), o.Next(2) == 0 ? pale : young, Across(d, o), .25 + .7 * o.NextDouble(), o.NextDouble() * 50)); }
        // nebulae: in cubes of the disc round here, more in the arms; the widest as they look from here
        const double Cube = 600; const int Reach = 7; int cx = (int)Math.Floor(at.X / Cube), cy = (int)Math.Floor(at.Y / Cube), cz = (int)Math.Floor(at.Z / Cube); var g = Of(universe); var near = new List<Thing>();
        for (int x = -Reach; x <= Reach; x++) for (int y = -2; y <= 2; y++) for (int z = -Reach; z <= Reach; z++)
                {
                    V3 mid = new((cx + x + .5) * Cube, (cy + y + .5) * Cube, (cz + z + .5) * Cube); if (Math.Abs(mid.Y) > 900 || mid.Len > g.Size * 6) continue; var r = new Random(HashCode2(HashCode2(cx + x, cy + y) * 31L + universe, cz + z)); Here(g, mid, false, out _, out double yg, out _, out _); if (r.NextDouble() > .12 + yg * 3) continue;
                    V3 p = mid + new V3(r.NextDouble() - .5, (r.NextDouble() - .5) * .7, r.NextDouble() - .5) * Cube, to = p - at; double d = Math.Max(to.Len, 1), what = r.NextDouble(); var k = what < .46 ? Kind.Glow : what < .62 ? Kind.Blue : what < .76 ? Kind.Shell : what < .94 ? Kind.Cluster : Kind.Ring;
                    double ly = k switch { Kind.Glow => 8 * Math.Pow(14, r.NextDouble()), Kind.Blue => 3 + 9 * r.NextDouble(), Kind.Shell => 12 + 45 * r.NextDouble(), Kind.Cluster => 5 + 14 * r.NextDouble(), _ => .6 + 1.4 * r.NextDouble() }, wide = Math.Min(1.1, Math.Atan(ly / d)); if (wide < .1 * Deg) continue; V3 dir = Q(M.Nrm(to));
                    near.Add(new($"{k} {cx + x},{cy + y},{cz + z}", k, dir, Math.Min(1.1, Shown(wide)), (.5 + r.NextDouble()) * Math.Exp(-d / 5000), k switch { Kind.Glow => red, Kind.Blue => blue, Kind.Shell or Kind.Ring => teal, _ => r.Next(3) == 0 ? pale : young }, Across(dir, r), .6 + .4 * r.NextDouble(), r.NextDouble() * 50));
                }
        l.AddRange(near.OrderByDescending(n => n.Wide * Math.Sqrt(n.Bright)).Take(Most - l.Count)); return l;
    }

    // ---------- for the shaders (header.glsl, uGx): 0 the map's layer in uSkyM (-1: none), how many things; then 3 for each: the way to it, half its width; its colour times how bright, its kind and how flat; its long side's way, its seed
    public static int Layer = -1; static List<Thing> now = new(); public static IReadOnlyList<Thing> Now => now;
    /// <summary>The way to its middle from here (Q's axes).</summary>
    public static V3 Middle; internal static void Set(int layer, int universe, long star) { Layer = layer; now = Seen(universe, star); var (x, y, z) = Axes(universe, star); V3 to = M.Nrm(Universe.Where(universe, Universe.Middle) - Universe.Where(universe, star)); Middle = x * to.X + y * to.Y + z * to.Z; }
    internal static void Uniforms(float[] u, int at)
    {
        void V(int i, V3 v, double w) { u[at + i * 4] = (float)v.X; u[at + i * 4 + 1] = (float)v.Y; u[at + i * 4 + 2] = (float)v.Z; u[at + i * 4 + 3] = (float)w; }
        // (only those in the picture: each costs every pixel of the sky a look; round a black hole the light comes from all sides)
        bool lens = Orrery.Planet.Star.Kind == StarKind.Hole; double half = Math.Atan(Math.Tan(C.fov / 2) * Math.Sqrt(1 + C.asp * C.asp)); int i = 0; foreach (var t in now)
        {
            if (i >= Most || !lens && M.Dot(Orrery.FromStars(t.Dir), C.f) < Math.Cos(Math.Min(Math.PI, half + t.Wide * 1.75 + .02))) continue; V(1 + i * 3, t.Dir, t.Wide); V(2 + i * 3, t.Colour * t.Bright, (int)t.What + Math.Clamp(t.Flat, 0, 1) * .9); V(3 + i * 3, t.Side, t.Seed); i++;
        }
        V(0, new V3(Layer, i, 0), 0);
    }
}
