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
    /// <summary>Cells around a ring of outer radius r: its outer cells ~1 m wide.</summary>
    public static int CellsAround(double r) => (int)Math.Round(2 * Math.PI * r);
    /// <summary>Most layers a ring of outer radius r can have while its inner cells are at most `narrowing` narrower than its outer ones.</summary>
    public static int MaxLayers(double r, double narrowing = Narrowing) => (int)Math.Floor(r * narrowing + 1e-9);
    /// <summary>Width (m, around) of a cell at distance rho from the axis.</summary>
    public double CellWidth(double rho) => rho * Da;
    /// <summary>Inner radius of the band (m).</summary>
    public double Rin => Rout - T;
}
