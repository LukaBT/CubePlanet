using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using Buffer = Silk.NET.Vulkan.Buffer;

namespace CubePlanet;

/// <summary>The pictures of the map's ground on the graphics card (UI/MapTiles.cs): one array of them, each in a layer of its own, put in as they are painted. It is made when the map first wants it.</summary>
public static unsafe partial class Gpu
{
    /// <summary>How many there is room for (256 KB each), and how many go in a frame. After them two more: the weather over the western and the eastern half (UI.MapWeather).</summary>
    public const int TileLayers = 512, WeatherTile = TileLayers, TilesAFrame = 6; const int AllTiles = TileLayers + 2;
    public static GTex texTiles; static readonly Queue<(int layer, byte[] px, int from, Action<byte[]> done)> tilesIn = new(); static readonly Buffer[] tileBuf = new Buffer[FIF]; static readonly DeviceMemory[] tileMem = new DeviceMemory[FIF];
    /// <summary>How many more can be given now.</summary>
    public static int TileRoom => TilesAFrame - tilesIn.Count;
    public static void MakeTiles()
    {
        if (texTiles != null) return; const int P = GroundPaint.Px; if (Dx.On) { texTiles = Dx.MakeTiles(P, AllTiles); return; }
        var t = MkImage(ImageType.Type2D, ImageViewType.Type2DArray, Format.R8G8B8A8Unorm, P, P, 1, AllTiles, 1, ImageUsageFlags.SampledBit | ImageUsageFlags.TransferDstBit, ImageAspectFlags.ColorBit); t.smp = MkSampler(Filter.Linear, Filter.Linear, SamplerMipmapMode.Nearest, SamplerAddressMode.ClampToEdge, 0);
        OneShot(c => { Transition(c, t.img, ImageAspectFlags.ColorBit, ImageLayout.Undefined, ImageLayout.TransferDstOptimal, 1, AllTiles); Transition(c, t.img, ImageAspectFlags.ColorBit, ImageLayout.TransferDstOptimal, ImageLayout.ShaderReadOnlyOptimal, 1, AllTiles); });
        for (int i = 0; i < FIF; i++) tileBuf[i] = MkBuf(TilesAFrame * (ulong)(P * P * 4), BufferUsageFlags.TransferSrcBit, MemoryPropertyFlags.HostVisibleBit | MemoryPropertyFlags.HostCoherentBit, out tileMem[i]);
        texTiles = t; tilesNew = true;
    }
    static bool tilesNew;
    /// <summary>A picture into a layer (px from there on); done gets the array back once it is copied.</summary>
    public static void PutTile(int layer, byte[] px, int from, Action<byte[]> done) { if (Dx.On) { Dx.PutTile(texTiles, layer, px, from); done(px); } else tilesIn.Enqueue((layer, px, from, done)); }
    /// <summary>At the beginning of a frame: what was given is copied in.</summary>
    static void UploadTiles()
    {
        if (tilesIn.Count == 0) return; const int one = GroundPaint.Px * GroundPaint.Px * 4; int n = Math.Min(tilesIn.Count, TilesAFrame); void* p; vk.MapMemory(dev, tileMem[fi], 0, (ulong)(n * one), 0, &p); var to = new List<int>();
        for (int i = 0; i < n; i++) { var (layer, px, from, done) = tilesIn.Dequeue(); Marshal.Copy(px, from, (nint)((byte*)p + i * one), one); done(px); to.Add(layer); } vk.UnmapMemory(dev, tileMem[fi]);
        void Bar(int layer, ImageLayout a, ImageLayout b, AccessFlags from, AccessFlags into, PipelineStageFlags s, PipelineStageFlags d)
        {
            var m = new ImageMemoryBarrier { SType = StructureType.ImageMemoryBarrier, OldLayout = a, NewLayout = b, SrcAccessMask = from, DstAccessMask = into, SrcQueueFamilyIndex = Vk.QueueFamilyIgnored, DstQueueFamilyIndex = Vk.QueueFamilyIgnored, Image = texTiles.img, SubresourceRange = new ImageSubresourceRange(ImageAspectFlags.ColorBit, 0, 1, (uint)layer, 1) };
            vk.CmdPipelineBarrier(cb, s, d, 0, 0, null, 0, null, 1, &m);
        }
        for (int i = 0; i < n; i++)
        {
            Bar(to[i], ImageLayout.ShaderReadOnlyOptimal, ImageLayout.TransferDstOptimal, AccessFlags.ShaderReadBit, AccessFlags.TransferWriteBit, PipelineStageFlags.FragmentShaderBit, PipelineStageFlags.TransferBit);
            var r = new BufferImageCopy { BufferOffset = (ulong)(i * one), ImageSubresource = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, (uint)to[i], 1), ImageExtent = new Extent3D(GroundPaint.Px, GroundPaint.Px, 1) }; vk.CmdCopyBufferToImage(cb, tileBuf[fi], texTiles.img, ImageLayout.TransferDstOptimal, 1, &r);
            Bar(to[i], ImageLayout.TransferDstOptimal, ImageLayout.ShaderReadOnlyOptimal, AccessFlags.TransferWriteBit, AccessFlags.ShaderReadBit, PipelineStageFlags.TransferBit, PipelineStageFlags.FragmentShaderBit);
        }
    }
}
