using System.Diagnostics;
using Silk.NET.Vulkan;

namespace CubePlanet;

/// <summary>Creates the pipelines and records the 3D part of each frame.</summary>
public static class Renderer
{
    public static int VW = 1280, VH = 720;
    internal static Pipe pOpaque, pSolid, pCutDepth, pCut, pWater, pGlass, pShadow, pLod, pSea, pSky, pGlow, pHlTri, pHlLine, pDrop;
    internal static GAlloc hlIdx, lodIdx; internal static uint lodN;
    internal const int SMS = Gpu.SMS; internal const double SHE = 112;
    public static double RC0, RC1, HA, lodDelta;
    /// <summary>Far terrain patches kept at most (a 16 x 16 patch is about 17 KB on the GPU).</summary>
    internal const int LodKeep = 6000;
    /// <summary>Air above the camera this frame (Atmosphere.SkyAir, 0..1): sky brightness, haze, sunset colour, the glow from space.</summary>
    public static double Air = 1;
    public static bool LODON = true, LODNEAR = true; public static double LODK = 1;
    internal static bool shOn; internal static Pipe pLodShadow; internal static double lastAO = -1, lastSh = -1;
    internal static readonly float[] UB = new float[Gpu.UBO_FLOATS];
    internal static readonly Stopwatch clock = Stopwatch.StartNew();
    public static double NowMs => clock.Elapsed.TotalMilliseconds;

