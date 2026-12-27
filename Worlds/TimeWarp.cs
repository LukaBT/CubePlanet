namespace CubePlanet;

/// <summary>
/// Time warp (keys . faster, , slower, / back to 1x): vessels only, their orbits, flights and autopilots (VESSELS.md section 42, the user's
/// choice: it used to be one clock for everything, and machines, rooms, animals and crops doing 1,000 times the work took the frame rate from
/// 340 to 74). The sun goes with the vessels everywhere (Turning). Machines and energy, rooms, water, animals, items and crops, the player and the camera keep normal time.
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
    public static void Faster() { BurnPlan.Warp = false; if (Level < Levels.Length - 1) Level++; Note(); }
    public static void Slower() { BurnPlan.Warp = false; if (Level > 0) Level--; Actual = Math.Min(Actual, Want); Note(); }
    public static void Stop() { BurnPlan.Warp = false; Level = 0; Actual = 1; Note(); }
    public static void Reset() { Level = 0; Actual = 1; Rate = 1; flying = busy = false; sinceW = sinceV = 0; }
    static void Note() => UI.Note(Level == 0 ? "TIME WARP OFF" : $"TIME WARP {Want:0}X", 1.5);
    /// <summary>"WARP 100X", "WARP 1000X (RUNNING 240X)"; null at 1x.</summary>
    public static string Text => Level == 0 ? null : Actual < Want * .95 ? $"WARP {Want:0}X (RUNNING {Actual:0}X)" : $"WARP {Want:0}X";

    // ---------- an autopilot flies the ship one sits in
    // Time is the player's: no autopilot ever speeds it up (the user's choice, 2026-12-27; from 2026-12-13 on they did, up to 100,000x while they waited). They only take it back: slower step by step as
    // what they wait for comes near, and to 1x when it is there. Then the player may speed it up again.
    static bool flying, busy;
    /// <summary>The longest step the autopilots flying it take now (s); .1: they have their hands on it (a burn, a turn, a landing).</summary>
    public static double Longest => Math.Min(Math.Min(Math.Min(MoonPilot.MaxDt, OrbitAutopilot.MaxDt), Math.Min(AirlessPilot.MaxDt, Math.Min(CapsuleReturn.MaxDt, LaunchAutopilot.MaxDt))), Math.Min(Math.Min(LandingAutopilot.MaxDt, Math.Min(Travel.MaxDt, DockAutopilot.MaxDt)), Math.Min(PlacePilot.MaxDt, TripPilot.MaxDt)));
    static bool Flies(Vessel v) => MoonPilot.V == v && !MoonPilot.Holding || TripPilot.V == v || OrbitAutopilot.V == v || AirlessPilot.V == v || CapsuleReturn.V == v || LaunchAutopilot.V == v || LandingAutopilot.V == v || PlacePilot.V == v || DockAutopilot.V == v;
    /// <summary>The fastest level that still stops in time for the next step of whoever flies (VesselPhysics cuts a frame into their short steps, up to 400: 100 of them at most).</summary>
    static int Most(double frame) { double most = Math.Min(Longest, BurnPlan.MaxDt); for (int i = Levels.Length - 1; i > 0; i--) if (Levels[i] * frame <= most * 100 && Levels[i] <= PlacePilot.MostWarp) return i; return 0; }
    static bool AtWork(Vessel v) => PlacePilot.V == v ? PlacePilot.MostWarp <= 1 : Longest <= .1;
    /// <summary>Asked after each tick of a warped frame: has what the autopilot waited for come? The frame's fast ticks end there (a burn was half over before time was back to 1x).</summary>
    internal static bool Come => Level > 0 && flying && !busy && Pilot.Seated && Pilot.V is { } v && Flies(v) && AtWork(v);
    static void Back(string why) { bool was = Level > 0; Level = 0; Actual = 1; if (was) UI.Note("Time is back to 1x: " + why, 5); }
    /// <summary>Each frame (dt real seconds), before the vessels' step.</summary>
    public static void AutoStep(double dt)
    {
        var v = Pilot.Seated ? Pilot.V : null; bool flown = v != null && Flies(v); double frame = Math.Clamp(dt, 1 / 240.0, .1);
        if (flown)
        {
            bool now = AtWork(v); int most = Most(frame);
            if (now && !(flying && busy)) Back("the autopilot is at work"); else if (Level > most) { if (most == 0) Back("the autopilot is at work"); else { Level = most; Actual = Math.Min(Actual, Want); } }
            busy = now; flying = true; return;
        }
        if (flying) { flying = busy = false; Back("the flight is over"); }
        // (WARP TO IT, pressed on the page of one's own burns: as fast as still stops before the burn, BurnPlan ends it)
        if (BurnPlan.Warp && v?.Burns != null) { int most = Math.Min(Most(frame), Levels.Length - 2); if (most != Level) { Level = most; Actual = Math.Min(Actual, Want); } }
    }
}
