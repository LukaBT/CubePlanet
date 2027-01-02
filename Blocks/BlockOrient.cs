namespace CubePlanet;

/// <summary>
/// Blocks any way up (VESSELS.md section 15): which of its cell's six directions a block's own top points to, in the top 3 bits of its
/// state word (0 = up: every saved state stays as it was). The look, collision, selection and airtight faces turn with it
/// (<see cref="BlockVariant"/>), so do multiblock part offsets and what a block counts as above / below it (a crop and its farmland).
/// Each orientation is a quarter or half turn that takes the block's +y to its direction.
/// </summary>
public static class BlockOrient
{
    public const int Shift = 13, Mask = 7 << Shift, Count = 6;
    public static readonly string[] Names = { "up", "down", "north", "south", "east", "west" };
    /// <summary>The block's top as a cell offset, per orientation.</summary>
    public static readonly (int x, int y, int z)[] Dir = { (0, 1, 0), (0, -1, 0), (0, 0, -1), (0, 0, 1), (1, 0, 0), (-1, 0, 0) };

    public static int Of(int state) { int o = (state >> Shift) & 7; return o < Count ? o : 0; }
    public static int With(int state, int o) => (state & ~Mask) | (Math.Clamp(o, 0, Count - 1) << Shift);
    /// <summary>The same orientation on another state word (a block replaced by another keeps its way up: dirt tilled into farmland).</summary>
    public static int Keep(int from, int to) => With(to, Of(from));
    /// <summary>Is the state turned at all (its look then comes from a variant even for blocks without other state)?</summary>
    public static bool Turned(int state) => (state & Mask) != 0;

    /// <summary>A block-frame offset turned into the cell frame.</summary>
    public static (int x, int y, int z) Turn(int o, int x, int y, int z) => o switch
    {
        1 => (x, -y, -z),   // down: half a turn about x
        2 => (x, z, -y),    // north: +y -> -z
        3 => (x, -z, y),    // south: +y -> +z
        4 => (y, -x, z),    // east: +y -> +x
        5 => (-y, x, z),    // west: +y -> -x
        _ => (x, y, z),
    };
    public static V3 Turn(int o, V3 v) => o switch
    {
        1 => new V3(v.X, -v.Y, -v.Z), 2 => new V3(v.X, v.Z, -v.Y), 3 => new V3(v.X, -v.Z, v.Y),
        4 => new V3(v.Y, -v.X, v.Z), 5 => new V3(-v.Y, v.X, v.Z), _ => v,
    };
    /// <summary>A cell-frame direction turned back into the block's frame.</summary>
    public static V3 Back(int o, V3 v) => o switch
    {
        1 => new V3(v.X, -v.Y, -v.Z), 2 => new V3(v.X, -v.Z, v.Y), 3 => new V3(v.X, v.Z, -v.Y),
        4 => new V3(-v.Y, v.X, v.Z), 5 => new V3(v.Y, -v.X, v.Z), _ => v,
    };
    /// <summary>A point of the block (0..1 each way) turned about the cell's centre.</summary>
    public static V3 TurnPoint(int o, double x, double y, double z) { var t = Turn(o, new V3(x - .5, y - .5, z - .5)); return new V3(t.X + .5, t.Y + .5, t.Z + .5); }
    public static BlockBox TurnBox(int o, BlockBox b)
    {
        V3 a = TurnPoint(o, b.X0, b.Y0, b.Z0), c = TurnPoint(o, b.X1, b.Y1, b.Z1);
        return new BlockBox(Math.Min(a.X, c.X), Math.Min(a.Y, c.Y), Math.Min(a.Z, c.Z), Math.Max(a.X, c.X), Math.Max(a.Y, c.Y), Math.Max(a.Z, c.Z));
    }
    /// <summary>Face (mesher order +x, -x, +y, -y, +z, -z) that the block's face f ends up as.</summary>
    public static int TurnFace(int o, int f)
    {
        var (x, y, z) = Turn(o, DX[f], DY[f], DZ[f]);
        return x > 0 ? 0 : x < 0 ? 1 : y > 0 ? 2 : y < 0 ? 3 : z > 0 ? 4 : 5;
    }
    /// <summary>The orientation whose top points along cell direction (x, y, z) (a unit axis; else the nearest).</summary>
    public static int FromDir(double x, double y, double z)
    {
        double ax = Math.Abs(x), ay = Math.Abs(y), az = Math.Abs(z);
        if (ay >= ax && ay >= az) return y >= 0 ? 0 : 1;
        if (az >= ax) return z < 0 ? 2 : 3;
        return x > 0 ? 4 : 5;
    }