    /// <summary>Creates every pipeline, the block texture array, the cloud/water noise volume and the shared index buffers.</summary>
    public static void InitGpu()
    {
        string WV = Glsl.WAVE, CB = Glsl.WAVE + Glsl.COMMON_BODY;
        var back = CullModeFlags.BackBit;
        pOpaque = Gpu.MakePipe("terrain", WV + Glsl.PV_VS, CB + Glsl.PV_FS, new PipeCfg { layout = VL.Chunk, cull = back, writeDist = true });
        pSolid = Gpu.MakePipe("terrain_solid", WV + Glsl.PV_VS, CB + Glsl.PV_FS_SOLID, new PipeCfg { layout = VL.Chunk, cull = back, writeDist = true });
        // the see-through faces in two steps: their depth alone (what is see-through thrown away), then worked out only where they are what is seen (equal depth)
        pCutDepth = Gpu.MakePipe("terrain_cutdepth", WV + Glsl.PV_VS, CB + Glsl.PV_FS_DEPTH, new PipeCfg { layout = VL.Chunk, cull = back, colorWrite = false });
        pCut = Gpu.MakePipe("terrain_cut", WV + Glsl.PV_VS, CB + Glsl.PV_FS_SOLID, new PipeCfg { layout = VL.Chunk, cull = back, writeDist = true, depthWrite = false, cmp = CompareOp.Equal });
        pWater = Gpu.MakePipe("water", WV + Glsl.PV_VS, CB + Glsl.PV_FS, new PipeCfg { layout = VL.Chunk, blend = BlendMode.Alpha });
        pGlass = Gpu.MakePipe("glass", WV + Glsl.PV_VS, CB + Glsl.PV_FS, new PipeCfg { layout = VL.Chunk, cull = back, blend = BlendMode.Alpha, depthWrite = false });
        pShadow = Gpu.MakePipe("shadow", Glsl.PS_VS, Glsl.PS_FS, new PipeCfg { layout = VL.ChunkShadow, cull = CullModeFlags.FrontBit, pass = RP.Shadow, cmp = CompareOp.Less });
        pLodShadow = Gpu.MakePipe("lodshadow", Glsl.LS_VS, Glsl.LS_FS, new PipeCfg { layout = VL.LodShadow, pass = RP.Shadow, cmp = CompareOp.Less, depthBias = true });
        pLod = Gpu.MakePipe("lod", Glsl.PL_VS, CB + Glsl.PL_FS, new PipeCfg { layout = VL.Lod, writeDist = true });
        pSea = Gpu.MakePipe("lodsea", WV + Glsl.PW_VS, CB + Glsl.PW_FS, new PipeCfg { layout = VL.LodSea, blend = BlendMode.Alpha, depthWrite = false });
        pSky = Gpu.MakePipe("sky", Glsl.FSV, CB + Glsl.RAY + Glsl.PK_FS, new PipeCfg { layout = VL.None, cmp = CompareOp.GreaterOrEqual, depthWrite = false, writeDist = true });
        Gpu.pCloud = Gpu.MakePipe("clouds", Glsl.FSV, CB + Glsl.RAY + Glsl.CLOUD_FS, new PipeCfg { layout = VL.None, pass = RP.Cloud, depthTest = false, depthWrite = false });
        Gpu.pCloudResolve = Gpu.MakePipe("cloud_resolve", Glsl.FSV, Glsl.RAY + Glsl.CLOUD_RESOLVE, new PipeCfg { layout = VL.None, pass = RP.Cloud, depthTest = false, depthWrite = false });
        Gpu.pCloudShadow = Gpu.MakePipe("cloud_shadow", Glsl.FSV, CB + Glsl.CLOUD_SHADOW, new PipeCfg { layout = VL.None, pass = RP.Post, depthTest = false, depthWrite = false });
        pGlow = Gpu.MakePipe("glow", Glsl.FSV, CB + Glsl.RAY + Glsl.PG_FS, new PipeCfg { layout = VL.None, depthTest = false, depthWrite = false, blend = BlendMode.Add });
        pHlTri = Gpu.MakePipe("highlight", Glsl.PHL_VS, Glsl.PHL_FS, new PipeCfg { layout = VL.Pos3, cmp = CompareOp.GreaterOrEqual, depthWrite = false, blend = BlendMode.Alpha });
        var post = new PipeCfg { layout = VL.None, pass = RP.Post, depthTest = false, depthWrite = false };
        Gpu.pBloomPre = Gpu.MakePipe("bloom_pre", Glsl.FSV, Glsl.POST_COMMON + Glsl.BLOOM_PRE, post);
        Gpu.pBloomDown = Gpu.MakePipe("bloom_down", Glsl.FSV, Glsl.POST_COMMON + Glsl.BLOOM_DOWN, post);
        Gpu.pBloomUp = Gpu.MakePipe("bloom_up", Glsl.FSV, Glsl.POST_COMMON + Glsl.BLOOM_UP, new PipeCfg { layout = VL.None, pass = RP.PostAdd, depthTest = false, depthWrite = false, blend = BlendMode.Add });
        Gpu.pComposite = Gpu.MakePipe("composite", Glsl.FSV, Glsl.POST_COMMON + Glsl.COMPOSITE, new PipeCfg { layout = VL.None, pass = RP.Final, depthTest = false, depthWrite = false });
        pDrop = Gpu.MakePipe("drop", Glsl.DROP_VS, Glsl.DROP_FS, new PipeCfg { layout = VL.Pos3, pass = RP.Final, depthTest = false, depthWrite = false, blend = BlendMode.Alpha });
        ParticleDraw.Pipe = Gpu.MakePipe("particle", CB + Glsl.PARTICLE_VS, CB + Glsl.PARTICLE_FS, new PipeCfg { layout = VL.Particle, pass = RP.Final, depthTest = false, depthWrite = false, blend = BlendMode.Over });
        pHlLine = Gpu.MakePipe("highlight_lines", Glsl.PHL_VS, Glsl.PHL_FS, new PipeCfg { layout = VL.Pos3, topo = PrimitiveTopology.LineList, cmp = CompareOp.GreaterOrEqual, depthWrite = false, blend = BlendMode.Alpha });
        // block texture array from Assets/ (layer = block texture ID) with a CPU-built mip chain (16 -> 1), sampled nearest / mip-linear
        int NL = GameAssets.BlockLayerCount, TW = GameAssets.BlockTexW;
        foreach (var (what, n) in new[] { ("block", GameAssets.BlockLayerCount), ("item", GameAssets.ItemLayerCount), ("entity", GameAssets.EntityTex.Count) })
            if (n > Gpu.MaxArrayLayers) throw new InvalidDataException($"{n} {what} textures (highest texture id + 1) but this GPU allows at most {Gpu.MaxArrayLayers} layers in a texture array");
        if (TW != GameAssets.BlockTexH || (TW & (TW - 1)) != 0) throw new InvalidDataException("block textures must be square with a power-of-two size, got " + TW + "x" + GameAssets.BlockTexH);
        var img = GameAssets.BlockLayers; var mips = new List<byte[]> { img }; int sz = TW;
        while (sz > 1)
        {
            int ns = sz / 2; var prev = mips[^1]; var nx = new byte[ns * ns * NL * 4];
            for (int l = 0; l < NL; l++)
                for (int y = 0; y < ns; y++)
                    for (int x = 0; x < ns; x++)
                        for (int c = 0; c < 4; c++)
                        {
                            int b = l * sz * sz * 4, s0 = b + ((2 * y) * sz + 2 * x) * 4 + c, s1 = s0 + sz * 4;
                            nx[l * ns * ns * 4 + (y * ns + x) * 4 + c] = (byte)((prev[s0] + prev[s0 + 4] + prev[s1] + prev[s1 + 4] + 2) >> 2);
                        }
            mips.Add(nx); sz = ns;
        }
        Gpu.texBlocks = Gpu.MakeTexture(ImageType.Type2D, ImageViewType.Type2DArray, Format.R8G8B8A8Unorm, 4, (uint)TW, (uint)TW, 1, (uint)NL, mips.ToArray(), Filter.Nearest, Filter.Nearest, SamplerMipmapMode.Linear, SamplerAddressMode.Repeat);
        // item atlas pictures for the UI (layer = item ID; "texture" icons), no mips: drawn at about their own size. Block items are drawn
        // live from their 3D model with the block textures (ItemIcons, UI.ItemIcon)
        Gpu.texItems = Gpu.MakeTexture(ImageType.Type2D, ImageViewType.Type2DArray, Format.R8G8B8A8Unorm, 4, (uint)GameAssets.ItemTexW, (uint)GameAssets.ItemTexH, 1, (uint)GameAssets.ItemLayerCount, new[] { GameAssets.ItemLayers }, Filter.Nearest, Filter.Nearest, SamplerMipmapMode.Nearest, SamplerAddressMode.ClampToEdge);
        // entity skins (layer = the skin's place in entity_texture_definitions.txt; each skin at the top-left of its layer), no mips
        var et = GameAssets.EntityTex;
        Gpu.texEntities = Gpu.MakeTexture(ImageType.Type2D, ImageViewType.Type2DArray, Format.R8G8B8A8Unorm, 4, (uint)et.W, (uint)et.H, 1, (uint)Math.Max(1, et.Count), new[] { et.Layers }, Filter.Nearest, Filter.Nearest, SamplerMipmapMode.Nearest, SamplerAddressMode.ClampToEdge);
        // 128^3 cloud noise (cached on disk after the first start) and its mips (far-off pixels: cloud shadows and the clouds from orbit)
        Gpu.texCloud = Gpu.MakeTexture(ImageType.Type3D, ImageViewType.Type3D, Format.R8G8B8A8Unorm, 4, CloudNoise.S, CloudNoise.S, CloudNoise.S, 1, CloudNoise.Mips(CloudNoise.Get(Gpu.Cache)), Filter.Linear, Filter.Linear, SamplerMipmapMode.Linear, SamplerAddressMode.Repeat);
        { int nm = 0; for (int s = Orrery.SkyW; s >= 4; s >>= 1) nm++; Gpu.SetSky(Enumerable.Range(0, nm).Select(k => new byte[(Orrery.SkyW >> k) * (Orrery.SkyH >> k) * 4]).ToArray(), 1); } // (until a world has its own)
        // 64^3 tiling noise (does not depend on the seed, so it is built once at startup)
        Gpu.texNoise = Gpu.MakeTexture(ImageType.Type3D, ImageViewType.Type3D, Format.R8Unorm, 1, 64, 64, 64, 1, new[] { NoiseVolume.Build() }, Filter.Linear, Filter.Linear, SamplerMipmapMode.Nearest, SamplerAddressMode.Repeat);
        // highlight box indices (36 triangle + 24 line indices)
        ushort[] hi = { 0, 2, 6, 0, 6, 4, 1, 3, 7, 1, 7, 5, 0, 1, 5, 0, 5, 4, 2, 3, 7, 2, 7, 6, 0, 1, 3, 0, 3, 2, 4, 5, 7, 4, 7, 6, 0, 1, 2, 3, 4, 5, 6, 7, 0, 2, 1, 3, 4, 6, 5, 7, 0, 4, 1, 5, 2, 6, 3, 7 };
        hlIdx = Gpu.Upload(hi, hi.Length, Array.Empty<byte>(), 0);
        // every LOD patch is the same grid (LodTerrain.Grid + 3 a side), so they all share one index buffer
        const int S = LodTerrain.Grid + 3; var ix = new ushort[(S - 1) * (S - 1) * 6]; int p = 0;
        for (int gi = 0; gi < S - 1; gi++) for (int gj = 0; gj < S - 1; gj++) { int q = gi * S + gj; ix[p++] = (ushort)q; ix[p++] = (ushort)(q + 1); ix[p++] = (ushort)(q + S); ix[p++] = (ushort)(q + 1); ix[p++] = (ushort)(q + S + 1); ix[p++] = (ushort)(q + S); }
        lodIdx = Gpu.Upload(ix, ix.Length, Array.Empty<byte>(), 0); lodN = (uint)ix.Length;
    }

