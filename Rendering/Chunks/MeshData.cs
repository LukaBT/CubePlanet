namespace CubePlanet;

/// <summary>
/// Packed chunk mesh, 16 bytes per vertex (was 40):
///   int16x4  position*256 (relative to the chunk origin, +-128 blocks, 1/256 precision), texture layer
///   uint16x2 sky*120 (exact for the /15 light and /8 water-depth steps), bits: u (5 bits, 1/16 block) | v&lt;&lt;5 | ao&lt;&lt;10
///   snorm8x4 normal; the 4th byte holds the material flags (sway leaves / plant / underwater, emissive, no shadow, ice), read as uint8 by the shaders
/// Indices are 16-bit whenever the mesh has fewer than 65536 vertices.
/// </summary>
public class MeshData { public byte[] vb; public ushort[] i16; public uint[] i32; public int n; }
public class BuildResult { public MeshData o, w, c; public int[] cgroups; public int nw; public V3 org; public int[] groups; public V3 cen; public V3[] ax; public double[] half; public double ang; }
