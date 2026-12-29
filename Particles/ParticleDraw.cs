namespace CubePlanet;

/// <summary>
/// Draws the particles (particle.vert, particle.frag): each a soft picture that faces the camera, worked out by the graphics card from noise, the far ones first, over the finished picture behind what is nearer. One draw for all of them. The
/// cubes (<see cref="ParticleLook.Cube"/>: bits of blocks) are drawn with the other moving things (MovingParts). What is worked out from the clock instead of stepped (geysers, sprinklers, engines' jets, liquid on its way through the air) is put in
/// here each frame too, looking as its kind in particle_definitions.txt says.
/// </summary>
public static class ParticleDraw
{
    /// <summary>Floats of one particle for the graphics card, and the most drawn in a frame.</summary>
    const int F = 20, Most = 16000; static float[] put = new float[F * 2048], sorted = new float[F * 2048]; static float[] key = new float[2048]; static int[] order = new int[2048]; static int n;
    /// <summary>Drawn last frame; milliseconds it took to get them ready.</summary>
    public static int Drawn; public static double Ms;
    internal static Pipe Pipe; static V3 cam; static double tanH, edge; static float[] tint;

    /// <summary>One picture. at: from the camera; along: which way it is long, and how long (none: it faces the camera, turned by turn).</summary>
    static void Put(ParticleKind k, V3 at, double size, V3 along, double turn, double q, double t, float seed, int block, float lamp, float sky, double alpha = 1)
    {
        double d = at.Len, len = along.Len; if (n >= Most || size <= 0 || M.Dot(at, C.f) < -(size + len) || (size + len) < d * edge) return; double al = k.Opacity.At(q) * alpha; float heat = k.Heat.At(q); if (al < .004 && heat <= 0) return;
        if ((n + 1) * F > put.Length) { Array.Resize(ref put, put.Length * 2); Array.Resize(ref key, key.Length * 2); Array.Resize(ref order, order.Length * 2); }
        float r = k.Colour[0].At(q), g = k.Colour[1].At(q), b = k.Colour[2].At(q); if (k.BlockColour) { var c = ColourOf(block); r *= c.r; g *= c.g; b *= c.b; }
        int o = n * F; put[o] = (float)at.X; put[o + 1] = (float)at.Y; put[o + 2] = (float)at.Z; put[o + 3] = (float)size; put[o + 4] = (float)along.X; put[o + 5] = (float)along.Y; put[o + 6] = (float)along.Z; put[o + 7] = (float)turn; put[o + 8] = r; put[o + 9] = g; put[o + 10] = b; put[o + 11] = (float)al;
        put[o + 12] = heat; put[o + 13] = (int)k.Look; put[o + 14] = seed; put[o + 15] = (float)(k.Soft * Math.Max(.2, size)); put[o + 16] = (float)(t * k.Churn); put[o + 17] = lamp; put[o + 18] = sky; put[o + 19] = k.Lit ? 1 : 0; key[n] = (float)-d; order[n] = n; n++;
    }
    /// <summary>One worked out elsewhere, of a kind of the file: q: how much of its life is gone.</summary>
    public static void Put(string kind, V3 world, double size, double q, float seed, V3 along = default, int block = 0, double alpha = 1, float sky = 1) { if (ParticleDefs.Kinds.TryGetValue(kind, out var k)) Put(k, world - cam, size * k.Grow.At(q), along, seed * 6.283 + q * k.Spin.Lo * 6.283, q, q * 4, seed, block, 0, sky, alpha); }

    /// <summary>The mean colour of a block's texture, as light.</summary>
    static (float r, float g, float b) ColourOf(int block)
    {
        if (block <= 0 || DEFS[block] == null) return (.35f, .33f, .3f); int N = GameAssets.BlockLayerCount, W = GameAssets.BlockTexW * GameAssets.BlockTexH * 4; if (tint == null || tint.Length != N * 3) { tint = new float[N * 3]; Array.Fill(tint, -1); }
        int l = (int)TEXF[block * 6 + 2]; if (l < 0 || l >= N) return (.35f, .33f, .3f); if (tint[l * 3] < 0) { double r = 0, g = 0, b = 0, a = 1e-6; for (int i = l * W; i < (l + 1) * W; i += 4) { double w = GameAssets.BlockLayers[i + 3] / 255.0; r += w * Math.Pow(GameAssets.BlockLayers[i] / 255.0, 2.2); g += w * Math.Pow(GameAssets.BlockLayers[i + 1] / 255.0, 2.2); b += w * Math.Pow(GameAssets.BlockLayers[i + 2] / 255.0, 2.2); a += w; } tint[l * 3] = (float)(r / a); tint[l * 3 + 1] = (float)(g / a); tint[l * 3 + 2] = (float)(b / a); }
        return (tint[l * 3], tint[l * 3 + 1], tint[l * 3 + 2]);
    }

