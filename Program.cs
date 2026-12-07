namespace CubePlanet;

public static class Program
{
    public static int Msaa = -1; // -1 = use the settings value
    public static readonly List<string> Overrides = new(); public static bool SyncMesh, BenchEdits, EditSync, ForceDx, ForceVk, BenchLeave; public static double Hour = -1, Yaw, Pitch, Up, TurnAt = -1; // bench camera: --hour 18 --yaw 90 --pitch -20 // --syncmesh: mesh on the main thread (debug)
    public static bool OrientShow, HatchShow; // --orientshow: bench builds a wall in front of the camera with blocks placed onto its face
    public static bool Showcase; // --showcase: bench places example blocks in front of the camera
    public static string PlayLaunch; public static bool DockView; // --playlaunch prefix (with --world of a --demolaunch world, --benchplayer): played with key presses, prefix_N.png
    public static string LaunchCheck; // --launchcheck prefix (with --world of a --demolaunch world, --benchplayer): the mission watched, prefix_N.png
    public static string StationCheck; // --stationcheck prefix (with --world of a --demostation world, --benchplayer): a scripted look around the station, prefix_N.png
    public static string EvaDemo; // --evademo prefix (with --world of a --demoorbit world): leaves the seat at 3 s and floats beside the ship; prefix_N.png every 4 s
    public static string DockDemo; // --dockdemo prefix (with --world of a --demoorbit world): the docking autopilot flies the seated vessel to the other's port; prefix_N.png every 8 s
    public static string FlyRocket; // --flyrocket prefix: --showrocket, then the assembled rocket is flown (seated, staged when it burns out); prefix_N.png every few seconds
    public static bool ShowRocket; // --showrocket: bench builds two rockets in front of the camera, assembles one, outlines the other
    public static bool BenchSave; // --benchsave: a bench run with --world saves the world when it ends
    public static int BenchEntities = -1, BenchItems = -1; // --benchentities N, --benchitems N
    public static bool BenchPlayer; // --benchplayer: a bench run with --world keeps the player mode the world was saved in
    public static bool BenchLife; // --benchanimals: a bench run also spawns animals and runs plant growth (normally off for repeatable runs)
    public static string WorldArg; // --world NAME: play that saved world right away (created with --radius / --seed if missing)
    public static string StartShot; // --startshot file.png: screenshot of the start screen, then quit
    public static string ShowUi; // --showui inventory|chest|furnace (with --showcase)
    public static bool NoVsync; public static double Bench, FlySpeed; public static string Shot; // --bench N: start right away, quit after N seconds and print FPS (--shot file.png saves the last frame)
    public static void Main(string[] args)
    {
        // everything (generation, meshing, UI) uses the block tables, and static tables (hotbar, palettes, ore lists) are built from the named block IDs, so the asset files are loaded before anything else
        int ai = Array.IndexOf(args, "--assets"); if (ai >= 0 && ai + 1 < args.Length) AssetPaths.Directory = Path.GetFullPath(args[ai + 1]); // --assets DIR: load another asset folder (e.g. an editor export)
        try { GameAssets.Load(); }
        catch (Exception e) when (e is IOException || e is InvalidDataException || e is KeyNotFoundException)
        {
            Console.Error.WriteLine("Could not load the game assets from " + AssetPaths.Directory + ":\n" + e.Message);
            Environment.ExitCode = 1; return;
        }
        // optional: CubePlanet --radius 1200 --seed 1337 --msaa 0|2|4|8 --novsync
        foreach (var a in args) { if (a == "--novsync") NoVsync = true; if (a == "--syncmesh") SyncMesh = true; if (a == "--benchedits") BenchEdits = true; if (a == "--dx11") ForceDx = true; if (a == "--benchleave") BenchLeave = true; if (a == "--vulkan") ForceVk = true; if (a == "--editsync") EditSync = true; if (a == "--showcase") Showcase = true; if (a == "--orientshow") OrientShow = true; if (a == "--hatchshow") HatchShow = true; if (a == "--showrocket") ShowRocket = true; if (a == "--benchsave") BenchSave = true; if (a == "--benchanimals") BenchLife = true; if (a == "--benchplayer") BenchPlayer = true; if (a == "--showsettings") UI.settingsOpen = true; }
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "--radius") UI.radiusStr = args[i + 1];
            if (args[i] == "--seed") UI.seedStr = args[i + 1];
            if (args[i] == "--msaa" && int.TryParse(args[i + 1], out int ms)) Msaa = Math.Max(0, ms);
            if (args[i] == "--shot") Shot = args[i + 1];
            if (args[i] == "--dockdemo") DockDemo = args[i + 1];
            if (args[i] == "--evademo") EvaDemo = args[i + 1];
            if (args[i] == "--stationcheck") StationCheck = args[i + 1];
            if (args[i] == "--launchcheck") LaunchCheck = args[i + 1];
            if (args[i] == "--playlaunch") PlayLaunch = args[i + 1];
            if (args[i] == "--dockview") DockView = true; // with --playlaunch: after docking, a look at the docked rocket from its pod and aboard
            if (args[i] == "--demoroot") WorldSave.Root = args[i + 1]; // a bench's --world from another worlds folder
            if (args[i] == "--flyrocket") { FlyRocket = args[i + 1]; ShowRocket = true; }
            if (args[i] == "--showui") ShowUi = args[i + 1];
            if (args[i] == "--world") WorldArg = args[i + 1];
            if (args[i] == "--startshot") StartShot = args[i + 1];
            if (args[i] == "--hour") double.TryParse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture, out Hour);
            if (args[i] == "--yaw") double.TryParse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture, out Yaw);
            if (args[i] == "--up") double.TryParse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture, out Up);
            if (args[i] == "--benchitems") int.TryParse(args[i + 1], out BenchItems); // bench: N dropped item stacks (every kind of item, so they cannot merge) around the camera
            if (args[i] == "--benchentities") int.TryParse(args[i + 1], out BenchEntities); // bench: N land animals around the camera (how many before the frame rate drops)
            if (args[i] == "--turnat") double.TryParse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture, out TurnAt); // bench: turn 180 degrees after N seconds, report the worst frame after it
            if (args[i] == "--pitch") double.TryParse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture, out Pitch);
            if (args[i] == "--set") Overrides.Add(args[i + 1]); // e.g. --set ao=0 (for this run only, not saved)
            if (args[i] == "--bench" && double.TryParse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture, out double bs)) Bench = bs;
            if (args[i] == "--flyspeed" && double.TryParse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture, out double fsp)) FlySpeed = fsp;
        }
        { int ia = Array.IndexOf(args, "--iconsheet"); if (ia >= 0 && ia + 1 < args.Length) { ItemIcons.WriteSheet(args[ia + 1]); return; } } // all item icons in one PNG (no window)
        { int ia = Array.IndexOf(args, "--demofarm"); if (ia >= 0 && ia + 1 < args.Length) { int js = Array.IndexOf(args, "--demosecs"), jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.RunFarm(args[ia + 1], js >= 0 && js + 1 < args.Length ? double.Parse(args[js + 1], System.Globalization.CultureInfo.InvariantCulture) : 120); return; } } // builds a saved world with three farms (no window)
        { int ia = Array.IndexOf(args, "--demoutility"); if (ia >= 0 && ia + 1 < args.Length) { int js = Array.IndexOf(args, "--demosecs"), jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.RunUtility(args[ia + 1], js >= 0 && js + 1 < args.Length ? double.Parse(args[js + 1], System.Globalization.CultureInfo.InvariantCulture) : 60); return; } } // builds a world with the machines that use energy (no window)
        { int ia = Array.IndexOf(args, "--demosteel"); if (ia >= 0 && ia + 1 < args.Length) { int js = Array.IndexOf(args, "--demosecs"), jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.RunSteel(args[ia + 1], js >= 0 && js + 1 < args.Length ? double.Parse(args[js + 1], System.Globalization.CultureInfo.InvariantCulture) : 420); return; } } // builds an automatic steel works (no window)
        { int ia = Array.IndexOf(args, "--demometals"); if (ia >= 0 && ia + 1 < args.Length) { int js = Array.IndexOf(args, "--demosecs"), jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.RunMetals(args[ia + 1], js >= 0 && js + 1 < args.Length ? double.Parse(args[js + 1], System.Globalization.CultureInfo.InvariantCulture) : 600); return; } } // builds a metal works: a balanced line for every metal (no window)
        { int ia = Array.IndexOf(args, "--demoaddgas"); if (ia >= 0 && ia + 1 < args.Length) { int js = Array.IndexOf(args, "--demosecs"), jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.RunAddGas(args[ia + 1], js >= 0 && js + 1 < args.Length ? double.Parse(args[js + 1], System.Globalization.CultureInfo.InvariantCulture) : 2400); return; } } // adds big gas tanks (air, oxygen, hydrogen) to a metal works world (no window)
        { int ia = Array.IndexOf(args, "--demoaddhall"); if (ia >= 0 && ia + 1 < args.Length) { int js = Array.IndexOf(args, "--demosecs"), jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.RunAddHall(args[ia + 1], js >= 0 && js + 1 < args.Length ? double.Parse(args[js + 1], System.Globalization.CultureInfo.InvariantCulture) : 1800); return; } } // adds an assembly hall fed by belts from the metal works (no window)
        { int ia = Array.IndexOf(args, "--demoaddcoal"); if (ia >= 0 && ia + 1 < args.Length) { int js = Array.IndexOf(args, "--demosecs"), jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.RunAddCoal(args[ia + 1], js >= 0 && js + 1 < args.Length ? double.Parse(args[js + 1], System.Globalization.CultureInfo.InvariantCulture) : 900); return; } } // adds the coal and limestone supply to a metal works world (no window)
        { int ia = Array.IndexOf(args, "--demosprinkler"); if (ia >= 0 && ia + 1 < args.Length) { int js = Array.IndexOf(args, "--demosecs"), jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.RunSprinkler(args[ia + 1], js >= 0 && js + 1 < args.Length ? double.Parse(args[js + 1], System.Globalization.CultureInfo.InvariantCulture) : 90); return; } } // builds a world showing how the sprinkler works (no window)
        { int ia = Array.IndexOf(args, "--demotank"); if (ia >= 0 && ia + 1 < args.Length) { int js = Array.IndexOf(args, "--demosecs"), jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.RunTank(args[ia + 1], js >= 0 && js + 1 < args.Length ? double.Parse(args[js + 1], System.Globalization.CultureInfo.InvariantCulture) : 60); return; } } // builds a world with pumped storage in a pressurized tank (no window)
        { int ia = Array.IndexOf(args, "--demolaunch"); if (ia >= 0 && ia + 1 < args.Length) { int jp = Array.IndexOf(args, "--payload"); if (jp >= 0 && jp + 1 < args.Length) DemoWorld.Payload = double.Parse(args[jp + 1], System.Globalization.CultureInfo.InvariantCulture); int js = Array.IndexOf(args, "--demosecs"), jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.RunLaunch(args[ia + 1], js >= 0 && js + 1 < args.Length ? double.Parse(args[js + 1], System.Globalization.CultureInfo.InvariantCulture) : 7200); return; } } // the station and a ground station with a rocket; the launch autopilot flies it there (no window)
        { int ia = Array.IndexOf(args, "--demostation"); if (ia >= 0 && ia + 1 < args.Length) { int js = Array.IndexOf(args, "--demosecs"), jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.RunStation(args[ia + 1], js >= 0 && js + 1 < args.Length ? double.Parse(args[js + 1], System.Globalization.CultureInfo.InvariantCulture) : 600); return; } } // a space station in orbit, the player aboard (no window)
        { int ia = Array.IndexOf(args, "--benchspin"); if (ia >= 0) { double mins = ia + 1 < args.Length && double.TryParse(args[ia + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double mm) ? mm : 20, hz = ia + 2 < args.Length && double.TryParse(args[ia + 2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double hh) ? hh : 60; DemoWorld.BenchSpin(mins, hz, Array.IndexOf(args, "--lopsided") >= 0); return; } } // headless: a spinning ring station over time
        { int ia = Array.IndexOf(args, "--demoringstation"); if (ia >= 0 && ia + 1 < args.Length) { int jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.RunRingStation(args[ia + 1]); return; } } // the ring station whole (no window)
        { int ia = Array.IndexOf(args, "--demoframe"); if (ia >= 0 && ia + 1 < args.Length) { int jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.RunFrame(args[ia + 1], Array.IndexOf(args, "--built") >= 0 || Array.IndexOf(args, "--spin") >= 0 || Array.IndexOf(args, "--spinup") >= 0, Array.IndexOf(args, "--spin") >= 0, Array.IndexOf(args, "--inhub") >= 0, Array.IndexOf(args, "--spinup") >= 0); return; } } // a station core with a Ring Frame (no window)
        { int ia = Array.IndexOf(args, "--benchroom"); if (ia >= 0 && ia + 1 < args.Length) { var rs = args[ia + 1].Split(','); DemoWorld.BenchRingRoom(double.Parse(rs[0], System.Globalization.CultureInfo.InvariantCulture), int.Parse(rs[1])); return; } } // headless: a ring hall's air as one room
        { int ia = Array.IndexOf(args, "--demoring"); if (ia >= 0 && ia + 1 < args.Length) { int jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; int js = Array.IndexOf(args, "--ringsize"); var rs = js >= 0 && js + 1 < args.Length ? args[js + 1].Split(',') : null; Environment.ExitCode = rs != null ? DemoWorld.RunRing(args[ia + 1], double.Parse(rs[0], System.Globalization.CultureInfo.InvariantCulture), int.Parse(rs[1])) : DemoWorld.RunRing(args[ia + 1]); return; } } // a ring hall on the ring's curved band in orbit (no window)
        { int ia = Array.IndexOf(args, "--demoorbit"); if (ia >= 0 && ia + 1 < args.Length) { int jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.RunOrbit(args[ia + 1]); return; } } // two ships in orbit on a radius-300,000 world, then a docking dry run (no window)
        { int ia = Array.IndexOf(args, "--demomill"); if (ia >= 0 && ia + 1 < args.Length) { int js = Array.IndexOf(args, "--demosecs"), jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.RunMill(args[ia + 1], js >= 0 && js + 1 < args.Length ? double.Parse(args[js + 1], System.Globalization.CultureInfo.InvariantCulture) : 60); return; } } // builds a world with a windmill driving a millstone, a sawmill and a wind pump (no window)
        { int ia = Array.IndexOf(args, "--demoelectric"); if (ia >= 0 && ia + 1 < args.Length) { int js = Array.IndexOf(args, "--demosecs"), jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.RunElectric(args[ia + 1], js >= 0 && js + 1 < args.Length ? double.Parse(args[js + 1], System.Globalization.CultureInfo.InvariantCulture) : 30); return; } } // builds a world with solar panels, lamps, electric furnaces and a motor at sunset (no window)
        { int ia = Array.IndexOf(args, "--demogrid2"); if (ia >= 0 && ia + 1 < args.Length) { int js = Array.IndexOf(args, "--demosecs"), jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.RunGridLong(args[ia + 1], js >= 0 && js + 1 < args.Length ? double.Parse(args[js + 1], System.Globalization.CultureInfo.InvariantCulture) : 60); return; } } // builds a world with every voltage level and a very long power line (no window)
        { int ia = Array.IndexOf(args, "--demogrid"); if (ia >= 0 && ia + 1 < args.Length) { int js = Array.IndexOf(args, "--demosecs"), jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.RunGrid(args[ia + 1], js >= 0 && js + 1 < args.Length ? double.Parse(args[js + 1], System.Globalization.CultureInfo.InvariantCulture) : 60); return; } } // builds a saved world with a power line from a wind farm to a town (no window)
        { int ia = Array.IndexOf(args, "--demowind"); if (ia >= 0 && ia + 1 < args.Length) { int js = Array.IndexOf(args, "--demosecs"), jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.RunWind(args[ia + 1], js >= 0 && js + 1 < args.Length ? double.Parse(args[js + 1], System.Globalization.CultureInfo.InvariantCulture) : 60); return; } } // builds a saved world with a wind farm and a coal plant (no window)
        { int ia = Array.IndexOf(args, "--demoworld"); if (ia >= 0 && ia + 1 < args.Length) { int js = Array.IndexOf(args, "--demosecs"), jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = DemoWorld.Run(args[ia + 1], js >= 0 && js + 1 < args.Length ? double.Parse(args[js + 1], System.Globalization.CultureInfo.InvariantCulture) : 200); return; } } // builds a saved world with hydro plants (no window)
        if (Array.IndexOf(args, "--hydrostats") >= 0) { var sw = System.Diagnostics.Stopwatch.StartNew(); World.InitWorldData(double.TryParse(UI.radiusStr, out var hr) ? hr : 1200, int.TryParse(UI.seedStr, out var hs) && hs != 0 ? hs : 1337); Console.WriteLine($"HYDRO {Hydrology.Stats()}, world init {sw.ElapsedMilliseconds} ms"); int hp = Array.IndexOf(args, "--hydropng"); if (hp >= 0 && hp + 1 < args.Length) Hydrology.WritePng(args[hp + 1]); return; }
        { int ia = Array.IndexOf(args, "--benchworld"); if (ia >= 0 && ia + 1 < args.Length) { int jt = Array.IndexOf(args, "--benchticks"), jr = Array.IndexOf(args, "--demoroot"); if (jr >= 0 && jr + 1 < args.Length) WorldSave.Root = args[jr + 1]; Environment.ExitCode = WorldBench.Run(args[ia + 1], jt >= 0 && jt + 1 < args.Length ? int.Parse(args[jt + 1]) : 300); return; } } // headless: machine tick cost of a saved world
        { int ia = Array.IndexOf(args, "--benchgas"); if (ia >= 0) { DemoWorld.BenchGas(ia + 1 < args.Length && int.TryParse(args[ia + 1], out int gn) ? gn : 40); return; } } // headless: many gas compressors on one manifold
        { int ia = Array.IndexOf(args, "--watchanimals"); if (ia >= 0 && ia + 1 < args.Length) { int jd = Array.IndexOf(args, "--days"); Environment.ExitCode = AnimalWatch.Run(args[ia + 1], jd >= 0 && jd + 1 < args.Length ? double.Parse(args[jd + 1], System.Globalization.CultureInfo.InvariantCulture) : 3); return; } } // headless: do a world's animals find food and water?
        if (Array.IndexOf(args, "--benchlife") >= 0) { LifeBench.Run(30); return; } // headless cost of animals and plant growth near spawn
        if (Array.IndexOf(args, "--benchfly") >= 0) { FlyBench.Run(); return; } // headless main-thread cost of flying fast
        if (Array.IndexOf(args, "--benchgen") >= 0) { GenBench.Run(); return; } // headless cost of block lookups in ungenerated chunks
        if (Array.IndexOf(args, "--benchwater") >= 0) { WaterBench.Run(); return; } // headless cave water + water simulation cost
        NativeLibs.Preload("shaderc_shared.dll", "spirv-cross.dll"); // single-file .exe: native libraries live in the unpack folder
        if (Array.IndexOf(args, "--dxshaders") >= 0) { Environment.ExitCode = DxProbe.Run(); return; } // headless: every shader through the Direct3D 11 path
        if (Array.IndexOf(args, "--genprofile") >= 0) { GenProfile.Run(double.TryParse(UI.radiusStr, out var gr) ? gr : 1200, int.TryParse(UI.seedStr, out var gs2) && gs2 != 0 ? gs2 : 1337); return; } // headless: generation + meshing time per phase, one thread
        if (Array.IndexOf(args, "--meshhash") >= 0) { MeshHash.Run(); return; } // headless: one hash over every mesh around spawn (mesher changes must keep it)
        if (Array.IndexOf(args, "--benchmachines") >= 0) { DemoWorld.BenchMachines(); return; } // headless: machine + water tick time for 64 / 256 / 1024 factory modules
        if (Array.IndexOf(args, "--benchedit") >= 0) { EditBench.Run(); return; } // headless block-edit cost
        if (Array.IndexOf(args, "--selftest") >= 0) { Environment.ExitCode = SelfTest.Run(); return; } // headless rule checks
        if (Array.IndexOf(args, "--fingerprint") >= 0)
        {   // headless world fingerprint (no window): --fingerprint [--radius N] [--seed N] [--fprd CHUNKS]
            int fprd = 12; int fi = Array.IndexOf(args, "--fprd"); if (fi >= 0 && fi + 1 < args.Length) int.TryParse(args[fi + 1], out fprd);
            Fingerprint.Run(double.TryParse(UI.radiusStr, out var fr) ? fr : 1200, int.TryParse(UI.seedStr, out var fs) && fs != 0 ? fs : 1337, fprd);
            return;
        }
        // a new world made on the start screen defaults to radius 300,000 (Earth gravity, space at 66 km, 1.55 km/s orbits: VESSELS.md);
        // benches and tools keep 1200 unless --radius is given, so their reference numbers stay comparable
        if (Bench <= 0 && Array.IndexOf(args, "--radius") < 0) UI.radiusStr = UI.NewWorldRadius;
        using var game = new Game();
        game.Run();
    }
}
