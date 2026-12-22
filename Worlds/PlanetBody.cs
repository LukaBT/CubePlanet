namespace CubePlanet;

/// <summary>
/// The planet as a body, from its gravity at the surface g and the world's radius: gravity above the ground is GM / r^2 with GM = g R^2, the same as
/// the player's and the machines' (<see cref="PlayerPhysics.GravK"/>), and what orbits use. The air pressure at any height follows from it (<see cref="Atmosphere"/>).
/// <para><b>Normal density, a bigger G.</b> A universe s times smaller (<see cref="PlanetDef.Scale"/>) keeps its gravity either with planets s times denser or with a
/// gravitational constant s times as big. It is G here: everything is as dense as it really is (Earth 5.5 t/m^3) and weighs 1 / s^3. Orbits, days and years feel only GM.</para>
/// </summary>
public static class PlanetBody
{
    /// <summary>The gravitational constant outside the game (m^3 / kg s^2), Earth's surface gravity (m/s^2).</summary>
    public const double RealG = 6.674e-11, G0 = 9.81;
    /// <summary>The gravitational constant of this world's universe: as many times the real one as the universe is smaller.</summary>
    public static double G => RealG * World.Planet.Scale;
    /// <summary>This planet's gravity at its surface (m/s^2).</summary>
    public static double Surface = G0;
    public static double Radius => Math.Max(R, 1);
    public static double Volume => 4.0 / 3 * Math.PI * Radius * Radius * Radius;
    /// <summary>GM (m^3/s^2) = g R^2.</summary>
    public static double Mu => Surface * Radius * Radius;
    /// <summary>What it weighs (kg), and how dense that makes it (kg/m^3; Earth 5,500).</summary>
    public static double Mass => Mu / G;
    public static double Density => Mass / Volume;
    /// <summary>Gravity at a distance r from the centre (m/s^2): GM / r^2 above the surface, falling linearly to 0 at the centre below it.</summary>
    public static double Gravity(double r) => r >= Radius ? Mu / (r * r) : Surface * r / Radius;
    /// <summary>Speed of a circular orbit at r, and the escape speed there (m/s).</summary>
    public static double OrbitSpeed(double r) => Math.Sqrt(Mu / r);
    public static double EscapeSpeed(double r) => Math.Sqrt(2 * Mu / r);
}
