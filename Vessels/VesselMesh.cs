namespace CubePlanet;

/// <summary>
/// The quads of a vessel in its local coordinates, rebuilt when its cells change (Vessel.Ver); each frame they are turned and moved to the
/// vessel's frame and drawn with the terrain pipeline (MovingParts.AddVessels). Full cubes and model boxes with their face textures in each
/// block's state (turned with its facing), crossed sprites for plants; faces against an opaque neighbour cube are left out.
/// </summary>
public static class VesselMesh
{
    public struct LQ { public V3 A, B, C, D, N; public float Lay, U0, V0, U1, V1; }

    public static List<LQ> Get(Vessel v)
    {
        if (v.Mesh != null && v.MeshVer == v.Ver) return v.Mesh;
        v.Mesh = Build(v); v.MeshVer = v.Ver; return v.Mesh;
    }

    static readonly BlockBox Full = new(0, 0, 0, 1, 1, 1);
    public static List<LQ> Build(Vessel v)
    {
        var o = new List<LQ>();
        foreach (var (x, y, z, id, state) in v.Cells())
        {
            var d = DEFS[id]; if (d == null || LIQ[id]) continue;
            var va = Varies(id, state) ? Variant(id, state) : null;
            var faces = va?.Faces ?? d.Faces;
            if (d.Model == "cross")
            {   // crossed quads, turned with the block any way up (a crop on farmland on a wall)
                int po = ORIENT[id] ? BlockOrient.Of(state) : 0;
                float lay = LayTex(id, (HASVAR[id] ? Variant(id, state & ~BlockOrient.Mask).Faces : d.Faces)[0]);
                V3 T(double a, double b, double c) { var t = BlockOrient.TurnPoint(po, a, b, c); return new V3(x + t.X, y + t.Y, z + t.Z); }
                Add(o, T(0, 0, 0), T(0, 1, 0), T(1, 1, 1), T(1, 0, 1), M.Nrm(BlockOrient.Turn(po, new V3(1, 0, -1))), lay, 0, 16, 16, 0);
                Add(o, T(1, 0, 0), T(1, 1, 0), T(0, 1, 1), T(0, 0, 1), M.Nrm(BlockOrient.Turn(po, new V3(1, 0, 1))), lay, 0, 16, 16, 0);
                continue;
            }
            if (d.Model == "boxes") { foreach (var mb in va?.Boxes ?? d.Boxes) Box(o, v, x, y, z, mb.Box, mb.Faces, id); continue; }
            Box(o, v, x, y, z, Full, faces, id); // cube (and attached / other models: a cube for now)
        }
        return o;
    }

    static void Box(List<LQ> o, Vessel v, int x, int y, int z, BlockBox b, int[] faces, int id)
    {
        double[] lo = { b.X0, b.Y0, b.Z0 }, hi = { b.X1, b.Y1, b.Z1 };
        for (int fc = 0; fc < 6; fc++)
        {
            int k = fc / 2; bool pos = fc % 2 == 0; double c = pos ? hi[k] : lo[k];
            // a face on the cell's side against an opaque cube next to it is hidden
            if ((pos && c >= 1 || !pos && c <= 0) && OPQ[v.Get(x + DX[fc], y + DY[fc], z + DZ[fc])] != 0) continue;
            int ia = k == 0 ? 2 : 0, ib = k == 1 ? 2 : 1; // face plane axes: x -> (z, y), y -> (x, z), z -> (x, y)
            V3 P(double a, double bb) { var q = new double[3]; q[k] = c; q[ia] = a; q[ib] = bb; return new V3(x + q[0], y + q[1], z + q[2]); }
            double a0 = lo[ia], a1 = hi[ia], b0 = lo[ib], b1 = hi[ib];
            float V(double t) => (float)(t * 16); // this pipeline: v = 0 at the bottom of a side face (as MovingParts boxes)
            var n = new V3(k == 0 ? (pos ? 1 : -1) : 0, k == 1 ? (pos ? 1 : -1) : 0, k == 2 ? (pos ? 1 : -1) : 0);
            Add(o, P(a0, b0), P(a0, b1), P(a1, b1), P(a1, b0), n, LayTex(id, faces[fc]), (float)(a0 * 16), V(b0), (float)(a1 * 16), V(b1));
        }
    }
    static void Add(List<LQ> o, V3 a, V3 b, V3 c, V3 d, V3 n, float lay, float u0, float v0, float u1, float v1) =>
        o.Add(new LQ { A = a, B = b, C = c, D = d, N = n, Lay = lay, U0 = u0, V0 = v0, U1 = u1, V1 = v1 });
}
