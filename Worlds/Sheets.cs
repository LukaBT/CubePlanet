namespace CubePlanet;

/// <summary>
/// Where a sheet goes (metal plates, envelope fabric: a block that is one thin sheet on a side of its cell, any of the six) when a player places it: where they point, not which way they
/// happen to look. The spot is shown as an outline while one is held (<see cref="Highlight"/>).
/// <list type="bullet">
/// <item>On another block's face: flat against it; near one of the face's edges: standing up from the face along that edge (sneaking: flat).</item>
/// <item>On a sheet near an edge, or on its thin rim: the next cell that way, in line with it, so floors and walls grow a sheet at a time (sneaking: standing up along that edge, on this side of it: a
/// floor's wall, a wall's roof, with no gap between).</item>
/// <item>On a sheet's middle, or where the cell in line is taken: flat in the cell over it.</item>
/// </list>
/// </summary>
public static class Sheets
{
    /// <summary>How near a face's middle is its middle (of a half); how thick a sheet may be.</summary>
    public const double Middle = .25, Thickest = .125;
    /// <summary>A cell and the side of it (0..5, as the steps go) the sheet lies on.</summary>
    public readonly record struct Spot(BlockPos At, int Side);
    /// <summary>The sneak key now (for the outline).</summary>
    public static bool Sneaking;
    static readonly string[] names = { "east", "west", "up", "down", "south", "north" };
    static bool[] sheet;
    public static bool Is(int id)
    {
        if (sheet == null || sheet.Length != DEFS.Length)
        {
            var s = new bool[DEFS.Length]; for (int i = 1; i < s.Length; i++) if (DEFS[i] is { Model: "boxes", Rotation: "all", FacingAway: true } d && d.Boxes.Length == 1 && d.Parts.Length == 0 && d.Behavior.Length == 0 && d.State.Find("facing") != null)
                { var b = d.Boxes[0].Box; s[i] = b.X0 <= 0 && b.Y0 <= 0 && b.Z0 <= 0 && b.X1 >= 1 && b.Y1 >= 1 && b.Z1 <= Thickest + 1e-6; }
            sheet = s;
        }
        return id > 0 && id < sheet.Length && sheet[id];
    }
    public static double Thick(int id) => DEFS[id].Boxes[0].Box.Z1;
    static int SideOf(int id, int state) { var f = DEFS[id].State.Find("facing"); return Math.Max(0, Array.IndexOf(names, f.Values[f.Index((uint)state)])); }
    /// <summary>A side's way out of its cell in the world: what one looks along to have a sheet put on it.</summary>
    public static V3 Way(BlockPos p, int d) { var (x, y, z) = p.Axes(); return x * DX[d] + y * DY[d] + z * DZ[d]; }
    /// <summary>A direction of one cell in its neighbour's own axes (they turn at a cube face's edge and round a ring).</summary>
    static int Same(BlockPos a, BlockPos b, int d)
    {
        if (a.V == 0 && b.V == 0 && a.B == b.B && a.F == b.F && a.Core == b.Core) return d;
        V3 w = Way(a, d); int best = d; double most = -2; for (int i = 0; i < 6; i++) if (M.Dot(Way(b, i), w) is var c && c > most + 1e-9) { most = c; best = i; } return best;
    }
    static bool Free(BlockPos p) => !(p.V == 0 && !p.Loaded) && BlockActions.Replaceable(p.Id);

    /// <summary>The face of a block a ray came in through: from the point it was hit at (in the cell's own 0..1) the nearest way out of its selection boxes, among the faces that look back along
    /// the ray (in the cell's axes). -1: none near.</summary>
    internal static int Face(int id, int st, V3 f, V3 ray)
    {
        int best = -1; double bd = .25;
        for (int k = 0; k < 6 && id != 0; k++)
        {
            V3 d = new(DX[k], DY[k], DZ[k]); if (M.Dot(d, ray) >= 0) continue;
            for (double s = .004; s < bd; s += .004)
            {   // out of the cell is out of the block (a full cube's selection answers yes anywhere)
                V3 q = f + d * s; if (q.X < 0 || q.X > 1 || q.Y < 0 || q.Y > 1 || q.Z < 0 || q.Z > 1 || !Selects(id, st, q.X, q.Y, q.Z)) { bd = s; best = k; break; }
            }
        }
        return best;
    }

