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

/// <summary>Frame begin / end, render passes, post-processing, binding and draw helpers.</summary>
public static unsafe partial class Gpu
{
    // ======================================================================= frame
    /// <summary>Render resolution as a fraction of the window (0.3 .. 1). Changing it rebuilds the size-dependent targets.</summary>
    public static void SetRenderScale(double s)
    {
        if (Dx.On) { Dx.SetRenderScale(s); return; }
        float v = (float)Math.Clamp(s, .25, 1);
        if (Math.Abs(v - renderScale) > .001) { renderScale = v; needRecreate = true; }
    }
    public static bool BeginFrame(bool vsync)
    {
        if (Dx.On) return Dx.BeginFrame(vsync);
        if (vsync != curVsync) { curVsync = vsync; needRecreate = true; }
        if (needRecreate || ext.Width == 0) { Recreate(); if (ext.Width == 0) return false; }
        if (tilesNew) { tilesNew = false; vk.DeviceWaitIdle(dev); WriteDescriptors(); } // (the map's pictures have just been made room for)
        var f = fences[fi]; vk.WaitForFences(dev, 1, &f, true, ulong.MaxValue);
        foreach (var a in pendFree[fi]) HeapFreeNow(a); pendFree[fi].Clear();
        foreach (var r in rings[fi]) r.off = 0; ringCur[fi] = 0;
        uint idx = 0; var res = khrSwap.AcquireNextImage(dev, swap, ulong.MaxValue, imgAvail[fi], default, &idx);
        if (res == Result.ErrorOutOfDateKhr) { needRecreate = true; return false; }
        if (res != Result.Success && res != Result.SuboptimalKhr) throw new Exception("vkAcquireNextImageKHR: " + res);
        imgIdx = idx; vk.ResetFences(dev, 1, &f);
        cb = cbs[fi]; vk.ResetCommandBuffer(cb, 0);
        var bi = new CommandBufferBeginInfo { SType = StructureType.CommandBufferBeginInfo, Flags = CommandBufferUsageFlags.OneTimeSubmitBit };
        vk.BeginCommandBuffer(cb, &bi); frameOn = true; ResetBinds();
        TimerFrameStart(); UploadWeather(); UploadTiles();
        return true;
    }
    static void ResetBinds() { boundPipe = null; boundVB = default; boundVBOff = ulong.MaxValue; boundIB = default; boundIBOff = ulong.MaxValue; }
    static void BindSet() { var s = dsets[fi]; vk.CmdBindDescriptorSets(cb, PipelineBindPoint.Graphics, playout, 0, 1, &s, 0, null); }
    static void BindPostSet(int i) { var s = psets[fi, i]; vk.CmdBindDescriptorSets(cb, PipelineBindPoint.Graphics, playout, 1, 1, &s, 0, null); }
    static void BeginPass(RenderPass rp, Framebuffer fb, Extent2D e, ClearValue* cv, uint ncv)
    {
        EndPass();
        var rbi = new RenderPassBeginInfo { SType = StructureType.RenderPassBeginInfo, RenderPass = rp, Framebuffer = fb, RenderArea = new Rect2D(new Offset2D(0, 0), e), ClearValueCount = ncv, PClearValues = cv };
        vk.CmdBeginRenderPass(cb, &rbi, SubpassContents.Inline); inPass = true;
        var vp = new Viewport(0, 0, e.Width, e.Height, 0, 1); var sc = new Rect2D(new Offset2D(0, 0), e);
        vk.CmdSetViewport(cb, 0, 1, &vp); vk.CmdSetScissor(cb, 0, 1, &sc); BindSet(); boundPipe = null;
    }
    public static void BeginShadow(int layer)
    {
        if (Dx.On) { Dx.BeginShadow(layer); return; }
        FlushUploads();
        var cv = new ClearValue { DepthStencil = new ClearDepthStencilValue(1, 0) };
        BeginPass(shadowRP, shadowFB[layer], new Extent2D(SMS, SMS), &cv, 1);
    }
    public static void EndPass() { if (Dx.On) return; if (inPass) { vk.CmdEndRenderPass(cb); inPass = false; } }
    /// <summary>Opens the HDR scene pass (colour cleared to transparent black: alpha 0 marks open sky for god rays).</summary>
    public static void BeginScene()
    {
        if (Dx.On) { Dx.BeginScene(); return; }
        FlushUploads();
        var cv = stackalloc ClearValue[5];
        cv[0] = new ClearValue { Color = new ClearColorValue(0, 0, 0, 0) }; cv[1] = new ClearValue { Color = new ClearColorValue(60000, 0, 0, 0) };
        cv[2] = new ClearValue { DepthStencil = new ClearDepthStencilValue(0, 0) }; cv[3] = cv[0]; cv[4] = cv[1];
        BeginPass(sceneRP, sceneFB[fi], sceneExt, cv, 5);
    }
    /// <summary>Ends the scene, runs the bloom chain if enabled, opens the swapchain pass and draws the composite (FXAA, bloom, god rays).</summary>
    /// <param name="turn">which of each 2 x 2 of the clouds' pixels is worked out this frame (0..3); -1: all of them.</param>
    public static void PostProcess(bool doBloom, bool doClouds, int turn)
    {
        if (Dx.On) { Dx.PostProcess(doBloom, doClouds, turn); return; }
        EndPass();
        Mark(5);
        if (doClouds)
        {
            if (turn >= 0)
            {
                BeginPass(cloudRP, cloudLowFB, cloudLowExt, null, 0); Bind(pCloud); BindPostSet(12); Push(1f / cloudExt.Width, 1f / cloudExt.Height, turn, 1 + (ChunkLoader.frameNo >> 2 & 15)); DrawFull(); // (w: the visit, for the steps' offset)
                BeginPass(cloudRP, cloudFB[fi], cloudExt, null, 0); Bind(pCloudResolve); BindPostSet(13); Push(1f / cloudExt.Width, 1f / cloudExt.Height, turn, 1); DrawFull();
            }
            else { BeginPass(cloudRP, cloudFB[fi], cloudExt, null, 0); Bind(pCloud); BindPostSet(12); Push(1f / ext.Width, 1f / ext.Height, 0, 0); DrawFull(); }
        }
        EndPass(); Mark(6);
        if (doBloom)
        {
            for (int m = 0; m < BLM; m++)
            {
                BeginPass(postRP, bloomFB[m], bloomExt[m], null, 0);
                Bind(m == 0 ? pBloomPre : pBloomDown); BindPostSet(m);
                Extent2D src = m == 0 ? sceneExt : bloomExt[m - 1];
                Push(1f / src.Width, 1f / src.Height, 0, m); DrawFull();
            }
            for (int k = BLM - 2, i = 0; k >= 0; k--, i++)
            {
                BeginPass(postAddRP, bloomFB[k], bloomExt[k], null, 0);
                Bind(pBloomUp); BindPostSet(BLM + i);
                Push(1f / bloomExt[k + 1].Width, 1f / bloomExt[k + 1].Height, 0, k); DrawFull();
            }
        }
        EndPass(); Mark(7);
        BeginFinal(0, 0, 0);
        Bind(pComposite); BindPostSet(11); Push(1f / sceneExt.Width, 1f / sceneExt.Height, 0, 0); DrawFull();
        Mark(8);
    }
    /// <summary>Draws the map of the clouds' shadows (cloud_shadow.frag), outside the other passes.</summary>
    public static void CloudShadowMap()
    {
        if (Dx.On) { Dx.CloudShadowMap(); return; }
        FlushUploads(); BeginPass(postRP, cloudShFB, new Extent2D(CSMS, CSMS), null, 0); Bind(pCloudShadow); Push(1f / CSMS, 1f / CSMS, 0, 0); DrawFull(); EndPass();
    }
    /// <summary>Swapchain pass (the start screen draws only this, the game draws its composite into it first). The UI goes on top.</summary>
    public static void BeginFinal(float r, float g, float b)
    {
        if (Dx.On) { Dx.BeginFinal(r, g, b); return; }
        FlushUploads();
        var cv = new ClearValue { Color = new ClearColorValue(r, g, b, 1) };
        BeginPass(finalRP, finalFB[imgIdx], ext, &cv, 1);
    }
    public static void EndFrame()
    {
        if (Dx.On) { Dx.EndFrame(ref ShotPath); return; }
        if (!frameOn) return;
        EndPass(); Mark(9);
        Buffer shotBuf = default; DeviceMemory shotMem = default; string shot = ShotPath; ShotPath = null;
        if (shot != null)
        {
            shotBuf = MkBuf((ulong)ext.Width * ext.Height * 4, BufferUsageFlags.TransferDstBit, MemoryPropertyFlags.HostVisibleBit | MemoryPropertyFlags.HostCoherentBit, out shotMem);
            var b = new ImageMemoryBarrier { SType = StructureType.ImageMemoryBarrier, OldLayout = ImageLayout.PresentSrcKhr, NewLayout = ImageLayout.TransferSrcOptimal, SrcQueueFamilyIndex = Vk.QueueFamilyIgnored, DstQueueFamilyIndex = Vk.QueueFamilyIgnored, Image = swImgs[imgIdx], SubresourceRange = new ImageSubresourceRange(ImageAspectFlags.ColorBit, 0, 1, 0, 1), SrcAccessMask = AccessFlags.ColorAttachmentWriteBit, DstAccessMask = AccessFlags.TransferReadBit };
            vk.CmdPipelineBarrier(cb, PipelineStageFlags.ColorAttachmentOutputBit, PipelineStageFlags.TransferBit, 0, 0, null, 0, null, 1, &b);
            var r = new BufferImageCopy { ImageSubresource = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, 0, 1), ImageExtent = new Extent3D(ext.Width, ext.Height, 1) };
            vk.CmdCopyImageToBuffer(cb, swImgs[imgIdx], ImageLayout.TransferSrcOptimal, shotBuf, 1, &r);
            b.OldLayout = ImageLayout.TransferSrcOptimal; b.NewLayout = ImageLayout.PresentSrcKhr; b.SrcAccessMask = AccessFlags.TransferReadBit; b.DstAccessMask = 0;
            vk.CmdPipelineBarrier(cb, PipelineStageFlags.TransferBit, PipelineStageFlags.BottomOfPipeBit, 0, 0, null, 0, null, 1, &b);
        }
        vk.EndCommandBuffer(cb); frameOn = false;
        var wait = imgAvail[fi]; var sig = renderDone[imgIdx]; var c = cb; PipelineStageFlags ws = PipelineStageFlags.ColorAttachmentOutputBit;
        var si = new SubmitInfo { SType = StructureType.SubmitInfo, WaitSemaphoreCount = 1, PWaitSemaphores = &wait, PWaitDstStageMask = &ws, CommandBufferCount = 1, PCommandBuffers = &c, SignalSemaphoreCount = 1, PSignalSemaphores = &sig };
        Check(vk.QueueSubmit(queue, 1, &si, fences[fi]), "vkQueueSubmit");
        var sw = swap; uint ii = imgIdx;
        var pi = new PresentInfoKHR { SType = StructureType.PresentInfoKhr, WaitSemaphoreCount = 1, PWaitSemaphores = &sig, SwapchainCount = 1, PSwapchains = &sw, PImageIndices = &ii };
        var res = khrSwap.QueuePresent(queue, &pi);
        if (res == Result.ErrorOutOfDateKhr || res == Result.SuboptimalKhr) needRecreate = true;
        if (shot != null)
        {
            var f = fences[fi]; vk.WaitForFences(dev, 1, &f, true, ulong.MaxValue);
            void* p; vk.MapMemory(dev, shotMem, 0, (ulong)ext.Width * ext.Height * 4, 0, &p);
            var px = new byte[ext.Width * ext.Height * 4]; Marshal.Copy((nint)p, px, 0, px.Length); vk.UnmapMemory(dev, shotMem);
            vk.DestroyBuffer(dev, shotBuf, null); vk.FreeMemory(dev, shotMem, null);
            Png.Write(shot, px, (int)ext.Width, (int)ext.Height, swFmt == Format.B8G8R8A8Unorm, false);
        }
        fi = (fi + 1) % FIF;
    }
    /// <summary>Set to a .png path to save the next presented frame (used by --bench --shot).</summary>
    public static string ShotPath;

    // ======================================================================= uniforms + draw helpers
    public static void WriteUbo(float[] u) { if (Dx.On) { Dx.WriteUbo(u); return; } fixed (float* p = u) System.Buffer.MemoryCopy(p, uboPtr[fi], UBO_FLOATS * 4, Math.Min(u.Length, UBO_FLOATS) * 4); }
    public static void UboSet(int i, float v) { if (Dx.On) Dx.UboSet(i, v); else uboPtr[fi][i] = v; }
    static Pipe boundPipe; static Buffer boundVB, boundIB; static ulong boundVBOff, boundIBOff; static IndexType boundIT;
    public static void Bind(Pipe p) { if (Dx.On) { Dx.Bind(p); return; } if (boundPipe == p) return; boundPipe = p; vk.CmdBindPipeline(cb, PipelineBindPoint.Graphics, p.p); }
    /// <summary>The draw's origin (relative to the camera) and kind (uWt); clears uK, which the terrain shader takes as a rotation quaternion
    /// (zero: none; vessels set it after with PushK, the highlight its colour).</summary>
    public static void Push(float x, float y, float z, float wt) { if (Dx.On) { Dx.SetPush(x, y, z, wt); return; } var d = stackalloc float[8] { x, y, z, wt, 0, 0, 0, 0 }; vk.CmdPushConstants(cb, playout, ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit, 0, 32, d); }
    /// <summary>The second half of the push constants (uVO, uVA: a vessel's water, <see cref="MovingParts.DrawVesselWater"/>).</summary>
    public static void PushR(float a, float b, float c, float d, float e, float f, float g, float h) { if (Dx.On) { Dx.SetPushR(a, b, c, d, e, f, g, h); return; } var p = stackalloc float[8] { a, b, c, d, e, f, g, h }; vk.CmdPushConstants(cb, playout, ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit, 32, 32, p); }
    /// <summary>All the push constants at once (Push, PushK and PushR in one call: a vessel's section, hundreds a frame).</summary>
    public static void PushAll(float x, float y, float z, float wt, float kx, float ky, float kz, float kw, float a, float b, float c, float d, float e, float f, float g, float h)
    {
        if (Dx.On) { Dx.SetPush(x, y, z, wt); Dx.SetPushK(kx, ky, kz, kw); Dx.SetPushR(a, b, c, d, e, f, g, h); return; }
        var p = stackalloc float[16] { x, y, z, wt, kx, ky, kz, kw, a, b, c, d, e, f, g, h }; vk.CmdPushConstants(cb, playout, ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit, 0, 64, p);
    }
    public static void PushK(float r, float g, float b, float a) { if (Dx.On) { Dx.SetPushK(r, g, b, a); return; } var d = stackalloc float[4] { r, g, b, a }; vk.CmdPushConstants(cb, playout, ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit, 16, 16, d); }
    public static void BindVB(Buffer b, ulong off) { if (b.Handle == boundVB.Handle && off == boundVBOff) return; boundVB = b; boundVBOff = off; vk.CmdBindVertexBuffers(cb, 0, 1, &b, &off); }
    public static void BindIB(Buffer b, ulong off, IndexType t) { if (b.Handle == boundIB.Handle && off == boundIBOff && t == boundIT) return; boundIB = b; boundIBOff = off; boundIT = t; vk.CmdBindIndexBuffer(cb, b, off, t); }
    /// <summary>Mesh stored as [vertices][indices] in one allocation.</summary>
    public static void DrawMesh(GAlloc a, uint vbytes, uint count, uint first, IndexType it)
    {
        if (Dx.On) { Dx.DrawMesh(a, vbytes, count, first, it); return; }
        BindVB(a.blk.buf, a.off); BindIB(a.blk.buf, a.off + vbytes, it); vk.CmdDrawIndexed(cb, count, 1, first, 0, 0);
    }
    /// <summary>Vertices from one allocation, indices from another (shared) one.</summary>
    public static void DrawShared(GAlloc v, GAlloc ix, IndexType t, uint count, uint first = 0)
    {
        if (Dx.On) { Dx.DrawShared(v, ix, t, count, first); return; }
        BindVB(v.blk.buf, v.off); BindIB(ix.blk.buf, ix.off, t); vk.CmdDrawIndexed(cb, count, 1, first, 0, 0);
    }
    public static void DrawFull() { if (Dx.On) Dx.DrawFull(); else vk.CmdDraw(cb, 3, 1, 0, 0); }
    /// <summary>Per-frame vertex data (host-visible ring).</summary>
    public static void DrawDynamic(ReadOnlySpan<float> data, uint vcount)
    {
        if (Dx.On) { Dx.DrawDynamic(data, vcount); return; }
        if (vcount == 0) return;
        var (r, o) = RingAlloc((ulong)data.Length * 4); data.CopyTo(new Span<float>(r.ptr + o, data.Length));
        BindVB(r.buf, o); vk.CmdDraw(cb, vcount, 1, 0, 0);
    }
    /// <summary>n times the same few corners, each time with its own data (particles).</summary>
    public static void DrawInstanced(ReadOnlySpan<float> data, uint corners, uint n)
    {
        if (Dx.On) { Dx.DrawInstanced(data, corners, n); return; }
        if (n == 0) return;
        var (r, o) = RingAlloc((ulong)data.Length * 4); data.CopyTo(new Span<float>(r.ptr + o, data.Length));
        BindVB(r.buf, o); vk.CmdDraw(cb, corners, n, 0, 0);
    }
    /// <summary>Per-frame packed vertices (bytes) drawn with a shared 16-bit index buffer.</summary>
    public static void DrawDynamicIndexedBytes(byte[] data, int bytes, GAlloc ix, uint count)
    {
        if (Dx.On) { Dx.DrawDynamicIndexedBytes(data, bytes, ix, count); return; }
        if (count == 0) return;
        var (r, o) = RingAlloc((ulong)bytes); fixed (byte* p = data) System.Buffer.MemoryCopy(p, r.ptr + o, bytes, bytes);
        BindVB(r.buf, o); BindIB(ix.blk.buf, ix.off, IndexType.Uint16); vk.CmdDrawIndexed(cb, count, 1, 0, 0, 0);
    }
    public static void DrawDynamicIndexed(float[] data, int floats, GAlloc ix, uint count, uint first)
    {
        if (Dx.On) { Dx.DrawDynamicIndexed(data, floats, ix, count, first); return; }
        var (r, o) = RingAlloc((ulong)floats * 4); fixed (float* p = data) System.Buffer.MemoryCopy(p, r.ptr + o, floats * 4, floats * 4);
        BindVB(r.buf, o); BindIB(ix.blk.buf, ix.off, IndexType.Uint16); vk.CmdDrawIndexed(cb, count, 1, first, 0, 0);
    }
}
