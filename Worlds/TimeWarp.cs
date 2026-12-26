namespace CubePlanet;

/// <summary>
/// Time warp (keys . faster, , slower, / back to 1x): vessels only, their orbits, flights and autopilots (VESSELS.md section 42, the user's
/// choice: it used to be one clock for everything, and machines, rooms, animals and crops doing 1,000 times the work took the frame rate from
/// 340 to 74). The day on the ground of an older world (where planets turn the sun goes with the vessels everywhere: Sky.Pass), machines and energy, rooms, water, animals, items and crops, the player and the camera keep normal time.
/// <para>When a frame's vessel steps take longer than <see cref="BudgetMs"/> the warp actually run (<see cref="Actual"/>) backs off until it
/// keeps up, and the readout says so.</para>
/// </summary>
public static class TimeWarp
{
    public static readonly double[] Levels = { 1, 2, 5, 10, 50, 100, 1000, 10000, 100000, 1000000 };
    public static int Level;
    public static double Want => Levels[Level];
    /// <summary>The warp the simulation keeps up with (at most <see cref="Want"/>).</summary>
    public static double Actual = 1;
    public const double BudgetMs = 4;
    /// <summary>Game seconds in a frame of dt real seconds.</summary>
    /// <summary>Each frame: so much passed for the machines (s), and for the vessels.</summary>
    public static void Passed(double world, double vessels) { sinceW += world; sinceV += vessels; if (world > 0) Rate += (vessels / world - Rate) * Math.Min(1, world * 4); }
    static double sinceW, sinceV;
    /// <summary>How many times as fast time went for the vessels as for the machines since this was asked last (what drives a vessel makes and uses its power by the vessels' time: EnergyNet).</summary>
    public static double Since() { double r = sinceW > 1e-9 ? sinceV / sinceW : 1; sinceW = sinceV = 0; return r; }
    /// <summary>The same, now.</summary>
    public static double Rate = 1;
    public static double SimDt(double dt) => dt * (Level == 0 ? 1 : Actual);
    /// <summary>After a frame: how long its simulation took. Over budget: warp less; under: ramp up toward the chosen warp.</summary>
    public static void Measured(double simMs)
    {
        if (Level == 0) { Actual = 1; return; }
        Actual = simMs > BudgetMs ? Math.Max(1, Actual * .85) : Math.Min(Want, Actual * 1.15 + .05);
    }
    public static void Faster() { Mine(); if (Level < Levels.Length - 1) Level++; Note(); }
    public static void Slower() { Mine(); if (Level > 0) Level--; Actual = Math.Min(Actual, Want); Note(); }
    public static void Stop() { Mine(); Level = 0; Actual = 1; Note(); }
    public static void Reset() { Level = 0; Actual = 1; Rate = 1; sinceW = sinceV = 0; }
    static void Note() => UI.Note(Level == 0 ? "TIME WARP OFF" : $"TIME WARP {Want:0}X", 1.5);
    /// <summary>"WARP 100X", "WARP 1000X (RUNNING 240X)"; null at 1x. "AUTO WARP" while an autopilot sets it.</summary>
    public static string Text => Level == 0 ? null : (Driving ? "AUTO " : "") + (Actual < Want * .95 ? $"WARP {Want:0}X (RUNNING {Actual:0}X)" : $"WARP {Want:0}X");

    // ---------- auto warp: an autopilot flying the ship one sits in speeds time up while it only waits or coasts
    /// <summary>On (the default): while the player sits in a ship an autopilot flies, time goes as fast as its next step allows (a burn days away: up to 100,000x),
    /// slower as that comes near, 1x for the burn and when the flight is over. A key (. , /) takes it back for the rest of that flight. (Without it a flight to the
    /// Moon waited 30 hours for its burn at 1x, and on arriving the warp went back to 1x: it looked as if nothing happened.)</summary>
    public static bool Auto = true;
    /// <summary>The warp is the autopilot's now; the player took it back for this flight.</summary>
    public static bool Driving { get; private set; }
    static bool mine;
    static void Mine() { if (Driving) { Driving = false; mine = true; } }
    /// <summary>The longest step the autopilots flying it take now (s).</summary>
    public static double Longest => Math.Min(Math.Min(Math.Min(MoonPilot.MaxDt, OrbitAutopilot.MaxDt), Math.Min(AirlessPilot.MaxDt, Math.Min(CapsuleReturn.MaxDt, LaunchAutopilot.MaxDt))), Math.Min(Math.Min(LandingAutopilot.MaxDt, Travel.MaxDt), Math.Min(PlacePilot.MaxDt, TripPilot.MaxDt)));
    /// <summary>Each frame (dt real seconds), before the vessels' step.</summary>
    public static void AutoStep(double dt)
    {
        var v = Pilot.Seated ? Pilot.V : null; bool flown = v != null && (MoonPilot.V == v || OrbitAutopilot.V == v || AirlessPilot.V == v || CapsuleReturn.V == v || LaunchAutopilot.V == v || LandingAutopilot.V == v || PlacePilot.V == v || BurnPlan.Warp && v.Burns != null); if (mine) BurnPlan.Warp = false;
        if (!flown) { if (Driving) { Level = 0; Actual = 1; Driving = false; } mine = false; return; }
        if (!Auto && !BurnPlan.Warp || mine) return;
        double frame = Math.Clamp(dt, 1 / 240.0, .1), most = Math.Min(Longest, BurnPlan.MaxDt); int want = 0; for (int i = Levels.Length - 2; i > 0; i--) if (Levels[i] * frame <= most * 100 && Levels[i] <= PlacePilot.MostWarp) { want = i; break; } // (VesselPhysics cuts a frame into the autopilots' short steps, up to 400: 100 of them at most; never the last, 1,000,000x. Too slow, and Actual backs off)
        if (want != Level) { Level = want; Actual = Math.Min(Actual, Want); } Driving = want > 0;
    }
}