    public static bool AnisoOk => Gpu.AnisoSupported;

    internal static readonly List<Chunk> visList = new();

    /// <summary>Milliseconds the phases of the last frame took (for the bench's slow-frame report): 0 shadow prep, 1 chunk work (mesh uploads,
    /// main-thread meshes), 2 LOD uploads, 3 LOD collect, 4 shadow pass, 5 scene recording, 6 update (Game), 7 UI, 8 end frame (submit / present).</summary>
    public static readonly double[] Phase = new double[11]; // + 9 begin frame (waiting for the GPU), 10 time between frames
    /// <summary>Bench statistics: chunks / indices drawn in the opaque pass, and of them those wholly 24+ blocks below sea level.</summary>
    public static long DrawnChunks, DrawnIdx, AllIdx, CoarseDrawn; public static readonly long[] DistIdx = new long[8];
    public static readonly string[] PhaseName = { "shadowprep", "chunkwork", "lodupload", "lodcollect", "shadows", "scene", "update", "ui", "endframe", "gpuwait", "between" };
    public static void Prof(int i, ref long t) { long n = System.Diagnostics.Stopwatch.GetTimestamp(); Phase[i] = (n - t) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; t = n; }

    /// <summary>Records the 3D part of the frame: uploads + shadow pass, then the main render pass (the UI is drawn into it afterwards).</summary>
    /// <summary>How the opaque chunks are drawn (CP_CUTMODE): 2 (the default) the see-through faces' depth, the solid faces by the shader that keeps the early depth test, then the see-through
    /// faces worked out only where they are seen; 1 the see-through faces whole first, then the solid ones; 0 everything by the discarding shader in one pass, as before. On Earth's ground the
    /// terrain pass is bound by its pixels, and the discarding shader worked out every hidden one.</summary>
    public static readonly int CutMode = int.TryParse(Environment.GetEnvironmentVariable("CP_CUTMODE"), out int cmo) ? cmo : 2;
    static double drawnAt;
    public static void Render()
    {
        double t0 = NowMs, tn = t0 / 1000, r = Math.Sqrt(C.x * C.x + C.y * C.y + C.z * C.z), alt = Math.Max(r - R, 0);
        Air = Math.Clamp(Atmosphere.SkyAir(Math.Max(r, R)), 0, 1); double hz = Air; // haze thins with the air
        double fogK = (SET.fog / (R * .5 + 250)) * hz;
        if (lastAO >= 0 && (SET.ao > .5) != (lastAO > .5)) RemeshAll();
        lastAO = SET.ao; Gpu.SetAniso(SET.aniso > .5);
        wvT = (wvT + Math.Min(.1, Math.Max(0, tn - wvLast)) * (1 + .5 * Sky.Sea)) % 5000; wvLast = tn;
        long q0 = System.Diagnostics.Stopwatch.GetTimestamp(); ShadowPrep(); Prof(0, ref q0);
        // build the chunks that are still missing nearest-first (the dictionary order is arbitrary once chunks have been freed and re-added);
        // edited chunks (rebuilds) go before everything else, and when a lot is queued we spend a bit more of the frame on it
        ChunkWork(t0); Prof(1, ref q0);
        LodUploads(t0); MovingParts.PrepareVessels(); Prof(2, ref q0); // vessel sections uploaded with the rest, outside the render passes
        CollectLod(); Prof(3, ref q0);
        if (UI.mapOpen || UI.guideOpen) { FillUniforms(fogK, tn, hz); drawnAt = tn; Gpu.BeginFinal(0, 0, 0); return; } // (the map covers all of it: the whole world was drawn behind it)
        ShadowCollect();
        FillUniforms(fogK, tn, hz);
        ShadowDraw(); Prof(4, ref q0);

        ChunkMeshes.FaceCull = SET.facecull > .5; ChunkMeshes.DarkCull = SET.darkcull > .5; ChunkMeshes.PlantDist = SET.plantdist; ChunkMeshes.CoarseDist = SET.lodmesh; Mesher.CoarseMeshes = SET.lodmesh > 0; Mesher.MergeFar = ChunkMeshes.MergeFar = SET.mergefar > .5; ChunkMeshes.UpdateOutside();
        if (CloudMapDue) Gpu.CloudShadowMap();
        Gpu.Mark(1);
        Gpu.BeginScene();
        // 1) opaque voxel terrain; remember which chunks are visible for the water/glass passes
        Gpu.Bind(pOpaque); visList.Clear();
        foreach (var ch in chunks.Values)
        {
            if (ch.mesh == null && ch.wmesh == null) continue;
            if (!Vis(ch.mx, ch.my, ch.mz, ch.cr)) continue;
            visList.Add(ch);
        }
        // (CutMode 2) three steps: the depth of groups 12, 13 (box models, see-through faces, plants), what is see-through thrown away; the solid faces (0..11) by
        // the shader without discards, the early depth test kept; groups 12, 13 shaded where their depth is what is seen. (One pass, CutMode 0: every hidden pixel worked out.)
        for (int step = 0; step < 3; step++) { int pass = CutMode == 2 ? (step == 0 ? 2 : step == 1 ? 0 : 3) : CutMode == 1 ? (step == 0 ? 1 : 0) : step == 0 ? 1 : -1; if (pass < 0 || CutMode < 2 && step == 2) break; Gpu.Bind(pass == 1 ? pOpaque : pass == 0 ? pSolid : pass == 2 ? pCutDepth : pCut); // pass 0 solid, 1 see-through in one go, 2 their depth, 3 their colour
        foreach (var ch in visList)
        {
            if (ch.mesh == null) continue;
            double cd2 = (ch.mx - C.x) * (ch.mx - C.x) + (ch.my - C.y) * (ch.my - C.y) + (ch.mz - C.z) * (ch.mz - C.z);
            var cm = ChunkMeshes.Pick(ch, cd2); if (cm != ch.mesh && (pass == 0 || CutMode == 0)) CoarseDrawn++;
            Gpu.Push((float)(cm.org.X - C.x), (float)(cm.org.Y - C.y), (float)(cm.org.Z - C.z), 0);
            bool dark = !ChunkMeshes.DarkCull || !ChunkMeshes.CamOutside;
            if (!dark) { double ddx = ch.mx - C.x, ddy = ch.my - C.y, ddz = ch.mz - C.z; dark = ddx * ddx + ddy * ddy + ddz * ddz < (ChunkMeshes.DarkNear + ch.cr) * (ChunkMeshes.DarkNear + ch.cr); }
            bool plants = true;
            if (ChunkMeshes.PlantDist > 0) { double pdx = ch.mx - C.x, pdy = ch.my - C.y, pdz = ch.mz - C.z, pr = ChunkMeshes.PlantDist + ch.cr; plants = pdx * pdx + pdy * pdy + pdz * pdz < pr * pr; }
            int drawn = CutMode == 0 ? ChunkMeshes.DrawFacing(cm, C.x, C.y, C.z, dark, plants, ChunkMeshes.Far(ch, cm, cd2)) : ChunkMeshes.DrawFacing(cm, C.x, C.y, C.z, dark, plants, ChunkMeshes.Far(ch, cm, cd2), pass == 0 ? 0 : 12, pass == 0 ? 12 : Mesher.Groups);
            if (pass == 0 || CutMode == 0) { DrawnChunks++; AllIdx += cm.n; } if (pass != 2) DrawnIdx += drawn;
            { double dd = Math.Sqrt((ch.mx - C.x) * (ch.mx - C.x) + (ch.my - C.y) * (ch.my - C.y) + (ch.mz - C.z) * (ch.mz - C.z)); DistIdx[Math.Min(DistIdx.Length - 1, (int)(dd / 64))] += drawn; }
        } }
        Gpu.Mark(2);
        // 2) distant terrain
        DrawLod(pLod);
        // 3) sky last, depth-tested at the far plane: pixels already covered by terrain skip the expensive sky shader entirely
        if (!PlanetTerrain.Inside(new V3(C.x, C.y, C.z))) { Gpu.Bind(pSky); Gpu.DrawFull(); } // (no stars in a sea shut in under the ice)
        // the atmosphere's limb glow from orbit (added over the sky and the planet), then what moves: blades, shafts, vessels, entities.
        // These come after the glow (it has no depth test) so a vessel's walls hide it from inside; they are opaque and depth-tested, so
        // drawing them after the planet and the sky changes nothing else
        if (Air < .1 && !Atmosphere.Airless) { Gpu.Bind(pGlow); Gpu.DrawFull(); }
        Gpu.Bind(pOpaque); MovingParts.Draw();
        Gpu.Mark(3);
        // 4) translucent voxel water (writes depth so the LOD sea behind it is rejected), then glass + ice
        Gpu.Bind(pWater);
        foreach (var ch in visList)
        {
            var w = ch.wmesh; if (w == null || w.nw == 0) continue;
            Gpu.Push((float)(w.org.X - C.x), (float)(w.org.Y - C.y), (float)(w.org.Z - C.z), 1); DrawM(w, (uint)w.nw);
        }
        MovingParts.DrawVesselWater(); // vessels' lakes and pools: the same water, in their own frame
        Gpu.Bind(pGlass);
        foreach (var ch in visList)
        {
            var w = ch.wmesh; if (w == null || w.n <= w.nw) continue;
            Gpu.Push((float)(w.org.X - C.x), (float)(w.org.Y - C.y), (float)(w.org.Z - C.z), 2); DrawM(w, (uint)(w.n - w.nw), (uint)w.nw);
        }
        if (World.Planet.Sea > 0 || World.SeaId != Water) DrawLod(pSea);
        Gpu.Mark(4);
        DrawHighlight();
        // post-processing: bloom chain, then the composite (FXAA, bloom, god rays) into the swapchain; the UI is drawn on top of it
        Gpu.PostProcess(SET.bloom > .5, SET.clouds > 0 && Atmosphere.Cloudy, SET.fullfx < .5 ? frameNo & 3 : -1); ParticleDraw.Draw(); WeatherLook.Draw(Math.Max(0, tn - drawnAt)); drawnAt = tn;
        if (frameNo % 120 == 0)
        {
            // patches not used for 30 s go, and the oldest past 6,000 (about 100 MB); 240 frames (under a second at 300 FPS) dropped those
            // behind the camera, and turned back they were drawn coarse for a few frames while made again (the LOD's flash)
            lodDrop.Clear(); double now = NowMs;
            foreach (var kv in lodMap) if (LodOld ? kv.Value.t < frameNo - 240 : now - kv.Value.tm > 30000) lodDrop.Add(kv.Key);
            if (!LodOld && lodMap.Count - lodDrop.Count > LodKeep) lodDrop.AddRange(lodMap.Where(kv => now - kv.Value.tm <= 30000 && kv.Value.t < frameNo).OrderBy(kv => kv.Value.tm).Take(lodMap.Count - lodDrop.Count - LodKeep).Select(kv => kv.Key));
            foreach (var k in lodDrop) { Gpu.Free(lodMap[k].a); lodMap.Remove(k); }
        }
    }
}
