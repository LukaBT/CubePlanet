using Keys = OpenTK.Windowing.GraphicsLibraryFramework.Keys;

namespace CubePlanet;

/// <summary>
/// The page of a structure scanner, a builder, or a vessel one sits in (<see cref="ScannerBehavior"/>, <see cref="BuilderBehavior"/>, the flight computer's SAVE THIS VESSEL): on the left of the screen, the world with the box or the blue light of
/// what will stand there beside it. NEW saves one; STRUCTURES lists all that are saved, each with its picture, how big and heavy it is and everything it is made of; BUILD sets where it goes and begins.
/// </summary>
public static partial class UI
{
    public static bool structOpen; static BlockPos stAt; static Vessel stShip; static int stTab; static string stName = "", stSel, stAsk, stSaid; static bool stTyping; static double stTop, stPartsTop; static long stAskT; static Blueprint stLook; static long stLookT; static long stBig; static string stLookNo;
    const double StW = 620;
    static BlockEntity StEnt => stShip != null ? null : BlockStates.Entity(stAt); static bool StScan => StEnt is { } e && BEH[e.BlockId] is ScannerBehavior; static bool StBuild => StEnt is { } e && BEH[e.BlockId] is BuilderBehavior;

    public static void OpenStructures(BlockPos p) { stAt = p; stShip = null; Open(); stTab = StBuild && StEnt.Text.Length > 0 ? 2 : StBuild ? 1 : 0; if (StBuild && StEnt.Text.Length > 0) stSel = StEnt.Text; }
    /// <summary>To save the vessel one sits in.</summary>
    public static void OpenStructures(Vessel v) { stShip = v; stAt = default; CloseFlightComputer(); Open(); stTab = 0; stName = Blueprint.Clean(v.Name); }
    static void Open() { CloseScreen(); settingsOpen = false; structOpen = true; stTyping = false; stAsk = stSaid = null; stLook = null; stLookT = 0; stTop = stPartsTop = 0; if (stName.Length == 0) stName = Fresh("House"); if (stShip == null) Hologram.Open = stAt; }
    static string Fresh(string n) { string s = n; for (int i = 2; Blueprint.Find(s) != null; i++) s = $"{n} {i}"; return s; }
    public static void CloseStructures() { structOpen = false; stTyping = false; Hologram.Open = null; Hologram.Side = -1; stShip = null; }
    public static void StructChar(char c) { c = char.ToUpperInvariant(c); if (stTyping && stName.Length < 32 && FONT.ContainsKey(c) && (stName.Length > 0 || c != ' ')) stName += stName.Length == 0 || stName[^1] == ' ' ? c : char.ToLowerInvariant(c); }
    /// <summary>The keys while it is open. True: it was for the page.</summary>
    public static bool StructKey(Keys raw, Keys key)
    {
        if (!structOpen) return false; if (raw == Keys.Backspace) { if (stTyping && stName.Length > 0) stName = stName[..^1]; return true; } if (raw is Keys.Enter or Keys.KeyPadEnter) { stTyping = false; return true; } if (raw == Keys.Escape) { if (stTyping) stTyping = false; else CloseStructures(); return true; } if (!stTyping && key == Keys.E) CloseStructures(); return key != Keys.F11;
    }
    /// <summary>A page that stands over everything and has the keys.</summary>
    public static bool PageOpen => guideOpen || structOpen;

    static string Size(Blueprint b) => $"{b.W} X {b.H} X {b.L} M"; static string Cube(Blueprint b) => $"{b.M3:N0} M3"; static string Heavy(Blueprint b) => CubePlanet.Mass.Text(b.Kg).ToUpperInvariant();
    /// <summary>A button one has to click twice.</summary>
    static bool StSure(string t, double x, double y, double w, double h, Col c) { bool asking = stAsk == t && Environment.TickCount64 < stAskT; if (!MSmall(asking ? "SURE? AGAIN" : t, x, y, w, h, c)) return false; if (asking) { stAsk = null; return true; } stAsk = t; stAskT = Environment.TickCount64 + 3000; return false; }
    /// <summary>A number with - and + beside it (Shift: ten at once; the wheel too). Over it: over.</summary>
    static bool StStep(string label, string shown, double x, double y, double w, out int by)
    {
        by = 0; bool over = MIn(x, y, w, 30); MRect(x, y, w, 30, .09f, .14f, .22f, over ? .95f : .6f); MText(label, x + 10, y + 8, mnGrey, 0, -1, w - 160); double n = w - 146; if (MSmall("-", x + n, y + 2, 34, 26, mnBlue)) by = -1; MText(shown, x + n + 73, y + 8, cWhite, 0, 0); if (MSmall("+", x + n + 112, y + 2, 34, 26, mnBlue)) by = 1; if (over && scroll != 0) { by = Math.Sign(scroll); scroll = 0; } if (shift) by *= 10; return over;
    }

