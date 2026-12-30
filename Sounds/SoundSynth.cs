namespace CubePlanet;

/// <summary>Makes a sound from its parts (<see cref="SoundPart"/>): once, on the side, when it is first wanted. One that goes round (loop) has no seam: its notes turn a whole number of times in it, its noise is faded over into its own beginning.</summary>
public static class SoundSynth
{
    const int Rate = Mixer.Rate;
    /// <summary>How strong the loudest twentieth of a second of every sound is (of 1), so that a level in dB says how loud it is heard, whatever it is made of.</summary>
    public const double Strength = .126;

    /// <summary>A filter of the second order: only what is under (or over) f passes.</summary>
    struct Filter
    {
        double b0, b1, b2, a1, a2, x1, x2, y1, y2;
        public static Filter Make(double f, bool under)
        {
            double w = 2 * Math.PI * Math.Clamp(f, 5, Rate * .47) / Rate, c = Math.Cos(w), al = Math.Sin(w) / 1.4142, a0 = 1 + al, k = under ? (1 - c) / 2 : (1 + c) / 2; return new Filter { b0 = k / a0, b1 = (under ? 2 * k : -2 * k) / a0, b2 = k / a0, a1 = -2 * c / a0, a2 = (1 - al) / a0 };
        }
        public double Do(double x) { double y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2; x2 = x1; x1 = x; y2 = y1; y1 = y; return y; }
    }

    public static float[] Make(SoundDef d, int take)
    {
        bool round = d.Loop > 0; double secs = round ? d.Loop : Math.Clamp(d.Parts.Max(p => p.Ends), .02, 20); int n = (int)(secs * Rate); var o = new double[n]; uint seed = 2166136261; foreach (char c in d.IdName) seed = (seed ^ c) * 16777619; var rnd = new Random((int)(seed & 0x7FFFFFF) + take * 7919);
        foreach (var p in d.Parts)
        {
            var s = p.Make switch { SoundMake.Noise => Noise(p, n, round, rnd), SoundMake.Tone => Tone(p, n, round, secs, rnd), SoundMake.Metal => Metal(p, n, rnd), _ => Grains(p, n, round, secs, rnd) };
            // (each part as strong as the next where "loud" says nothing: what it is made of does not matter)
            double k = Math.Pow(10, p.Loud / 20) / Math.Max(1e-9, Strongest(s)); if (p.Make != SoundMake.Metal && p.Make != SoundMake.Grains || p.Beat > 0) Shape(p, s, round, secs, rnd, p.Make != SoundMake.Metal && p.Make != SoundMake.Grains);
            for (int i = 0; i < n; i++) o[i] += s[i] * k;
        }
        var f = new float[n]; for (int i = 0; i < n; i++) f[i] = (float)o[i]; if (!round) { int e = Math.Min(n / 4, Rate / 200); for (int i = 0; i < e; i++) f[n - 1 - i] *= i / (float)e; } return Even(f);
    }
    /// <summary>As strong as all others.</summary>
    public static float[] Even(float[] f)
    {
        double s = 0; var d = new double[f.Length]; float top = 1e-9f; for (int i = 0; i < f.Length; i++) { d[i] = f[i]; top = Math.Max(top, Math.Abs(f[i])); } s = Strongest(d); if (s < 1e-9) return f; float k = (float)Math.Min(Strength / s, .95 / top); for (int i = 0; i < f.Length; i++) f[i] *= k; return f;
    }
    /// <summary>The mean strength of its loudest twentieth of a second.</summary>
    public static double Strongest(double[] s)
    {
        int w = Math.Min(s.Length, Rate / 20); double sum = 0, best = 0; for (int i = 0; i < s.Length; i++) { sum += s[i] * s[i]; if (i >= w) sum -= s[i - w] * s[i - w]; if (i >= w - 1) best = Math.Max(best, sum); } return Math.Sqrt(best / w);
    }

