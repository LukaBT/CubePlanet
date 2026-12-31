using System.Diagnostics;
using Keys = OpenTK.Windowing.GraphicsLibraryFramework.Keys;

namespace CubePlanet;

/// <summary>
/// The options (README): video, mouse and camera, keys, the game. A page of the start screen, and the same one in front of the game (Esc, OPTIONS: PauseMenu.cs). In plain words, each with what it does; what counts from the next start on
/// says so. Everything is kept in settings.json.
/// </summary>
public static partial class UI
{
    public enum OptTab { Video, Sound, Mouse, Keys, Game }
    public static OptTab OptAt; static bool optOpen; static Keybinds.Where optKeys; static Keybinds.Act optAsk; static string optDrag; static long optSure;
    static readonly string[] optNames = { "VIDEO", "SOUND", "MOUSE AND CAMERA", "KEYS", "GAME" };
    /// <summary>The options in front of the game.</summary>
    public static void OpenOptions() { optOpen = true; settingsOpen = true; optAsk = null; }
    public static bool OptionsOpen => optOpen;

    static void DrawOptions()
    {
        if (startScreen) DrawSpace(null, 0, 0, 1); if (optAsk == null && MSmall("< BACK", 64, 40, 104, 34, mnBlue)) { if (startScreen) MenuBack(); else optOpen = false; return; } MText("OPTIONS", 190, 46, cWhite, 1);
        for (int i = 0; i < 5; i++) if (MSmall(optNames[i], 64 + i * 232, 92, 224, 40, mnGrey, (int)OptAt == i)) { OptAt = (OptTab)i; optAsk = null; } if (!down) optDrag = null;
        switch (OptAt) { case OptTab.Video: OptVideo(); break; case OptTab.Sound: OptSound(); break; case OptTab.Mouse: OptMouse(); break; case OptTab.Keys: OptKeys(); break; default: OptGame(); break; }
    }

    // ---------- the rows: a name, what it is set to
    const double OptL = 64, OptR = 664, OptW = 552;
    static void OName(string t, double x, double y, bool lit) => MText(t, x, y + 9, lit ? cWhite : new Col(.8f, .86f, .93f), 0, -1, 262);
    static bool OToggle(string name, ref double v, double x, double y, double w = OptW)
    {
        bool on = v > .5, hov = MIn(x - 8, y, w + 8, 32); if (hov) MRect(x - 8, y, w + 8, 32, 1, 1, 1, .05f); OName(name, x, y, hov); double bx = x + w - 84; if (on) MRect(bx, y + 3, 84, 26, .13f, .42f, .3f, 1); else MRect(bx, y + 3, 84, 26, .14f, .18f, .26f, 1); MRect(on ? bx + 60 : bx + 4, y + 7, 20, 18, on ? .6f : .5f, on ? 1 : .55f, on ? .7f : .62f, 1); MText(on ? "ON" : "OFF", on ? bx + 12 : bx + 34, y + 9, on ? cWhite : mnGrey);
        if (FcPress != null && FcPress == name) { FcPress = null; hov = clicked = true; } if (!hov || !clicked) return false; clicked = false; Sounds.Ui("click"); v = on ? 0 : 1; return true;
    }
    static bool OSlide(string name, ref double v, double from, double to, double step, Func<double, string> say, double x, double y, double w = OptW)
    {
        bool hov = MIn(x - 8, y, w + 8, 32), mine = optDrag == name; if (hov || mine) MRect(x - 8, y, w + 8, 32, 1, 1, 1, .05f); OName(name, x, y, hov || mine); double sx = x + 270, sw = w - 270 - 116, at = Math.Clamp((v - from) / (to - from), 0, 1);
        MRect(sx, y + 14, sw, 5, 1, 1, 1, .14f); MRect(sx, y + 14, sw * at, 5, mnBlue.R, mnBlue.G, mnBlue.B, 1); MRect(sx + sw * at - 5, y + 6, 10, 21, .95f, .97f, 1, 1); MText(say(v), x + w, y + 9, mnBlue, 0, 1);
        if (clicked && MIn(sx - 10, y, sw + 20, 32)) { clicked = false; optDrag = name; mine = true; } if (!mine) return false; double t = Math.Clamp(((mx - mox) / mk - sx) / sw, 0, 1), n = Math.Clamp(from + Math.Round(t * (to - from) / step) * step, from, to); if (Math.Abs(n - v) < 1e-9) return false; v = n; return true;
    }
    /// <summary>One of a few: which was picked now (-1: none).</summary>
    static int OPick(string name, string[] of, int now, double x, double y, double w = OptW)
    {
        bool hov = MIn(x - 8, y, w + 8, 32); if (hov) MRect(x - 8, y, w + 8, 32, 1, 1, 1, .05f); OName(name, x, y, hov); double all = w - 252, one = all / of.Length; int got = -1; for (int i = 0; i < of.Length; i++) if (MSmall(of[i], x + 252 + i * one, y + 2, one - 4, 28, mnGrey, i == now)) got = i; return got;
    }