    static void DrawStructures()
    {
        if (stShip == null && StEnt == null || stShip != null && (!Vessels.All.Contains(stShip) || Pilot.V != stShip)) { CloseStructures(); return; } MenuScale(); mnAsking = false; mnConfirm = null; Hologram.Side = -1; double l = GL + 12, t = GT + 12, h = GH2 - 24; MRect(l, t, StW, h, .03f, .05f, .09f, .94f); MRect(l, t, StW, 3, mnBlue.R, mnBlue.G, mnBlue.B, .9f);
        MText(stShip != null ? "SAVE THIS VESSEL" : DEFS[StEnt.BlockId].Name.ToUpperInvariant(), l + 16, t + 16, cWhite, 1); if (MSmall("CLOSE", l + StW - 96, t + 12, 84, 30, mnBlue)) { CloseStructures(); return; }
        double y = t + 54, x = l + 16; var tabs = StBuild ? new[] { (1, "STRUCTURES"), (2, "BUILD") } : new[] { (0, "NEW"), (1, "STRUCTURES") }; foreach (var (k, n) in tabs) { double w = MWide(n) + 34; if (MSmall(n, x, y, w, 30, mnGrey, stTab == k)) { stTab = k; stSaid = null; stTyping = false; } x += w + 6; }
        bool was = clicked; y += 42; double foot = t + h - 12; switch (stTab) { case 0: if (stShip != null) StNewShip(l + 16, y, StW - 32, foot); else StNew(l + 16, y, StW - 32, foot); break; case 1: StList(l + 16, y, StW - 32, foot); break; default: StPlace(l + 16, y, StW - 32, foot); break; }
        if (clicked) stTyping = false; clicked = rclicked = false; scroll = 0;
    }

