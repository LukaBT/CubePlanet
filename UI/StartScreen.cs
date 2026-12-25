namespace CubePlanet;

/// <summary>What a new world is made from: its name, its universe's number and where in it one begins (the pages: Menu.cs).</summary>
public static partial class UI
{
    public static string nameStr = "";
    /// <summary>Set by the window: start a saved world, or a new one (null) from nameStr / radiusStr / seedStr.</summary>
    public static Action<WorldSave.Info> OnStart;
    /// <summary>Leave the world for the start screen (set by the game window).</summary>
    public static Action OnLeave;
    static List<WorldSave.Info> worlds;
    public static void RefreshWorlds() { worlds = WorldSave.List(); }

    /// <summary>The place field says Earth: the radius and the seed typed are its.</summary>
    public static bool OnEarth => planetStr.Trim().Equals("earth", StringComparison.OrdinalIgnoreCase);
    /// <summary>A new universe's number, and nothing said about where in it.</summary>
    public static void NewUniverse() { universeStr = (1 + pick.Next(999999)).ToString(); planetStr = ""; }
    /// <summary>Where the new world begins. The place field: nothing: the best planet to live on of star 0 of the universe typed; "star": that star's best; "star:planet" or
    /// "star:planet:moon" in it; "universe:star:planet:moon"; or a planet's or moon's name (the real ones, with the seed typed). Null: Earth, or none (why).</summary>
    public static PlanetDef PickedPlanet(out string why)
    {
        why = null; string t = planetStr.Trim(); bool old = t.StartsWith("old:", StringComparison.OrdinalIgnoreCase); Universe.Rules = old ? 1 : Program.Stars; if (old) t = t[4..]; if (OnEarth) return null; /* ("old:0:2": in a universe as they were made before, with its stars) */ int u = int.TryParse(universeStr, out int v) ? v : 1; var kv = t.Split(':');
        if (t.Length == 0) return Universe.Home(u);
        if (t.All(char.IsDigit)) { if (!Universe.StarNumber(t, out long st)) { why = "there is no such star"; return null; } var best = Universe.MostHabitable(u, st); if (best == null) why = $"star {st} ({Universe.StarOf(u, st).What}) has no planet with ground to begin on"; return best; }
        var p = Universe.Find(kv.Length is 2 or 3 && kv[0].All(char.IsDigit) && !(kv.Length == 3 && kv[1].Equals("sun", StringComparison.OrdinalIgnoreCase)) ? u + ":" + t : t, out why); if (p != null && p.At == null && int.TryParse(seedStr, out int s) && s != 0) p = p with { Seed = s }; return p;
    }
    /// <summary>The place of that in its universe (the map; null: nowhere in one).</summary>
    static Place PickedPlace() { if (OnEarth) return Universe.RealPlace("Earth"); var p = PickedPlanet(out _); return p == null ? new Place(int.TryParse(universeStr, out int u) ? u : 1, 0, 1) : p.At ?? Universe.RealPlace((p.Round?.Planet ?? p).Name); }
    /// <summary>A planet by its name: its seed is typed. Those of a universe have their own.</summary>
    static bool SeedCounts => planetStr.Trim().Length > 0 && char.IsLetter(planetStr.Trim()[0]) && !planetStr.Contains(':');
    /// <summary>The fields in their order on the screen (0 name, 4 universe, 3 place, 1 radius, 2 seed): those that count now.</summary>
    static int[] Fields => OnEarth ? new[] { 0, 4, 3, 1, 2 } : SeedCounts ? new[] { 0, 4, 3, 2 } : new[] { 0, 4, 3 };
    public static int NextField(int f) { var l = Fields; return l[(Array.IndexOf(l, f) + 1) % l.Length]; }
    static readonly Random pick = new();
    /// <summary>How much easier than in reality energy is in a new world (EnergyRules).</summary>
    public static readonly (string name, double mult)[] EnergyPicks = { ("REAL x1", 1), ("NORMAL x25", 25), ("EASY x100", 100) }; public static int energyPick = 1;
    public static (string name, double mult)[] HeatPicks => new[] { ("OFF", 0.0), ("REAL", 1), ("LIFE-SIZE", Reentry.LifeSize) }; public static int heatPick = 2;
    static void RandomPlanet(bool life) { for (int i = 0; i < 4000; i++) { int u = 1 + pick.Next(999999), s = 1 + pick.Next(99); var l = Universe.Planets(u, s); if (l.Count == 0) continue; int n = pick.Next(l.Count); if (l[n].NoGround || life && !l[n].Life) continue; universeStr = u.ToString(); planetStr = $"{s}:{n + 1}"; return; } }

    static bool Button(string label, double x, double y, double w, double h, float r, float g, float b)
    {
        bool hov = In(x, y, w, h);
        Rect(x, y, w, h, r, g, b, hov ? 1 : .7f); Text(label, x + w / 2, y + (h - GH * S) / 2, S, 1, 1, 1, 1, true);
        if (hov && clicked) { clicked = false; return true; }
        return false;
    }
}
