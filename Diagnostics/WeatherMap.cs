namespace CubePlanet;

/// <summary>--weathermap file.png (no window; with --planet, --radius, --seed): the planet's weather at nine hours of its year, one after the other, and what can be held against the real one: how much of it
/// has rain, storms, snow and dust, by latitude, season and hour, and how the wind blows.</summary>
public static class WeatherMap
{
    public static int Run(double radius, int seed, string png, PlanetDef planet)
    {
        World.InitWorldData(radius, seed, planet); Weather.Level = 2; const int W = Orrery.MapW, H = Orrery.MapH; double y0 = Orrery.Hours, year = Orrery.Planet.YearHours, day = double.IsInfinity(Orrery.NoonHours) ? 24 : Orrery.NoonHours; var all = new byte[W * 3 * H * 3 * 4]; var clock = System.Diagnostics.Stopwatch.StartNew(); Weather.Map(y0); double first = clock.Elapsed.TotalMilliseconds; clock.Restart(); Weather.Map(y0); double each = clock.Elapsed.TotalMilliseconds;
        for (int i = 0; i < 9; i++)
        {
            double at = i < 3 ? y0 + i * .6 : i < 6 ? y0 + 6 + (i - 3) * 3 : y0 + year * (i - 5) / 4; var m = Weather.Map(at); for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                {
                    double la = Math.PI / 2 - (y + .5) * Math.PI / H, lo = (x + .5) * 2 * Math.PI / W - Math.PI; PlanetTerrain.Land(Math.Cos(la) * Math.Sin(lo), Math.Sin(la), Math.Cos(la) * Math.Cos(lo), 9000); int k = (y * W + x) * 4, o = ((i / 3 * H + y) * W * 3 + i % 3 * W + x) * 4; bool sea = TerrainGen.gH < 0 && World.Planet.Sea > 0; var c = sea ? new[] { 24, 52, 104 } : TileColor(TerrainGen.gT);
                    double cl = Math.Clamp(m[k] / 255.0 * 1.5 - .45, 0, .95), rn = m[k + 1] / 255.0, du = m[k + 2] / 255.0, sn = Math.Max(0, m[k + 3] - 128) / 127.0; for (int q = 0; q < 3; q++) { double v = c[q]; v += (new[] { 235, 240, 250 }[q] - v) * sn * .8; v += (new[] { 214, 150, 90 }[q] - v) * du; v += (245 - v) * cl; v += (new[] { 60, 70, 120 }[q] - v) * Math.Min(1, rn * 1.3); all[o + q] = (byte)Math.Clamp(v, 0, 255); } all[o + 3] = 255;
                }
        }
        Png.WriteRgba(png, all, W * 3, H * 3);
        { double la = .7528, lo = 1.2925; V3 u = new(Math.Cos(la) * Math.Sin(lo), Math.Sin(la), Math.Cos(la) * Math.Cos(lo)); Console.WriteLine($"WEATHER at one place, hour {y0:0.0}, s {y0 / Orrery.HoursPerSecond:0}: " + string.Join(" ", new[] { 0, 1e-9, .001, .002, .004, .008, .016, .1, .3, .6, 1 }.Select(x => $"+{x}: {Weather.At(u * World.R, y0 + x).Rain:0.000}/{Weather.At(u * World.R, y0 + x).Cover:0.000}")) + $"; now {Weather.At(u * World.R).Rain:0.000}, 100 m higher {Weather.At(u * (World.R + 100)).Rain:0.000}"); }
        // ---- how much of it, where and when
        var rnd = new Random(5); int n = 60000; double[] band = new double[9], rain = new double[9], wind = new double[9], ew = new double[9], storm = new double[9]; var byHour = new double[8]; var hours = new double[8]; double winter = 0, summer = 0, wn = 0, sn2 = 0, dust = 0, fog = 0, snow = 0, any = 0, hard = 0, cover = 0, top = 0, st = 0; object key = new(); int bad = 0;
        var at2 = Enumerable.Range(0, n).Select(i => (y: rnd.NextDouble() * 2 - 1, a: rnd.NextDouble() * 2 * Math.PI, t: rnd.NextDouble() * year)).ToArray();
        Parallel.For(0, n, i =>
        {
            var (y, a, t) = at2[i]; double q = Math.Sqrt(1 - y * y); V3 u = new(q * Math.Sin(a), y, q * Math.Cos(a)); var w = Weather.At(u * World.R, y0 + t); V3 E = new(Math.Cos(a), 0, -Math.Sin(a)); int b = (int)Math.Min(8, (y + 1) * 4.5); var (sun, _, late, _) = Orrery.SunThen(y0 + t); double hr = 12 + (sun - Math.Atan2(u.Z, u.X)) / (2 * Math.PI) * 24; hr -= 24 * Math.Floor(hr / 24); bool wet = w.Rain > .1; if (double.IsNaN(w.Wind.Len + w.Rain + w.T)) lock (key) if (bad++ < 3) Console.WriteLine($"WEATHER NAN at latitude {Math.Asin(y) * 180 / Math.PI:0.000}: {w}");
            lock (key) { band[b]++; if (wet) rain[b]++; storm[b] += w.Storm > .3 ? 1 : 0; wind[b] += w.Wind.Len; ew[b] += M.Dot(w.Wind, E); hours[(int)(hr / 3) % 8]++; if (w.Storm > .3) byHour[(int)(hr / 3) % 8]++; any += wet ? 1 : 0; hard += w.Rain > .6 ? 1 : 0; cover += w.Cover > .05 ? 1 : 0; dust += w.Dust > .3 ? 1 : 0; fog += w.Fog > .3 ? 1 : 0; snow += w.Falls == Weather.Fall.Snow && wet ? 1 : 0; st += w.Storm > .3 ? 1 : 0; top = Math.Max(top, w.Wind.Len * w.Gust); if (Math.Abs(y) is > .5 and < .85) { if (Math.Sign(y) * late > .1) { sn2++; summer += w.Wind.Len; } else if (Math.Sign(y) * late < -.1) { wn++; winter += w.Wind.Len; } } }
        });
        string P(double v) => $"{100 * v:0.0} %"; Console.WriteLine($"WEATHER {World.Planet.Name}: map {each:0} ms (the first {first:0}); clouded {P(cover / n)}, rain or snow {P(any / n)} (hard {P(hard / n)}, snow {P(snow / n)}), thunder {P(st / n)}, fog {P(fog / n)}, dust {P(dust / n)}; strongest gust {top:0} m/s; middle latitudes' wind {winter / Math.Max(1, wn):0.0} in winter, {summer / Math.Max(1, sn2):0.0} in summer");
        Console.WriteLine("WEATHER south to north, ninths of it: rain " + string.Join(" ", rain.Select((v, i) => $"{100 * v / band[i]:0}")) + " %; thunder " + string.Join(" ", storm.Select((v, i) => $"{100 * v / band[i]:0.0}")) + " %; wind " + string.Join(" ", wind.Select((v, i) => $"{v / band[i]:0.0}")) + "; from the west " + string.Join(" ", ew.Select((v, i) => $"{v / band[i]:0.0}")));
        Console.WriteLine("WEATHER thunder by the hour (0, 3, 6 ...): " + string.Join(" ", byHour.Select((v, i) => $"{100 * v / hours[i]:0.0}")) + " %"); return 0;
    }
}
