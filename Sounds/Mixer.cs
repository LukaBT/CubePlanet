namespace CubePlanet;

/// <summary>
/// Puts together what is heard: voices (a sound being played, how loud in each ear, how fast, how muffled), the echo of the room one is in, and a limit so that nothing ever clips. It knows nothing of the world (<see cref="Sounds"/> does)
/// and makes no garbage: <see cref="SoundOut"/>'s thread runs it every hundredth of a second.
/// </summary>
public static class Mixer
{
    public const int Rate = 48000;
    /// <summary>One being played. The game sets where it should be (L, R: how loud, 0 to 1 and more; Speed: 1 as made; Cut: what is higher than that is lost, Hz); it glides there in some hundredths of a second.</summary>
    public sealed class Voice
    {
        public float L, R, Speed = 1, Cut = 20000; public bool Over; internal bool Stop; internal float[] S; internal bool Round, Fresh = true; internal double At; internal float l, r, sp, cut, a1, a2;
        /// <summary>Fades out in a moment and is gone.</summary>
        public void End() => Stop = true;
    }
    static readonly object gate = new(); static readonly List<Voice> all = new(); static Voice[] run = new Voice[64]; static float env, wet, wetTo, back = .7f, backTo = .7f; public const int Most = 72;
    public static int Voices { get { lock (gate) return all.Count; } }
    /// <summary>The loudest since it was last asked (0 to 1), and the milliseconds the last piece took.</summary>
    public static float Peak; public static double Ms;

    public static Voice Start(float[] s, bool round, float l, float r, float speed, float cut, double from = 0)
    {
        if (s == null || s.Length < 4) return null; var v = new Voice { S = s, Round = round, L = l, R = r, Speed = speed, Cut = cut, At = round ? from * s.Length % s.Length : 0 }; lock (gate) { if (all.Count >= Most) return null; all.Add(v); } return v;
    }
    public static void Clear(bool now = false) { lock (gate) { if (now) all.Clear(); else foreach (var v in all) v.Stop = true; } if (now) { env = wet = 0; foreach (var c in combs) Array.Clear(c.B); } }
    /// <summary>The echo: how much of it (0: none, in the open), and how long it lasts (s).</summary>
    public static void Room(double much, double secs) { wetTo = (float)much; backTo = (float)Math.Clamp(Math.Pow(.001, .035 / Math.Max(.05, secs)), 0, .93); }

    sealed class Comb { public float[] B; public int I; public float Dull; }
    static readonly Comb[] combs = new[] { 1693, 1759, 1621, 1547, 1718, 1784, 1646, 1572 }.Select(n => new Comb { B = new float[n] }).ToArray(); // (four for each ear)

    /// <summary>The next n moments, left and right in turn.</summary>
    public static void Render(float[] o, int n)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); Array.Clear(o, 0, n * 2); int k; lock (gate) { all.RemoveAll(static v => v.Over); k = all.Count; if (run.Length < k) run = new Voice[k * 2]; all.CopyTo(run); }
        for (int i = 0; i < k; i++) { One(run[i], o, n); run[i] = null; }
        float ease = 1 - MathF.Exp(-n / (.25f * Rate)); wet += (wetTo - wet) * ease; back += (backTo - back) * ease; if (wet > .002f) Echo(o, n);
        // never louder than it can be: turned down at once, back up slowly
        float up = MathF.Exp(-1 / (.35f * Rate)), top = 0; for (int i = 0; i < n; i++) { float a = Math.Max(Math.Abs(o[i * 2]), Math.Abs(o[i * 2 + 1])); env = Math.Max(a, env * up); if (env > .89f) { float g = .89f / env; o[i * 2] *= g; o[i * 2 + 1] *= g; a *= g; } if (a > top) top = a; }
        Peak = Math.Max(Peak, top); Ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    }
    static void One(Voice v, float[] o, int n)
    {
        float tl = v.Stop ? 0 : v.L, tr = v.Stop ? 0 : v.R; if (v.Fresh) { v.Fresh = false; v.sp = v.Speed; v.cut = v.Cut; if (!v.Round) { v.l = tl; v.r = tr; } }
        // (towards where it should be: most of the way in 30 ms)
        float ease = 1 - MathF.Exp(-n / (.03f * Rate)), l1 = v.l + (tl - v.l) * ease, r1 = v.r + (tr - v.r) * ease; v.sp += (v.Speed - v.sp) * ease; v.cut += (v.Cut - v.cut) * ease; if (v.Stop && l1 < 1e-4f && r1 < 1e-4f) { v.Over = true; return; }
        float dl = (l1 - v.l) / n, dr = (r1 - v.r) / n, l = v.l, r = v.r, a1 = v.a1, a2 = v.a2, f = 1 - MathF.Exp(-6.2831853f * Math.Clamp(v.cut, 20, 20000) / Rate); bool clear = v.cut > 17000; var s = v.S; int len = s.Length; double at = v.At, step = Math.Clamp(v.sp, .05f, 8f); v.l = l1; v.r = r1;
        if (v.Round && l < 1e-5f && r < 1e-5f && l1 < 1e-5f && r1 < 1e-5f) { v.At = (at + step * n) % len; return; }
        for (int i = 0; i < n; i++)
        {
            int j = (int)at; float q = (float)(at - j), x; if (v.Round) x = s[j] + (s[j + 1 < len ? j + 1 : 0] - s[j]) * q; else { if (j + 1 >= len) { v.Over = true; break; } x = s[j] + (s[j + 1] - s[j]) * q; }
            a1 += (x - a1) * f + 1e-20f; a2 += (a1 - a2) * f; if (!clear) x = a2; l += dl; r += dr; o[i * 2] += x * l; o[i * 2 + 1] += x * r; at += step; if (v.Round && at >= len) at -= len;
        }
        v.At = at; v.a1 = a1; v.a2 = a2;
    }
    static void Echo(float[] o, int n)
    {
        for (int i = 0; i < n; i++)
        {
            float x = (o[i * 2] + o[i * 2 + 1]) * .5f, a = 0, b = 0; for (int c = 0; c < 8; c++) { var q = combs[c]; float y = q.B[q.I]; q.Dull += (y - q.Dull) * .55f + 1e-20f; q.B[q.I] = x + q.Dull * back; if (++q.I >= q.B.Length) q.I = 0; if (c < 4) a += y; else b += y; }
            o[i * 2] += a * wet * .3f; o[i * 2 + 1] += b * wet * .3f;
        }
    }
}
