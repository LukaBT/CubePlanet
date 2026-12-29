using Silk.NET.Vulkan;
using Buffer = Silk.NET.Vulkan.Buffer;
using Image = Silk.NET.Vulkan.Image;

namespace CubePlanet;

/// <summary>Sub-allocation inside one big device-local buffer (vertex + index data of one mesh).</summary>
public sealed class GAlloc { public GBlock blk; public ulong off, size; public bool freed; public nint dxbuf; }
public sealed class GBlock { public Buffer buf; public DeviceMemory mem; public ulong size; public readonly List<(ulong o, ulong s)> free = new(); }
public sealed class GTex { public Image img; public DeviceMemory mem; public ImageView view; public Sampler smp; public nint dxtex, dxsrv, dxsmp; }
public sealed class Pipe { public Pipeline p; public string name; public object dx; }

public enum VL { None, Chunk, ChunkShadow, Lod, LodSea, LodShadow, Pos3, UI, Particle }
/// <summary>Over: the colour already times its alpha (a particle that covers and one that only adds light, in one draw).</summary>
public enum BlendMode { None, Alpha, Add, Over }
/// <summary>Scene = HDR offscreen pass (2 colour targets: colour + view distance), Shadow = depth only, Post = bloom mip chain, Final = swapchain (composite + UI).</summary>
public enum RP { Scene, Shadow, Post, PostAdd, Final, Cloud }
public sealed class PipeCfg
{
    public VL layout = VL.Chunk; public PrimitiveTopology topo = PrimitiveTopology.TriangleList; public CullModeFlags cull = CullModeFlags.None;
    public bool depthTest = true, depthWrite = true, depthBias, writeDist, colorWrite = true; public CompareOp cmp = CompareOp.Greater; public BlendMode blend = BlendMode.None;
    public RP pass = RP.Scene;
}
