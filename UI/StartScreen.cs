namespace CubePlanet;

/// <summary>Start screen: saved worlds (play / delete) and a new world: its name and its universe's number. It begins on the planet of star 0 that is best to live on, or
/// where one says.</summary>
public static partial class UI
{
    public static string nameStr = "";
    /// <summary>Set by the window: start a saved world, or a new one (null) from nameStr / radiusStr / seedStr.</summary>
    public static Action<WorldSave.Info> OnStart;
    /// <summary>Leave the world for the start screen (set by the game window).</summary>
    public static Action OnLeave;
    static List<WorldSave.Info> worlds; static int armedDelete = -1; static double armedT;
    public static void RefreshWorlds() { worlds = WorldSave.List(); armedDelete = -1; }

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
    static string pickedFor; static string pickedText = "", pickedStar = ""; static bool pickedBad;
    static readonly Random pick = new();
    /// <summary>How much easier than in reality energy is in a new world (EnergyRules).</summary>
    public static readonly (string name, double mult)[] EnergyPicks = { ("REAL x1", 1), ("NORMAL x25", 25), ("EASY x100", 100) }; public static int energyPick = 1;
    public static (string name, double mult)[] HeatPicks => new[] { ("OFF", 0.0), ("REAL", 1), ("LIFE-SIZE", Reentry.LifeSize) }; public static int heatPick = 2;
    static void RandomPlanet(bool life) { for (int i = 0; i < 4000; i++) { int u = 1 + pick.Next(999999), s = 1 + pick.Next(99); var l = Universe.Planets(u, s); if (l.Count == 0) continue; int n = pick.Next(l.Count); if (l[n].NoGround || life && !l[n].Life) continue; universeStr = u.ToString(); planetStr = $"{s}:{n + 1}"; return; } }

