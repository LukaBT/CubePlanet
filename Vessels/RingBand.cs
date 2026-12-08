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
    /// <param name="nose">its last `nose` cells along are a pointed nose (a tangent ogive to a point at its end: VESSELS.md section 19,
    /// step 5), at least its radius long; 0: a plain cylinder</param>
    /// <param name="tip">the nose's radius at its top (m): 0 a point; more, a blunt top cut flat there (a cap and a docking hatch on it)</param>
    /// <param name="asSaved">as it was saved, unchecked (a nose broken off leaves a short one with a wide top: <see cref="Trimmed"/>)</param>
    public static RingBand HullSkin(double r, int w, double ax, double az, double y0, int n = 0, int nose = 0, double tip = 0, bool asSaved = false) => new(r, w, ax, az, y0, n, nose, tip, !asSaved);
    RingBand(double r, int w, double ax, double az, double y0, int n, int nose, double tip, bool check = true)
    {
        if (!check) goto made;
        if (r < MinHullRadius) throw new ArgumentException($"a hull needs a radius of at least {MinHullRadius} m ({2 * MinHullRadius:0} m across)");
        if (w < 1) throw new ArgumentException("a hull needs a length");
        if (tip < 0 || tip > 0 && nose > 0 && tip > r - .5) throw new ArgumentException($"a nose's top {2 * tip:0.#} m across: under the hull's {2 * r - 1:0.#}");
        if (nose < 0 || nose > w || nose > 0 && nose < r - tip) throw new ArgumentException($"a nose {nose} m long: at least {r - tip:0.#} m, at most the hull");
        made: Hull = true; Th = SkinThickness; Axis = 1; Rout = r; T = 1; W = w; Cx = az; Cy = ax; Z0 = y0; N = n > 0 ? n : CellsAround(r); Da = 2 * Math.PI / N;
        Nose = nose; Tip = nose > 0 ? tip : 0; if (nose > 0) { double d = r - Tip; Rho = (d * d + (double)nose * nose) / (2 * d); } // (the ogive's circle: tangent to the side at the nose's foot, through the top's edge)
    }
    /// <summary>The same hull cut off w cells along (its skin above gone: a nose broken off, panels taken off its top): what is left of a
    /// nose keeps its curve, its top flat at the radius there; none left, a plain cylinder.</summary>
    public RingBand Trimmed(int w)
    {
        int nose = Math.Max(0, Nose - (W - w));
        return new RingBand(Rout, w, Cy, Cx, Z0, N, nose, nose > 0 ? RoutAt(w) : 0, false);
    }
    /// <summary>Is o this hull's skin, or this hull cut off lower (<see cref="Trimmed"/>)?</summary>
    public bool Holds(RingBand o) => Hull && o.Hull && (o.N, o.Rout, o.Cx, o.Cy, o.Z0) == (N, Rout, Cx, Cy, Z0) && o.W <= W && o.Nose == Math.Max(0, Nose - (W - o.W));
    /// <summary>Cells along at the hull's top that are its nose (0: none); the ogive's radius of curvature; the nose's radius at its top (0: a
    /// point; more: cut flat there).</summary>
    public readonly int Nose; readonly double Rho; public readonly double Tip;
    /// <summary>Where the nose starts along (cells from the hull's start).</summary>
    public int NoseAt => W - Nose;
    /// <summary>The skin's outer radius at w cells along its axis (past its ends: as at its end): the hull's radius, and up the nose a
    /// tangent ogive (it leaves the cylinder smoothly, its sides curving in to a point).</summary>
    public double RoutAt(double w)
    {
        if (Nose == 0 || w <= W - Nose) return Rout;
        double x = Math.Min(w, W) - (W - Nose); return Math.Max(0, Math.Sqrt(Math.Max(0, Rho * Rho - x * x)) + Rout - Rho);
    }
    /// <summary>The skin's inner radius at w along (its thickness in from the outer face, never below 0).</summary>
    public double RinAt(double w) => Math.Max(0, RoutAt(w) - T * Th);
    /// <summary>How fast the radius changes along (d radius / d w: 0 on the cylinder, negative up the nose).</summary>
    public double SlopeAt(double w) => Nose == 0 || w <= W - Nose ? 0 : (RoutAt(Math.Min(W, w + 1e-4)) - RoutAt(Math.Max(0, w - 1e-4))) / (Math.Min(W, w + 1e-4) - Math.Max(0, w - 1e-4));
    /// <summary>The band's (p, q, w) to the vessel's (x, y, z).</summary>
    public V3 ToVessel(double p, double q, double w) => Axis == 2 ? new V3(p, q, w) : new V3(q, w, p);
    /// <summary>The vessel's (x, y, z) to the band's (p, q, w).</summary>
    public V3 FromVessel(V3 l) => Axis == 2 ? l : new V3(l.Z, l.X, l.Y);
    /// <summary>Is a straight cell's middle (vessel frame) inside the skin's circle (nearer the axis than its middle)?</summary>
    public bool Inside(V3 l) { V3 b = FromVessel(l); double dp = b.X - Cx, dq = b.Y - Cy, m = RoutAt(b.Z - Z0) - Th / 2; return m > 0 && dp * dp + dq * dq < m * m; } // (past a nose's tip: nothing is)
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
