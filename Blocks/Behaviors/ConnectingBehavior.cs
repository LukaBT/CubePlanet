namespace CubePlanet;

/// <summary>
/// Fences, cables, pipes (anything that joins its neighbours): boolean state fields "north", "east", "south", "west" (and "up", "down" if the
/// block declares them) are true when that neighbour is a block with one of the definition's "connects_to" group tags, or a full solid cube
/// (unless connect_solid is false). The arms are state_overrides of the definition (add_boxes: one per side).
/// </summary>
public sealed class ConnectingBehavior : BlockBehavior
{
    static readonly string[] Dirs = { "north", "east", "south", "west", "up", "down" };
    static readonly int[] Face = { 5, 0, 4, 1, 2, 3 }; // each of Dirs as a face (DX / DY / DZ order)

    public override void OnPlace(BlockPos p, int id) { if (BlockKinds.IsOpen(id)) { BlockKinds.Placed(p, id); id = p.Id; } Update(p, id); }
    public override void OnNeighborChanged(BlockPos p, int id, BlockPos from) { if (from.Key != p.Key && BlockKinds.IsOpen(id)) { BlockKinds.Beside(p, from); id = p.Id; } if (BEH[id] is ConnectingBehavior) Update(p, id); }

    public static bool Connects(BlockDefinition me, int nb)
    {
        if (nb == 0) return false;
        if (me.ConnectSolid && OPQ[nb] != 0 && MODEL[nb] == ModelCube) return true;
        var d = DEFS[nb]; if (d == null) return false;
        foreach (var t in me.ConnectsTo) if (d.HasTag(t)) return true;
        return false;
    }

    static void Update(BlockPos p, int id)
    {
        var d = DEFS[id]; uint st = (uint)p.State, want = st;
        var touch = new List<(BlockPos n, int face)>(); p.Touching(touch); // (across a vessel's seam, the cells whose step lands here too)
        for (int i = 0; i < Dirs.Length; i++)
        {
            var f = d.State.Find(Dirs[i]); if (f == null) continue;
            bool c = false; foreach (var (q, face) in touch) if (face == Face[i] && Connects(d, q.Id)) { c = true; break; }
            want = f.With(want, c ? 1 : 0);
        }
        if (want != st) BlockStates.Set(p, (int)want);
    }
}