    static void DrawStart()
    {
        worlds ??= WorldSave.List();
        Rect(0, 0, W, H, 13 / 255f, 18 / 255f, 38 / 255f, 1); double cx = W / 2.0, y = H * .07, s = S;
        Text("CUBE PLANET", cx, y, s * 4, 1, 1, 1, 1, true); y += 42 * s;
        // ---- saved worlds
        double lw = Math.Min(W - 40, 620 * s), lx = cx - lw / 2, rh = 16 * s;
        Text(worlds.Count > 0 ? "WORLDS" : "NO SAVED WORLDS YET", lx, y, s * 1.4, 1, .85f, .4f); y += 18 * s;
        if (armedDelete >= 0 && (armedT -= 1 / 60.0) < 0) armedDelete = -1;
        for (int i = 0; i < worlds.Count && i < 8; i++)
        {
            var w = worlds[i]; bool hov = In(lx, y, lw, rh);
            Rect(lx, y, lw, rh - 2 * s, 1, 1, 1, hov ? .14f : .06f);
            Text($"{w.Name}", lx + 6 * s, y + 3 * s, s * 1.2, 1, 1, 1);
            Text((w.At is { } wa ? $"UNIVERSE {wa.Universe}, {(wa.Star == Universe.Sun ? "SUN" : wa.Star)}:{wa.Planet}{(wa.Moon > 0 ? ":" + wa.Moon : "")}" : $"R {w.Radius:0}  SEED {w.Seed}") + $"  {w.LastPlayed:yyyy-MM-dd HH:mm}", lx + lw * .42, y + 4 * s, s, .65f, .75f, .85f);
            double bw = 54 * s, bx = lx + lw - 2 * bw - 8 * s;
            if (Button("PLAY", bx, y, bw, rh - 2 * s, .3f, .6f, .35f)) { OnStart?.Invoke(w); return; }
            if (Button(armedDelete == i ? "SURE?" : "DELETE", bx + bw + 4 * s, y, bw, rh - 2 * s, .6f, .25f, .25f))
            {
                if (armedDelete == i) { WorldSave.Delete(w); RefreshWorlds(); return; }
                armedDelete = i; armedT = 3;
            }
            y += rh;
        }
        y += 14 * s;
        // ---- new world
        Text("NEW WORLD", lx, y, s * 1.4, 1, .85f, .4f); y += 18 * s;
        string[] labels = { "NAME", "RADIUS", "ITS SEED", "BEGIN ON", "UNIVERSE" }, vals = { nameStr.Length > 0 ? nameStr : (field == 0 ? "" : "(automatic)"), radiusStr, seedStr, planetStr.Length > 0 || field == 3 ? planetStr : "(star 0, its best planet to live on)", universeStr }; if (Array.IndexOf(Fields, field) < 0) field = 0;
        double uy = 0; foreach (int i in Fields)
        {
            if (i == 4) uy = y; bool on = field == i; double fx = lx + 90 * s, fw = lw * .5;
            Text(labels[i], lx + 6 * s, y + 3 * s, s * 1.2, .8f, .8f, .9f);
            Rect(fx, y, fw, rh - 2 * s, 1, 1, 1, on ? .2f : .08f);
            Text(vals[i] + (on ? "_" : ""), fx + 4 * s, y + 3 * s, s * 1.2, on ? 1f : .7f, on ? 1f : .7f, 1);
            if (clicked && In(fx, y, fw, rh)) { field = i; clicked = false; }
            y += rh;
        }
        {   // what planet that is
            double px = lx + 90 * s + lw * .5 + 6 * s; if (Button("RANDOM", px, uy, 58 * s, rh - 2 * s, .3f, .4f, .6f)) NewUniverse(); if (Button("MAP", px + 62 * s, uy, 40 * s, rh - 2 * s, .3f, .5f, .35f)) { ToggleMap(); return; } if (Button("ANY PLANET", px, uy + rh, 70 * s, rh - 2 * s, .35f, .35f, .55f)) RandomPlanet(false); if (Button("WITH LIFE", px + 74 * s, uy + rh, 66 * s, rh - 2 * s, .3f, .5f, .35f)) RandomPlanet(true);
            string key = universeStr + "|" + planetStr + "|" + radiusStr + "|" + seedStr; if (pickedFor != key) { pickedFor = key; var q = PickedPlanet(out string why); pickedBad = why != null || q is { NoGround: true }; pickedStar = ""; if (q?.At is { } at) { var st = Universe.StarOf(at.Universe, at.Star); int np = Universe.Planets(at.Universe, at.Star).Count(b => !b.Little); pickedStar = $"STAR {at.Star}: {st.What}, {st.Mass:0.00} Suns, {st.Age:0.0} billion years old, {np} planets. You begin on {(q.IsMoon ? $"moon {at.Moon} of planet {at.Planet}" : $"planet {at.Planet}")}{(Universe.Habitable(q) ? ", the most like Earth" : "")}"; } pickedText = why ?? (q ?? PlanetDef.Earth(double.TryParse(radiusStr, out double er) && er >= 200 ? er : 1200, 1)).Text; if (q?.At != null && !q.IsMoon) { int moons = Universe.Moons(q).Count; pickedText += moons == 0 ? ", no moons" : moons == 1 ? ", 1 moon" : $", {moons} moons"; } }
            int cut = pickedText.Length > 84 ? pickedText.LastIndexOf(", ", 84) + 1 : 0; void Line(string t, double ly) => Text(t.Trim().ToUpperInvariant(), lx + 6 * s, ly, s, pickedBad ? 1 : .6f, pickedBad ? .5f : .85f, pickedBad ? .4f : .7f); // (two lines when it is long)
            if (pickedStar.Length > 0) { Line(pickedStar, y + 3 * s); y += 11 * s; } Line(cut > 0 ? pickedText[..cut] : pickedText, y + 3 * s); if (cut > 0) Line(pickedText[cut..], y + 13 * s);
            y += rh + (cut > 0 ? 10 * s : 0);
        }
        if (Button("CREATE", lx + 90 * s, y + 2 * s, 80 * s, rh, .3f, .5f, .8f)) { OnStart?.Invoke(null); return; }
        Text("ENERGY", lx + 180 * s, y + 6 * s, s * 1.2, .8f, .8f, .9f); for (int i = 0; i < EnergyPicks.Length; i++) { bool on = i == energyPick; if (Button(EnergyPicks[i].name, lx + (225 + 78 * i) * s, y + 2 * s, 74 * s, rh, on ? .3f : .25f, on ? .55f : .28f, on ? .35f : .33f)) energyPick = i; }
        y += rh; Text("RE-ENTRY HEAT", lx + 180 * s - TextW("RE-ENTRY HEAT", s * 1.2) + TextW("ENERGY", s * 1.2), y + 6 * s, s * 1.2, .8f, .8f, .9f); for (int i = 0; i < HeatPicks.Length; i++) { bool on = i == heatPick; if (Button(HeatPicks[i].name, lx + (225 + 78 * i) * s, y + 2 * s, 74 * s, rh, on ? .3f : .25f, on ? .55f : .28f, on ? .35f : .33f)) heatPick = i; }
        y += rh + 14 * s;
        Text("ONE NUMBER MAKES A WHOLE UNIVERSE: THE SAME NUMBER, THE SAME STARS, PLANETS AND MOONS. TAB SWITCHES FIELD, ENTER CREATES.", cx, y, s, .6f, .8f, .6f, 1, true); y += 13 * s;
        Text("BEGIN ON: NOTHING (STAR 0), A STAR (17), STAR:PLANET:MOON (0:2:1), OR EARTH, MARS, MOON... MAP: LOOK ROUND AND PICK", cx, y, s, .6f, .8f, .6f, 1, true); y += 13 * s;
        Text("ENERGY IS IN REAL WATTS: SUN AND WIND GIVE THAT MANY TIMES MORE, FACTORIES NEED THAT MANY TIMES LESS; ALL ELSE IS AS IN REALITY", cx, y, s, .6f, .8f, .6f, 1, true); y += 13 * s;
        Text("RE-ENTRY HEAT: LIFE-SIZE GIVES SHIPS THE HEAT THEY WOULD STAND IF THE PLANETS WERE NOT 21 TIMES SMALLER; HEAT SHIELDS MATTER THEN", cx, y, s, .6f, .8f, .6f, 1, true); y += 13 * s;
        Text("SAVED IN " + WorldSave.Root.ToUpperInvariant(), cx, y, s * .9, .5f, .6f, .7f, 1, true); y += 20 * s;
        string[] help = { "WASD WALK  SPACE JUMP (DOUBLE TAP = FLY)  CTRL OR DOUBLE TAP W SPRINT  SHIFT SNEAK/DOWN",
            "WHEEL OR 1-9,0 HOTBAR   LMB BREAK   RMB PLACE / USE   MMB PICK BLOCK   E INVENTORY", "V PLAYER/FREE CAMERA   F FLY   M MAP OF THE UNIVERSE",
            "ESC / TAB = SETTINGS (RENDER DISTANCE, LOD, FOV, TIME, WATER...)   F11 FULLSCREEN" };
        foreach (var l in help) { Text(l, cx, y, s * 1.0, .6f, .7f, .8f, 1, true); y += 13 * s; }
    }
    static bool Button(string label, double x, double y, double w, double h, float r, float g, float b)
    {
        bool hov = In(x, y, w, h);
        Rect(x, y, w, h, r, g, b, hov ? 1 : .7f); Text(label, x + w / 2, y + (h - GH * S) / 2, S, 1, 1, 1, 1, true);
        if (hov && clicked) { clicked = false; return true; }
        return false;
    }
}