    /// <summary>The orientation being placed (behaviours' CanPlaceAt ask for "below" before the block is there).</summary>
    [ThreadStatic] public static int Placing;
    static int At(BlockPos p, int id) => p.Id == id && id != 0 ? Of(p.State) : Placing;
    /// <summary>The cell on the block's top side / under its bottom (its own up; for the block being placed there, the orientation it gets).</summary>
    public static bool Above(BlockPos p, out BlockPos q, int id = -1) { var (x, y, z) = Dir[At(p, id < 0 ? p.Id : id)]; return p.TryOffset(x, y, z, out q); }
    public static bool Below(BlockPos p, out BlockPos q, int id = -1) { var (x, y, z) = Dir[At(p, id < 0 ? p.Id : id)]; return p.TryOffset(-x, -y, -z, out q); }

    /// <summary>R: how placed blocks are turned. 0 AUTO (onto the clicked face when floating, else upright), 1 UPRIGHT, 2 ONTO THE FACE.</summary>
    public static int Mode;
    static readonly string[] ModeNames = { "AUTO (ONTO THE FACE YOU CLICK WHEN FLOATING, ELSE UPRIGHT)", "UPRIGHT", "ONTO THE FACE YOU CLICK" };
    public static void ToggleMode() { Mode = (Mode + 1) % 3; UI.Note("Placing blocks " + ModeNames[Mode].ToLowerInvariant() + " (R to change)", 3); }
    public static string HudLine() => Mode == 0 ? "" : "\nPLACING " + ModeNames[Mode] + " (R)";
    /// <summary>Is the player floating (aboard in free fall, or flying freely in space)?</summary>
    public static bool Floating => PlayerPhysics.P.on && (PlayerPhysics.P.space || PlayerPhysics.P.ride != null && Riding.Floating);
    /// <summary>The orientation for a block placed against the face whose outward cell direction is (fx, fy, fz) (the new cell minus the
    /// clicked one), with upright = the orientation gravity calls up there.</summary>
    public static int ForPlacing(int id, int fx, int fy, int fz, int upright, bool support)
    {
        if (!Can(id)) return 0;
        if (DEFS[id].HasTag("ladder")) return upright; // a ladder's rails run the way the player stands (up a spoke: toward the axis), floating too
        bool onto = support || Mode == 2 || Mode == 0 && Floating;
        return onto && (fx, fy, fz) != (0, 0, 0) ? FromDir(fx, fy, fz) : upright;
    }
    public static bool Can(int id) => id > 0 && id < ORIENT.Length && ORIENT[id];
    /// <summary>Behaviours that stay upright: they join or work by the planet's up (cables, stairs, belts, elevators, water and rotation
    /// machines, solar trackers). Blocks that already face all six ways (rotation "all": engines, ports, compressors, sprinklers) and vessel
    /// parts keep their own facing instead; liquids and vines too.</summary>
    public static readonly HashSet<string> Upright = new() { "fire", "connecting", "stairs", "conveyor", "elevator", "elevator_stop", "elevator_car", "turbine", "wind_turbine",
        "shaft", "gearbox", "generator", "motor", "pump", "drain", "spring", "solar_panel", "scanner", "builder" /* (what they save and build goes by the grid's own up) */ };
}
