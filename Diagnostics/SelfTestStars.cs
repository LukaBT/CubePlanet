namespace CubePlanet;

/// <summary>
/// What the tests measure flight with where the planet turns (--turns 1). Speeds and places are kept against the ground (<see cref="Turning"/>), which on the small test planet sweeps round fast (at
/// 150 km up by 800 m/s); orbits, the rocket equation and kept momentum hold among the stars. These start a ship at a speed and a spin there and read them back there. The axes are the ground's at the
/// moment one starts to measure (t = 0) and stay still among the stars from then on. Where nothing turns they change nothing.
/// </summary>
public static partial class SelfTest
{
    /// <summary>A direction or place as the ground's axes have it t seconds after the start, in the axes of the start.</summary>
    static V3 Still(V3 x, double t) { V3 w = Turning.W; return w.Len2 == 0 ? x : M.Rot(x, w / w.Len, w.Len * t); }
    static V3 StarPos(Vessel v, double t = 0) => Still(v.ToWorld(v.CoM), t);
    static V3 StarVel(Vessel v, double t = 0) => Still(Turning.Seen(v.ToWorld(v.CoM), v.Vel), t);
    static V3 StarSpin(Vessel v, double t = 0) => Still(v.AngVel + Turning.W, t);
    /// <summary>The ship set going: so fast and turning so among the stars.</summary>
    static void Go(Vessel v, V3 vel, V3 spin = default) { v.Vel = Turning.Against(v.ToWorld(v.CoM), vel); v.AngVel = spin - Turning.W; }
}