    // ---------- saving ----------
    static void StNameRow(double x, double y, double w) { MText("ITS NAME", x, y, mnGrey); MField(null, stName, "type a name", stTyping, x, y + 20, w, () => stTyping = true); }
    /// <summary>What would be saved, in a few lines; the button.</summary>
    static void StSave(double x, double y, double w, Blueprint b, string no, Func<(Blueprint, string)> take)
    {
        MRect(x, y, w, 64, .09f, .14f, .22f, .7f); if (b == null) MText((no ?? "").ToUpperInvariant(), x + 12, y + 24, no != null && no.EndsWith("...") ? mnGrey : mnRed, 0, -1, w - 20); else { MText($"{b.Blocks:N0} BLOCKS, {Heavy(b)}", x + 12, y + 12, cWhite); MText($"{Size(b)}, {Cube(b)}", x + 12, y + 36, mnGrey); }
        bool over = Blueprint.Find(Blueprint.Clean(stName)) != null, named = Blueprint.Clean(stName).Length > 0; y += 74; if (b != null && named) { if (over ? StSure("SAVE OVER THE OLD ONE", x, y, w, 40, mnGold) : MSmall("SAVE IT", x, y, w, 40, mnGreen)) { stTyping = false; var (one, why) = take(); if (one == null) stSaid = why.ToUpperInvariant(); else try { one.Save(); stSel = one.Name; stSaid = null; stTab = 1; stPartsTop = 0; Sounds.Play("built", stShip != null ? stShip.ToWorld(stShip.CoM) : stAt.Center); stName = ""; if (stShip == null) stName = Fresh(one.Name); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { stSaid = "IT COULD NOT BE SAVED: " + e.Message.ToUpperInvariant(); } } }
        y += 50; foreach (string s in Wrap(stSaid ?? "ITS BLOCKS AND WHAT IS SET ON THEM ARE SAVED. WHAT IS IN CHESTS, TANKS AND BATTERIES IS NOT.", (int)(w * mk / (GW * mF)))) { MText(s, x, y, stSaid != null ? mnRed : mnGrey); y += 18; }
    }
    static void StNewShip(double x, double y, double w, double foot)
    {
        StNameRow(x, y, w); if (stLook == null && stLookNo == null || Environment.TickCount64 - stLookT > 3000) { stLookT = Environment.TickCount64; stLook = Blueprint.Of("-", stShip, out stLookNo); } StSave(x, y + 74, w, stLook, stLookNo, () => (Blueprint.Of(Blueprint.Clean(stName), stShip, out string why), why));
    }
    /// <summary>Is its light in the world seen all the time, or only with its page open?</summary>
    static void StOutline(BlockEntity e, double x, double y, double w) { bool on = e.Num("show") > .5; MText("OUTLINE", x, y + 8, mnGrey); double bw = (w - 100) / 2; if (MSmall("ALWAYS SEEN", x + 90, y, bw, 30, mnGrey, on)) e.SetNum("show", 1); if (MSmall("ONLY WITH THIS PAGE", x + 100 + bw, y, bw, 30, mnGrey, !on)) e.SetNum("show", 0); }
    static readonly (int x, int z)[] StWays = { (0, -1), (1, 0), (0, 1), (-1, 0) };
    static void StNew(double x, double y, double w, double foot)
    {
        var e = StEnt; StNameRow(x, y, w); y += 68; if (MSmall(e.Pos.V != 0 ? "THE WHOLE SHIP" : "FIT THE BOX TO THE BUILDING", x, y, w, 36, mnBlue)) { stSaid = ScannerBehavior.Fit(e) ? null : "NOTHING BUILT STANDS NEAR IT: PUT THE SCANNER AGAINST THE BUILDING"; stLook = null; } y += 48;
        // how far the box reaches: as one sees it, looking at it now
        V3 look = Camera.C.f; var (ax, _, az) = e.Pos.Axes(); double a = M.Dot(look, ax), c = M.Dot(look, az); int front = Math.Abs(a) > Math.Abs(c) ? a > 0 ? 1 : 3 : c > 0 ? 2 : 0; int Face(int q) { var (fx, fz) = StWays[(front + q) & 3]; return fx > 0 ? 0 : fx < 0 ? 1 : fz > 0 ? 4 : 5; }
        MText("HOW FAR THE BOX REACHES (SHIFT: 10 AT ONCE)", x, y, mnGrey); y += 22; double half = (w - 10) / 2; var sides = new[] { ("AWAY", Face(0)), ("TOWARD YOU", Face(2)), ("LEFT", Face(3)), ("RIGHT", Face(1)), ("UP", 2), ("DOWN", 3) };
        for (int i = 0; i < 6; i++) { var (n, f) = sides[i]; if (StStep(n, ScannerBehavior.Reach(e, f).ToString(), x + (i & 1) * (half + 10), y + i / 2 * 36, half, out int by)) Hologram.Side = f; if (by != 0) { ScannerBehavior.Reach(e, f, ScannerBehavior.Reach(e, f) + by); stLook = null; stLookT = 0; } } y += 118;
        StOutline(e, x, y, w); y += 38; bool all = e.Num("all") > .5; if (e.Pos.V != 0) y -= 44; else if (MSmall("ONLY WHAT WAS BUILT", x, y, half, 30, mnGrey, !all) && all) { e.SetNum("all", 0); stLook = null; stLookT = 0; } if (e.Pos.V == 0 && MSmall("THE GROUND IN IT TOO", x + half + 10, y, half, 30, mnGrey, all) && !all) { e.SetNum("all", 1); stLook = null; stLookT = 0; } y += 44;
        var b = ScannerBehavior.Box(e); long big = (long)(b.x1 - b.x0 + 1) * (b.y1 - b.y0 + 1) * (b.z1 - b.z0 + 1); if (stLookT == 0 && big > 150000) { stLookT = -1; stBig = Environment.TickCount64 + 700; stLookNo = "LOOKING ..."; } // (a big box is looked through once one has stopped setting it)
        if (stLookT == 0 || stLookT < 0 && Environment.TickCount64 > stBig || stLookT > 0 && big <= 150000 && Environment.TickCount64 - stLookT > 2000) { stLookT = Environment.TickCount64; stLook = ScannerBehavior.Take(e, "-", out stLookNo); } StSave(x, y, w, stLook, stLookNo, () => (ScannerBehavior.Take(e, Blueprint.Clean(stName), out string why), why));
    }

    // ---------- all that are saved ----------
    /// <summary>At a builder that is not at work the one picked in the list is what it would build: one sees it in the world at once.</summary>
    static void StPick() { if (!StBuild || StEnt is not { } e || e.Num("build") > .5 || BuilderBehavior.ShipOf(e) != null) return; BuilderBehavior.Choose(e, stSel); }
    static void StList(double x, double y, double w, double foot)
    {
        var all = Blueprint.All; if (all.Count == 0) { MText("NOTHING IS SAVED YET", x + w / 2, y + 60, mnGrey, 0, 0); foreach (var (s, i) in new[] { "A STRUCTURE SCANNER SAVES A BUILDING, OR A PART OF THE SHIP IT IS ON.", "A VESSEL IS SAVED FROM ITS SEAT: TAB, SAVE THIS VESSEL." }.Select((s, i) => (s, i))) MText(s, x + w / 2, y + 90 + i * 20, mnGrey, 0, 0); return; } if (Blueprint.Find(stSel ?? "") == null) { stSel = all[0].Name; StPick(); }
        const double LW = 218, Row = 62; double view = foot - y, most = Math.Max(0, all.Count * Row - view); if (MIn(x, y, LW, view) && scroll != 0) { stTop -= scroll * Row; scroll = 0; } stTop = Math.Clamp(stTop, 0, most); int first = (int)Math.Round(stTop / Row); for (int i = first; i < all.Count && (i - first + 1) * Row <= view + 1; i++)
        {
            var b = all[i]; double ry = y + (i - first) * Row; bool on = b.Name == stSel, hov = MIn(x, ry, LW, Row - 4); MRect(x, ry, LW, Row - 4, on ? .13f : .08f, on ? .36f : .12f, on ? .58f : .2f, on ? .95f : hov ? 1 : .7f); MText(b.Name.ToUpperInvariant(), x + 10, ry + 7, cWhite, 0, -1, LW - 16); MText($"{Cube(b)}, {Heavy(b)}", x + 10, ry + 25, on ? new Col(.8f, .9f, 1) : mnGrey, 0, -1, LW - 16); MText(b.Kind, x + 10, ry + 42, b.Ship ? mnGold : mnGreen, -1);
            if (MClick(x, ry, LW, Row - 4)) { stSel = b.Name; stPartsTop = 0; StPick(); }
        }
        if (most > 0) { double bh = Math.Max(24, view * view / (all.Count * Row)); MRect(x + LW + 3, y, 4, view, 1, 1, 1, .08f); MRect(x + LW + 3, y + (view - bh) * stTop / most, 4, bh, mnBlue.R, mnBlue.G, mnBlue.B, .7f); }
        double rx = x + LW + 16, rw = w - LW - 16; if (Blueprint.Whole(stSel) is not { } s0) { MText("ITS FILE IS DAMAGED", rx, y + 20, mnRed); if (StSure("DELETE", rx, y + 50, rw, 30, mnRed)) Blueprint.Find(stSel)?.Delete(); return; }
        MText(s0.Name.ToUpperInvariant(), rx, y, cWhite, 0, -1, rw); double ph = 168; MRect(rx, y + 20, rw, ph, .05f, .09f, .16f, 1); StPicture(s0, rx + 4, y + 24, rw - 8, ph - 8); double ty = y + 20 + ph + 10; void Fact(string k, string v) { MText(k, rx, ty, mnGrey); MText(v, rx + rw, ty, cWhite, 0, 1); ty += 19; } Fact("KIND", s0.Part ? s0.Kind : (s0.Ready ? "READY-MADE " : "YOUR OWN ") + s0.Kind); Fact("SIZE", Size(s0)); Fact("TAKES UP", Cube(s0)); Fact("WEIGHS", Heavy(s0)); Fact("BLOCKS", $"{s0.Blocks:N0}"); ty += 6;
        double low = foot - (StBuild ? 84 : 42); StParts(s0, rx, ty, rw, low - ty - 8); if (StBuild) { if (MSmall("BUILD THIS ONE", rx, low, rw, 38, mnGreen)) { BuilderBehavior.Choose(StEnt, s0.Name); stTab = 2; stSaid = null; return; } low += 44; } if (!s0.Ready && StSure("DELETE IT", rx, low, rw, 30, mnRed)) { s0.Delete(); Blueprint.Find(stSel)?.Delete(); stSel = null; }
    }
    /// <summary>Every thing it is made of, and how many; at a builder how many of them are there.</summary>
    static void StParts(Blueprint b, double x, double y, double w, double h)
    {
        var l = b.Parts(); var has = StBuild && !BuilderBehavior.Free(StEnt) ? StHas() : null; MText($"MADE OF {l.Count} THINGS", x, y, mnGold); if (has != null) MText("HAS / NEEDS", x + w, y, mnGrey, 0, 1); y += 20; h -= 20; const double Row = 26; double most = Math.Max(0, l.Count * Row - h); if (MIn(x, y, w, h) && scroll != 0) { stPartsTop -= scroll * Row * 2; scroll = 0; } stPartsTop = Math.Clamp(stPartsTop, 0, most); int first = (int)Math.Ceiling(stPartsTop / Row - .01);
        for (int i = first; i < l.Count && (i - first + 1) * Row <= h + .5; i++) { var (item, n) = l[i]; double ry = y + (i - first) * Row; MRect(x, ry, w - 8, Row - 2, .09f, .14f, .22f, .55f); MIcon(item, x + 3, ry + 1, 22); string c = n.ToString("N0"); Col k = cWhite; if (has != null) { int g = has.GetValueOrDefault(item); c = $"{Math.Min(g, n):N0} / {c}"; k = g >= n ? mnGreen : g > 0 ? mnGold : mnRed; } MText(c, x + w - 14, ry + 6, k, 0, 1); MText(NameOf(item), x + 32, ry + 6, new Col(.85f, .9f, .97f), 0, -1, w - 56 - MWide(c)); if (MIn(x, ry, w - 8, Row - 2)) hotItem = item; }
        if (most > 0) { double bh = Math.Max(20, h * h / (l.Count * Row)); MRect(x + w - 5, y, 4, h, 1, 1, 1, .08f); MRect(x + w - 5, y + (h - bh) * stPartsTop / most, 4, bh, mnBlue.R, mnBlue.G, mnBlue.B, .7f); }
    }
    static Dictionary<int, int> stHas; static long stHasT; static Dictionary<int, int> StHas() { if (stHas == null || Environment.TickCount64 - stHasT > 500) { stHasT = Environment.TickCount64; stHas = BuilderBehavior.Has(StEnt); } return stHas; }

    // ---------- its picture ----------
    static readonly Dictionary<string, (Blueprint of, (int item, double x, double y, double s)[] l, double w, double h)> stPics = new();
    /// <summary>A structure seen from above at a corner: the picture of every block one sees from there, the far ones first. A big one: one block for several.</summary>
    static void StPicture(Blueprint b, double x, double y, double w, double h)
    {
        if (!stPics.TryGetValue(b.Name, out var p) || p.of != b) { if (stPics.Count > 30) stPics.Clear(); stPics[b.Name] = p = Picture(b); } double k = Math.Min(w / p.w, h / p.h), ox = x + (w - p.w * k) / 2, oy = y + (h - p.h * k) / 2; foreach (var (item, px, py, s) in p.l) MIcon(item, ox + px * k, oy + py * k, s * k);
    }
    static (Blueprint, (int, double, double, double)[], double, double) Picture(Blueprint b)
    {
        Vessel g = null; if (b.Ship && b.Extra?["ring"] is System.Text.Json.Nodes.JsonObject) { g = new Vessel(); VesselSave.LoadRing(g, b.Extra); }
        var at = new Dictionary<(int, int, int), int>(); int step = 1; List<((int x, int y, int z) c, int item)> see; do
        {
            at.Clear(); foreach (var c in b.Cells) { V3 q = g != null ? g.Point(c.X + .5, c.Y + .5, c.Z + .5) : new V3(c.X + .5, c.Y + .5, c.Z + .5); var k = ((int)Math.Floor(q.X / step), (int)Math.Floor(q.Y / step), (int)Math.Floor(q.Z / step)); if (!at.TryGetValue(k, out int o) || MODEL[o] != ModelCube && MODEL[c.Id] == ModelCube) at[k] = c.Id; }
            bool Full((int, int, int) k) => at.TryGetValue(k, out int o) && (MODEL[o] == ModelCube && OPQ[o] != 0 || step > 1); see = at.Where(q => !(Full((q.Key.Item1 + 1, q.Key.Item2, q.Key.Item3)) && Full((q.Key.Item1, q.Key.Item2 + 1, q.Key.Item3)) && Full((q.Key.Item1, q.Key.Item2, q.Key.Item3 + 1)))).Select(q => (q.Key, Blueprint.ItemOf(q.Value))).ToList(); step++;
        } while (see.Count > 1600 && step < 12);
        double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9; var l = see.OrderBy(q => q.c.x + q.c.y + q.c.z).Select(q => { double px = (q.c.x - q.c.z) * 14, py = -q.c.y * 15 + (q.c.x + q.c.z) * 7; x0 = Math.Min(x0, px); x1 = Math.Max(x1, px + 32); y0 = Math.Min(y0, py); y1 = Math.Max(y1, py + 32); return (q.item, px, py, 32.0); }).ToArray(); return (b, l.Select(q => (q.item, q.px - x0, q.py - y0, q.Item4)).ToArray(), x1 - x0, y1 - y0);
    }

    // ---------- building ----------
    static void StPlace(double x, double y, double w, double foot)
    {
        var e = StEnt; var j = BuilderBehavior.Fresh(e); bool on = e.Num("build") > .5; if (e.Text.Length == 0) { MText("CHOOSE A STRUCTURE FIRST", x + w / 2, y + 60, mnGrey, 0, 0); if (MSmall("TO THE STRUCTURES", x + w / 2 - 120, y + 90, 240, 34, mnBlue)) stTab = 1; return; }
        MText(e.Text.ToUpperInvariant(), x, y, cWhite, 1, -1, w); if (j.B != null) MText($"{j.B.Kind}, {Size(j.B)}, {Cube(j.B)}, {Heavy(j.B)}", x, y + 28, mnGrey, 0, -1, w); y += 54;
        // how far it is
        double part = j.B == null || j.B.Pieces.Count == 0 ? 0 : (double)j.Built / j.B.Pieces.Count; MRect(x, y, w, 22, .08f, .12f, .2f, 1); MRect(x, y, w * part, 22, .16f, .5f, .75f, 1); MText($"{part * 100:0} %", x + w / 2, y + 5, cWhite, 0, 0); y += 30; foreach (string s in Wrap(BuilderBehavior.State(e), (int)(w * mk / (GW * mF)))) { MText(s, x, y, j.Why != null || on && (j.Share < .01 && j.Idle <= 0 || j.Short.Count > 0 && j.Idle > 0) ? mnRed : mnBlue); y += 18; }
        if (j.B != null && j.Built < j.B.Pieces.Count) { double left = BuilderBehavior.Left(e); MText($"{(on ? "STILL" : "TAKES")} ABOUT {(left < 90 ? $"{left:0} S" : left < 5400 ? $"{left / 60:0} MIN" : $"{left / 3600:0.0} H")} WITH {Units.P(BuilderBehavior.CrewOf(e) * BuilderBehavior.DronePower)}", x, y, mnGrey, 0, -1, w); } y += 26; double half = (w - 10) / 2;
        // where: only before the first block stands
        bool set = on || BuilderBehavior.ShipOf(e) != null; if (!set)
        {
            void Set(string k, int by, int lo, int hi) { if (by == 0) return; e.SetNum(k, Math.Clamp(e.Num(k) + by, lo, hi)); stSaid = null; } StStep("FARTHER", $"{e.Num("far"):0}", x, y, half, out int a); Set("far", a, -BuilderBehavior.Farthest, BuilderBehavior.Farthest); StStep("RIGHT", $"{e.Num("side"):0}", x + half + 10, y, half, out int b); Set("side", b, -BuilderBehavior.Farthest, BuilderBehavior.Farthest); y += 36; StStep("HIGHER", $"{e.Num("up"):0}", x, y, half, out int c); Set("up", c, -BuilderBehavior.Farthest, BuilderBehavior.Farthest); if (MSmall("TURN IT", x + half + 10, y, half, 30, mnBlue)) { e.SetNum("turn", ((int)e.Num("turn") + 1) & 3); stSaid = null; } y += 42;
        }
        if (!set && e.Pos.V != 0 && j.B is { Ship: true } sb) { if (BuilderBehavior.Round(sb)) MText("ROUND HULL: IT BECOMES A SHIP OF ITS OWN", x, y + 8, mnGrey, 0, -1, w); else { bool own = BuilderBehavior.Apart(e, sb); if (MSmall("A SHIP OF ITS OWN", x, y, half, 30, mnGrey, own)) e.SetNum("join", 0); if (MSmall("PART OF THIS SHIP", x + half + 10, y, half, 30, mnGrey, !own)) e.SetNum("join", 1); } y += 40; }
        MText("DRONES", x, y + 8, mnGrey); double dx = x + 90; int crew = BuilderBehavior.CrewOf(e); foreach (int n in BuilderBehavior.DroneSteps) { if (MSmall(n.ToString(), dx, y, 50, 30, mnGrey, crew == n)) e.SetNum("drones", n); dx += 56; } y += 38; StOutline(e, x, y, w); y += 40;
        bool free = BuilderBehavior.Free(e); if (!GameMode.Survival) { if (MSmall("PARTS: FREE", x, y, half, 30, mnGrey, free)) e.SetNum("free", 1); if (MSmall("PARTS: OUT OF CHESTS", x + half + 10, y, half, 30, mnGrey, !free)) e.SetNum("free", 0); y += 40; }
        double low = foot - 46; if (!free && j.B != null) { if (MSmall("PUT IN WHAT I CARRY", x, y, half, 30, mnBlue)) { int n = BuilderBehavior.Load(e); stHas = null; stSaid = n > 0 ? null : "YOU CARRY NOTHING IT NEEDS, OR THERE IS NO ROOM: PUT CHESTS AGAINST IT"; } MText(e.Pos.V != 0 ? "ALL CHESTS ABOARD COUNT" : "CHESTS BESIDE IT COUNT", x + half + 10, y + 8, mnGrey, 0, -1, half); y += 38; }
        if (stSaid != null) { foreach (string s in Wrap(stSaid, (int)(w * mk / (GW * mF)))) { MText(s, x, y, mnRed); y += 18; } y += 4; } if (!free && j.B != null) StParts(j.B, x, y, w, low - 10 - y);
        if (on) { if (MSmall("STOP", x, low, half, 40, mnRed)) BuilderBehavior.Stop(e); } else if (MSmall(j.Built > 0 && j.B != null && j.Built < j.B.Pieces.Count ? "GO ON" : "BUILD IT", x, low, half, 40, mnGreen)) stSaid = BuilderBehavior.Start(e); if (on ? MSmall("WATCH", x + half + 10, low, half, 40, mnGrey) : MSmall("ANOTHER STRUCTURE", x + half + 10, low, half, 40, mnGrey)) { if (on) CloseStructures(); else { BuilderBehavior.Choose(e, null); stTab = 1; } }
    }
    /// <summary>For tests: a frame of it in a window of w x h, with a button pressed by its name.</summary>
    public static (int tab, string sel, string said, int verts) StructFrame(int w = 1280, int h = 720, string press = null) { W = w; H = h; S = Math.Max(1, (int)Math.Round(h / 600.0)); vs.Clear(); (mx, my) = (-1, -1); clicked = down = false; FcPress = press; if (structOpen) DrawStructures(); FcPress = null; int n = vs.Count / 10; return (stTab, stSel, stSaid, n); }
    public static void StructNamed(string n) => stName = n;
}
