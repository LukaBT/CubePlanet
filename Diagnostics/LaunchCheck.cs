namespace CubePlanet;

/// <summary>
/// --launchcheck prefix (a bench with --world of a --demolaunch world and --benchplayer): the launch autopilot's mission seen in a window.
/// A picture (prefix_N.png) and the autopilot's HUD line in the console at each step: the rocket on the pad from the control building, then
/// the watch camera (M) behind it: the countdown, liftoff, the climb, staging, the parking orbit, the transfer, the rendezvous, the docking
/// and the rocket docked at the station. Time warp runs through the quiet parts (the autopilot steps itself in tenths of a second).
/// </summary>
public static class LaunchCheck
{
    /// <summary>Set once the mission has ended and its last pictures are taken: the game closes the window.</summary>
    public static bool Finished;
    static int shot; static double next = 3, lastPhase = -1, phaseAt; static bool watching, staged;

    static void Shot(string what)
    {
        Gpu.ShotPath = $"{Program.LaunchCheck}_{shot}.png";
        Console.WriteLine($"LAUNCHCHECK {shot}: {what} | warp {TimeWarp.Text ?? "off"} | {(LaunchAutopilot.HudLine() ?? "no mission").Trim()}");
        shot++;
    }
    static void Warp(int level) { while (TimeWarp.Level < level) TimeWarp.Faster(); while (TimeWarp.Level > level) TimeWarp.Slower(); }

    public static void Step(double el)
    {
        int ph = LaunchAutopilot.Phase;
        if (ph != lastPhase) { lastPhase = ph; phaseAt = el; Console.WriteLine($"LAUNCHCHECK {el:0.0}s phase {ph}: {LaunchAutopilot.State}"); }
        if (Gpu.ShotPath != null || el < next) return;
        if (!watching)
        {
            if (shot == 0) { Shot("the rocket on its pad from the control building"); next = el + 1; return; }
            if (LaunchAutopilot.V == null && Pilot.Seated && LaunchAutopilot.Phase == LaunchAutopilot.Pad) { foreach (var kk in new[] { OpenTK.Windowing.GraphicsLibraryFramework.Keys.P, OpenTK.Windowing.GraphicsLibraryFramework.Keys.G }) { Pilot.Key(kk); Console.WriteLine($"LAUNCHCHECK {kk} pressed: {UI.toast}"); } } // (a world saved before G: pressed now, as a player would)
            LaunchAutopilot.ToggleWatch(); watching = LaunchAutopilot.Watching; next = el + 1.5;
            if (!watching) { Console.WriteLine("LAUNCHCHECK no mission to watch"); next = 1e9; }
            return;
        }
        switch (ph)
        {
            case LaunchAutopilot.Pad:
                Shot("the watch camera behind the rocket: the countdown"); Warp(LaunchAutopilot.State.StartsWith("T-") && !LaunchAutopilot.State.StartsWith("T-1 ") && !LaunchAutopilot.State.StartsWith("T-0") ? 3 : 0);
                next = el + 2; return;
            case LaunchAutopilot.Ascent:
                Warp(el - phaseAt < 8 ? 0 : 2);
                if (!staged && LaunchAutopilot.Log.Any(l => l.Contains("staging at"))) { staged = true; Shot("staging: the first stage let go, the vacuum engine lit"); next = el + 2; return; }
                Shot(el - phaseAt < 8 ? "liftoff" : "the climb"); next = el + (el - phaseAt < 8 ? 2 : 4); return;
            case LaunchAutopilot.ToApo: case LaunchAutopilot.Circularise: Warp(3); Shot("coasting to the apoapsis / circularising"); next = el + 4; return;
            case LaunchAutopilot.Phasing: case LaunchAutopilot.Transfer: Warp(4); Shot(ph == LaunchAutopilot.Phasing ? "the parking orbit" : "the transfer up to the station"); next = el + 4; return;
            case LaunchAutopilot.Rendezvous: case LaunchAutopilot.Stop: Warp(2); Shot("the rendezvous: the station ahead"); next = el + 3; return;
            case LaunchAutopilot.Docking: Warp(2); Shot("docking: the docking autopilot flying the last metres"); next = el + 3; return;
            default:
                Warp(0); Shot(ph == LaunchAutopilot.Done ? "docked at the station" : "the mission failed");
                next = el + 2; if (shot > 60 || el - phaseAt > 5) { Console.WriteLine($"LAUNCHCHECK done at {el:0}s: {string.Join(" / ", LaunchAutopilot.Log.Where(l => !l.Contains("  ") || l.Contains("staging") || l.Contains("orbit") || l.Contains("Docked")).TakeLast(6))}"); next = 1e9; Finished = true; }
                return;
        }
    }
}
