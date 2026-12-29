using System.Text;

namespace CubePlanet;

// GLSL sources extracted verbatim from the original WebGL2 page (weather-only programs removed).
// Compiled for Vulkan by Gpu.Spirv: it prepends #version 450, one std140 uniform block holding every loose uniform below
// (the 'uniform ...;' lines are stripped), push constants (uO, uWt, uK) and the sampler bindings.
// Vulkan clip space: Y points down and depth is reverse-Z (1 = near plane, 0 = infinitely far).
// The sources live in Rendering/Shaders and are embedded into the exe (resource name "shaders/<file>"); they are read once at startup.
public static class Glsl
{
    public static readonly string HEADER = Load("header.glsl"); // prepended to every shader by Gpu.Spirv: #version, the std140 Frame block, push constants, sampler bindings
    public static readonly string WAVE = Load("wave.glsl"); // ocean wave functions
    public static readonly string COMMON_BODY = Load("common.glsl"); // sky, fog, lighting, shadows, clouds, water and glass shading shared by the scene shaders
    public static readonly string RAY = Load("view_ray.glsl"); // view ray for fullscreen passes
    public static readonly string FSV = Load("fullscreen.vert"); // fullscreen triangle vertex shader
    /// <summary>Voxel terrain (opaque / water / glass). The flames' pictures follow each other in the texture array: the shader shows one after the other.</summary>
    public static string PV_VS => pvVs.Replace("FIRE_FIRST", GameAssets.BlockTex("fire_0").ToString(System.Globalization.CultureInfo.InvariantCulture) + "."); static readonly string pvVs = Load("terrain.vert");
    public static readonly string PV_FS = Load("terrain.frag");
    /// <summary>The voxel shader for solid faces: without the two discards (see-through pixels, dry cells under water), so the GPU keeps its early depth test and
    /// does not work out pixels that something nearer hides (a third of the terrain pass's pixels on Earth's ground).</summary>
    public static readonly string PV_FS_SOLID = "layout(early_fragment_tests) in;\n" + Without(Without(PV_FS, "if(uWt<.5&&c.a<.5)discard;"), "if(uWt>.5&&uWt<1.5&&!(uWt>1.15&&uWt<1.35)&&uDryN.x>.5&&dryAt(vP))discard;");
    /// <summary>Depth only, for the see-through faces before they are worked out: their texture's see-through pixels thrown away, nothing else (the full shader's inputs, so they are matched as in it).</summary>
    public static readonly string PV_FS_DEPTH = PV_FS[..PV_FS.IndexOf('\n')] + "\nout vec4 o;layout(location=1) out float oD;\nvoid main(){vec4 c=(vF&64u)!=0u?texture(uE,vec3(vUv,vL)):texture(uT,vec3(vUv,vL));if(c.a<.5)discard;o=vec4(0);oD=0.;}\n";
    static string Without(string s, string part) => s.Contains(part) ? s.Replace(part, "") : throw new InvalidOperationException("terrain.frag changed: '" + part + "' is not in it");
    public static readonly string PS_VS = Load("terrain_shadow.vert"); // voxel terrain shadow pass
    public static readonly string PS_FS = Load("terrain_shadow.frag");
    public static readonly string PL_VS = Load("lod.vert"); // LOD terrain
    public static readonly string PL_FS = Load("lod.frag");
    public static readonly string PW_VS = Load("lod_sea.vert"); // LOD sea
    public static readonly string PW_FS = Load("lod_sea.frag");
    public static readonly string PK_FS = Load("sky.frag"); // sky, stars, aurora
    public static readonly string CLOUD_FS = Load("clouds.frag"); // volumetric clouds (half resolution)
    public static readonly string CLOUD_RESOLVE = Load("cloud_resolve.frag"), CLOUD_SHADOW = Load("cloud_shadow.frag"); // a quarter of the clouds a frame put together; their shadows' map
    public static readonly string PG_FS = Load("glow.frag"); // atmosphere limb glow
    public static readonly string LS_VS = Load("lod_shadow.vert"); // LOD terrain shadow pass
    public static readonly string LS_FS = Load("lod_shadow.frag");
    public static readonly string POST_COMMON = Load("post_common.glsl"); // post-processing helpers (fullscreen triangle from FSV; uO.xy = source texel size)
    public static readonly string BLOOM_PRE = Load("bloom_pre.frag"); // bloom chain
    public static readonly string BLOOM_DOWN = Load("bloom_down.frag");
    public static readonly string BLOOM_UP = Load("bloom_up.frag");
    public static readonly string COMPOSITE = Load("composite.frag"); // tone map, god rays, SSR, FXAA, upscale
    public static readonly string PHL_VS = Load("highlight.vert"); // block highlight
    public static readonly string PHL_FS = Load("highlight.frag"), DROP_VS = Load("drop.vert"), DROP_FS = Load("drop.frag"); // (rain, snow, lightning)
    public static readonly string PARTICLE_VS = Load("particle.vert"), PARTICLE_FS = Load("particle.frag"); // (Particles/ParticleDraw.cs)
    public static readonly string UI_VS = Load("ui.vert"); // 2D UI layer
    public static readonly string UI_FS = Load("ui.frag");

    static string Load(string file)
    {
        using var s = typeof(Glsl).Assembly.GetManifestResourceStream("shaders/" + file) ?? throw new FileNotFoundException("embedded shader missing", file);
        using var r = new StreamReader(s, new UTF8Encoding(false));
        return r.ReadToEnd();
    }
}
