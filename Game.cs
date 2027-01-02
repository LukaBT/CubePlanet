using System.Text.Json;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace CubePlanet;

public class Game : GameWindow
{
    static readonly string SettingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CubePlanet", "settings.json");
    /// <summary>Tests: what is done on the start screen, one after the other (CP_MENU: buttons by their names; type=, key=, wheel=, wait= seconds, pic= a picture's name, quit).</summary>
    static readonly Queue<string> menuDo = Environment.GetEnvironmentVariable("CP_MENU") is { Length: > 0 } ms ? new(ms.Split(';')) : null; double menuWait;
    void MenuScript()
    {
        if (UI.FcPress != null || Gpu.ShotPath != null || Renderer.NowMs < menuWait || menuDo.Count == 0) return; string t = menuDo.Dequeue(); var kv = t.Split('=', 2); string a = kv.Length > 1 ? kv[1] : ""; Console.WriteLine($"MENU {Renderer.NowMs / 1000:0.0}s {t} (started {World.Started}, loading {Loading.On}: {Loading.Text})");
        switch (kv.Length > 1 || t is "quit" or "leave" or "options" ? kv[0] : "") { case "type": foreach (char c in a) UI.MenuChar(c); break; case "key": UI.MenuKey(Enum.Parse<Keys>(a)); break; case "wheel": UI.scroll += double.Parse(a, System.Globalization.CultureInfo.InvariantCulture); break; case "wait": menuWait = Renderer.NowMs + 1000 * double.Parse(a, System.Globalization.CultureInfo.InvariantCulture); break; case "pic": Gpu.ShotPath = a; break; case "quit": Close(); break; case "leave": UI.OnLeave?.Invoke(); break; case "options": UI.OpenOptions(); break; default: UI.FcPress = t; break; }
    }
    /// <summary>Waits till a frame has taken so long (ms): asleep for most of it, the last two awake (Windows wakes one up to a millisecond or two late).</summary>
    static void Cap(double from, double ms) { double left = from + ms - Renderer.NowMs; if (left > 2.5) Thread.Sleep((int)(left - 2)); while (Renderer.NowMs < from + ms) Thread.SpinWait(60); }
    /// <summary>The window comes up with its first picture on it, and the small one that was there till then goes.</summary>
    bool shownOnce; void ShowWindow() { shownOnce = true; if (!Program.Played) return; IsVisible = true; if (Settings.SET.full > .5) WindowState = WindowState.Fullscreen; Focus(); Splash.End(); }
    double lastT, editT, lastSpace, lastW, lastRender; bool blockClick; int hudFrame; string hudCache = "";
    bool wDown, autoLow, vkFallback; int startFrames;

    /// <summary>The window's size at the start: 1280 x 720, or CP_SIZE="WxH" (benches at the player's own screen size).</summary>
    static Vector2i StartSize() => Environment.GetEnvironmentVariable("CP_SIZE")?.Split('x') is { Length: 2 } wh && int.TryParse(wh[0], out int sw) && int.TryParse(wh[1], out int sh) ? new Vector2i(sw, sh) : new Vector2i(1280, 720);
    public Game() : base(GameWindowSettings.Default, new NativeWindowSettings
    {
        StartVisible = !Program.Played, ClientSize = StartSize(), Title = "Cube Planet", API = ContextAPI.NoAPI, // Vulkan / Direct3D 11: GLFW creates no GL context
    }) { }

