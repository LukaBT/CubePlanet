namespace CubePlanet;

/// <summary>
/// One block cell, either in a band (B, F = band / cube face, X / Z along the block grid, Y radial), in the Cartesian core (X, Y, Z world
/// grid) or in a vessel (V = its id, X, Y, Z its local cell). Used by behaviours, multiblocks and block entities, so they work the same
/// everywhere on the planet and on vessels.
/// </summary>
public readonly struct BlockPos : IEquatable<BlockPos>
{
    public readonly bool Core; public readonly int B, F, X, Y, Z;
    /// <summary>The vessel the cell is in (0: the planet). A vessel cell has Core set too: it is not a band cell, so code for band cells
    /// (planet water, light, terrain) skips it; Id, State, Set, TryOffset, Key, Center and Axes go through the vessel.</summary>
    public readonly int V;
    public BlockPos(bool core, int b, int f, int x, int y, int z) { Core = core; B = b; F = f; X = x; Y = y; Z = z; V = 0; }
    BlockPos(int vessel, int x, int y, int z) { Core = true; B = F = 0; X = x; Y = y; Z = z; V = vessel; }
    /// <summary>A cell of vessel <paramref name="vessel"/> (by its id) without the vessel at hand (a saved wire's anchor).</summary>
    public static BlockPos OnVessel(int vessel, int x, int y, int z) => new(vessel, x, y, z);
    /// <summary>Cell (x, y, z) of the vessel with this id.</summary>
    public static BlockPos InVessel(int vessel, int x, int y, int z) => new(vessel, x, y, z);
    /// <summary>What a step into a ring bearing's seal gives (TryStep): a cell of the core far from anything, which rooms take as a solid
    /// wall of nothing (InCore).</summary>
    public static readonly BlockPos Sealed = new(true, 0, 0, int.MinValue / 4, int.MinValue / 4, int.MinValue / 4);
    public bool InAVessel => V != 0;
    /// <summary>The planet's core grid (not a vessel).</summary>
    public bool InCore => Core && V == 0;
    public Vessel Vessel => V != 0 ? Vessels.ById(V) : null;

    /// <summary>The cell containing a world point (false outside the world).</summary>
    public static bool TryAt(double x, double y, double z, out BlockPos p)
    {
        if (x * x + y * y + z * z < CORE * CORE) { p = new BlockPos(true, 0, 0, (int)Math.Floor(x), (int)Math.Floor(y), (int)Math.Floor(z)); return true; }
        int bi = P2b(x, y, z); p = bi < 0 ? default : new BlockPos(false, bi, PF, PX, PY, PZ); return bi >= 0;
    }
    public static BlockPos Of(RayHit h) => h.core ? new BlockPos(true, 0, 0, h.ci, h.cj, h.ck) : new BlockPos(false, h.bi, h.f, h.bx, h.by, h.bz);

    /// <summary>Neighbour cell in block-local directions (x = east, y = up, z = south); wraps across cube-face seams and band borders.</summary>
    public bool TryOffset(int dx, int dy, int dz, out BlockPos p)
    {
        if (V != 0)
        {   // around a ring: back to its start; a step out of a ring's band or into it crosses the seam (Vessel.Next)
            var v = Vessels.ById(V);
            if (v?.Ring != null && Math.Abs(dx) + Math.Abs(dy) + Math.Abs(dz) == 1) { var (sx, sy, sz) = v.Next(X, Y, Z, Vessel.FaceOf(new V3(dx, dy, dz))); p = new BlockPos(V, sx, sy, sz); return true; }
            int nx = X + dx; if (nx >= Vessel.RX / 2 && v != null) nx = v.Wrap(nx); p = new BlockPos(V, nx, Y + dy, Z + dz); return true;
        }
        if (Core) { p = new BlockPos(true, 0, 0, X + dx, Y + dy, Z + dz); return true; }
        if (!Norm(B, F, X + dx, Y + dy, Z + dz)) { p = default; return false; }
        p = new BlockPos(false, NB, NF, NX, NY, NZ); return true;
    }
    /// <summary>The cell across face d (DX / DY / DZ order) and which of its faces meets this one (the opposite one, except across a
    /// vessel's seam between straight cells and its ring: <see cref="Vessel.Next"/>).</summary>
    public bool TryStep(int d, out BlockPos p, out int back)
    {
        back = d ^ 1;
        if (V != 0 && Bearings.All.Count > 0 && Vessels.ById(V) is { } bv && Bearings.Across(bv, X, Y, Z, d, out p, out back) != 0) return true; // a ring station's bearing: its passage (the other vessel's cell) or its seal (Sealed)
        if (V != 0 && Vessels.ById(V) is { Ring: not null } v) { var (sx, sy, sz) = v.Next(X, Y, Z, d, out back); p = new BlockPos(V, sx, sy, sz); return true; }
        return TryOffset(DX[d], DY[d], DZ[d], out p);
    }
    /// <summary>Every cell touching this one, with the face of this one it touches (DX / DY / DZ order): the six across its faces and, on a
    /// vessel by the seam between its straight cells and its ring's band, the other grid's cells whose step lands here as well
    /// (<see cref="Vessel.Around"/>: the two grids' cells are not the same size, so steps across the seam are not one to one: at the edge of
    /// a spoke a ring cell's step lands on a spoke cell whose own step lands on the next ring cell). Cables and pipes join by this, so a run
    /// of them across the seam joins from either side.</summary>
    public void Touching(List<(BlockPos n, int face)> o)
    {
        o.Clear();
        for (int d = 0; d < 6; d++) if (TryOffset(DX[d], DY[d], DZ[d], out var n)) o.Add((n, d));
        if (V == 0 || Vessels.ById(V) is not { Ring: not null } v || !v.NearSeam(X, Y, Z)) return;
        var all = new List<(int x, int y, int z)>(); v.Around(X, Y, Z, all);
        V3 me = v.Point(X + .5, Y + .5, Z + .5); var (a, b, c) = v.CellAxes(X, Y, Z);
        for (int i = 6; i < all.Count; i++)
        {
            var (x, y, z) = all[i]; var n = InVessel(V, x, y, z); if (o.Exists(q => q.n.Equals(n))) continue;
            V3 d = v.Point(x + .5, y + .5, z + .5) - me; o.Add((n, Vessel.FaceOf(new V3(M.Dot(d, a), M.Dot(d, b), M.Dot(d, c)))));
        }
    }
    public int Id => V != 0 ? Vessels.ById(V)?.Get(X, Y, Z) ?? 0 : Core ? CoreCell(X, Y, Z) : Blk(B, F, X, Y, Z);
    /// <summary>The cell's chunk is loaded (reading Id elsewhere would generate terrain for that one cell).</summary>
    public bool Loaded => V != 0 ? Vessels.ById(V) != null : Core || (chunks.TryGetValue(ck(B, F, X >> 5, Y >> 5, Z >> 5), out var ch) && ch.d != null);
    public int State => BlockStates.Get(this);
    /// <summary>Same key as the player-edit / state / entity tables (band cells: Mix hash; core cells: a separate range).</summary>
    public long Key => V != 0 ? Mix(-2 - V, X, Y, Z) : Core ? long.MinValue + 1 + cEk(X, Y, Z) : Mix(B * 6 + F, X, Y, Z);
    public V3 Center => V != 0 ? Vessels.ById(V) is { } cv ? cv.ToWorld(cv.Point(X + .5, Y + .5, Z + .5)) : new V3() : Core ? new V3(X + .5, Y + .5, Z + .5) : Gp(bands[B], F, Z + .5, X + .5, bands[B].inner + Y + .5);
    /// <summary>World directions of the block-local axes x (east), y (up) and z (south).</summary>
    public (V3 x, V3 y, V3 z) Axes()
    {
        if (V != 0) return Vessels.ById(V) is { } v ? (v.DirToWorld(v.CellAxes(X, Y, Z).x), v.DirToWorld(v.CellAxes(X, Y, Z).y), v.DirToWorld(v.CellAxes(X, Y, Z).z)) : (new V3(1, 0, 0), new V3(0, 1, 0), new V3(0, 0, 1));
        if (Core) return (new V3(1, 0, 0), new V3(0, 1, 0), new V3(0, 0, 1));
        V3 c = Center, up = M.Nrm(c); var (az, ax) = GridAx(c, up); return (ax, up, az);
    }
    /// <summary>Sets the block (and its state word); clears the block entity of the old block.</summary>
    public void Set(int id, int state = 0)
    {
        if (V != 0) Vessels.ById(V)?.SetKeep(X, Y, Z, id, state);
        else if (Core) CoreGrid.CoreSetCell(X, Y, Z, id, state);
        else SetCell(B, F, X, Y, Z, id, 0, state);
    }
    public bool Equals(BlockPos o) => Core == o.Core && V == o.V && B == o.B && F == o.F && X == o.X && Y == o.Y && Z == o.Z;
    public override bool Equals(object o) => o is BlockPos p && Equals(p);
    public override int GetHashCode() => Key.GetHashCode();
    public override string ToString() => V != 0 ? $"vessel {V} {X},{Y},{Z}" : Core ? $"core {X},{Y},{Z}" : $"band {B} face {F} {X},{Y},{Z}";
}
