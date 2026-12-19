namespace CubePlanet;

/// <summary>
/// Packed chunk mesh, 16 bytes per vertex (was 40):
///   int16x4  position*256 (relative to the chunk origin, +-128 blocks, 1/256 precision), texture layer
///   uint16x2 sky*120 (exact for the /15 light and /8 water-depth steps), bits: u (5 bits, 1/16 block) | v&lt;&lt;5 | ao&lt;&lt;10
///   snorm8x4 normal; the 4th byte holds the material flags (sway leaves / plant / underwater, emissive, no shadow, ice), read as uint8 by the shaders
/// Indices are 16-bit whenever the mesh has fewer than 65536 vertices.
/// </summary>
/// <summary>Its buffers are used again (a chunk's vertices are about 110 KB: new ones each time had the garbage collector going through everything several
/// times a second while flying): <see cref="bytes"/> of vb and <see cref="n"/> indices are its, what lies after them is not.</summary>
public class MeshData
{
    public byte[] vb; public ushort[] i16; public uint[] i32; public int bytes, n;
    /// <summary>Of those, the indices and vertices of the mesh itself; after them the faces merged for far away (BuildResult.far).</summary>
    public int near, nearV;
    /// <summary>Uploaded: its buffers go to the next mesh. Never twice, and nothing may look in them after.</summary>
    public void Done()
    {
        if (vb != null) System.Buffers.ArrayPool<byte>.Shared.Return(vb); if (i16 != null) System.Buffers.ArrayPool<ushort>.Shared.Return(i16); if (i32 != null) System.Buffers.ArrayPool<uint>.Shared.Return(i32);
        vb = null; i16 = null; i32 = null;
    }
}
public class BuildResult { public MeshData o, w, c; public int[] cgroups; public int nw; public V3 org; public int[] groups, far; public V3 cen; public V3[] ax; public double[] half; public double ang; }