    /// <summary>Everything seen this frame, gathered, put in order and drawn (in the last pass, over the picture put together there).</summary>
    internal static void Draw()
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); n = 0; cam = new(C.x, C.y, C.z); tanH = Math.Tan(C.fov / 2); edge = tanH / Math.Max(1, Renderer.VH) * .7; // (smaller than this share of its distance: under a pixel)
        foreach (ref readonly var b in Particles.All)
        {
            var k = b.Kind; if (b.T < 0 || k.Look == ParticleLook.Cube) continue; var s = b.Air.Ship; V3 at = (s != null ? s.ToWorld(b.P) : b.P) - cam, v = s != null ? s.DirToWorld(b.V) : b.V; double q = b.T / b.Life, size = b.Size * k.Grow.At(q); V3 along = default;
            if (k.Look == ParticleLook.Flame) { V3 up = s != null ? s.DirToWorld(b.Air.Up) : b.Air.Up; along = M.Nrm(up + v * .12) * (size * k.Tall); }
            else if (k.Stretch > 0 && v.Len > 1e-3) along = v * k.Stretch + M.Nrm(v) * size;
            Put(k, at, size, along, b.Turn, q, b.T, b.Seed, b.Block, b.Air.Lamp, b.Air.Sky);
        }
        Pouring.Draw(); Geysers.Draw(cam); Sprinkling(); Jets(); Drawn = n;
        if (n > 0)
        {
            Array.Sort(key, order, 0, n); if (sorted.Length < put.Length) sorted = new float[put.Length]; for (int i = 0; i < n; i++) Array.Copy(put, order[i] * F, sorted, i * F, F);
            Gpu.Bind(Pipe); Gpu.DrawInstanced(sorted.AsSpan(0, n * F), 6, (uint)n);
        }
        Ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    }

    /// <summary>Sprinklers that just sprayed: drops in turning arcs to the edge of their reach.</summary>
    static void Sprinkling()
    {
        double t = Environment.TickCount64 / 1000.0; foreach (var e in MovingParts.Sprinklers)
        {
            if (e.Num("spray") <= 0 || BEH[e.BlockId] is not SprinklerBehavior || e.Pos.InCore || !e.Pos.Loaded || (e.Pos.Center - cam).Len > 90) continue; const int N = 60;
            for (int i = 0; i < N; i++)
            {
                double ph = (t * .8 + i * .618) % 1, ang = i * (2 * PI / N) * 3 + t * 1.3; V3 At(double p) { double d = p * SprinklerBehavior.Reach; return MovingParts.PointOf(e.Pos, .5 + Math.Cos(ang) * d, .65 + 2.6 * p - 3.2 * p * p, .5 + Math.Sin(ang) * d); }
                V3 a = At(ph), way = At(ph + .02) - a; Put("drop", a, .03, ph * .8, i * .618f % 1, way * .8);
            }
        }
    }

    /// <summary>The jets of burning engines: long in thick air, wide and thin where there is none; a thruster's short and pale.</summary>
    static void Jets()
    {
        double t = Environment.TickCount64 * .001; foreach (var v in Vessels.All)
        {
            if (v.Engines.Count == 0 || v.Throttle <= 0 && v.Trans.Len2 <= 0 || (v.Pos - cam).Len > 60000) continue; double thick = Math.Clamp(VesselPhysics.DensityAt(v.ToWorld(v.CoM)) / Atmosphere.StdDensity, 0, 1), wide = 1 + 2.2 * Math.Pow(1 - thick, 6); int i = 0; var engines = VesselPhysics.Get(v).Engines; int lit = 0; foreach (var e in engines) if (e.Fire > 0 && !e.D.Rcs) lit++; double each = 1 / Math.Pow(Math.Max(1, lit), .55); /* (many beside each other are one flame, not a white one) */
            foreach (var e in engines)
            {
                i++; if (e.Fire <= 0) continue; var d = e.D; V3 way = v.DirToWorld(e.Dir) * -1, at = v.ToWorld(e.At) + way * .45; double flick = .92 + .08 * Math.Sin(t * 47 + i * 2.4), size = d.Rcs ? .13 : .42 * Math.Max(1, Math.Sqrt(Math.Sqrt(d.ThrustVac / 2e5)));
                double len = (d.Rcs ? .5 + .6 * e.Fire : Math.Clamp(.021 * Math.Sqrt(Math.Max(0, d.ThrustVac) * e.Fire), .6, 45)) * flick; string kind = d.Rcs ? "jet_thruster" : d.AirBreathing ? "jet_turbine" : d.Power > 0 ? "jet_ion" : "jet"; float seed = i * .37f % 1;
                // (its picture is drawn from its middle)
                Put(kind, at + way * (len * .5), size * wide, 1 - e.Fire, seed, way * (len * .5), alpha: d.Rcs ? .55 + .45 * thick : (.35 + .65 * thick) * each); if (!d.Rcs) Put("jet_glow", at + way * .2, size * 2.6 * wide, 1 - e.Fire, seed, alpha: each);
            }
        }
    }
}
