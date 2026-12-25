namespace CubePlanet;

/// <summary>
/// The loading screen (README, The start screen): opening, making or leaving a world goes in steps, the long ones on a thread of their own so that the window stays alive and says what is being done; then the land round
/// the player is built behind it, the world standing still, till it is there. One at a time.
/// </summary>
public static class Loading
{
    /// <summary>A part of the work: what it says, how long it takes against the others, whether it must be done by the game's own thread (the graphics card), and the work.</summary>
    public sealed record Step(string Text, double Share, bool Main, Action Do);
    static List<Step> steps; static int at; static double done, share; static long stepAt, landAt, beganAt; static volatile bool worked; static Thread worker; static Exception error; static Action<Exception> end; static bool land; static int landAll;
    public static string Title = "", Text = ""; public static PlanetDef Planet;
    /// <summary>The steps are being done: nothing else may touch the world.</summary>
    public static bool Busy => steps != null;
    /// <summary>The land is being built behind the screen: the world is drawn, but stands still.</summary>
    public static bool Land { get; private set; }
    public static bool On => Busy || Land;
    /// <summary>How far it is (0..1), going on smoothly while a long step runs.</summary>
    public static double Part { get { if (Land) return LandFrom + (1 - LandFrom) * shown; double ran = (Environment.TickCount64 - stepAt) / 1000.0, now = at < (steps?.Count ?? 0) ? steps[at].Share : 0; return (land ? LandFrom : 1) * Math.Min(1, (done + now * (1 - Math.Exp(-ran / Math.Max(.2, now)))) / Math.Max(share, 1e-9)); } }
    const double LandFrom = .7; static double shown;
    /// <summary>No longer than this for the land (s): what is missing then comes while one plays.</summary>
    const double MostLand = 15;
    /// <summary>What is known to the player while they wait, one each time.</summary>
    static string[] tips => new[] {
        $"{Keybinds.Name("map")} OPENS THE MAP: WHERE TO, AND THE AUTOPILOT FLIES YOU THERE", $"IN A SEAT, {Keybinds.Name("view")} GOES FROM THE OUTSIDE VIEW TO THE PILOT'S EYES", $"{Keybinds.Name("screens")} IN A SEAT SHOWS YOUR SHIP: ITS STAGES, ENGINES, CABIN AND POWER",
        $"THE VESSELS TAB ({Keybinds.Name("blocks")}) HAS READY-MADE SHIPS, CARS, BOATS AND STATIONS", $"DOUBLE TAP {Keybinds.Name("jump")} TO FLY", "BOOSTERS WITH LANDING LEGS AND A REACTION WHEEL FLY HOME BY THEMSELVES", $"THE KEYS {Keybinds.Name("faster")} AND {Keybinds.Name("slower")} MAKE TIME GO FASTER AND SLOWER",
        $"{Keybinds.Name("chutes")} OPENS A CAPSULE'S PARACHUTES", "A HEAT SHIELD BELONGS UNDER THE CAPSULE: IT COMES DOWN THAT WAY ROUND", "MIDDLE MOUSE BUTTON PICKS THE BLOCK YOU LOOK AT", "OPTIONS, KEYS: PUT EVERYTHING ON THE KEY YOU LIKE", $"{Keybinds.Name("numbers")} SHOWS THE TECHNICAL NUMBERS" };
    public static string Tip = ""; static int tipNo = Environment.TickCount & 1023;

    /// <summary>Does the steps, a frame between them; end: when they are done (null) or one failed (why). land: wait for the land round the player after them.</summary>
    public static void Start(string title, PlanetDef planet, List<Step> list, bool waitLand, Action<Exception> then)
    {
        if (On) return; Title = title; Planet = planet; steps = list; at = 0; done = 0; share = list.Sum(s => s.Share); land = waitLand; end = then; error = null; worker = null; stepAt = beganAt = Environment.TickCount64; Text = list[0].Text; Tip = tips[tipNo++ % tips.Length]; shown = 0; drawn = false;
    }
    /// <summary>All at once, on this thread (benches and tests).</summary>
    public static void Now(List<Step> list) { foreach (var s in list) s.Do(); }
    static bool drawn;
    /// <summary>Each frame, on the game's thread, after the screen has been drawn once.</summary>
    public static void Tick()
    {
        if (Land) { LandTick(); return; } if (steps == null) return; if (!drawn) { drawn = true; return; }
        var s = steps[at];
        if (worker == null)
        {
            if (s.Main) { try { s.Do(); } catch (Exception e) { error = e; } worked = true; }
            else
            {   // (that thread is the game's as long as it works: the world is only its)
                worked = false; int was = ChunkGenerator.mainTid; worker = new Thread(() => { try { s.Do(); } catch (Exception e) { error = e; } finally { ChunkGenerator.mainTid = was; worked = true; } }, 16 << 20) { IsBackground = true, Name = "loading" }; ChunkGenerator.mainTid = worker.ManagedThreadId; worker.Start();
            }
        }
        if (!worked) return; worker?.Join(); worker = null; done += s.Share; stepAt = Environment.TickCount64; drawn = false;
        if (error != null) { var e = error; var f = end; steps = null; f(e); return; }
        if (++at < steps.Count) { Text = steps[at].Text; return; }
        var ok = end; steps = null; if (land) { Land = true; landAt = Environment.TickCount64; landAll = 0; Text = "BUILDING THE LAND AROUND YOU"; } ok(null);
    }
    static void LandTick()
    {
        double secs = (Environment.TickCount64 - landAt) / 1000.0; int all = 0, left = 0; foreach (var c in World.chunks.Values) { if (c.core) continue; all++; if (!c.built) left++; } landAll = Math.Max(landAll, all + LodTerrain.Waiting);
        bool there = left == 0 && LodTerrain.Waiting == 0 && (all > 100 || World.Void || NoGround()) && secs > .6; shown = Math.Max(shown, Math.Min(.98, landAll > 100 ? 1 - (left + LodTerrain.Waiting) / (double)Math.Max(1, landAll) : 1 - Math.Exp(-secs / 2))); if (there || secs > MostLand) { Land = false; Console.WriteLine($"LOADED {Title} in {(Environment.TickCount64 - beganAt) / 1000.0:0.0} s, the land {secs:0.0} of it"); }
    }
    /// <summary>High over the ground no chunk is asked for: only the far terrain.</summary>
    static bool NoGround() { double h = Math.Sqrt(Camera.C.x * Camera.C.x + Camera.C.y * Camera.C.y + Camera.C.z * Camera.C.z) - World.R; return h > World.HMAX + World.RD * 32; }
}
