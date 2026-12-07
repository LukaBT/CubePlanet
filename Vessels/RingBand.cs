namespace CubePlanet;

/// <summary>
/// The curved band of a ring station (VESSELS.md section 18, step 1): cells that are curved wedges of a cylinder, like the planet's band
/// cells, so a ring's floor is perfectly round. Cell (i, j, k) is i around the ring, j layers inward from its outer face (block-local up
/// points at the axis: the floor of a spinning ring is layer 0) and k along the axis. Its block-local axes (x around, y inward, z along the
/// axis) are right-handed like the vessel's own. The band only spans the outer layers, where cells stay close to 1 m wide (cell width is
/// in proportion to the distance from the axis): never the thin wedges near the axis, which stays straight cubes.
/// <para>In the vessel's grid the band has its own range of cell coordinates: x = <see cref="Vessel.RX"/> + i (wrapping around: the cell
/// after N - 1 is 0), y = j, z = k, so storage, saving, block entities, machines and rooms work on ring cells as on any vessel cells.
/// <see cref="Vessel.Point"/> bends cell coordinates onto the ring (Vessel.ToWorld does it for every caller).</para>
/// </summary>
public sealed class RingBand
{
    /// <summary>Cells around; outer radius (m: layer 0's outer face); layers inward; cells along the axis.</summary>
    public readonly int N, T, W; public readonly double Rout;
    /// <summary>Where it sits in the vessel's local frame: its axis is along local z through (Cx, Cy); cell k = 0 starts at local z = Z0.</summary>
    public readonly double Cx, Cy, Z0;
    /// <summary>Angle of one cell around (rad).</summary>
    public readonly double Da;
    /// <summary>How much narrower than at the outer face cells may get at the band's inner face: 10 % by default (the user's choice), up to
    /// 25 % (thicker bands: a hall that leans more).</summary>
    public const double Narrowing = .10, MaxNarrowing = .25;
    /// <summary>The smallest ring: at a radius under 30 m even one deck narrows a lot and 1 g needs over 5 rpm.</summary>
    public const double MinRadius = 30;

    public RingBand(double rout, int t, int w, double cx = 0, double cy = 0, double z0 = 0, int n = 0)
    {
        if (rout < MinRadius) throw new ArgumentException($"a ring needs a radius of at least {MinRadius} m");
        if (t < 1 || t > MaxLayers(rout, MaxNarrowing)) throw new ArgumentException($"{t} layers: a ring of radius {rout} m takes 1 to {MaxLayers(rout, MaxNarrowing)}");
        if (w < 1) throw new ArgumentException("a ring needs a width");
        Rout = rout; T = t; W = w; Cx = cx; Cy = cy; Z0 = z0; N = n > 0 ? n : CellsAround(rout); Da = 2 * Math.PI / N;
    }

    // ---------- a hull's thin skin (VESSELS.md section 19, step 3) ----------
    /// <summary>A hull's skin, not a ring: one layer <see cref="Th"/> thick round the rocket's long axis (the vessel's local y), with the
    /// cube grid inside right up to it. Nothing of a ring's: it doesn't pin the centre of mass, its up isn't toward the axis, it takes air drag.</summary>
    public readonly bool Hull;
    /// <summary>Thickness of a layer (m): 1 for a ring's band, <see cref="SkinThickness"/> for a hull's skin.</summary>
    public readonly double Th = 1;
    /// <summary>The vessel axis the band goes round: 2 = z (rings), 1 = y (hulls: a rocket's long axis is its up). The band's own plane
    /// coordinates (p, q) and its along coordinate w are the vessel's (x, y, z) for z, (z, x, y) for y (cyclic: right-handed both).
    /// <see cref="Cx"/> and <see cref="Cy"/> are the axis' p and q, <see cref="Z0"/> where it starts along w.</summary>
    public readonly int Axis = 2;
    /// <summary>A hull skin is a 1/16 m panel (as thick as a plate: thicker than a step aboard, so nothing slips through it).</summary>
    public const double SkinThickness = 1.0 / 16;
    /// <summary>The thinnest hull: 2 m across.</summary>
    public const double MinHullRadius = 1;
    /// <summary>A hull's skin of radius r (to its outer face) and length w (cells along its axis, the vessel's y), its axis through vessel
    /// (x, z) = (ax, az) and starting at y = y0.</summary>
    public static RingBand HullSkin(double r, int w, double ax, double az, double y0, int n = 0) => new(r, w, ax, az, y0, n);
    RingBand(double r, int w, double ax, double az, double y0, int n)
    {
        if (r < MinHullRadius) throw new ArgumentException($"a hull needs a radius of at least {MinHullRadius} m ({2 * MinHullRadius:0} m across)");
        if (w < 1) throw new ArgumentException("a hull needs a length");
        Hull = true; Th = SkinThickness; Axis = 1; Rout = r; T = 1; W = w; Cx = az; Cy = ax; Z0 = y0; N = n > 0 ? n : CellsAround(r); Da = 2 * Math.PI / N;
    }
    /// <summary>The band's (p, q, w) to the vessel's (x, y, z).</summary>
    public V3 ToVessel(double p, double q, double w) => Axis == 2 ? new V3(p, q, w) : new V3(q, w, p);
    /// <summary>The vessel's (x, y, z) to the band's (p, q, w).</summary>
    public V3 FromVessel(V3 l) => Axis == 2 ? l : new V3(l.Z, l.X, l.Y);
    /// <summary>Is a straight cell's middle (vessel frame) inside the skin's circle (nearer the axis than its middle)?</summary>
    public bool Inside(V3 l) { V3 b = FromVessel(l); double dp = b.X - Cx, dq = b.Y - Cy; return dp * dp + dq * dq < Sq(Rout - Th / 2); }
    static double Sq(double v) => v * v;
    /// <summary>Cells around a ring of outer radius r: its outer cells ~1 m wide.</summary>
    public static int CellsAround(double r) => (int)Math.Round(2 * Math.PI * r);
    /// <summary>Most layers a ring of outer radius r can have while its inner cells are at most `narrowing` narrower than its outer ones.</summary>
    public static int MaxLayers(double r, double narrowing = Narrowing) => (int)Math.Floor(r * narrowing + 1e-9);
    /// <summary>Width (m, around) of a cell at distance rho from the axis.</summary>
    public double CellWidth(double rho) => rho * Da;
    /// <summary>Inner radius of the band (m).</summary>
    public double Rin => Rout - T * Th;
}