    /// <summary>Where a sheet goes when a block is pointed at: hit, at f in its cell, by a ray along dir (world).</summary>
    public static bool Find(BlockPos hit, V3 f, V3 dir, bool sneaking, out Spot spot)
    {
        spot = default; int id = hit.Id, st = VARG[id] ? hit.State : 0; if (id == 0) return false;
        if (hit.V == 0 && SPC[id] != 0) { spot = new(hit, 3); return true; } // (a plant: in its place, on the ground)
        var (x, y, z) = hit.Axes(); int k = Face(id, st, f, new V3(M.Dot(dir, x), M.Dot(dir, y), M.Dot(dir, z))); if (k < 0 || !hit.TryStep(k, out var over, out int back)) return false;
        double u = f.X - .5, v = f.Y - .5, w = f.Z - .5; if (k < 2) u = 0; else if (k < 4) v = 0; else w = 0; // across the face: which of its edges is near
        double au = Math.Abs(u), av = Math.Abs(v), aw = Math.Abs(w), far = Math.Max(au, Math.Max(av, aw)); int edge = far <= Middle ? -1 : far == au ? (u > 0 ? 0 : 1) : far == av ? (v > 0 ? 2 : 3) : w > 0 ? 4 : 5;
        if (Is(id))
        {
            int side = SideOf(id, st);
            if (k >> 1 != side >> 1) { spot = new(over, sneaking ? back : Same(hit, over, side)); return true; } // its rim
            if (edge >= 0 && hit.TryStep(edge, out var next, out int nb) && Free(next)) { spot = new(next, sneaking ? nb : Same(hit, next, side)); return true; }
        }
        else if (edge >= 0 && !sneaking) { spot = new(over, Same(hit, over, edge)); return true; }
        spot = new(over, back); return true;
    }
    public static bool Find(RayHit t, V3 dir, bool sneaking, out Spot spot)
    {
        V3 f; if (t.core) f = new V3(t.x - t.ci, t.y - t.cj, t.z - t.ck); else { if (P2b(t.x, t.y, t.z) < 0) { spot = default; return false; } f = new V3(PFX, PFY, PFZ); }
        return Find(BlockPos.Of(t), f, dir, sneaking, out spot);
    }
    public static bool Find(Vessels.Hit h, V3 dir, bool sneaking, out Spot spot) => Find(h.V.At(h.X, h.Y, h.Z), VesselEditing.InCell(h.V, h.X, h.Y, h.Z, h.Point), dir, sneaking, out spot);

    /// <summary>The spot for what is held where the player looks (the outline); false: nothing to show.</summary>
    public static bool Aimed(out Spot spot, out int id)
    {
        spot = default; id = PlayerInventory.HeldBlock; if (!Is(id) || Pilot.Seated || VesselEditing.Grid != 0) return false;
        double reach = PlayerPhysics.P.on ? 6 : 10; V3 eye = new(Camera.C.x, Camera.C.y, Camera.C.z); var t = BlockEditing.Raycast(reach); var h = Vessels.All.Count > 0 ? Vessels.Raycast(eye, Camera.C.f, reach) : null;
        bool ship = h != null && (t == null || h.Dist < (new V3(t.x, t.y, t.z) - eye).Len); return (ship ? Find(h, Camera.C.f, Sneaking, out spot) : t != null && Find(t, Camera.C.f, Sneaking, out spot)) && Free(spot.At);
    }
    /// <summary>World corners of a sheet at a spot (bit 0: x, 1: y, 2: z).</summary>
    public static V3[] Corners(Spot s, double thick)
    {
        var c = s.At.V != 0 && s.At.Vessel is { } v ? CellOf(v, s.At) : Highlight.CellCorners(s.At); var o = new V3[8]; int ax = s.Side >> 1; bool high = (s.Side & 1) == 0;
        for (int i = 0; i < 8; i++) { int a = i & ~(1 << ax), b = i | 1 << ax; bool up = (i >> ax & 1) != 0; double t = high ? up ? 1 : 1 - thick : up ? thick : 0; o[i] = c[a] * (1 - t) + c[b] * t; }
        return o;
    }
    static V3[] CellOf(Vessel v, BlockPos p) { var o = new V3[8]; for (int i = 0; i < 8; i++) o[i] = v.ToWorld(v.Point(p.X + (i & 1), p.Y + (i >> 1 & 1), p.Z + (i >> 2 & 1))); return o; }
}
