namespace CubePlanet;

/// <summary>
/// The planet as a body, from the world's radius: it is made of rock as dense as Earth on average (5,514 kg/m^3) times the factor that
/// gives 9.81 m/s^2 at the surface (a planet this small needs to be that much denser; radius 1200: about 5,300 times). So its mass is
/// M = 5514 x 4/3 pi R^3 x factor = 9.81 R^2 / G, and gravity above the ground is GM / r^2: the same as the player's and the machines'
/// (<see cref="PlayerPhysics.GravK"/>), and what orbits will use. The air pressure at any height follows from it (<see cref="Atmosphere"/>).
/// </summary>
public static class PlanetBody
{
    /// <summary>Gravitational constant (m^3 / kg s^2), Earth's mean density (kg/m^3), surface gravity (m/s^2).</summary>
    public const double G = 6.674e-11, EarthDensity = 5514, G0 = 9.81;
    /// <summary>This planet's gravity at its surface (m/s^2).</summary>
    public static double Surface = G0;
    public static double Radius => Math.Max(R, 1);
    public static double Volume => 4.0 / 3 * Math.PI * Radius * Radius * Radius;
    /// <summary>How many times denser than Earth the planet must be for 9.81 m/s^2 at its surface: g = G rho 4/3 pi R.</summary>
    public static double DensityFactor => Surface / (G * EarthDensity * 4.0 / 3 * Math.PI * Radius);
    public static double Mass => EarthDensity * Volume * DensityFactor;
    /// <summary>GM (m^3/s^2) = 9.81 R^2.</summary>
    public static double Mu => G * Mass;
    /// <summary>Gravity at a distance r from the centre (m/s^2): GM / r^2 above the surface, falling linearly to 0 at the centre below it.</summary>
    public static double Gravity(double r) => r >= Radius ? Mu / (r * r) : Surface * r / Radius;
    /// <summary>Speed of a circular orbit at r, and the escape speed there (m/s).</summary>
    public static double OrbitSpeed(double r) => Math.Sqrt(Mu / r);
    public static double EscapeSpeed(double r) => Math.Sqrt(2 * Mu / r);
}
