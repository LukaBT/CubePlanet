namespace CubePlanet;

/// <summary>All player-adjustable settings (saved to %APPDATA%/CubePlanet/settings.json).</summary>
public class Settings
{
    public static Settings SET = new(); // the active settings

    public double rd = 6, lod = 1, lodOn = 1, fov = 60, sens = 1, fly = 20, shadows = 3, clouds = 2, fog = 1, shInt = .5, day = 600, vsync = 1;
    public double wvA = 1, wvSpd = 1, wvLen = 1, wvK = 1.8, wvDir = 0, wvRip = 1, wvFoam = 1, wvOp = 1, tilt = 23.5;
    // graphics features (each can be switched off for slower PCs); msaa applies on the next start
    public double ao = 1, aniso = 1, bloom = 1, godrays = 1, fxaa = 1, ssr = 1, msaa = 4;
    public double ver; // settings file version (old files: 0)
    public double animals = 1;
    public double lodmesh = 160; // chunks farther than this draw a coarse 2 x 2 x 2 mesh (0 = off)
    public double plantdist = 0; // plants are drawn up to this many blocks away (0 = all; 160 saves ~3 % on the GPU)
    public double darkcull = 1; // don't draw unlit cave faces far away while the camera is outside (ChunkMeshes.DarkCull)
    public double mergefar = 1; // equal faces side by side drawn as one far away (Mesher.Merge)
    public double facecull = 1; // skip chunk faces that point away from the camera (ChunkMeshes.DrawFacing) // animals spawn by themselves (Entities/NaturalSpawn.cs)
    public double rscale = 1; // render resolution (fraction of the window); the UI always stays at full resolution
    public double tick = 1; // tick speed: how much faster farm blocks (soil, crops) tick than normal
    public double renderer = 0; // 0: Vulkan (DirectX 11 when this PC has no Vulkan), 1: DirectX 11 (applies on the next start)
    public double fullfx = 0; // 1: clouds, god rays, water reflections and cloud shadows worked out for every pixel every frame (slower, hardly different)
    public double lodnear = 1; // 1: distant land down to cells of some 14 m near the ground (World.MAXL); 0: as before (level 8 at most), some 9 % faster near the ground
    public double camship = 0; // 1: the camera outside a ship turns with it; 0: the planet stays down
    public Dictionary<string, int> keys = new(); // the keys that were changed (Keybinds): an action's name, the key's number
    public double full = 0; // 1: starts in full screen
    public double fpscap = 0; // frames a second at most (0: as many as there are)
    public double inverty = 0; // 1: the mouse forward looks down
    public double save = 1; // minutes between two savings
    public double volAll = .8, volShips = 1, volWorld = 1, volMachines = 1, volBlocks = 1, volScreen = .7, volAway = 0; // how loud (0 to 1); volAway 1: heard with another window in front too
    public double realgrav = 0; // 1: the player falls with real gravity (9.81 m/s^2, 1 block = 1 m) instead of the game's ~3 g

    public static readonly string[] PresetNames = { "LOW", "MEDIUM", "HIGH", "ULTRA" };
    //                                   shadows  ao  aniso bloom rays  ssr  fxaa msaa clouds
    static readonly double[][] PRESETS = { new double[] { 0, 0, 0, 0, 0, 0, 0, 0, 1 },
                                           new double[] { 1, 1, 1, 0, 0, 0, 1, 0, 1 },
                                           new double[] { 2, 1, 1, 1, 1, 1, 1, 0, 2 },
                                           new double[] { 3, 1, 1, 1, 1, 1, 1, 4, 3 } };
    double[] Vals() => new[] { shadows, ao, aniso, bloom, godrays, ssr, fxaa, msaa, clouds };
    public void ApplyPreset(int p) { var v = PRESETS[p]; shadows = v[0]; ao = v[1]; aniso = v[2]; bloom = v[3]; godrays = v[4]; ssr = v[5]; fxaa = v[6]; msaa = v[7]; clouds = v[8]; }
    /// <summary>Index of the preset the current values match, or -1 (custom).</summary>
    public int Preset() { var c = Vals(); for (int p = 0; p < PRESETS.Length; p++) if (PRESETS[p].SequenceEqual(c)) return p; return -1; }
}
