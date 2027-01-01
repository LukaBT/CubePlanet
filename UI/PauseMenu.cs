namespace CubePlanet;

/// <summary>
/// The menu in front of a world (Esc; Tab on foot): back to the game, the options (<see cref="OpenOptions"/>), save, leave; beside it what belongs to this world alone. In the look of the start screen (Menu.cs). The game runs on behind it.
/// </summary>
public static partial class UI
{
    public static Action OnFullscreen;
    static void DrawEsc() { MenuScale(); mnAsking = false; if (optOpen) { Rect(0, 0, W, H, .02f, .03f, .06f, .93f); DrawOptions(); } else DrawPause(); DrawSay(); clicked = false; scroll = 0; }
    static void DrawPause()
    {
        Rect(0, 0, W, H, .02f, .03f, .06f, .62f); string name = (WorldSave.CurrentName ?? "A WORLD THAT IS NOT SAVED").ToUpperInvariant(); MText(name, 64, 64, cWhite, MWide(name, 2) <= 1152 ? 2 : 1, -1, 1152); MText($"{World.Planet.Name}, {GameMode.Name}", 66, 130, mnGrey);
        double y = 182, x = 64, w = 480; bool kept = WorldSave.Current != null; void Gap(double h) => y += h + 10;
        if (MBig("BACK TO THE GAME", null, x, y, w, 70, true)) { settingsOpen = false; return; } Gap(70); if (MBig("OPTIONS", "video, sound, mouse, keys, game", x, y, w, 64)) { OpenOptions(); return; } Gap(64); if (MBig("TECH TREE AND GUIDE", "how to get to everything there is", x, y, w, 64)) { settingsOpen = false; OpenGuide(); return; } Gap(64);
        if (kept) { if (MBig("SAVE NOW", $"it also does so by itself, every {(Settings.SET.save == 1 ? "minute" : $"{Settings.SET.save:0} minutes")}", x, y, w, 64)) try { WorldSave.Save(); MenuSay("The world is saved", 3); } catch (Exception e) { MenuSay("It could not be saved: " + e.Message); } Gap(64); }
        if (OnLeave != null && MBig("LEAVE THIS WORLD", kept ? "saves it, then the start screen" : "it is not saved", x, y, w, 64)) { OnLeave(); return; }
        DrawThisWorld(604, 182);
    }
    /// <summary>What is kept with the world: how one plays it, the hour and the season, fire.</summary>
    static void DrawThisWorld(double x0, double y0)
    {
        MRect(x0, y0, 612, 366, .05f, .08f, .14f, .88f); MRect(x0, y0, 612, 2, mnBlue.R, mnBlue.G, mnBlue.B, .7f); MText("THIS WORLD", x0 + 30, y0 + 20, mnGold); double x = x0 + 30, y = y0 + 58; const double r = 76; void Tell(string t) => MText(t, x, y + 36, mnGrey, -1, -1, OptW); void Says(string n, string v) { OName(n, x, y, false); MText(v, x + OptW, y + 9, mnBlue, 0, 1, 290); }
        OName("GAME MODE", x, y, false); double bx = x + OptW; for (int i = GameMode.Names.Length - 1; i >= 0; i--) { double bw = MWide(GameMode.Names[i]) + 24; bx -= bw; if (MSmall(GameMode.Names[i], bx, y, bw, 28, mnGrey, (int)GameMode.Now == i)) GameMode.Set((GameMode.Kind)i); bx -= 5; } Tell(new[] { "BLOCKS TAKE TIME, YOU MAKE WHAT YOU NEED", "EVERYTHING IS FREE, BLOCKS BREAK AT ONCE", "FLY THROUGH EVERYTHING, ONLY LOOK" }[(int)GameMode.Now]); y += r;
        double lasts = Turning.DaySeconds; if (Orrery.AtStar || double.IsInfinity(lasts)) { Says("TIME OF DAY", Orrery.AtStar ? "NONE AT A STAR" : "ALWAYS THE SAME"); Tell(Orrery.AtStar ? "" : "ONE SIDE ALWAYS FACES THE STAR"); }
        else { double hour = Sky.LocalHour(); if (OSlide("TIME OF DAY", ref hour, 0, 23.99, .25, v => Sky.Clock(v / 24, lasts).Split(" OF")[0], x, y)) Sky.SetHour(hour); Tell("A DAY LASTS " + Turning.DayText(World.Planet)); } y += r;
        if (!Orrery.AtStar)
        {   // (on a moon its planet's year, in days of the world one is on; where a year has too few of them, a part of it)
            var (day, of) = Sky.YearDay(); V3 c = new(C.x, C.y, C.z); string season = Climate.SeasonName(c / Math.Max(1, c.Len)), label = season != null ? "TIME OF YEAR: " + season.ToUpperInvariant() : "TIME OF YEAR"; string year = "A YEAR LASTS " + Turning.YearText(Orrery.Planet);
            if (MoonPilot.V != null || TripPilot.V != null) { Says(label, of > 0 ? $"DAY {day}" : $"{Orrery.YearPart * 100:0} %"); Tell("IT CAN'T BE CHANGED WHILE A SHIP IS ON ITS WAY"); } // (the moon or planet it flies to would be somewhere else)
            else if (of > 0) { double d = day; if (OSlide(label, ref d, 1, of, 1, v => $"DAY {v:0}", x, y)) Sky.SetYearDay((int)d); Tell(year); } else { double part = Orrery.YearPart; if (OSlide(label, ref part, 0, .99, .01, v => $"{v * 100:0} %", x, y)) Sky.SetYear(part); Tell(year); } y += r;
        }
        double fire = Flames.Spreads ? 1 : 0; if (OToggle("FIRE SPREADS", ref fire, x, y)) Flames.Spreads = fire > .5; Tell(Flames.Spreads ? "IT EATS WOOD AND LEAVES" : "IT STAYS WHERE IT IS LIT");
    }
    /// <summary>For tests: the menu drawn once in a window of w x h.</summary>
    public static void PauseFrame(int w, int h) { W = w; H = h; S = Math.Max(1, (int)Math.Round(h / 600.0)); vs.Clear(); mx = my = -1; clicked = down = false; settingsOpen = true; DrawEsc(); }
}
