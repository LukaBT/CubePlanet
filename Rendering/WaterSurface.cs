namespace CubePlanet;

/// <summary>
/// How a liquid cell is drawn, the same on the planet (<see cref="Mesher"/>) and on vessels (<see cref="VesselMesh"/>): which of its faces
/// show, how high its surface is, and where each corner of a face sits. Each mesher reads its own cells (a planet chunk's padded grid, a
/// vessel's sparse chunks bent onto its ring) and maps the corners to space itself; the rules are only here, so a fix to one is a fix to
/// both (before, each had its own: a ring's lake under a pier showed a slot the planet had long been rid of).
/// <para>A cell's level 1..8 is its state (0: none, full). Its surface is at a tenth of its level (<see cref="Full"/> when full), each
/// corner of it the mean of the surface cells round the corner (<see cref="Mean"/>: the surface is smooth from cell to cell, no steps
/// between levels). Under more liquid, or a block or ice covering it when full, it reaches its cell's top; under a cover it doesn't
/// reach, its own surface shows (the gap under a pier over a drained lake). Beside a lower open surface a cell reaching its top draws the
/// step down on its side (<see cref="Wall"/>); over a block, beside liquid falling past its edge, a side reaches down to the surface below
/// (<see cref="Ledge"/>). A face against a block that isn't opaque (a plate, a fence) is drawn a centimetre in from it (<see cref="Inset"/>):
/// two faces in one place flickered.</para>
/// </summary>
public static class WaterSurface
{
    /// <summary>The surface of a full cell, in its cell (0..1).</summary>
    public const double Full = .8;
    /// <summary>How far a face against a block that isn't opaque is drawn in from the cell's side.</summary>
    public const double Inset = .01;
    /// <summary>The surface height of level <paramref name="level"/> (1..8; 0: full).</summary>
    public static double Height(int level) => level is > 0 and < 8 ? .1 * level : Full;
    /// <summary>Block <paramref name="id"/> caps liquid under it: opaque, or glass and ice.</summary>
    public static bool Covers(int id) => OPQ[id] != 0 || TGR[id] >= 2;
    /// <summary>A liquid cell under <paramref name="above"/> at <paramref name="level"/> reaches its cell's top.</summary>
    public static bool ToTop(int above, int level) => Wet(above) || Covers(above) && Height(level) >= Full;
    /// <summary>A liquid cell with <paramref name="above"/> over it has a surface (it counts in the corners round it).</summary>
    public static bool Surface(int below, int above) => Wet(below) && !Wet(above);
    /// <summary>A surface corner's height: the mean of the surface cells round it (<see cref="Surface"/>), full when none.</summary>
    public struct Mean
    {
        double sum; int n;
        public void Add(int level) { sum += Height(level); n++; }
        public readonly double Value => n != 0 ? sum / n : Full;
    }
    /// <summary>Side <paramref name="fc"/> of a cell reaching its top, beside liquid <paramref name="nb"/> with an open surface (nothing
    /// over it: <paramref name="aboveN"/>): the step down to that surface is drawn on it.</summary>
    public static bool Wall(int fc, int nb, bool toTop, int aboveN) => DY[fc] == 0 && Wet(nb) && toTop && !Wet(aboveN) && !Covers(aboveN);
    /// <summary>Side <paramref name="fc"/> of a cell over a block (<paramref name="below"/>) beside liquid lower down (<paramref name="belowN"/>):
    /// it reaches down to the surface there (an edge water falls over).</summary>
    public static bool Ledge(int fc, bool wall, int below, int belowN) => DY[fc] == 0 && !wall && OPQ[below] != 0 && Wet(belowN);
    /// <summary>Face <paramref name="fc"/> of liquid <paramref name="id"/> against <paramref name="nb"/> is hidden: against the same liquid (an
    /// underwater plant), an opaque block, glass or ice; but not a step (<paramref name="wall"/>), nor its surface under a cover it doesn't reach.</summary>
    public static bool Hidden(int fc, int id, int nb, bool wall, bool toTop) => Mesher.Cul(nb, true, id) && !wall && !(fc == 2 && !toTop && !Wet(nb));
    /// <summary>How far face <paramref name="fc"/> against <paramref name="nb"/> is drawn in from the cell's side (its surface: never).</summary>
    public static double InsetOf(int fc, int nb) => fc != 2 && nb != 0 && !Wet(nb) && OPQ[nb] == 0 ? Inset : 0;
    /// <summary>Where a corner of a liquid face sits up its cell.</summary>
    public enum Corner : byte { Floor, Ceiling, Surface, Ledge }
    /// <summary>Corner of a face (<paramref name="top"/>: at its cell's top) of a cell that reaches its top or not, the face a step or a
    /// ledge: at the cell's floor or top, at the surface round the corner, or at the surface of the row below (a ledge).</summary>
    public static Corner CornerOf(bool top, bool toTop, bool wall, bool ledge) => top ? (toTop ? Corner.Ceiling : Corner.Surface) : wall ? Corner.Surface : ledge ? Corner.Ledge : Corner.Floor;
}
