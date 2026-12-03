namespace CubePlanet;

/// <summary>
/// Time warp (keys . faster, , slower, / back to 1x): one world clock for everything that runs on game time: the sun and the day, clouds,
/// machines and energy, animals, items and arrows, crops and plant growth (vessels will warp with it). The player and the camera keep moving
/// at normal speed, and so does autosaving. Water moves at its own rate (its work per frame is capped), so it does not speed up.
/// <para>The machines, animals and growth run in more or longer steps when warping; when a frame's simulation takes longer than
/// <see cref="BudgetMs"/> the warp actually run (<see cref="Actual"/>) backs off until it keeps up, and the readout says so.</para>
/// </summary>
public static class TimeWarp
{
    public static readonly double[] Levels = { 1, 2, 5, 10, 50, 100, 1000 };
    public static int Level;
    public static double Want => Levels[Level];
    /// <summary>The warp the simulation keeps up with (at most <see cref="Want"/>).</summary>
    public static double Actual = 1;
    public const double BudgetMs = 12;
    /// <summary>Game seconds in a frame of dt real seconds.</summary>
    public static double SimDt(double dt) => dt * (Level == 0 ? 1 : Actual);
    /// <summary>After a frame: how long its simulation took. Over budget: warp less; under: ramp up toward the chosen warp.</summary>
    public static void Measured(double simMs)
    {
        if (Level == 0) { Actual = 1; return; }
        Actual = simMs > BudgetMs ? Math.Max(1, Actual * .85) : Math.Min(Want, Actual * 1.15 + .05);
    }
    public static void Faster() { if (Level < Levels.Length - 1) Level++; Note(); }
    public static void Slower() { if (Level > 0) Level--; Actual = Math.Min(Actual, Want); Note(); }
    public static void Stop() { Level = 0; Actual = 1; Note(); }
    public static void Reset() { Level = 0; Actual = 1; }
    static void Note() => UI.Note(Level == 0 ? "TIME WARP OFF" : $"TIME WARP {Want:0}X", 1.5);
    /// <summary>"WARP 100X", "WARP 1000X (RUNNING 240X)"; null at 1x.</summary>
    public static string Text => Level == 0 ? null : Actual < Want * .95 ? $"WARP {Want:0}X (RUNNING {Actual:0}X)" : $"WARP {Want:0}X";
}