    static void OptVideo()
    {
        var s = Settings.SET; double y = 148; const double r = 35; int p = OPick("QUALITY", Settings.PresetNames.Select(q => q == "MEDIUM" ? "MID" : q).ToArray(), s.Preset(), OptL, y); if (p >= 0) s.ApplyPreset(p);
        double full = s.full; if (OToggle("FULL SCREEN", ref full, OptL, y += r)) OnFullscreen?.Invoke(); OToggle("VSYNC", ref s.vsync, OptL, y += r);
        double[] caps = { 0, 60, 120, 144, 240 }; int c = OPick("FRAMES A SECOND", new[] { "ALL", "60", "120", "144", "240" }, Array.IndexOf(caps, s.fpscap), OptL, y += r); if (c >= 0) s.fpscap = caps[c];
        OSlide("SHARPNESS", ref s.rscale, .3, 1, .05, v => $"{v * 100:0} %", OptL, y += r); OSlide("BLOCKS SEEN TO", ref s.rd, 2, 12, 1, v => $"{v * 32:0} M", OptL, y += r); OToggle("LAND BEYOND THAT", ref s.lodOn, OptL, y += r); OSlide("ITS DETAIL", ref s.lod, .3, 3, .1, v => $"{v.ToString("0.0", IC)} X", OptL, y += r);
        OToggle("FINER NEAR THE GROUND", ref s.lodnear, OptL, y += r); OSlide("PLANTS SEEN TO", ref s.plantdist, 0, 384, 16, v => v < 1 ? "ALL" : $"{v:0} M", OptL, y += r); OSlide("FOG", ref s.fog, 0, 2, .1, v => v < .05 ? "NONE" : $"{v * 100:0} %", OptL, y += r); OSlide("WAVES", ref s.wvA, 0, 2.5, .05, v => v < .03 ? "NONE" : $"{v * 100:0} %", OptL, y += r);
        OSlide("SIMPLER LAND PAST", ref s.lodmesh, 0, 384, 16, v => v < 1 ? "OFF" : $"{v:0} M", OptL, y += r); OToggle("SKIP DARK CAVES", ref s.darkcull, OptL, y += r);
        y = 148; p = OPick("SHADOWS", new[] { "OFF", "NEAR", "MORE", "FAR" }, (int)s.shadows, OptR, y); if (p >= 0) s.shadows = p; OSlide("SHADOWS REDRAWN", ref s.shInt, 0, 2, .05, v => v < .03 ? "ALWAYS" : $"{v.ToString("0.00", IC)} S", OptR, y += r); p = OPick("CLOUDS", new[] { "OFF", "LOW", "HIGH", "BEST" }, (int)s.clouds, OptR, y += r); if (p >= 0) s.clouds = p;
        double[] ms = { 0, 2, 4, 8 }; p = OPick("SMOOTH EDGES *", new[] { "OFF", "2X", "4X", "8X" }, Array.IndexOf(ms, s.msaa), OptR, y += r); if (p >= 0) s.msaa = ms[p]; OToggle("SOFTER EDGES", ref s.fxaa, OptR, y += r); OToggle("GLOW", ref s.bloom, OptR, y += r); OToggle("SUN RAYS", ref s.godrays, OptR, y += r); OToggle("REFLECTIONS ON WATER", ref s.ssr, OptR, y += r);
        OToggle("DARKER CORNERS", ref s.ao, OptR, y += r); OToggle("CLEAR TEXTURES FAR", ref s.aniso, OptR, y += r); OToggle("BEST EFFECTS (SLOW)", ref s.fullfx, OptR, y += r); OToggle("SKIP HIDDEN SIDES", ref s.facecull, OptR, y += r); OToggle("JOIN FAR BLOCKS", ref s.mergefar, OptR, y += r); p = OPick("GRAPHICS *", new[] { "VULKAN", "DIRECTX 11" }, s.renderer > .5 ? 1 : 0, OptR, y += r); if (p >= 0) s.renderer = p;
        MText("* FROM THE NEXT START OF THE GAME ON", OptR, 664, mnGold);
    }
    static double tryScroll;
    /// <summary>How loud each kind of sound is, and all of them to listen to.</summary>
    static void OptSound()
    {
        var s = Settings.SET; double y = 152; const double r = 44; static string Loud(double v) => v < .005 ? "OFF" : $"{v * 100:0} %";
        OSlide("ALL SOUND", ref s.volAll, 0, 1, .05, Loud, OptL, y); OSlide("SHIPS AND CARS", ref s.volShips, 0, 1, .05, Loud, OptL, y += r + 10); OSlide("WEATHER, SEA, FIRE", ref s.volWorld, 0, 1, .05, Loud, OptL, y += r); OSlide("MACHINES", ref s.volMachines, 0, 1, .05, Loud, OptL, y += r); OSlide("STEPS AND BLOCKS", ref s.volBlocks, 0, 1, .05, Loud, OptL, y += r); OSlide("CLICKS", ref s.volScreen, 0, 1, .05, Loud, OptL, y += r);
        OToggle("HEARD IN BACKGROUND", ref s.volAway, OptL, y += r + 10); MText("OFF: QUIET WHILE ANOTHER WINDOW IS IN FRONT", OptL, y + 36, mnGrey, -1); if (!SoundOut.Works) MText("NO LOUDSPEAKER WAS FOUND", OptL, y + 70, mnGold);
        // every sound, to click on
        MText("CLICK ONE TO HEAR IT", OptR, 160, mnGrey); var l = GameAssets.SoundReg.All.OrderBy(d => d.Group).ThenBy(d => d.IdName).ToList(); const int cols = 3, rows = 13; const double rh = 36, cw = OptW / cols; int all = (l.Count + cols - 1) / cols; if (scroll != 0 && MIn(OptR, 180, OptW, rows * rh)) { tryScroll = Math.Clamp(tryScroll - scroll, 0, Math.Max(0, all - rows)); scroll = 0; }
        for (int i = (int)tryScroll * cols; i < Math.Min(l.Count, ((int)tryScroll + rows) * cols); i++) { var d = l[i]; int k = i - (int)tryScroll * cols; Col c = d.Group switch { SoundGroup.Ships => mnBlue, SoundGroup.World => mnGreen, SoundGroup.Machines => mnGold, _ => mnGrey }; double x = OptR + k % cols * cw, y1 = 186 + k / cols * rh; bool hov = MIn(x, y1, cw - 6, rh - 6); if (hov) { MRect(OptL, 634, OptR + OptW - OptL, 44, .05f, .08f, .13f, .95f); MText(d.About.ToUpperInvariant(), OptL + 10, 649, cWhite, -1, -1, OptR + OptW - OptL - 20); } if (hov && clicked) { clicked = false; Sounds.Try(d); } MRect(x, y1, cw - 6, rh - 6, .12f + c.R * .1f, .16f + c.G * .08f, .22f + c.B * .1f, hov ? 1 : .75f); MText(d.IdName.Replace('_', ' ').ToUpperInvariant(), x + (cw - 6) / 2, y1 + 9, hov ? cWhite : c, -1, 0, cw - 12); }
        if (all > rows) { double h = rows * rh - 6, part = h * rows / all; MRect(OptR + OptW + 4, 186, 4, h, 1, 1, 1, .08f); MRect(OptR + OptW + 4, 186 + (h - part) * tryScroll / (all - rows), 4, part, mnBlue.R, mnBlue.G, mnBlue.B, .8f); }
    }
    static void OptMouse()
    {
        var s = Settings.SET; double y = 164; const double r = 78, w = 760; void Tell(string t) => MText(t, OptL, y + 36, mnGrey, -1);
        OSlide("MOUSE SPEED", ref s.sens, .2, 3, .1, v => $"{v.ToString("0.0", IC)} X", OptL, y, w); Tell("HOW FAR YOU TURN WHEN YOU MOVE THE MOUSE"); y += r; OToggle("UP IS DOWN", ref s.inverty, OptL, y, w); Tell("MOUSE FORWARD LOOKS DOWN, AS IN A PLANE"); y += r;
        OSlide("FIELD OF VIEW", ref s.fov, 50, 110, 1, v => $"{v:0}", OptL, y, w); Tell("HOW MUCH YOU SEE AT ONCE: MORE LOOKS FASTER AND FARTHER AWAY"); y += r; OSlide("FLYING SPEED", ref s.fly, 5, 300, 5, v => $"{v:0} M/S", OptL, y, w); Tell("WHEN YOU FLY YOURSELF OR WITH THE FREE CAMERA"); y += r;
        OToggle("VIEW TURNS WITH SHIP", ref s.camship, OptL, y, w); Tell("OFF: SEEN FROM OUTSIDE, THE PLANET STAYS DOWN");
    }
    static void OptKeys()
    {
        (string t, Keybinds.Where w)[] kinds = { ("ON FOOT", Keybinds.Where.Foot), ("IN A SHIP", Keybinds.Where.Ship), ("ALWAYS", Keybinds.Where.Always) }; for (int i = 0; i < 3; i++) if (MSmall(kinds[i].t, 64 + i * 190, 146, 180, 32, mnGrey, optKeys == kinds[i].w)) { optKeys = kinds[i].w; optAsk = null; }
        if (Settings.SET.keys is { Count: > 0 } && MSmall("ALL AS THEY WERE", 986, 146, 230, 32, mnRed)) { Keybinds.Reset(); optAsk = null; }
        var l = Keybinds.All.Where(a => a.In == optKeys).ToList(); int half = Math.Max(8, (l.Count + 1) / 2);
        for (int i = 0; i < l.Count; i++)
        {
            var a = l[i]; double x = i < half ? OptL : OptR, y = 190 + (i < half ? i : i - half) * 34; bool ask = optAsk == a, hov = MIn(x - 8, y, OptW + 8, 31), own = Keybinds.Changed(a); if (hov || ask) MRect(x - 8, y, OptW + 8, 32, 1, 1, 1, .05f); MText(a.Name, x, y + 9, hov || ask ? cWhite : new Col(.8f, .86f, .93f), 0, -1, 350);
            string t = ask ? "PRESS A KEY" : Keybinds.Name(Keybinds.Of(a)); double bx = x + OptW - 184; if (ask) MRect(bx, y + 2, 184, 28, .5f, .38f, .1f, 1); else MRect(bx, y + 2, 184, 28, .12f, .18f, .28f, 1); MText(t, bx + 92, y + 9, ask || own ? mnGold : cWhite, 0, 0, 178);
            if (FcPress != null && FcPress.Equals(a.Name, StringComparison.OrdinalIgnoreCase)) { FcPress = null; hov = clicked = true; } if (hov && clicked) { clicked = false; optAsk = ask ? null : a; }
        }
        if (optAsk != null) { MText("PRESS THE KEY FOR \"IT\", OR ESC TO LEAVE IT AS IT IS".Replace("\"IT\"", optAsk.Name), OptL, 676, mnGold); clicked = false; } else MText("CLICK ONE TO CHANGE IT. MOUSE: LEFT BREAKS, RIGHT PLACES, MIDDLE TAKES THE SAME. 1 TO 0: YOUR HAND", OptL, 676, mnGrey);
    }
    static void OptGame()
    {
        var s = Settings.SET; double y = 164; const double r = 68, w = 760; void Tell(string t) => MText(t, OptL, y + 36, mnGrey, -1); double[] mins = { 1, 2, 5, 10 };
        int p = OPick("SAVE BY ITSELF", new[] { "1 MIN", "2 MIN", "5 MIN", "10 MIN" }, Array.IndexOf(mins, s.save), OptL, y, w); if (p >= 0) s.save = mins[p]; Tell("HOW OFTEN. IT ALSO SAVES WHEN YOU LEAVE A WORLD OR CLOSE THE GAME"); y += r; OToggle("ANIMALS", ref s.animals, OptL, y, w); Tell("NEW ONES COME BY THEMSELVES WHERE THERE IS LIFE"); y += r;
        OToggle("REAL FALLING", ref s.realgrav, OptL, y, w); Tell("OFF: YOU FALL AND JUMP FASTER, AS IN OTHER GAMES. SHIPS ARE ALWAYS REAL"); y += r; OSlide("FARMS GROW", ref s.tick, 1, 50, 1, v => v < 1.5 ? "AS USUAL" : $"{v:0} TIMES", OptL, y, w); Tell("HOW FAST PLANTS, SOIL AND TREES GO ON"); y += r; { double m = s.day / 60; if (OSlide("AN ANIMAL'S DAY", ref m, 1, 30, .5, v => $"{v.ToString("0.#", IC)} MIN", OptL, y, w)) s.day = m * 60; } Tell("HOW SOON THEY ARE HUNGRY AND THIRSTY; ALSO THE DAY OF LAMPS IN RING STATIONS"); y += r + 6;
        if (MSmall("OPEN THE FOLDER WITH YOUR WORLDS", OptL, y, 440, 40, mnBlue)) try { Directory.CreateDirectory(WorldSave.Root); Process.Start(new ProcessStartInfo(WorldSave.Root) { UseShellExecute = true }); } catch (Exception e) { MenuSay("It could not be opened: " + e.Message); }
        bool sure = Environment.TickCount64 < optSure; if (MSmall(sure ? "SURE? CLICK AGAIN" : "ALL OPTIONS AS AT THE START", OptL, y + 52, 440, 40, mnRed)) { if (!sure) optSure = Environment.TickCount64 + 5000; else { optSure = 0; double full = s.full; Settings.SET = new Settings { ver = s.ver, full = full }; MenuSay("All options and keys are as they were at the start", 5); } }
    }

    /// <summary>A key while the options are up: the one asked for, or Esc out of them. True: it was theirs.</summary>
    public static bool OptKey(Keys k)
    {
        bool up = optOpen && settingsOpen || startScreen && !mapOpen && MenuPage == Page.Options; if (!up) return false; if (optAsk is { } a)
        {
            if (k == Keys.Escape) { optAsk = null; return true; } if (!Keybinds.Allowed(k)) { MenuSay($"{Keybinds.Name(k)} cannot be used for that", 4); return true; } string moved = Keybinds.Set(a, k); optAsk = null; if (moved != null) MenuSay($"{Keybinds.Name(k)} was taken. Now: {moved}", 7); return true;
        }
        if (k == Keys.Escape && !startScreen) { optOpen = false; return true; } return !startScreen;
    }
    /// <summary>Is something being typed on the start screen (a key's own meaning does not count then)?</summary>
    public static bool MenuTyping => MenuPage is Page.Worlds or Page.New;
}
