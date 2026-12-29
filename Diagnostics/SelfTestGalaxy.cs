namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>The galaxy behind the stars (Galaxy): the Sun's band lies as the real one does, brightest towards Sagittarius; near stars see the same nebulae from two sides; from far outside the galaxy it is one spiral in a dark sky; the same
    /// star always has the same sky, and every universe its own.</summary>
    static void GalaxyTest()
    {
        const int W = 256, H = 128; const double Deg = Math.PI / 180; static V3 Way(int i, int j) { double la = Math.PI / 2 - (j + .5) * Math.PI / H, lo = (i + .5) * 2 * Math.PI / W - Math.PI; return new(Math.Cos(la) * Math.Sin(lo), Math.Sin(la), Math.Cos(la) * Math.Cos(lo)); }
        static double Lum(byte[] m, int i, int j) { int o = (j * W + i) * 4; double v = 0; for (int c = 0; c < 3; c++) { double q = m[o + c] / 255.0; v += q * q / 3; } return v; } static double Off(V3 a, V3 b) => Math.Acos(Math.Clamp(M.Dot(a, b), -1, 1)) / Deg;
        static V3 Ecl(double lon, double lat) { double l = lon * Deg, b = lat * Deg; return new(Math.Cos(b) * Math.Cos(l), Math.Sin(b), -Math.Cos(b) * Math.Sin(l)); }
        static (V3 top, double band, double rest, double lit) Look(byte[] m, V3 pole) { V3 sum = new(); double band = 0, rest = 0, nb = 0, nr = 0, lit = 0, all = 0, best = 0; for (int j = 0; j < H; j++) for (int i = 0; i < W; i++) best = Math.Max(best, Lum(m, i, j)); for (int j = 0; j < H; j++) for (int i = 0; i < W; i++) { V3 d = Way(i, j); double w = Math.Sqrt(1 - d.Y * d.Y), l = Lum(m, i, j); if (l > best * .6) sum += d * (w * l); double b = Math.Abs(M.Dot(d, pole)); if (b < .12) { band += l * w; nb += w; } else if (b > .7) { rest += l * w; nr += w; } all += w; if (l > .004) lit += w; } return (M.Nrm(sum), band / nb, rest / nr, lit / all); }

        // ---- the Sun's: the real one
        var sw = System.Diagnostics.Stopwatch.StartNew(); var sun = Galaxy.Map(1, Universe.Sun, W, H); double ms = sw.Elapsed.TotalMilliseconds; V3 pole = Ecl(180.02, 29.81), mid = Ecl(266.84, -5.54); var (top, band, rest, _) = Look(sun, pole);
        Check(Off(top, mid) < 12 && band > rest * 5, $"the Sun's sky: brightest {Off(top, mid):0.0} degrees from the middle of the Milky Way in Sagittarius, the band {band / Math.Max(1e-9, rest):0} times as bright as the sky by its poles ({ms:0} ms)");
        var real = Galaxy.Seen(1, Universe.Sun); double Between(string a, string b) => Off(real.First(t => t.Name == a).Dir, real.First(t => t.Name == b).Dir); double lm = Between("Large Magellanic Cloud", "Small Magellanic Cloud"), op = Between("Orion Nebula", "Pleiades"), an = Math.Abs(90 - Off(real.First(t => t.Name == "Andromeda Galaxy").Dir, pole)), ca = Math.Abs(90 - Off(real.First(t => t.Name == "Carina Nebula").Dir, pole)), pl = Math.Asin(real.First(t => t.Name == "Pleiades").Dir.Y) / Deg;
        Check(Math.Abs(lm - 20.8) < 1.5 && Math.Abs(op - 39.5) < 2 && Math.Abs(an - 21.6) < 1.5 && ca < 2 && Math.Abs(pl - 4.05) < .5, $"where they really are: the Magellanic Clouds {lm:0.0} degrees apart, Orion and the Pleiades {op:0.0}, Andromeda {an:0.0} off the band, Carina {ca:0.0}, the Pleiades {pl:0.0} over the planets' way");
        // ---- others
        int same = 0, shifted = 0; bool again = true; string few = ""; foreach (long star in new long[] { 3, 400, 90000 })
        {
            var a = Galaxy.Seen(5, star); again &= a.SequenceEqual(Galaxy.Seen(5, star)); long next = Universe.Near(5, Universe.Where(5, star), 25).First(n => n.star != star).star; var b = Galaxy.Seen(5, next); foreach (var t in a.Where(t => t.What != Galaxy.Kind.Galaxy)) if (b.Any(q => q.Name == t.Name)) same++; else shifted++; few += $"{a.Count} things, ";
            Check(a.Count is > 4 and <= Galaxy.Most && a.All(t => Math.Abs(t.Dir.Len - 1) < 1e-6 && Math.Abs(M.Dot(t.Dir, t.Side)) < 1e-6 && t.Wide > 0 && t.Bright > 0 && t.Flat is > 0 and <= 1), $"star 5-{star}: {string.Join(", ", a.Take(4).Select(t => $"{t.What} {t.Wide * 2 / Deg:0.0} deg"))}");
        }
        Check(again && same > shifted * 3, $"the same star, the same sky; of what one sees {same} are seen by its neighbour too, {shifted} not");
        { V3 m = Universe.Where(5, Universe.Middle); long over = Universe.CubeNumber((int)(m.X / 10 + 2500), 6500, (int)(m.Z / 10)) * Universe.PerCube; var from = Universe.Where(5, over) - m; var (_, _, _, part) = Look(Galaxy.Map(5, over, W, H), new V3(0, 1, 0)); Check(part is > .02 and < .5, $"from star 5-{over}, {from.Y:0} light years over the disc, it fills {part * 100:0} % of the sky"); }
        // ---- from far outside; another universe
        long far = 900_000_000_000_000; V3 at = Universe.Where(5, far) - Universe.Where(5, Universe.Middle); var seen = Galaxy.Map(5, far, W, H); var (_, _, _, lit) = Look(seen, new V3(0, 1, 0)); var home = Look(Galaxy.Map(5, 3, W, H), new V3(0, 1, 0)).lit; double wide = Math.Asin(Math.Min(1, 60000 / at.Len)) / Deg;
        Check(at.Len > 80000 && lit < home * .6 && lit > .001, $"from {at.Len:0} light years from the middle the galaxy fills {lit * 100:0.0} % of the sky (it is {wide * 2:0} degrees wide), from inside {home * 100:0} %");
        var o6 = Galaxy.Map(6, 3, 64, 32); var o5 = Galaxy.Map(5, 3, 64, 32); int differ = 0; for (int i = 0; i < o5.Length; i++) if (Math.Abs(o5[i] - o6[i]) > 8) differ++; Check(differ > o5.Length / 10, "another universe, another galaxy");
    }
}