    static double[] Noise(SoundPart p, int n, bool round, Random r)
    {
        int over = round ? Math.Min(n / 3, Rate / 2) : 0, warm = Rate / 20; var hi = Filter.Make(p.Low, false); var lo = Filter.Make(p.High, true); var s = new double[n + over]; for (int i = -warm; i < s.Length; i++) { double y = lo.Do(hi.Do(r.NextDouble() * 2 - 1)); if (i >= 0) s[i] = y; }
        if (over == 0) return s; var o = new double[n]; Array.Copy(s, o, n); for (int i = 0; i < over; i++) { double q = (i + .5) / over * Math.PI / 2; o[i] = s[i] * Math.Sin(q) + s[n + i] * Math.Cos(q); } return o; // (what comes after its end, faded over into its beginning)
    }
    static double[] Tone(SoundPart p, int n, bool round, double secs, Random r)
    {
        var s = new double[n]; double f0 = round ? Math.Max(1, Math.Round(p.Pitch * secs)) / secs : p.Pitch, len = Math.Max(1e-3, p.Attack + p.Hold + p.Fade), bend = round ? 0 : Math.Log(p.PitchTo / p.Pitch) / len;
        for (int h = 1; h <= p.Harmonics; h++) { if (f0 * h > Rate * .45) break; double ph = r.NextDouble() * 6.283, a = 1.0 / h; for (int i = 0; i < n; i++) { double t = (double)i / Rate - (round ? 0 : p.At); if (t < 0) continue; double turns = Math.Abs(bend) < 1e-9 ? f0 * t : f0 * (Math.Exp(bend * Math.Min(t, len)) - 1) / bend; s[i] += Math.Sin(6.283185307 * h * turns + ph) * a; } }
        return s;
    }
    static double[] Metal(SoundPart p, int n, Random r)
    {
        double[] over = { 1, 2.32, 3.86, 5.71, 7.9, 10.4, 13.1 }; var s = new double[n]; for (int m = 0; m < over.Length; m++)
        {
            double f = p.Pitch * over[m] * (.97 + .06 * r.NextDouble()), a = Math.Pow(m + 1, -.7) * (.7 + .6 * r.NextDouble()), fade = p.Fade / (1 + .6 * m), ph = r.NextDouble() * 6.283; if (f > Rate * .45) break;
            for (int i = (int)(p.At * Rate); i < n; i++) { double t = (double)i / Rate - p.At; s[i] += Math.Sin(6.283185307 * f * t + ph) * a * Math.Min(1, t / Math.Max(1e-4, p.Attack)) * Math.Exp(-6.9 * t / fade); }
        }
        return s;
    }
    static double[] Grains(SoundPart p, int n, bool round, double secs, Random r)
    {
        var s = new double[n]; int many = (int)Math.Round(p.Count * (round ? secs : 1)), len = Math.Max(8, (int)(p.Grain * 1.3 * Rate)); double span = p.Attack + p.Hold + p.Fade; if (n < 2) return s;
        for (int g = 0; g < many; g++)
        {
            double q = r.NextDouble(), at = round ? q * secs : p.At + Math.Pow(q, 1.7) * Math.Max(0, span - p.Grain), f = p.Low * Math.Pow(p.High / p.Low, r.NextDouble()), a = Math.Pow(r.NextDouble(), 2) + .1, ph = r.NextDouble() * 6.283; if (!round) a *= Math.Exp(-2.5 * q); int i0 = (int)(at * Rate);
            for (int i = 0; i < len; i++) { int j = i0 + i; if (j >= n) { if (!round) break; j %= n; } double t = (double)i / Rate; s[j] += (Math.Sin(6.283185307 * f * t + ph) + (r.NextDouble() - .5)) * a * Math.Min(1, t * 4000) * Math.Exp(-6.9 * t / p.Grain); }
        }
        return s;
    }
    /// <summary>How it comes and goes; its beat (so many a second, how deep) and its slow, uneven swelling.</summary>
    static void Shape(SoundPart p, double[] s, bool round, double secs, Random r, bool envelope)
    {
        double beat = round && p.Beat > 0 ? Math.Max(1, Math.Round(p.Beat * secs)) / secs : p.Beat, ph1 = r.NextDouble() * 6.283, ph2 = r.NextDouble() * 6.283, ph3 = r.NextDouble() * 6.283; double Slow(double per) => round ? Math.Max(1, Math.Round(secs / per)) / secs : 1 / per; double w1 = Slow(p.Period), w2 = Slow(p.Period * .61), w3 = Slow(p.Period * .27);
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / Rate, e = 1; if (!round && envelope) { double u = t - p.At; e = u < 0 ? 0 : u < p.Attack ? u / p.Attack : u < p.Attack + p.Hold ? 1 : Math.Exp(-6.9 * (u - p.Attack - p.Hold) / p.Fade); }
            if (beat > 0) { double b = .5 + .5 * Math.Cos(6.283185307 * beat * t); e *= 1 - p.Depth * (1 - b * b); }
            if (p.Swell > 0) e *= 1 - p.Swell * (.5 + (.5 * Math.Sin(6.283185307 * w1 * t + ph1) + .33 * Math.Sin(6.283185307 * w2 * t + ph2) + .17 * Math.Sin(6.283185307 * w3 * t + ph3)) * .5);
            s[i] *= e;
        }
    }
}