    protected override void OnLoad()
    {
        base.OnLoad();
        bool firstStart = !File.Exists(SettingsPath);
        try { if (File.Exists(SettingsPath)) Settings.SET = JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath), new JsonSerializerOptions { IncludeFields = true }) ?? new Settings(); } catch { }
        if (Program.NoVsync) Settings.SET.vsync = 0;
        Renderer.VW = FramebufferSize.X; Renderer.VH = FramebufferSize.Y;
        foreach (var o in Program.Overrides)
        {
            var kv = o.Split('='); var fld = typeof(Settings).GetField(kv[0]);
            if (fld != null && kv.Length == 2 && double.TryParse(kv[1], System.Globalization.CultureInfo.InvariantCulture, out double ov)) fld.SetValue(Settings.SET, ov);
        }
        if (Settings.SET.ver < 2) { if (Settings.SET.shadows >= 1) Settings.SET.shadows = 3; Settings.SET.ver = 2; } // older settings files had a single on/off shadow switch
        unsafe
        {
            Func<bool, int> pick = integrated =>
            {
                // first start on integrated graphics (school / office PCs, laptops): start from the LOW preset at 75 % resolution and a shorter view
                if (firstStart && integrated && Program.Overrides.Count == 0) { Settings.SET.ApplyPreset(0); Settings.SET.lodnear = 0; Settings.SET.rscale = .75; Settings.SET.rd = Math.Min(Settings.SET.rd, 6); autoLow = true; }
                return Program.Msaa >= 0 ? Program.Msaa : (int)Settings.SET.msaa;
            };
            // renderer: Vulkan unless the settings or --dx11 ask for DirectX 11; a PC without Vulkan (Intel HD 4000 / 4400 / 5500 ...) gets DirectX 11
            bool dx = Program.ForceDx || (!Program.ForceVk && Settings.SET.renderer > .5);
            if (!dx)
                try { Gpu.Init(WindowPtr, pick, Settings.SET.vsync > .5); }
                catch (Exception ex) { Console.Error.WriteLine("Vulkan is not available (" + ex.Message + "): using DirectX 11"); dx = true; vkFallback = true; }
            if (dx) { Dx.Init(WindowPtr, pick, Settings.SET.vsync > .5); Gpu.DeviceName = Dx.DeviceName; Gpu.Integrated = Dx.Integrated; }
        }
        if (Program.Played) Splash.Say("PREPARING THE PICTURE", .9);
        void Trace(string what) { if (Program.Bench > 0) Console.WriteLine($"START {what} after {(DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalSeconds:0.0} s"); } Trace("graphics card");
        Gpu.SetRenderScale(Settings.SET.rscale);
        Renderer.InitGpu(); UI.Init(); Gpu.WriteDescriptors(); Trace("shaders");
        if (autoLow) UI.Note("Integrated graphics detected: LOW preset at 75% resolution (change it in Esc > GRAPHICS)", 8);
        Title = $"Cube Planet ({(Dx.On ? "DirectX 11" : "Vulkan")}, {Gpu.DeviceName})";
        if (vkFallback) UI.Note("This PC has no Vulkan: running on DirectX 11", 6);
        UI.OnFullscreen = () => { WindowState = WindowState == WindowState.Fullscreen ? WindowState.Normal : WindowState.Fullscreen; Settings.SET.full = WindowState == WindowState.Fullscreen ? 1 : 0; };
        PlayerInventory.Init(); UI.Pick(2); if (Program.Played || Program.Bench > 0 && Environment.GetEnvironmentVariable("CP_SOUND") is { Length: > 0 }) Sounds.Begin(Program.Played && menuDo == null || Environment.GetEnvironmentVariable("CP_SOUND") == "speakers"); // (benches make none unless asked: CP_SOUND=1, for a tape)
        Renderer.VW = FramebufferSize.X; Renderer.VH = FramebufferSize.Y;
        ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        if (Environment.GetEnvironmentVariable("CP_TYPEPROF") == "1") EnergyNet.TypeProf = new(); UI.OnStart = StartGame; UI.OnLeave = LeaveWorld; UI.OnQuit = Close; BlockActions.Spread = true; GasRooms.BackgroundFills = true; // (the window: each machine step's ticks spread over the frames; vessels' rooms filled on background threads)
        if (Program.Bench > 0)
        {   // bench: fixed free camera above the spawn point; --world loads a saved world (saved again at the end only with --benchsave)
            var bw = Program.WorldArg == null ? null : WorldSave.List().FirstOrDefault(i => i.Name == Program.WorldArg);
            if (bw == null) { PlayerPhysics.P.on = false; StartGame(null); }
            else { StartGame(bw); if (!Program.BenchPlayer) PlayerPhysics.P.on = false; if (!Program.BenchSave && !Live) WorldSave.Current = null; } // --benchplayer: as saved (walking player)
            BenchView();
            if (Environment.GetEnvironmentVariable("CP_WARP") is { Length: > 0 } wl && int.TryParse(wl, out int wli)) while (TimeWarp.Level < Math.Min(wli, TimeWarp.Levels.Length - 1)) TimeWarp.Faster(); // (bench: run warped, CP_WARP = the level)
        }
        else if (Program.WorldArg != null) { var w = WorldSave.List().FirstOrDefault(i => i.Name == Program.WorldArg); if (w == null) UI.nameStr = Program.WorldArg; StartGame(w); }
    }
    /// <summary>Screenshots of a vessel (bench runs): CP_CAM = "x,y,z,lx,ly,lz" puts the player's eyes at local point (x, y, z) of the vessel
    /// they ride (or the first one), looking at (lx, ly, lz); CP_OPEN_UI = "x,y,z" opens the screen of the block
    /// in that cell of it.</summary>
    static double[] ringCam; static Vessel ringCamV;
    /// <summary>CP_LOOKAT: the eyes held at a vessel's local point every frame, looking at another.</summary>
    static Vessel lookV; static V3 lookE, lookAt;
    static void HoldLookCam() { V3 eye = lookV.ToWorld(lookE), f = M.Nrm(lookV.ToWorld(lookAt) - eye), up = lookV.DirToWorld(new V3(0, 1, 0)); C.f = f; C.u = M.Nrm(up - f * M.Dot(up, f)); C.x = eye.X; C.y = eye.Y; C.z = eye.Z; }
    /// <summary>CP_RINGCAM: the eyes held at the ring's point every frame (a screenshot from up in the air: the player would fall).</summary>
    static void HoldRingCam()
    {
        var rv = ringCamV; var rb = rv.Ring; var r = ringCam; int RX = Vessel.RX;
        V3 le = rv.Point(RX + r[0], r[1], r[2]), lt = rv.Point(RX + r[3], r[4], r[5]);
        V3 eye = rv.ToWorld(le), at = rv.ToWorld(lt), f = M.Nrm(at - eye), up = rv.DirToWorld(M.Nrm(new V3(rb.Cx - le.X, rb.Cy - le.Y, 0)));
        var P = PlayerPhysics.P; P.p = eye - up * PlayerPhysics.EYE; if (P.ride == rv) { P.lp = rv.ToLocal(P.p); P.lv = new V3(); } // (held: no fall speed builds up)
        C.f = f; C.u = M.Nrm(up - f * M.Dot(up, f)); C.x = eye.X; C.y = eye.Y; C.z = eye.Z;
    }
    static void BenchView()
    {
        if (Environment.GetEnvironmentVariable("CP_HOUR") is { Length: > 0 } hs) Sky.Lost = (double.Parse(hs, System.Globalization.CultureInfo.InvariantCulture) - 12) / 24 * 2 * Math.PI; // the ring's hour (RingDay)
        // CP_ORBITCAM = "km,lat,lon": the free camera that high over that place, looking at the planet's middle (the planet's far terrain from orbit)
        if (Environment.GetEnvironmentVariable("CP_ORBITCAM") is { Length: > 0 } oc && oc.Split(',') is { Length: 3 } ocp)
        {
            double Ov(string t) => double.Parse(t, System.Globalization.CultureInfo.InvariantCulture);
            V3 d = OrbitPlan.Dir(Ov(ocp[1]) * Math.PI / 180, Ov(ocp[2]) * Math.PI / 180), eye = d * (World.R + Ov(ocp[0]) * 1000);
            var P0 = PlayerPhysics.P; P0.on = false; P0.ride = null; P0.space = true; C.x = eye.X; C.y = eye.Y; C.z = eye.Z;
            V3 t0 = M.Nrm(M.Cross(d, Math.Abs(d.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))); C.u = d; C.f = M.Nrm(-d * .99 + t0 * .14); // (up away from the planet, as the free camera keeps it; looking down as far as it lets)
            if (Pilot.Seated) Pilot.Leave(); return;
        }
        var v = PlayerPhysics.P.ride ?? Vessels.All.FirstOrDefault(); if (v == null) return;
        double[] N(string s) => s.Split(',').Select(t => double.Parse(t, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        // CP_LOOKAT = "block,dx,dy,dz": the eyes (dx, dy, dz) from the first block of that name on any vessel (its own cells), looking at it
        if (Environment.GetEnvironmentVariable("CP_LOOKAT") is { Length: > 0 } la && la.Split(',') is { Length: 4 } lp4)
        {
            int bid = GameAssets.BlockReg.Id(lp4[0]); double[] d3 = N(string.Join(",", lp4.Skip(1)));
            foreach (var lv in Vessels.All)
                foreach (var (bx, by, bz, cid, _) in lv.Cells())
                {
                    if (bid == 0 || cid != bid) continue;
                    V3 at = lv.ToWorld(bx + .5, by + .5, bz + .5), eye = lv.ToWorld(bx + .5 + d3[0], by + .5 + d3[1], bz + .5 + d3[2]);
                    V3 f = M.Nrm(at - eye), up = lv.DirToWorld(new V3(0, 1, 0));
                    lookV = lv; lookE = new V3(bx + .5 + d3[0], by + .5 + d3[1], bz + .5 + d3[2]); lookAt = new V3(bx + .5, by + .5, bz + .5); var P = PlayerPhysics.P; P.on = false; P.ride = null; P.space = true; C.f = f; C.u = M.Nrm(up - f * M.Dot(up, f)); C.x = eye.X; C.y = eye.Y; C.z = eye.Z;
                    Console.WriteLine($"LOOKAT {lp4[0]} on {lv.Name} at {bx},{by},{bz}"); return;
                }
        }
        // CP_RINGCAM = "i,y,k,li,ly,lk": the same inside a ring's band, in its own cells (i round it, y layers in from its floor, k across),
        // the eyes' up toward its axis (CP_RINGINFO prints its size and where its spokes' ladders come down)
        if (Vessels.All.FirstOrDefault(x => x.Ring is { Hull: false }) is { } rv)
        {
            var rb = rv.Ring; int RX = Vessel.RX;
            if (Environment.GetEnvironmentVariable("CP_RINGINFO") == "1")
            {
                int lad = GameAssets.BlockReg.Id("ladder"); var sp = new List<int>();
                for (int i = 0; i < rb.N; i++) for (int k = 0; k < rb.W; k++) if (rv.Get(RX + i, 1, k) == lad) { sp.Add(i * 1000 + k); }
                Console.WriteLine($"RINGINFO N {rb.N} T {rb.T} W {rb.W} Rout {rb.Rout:0.0} spokes(i*1000+k) {string.Join(" ", sp)}");
            }
            if (Environment.GetEnvironmentVariable("CP_RINGCAM") is { Length: > 0 } rs && N(rs) is { Length: 6 } r)
            {
                ringCam = r; ringCamV = rv;
                V3 le = rv.Point(RX + r[0], r[1], r[2]), lt = rv.Point(RX + r[3], r[4], r[5]);
                V3 eye = rv.ToWorld(le), at = rv.ToWorld(lt), f = M.Nrm(at - eye);
                V3 upl = new V3(rb.Cx - le.X, rb.Cy - le.Y, 0); V3 up = rv.DirToWorld(M.Nrm(upl));
                var P = PlayerPhysics.P; P.on = true; P.fly = true; P.space = false; P.ride = null; P.p = eye - up * PlayerPhysics.EYE; Riding.Board(rv, Vessels.PointVel(rv, P.p));
                C.f = f; C.u = M.Nrm(up - f * M.Dot(up, f)); C.x = eye.X; C.y = eye.Y; C.z = eye.Z;
                return;
            }
        }
        if (Environment.GetEnvironmentVariable("CP_CAM") is { Length: > 0 } cs && N(cs) is { Length: 6 } c)
        {
            V3 eye = v.ToWorld(c[0], c[1], c[2]), at = v.ToWorld(c[3], c[4], c[5]), up = v.DirToWorld(new V3(0, 1, 0)), f = M.Nrm(at - eye);
            // the player's body there, floating, its eyes at the point (the free camera's place is not kept on loading)
            var P = PlayerPhysics.P; P.on = true; P.fly = false; P.space = false; P.ride = null; P.p = eye - up * PlayerPhysics.EYE; Riding.Board(v, Vessels.PointVel(v, P.p));
            C.f = f; C.u = M.Nrm(up - f * M.Dot(up, f)); C.x = eye.X; C.y = eye.Y; C.z = eye.Z;
        }
        if (Environment.GetEnvironmentVariable("CP_OPEN_UI") is { Length: > 0 } us && N(us) is { Length: 3 } u)
        {
            int x = (int)u[0], y = (int)u[1], z = (int)u[2], id = v.Get(x, y, z);
            if (id > 0 && DEFS[id]?.UiId is string ui && ui.Length > 0) UI.OpenBlockUi(ui[(ui.IndexOf(':') + 1)..], v.At(x, y, z), id);
        }
    }
    protected override void OnUnload()
    {
        if (WorldSave.Current != null) try { WorldSave.Save(); } catch (Exception ex) { Console.Error.WriteLine("Saving the world failed: " + ex.Message); }
        if (Program.Overrides.Count == 0 && Program.Bench <= 0) try { Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)); File.WriteAllText(SettingsPath, JsonSerializer.Serialize(Settings.SET, new JsonSerializerOptions { IncludeFields = true })); } catch { }
        Sounds.End(); Gpu.Shutdown();
        base.OnUnload();
    }
    protected override void OnFramebufferResize(FramebufferResizeEventArgs e)
    {
        base.OnFramebufferResize(e); Renderer.VW = e.Width; Renderer.VH = e.Height; Gpu.Resize();
    }

    bool Captured => CursorState == CursorState.Grabbed;
    void UpdateCursor()
    {
        bool want = !(Loading.Busy || UI.startScreen || UI.settingsOpen || UI.invOpen || UI.fcOpen || UI.mapOpen || UI.PageOpen || UI.Pointer && Pilot.Seated);
        if (want && !Captured) { CursorState = CursorState.Grabbed; TakeMouse(); } else if (!want && Captured) CursorState = CursorState.Normal;
    }
    unsafe (double x, double y) MouseAt() { OpenTK.Windowing.GraphicsLibraryFramework.GLFW.GetCursorPos(WindowPtr, out double x, out double y); return (x, y); }
    void TakeMouse() { var (x, y) = MouseAt(); MouseLook.Take(x, y, Renderer.NowMs); }
    protected override void OnFocusedChanged(FocusedChangedEventArgs e) { base.OnFocusedChanged(e); if (e.IsFocused && Captured) TakeMouse(); } // (back from another program: the pointer is taken again)
    /// <summary>Saves the world and goes back to the start screen (Esc > Leave world).</summary>
    void LeaveWorld()
    {
        string name = WorldSave.CurrentName; var l = new List<Loading.Step>();
        if (WorldSave.Current != null) l.Add(new("SAVING " + (name ?? "").ToUpperInvariant(), 1, false, () => { WorldSave.WaitPending(); WorldSave.Save(); }));
        l.Add(new("CLOSING THE WORLD", .2, true, () =>
        {
            WorldSave.WaitPending(); World.Leave(); WorldSave.Current = WorldSave.Home = null; WorldSave.CurrentName = null;
            UI.settingsOpen = false; UI.CloseScreen(); UI.CloseFlightComputer(); UI.mapOpen = false; UI.CloseGuide(); UI.ToMenu(); UI.RefreshWorlds();
            GameMode.Begin(false); PlayerInventory.Init(); UI.Pick(2);
            System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.Interactive; Thread.CurrentThread.Priority = ThreadPriority.Normal;
        }));
        void Done(Exception e) { if (e != null) UI.Note("Saving failed: " + e.Message + ". You are still in the world", 8); else if (name != null) UI.Note($"Saved {name}", 3); UpdateCursor(); } // (keep playing rather than lose it)
        if (Program.Bench > 0) { Loading.Now(l); Done(null); return; } UI.settingsOpen = false; Loading.Start(name ?? "", World.Planet, l, false, Done); UpdateCursor();
    }
    /// <summary>Starts a saved world (w) or a new one (w == null, from the start screen fields; bench runs are never saved).</summary>
    void StartGame(WorldSave.Info w)
    {
        if (Loading.On) return; var l = new List<Loading.Step>(); string title; PlanetDef shown; Action after = null;
        if (w != null)
        {
            string folder; System.Text.Json.Nodes.JsonNode j; try { folder = WorldSave.Enter(w.Folder); j = WorldSave.ReadInfo(folder); } catch (Exception e) { WorldSave.Home = null; UI.MenuSay($"{w.Name} cannot be read: {e.Message}"); return; } // (on the body the player was last)
            WorldSave.Opened = DateTime.Now; title = w.Name; if (!WorldSave.Opens(WorldSave.ReadInfo(w.Folder))) { WorldSave.Home = null; UI.MenuSay($"{w.Name} was made by an older version of the game: it can't be opened any more", 10); return; } Sky.Ahead = 0; double radius = (double)j["radius"]; int seed = (int)j["seed"]; shown = WorldSave.PlanetOf(j) ?? PlanetDef.Earth(radius, seed);
            l.AddRange(World.Making(radius, seed, WorldSave.PlanetOf(j))); long lt0 = 0;
            l.Add(new("READING WHAT YOU BUILT", 2, false, () => { lt0 = System.Diagnostics.Stopwatch.GetTimestamp(); ReadyCode.Start(); WorldSave.LoadInto(folder); }));
            l.Add(new("AIR, WATER AND LIGHT ABOARD YOUR SHIPS", 1, false, () => { GasRooms.FillTanks(Vessels.All.Where(v => v.Count > 20000).SelectMany(v => new Action[] { () => VesselLight.Build(v), () => VesselWater.Find(v) }).ToArray()); loadMs = (System.Diagnostics.Stopwatch.GetTimestamp() - lt0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; }));
            l.Add(new("AIR, WATER AND LIGHT ABOARD YOUR SHIPS", .3, false, () => WorldSave.Rehearse(folder, w.Name)));
            after = () => { WorldSave.Current = folder; WorldSave.CurrentName = w.Name; UI.Note("Loaded " + w.Name, 3); };
        }
        else
        {
            var planet = Program.PlanetArg ?? UI.PickedPlanet(out string noPlanet); if (planet == null && !UI.OnEarth || planet is { NoGround: true }) return; // (what is wrong stands on the start screen)
            double rad = double.TryParse(UI.radiusStr, out var r) ? r : 1200; int seed = int.TryParse(UI.seedStr, out var s) ? s : 1337; if (seed == 0) seed = 1337;
            rad = Math.Max(200, Math.Min(10000000, rad)); shown = planet ?? PlanetDef.Earth(rad, seed);
            EnergyRules.Mult = Program.Energy >= 0 ? Program.Energy : UI.EnergyPicks[UI.energyPick].mult; Reentry.Mult = Program.Heat >= 0 ? Program.Heat : Program.Bench > 0 ? 0 : UI.HeatPicks[UI.heatPick].mult; Weather.Level = Program.WeatherArg >= 0 ? Program.WeatherArg : UI.weatherPick; GameMode.Begin(Program.SurvivalArg || Program.Bench <= 0); Sky.Ahead = 0; l.AddRange(World.Making(rad, seed, planet));
            string name = UI.nameStr.Trim(), folder = null;
            if (Program.Bench <= 0)
            {
                var existing = WorldSave.List().Select(i => i.Folder).ToHashSet();
                if (name.Length == 0) { int n = 1; while (existing.Contains(WorldSave.FolderFor("World " + n))) n++; name = "World " + n; }
                folder = WorldSave.FolderFor(name); string baseName = name;
                for (int n = 2; existing.Contains(folder); n++) { name = baseName + " " + n; folder = WorldSave.FolderFor(name); }
                l.Add(new("WRITING THE NEW WORLD DOWN", .2, false, () => { WorldSave.Current = WorldSave.Home = folder; WorldSave.HomeBody = World.Planet.Name; WorldSave.CurrentName = name; try { WorldSave.Save(); } catch (Exception ex) { UI.Note("Cannot save to " + folder + ": " + ex.Message, 10); WorldSave.Current = null; } }));
                after = () => { if (WorldSave.Current != null) UI.Note("New world: " + name, 3); UI.nameStr = ""; };
            }
            WorldSave.Opened = DateTime.Now; title = name.Length > 0 ? name : shown.Name;
        }
        // while playing, the garbage collector avoids blocking full collections (concurrent GC is on in the project; those pauses were the
        // occasional 50-100 ms freezes when flying fast)
        void Play() { UI.startScreen = false; System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency; Thread.CurrentThread.Priority = ThreadPriority.AboveNormal; } // the game / render thread goes first; all background work is below normal
        void Done(Exception e)
        {
            if (e == null) { after?.Invoke(); Play(); UpdateCursor(); return; }
            // nothing half read is played on, nor saved over what there is: back to the start screen, which says why
            try { World.Leave(); } catch { } WorldSave.Current = WorldSave.Home = null; WorldSave.CurrentName = null; UI.ToMenu(); UI.MenuSay(e is EndOfStreamException or InvalidDataException or System.Text.Json.JsonException ? $"{title} could not be opened: one of its files is damaged. Nothing in it was changed" : $"{title} could not be opened: {e.Message.TrimEnd('.')}. Nothing in it was changed", 20); UpdateCursor();
        }
        if (Program.Bench > 0) { Play(); try { Loading.Now(l); after?.Invoke(); UpdateCursor(); } catch (Exception ex) when (w != null) { UI.Note("Could not load the world (it will not be saved): " + ex.Message, 10); } return; }
        Loading.Start(title, shown, l, true, Done); UpdateCursor();
    }
    void ToggleSettings()
    {
        if (UI.invOpen) { UI.CloseScreen(); return; } // Esc closes an open window first
        if (UI.fcOpen) { UI.CloseFlightComputer(); return; }
        UI.settingsOpen = !UI.settingsOpen;
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e); if (Loading.On) return; if (UI.guideOpen) { UI.GuideChar((char)e.Unicode); return; } if (UI.structOpen) { UI.StructChar((char)e.Unicode); return; }
        if (UI.SignEditing) { UI.SignChar((char)e.Unicode); return; }
        if (UI.NumEditing) { UI.NumChar((char)e.Unicode); return; }
        if (UI.FcEditing) { UI.FcChar((char)e.Unicode); return; }
        if (UI.mapOpen) { if (UI.MapEditing) UI.MapChar((char)e.Unicode); return; }
        if (UI.recipeSearchFocus && UI.invOpen) { char ch = (char)e.Unicode; if (UI.recipeSearch.Length < 24 && (char.IsLetterOrDigit(ch) || ch == ' ' || ch == '_' || ch == '-')) UI.recipeSearch += ch; return; }
        if (UI.searchFocus && UI.invOpen) { char ch = (char)e.Unicode; if (UI.search.Length < 24 && (char.IsLetterOrDigit(ch) || ch == ' ' || ch == '_')) UI.search += ch; return; }
        if (UI.startScreen) UI.MenuChar((char)e.Unicode);
    }
    protected override void OnKeyDown(KeyboardKeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Program.Bench > 0 && Program.PlayLaunch == null && !PlayScript.Pressing) return; // benches ignore keys (--playlaunch and CP_PLAY press their own)
        if (Loading.On) { if (e.Key == Keys.F11) UI.OnFullscreen?.Invoke(); return; }
        if (UI.guideOpen) { if (UI.GuideKey(e.Key, Keybinds.Map(e.Key, false))) return; UI.OnFullscreen?.Invoke(); return; } // (the tech tree and the guide, over whatever was open)
        if (UI.structOpen) { if (UI.StructKey(e.Key, Keybinds.Map(e.Key, false))) return; UI.OnFullscreen?.Invoke(); return; } // (saved structures: a scanner's, a builder's page)
        if (UI.SignEditing)
        {   // writing on a sign: Enter a new line, Backspace, Esc done
            if (e.Key == Keys.Backspace) UI.SignBackspace(); else if (e.Key == Keys.Enter || e.Key == Keys.KeyPadEnter) UI.SignNewLine(); else if (e.Key == Keys.Escape) UI.CloseScreen();
            return;
        }
        if (UI.NumEditing)
        {   // a number box in a block's window has the keyboard: digits are text, Enter sets, Esc cancels
            if (e.Key == Keys.Backspace) UI.NumBackspace();
            else if (e.Key == Keys.Enter || e.Key == Keys.KeyPadEnter) UI.NumCommit();
            else if (e.Key == Keys.Escape) UI.NumCancel();
            return;
        }
        if (UI.FcEditing)
        {   // a room's name typed on the flight computer
            if (e.Key == Keys.Backspace) UI.FcBackspace(); else if (e.Key is Keys.Enter or Keys.KeyPadEnter) UI.FcCommit(true); else if (e.Key == Keys.Escape) UI.FcCommit(false);
            return;
        }
        if (UI.recipeSearchFocus && UI.invOpen)
        {   // a recipe grid's search box has the keyboard: E, numbers etc. are text, Esc / Enter leave the box
            if (e.Key == Keys.Backspace && UI.recipeSearch.Length > 0) UI.recipeSearch = UI.recipeSearch[..^1];
            else if (e.Key == Keys.Escape || e.Key == Keys.Enter || e.Key == Keys.KeyPadEnter) UI.recipeSearchFocus = false;
            return;
        }
        if (UI.searchFocus && UI.invOpen)
        {   // the palette search box has the keyboard: E, numbers etc. are text, Esc / Enter leave the box
            if (e.Key == Keys.Backspace && UI.search.Length > 0) UI.search = UI.search[..^1];
            else if (e.Key == Keys.Escape || e.Key == Keys.Enter || e.Key == Keys.KeyPadEnter) UI.searchFocus = false;
            return;
        }
        if (UI.OptKey(e.Key)) return; // (a key asked for, or the options in front of the game)
        var key = Keybinds.Map(e.Key, Pilot.Seated && !UI.startScreen); // (what it is set to: from here on every action has its usual key)
        if (UI.MapKey(e.Key is Keys.Escape or Keys.Enter or Keys.Backspace || UI.MapEditing ? e.Key : key)) return;
        if (UI.startScreen) { if (key == Keys.F11 && !UI.MenuTyping) UI.OnFullscreen?.Invoke(); else UI.MenuKey(e.Key); return; }
        if (key == Keys.F11) { UI.OnFullscreen?.Invoke(); return; }
        if (key == Keys.F10 && !e.IsRepeat) { Settings.SET.vsync = Settings.SET.vsync > .5 ? 0 : 1; UI.Note(Settings.SET.vsync > .5 ? "VSync ON" : "VSync OFF (uncapped FPS)", 2); return; }
        if (e.IsRepeat) return;
        if (Pilot.Seated && key is Keys.LeftAlt or Keys.RightAlt && Pilot.Seated) { UI.Pointer = !UI.Pointer; return; } // the mouse pointer, for the buttons beside the ball
        if (Pilot.Seated && key == Keys.M) { UI.ToggleMap(); return; }
        if (Pilot.Seated && key == Keys.Tab && !UI.settingsOpen && !UI.invOpen) { UI.ToggleFlightComputer(); return; } // the flight computer (Esc: the menu)
        if (Pilot.Seated && Pilot.Key(key)) return; // flying a vessel: Space stages, Z / X throttle, T SAS, C camera, F leave
        double t = Renderer.NowMs;
        switch (key)
        {
            case Keys.F: if (PlayerPhysics.P.on) PlayerPhysics.ToggleFly(); else Camera.C.lvl = !Camera.C.lvl; break;
            case Keys.V: GameMode.Camera(); break;
            case Keys.Space: if (PlayerPhysics.P.on && t - lastSpace < 300) PlayerPhysics.ToggleFly(); lastSpace = t; break;
            case Keys.W: if (t - lastW < 300) PlayerPhysics.sprint = true; lastW = t; wDown = true; break;
            case Keys.F3: Hud.Tech = !Hud.Tech; hudFrame = 9; break; // the technical numbers
            case Keys.M: UI.ToggleMap(); break; // the universe
            case Keys.O: LaunchAutopilot.ToggleWatch(); break; // watch the launch autopilot's rocket
            case Keys.B: Riding.SetFloor(); break; // floating aboard: the face you look at becomes the floor
            case Keys.G: VesselEditing.ToggleGrid(); break;
            case Keys.R: BlockOrient.ToggleMode(); break;
            case Keys.Period: TimeWarp.Faster(); break;
            case Keys.Comma: TimeWarp.Slower(); break;
            case Keys.Slash: TimeWarp.Stop(); break;
            case Keys.E: UI.settingsOpen = false; if (UI.invOpen || GameMode.Hands(true)) UI.ToggleInventory(); break;
            case Keys.H: if (!UI.settingsOpen) UI.ToggleGuide(); break; // the tech tree and the guide; in a window the page of what the mouse is on
            case Keys.Q: if (!UI.invOpen && !UI.settingsOpen && GameMode.Hands()) Entities.DropHeld(e.Control); break; // throw one held item (ctrl: the whole stack)
            case Keys.Tab: case Keys.Escape: ToggleSettings(); break;
        }
        if (e.Key >= Keys.D1 && e.Key <= Keys.D9) UI.Pick((int)e.Key - (int)Keys.D0);
    }
    protected override void OnKeyUp(KeyboardKeyEventArgs e)
    {
        base.OnKeyUp(e); if (Keybinds.Map(e.Key, Pilot.Seated) == Keys.W) { PlayerPhysics.sprint = false; wDown = false; }
    }
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (Program.Bench > 0) return;
        if (UI.startScreen && !UI.mapOpen) { UI.scroll += e.OffsetY; return; }
        double deltaY = -e.OffsetY * 100;
        if (UI.settingsOpen || UI.invOpen || UI.fcOpen || UI.mapOpen || UI.PageOpen) UI.scroll += e.OffsetY; // the menu / item palette scroll; the hotbar stays put
        else if (PlayerPhysics.P.on) { int n = PlayerInventory.Hotbar.Length; UI.Pick((PlayerInventory.Selected + (deltaY > 0 ? 1 : n - 1)) % n + 1); }
        else Camera.spd = Math.Max(.05, Math.Min(500, Camera.spd * Math.Pow(1.2, -Math.Sign(deltaY))));
    }
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButton.Left) UI.clicked = true; // the start screen needs clicks too (PLAY / DELETE / CREATE)
        if (e.Button == MouseButton.Right) UI.rclicked = true;
        if (UI.startScreen) return;
        if (Captured && e.Button == MouseButton.Middle && GameMode.Hands()) BlockEditing.PickBlock(); if (Captured && e.Button is MouseButton.Left or MouseButton.Right) GameMode.Hands(Captured);
    }
    protected override void OnMouseMove(MouseMoveEventArgs e)
    {
        base.OnMouseMove(e); var (dx, dy) = MouseLook.To(e.X, e.Y, Renderer.NowMs);
        if ((Captured || UI.Pointer && Pilot.Seated && !UI.settingsOpen && !UI.fcOpen && !UI.mapOpen && !UI.invOpen && MouseState.IsButtonDown(MouseButton.Right)) && !UI.startScreen && Program.Bench == 0) Camera.Drag(dx, dy, 1); // (with the pointer out in a seat: the right button held turns the view)
    }

    double flyHorT; readonly List<double> flyHor = new(); static readonly double BenchSpin = double.TryParse(Environment.GetEnvironmentVariable("CP_SPIN"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double bsp) ? bsp : 0; long lodFarSeen; int lodFarFrames;
    double benchT0 = -1, benchLast; int benchFrames; double benchWorst; bool shotDone, turned; double turnWorst; double loadDoneT = -1;
    // --benchedits (with --bench): 3..8 s no edits, then a block placed / broken every 0.15 s (like holding a mouse button) near the camera;
    // frame times of both phases are reported (--editsync: edited chunks meshed on the main thread, the old way, to compare)
    readonly List<double> calmFrames = new(), editFrames = new(); double nextEdit; int editNo; BlockPos hole; bool holeOk;
    void BenchEdit(double now, double ft)
    {
        double el = (now - benchT0) / 1000;
        if (el < 3) return;
        if (el < 8) { calmFrames.Add(ft); return; }
        editFrames.Add(ft);
        if (el < nextEdit) return; nextEdit = el + .15;
        V3 c = new(Camera.C.x, Camera.C.y, Camera.C.z), up = M.Nrm(c), f = Camera.C.f;
        V3 fl = M.Nrm(f - up * M.Dot(f, up)); if (fl.Len < .1) fl = M.Nrm(M.Cross(up, new V3(.3, .8, .5)));
        V3 side = M.Nrm(M.Cross(fl, up));
        int k = editNo / 2; double a = (k * 7) % 25 - 12, d = 4 + (k * 3) % 9; // spread along a line across chunk borders
        if (editNo % 2 == 1)
        {   // fill the hole dug by the last edit
            if (holeOk && hole.Loaded && hole.Id == 0) BlockActions.Place(hole, Blocks.Stone, f, out _);
            editNo++; return;
        }
        V3 p = c + fl * d + side * a;
        for (int i = 0; i < 80 && BlockAccess.GetAt(p.X, p.Y, p.Z) == 0; i++) p -= up; // down to the ground: dig into it (dense chunks)
        holeOk = BlockPos.TryAt(p.X, p.Y, p.Z, out hole) && hole.Loaded && hole.Id != 0 && !BlockActions.Replaceable(hole.Id) && !BlockStates.entities.ContainsKey(hole.Key);
        if (holeOk) BlockActions.Break(hole);
        editNo++;
    }
    // --benchleave (with --bench): leave the world at 4 s, start a new one at 5 s, leave it at 9 s, load the --world (or a new one) at 10 s
    int leaveStep;
    void BenchLeaveStep(double now)
    {
        double el = (now - benchT0) / 1000; double[] at = { 4, 5, 9, 10 };
        if (leaveStep >= at.Length || el < at[leaveStep]) return;
        switch (leaveStep++)
        {
            case 0: case 2: LeaveWorld(); Console.WriteLine($"LEAVE at {el:0.0}s: chunks {World.chunks.Count}, machines {BlockStates.entities.Count}, LOD {LodTerrain.lodMap.Count}, edits {World.edits.Count}, started {World.Started}"); break;
            case 1: UI.radiusStr = "1500"; UI.seedStr = "4242"; StartGame(null); PlayerPhysics.P.on = false; Console.WriteLine($"NEW WORLD radius {World.R}"); break;
            case 3: var w = Program.WorldArg == null ? null : WorldSave.List().FirstOrDefault(i => i.Name == Program.WorldArg); StartGame(w); PlayerPhysics.P.on = false; WorldSave.Current = null; Console.WriteLine($"BACK INTO {(w?.Name ?? "a new world")}: radius {World.R}, machines {BlockStates.entities.Count}"); break;
        }
    }
    static string Stats(List<double> fr)
    {
        if (fr.Count == 0) return "no frames"; var s = fr.OrderBy(x => x).ToList();
        return $"{fr.Count} frames, avg {fr.Average():0.0} ms, p99 {s[(int)(s.Count * .99)]:0.0} ms, worst {s[^1]:0.0} ms, over 20 ms {fr.Count(x => x > 20)}, over 33 ms {fr.Count(x => x > 33)}";
    }
    readonly double[] phaseSum = new double[11];
    /// <summary>Bench: frames longer than this are listed (SLOW lines; CP_SLOWMS, 25 ms).</summary>
    static readonly double SlowMs = double.TryParse(Environment.GetEnvironmentVariable("CP_SLOWMS"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double sm) ? sm : 25;
    /// <summary>Bench: all that the game runs and a bench leaves out runs too (plants, animals coming, the world saved each minute: into the folder it was read from!). CP_LIVE=1, with a copy of a world.</summary>
    static readonly bool Live = Environment.GetEnvironmentVariable("CP_LIVE") == "1";
    long profT, frameEndT; readonly double[] prevPhase = new double[11]; (int n0, int n1, int n2, double ms) gcAt, gcIn; /* (memory cleanups by the last frame's start, and in the whole frame before it) */ readonly List<string> slow = new(); readonly List<double> steadyMs = new(); int slow25, slow50;
    bool entSpawned, itemsSpawned;
    /// <summary>--benchitems N: N item stacks dropped 1 block above the ground 3..70 blocks around the camera (most in front), cycling through
    /// every item (neighbours differ, so few merge), 1..64 each; they fall and settle during the warm-up.</summary>
    static void SpawnBenchItems(int n)
    {
        var items = GameAssets.ItemReg.All.Where(d => d != null && d.Id > 0).ToList(); if (items.Count == 0 || n <= 0) return;
        var rng = new Random(11); V3 c = new(C.x, C.y, C.z), up = M.Nrm(c), fw = M.Nrm(C.f - up * M.Dot(C.f, up)), rt = M.Nrm(M.Cross(fw, up)); int made = 0, tries = 0;
        while (made < n && tries++ < n * 20)
        {
            double a = (rng.NextDouble() - .5) * (tries % 4 == 0 ? 2 * Math.PI : 1.6), dist = 3 + rng.NextDouble() * 67;
            V3 dir = M.Nrm(c + (fw * Math.Cos(a) + rt * Math.Sin(a)) * dist);
            if (!NaturalSpawn.Surface(dir, c.Len, out var cell, out string on) || on != "ground") continue;
            var it = items[made % items.Count]; V3 g = EntityPhysics.Up(cell.Center);
            Entities.DropItem(new ItemStack(it.Id, 1 + rng.Next(Math.Max(1, it.StackSize))), cell.Center + g * .6, new V3(), 2); made++;
        }
        Console.WriteLine($"BENCHITEMS dropped {made} of {n} item stacks ({items.Count} kinds)");
    }
    /// <summary>--benchentities N: N land animals (a mix of the kinds that live on ground) on the ground 6..70 blocks around the camera, most of
    /// them in front of it; placed, not wild, so nothing thins them out. Spawned 1.5 s into the warm-up.</summary>
    static void SpawnBenchAnimals(int n)
    {
        var defs = GameAssets.EntityReg.All.Where(d => d.Behavior == "animal" && d.Spawn is { On: "ground" }).ToList(); if (defs.Count == 0 || n <= 0) return;
        var rng = new Random(7); V3 c = new(C.x, C.y, C.z), up = M.Nrm(c), fw = M.Nrm(C.f - up * M.Dot(C.f, up)), rt = M.Nrm(M.Cross(fw, up)); int made = 0, tries = 0;
        while (made < n && tries++ < n * 20)
        {
            double a = (rng.NextDouble() - .5) * (tries % 4 == 0 ? 2 * Math.PI : 1.6), dist = 6 + rng.NextDouble() * 64;
            V3 dir = M.Nrm(c + (fw * Math.Cos(a) + rt * Math.Sin(a)) * dist);
            if (!NaturalSpawn.Surface(dir, c.Len, out var cell, out string on) || on != "ground") continue;
            var def = defs[made % defs.Count]; V3 g = EntityPhysics.Up(cell.Center), p = cell.Center - g * .49;
            Entities.Spawn(def, p); made++;
        }
        Console.WriteLine($"BENCHENTITIES spawned {made} of {n} animals ({defs.Count} kinds)");
    }
    /// <summary>--playlaunch: the launch demo played as a player would, every action a key press through OnKeyDown (M watches, . , / time
    /// warp): a look from the control building, M, the countdown at 10x, liftoff at 1x, the climb at 5x, the coast at 10x, the orbit at
    /// 50x, the approach at 10x and the docking at 5x, M back to the building. A picture with the HUD at each step; true when done.</summary>
    int playShot, playPh = -1; double playNext = 3, playPhAt;
    /// <summary>Benches: CP_HELM=throttle,turn holds the seat's throttle and its turn (A = +1) as if the keys were held.</summary>
    static readonly (double thr, double turn)? HelmHold = Environment.GetEnvironmentVariable("CP_HELM") is { } hv && hv.Split(',') is { Length: 2 } hp ? (double.Parse(hp[0], System.Globalization.CultureInfo.InvariantCulture), double.Parse(hp[1], System.Globalization.CultureInfo.InvariantCulture)) : null;
    /// <summary>--fccheck prefix (a bench with --world, --benchplayer and a pilot in a pod): the flight computer opened, a picture of each page (and
    /// of each scrolled down), prefix_N.png.</summary>
    int fcShot, fcStep; double fcNext = 6;
    bool FcCheckStep(double el)
    {
        fcFrames++; if (Gpu.ShotPath != null || el < fcNext) return false;
        if (!Pilot.Seated) { if (el < 40) { fcNext = el + 1; return false; } Console.WriteLine("FCCHECK nobody in a pod"); return true; } // (a big station's world seats its pilot later)
        if (!UI.fcOpen && fcStep < 30) { UI.ToggleFlightComputer(); fcNext = el + 1.5; return false; }
        if (Environment.GetEnvironmentVariable("FC_SCRIPT") is { Length: > 0 } script)
        {   // FC_SCRIPT="press:ORBIT;type:peri=200;map:40,-50;scroll:-5;zoom:2;warp:10;wait:3;pic:what": done one by one
            var ws = script.Split(';'); if (fcStep >= ws.Length) return true; var w = ws[fcStep++].Split(':', 2); string a = w.Length > 1 ? w[1] : ""; fcNext = el + .6; double F(string q) => double.Parse(q, System.Globalization.CultureInfo.InvariantCulture);
            switch (w[0])
            {
                case "press": UI.FcPress = a; break; case "map": { var ll = a.Split(',');  break; } case "scroll": UI.scroll = F(a); break; case "wait": fcNext = el + F(a); break;
                case "type": { var kv = a.Split('='); if (UI.FcEditing) { foreach (char c in kv[1]) UI.FcChar(c); UI.FcCommit(true); } else { UI.FcPress = kv[0]; fcStep--; } break; } case "key": OnKeyDown(new KeyboardKeyEventArgs(Enum.Parse<Keys>(a), 0, 0, false)); break;
                case "pic": Gpu.ShotPath = $"{Program.FcCheck}_{fcShot}.png"; Console.WriteLine($"FCCHECK {fcShot}: {a} | note {UI.toast}; orbit: {OrbitAutopilot.State}; landing: {LandingAutopilot.State}; launch: {LaunchAutopilot.State}; {1000 / Math.Max(.01, el - fcPicAt) * fcFrames / 1000:0} FPS"); fcShot++; fcFrames = 0; fcPicAt = el; break;
            }
            return false;
        }
        int page = fcShot / 2;
        if (page >= UI.FcPages.Length)
        {   // then its buttons, clicked with the mouse: a page, a stage's engines (asked twice), a room's name typed, the view of ship and station
            if (Gpu.ShotPath != null) return false; int k = fcStep++; fcNext = el + .7; var pv = Pilot.V;
            void Press(string b) { UI.FcPress = b; }
            void Pic(string what) { Gpu.ShotPath = $"{Program.FcCheck}_{fcShot}.png"; Console.WriteLine($"FCCHECK {fcShot}: {what} | engines lit {pv.Engines.Count}, throttle {pv.Throttle:0.00}, note {UI.toast}"); fcShot++; }
            switch (k)
            {
                case 0: Press("STAGES"); return false; case 1: Press("LIGHT ENGINES"); return false; case 2: Pic("LIGHT ENGINES clicked once"); return false; case 3: Press("SURE? CLICK AGAIN"); return false; case 4: Pic("clicked again"); return false;
                case 5: Press("ROOMS"); return false; case 6: Press("RENAME"); return false; case 7: foreach (char c in "Crew deck") UI.FcChar(c); return false; case 8: Pic("a room being named"); return false; case 9: UI.FcCommit(true); return false; case 10: Pic("named"); return false;
                case 11: Press("OVERVIEW"); return false; case 12: Press("SHOWING: THE SHIP"); return false; case 13: Pic("overview again (docked: ship and station)"); return false; case 14: Press("ENGINES"); return false; case 15: Press("READY-MADE GROUPS"); return false; case 16: Press("SWITCH ON (1)"); return false; case 17: Pic("ready-made groups, the first on"); return false;
                case 18: case 19: case 20: UI.FcPressEngine = (k - 18) * 5; return false; case 21: Pic("three engines picked on the map"); return false; case 22: Press("MAKE A GROUP"); return false; case 23: foreach (char c in "Test trio") UI.FcChar(c); UI.FcCommit(true); return false;
                case 24: UI.scroll = -11; return false; case 25: Pic("a group made of them, scrolled"); return false; case 26: UI.scroll = -60; return false; case 27: Pic("the end of the page"); return false;
                case 28: { bool used = UI.GroupKey(pv, 2); Console.WriteLine($"FCCHECK key 2: {used}, {UI.toast}; groups {string.Join(", ", pv.Groups.Select(g => $"{g.Name} {g.Cells.Count}"))}"); return false; }
                case 29: Press("CLOSE (TAB)"); return false; case 30: Console.WriteLine($"FCCHECK closed: {!UI.fcOpen}"); return true;
            }
        }
        if (fcShot % 2 == 0 && !fcReady) { UI.FcGo(page); fcReady = true; fcNext = el + .8; return false; }
        if (fcShot % 2 == 1 && !fcReady) { UI.scroll = -40; fcReady = true; fcNext = el + .5; return false; }
        Gpu.ShotPath = $"{Program.FcCheck}_{fcShot}.png"; Console.WriteLine($"FCCHECK {fcShot}: {UI.FcPages[page]}{(fcShot % 2 == 1 ? ", scrolled down" : "")}"); fcShot++; fcReady = false; fcNext = el + .4; return false;
    }
    bool fcReady; int fcFrames; double fcPicAt;
    bool PlayLaunchStep(double el)
    {
        void Press(Keys k, int n = 1) { for (int i = 0; i < n; i++) OnKeyDown(new KeyboardKeyEventArgs(k, 0, 0, false)); }
        void WarpTo(int level) { Press(Keys.Slash); Press(Keys.Period, level); }
        void Shot(string what)
        {
            Gpu.ShotPath = $"{Program.PlayLaunch}_{playShot}.png";
            string hud = Hud.HudText() + Hud.Autopilots() + Breathing.Hud(); int i = hud.IndexOf("LAUNCH AUTOPILOT", StringComparison.Ordinal);
            Console.WriteLine($"PLAY {el:0.0}s shot {playShot}: {what} | {TimeWarp.Text ?? "no warp"} | watching {LaunchAutopilot.Watching} | {(i >= 0 ? hud[i..].Split('\n')[0] : "no autopilot line")}{(hud.Contains("NO AIR") ? " | HUD: NO AIR" : "")}");
            playShot++;
        }
        int ph = LaunchAutopilot.Phase;
        if (ph != playPh) { playPh = ph; playPhAt = el; Console.WriteLine($"PLAY {el:0.0}s phase {ph}"); }
        if (Gpu.ShotPath != null || el < playNext) return false;
        bool seated = Pilot.Seated; // (the hull rocket's world: the player rides in its pod, G starts the mission, the chase camera watches)
        if (playShot == 0) { Shot(seated ? "seated in the rocket's pod on the pad" : "the pad from the control building"); playNext = el + 1; return false; }
        if (seated && LaunchAutopilot.V == null && ph < LaunchAutopilot.Done) { Press(Keys.G); WarpTo(3); Shot("pressed G (launch autopilot) and . three times (10x)"); playNext = el + 4; return false; }
        if (!seated && !LaunchAutopilot.Watching && ph < LaunchAutopilot.Done) { Press(Keys.O); WarpTo(3); Shot("pressed O (watch) and . three times (10x)"); playNext = el + 4; return false; }
        switch (ph)
        {
            case LaunchAutopilot.Pad: Shot("the countdown"); playNext = el + 4; return false;
            case LaunchAutopilot.Ascent:
                if (el - playPhAt < 1.5) { WarpTo(0); playNext = el + 1; Console.WriteLine("PLAY / (warp off) for liftoff"); return false; }
                if (el - playPhAt < 12) { Shot("liftoff at 1x"); playNext = el + 3; return false; }
                if (TimeWarp.Level != 2) WarpTo(2);
                Shot("the climb at 5x"); playNext = el + 4; return false;
            case LaunchAutopilot.ToApo: case LaunchAutopilot.Circularise: if (TimeWarp.Level != 3) WarpTo(3); Shot("coasting up / circularising at 10x"); playNext = el + 5; return false;
            case LaunchAutopilot.Phasing: case LaunchAutopilot.Transfer: if (TimeWarp.Level != 4) WarpTo(4); Shot("in orbit at 50x"); playNext = el + 5; return false;
            case LaunchAutopilot.Rendezvous: case LaunchAutopilot.Stop: if (TimeWarp.Level != 3) WarpTo(3); Shot("the approach at 10x"); playNext = el + 4; return false;
            case LaunchAutopilot.Docking: if (TimeWarp.Level != 2) WarpTo(2); Shot("docking at 5x"); playNext = el + 5; return false;
            default:
                if (TimeWarp.Level != 0) { WarpTo(0); Shot(ph == LaunchAutopilot.Done ? "docked" : "FAILED"); playNext = el + 2; return false; }
                if (Program.DockView && ph == LaunchAutopilot.Done) return DockViewStep(el, Press, Shot);
                if (LaunchAutopilot.Watching) { Press(Keys.O); playNext = el + 2; return false; }
                if (seated) { Shot("docked, still in the pod"); Console.WriteLine("PLAY log: " + string.Join(" / ", LaunchAutopilot.Log.Where(l => l.Contains("parking") || l.Contains("Docked") || l.Contains("out of") || l.Contains("gave up")))); playNext = el + 1e9; return true; }
                Shot("pressed M: back in the control building"); Console.WriteLine("PLAY log: " + string.Join(" / ", LaunchAutopilot.Log.Where(l => l.Contains("staging") || l.Contains("parking") || l.Contains("Docked") || l.Contains("out of") || l.Contains("gave up"))));
                playNext = el + 1e9; return true;
        }
    }
    /// <summary>--dockview, after --playlaunch docked: seated in the docked rocket's pod (chase camera, then C: inside), out of the seat
    /// floating aboard, B pressed looking at two faces (each becomes the floor), then aboard the lab looking at its cables beside
    /// the docking port. Returns true when done.</summary>
    int dvStep; Vessel dvV; (int x, int y, int z) dvPod, dvPort;
    bool DockViewStep(double el, Action<Keys, int> press, Action<string> shot)
    {
        var Pp = PlayerPhysics.P; var cam = Camera.C;
        string Frame() => $"view up . pod up {(dvV == null ? 0 : M.Dot(cam.u, dvV.DirToWorld(BlockOrient.Turn(BlockOrient.Of(dvV.StateAt(dvPod.x, dvPod.y, dvPod.z)), new V3(0, 1, 0))))):0.00}; " +
                         $"tilt {Math.Asin(Math.Clamp(Math.Abs(M.Dot(M.Nrm(M.Cross(cam.f, cam.u)), Pp.gv)), 0, 1)) * 180 / Math.PI:0.0} deg; body up axis {"xyz"[Riding.UpAxis]}{(Riding.UpSign > 0 ? "+" : "-")}, floating {Riding.Floating}, weightless view {Camera.Weightless()}, aboard {Pp.ride?.Name ?? "-"}, seated {Pilot.Seated}";
        switch (dvStep)
        {
            case 0:
                if (LaunchAutopilot.Watching) press(Keys.O, 1);
                dvV = LaunchAutopilot.Target; int podId = GameAssets.BlockReg.Id("command_pod"), portId = GameAssets.BlockReg.Id("docking_hatch_1");
                foreach (var (x, y, z, id, st) in dvV.Cells()) { if (id == podId && BlockOrient.Of(st) != 0) dvPod = (x, y, z); if (id == portId && VesselDocking.Docked(dvV, x, y, z, VesselPhysics.NorthDir(DEFS[id], st)) && y == 0) dvPort = (x, y, z); }
                Console.WriteLine($"PLAY dockview: the rocket's pod at {dvPod} way up {BlockOrient.Names[BlockOrient.Of(dvV.StateAt(dvPod.x, dvPod.y, dvPod.z))]}, the lab's docked port at {dvPort}");
                Pilot.Sit(dvV, dvPod.x, dvPod.y, dvPod.z); playNext = el + 2; dvStep = 1; return false;
            case 1: shot("seated in the docked rocket's pod, chase camera | " + Frame()); press(Keys.C, 1); playNext = el + 2; dvStep = 2; return false;
            case 2: shot("C: the view from the pod | " + Frame()); press(Keys.C, 1); press(Keys.F, 1); playNext = el + 2; dvStep = 3; return false;
            case 3: shot("F: out of the seat, floating aboard | " + Frame()); playNext = el + .1; dvStep = 4; return false;
            case 4: // look along the station's +x (its east face) and press B: that face becomes the floor
                { V3 f = dvV.DirToWorld(new V3(1, 0, 0)); cam.f = f; V3 u = dvV.Ey - f * M.Dot(dvV.Ey, f); cam.u = M.Nrm(u); }
                press(Keys.B, 1); playNext = el + 1; dvStep = 14; return false;
            case 14: shot($"looked at the east face, pressed B ({UI.toast}) | " + Frame()); playNext = el + .5; dvStep = 15; return false;
            case 15: // then look the station's -y way (its bottom face) and press B
                { V3 f = -dvV.Ey; cam.f = f; V3 u = dvV.Ez - f * M.Dot(dvV.Ez, f); cam.u = M.Nrm(u); }
                press(Keys.B, 1); playNext = el + 1; dvStep = 25; return false;
            case 25: shot($"looked at the bottom face, pressed B ({UI.toast}) | " + Frame()); playNext = el + .5; dvStep = 40; return false;
            case 40: case 41: case 42: case 43: case 44: case 45: case 46: case 47: case 48: case 49: case 50: case 51: case 52: case 53: case 54: case 55: case 56: case 57: case 58: case 59:
                Camera.Turn(dvStep % 2 == 0 ? .25 : -.1, dvStep % 4 < 2 ? .15 : -.12); playNext = el + .05; dvStep++; return false; // looking around with the mouse
            case 60: shot("after looking around with the mouse (20 moves) | " + Frame()); playNext = el + .5; dvStep = 26; return false;
            case 26:
            {   // aboard the lab, three cells in from its docked port, looking at the port and the ceiling's cables
                V3 inside = new(dvPort.x + .5, -2, dvPort.z + 4.5); Pp.p = dvV.ToWorld(inside); Riding.Board(dvV, Vessels.PointVel(dvV, Pp.p)); Pp.lp = inside;
                V3 eye = dvV.ToWorld(inside + new V3(0, PlayerPhysics.EYE, 0)), look = dvV.ToWorld(new V3(dvPort.x + .5, 1.5, dvPort.z + .5));
                cam.x = eye.X; cam.y = eye.Y; cam.z = eye.Z; cam.f = M.Nrm(look - eye); V3 up = dvV.Ey; cam.u = M.Nrm(up - cam.f * M.Dot(up, cam.f));
                playNext = el + 2; dvStep = 27; return false;
            }
            case 27:
            {
                var cab = GameAssets.BlockReg.Id("gold_cable"); int seen = 0, joined = 0;
                foreach (var (x, y, z, id, st) in dvV.Cells()) if (id == cab && Math.Abs(z - dvPort.z) < 6) { seen++; var d = DEFS[id]; foreach (var n in new[] { "north", "east", "south", "west", "up", "down" }) if (d.State.Find(n) is { } f && f.Index((uint)st) == 1) { joined++; break; } }
                shot($"aboard the lab, the docked port and the ceiling cables ({joined} of {seen} gold cables near it joined to a neighbour) | " + Frame());
                playNext = el + 1e9; return true;
            }
        }
        return false;
    }
    bool rocketShown; int flyShots; double flyLog; bool dockOn, dockDone; readonly Dictionary<Vessel, V3> shakePrev = new(); double shakeMax;
    /// <summary>--dockdemo: at 3 s the docking autopilot takes the seated vessel; status every 2 s, a picture every 8 s and 2 s after docking.</summary>
    void DockDemoStep(double el)
    {
        if (!dockOn && el > 3 && Pilot.Seated)
        {   // the chase camera from the side and a little above, so both ships show (along the docking axis one hides the other)
            V3 up = M.Nrm(Pilot.V.BoundsCentre), side = M.Nrm(M.Cross(Camera.C.f, up));
            Camera.C.f = M.Nrm(Camera.C.f * .55 + side * .75 - up * .35); Camera.C.u = M.Nrm(up - Camera.C.f * M.Dot(up, Camera.C.f));
        }
        if (!dockOn && el > 3 && Pilot.Seated) { dockOn = true; Console.WriteLine("DOCK start: " + VesselDocking.StartAssist(Pilot.V) + $" ({Vessels.All.Count} vessels)"); flyLog = el; }
        if (!dockOn) return;
        // shake: how far each vessel jumps on screen (relative to the camera) from one drawn frame to the next
        var cam = new V3(Camera.C.x, Camera.C.y, Camera.C.z);
        foreach (var v in Vessels.All) { V3 d = v.BoundsCentre - cam; if (el > 4 && shakePrev.TryGetValue(v, out var pd)) shakeMax = Math.Max(shakeMax, (d - pd).Len); shakePrev[v] = d; }
        if (el >= flyLog) { flyLog = el + 2; Console.WriteLine($"DOCK {el:0.0}s {(VesselDocking.Assist != null ? VesselDocking.AssistState : VesselDocking.LastMessage)} | vessels {Vessels.All.Count} | most a vessel moved on screen in one frame: {shakeMax * 1000:0.0} mm"); shakeMax = 0; }
        if (!dockDone && VesselDocking.Assist == null && Vessels.All.Count == 1) { dockDone = true; flyShots = Math.Max(flyShots, (int)((el - 3.5) / 8) + 1); Console.WriteLine($"DOCK {el:0.0}s docked: {VesselDocking.LastMessage}"); }
        if (el > 3.5 + flyShots * 8 && Gpu.ShotPath == null) { Gpu.ShotPath = $"{Program.DockDemo}_{flyShots}.png"; flyShots++; }
    }
    Vessel evaShip; V3 evaOff0;
    /// <summary>--evademo: at 3 s the player leaves the seat in orbit and looks back at the ship; distance and relative speed every 2 s, how
    /// far the ship jumps on screen per frame, a picture every 4 s.</summary>
    void EvaDemoStep(double el)
    {
        if (evaShip == null && el > 1.5 && !Pilot.Seated)
        {   // not seated in the saved world: into the shuttle's (else any vessel's) pod first
            foreach (var v in Vessels.All.OrderBy(q => q.Name == "Shuttle" ? 0 : 1))
                foreach (var (x, y, z, id, _) in v.Cells()) if (DEFS[id]?.Vessel?.Command == true && !Pilot.Seated) { Pilot.Sit(v, x, y, z); Console.WriteLine($"EVA {el:0.0}s seated in {v.Name}"); }
        }
        if (evaShip == null && el > 3 && Pilot.Seated)
        {
            evaShip = Pilot.V; Pilot.Leave(); var P = PlayerPhysics.P; evaOff0 = P.p - evaShip.ToWorld(evaShip.CoM);
            V3 up = M.Nrm(P.p), to = M.Nrm(evaShip.BoundsCentre - (P.p + up * PlayerPhysics.EYE));
            Camera.C.f = to; Camera.C.u = M.Nrm(up - to * M.Dot(up, to));
            Console.WriteLine($"EVA {el:0.0}s out of {evaShip.Name}: free flight {P.space}, aboard {P.ride != null}, speed {Riding.WorldVel().Len:0.00} m/s, ship {evaShip.Vel.Len:0.00} m/s, relative {(Riding.WorldVel() - Vessels.PointVel(evaShip, P.p)).Len:0.0000} m/s");
            flyLog = el; return;
        }
        if (evaShip == null) return;
        var p = PlayerPhysics.P; var cam = new V3(Camera.C.x, Camera.C.y, Camera.C.z);
        { V3 d = evaShip.BoundsCentre - cam; if (shakePrev.TryGetValue(evaShip, out var pd)) shakeMax = Math.Max(shakeMax, (d - pd).Len); shakePrev[evaShip] = d; }
        if (el >= flyLog)
        {
            flyLog = el + 2; V3 off = p.p - evaShip.ToWorld(evaShip.CoM);
            Console.WriteLine($"EVA {el:0.0}s free flight {p.space}, aboard {p.ride != null} | alt {p.p.Len - World.R:0} m, speed {Riding.WorldVel().Len:0.00} m/s | {off.Len:0.00} m from the ship's centre, moved {(off - evaOff0).Len:0.000} m relative to it, " +
                              $"relative speed {(Riding.WorldVel() - Vessels.PointVel(evaShip, p.p)).Len:0.0000} m/s | most the ship jumped on screen in one frame: {shakeMax * 1000:0.0} mm");
            shakeMax = 0;
        }
        if (el > 4 + flyShots * 4 && Gpu.ShotPath == null) { Gpu.ShotPath = $"{Program.EvaDemo}_{flyShots}.png"; flyShots++; }
    }
    /// <summary>--flyrocket: sits in the assembled rocket at 5 s, stages it, stages again when its engines burn out; a picture every 4 s, the HUD in the console.</summary>
    void FlyRocketStep(double el)
    {
        var v = Vessels.All.FirstOrDefault(); if (v == null && !Pilot.Seated) return;
        if (!Pilot.Seated && el > 5 && v != null && flyShots == 0) { Pilot.Sit(v, 0, 0, 0); Console.WriteLine("FLY " + VesselSplit.Stage(v)); }
        if (Pilot.Seated)
        {
            var inf = VesselPhysics.Get(Pilot.V);
            if (Pilot.V.Engines.Count > 0 && inf.Engines.Where(e => Pilot.V.Engines.Contains(e.Key)).All(e => e.Out)) Console.WriteLine($"FLY {el:0.0}s " + VesselSplit.Stage(Pilot.V));
            if (el >= flyLog) { flyLog = Math.Floor(el) + 1; Console.WriteLine($"FLY {el:0.0}s" + Pilot.HudLine()?.Replace("\n", " | ")); }
        }
        if (el > 5.5 + flyShots * 4 && Gpu.ShotPath == null) { Gpu.ShotPath = $"{Program.FlyRocket}_{flyShots}.png"; flyShots++; }
    }
    void BenchStep(double now)
    {
        if (benchT0 < 0)
        {
            benchT0 = now; benchLast = now;
            if (Program.Hour >= 0) { Sky.SetHour(Program.Hour); }
            if (Program.Up != 0) Camera.CamMove(0, 0, Program.Up, false);
            if (Program.Yaw != 0 || Program.Pitch != 0) Camera.Turn(Program.Yaw * Math.PI / 180, Program.Pitch * Math.PI / 180);
            if (Program.Showcase) SelfTest.Showcase(); // example blocks in front of the camera
            if (Program.OrientShow) SelfTest.OrientShow(); // blocks turned onto a wall's face
            if (Program.HatchShow) SelfTest.HatchShow(); // pressure hatches in a wall: closed, opening, half way
            if (Program.ShowUi != null) SelfTest.ShowUi(Program.ShowUi);
            return;
        }
        double ft = now - benchLast; benchLast = now;
        if (Program.ShowRocket && !rocketShown && now - benchT0 > 2500) { rocketShown = true; SelfTest.ShowRocket(); } // a vessel and an assembly preview, once the chunks around are loaded
        if (Program.FlyRocket != null && rocketShown) FlyRocketStep((now - benchT0) / 1000);
        if (Program.DockDemo != null) DockDemoStep((now - benchT0) / 1000);
        if (Program.EvaDemo != null) EvaDemoStep((now - benchT0) / 1000);
        if (Program.StationCheck != null) StationCheck.Step((now - benchT0) / 1000);
        if (VesselLog.Every > 0) VesselLog.Step((now - benchT0) / 1000); // (CP_VESSELLOG: vehicles watched in the game loop)
        if (PlayScript.Active) { PlayScript.Step((now - benchT0) / 1000, k => OnKeyDown(new KeyboardKeyEventArgs(k, 0, 0, false))); if (PlayScript.Quit && Gpu.ShotPath == null) { Close(); return; } } // (CP_PLAY: a world played by a script)
        if (Program.PlayLaunch != null && PlayLaunchStep((now - benchT0) / 1000)) { Close(); return; }
        if (Program.FcCheck != null && FcCheckStep((now - benchT0) / 1000)) { Close(); return; }
        if (Program.LaunchCheck != null) { LaunchCheck.Step((now - benchT0) / 1000); if (LaunchCheck.Finished && Gpu.ShotPath == null) { Close(); return; } }
        // --flyspeed V: fly the free camera forward at V blocks/s (level with the ground) and record what each slow frame spent its time on
        if (Program.FlySpeed > 0) Camera.CamMove(Program.FlySpeed * Math.Min(ft, 100) / 1000, 0, 0, true);
        if (BenchSpin != 0) { Camera.Turn(BenchSpin * Math.PI / 180 * Math.Min(ft, 100) / 1000, 0); if (LodTerrain.FellBackFar > lodFarSeen) { lodFarFrames++; lodFarSeen = LodTerrain.FellBackFar; } } // (CP_SPIN: the camera turning, deg/s; frames where a region fell back far)
        if (Program.FlySpeed > 0 && now - benchT0 > 5000 && now - flyHorT >= 250)
        {   // the ready horizon: how near the camera the nearest chunk is that can't be drawn yet (not made, or made and not meshed)
            flyHorT = now; double hz = World.RD * 32.0;
            foreach (var c in World.chunks.Values) if (!c.built) hz = Math.Min(hz, Math.Max(0, Math.Sqrt((c.mx - C.x) * (c.mx - C.x) + (c.my - C.y) * (c.my - C.y) + (c.mz - C.z) * (c.mz - C.z)) - c.cr));
            if (ChunkLoader.pi < ChunkLoader.pending.Count) hz = Math.Min(hz, Math.Max(0, ChunkLoader.pending[ChunkLoader.pi].dd - 32));
            flyHor.Add(hz);
        }
        if (ft > 250 && now - benchT0 <= 3000 + ft) Console.WriteLine($"FREEZE {(now - benchT0) / 1000:0.0}s {ft:0} ms: " + string.Join(" ", Renderer.PhaseName.Select((n, i) => (n, v: i >= 9 ? Renderer.Phase[i] : prevPhase[i])).Where(p => p.v >= 5).Select(p => $"{p.n} {p.v:0}")) + " | update: " + string.Join(" ", UpName.Select((n, i) => (n, v: UpPrev[i])).Where(q => q.v >= 5).Select(q => $"{q.n} {q.v:0}"))); // (opening a world: the frames the log below leaves out)
        if (now - benchT0 > 10000) steadyMs.Add(ft);
        if (now - benchT0 > 3000 && ft > SlowMs)
        {
            if (ft > 25) slow25++; if (ft > 50) slow50++;
            if (slow.Count < (Live ? 2000 : 60))
                slow.Add($"SLOW {(now - benchT0) / 1000:0.0}s {ft:0} ms: " + string.Join(" ", Renderer.PhaseName.Select((n, i) => (n, v: i >= 9 ? Renderer.Phase[i] : prevPhase[i])).Where(p => p.v >= 1).Select(p => $"{p.n} {p.v:0}")) +
                         $" | gc0 +{gcIn.n0} gc1 +{gcIn.n1} gc2 +{gcIn.n2} paused {gcIn.ms:0.0} ms | chunks {World.chunks.Count}" +
                         (UpPrev.Any(x => x >= 1) ? " | update: " + string.Join(" ", UpName.Select((n, i) => (n, v: UpPrev[i])).Where(p => p.v >= 1).Select(p => $"{p.n} {p.v:0}")) : ""));
        }
        if (Program.BenchEntities >= 0 && !entSpawned && now - benchT0 > 1500) { entSpawned = true; SpawnBenchAnimals(Program.BenchEntities); }
        if (Program.BenchItems >= 0 && !itemsSpawned && now - benchT0 > 1500) { itemsSpawned = true; SpawnBenchItems(Program.BenchItems); }
        if (Program.BenchEdits) BenchEdit(now, ft);
        if (Program.BenchLeave) BenchLeaveStep(now);
        if (Program.TurnAt >= 0)
        {
            double el = (now - benchT0) / 1000;
            if (!turned && el >= Program.TurnAt) { turned = true; Camera.Turn(Math.PI, 0); }
            else if (turned && el < Program.TurnAt + 2 && ft > turnWorst) turnWorst = ft;
        }
        if (loadDoneT < 0) { bool any = false; foreach (var c in World.chunks.Values) if (!c.built && !c.core) { any = true; break; } if (!any && World.chunks.Count > 100) loadDoneT = (now - benchT0) / 1000; }
        if (now - benchT0 > 3000 && benchFrames == 0) { Entities.MergeMaxTicks = Entities.MergeTicks = Entities.MergePasses = 0; } // the slowest merge after the warm-up
        if (now - benchT0 > 3000) { UpOn = true; benchFrames++; benchWorst = Math.Max(benchWorst, ft); for (int i = 0; i < phaseSum.Length; i++) phaseSum[i] += prevPhase[i]; } else benchT0 = benchT0 + 0 * ft; // first 3 s = warm-up / loading
        if (Program.Shot != null && now - benchT0 >= Program.Bench * 1000 + 2900 && !shotDone) { Gpu.ShotPath = Program.Shot; shotDone = true; }
        if (now - benchT0 >= Program.Bench * 1000 + 3000)
        {
            double sec = (now - benchT0 - 3000) / 1000;
            Close();
            Console.WriteLine($"BENCH {Gpu.DeviceName}: {benchFrames / sec:0.0} avg FPS, worst frame {benchWorst:0.0} ms, chunks {World.chunks.Count}, LOD {LodTerrain.lodDrawn}, mesh heap {Gpu.HeapUsed / 1048576.0:0.0} MB");
            double ms(long t) => t * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            if (Program.BenchEdits) { Console.WriteLine($"EDITS {(Program.EditSync ? "main-thread meshing (old)" : "worker meshing (new)")}: {editNo / 2} edits"); Console.WriteLine("  no edits:   " + Stats(calmFrames)); Console.WriteLine("  with edits: " + Stats(editFrames)); }
            int nAnimals = Entities.All.Count(x => x.Def.Behavior == "animal"), nItems = Entities.All.Count(x => x.Def.Behavior == "item"); string life = Program.BenchLife ? "animals and growth on" : "animals and growth off";
            V3 camP = new(C.x, C.y, C.z); var an = Entities.All.Where(x => x.Def.Behavior == "animal").ToList();
            Console.WriteLine($"LIFE wild {an.Count(x => x.Num("natural") > 0)}, placed {an.Count(x => x.Num("natural") <= 0)}, within 128 of the camera {an.Count(x => (x.Pos - camP).Len < 128)}; kinds {string.Join(", ", an.GroupBy(x => x.Def.IdName).Select(g => g.Key + " " + g.Count()))}");
            double F = System.Diagnostics.Stopwatch.Frequency / 1000.0;
            Console.WriteLine($"WATER aboard: moved {VesselWater.Moved}, froze {VesselWater.Froze}, melted {VesselWater.Melted}, boiled {VesselWater.Boiled}; vessel sections uploaded {MovingParts.VesselUploads}; rooms {string.Join(" | ", GasRooms.All.Values.Where(r => r.Valve.V != 0 && r.Cells != null).Select(r => $"{r.Free} cells {r.Temp - 273.15:0.000} C, {r.HeatCap / 1e9:0.00} GJ/K, {r.Cells.Barriers.Count} walls out, loses {GasRooms.HullU * r.Cells.Barriers.Count * (r.Temp - GasRooms.OutsideT(r.Valve)) / 1e6:0.00} MW"))}; heat put in {GasRooms.HeatAdded / 1e9:0.000} GJ");
            Console.WriteLine($"LIFE per frame: Entities.Tick {Entities.ProfTicks / F / Math.Max(1, Entities.ProfCalls):0.000} ms, building entity quads {MovingParts.EntProfTicks / F / Math.Max(1, MovingParts.EntProfCalls):0.000} ms ({MovingParts.EntProfQuads / Math.Max(1, MovingParts.EntProfCalls)} quads), MovingParts.Draw in all {MovingParts.DrawTicks / F / Math.Max(1, MovingParts.DrawCalls):0.000} ms, vessel draws {MovingParts.VesselDraws / Math.Max(1, MovingParts.DrawCalls)} a frame ({MovingParts.VesselQuadsDrawn / Math.Max(1, MovingParts.DrawCalls) / 1000.0:0.0} k quads) of {Vessels.All.Sum(x => x.MeshSections?.Count ?? 0)} sections, vessel part {MovingParts.VesTicks / F / Math.Max(1, MovingParts.DrawCalls):0.000} ms");
            { long at = Math.Max(1, AnimalBehavior.ProfAnimalTicks), all = Entities.ProfTicks; double us(long t) => t * 1e6 / System.Diagnostics.Stopwatch.Frequency;
              Console.WriteLine($"LIFE per animal tick: {us(all) / at:0.0} us in all, Think {us(AnimalBehavior.ProfThink) / at:0.0} us, physics Move {us(AnimalBehavior.ProfMove) / at:0.0} us ({AnimalBehavior.ProfMoveSolid / at} block collision lookups), {at} animal ticks"); }
            Console.WriteLine($"LIFE item merging: slowest pass after the warm-up {Entities.MergeMaxTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency:0.00} ms, average {Entities.MergeTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency / Math.Max(1, Entities.MergePasses):0.00} ms ({Entities.MergePasses} passes, {Entities.MergeLastMoving} stacks moving or changed in the last)");
            Console.WriteLine($"LIFE {nAnimals} animals, {nItems} item entities, {Entities.All.Count} entities in all; growth changed {BlockGrowth.Changes} blocks ({life})");
            Console.WriteLine($"DRAWN in all frames: {Renderer.DrawnChunks} chunk draws, {Renderer.DrawnIdx / 3 / 1e6:0.0} M of {Renderer.AllIdx / 3 / 1e6:0.0} M triangles of the meshes in view ({Renderer.DrawnIdx * 100.0 / Math.Max(1, Renderer.AllIdx):0}% drawn, the rest face away)");
            if (Gpu.GpuFrames > 0) Console.WriteLine("GPU per frame (ms): " + string.Join(", ", Enumerable.Range(1, Gpu.Marks - 1).Select(i => $"{Gpu.GpuSegName[i]} {Gpu.GpuMs[i] / Gpu.GpuFrames:0.00}")) + $" = {Gpu.GpuMs.Sum() / Gpu.GpuFrames:0.00}");
            Console.WriteLine($"COARSE chunk draws {Renderer.CoarseDrawn * 100.0 / Math.Max(1, Renderer.DrawnChunks):0}% (beyond {ChunkMeshes.CoarseDist:0} blocks)");
            Console.WriteLine("DRAWN by distance (blocks): " + string.Join(", ", Renderer.DistIdx.Select((v, i) => $"{i * 64}-{i * 64 + 64}: {v * 100.0 / Math.Max(1, Renderer.DrawnIdx):0}%")));
            Console.WriteLine("PHASES per frame (ms): " + string.Join(", ", Renderer.PhaseName.Select((n, i) => $"{n} {phaseSum[i] / Math.Max(1, benchFrames):0.00}")));
            Console.WriteLine($"ROOMS work: edits {ms(GasRooms.ProfLocal):0} ms, flood fills {ms(GasRooms.ProfJobs):0} ms; fills started {GasRooms.JobsAsked} by valves, {GasRooms.JobsRefill} refills; {GasRooms.All.Count} rooms, {GasRooms.All.Values.Count(r => r.Cells == null)} not filled yet, largest {GasRooms.All.Values.Max(r => (double?)r.CellCount) ?? 0:0} cells");
            Console.WriteLine($"LODFALLBACK one level coarser {LodTerrain.FellBack / Math.Max(1, benchFrames):0.00} places a frame, further up {LodTerrain.FellBackFar} times in {lodFarFrames} frames of {benchFrames}; {LodTerrain.lodMap.Count} patches kept");
            Console.WriteLine($"REBUILDS machine lists {EntityLists.Rebuilds} ({ms(EntityLists.RebuildTicks):0} ms in all), energy networks {EnergyNet.Rebuilds} ({ms(EnergyNet.RebuildTicks):0} ms in all), vessel sections {VesselMesh.Rebuilds} ({VesselMesh.LightRebuilds} for light; {ms(VesselMesh.RebuildTicks):0} ms in all)");
            {   // what it holds, and what reading and writing the world took (CP_SAVETO: a folder to write it to, as the game saves)
                double saveMs = -1; if (Environment.GetEnvironmentVariable("CP_SAVETO") is { Length: > 0 } st) { long s0 = 0; try { for (int again = 0; again < 3; again++) { s0 = System.Diagnostics.Stopwatch.GetTimestamp(); WorldSave.SaveTo(st, "bench"); } /* (the third: the first compiles its code) */ saveMs = ms(System.Diagnostics.Stopwatch.GetTimestamp() - s0); } catch (Exception ex) { Console.WriteLine("MEMORY saving failed: " + ex.Message); } }
                Console.WriteLine($"MEMORY {Environment.WorkingSet / 1e6:0} MB in all, {GC.GetTotalMemory(false) / 1e6:0} MB of objects, collections {GC.CollectionCount(0)} / {GC.CollectionCount(1)} / {GC.CollectionCount(2)}, paused {GC.GetTotalPauseDuration().TotalMilliseconds:0} ms in all; world read in {loadMs:0} ms, written in {saveMs:0} ms (of the game thread: {string.Join(" + ", WorldSave.SnapMs.Select(q => q.ToString("0.0")))}); {Vessels.All.Count} vessels ({Vessels.All.Count(v => !v.Asleep)} awake, {Vessels.All.Sum(v => (long)v.Count)} blocks), {BlockStates.entities.Count} block entities, {chunks.Count} chunks");
            }
            { double msStep = System.Diagnostics.Stopwatch.Frequency / 1000.0 * Math.Max(1, BlockActions.Steps); if (steadyMs.Count > 0) { var fs = steadyMs.OrderBy(q => q).ToList(); double At(double q) => fs[(int)(q * (fs.Count - 1))]; Console.WriteLine($"FRAMES after 10 s: {fs.Count}, {1000 / fs.Average():0} FPS; median {At(.5):0.0} ms, 95 of 100 under {At(.95):0.0}, 99 under {At(.99):0.0}, 999 of 1000 under {At(.999):0.0}, worst {fs[^1]:0.0}; over 12 ms {fs.Count(q => q > 12)}, over 20 ms {fs.Count(q => q > 20)}"); } Console.WriteLine($"MACHINE STEP, ms each of {BlockActions.Steps}: rooms and vessels' water {BlockActions.Prof[0] / msStep:0.00}, rotation {BlockActions.Prof[1] / msStep:0.00}, energy {BlockActions.Prof[2] / msStep:0.00} (plan {EnergyNet.PP[0] / msStep:0.00}, solve {EnergyNet.PP[1] / msStep:0.00}, loads {EnergyNet.PP[2] / msStep:0.00}, settle {EnergyNet.PP[3] / msStep:0.00}; routing on another core {EnergyNet.Solved / msStep:0.00}), block entities {BlockActions.Prof[3] / msStep:0.00}; {string.Join(", ", (EnergyNet.TypeProf ?? new()).OrderByDescending(q => q.Value).Take(14).Select(q => $"{q.Key} {q.Value / msStep:0.00}"))}"); }
            Console.WriteLine("UPDATE per frame (ms): " + string.Join(", ", UpName.Select((n, i) => $"{n} {UpSum[i] / Math.Max(1, benchFrames):0.00}")));
            if (Program.TurnAt >= 0) Console.WriteLine($"TURN worst frame in the 2 s after a 180 degree turn: {turnWorst:0.0} ms");
            Console.WriteLine($"PROF gen {ChunkWorkers.profGenN} chunks, {ms(ChunkWorkers.profGenTicks) / Math.Max(1, ChunkWorkers.profGenN):0.00} ms avg (worker), {ChunkWorkers.profSyncGen} generated synchronously on main thread");
            Console.WriteLine($"PROF mesh (workers) {ChunkWorkers.profMeshN} meshes, {ms(ChunkWorkers.profMeshTicks) / Math.Max(1, ChunkWorkers.profMeshN):0.00} ms avg");
            Console.WriteLine($"PROF mesh (main thread) {ChunkWorkers.profBuildN} builds, {ms(ChunkWorkers.profBuildTicks) / Math.Max(1, ChunkWorkers.profBuildN):0.00} ms avg, {ChunkWorkers.profRebuild} were rebuilds");
            Console.WriteLine($"PROF scan {ChunkWorkers.profScanN}x, {ms(ChunkWorkers.profScanTicks) / Math.Max(1, ChunkWorkers.profScanN):0.0} ms avg (background)");
            if (Program.FlySpeed > 0) Console.WriteLine($"FLY {Program.FlySpeed} blocks/s: {slow25} frames over 25 ms, {slow50} over 50 ms");
            { double secs = Math.Max(1, (now - benchT0) / 1000); Console.WriteLine($"SHADOWS redraws a second: " + string.Join(", ", Enumerable.Range(0, 3).Select(k => $"cascade {k} {Shadows.RedrawMoved[k] / secs:0.0} moved + {Shadows.RedrawDirty[k] / secs:0.0} for changed chunks"))); }
            if (Program.FlySpeed > 0 && flyHor.Count > 0)
            {
                var hs = flyHor.OrderBy(x => x).ToList(); double Pc(double q) => hs[Math.Min(hs.Count - 1, (int)(q * hs.Count))];
                Console.WriteLine($"FLYREADY {Program.FlySpeed} blocks/s, render distance {World.RD * 32} blocks: terrain ready ahead median {Pc(.5):0} blocks, 10% of the time under {Pc(.1):0}, least {hs[0]:0}; under 64 blocks {hs.Count(x => x < 64) * 100.0 / hs.Count:0}% of the time; generated {ChunkWorkers.profGenN} chunks ({ChunkWorkers.profGenN / Math.Max(1, (now - benchT0) / 1000):0}/s), meshed {ChunkWorkers.profMeshN}");
            }
            if (Program.FlySpeed > 0 || slow50 > 0 || SlowMs < 25) foreach (var s in slow) Console.WriteLine(s); // (any bench: the frames over 50 ms, what they spent it on)
            Console.WriteLine($"PROF total main-thread mesh time {ms(ChunkWorkers.profBuildTicks):0} ms, wall {(now - benchT0) / 1000:0.0} s, first-load done at {loadDoneT:0.0} s");
        }
    }
    /// <summary>Bench: game logic time by system (printed as UPDATE per frame).</summary>
    internal static readonly string[] UpName = { "vesselphysics", "riding", "camera", "chunkload", "breathing", "water", "blockactions", "gasrooms", "entities", "misc", "target" };
    static double loadMs; // (a saved world read: the bench says)
    internal static readonly double[] UpSum = new double[11]; static long upT; internal static bool UpOn;
    internal static readonly double[] UpCur = new double[11], UpPrev = new double[11]; // (this frame's, last frame's: slow frames list them)
    static void UpT(int i) { long t = System.Diagnostics.Stopwatch.GetTimestamp(); if (i >= 0) { double d = (t - upT) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; UpCur[i] += d; if (UpOn) UpSum[i] += d; } upT = t; }
    protected override void OnRenderFrame(FrameEventArgs args)
    {
        base.OnRenderFrame(args);
        double now = Renderer.NowMs; double dt = Math.Min((now - lastT) / 1000.0, .1); if (dt <= 0) dt = .016; lastT = now;
        int w = FramebufferSize.X, h = FramebufferSize.Y; Renderer.VW = w; Renderer.VH = h; if (w == 0 || h == 0) { Thread.Sleep(10); return; } // minimised
        Gpu.SetRenderScale(Settings.SET.rscale);
        if (Program.Bench > 0) { var g = (n0: GC.CollectionCount(0), n1: GC.CollectionCount(1), n2: GC.CollectionCount(2), ms: GC.GetTotalPauseDuration().TotalMilliseconds); gcIn = (g.n0 - gcAt.n0, g.n1 - gcAt.n1, g.n2 - gcAt.n2, g.ms - gcAt.ms); gcAt = g; }
        profT = System.Diagnostics.Stopwatch.GetTimestamp(); if (frameEndT != 0) Renderer.Phase[10] = (profT - frameEndT) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        if (!Gpu.BeginFrame(Settings.SET.vsync > .5)) return;
        Renderer.Prof(9, ref profT);
        double sx = (double)w / Math.Max(1, ClientSize.X), sy = (double)h / Math.Max(1, ClientSize.Y);
        MouseLook.Frame(); var ptr = Program.Bench > 0 ? (MousePosition.X, MousePosition.Y) : MouseAt(); UI.mx = ptr.Item1 * sx; UI.my = ptr.Item2 * sy; UI.down = MouseState.IsButtonDown(MouseButton.Left); UI.rdown = MouseState.IsButtonDown(MouseButton.Right); if (PlayScript.Active) PlayScript.Pointer();

        if (menuDo != null) MenuScript();
        if (!World.Started && Program.StartShot != null && ++startFrames == 30) Gpu.ShotPath = Program.StartShot; // --startshot: picture of the start screen, then quit
        if (!World.Started && Program.StartShot != null && startFrames == 40) { Close(); return; }
        if (!World.Started && Program.BenchLeave && benchT0 >= 0) BenchLeaveStep(now); // the start screen between leaving and the next world
        if (!World.Started || Loading.Busy)
        {   // the start screen, or a world being opened or left: only the screen; no faster than one sees (it ran at a thousand frames a second)
            Sounds.Away(!IsFocused); Sounds.Frame(dt, false); Gpu.BeginFinal(5 / 255f, 7 / 255f, 15 / 255f); UI.Begin(w, h); UI.Draw(dt); UI.End(); UI.clicked = false; Gpu.EndFrame(); if (!shownOnce) ShowWindow(); Loading.Tick(); double took = Renderer.NowMs - now; if (took < 15 && Program.StartShot == null) Thread.Sleep((int)(15 - took)); return;
        }
        double real = dt; if (Loading.On) { Loading.Tick(); UI.clicked = false; } // (the land being built behind the loading screen: the world stands still)

        var SET = Settings.SET; var kb = KeyboardState;
        // apply settings
        int rd = (int)SET.rd; if (rd != World.RD) { World.RD = rd; ChunkLoader.lastScan = new V3(1e9, 0, 0); }
        Renderer.LODK = SET.lod; Renderer.LODON = SET.lodOn > .5; Renderer.LODNEAR = SET.lodnear > .5; Camera.C.fov = SET.fov * Math.PI / 180; Camera.SENS = SET.sens; Camera.FLYS = SET.fly;

        if (Loading.On) dt = 0; TimeWarp.AutoStep(real); double dtW = TimeWarp.SimDt(dt); if (Explosions.Busy && TimeWarp.Level == 0) dtW = Math.Min(dtW, .05); TimeWarp.Passed(dt, dtW); // time warp: only vessels (their orbits and flights) run on it; the world (sun, machines, rooms, animals, crops) and the player on dt
        ChunkLoader.frameNo++; Sky.Pass(dt / SET.day); Sky.SunVec(); Orrery.Step(new V3(Camera.C.x, Camera.C.y, Camera.C.z)); Hud.UpdateFps(dt); WeatherLook.Step(dt, dtW); Sky.AtmosphereStep(dt);
        Camera.C.asp = (double)w / h;
        bool menu = Loading.On || UI.settingsOpen || UI.invOpen || UI.mapOpen || UI.PageOpen || Program.Bench > 0; // bench: ignore input so runs are repeatable
        double yaw = (kb.IsKeyDown(Keys.Right) ? 1 : 0) - (kb.IsKeyDown(Keys.Left) ? 1 : 0), pit = (kb.IsKeyDown(Keys.Up) ? 1 : 0) - (kb.IsKeyDown(Keys.Down) ? 1 : 0);
        if (menu) { yaw = 0; pit = 0; } // (nor do the arrow keys turn the view behind a window)
        double fw = 0, sd = 0, up = 0; bool jump = false, sneak = false, ctrl = false;
        bool Key(Keys k) => Keybinds.Down(kb.IsKeyDown, k, Pilot.Seated); // (whatever key it is on)
        if (!menu)
        {
            fw = (Key(Keys.W) ? 1 : 0) - (Key(Keys.S) ? 1 : 0); sd = (Key(Keys.D) ? 1 : 0) - (Key(Keys.A) ? 1 : 0);
            jump = Key(Keys.Space); sneak = Key(Keys.LeftShift) || Key(Keys.RightShift); ctrl = Key(Keys.LeftControl) || Key(Keys.RightControl);
            up = (jump ? 1 : 0) - (Key(Keys.LeftShift) ? 1 : 0);
        }
        if (PlayScript.Active) PlayScript.Input(ref fw, ref sd, ref jump, ref sneak, ref ctrl); // (benches: CP_PLAY's held keys)
        {
            if (yaw != 0 || pit != 0) Camera.Turn(yaw * 1.8 * dt, pit * 1.8 * dt);
            if (Pilot.Seated) { Pilot.Controls(kb, dt, menu); PlayScript.Stick(); } WhyNot.Step(dt); LandingGuide.Step(dt);
            if (Pilot.Seated && HelmHold is { } hh) { Pilot.V.Throttle = hh.thr; var (hx, hy, hz) = Pilot.PodFrame(); V3 hu = Pilot.Helm ? hy * hh.turn : hz * hh.turn; Pilot.V.Pitch = hu.X; Pilot.V.Roll = hu.Y; Pilot.V.Yaw = hu.Z; } // (benches: CP_HELM)
            else if (LaunchAutopilot.Watching) { } // watching the launch: the player waits where they stand
            else if (Loading.On) { }
            else if (PlayerPhysics.P.on && !PlayerPhysics.P.space && PlayerPhysics.P.ride == null) PlayerPhysics.PlayerUpdate(dt, fw, sd, jump, sneak, ctrl);
            else if (!PlayerPhysics.P.on)
            {   // free camera; aboard a vessel or beside the body in free flight it moves in that frame, at walking-scale speeds
                bool framed = PlayerPhysics.P.ride != null || PlayerPhysics.P.space;
                Camera.FreeMove(fw, sd, up, Camera.C.lvl && !framed, framed, ctrl, dt);
            }
        }
        // vessels move before the camera follows them: at orbital speed (1.5 km/s) a camera one step behind is metres off, by a varying
        // amount each frame (the ships shake back and forth)
        long simT = System.Diagnostics.Stopwatch.GetTimestamp(); Array.Copy(UpCur, UpPrev, UpCur.Length); Array.Clear(UpCur); UpT(-1); VesselPhysics.Tick(dtW); Explosions.Tick(Math.Min(dtW, .25)); Geysers.Tick(dtW); UpT(0); TimeWarp.Measured((System.Diagnostics.Stopwatch.GetTimestamp() - simT) * 1000.0 / System.Diagnostics.Stopwatch.Frequency); // (the warp backs off when the vessels' steps take too long)
        if (!Pilot.Seated && !LaunchAutopilot.Watching) // free flight or aboard a moving vessel: after the vessels, with their steps
        {
            if (PlayerPhysics.P.ride != null) Riding.Tick(dtW, fw, sd, jump, sneak, ctrl); else PlayerPhysics.SpaceTick(dtW, fw, sd, jump, sneak);
        }
        Hangar.Step(); if (Travel.Check()) { dt = 0; dtW = 0; } Visit.Step(); GroundTiles.Idle(); // (into a moon's world, or back into its planet's)
        UpT(1); Pilot.Follow(dt); LaunchAutopilot.FollowCam(); Camera.CamUpdate(dt); if (ringCam != null) HoldRingCam(); if (lookV != null) HoldLookCam(); UpT(2); ChunkLoader.LoadStep(); UpT(3);
        Breathing.Tick(dt); if (!Pilot.Seated) HeatNear.Step(new V3(Camera.C.x, Camera.C.y, Camera.C.z), PlayerPhysics.P.ride); Frost.Tick(dt); UpT(4); WaterSim.WaterTick(dt); WeatherWork.Tick(dt); SnowCover.Tick(dt); Flames.Tick(dt); ParticleDefs.Watch(real); UpT(5); BlockActions.Tick(dt); UpT(6); GasRooms.Work(2); UpT(7); Entities.Tick(dt); UpT(8); if (Program.Bench <= 0 || Program.BenchLife || Live) { BlockGrowth.Tick(dt); NaturalSpawn.Tick(dt); }
        long saveT = System.Diagnostics.Stopwatch.GetTimestamp(); if (Program.Bench <= 0 || Live) WorldSave.Tick(dt); if (Live && (System.Diagnostics.Stopwatch.GetTimestamp() - saveT) * 1000.0 / System.Diagnostics.Stopwatch.Frequency is > 5 and var sms) Console.WriteLine($"LIVE saving took {sms:0} ms of the frame ({string.Join(" + ", WorldSave.SnapMs.Select(q => q.ToString("0")))})");
        Sounds.Away(Program.Bench <= 0 && !IsFocused); Sounds.Frame(real, !Loading.On); UpT(8);
        UI.shift = kb.IsKeyDown(Keys.LeftShift) || kb.IsKeyDown(Keys.RightShift);
        if (ChunkLoader.frameNo % 6 == 0 && BlockAccess.GetAt(Camera.C.x, Camera.C.y, Camera.C.z) is var eye) { V3 at = new(Camera.C.x, Camera.C.y, Camera.C.z); int pool = GasRooms.PoolAt(at); UI.underwater = (UI.underMethane = eye == Blocks.LiquidMethane || pool == Blocks.LiquidMethane) | (Blocks.Wet(eye) && !Buoyancy.DryAt(at) || pool > 0); }
        // block editing
        editT -= dt; bool L = Captured && Program.Bench == 0 && MouseState.IsButtonDown(MouseButton.Left), Rt = Captured && Program.Bench == 0 && MouseState.IsButtonDown(MouseButton.Right);
        if (!GameMode.Hands()) L = Rt = false; if (blockClick) { if (!MouseState.IsButtonDown(MouseButton.Left)) blockClick = false; L = false; }
        if (!Captured) Bow.DrawT = 0; // a window opened while drawing: no shot
        if (PlayScript.Digs) L = true; if (Program.Bench == 0 && Bow.Update(dt, Rt)) Rt = false; // a bow in hand: hold the right button to draw, let go to shoot
        if (!L) Digging.Stop(); Sheets.Sneaking = sneak; UpT(9); if ((L || Rt) && editT <= 0) { BlockEditing.Edit(L, Rt && !L, sneak, UI.rclicked); editT = .15; }
        if (ChunkLoader.frameNo % 2 == 0) { Highlight.TG = BlockEditing.Raycast(PlayerPhysics.P.on ? 6 : 10); Vessels.Target(PlayerPhysics.P.on ? 6 : 10); }
        UpT(10);

        Renderer.Prof(6, ref profT);
        long sceneT = System.Diagnostics.Stopwatch.GetTimestamp(); Renderer.Render(); Renderer.Phase[5] = 0; Renderer.Prof(5, ref sceneT);
        Renderer.Phase[5] -= Renderer.Phase[0] + Renderer.Phase[1] + Renderer.Phase[2] + Renderer.Phase[3] + Renderer.Phase[4]; profT = System.Diagnostics.Stopwatch.GetTimestamp();
        if (Program.Bench > 0) BenchStep(now);

        // UI
        if (++hudFrame % 10 == 0) hudCache = Hud.HudText(); UI.hud = ringCam != null ? "" : hudCache; UI.Captive = Captured; // (CP_RINGCAM screenshots: no text over them)
        bool menuUp = UI.settingsOpen || UI.PageOpen; GameMode.Look(Renderer.NowMs); if (Captured) UI.NoPointer(); UI.Begin(w, h); UI.Draw(real); UI.End();
        if (menuUp && !UI.settingsOpen && !UI.PageOpen) blockClick = true; // (the click that closed the menu breaks no block)
        UI.clicked = false; UI.rclicked = false;
        UpdateCursor(); Renderer.Prof(7, ref profT);
        Gpu.EndFrame(); if (Settings.SET.fpscap > 0 && Program.Bench <= 0) Cap(now, 1000 / Settings.SET.fpscap); else if ((UI.mapOpen || UI.guideOpen) && Program.Bench <= 0) Cap(now, 4); // (the map alone would be drawn a thousand times a second)
         Renderer.Prof(8, ref profT); frameEndT = profT; Array.Copy(Renderer.Phase, prevPhase, prevPhase.Length);
    }
}
