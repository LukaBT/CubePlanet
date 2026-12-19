namespace CubePlanet;

/// <summary>A chunk mesh on the GPU (vb = vertex bytes; the indices follow them in the same allocation).</summary>
public class Mesh
{
    public GAlloc a; public uint vb; public int n, nw; public bool i16; public V3 org;
    /// <summary>Opaque meshes of band chunks: index starts of the direction groups (Mesher.GroupOrder, then plants / boxes, then the end), the
    /// chunk's centre, block axes, half sizes along them and angular size (renderer: skip groups facing away). Null: draw everything.</summary>
    public int[] groups; public V3 cen;
    /// <summary>The groups again for far away, equal faces side by side merged: where each starts and ends (Mesher.Merge). Null: none.</summary>
    public int[] far; public V3[] ax; public double[] half; public double ang;
}
