using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// Game days since the world began: animals' hunger and thirst count in game days (the day length setting). The tick speed slider does not
/// speed them up: it is for crops and plant growth, and animals still walk at their own speed (at x50 a deer starved on its way to water). Saved in world.json ("animal_clock"). What animals eat grows back by the world's own rules (<see cref="BlockGrowth"/>).
/// </summary>
public static class GameClock
{
    public static double Days;
    public static void Tick(double dt) => Days += DayFrac(dt);
    /// <summary>Game days in dt real seconds.</summary>
    public static double DayFrac(double dt) => dt / Math.Max(1, Settings.SET.day);
    public static JsonNode Save() => Days;
    public static void Load(JsonNode n) => Days = n is JsonNode v ? (double)v : 0;
    public static void Reset() => Days = 0;
}
