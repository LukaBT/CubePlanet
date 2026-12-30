using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Silk.NET.Core.Native;
using Silk.NET.Shaderc;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.KHR;
using Buffer = Silk.NET.Vulkan.Buffer;
using Image = Silk.NET.Vulkan.Image;
using Semaphore = Silk.NET.Vulkan.Semaphore;

namespace CubePlanet;

/// <summary>Descriptor set layouts, pools and writes.</summary>
public static unsafe partial class Gpu
{
    // ======================================================================= descriptors
    static void CreateDescriptorLayout()
    {
        var all = ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit;
        var b = stackalloc DescriptorSetLayoutBinding[13];
        b[0] = new DescriptorSetLayoutBinding { Binding = 0, DescriptorType = DescriptorType.UniformBuffer, DescriptorCount = 1, StageFlags = all };
        for (uint i = 1; i < 10; i++) b[i] = new DescriptorSetLayoutBinding { Binding = i, DescriptorType = DescriptorType.CombinedImageSampler, DescriptorCount = 1, StageFlags = all };
        b[10] = new DescriptorSetLayoutBinding { Binding = 15, DescriptorType = DescriptorType.CombinedImageSampler, DescriptorCount = 1, StageFlags = all }; // (15: the same slot under Direct3D, past the post inputs)
        b[11] = new DescriptorSetLayoutBinding { Binding = 16, DescriptorType = DescriptorType.CombinedImageSampler, DescriptorCount = 1, StageFlags = all }; // (16: t0 under Direct3D)
        b[12] = new DescriptorSetLayoutBinding { Binding = 17, DescriptorType = DescriptorType.CombinedImageSampler, DescriptorCount = 1, StageFlags = all }; // (17: t9 under Direct3D, in place of the entities' skins while the UI is drawn)
        var li = new DescriptorSetLayoutCreateInfo { SType = StructureType.DescriptorSetLayoutCreateInfo, BindingCount = 13, PBindings = b };
        Check(vk.CreateDescriptorSetLayout(dev, &li, null, out dsl), "dsl");
        var b1 = stackalloc DescriptorSetLayoutBinding[5];
        for (uint i = 0; i < 5; i++) b1[i] = new DescriptorSetLayoutBinding { Binding = i, DescriptorType = DescriptorType.CombinedImageSampler, DescriptorCount = 1, StageFlags = all };
        var li1 = new DescriptorSetLayoutCreateInfo { SType = StructureType.DescriptorSetLayoutCreateInfo, BindingCount = 5, PBindings = b1 };
        Check(vk.CreateDescriptorSetLayout(dev, &li1, null, out dsl1), "dsl1");
        var pcr = new PushConstantRange { StageFlags = all, Offset = 0, Size = 64 }; // uO uWt uK, then uVO uVA (a vessel's water)
        var ls = stackalloc DescriptorSetLayout[2]; ls[0] = dsl; ls[1] = dsl1;
        var pli = new PipelineLayoutCreateInfo { SType = StructureType.PipelineLayoutCreateInfo, SetLayoutCount = 2, PSetLayouts = ls, PushConstantRangeCount = 1, PPushConstantRanges = &pcr };
        Check(vk.CreatePipelineLayout(dev, &pli, null, out playout), "pipeline layout");
        var ps = stackalloc DescriptorPoolSize[2];
        ps[0] = new DescriptorPoolSize(DescriptorType.UniformBuffer, FIF); ps[1] = new DescriptorPoolSize(DescriptorType.CombinedImageSampler, FIF * 12 + FIF * PSETS * 5);
        var dpi = new DescriptorPoolCreateInfo { SType = StructureType.DescriptorPoolCreateInfo, MaxSets = FIF + FIF * PSETS, PoolSizeCount = 2, PPoolSizes = ps };
        Check(vk.CreateDescriptorPool(dev, &dpi, null, out dpool), "descriptor pool");
        var lays = stackalloc DescriptorSetLayout[FIF]; for (int i = 0; i < FIF; i++) lays[i] = dsl;
        var dai = new DescriptorSetAllocateInfo { SType = StructureType.DescriptorSetAllocateInfo, DescriptorPool = dpool, DescriptorSetCount = FIF, PSetLayouts = lays };
        fixed (DescriptorSet* p = dsets) Check(vk.AllocateDescriptorSets(dev, &dai, p), "descriptor sets");
        var l1 = stackalloc DescriptorSetLayout[FIF * PSETS]; for (int i = 0; i < FIF * PSETS; i++) l1[i] = dsl1;
        var tmp = new DescriptorSet[FIF * PSETS];
        var dai1 = new DescriptorSetAllocateInfo { SType = StructureType.DescriptorSetAllocateInfo, DescriptorPool = dpool, DescriptorSetCount = FIF * PSETS, PSetLayouts = l1 };
        fixed (DescriptorSet* p = tmp) Check(vk.AllocateDescriptorSets(dev, &dai1, p), "post descriptor sets");
        for (int f = 0; f < FIF; f++) for (int i = 0; i < PSETS; i++) psets[f, i] = tmp[f * PSETS + i];
    }
    static void WriteImg(DescriptorSet s, uint binding, Sampler smp, ImageView v)
    {
        var ii = new DescriptorImageInfo(smp, v, ImageLayout.ShaderReadOnlyOptimal);
        var w = new WriteDescriptorSet { SType = StructureType.WriteDescriptorSet, DstSet = s, DstBinding = binding, DescriptorCount = 1, DescriptorType = DescriptorType.CombinedImageSampler, PImageInfo = &ii };
        vk.UpdateDescriptorSets(dev, 1, &w, 0, null);
    }
    /// <summary>(Re)writes every descriptor: call once every texture exists, and after resize / aniso changes (with the GPU idle).</summary>
    public static void WriteDescriptors()
    {
        if (Dx.On) return;
        if (sceneCol[0] == null) return;
        for (int f = 0; f < FIF; f++)
        {
            var bi = new DescriptorBufferInfo(ubo[f], 0, UBO_FLOATS * 4);
            var w = new WriteDescriptorSet { SType = StructureType.WriteDescriptorSet, DstSet = dsets[f], DstBinding = 0, DescriptorCount = 1, DescriptorType = DescriptorType.UniformBuffer, PBufferInfo = &bi };
            vk.UpdateDescriptorSets(dev, 1, &w, 0, null);
            WriteImg(dsets[f], 1, anisoOn ? blockAniso : blockPlain, texBlocks.view);
            WriteImg(dsets[f], 2, shadow.smp, shadow.view);
            WriteImg(dsets[f], 3, texNoise.smp, texNoise.view);
            WriteImg(dsets[f], 4, texFont.smp, texFont.view);
            int pf = (f + 1) % FIF; // previous frame's targets
            WriteImg(dsets[f], 5, linClamp, sceneCol[pf].view);
            WriteImg(dsets[f], 6, linClamp, sceneDist[pf].view);
            WriteImg(dsets[f], 7, texCloud.smp, texCloud.view);
            WriteImg(dsets[f], 8, texItems.smp, texItems.view); // item pictures (layer = the item's texture)
            WriteImg(dsets[f], 9, texEntities.smp, texEntities.view); // entity skins
            WriteImg(dsets[f], 15, linClamp, cloudSh.view); // the clouds' shadows
            WriteImg(dsets[f], 16, texSky.smp, texSky.view); // the planets and moons in the sky
            WriteImg(dsets[f], 17, (texTiles ?? texItems).smp, (texTiles ?? texItems).view); // the map's ground
            // post sets (bindings: 0/1 = per-pass inputs, 2 = cloud colour, 3 = cloud distance, 4 = scene distance)
            // 0 = bright-pass from the scene, 1..5 = downsample from mip i-1, 6..10 = upsample into mip 4..0 from the mip below, 11 = composite, 12 = clouds, 13 = a quarter of them put together
            for (int i = 0; i < PSETS; i++) { WriteImg(psets[f, i], 2, linClamp, cloudCol[f].view); WriteImg(psets[f, i], 3, linClamp, cloudDist[f].view); WriteImg(psets[f, i], 4, linClamp, sceneDist[f].view); }
            WriteImg(psets[f, 0], 0, linClamp, sceneCol[f].view); WriteImg(psets[f, 0], 1, linClamp, sceneCol[f].view);
            for (int m = 1; m < BLM; m++) { WriteImg(psets[f, m], 0, linClamp, bloomViews[m - 1]); WriteImg(psets[f, m], 1, linClamp, bloomViews[m - 1]); }
            for (int k = BLM - 2, i = 0; k >= 0; k--, i++) { WriteImg(psets[f, BLM + i], 0, linClamp, bloomViews[k + 1]); WriteImg(psets[f, BLM + i], 1, linClamp, bloomViews[k + 1]); }
            WriteImg(psets[f, 11], 0, linClamp, sceneCol[f].view); WriteImg(psets[f, 11], 1, linClamp, bloomViews[0]);
            WriteImg(psets[f, BLM + BLM - 3], 1, linClamp, sceneCol[f].view); // (the last step up but one: the scene, for the god rays)
            WriteImg(psets[f, 13], 0, linClamp, cloudLow.view); WriteImg(psets[f, 13], 1, linClamp, cloudLowD.view); WriteImg(psets[f, 13], 2, linClamp, cloudCol[pf].view); WriteImg(psets[f, 13], 3, linClamp, cloudDist[pf].view);
            WriteImg(psets[f, 12], 2, linClamp, cloudCol[pf].view); WriteImg(psets[f, 12], 3, linClamp, cloudDist[pf].view);
            WriteImg(psets[f, 12], 0, linClamp, sceneDist[f].view); WriteImg(psets[f, 12], 1, linClamp, sceneDist[f].view);
        }
    }
    /// <summary>The maps of the bodies in this world's sky (Orrery.Bake: mips[level], all layers), in place of the last world's.</summary>
    public static void SetSky(byte[][] mips, int layers)
    {
        // (one layer more, the last: the planet's weather, SetWeather)
        mips = mips.Select((m, k) => { int one = (Orrery.SkyW >> k) * (Orrery.SkyH >> k) * 4; var a = new byte[one * (layers + 1)]; Array.Copy(m, a, one * layers); for (int i = one * layers; i < a.Length; i += 4) { a[i] = 128; a[i + 3] = 128; } return a; }).ToArray(); WeatherLayer = layers; layers++;
        var old = texSky; var t = MakeTexture(ImageType.Type2D, ImageViewType.Type2DArray, Format.R8G8B8A8Unorm, 4, Orrery.SkyW, Orrery.SkyH, 1, (uint)layers, mips, Filter.Linear, Filter.Linear, SamplerMipmapMode.Linear, SamplerAddressMode.Repeat);
        if (Dx.On) { texSky = t; Dx.FreeTexture(old); return; } if (old != null) vk.DeviceWaitIdle(dev); texSky = t; if (old != null) { WriteDescriptors(); DestroyTex(ref old); }
    }
    /// <summary>Which layer of the sky's maps is the weather's (-1: none yet).</summary>
    public static int WeatherLayer = -1; static byte[] weather; static readonly Buffer[] wxBuf = new Buffer[FIF]; static readonly DeviceMemory[] wxMem = new DeviceMemory[FIF];
    /// <summary>The planet's weather (Weather.Map, made as big as the other pictures there: Orrery.Twice), in place of what it was: copied in at the beginning of the next frame.</summary>
    public static void SetWeather(byte[] px) => weather = px;
    internal static byte[] TakeWeather() { var w = texSky == null ? null : weather; if (w != null) weather = null; return w; }
    static void UploadWeather()
    {
        if (TakeWeather() is not { } px) return; ulong n = (ulong)px.Length; if (wxBuf[fi].Handle == 0) wxBuf[fi] = MkBuf(n, BufferUsageFlags.TransferSrcBit, MemoryPropertyFlags.HostVisibleBit | MemoryPropertyFlags.HostCoherentBit, out wxMem[fi]);
        void* p; vk.MapMemory(dev, wxMem[fi], 0, n, 0, &p); Marshal.Copy(px, 0, (nint)p, px.Length); vk.UnmapMemory(dev, wxMem[fi]); var part = new ImageSubresourceRange(ImageAspectFlags.ColorBit, 0, 1, (uint)WeatherLayer, 1);
        void Bar(ImageLayout a, ImageLayout b, AccessFlags from, AccessFlags to, PipelineStageFlags s, PipelineStageFlags d) { var m = new ImageMemoryBarrier { SType = StructureType.ImageMemoryBarrier, OldLayout = a, NewLayout = b, SrcAccessMask = from, DstAccessMask = to, SrcQueueFamilyIndex = Vk.QueueFamilyIgnored, DstQueueFamilyIndex = Vk.QueueFamilyIgnored, Image = texSky.img, SubresourceRange = part }; vk.CmdPipelineBarrier(cb, s, d, 0, 0, null, 0, null, 1, &m); }
        Bar(ImageLayout.ShaderReadOnlyOptimal, ImageLayout.TransferDstOptimal, AccessFlags.ShaderReadBit, AccessFlags.TransferWriteBit, PipelineStageFlags.FragmentShaderBit, PipelineStageFlags.TransferBit);
        var r = new BufferImageCopy { ImageSubresource = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, (uint)WeatherLayer, 1), ImageExtent = new Extent3D(Orrery.SkyW, Orrery.SkyH, 1) }; vk.CmdCopyBufferToImage(cb, wxBuf[fi], texSky.img, ImageLayout.TransferDstOptimal, 1, &r);
        Bar(ImageLayout.TransferDstOptimal, ImageLayout.ShaderReadOnlyOptimal, AccessFlags.TransferWriteBit, AccessFlags.ShaderReadBit, PipelineStageFlags.TransferBit, PipelineStageFlags.FragmentShaderBit);
    }
    public static bool AnisoSupported => !Dx.On && anisoSupported;
    public static void SetAniso(bool on)
    {
        if (Dx.On) return;
        if (on == anisoOn) return; anisoOn = on;
        if (texBlocks == null) return;
        vk.DeviceWaitIdle(dev); WriteDescriptors();
    }
}
