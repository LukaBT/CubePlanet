namespace CubePlanet;

/// <summary>A distant-terrain patch on the GPU.</summary>
public class LodMesh { public GAlloc a; public int t; public V3 o; public double tm;
    /// <summary>The sphere that holds it, and how high its highest point is over the sea's level.</summary>
    public V3 c; public double r, top;
    public static LodMesh Of(float[] vd, V3 o)
    {
        V3 lo = new(1e18, 1e18, 1e18), hi = -lo; double top = 0; for (int i = 0; i < vd.Length; i += 12) { V3 p = new(vd[i], vd[i + 1], vd[i + 2]); lo = new(Math.Min(lo.X, p.X), Math.Min(lo.Y, p.Y), Math.Min(lo.Z, p.Z)); hi = new(Math.Max(hi.X, p.X), Math.Max(hi.Y, p.Y), Math.Max(hi.Z, p.Z)); top = Math.Max(top, (o + p).Len - World.R); }
        // (its sea is drawn from the same corners, put on the sea's level: room for that)
        return new() { c = o + (lo + hi) * .5, r = (hi - lo).Len * .5 + Math.Max(0, World.R - (o + (lo + hi) * .5).Len) + 8, top = top + 4 };
    }
}
