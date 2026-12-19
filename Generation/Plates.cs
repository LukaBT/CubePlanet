namespace CubePlanet;

/// <summary>
/// The plates a planet's crust is in (terrain version 3): two dozen pieces of unlike sizes, each turning slowly about a pole of its own, some carrying
/// continents, some sea floor. Where two meet, how they move against each other makes what is there: pushed together, mountains on land and trenches and
/// island arcs at sea; pulled apart, rifts and the ridges down the middle of oceans. Each place feels every plate by how near it is (w = exp(-distance /
/// <see cref="Soft"/>)), so nothing starts or ends at a line, corners of three plates included.
/// </summary>
public static class Plates
{
    public const int Most = 26; public const double Soft = .042;
    static int n; static V3[] at, spin; static double[] size, kont;
    [ThreadStatic] public static double Push, Trench, Pull, Rift, Kont;

    public static void Make(int seed, bool moving)
    {
        var r = new Random(seed * 31 + 7); n = moving ? Most : 10; at = new V3[n]; spin = new V3[n]; size = new double[n]; kont = new double[n];
        V3 Any() { double y = r.NextDouble() * 2 - 1, a = r.NextDouble() * 2 * PI, q = Math.Sqrt(1 - y * y); return new V3(q * Math.Cos(a), y, q * Math.Sin(a)); }
        for (int i = 0; i < n; i++)
        {
            // each as far from the others as the best of some tries: no two on top of each other
            V3 best = Any(); double bd = -1; for (int t = 0; t < 12; t++) { V3 c = Any(); double d = 9; for (int j = 0; j < i; j++) d = Math.Min(d, (c - at[j]).Len); if (d > bd) { bd = d; best = c; } }
            at[i] = best; size[i] = (i < n / 3 ? .24 : i < n * 2 / 3 ? .1 : -.02) + .08 * r.NextDouble(); spin[i] = moving ? Any() * (.35 + .65 * r.NextDouble()) : new V3(); kont[i] = i % 5 is 0 or 2 ? .8 + .4 * r.NextDouble() : -.75 + .4 * r.NextDouble();
        }
    }
    /// <summary>What the plates do at u (a direction; a little off length 1 doesn't matter).</summary>
    public static void At(V3 u)
    {
        Span<double> w = stackalloc double[Most]; Span<int> who = stackalloc int[Most]; int m = 0; double least = 1e9; V3 p = M.Nrm(u);
        for (int i = 0; i < n; i++) { w[i] = Math.Acos(Math.Clamp(M.Dot(p, at[i]), -1, 1)) - size[i]; if (w[i] < least) least = w[i]; }
        double sum = 0, k = 0; for (int i = 0; i < n; i++) { double d = (w[i] - least) / Soft; if (d > 9) continue; double e = Math.Exp(-d); sum += e; k += e * kont[i]; who[m] = i; w[m++] = e; }
        Kont = k / sum; Push = Trench = Pull = Rift = 0; if (m < 2) return; double s2 = 4 / (sum * sum);
        for (int a = 0; a < m; a++) for (int b = a + 1; b < m; b++)
            {
                double near = w[a] * w[b] * s2; if (near < 1e-4) continue; int i = who[a], j = who[b]; V3 t = at[j] - at[i]; double len = t.Len; if (len < 1e-9) continue;
                // how fast plate i comes at plate j here
                double c = M.Dot(M.Cross(spin[i], p) - M.Cross(spin[j], p), t) / len, sharp = near * near; sharp *= sharp;
                if (c > 0) { Push += near * c; Trench += sharp * c; } else { Pull -= near * c; Rift -= sharp * c; }
            }
    }
    /// <summary>How plate i of the one u is on moves there (a direction along the ground; its speed): where a volcano over a hot spot is carried.</summary>
    public static V3 Drift(V3 u) { int b = 0; double bd = 1e9; for (int i = 0; i < n; i++) { double d = Math.Acos(Math.Clamp(M.Dot(u, at[i]), -1, 1)) - size[i]; if (d < bd) { bd = d; b = i; } } return M.Cross(spin[b], u); }
}
