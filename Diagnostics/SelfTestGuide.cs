using Keys = OpenTK.Windowing.GraphicsLibraryFramework.Keys;

namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>The tech tree and the guide (Items/TechTree.cs, UI/GuidePages.cs): every thing in a step it can be got in, with words of its own; the pages used as a player would, at every size of the window; what one has had is kept.</summary>
    static void GuideTest()
    {
        int Item(string n) => GameAssets.ItemReg.Id(n); string Name(int i) => GameAssets.ItemReg.Get(i).IdName; string List(IEnumerable<int> l) => string.Join(", ", l.Take(8).Select(Name)); var all = GameAssets.ItemReg.All; int hot = PlayerInventory.Selected;
        try
        {
            // ---- the steps, from the recipes
            int n = TechTree.Count; int S(string i) => TechTree.StepOf(Item(i)); var none = all.Where(d => TechTree.StepOf(d.Id) < 0).ToList(); var odd = none.Where(d => d.Found.Length > 0 || TechTree.Makes(d.Id).Count > 0).Select(d => d.Id).ToList();
            Check(n >= 8 && Enumerable.Range(0, n).All(s => TechTree.In(s).Count > 0) && odd.Count == 0 && none.All(d => d.IdName.EndsWith("_spawner")), $"{all.Count - none.Count} of {all.Count} things in {n} steps; the other {none.Count} are animals' eggs of the creative window ({List(odd)})");
            var early = all.Where(d => TechTree.StepOf(d.Id) is >= 0 and var s && (TechTree.Takes(d.Id).Any(i => TechTree.StepOf(i) < 0 || TechTree.StepOf(i) > s || TechTree.Rank(i) >= TechTree.Rank(d.Id)) || TechTree.Makes(d.Id) is { Count: > 0 } w && d.Found.Length == 0 && w[0].Station > 0 && TechTree.StepOf(w[0].Station) >= s)).Select(d => d.Id).ToList();
            var shut = Enumerable.Range(0, n).SelectMany(s => TechTree.Of(s).Opens.Where(o => TechTree.StepOf(o) is var k && (k < 0 || k >= s))).ToList(); Check(early.Count == 0 && shut.Count == 0, $"all a thing takes comes before it, its station a step before; what opens a step is there by then (not: {List(early.Concat(shut))})");
            Check(S("workbench") == 0 && S("stone_pickaxe") == 1 && S("iron_ore") == 2 && S("anvil") == 2 && S("iron_pickaxe") == 3 && S("gold_ore") == 4 && S("assembler") == 4 && S("smelter") == 5 && S("aluminium_ingot") > S("electrolysis_cell") && S("reactor_fuel") > S("centrifuge") && S("regolith") == n - 1 && S("water") == S("bucket") && S("plutonium_238") >= S("reactor_fuel"), "bare hands, workbench, stone pickaxe, iron ore, anvil, iron pickaxe, gold, assembler, smelter, aluminium, uranium, moon dust: in that order");
            var pod = TechTree.TakesAll(Item("crew_capsule")); Check(new[] { "aluminium_plate", "bauxite", "electrolysis_cell", "assembler", "coal_generator", "iron_pickaxe", "oak_log" }.All(i => pod.Contains(Item(i))) && !pod.Contains(Item("crew_capsule")) && TechTree.LeadsTo(Item("workbench")).Contains(Item("stone_pickaxe")), $"a command pod takes {pod.Count} things, down to the tree one begins with");
            // ---- the words: all there, in letters the screen has
            var mute = all.Where(d => d.About.Length < 6).Select(d => d.Id).ToList(); var signs = all.SelectMany(d => (d.About + d.Found).ToUpperInvariant()).Concat(Enumerable.Range(0, n).SelectMany(s => (TechTree.Of(s).Name + TechTree.Of(s).About).ToUpperInvariant())).Where(c => !UI.CanWrite(c)).Distinct().ToArray(); Check(mute.Count == 0 && signs.Length == 0, $"every thing has words of its own ({List(mute)}), none with a sign the screen has not ({new string(signs)})");
            // ---- the pages
            GameMode.Survival = false; UI.startScreen = false; UI.OpenGuide(); UI.FcPress = "TECH TREE"; var g = UI.GuideFrame(1280, 720); double past = 0; string at = ""; void Past(string what) { if (UI.MenuPast > past) { past = UI.MenuPast; at = what; } }
            var sizes = new[] { (1280, 720), (1920, 1061), (2560, 1440), (3840, 2160), (1024, 768), (800, 600), (1600, 900) }; var small = new List<string>(); foreach (var (w, h) in sizes) { g = UI.GuideFrame(w, h); Past($"the tree at {w} x {h}"); var box = UI.GuideBox(); if (box.x0 < -1 || box.y0 < -1 || box.x1 > w + 1 || box.y1 > h + 1 || g.cell * box.k < 14) small.Add($"{w} x {h}: {box.x0:0} {box.y0:0} {box.x1:0} {box.y1:0}, cells {g.cell * box.k:0}"); }
            Check(small.Count == 0, $"the whole tree is in the window at every size, no picture under 14 dots ({string.Join("; ", small)})"); foreach (int i in new[] { "crew_capsule", "stone", "assembler", "liquid_methane", "deer_spawner" }.Select(Item)) foreach (var (w, h) in sizes) { UI.OpenGuide(i); UI.GuideFrame(w, h); Past($"{Name(i)} at {w} x {h}"); }
            int drawn = 0; foreach (var d in all) { UI.OpenGuide(d.Id); g = UI.GuideFrame(1280, 720); Past(d.IdName); if (g.item == d.Id && !g.tree) drawn++; } Check(drawn == all.Count && past <= 1, $"a page for each of the {drawn} things, all text inside the window ({past:0.#} dots past it{(at.Length > 0 ? ": " + at : "")})");
            // ---- used by hand: looked for by name, clicked in the tree, back, out
            UI.GuideFrame(1280, 720, 400, 30, true); foreach (char c in "anvi") UI.GuideChar(c); g = UI.GuideFrame(1280, 720); int hits = g.found; UI.GuideKey(Keys.Enter, Keys.Enter); g = UI.GuideFrame(1280, 720); bool typed = hits == 1 && g.item == Item("anvil"); UI.FcPress = "X"; UI.GuideFrame(1280, 720); UI.FcPress = "IN THE TREE"; UI.GuideFrame(1280, 720); g = UI.GuideFrame(1280, 720); bool shown = g.tree && g.pin == Item("anvil");
            var spot = UI.GuideSpot(Item("smelter")); UI.GuideFrame(1280, 720, spot.x, spot.y, true); g = UI.GuideFrame(1280, 720); bool held = g.pin == Item("smelter") && g.tree; UI.GuideFrame(1280, 720, spot.x, spot.y, true); g = UI.GuideFrame(1280, 720); bool page = !g.tree && g.item == Item("smelter"); UI.GuideKey(Keys.Backspace, Keys.Backspace); bool back = UI.GuideFrame(1280, 720).item == Item("anvil"); UI.GuideKey(Keys.H, Keys.H); Check(typed && shown && held && page && back && !UI.guideOpen, $"typed \"anvi\" and Enter: the anvil's page; shown in the tree; a click holds the smelter there, another opens its page; Backspace goes back, the key shuts it ({typed} {shown} {held} {page} {back})");
            UI.OpenInventory(); UI.ScreenFrame(); UI.OpenGuide(); bool over = UI.guideOpen && UI.invOpen; UI.GuideKey(Keys.Escape, Keys.Escape); UI.GuideKey(Keys.Escape, Keys.Escape); Check(over && !UI.guideOpen && UI.invOpen, "opened out of the inventory it leads back there"); UI.CloseScreen();
            // ---- what one has had
            GameMode.Begin(true); P.on = false; PlayerInventory.Add(new ItemStack(Item("oak_log"), 3)); GameMode.Look(1e6); PlayerInventory.Clear(); GameMode.Look(2e6); bool had = GameMode.Had.SetEquals(new[] { Item("oak_log") }); string dir = Path.Combine(Path.GetTempPath(), "cubeplanet_guide_" + Environment.ProcessId); var (h0, c0) = (WorldSave.Home, WorldSave.Current); WorldSave.Home = WorldSave.Current = null;
            try { WorldSave.SaveTo(dir, "guide"); GameMode.Had.Clear(); WorldSave.ResetWorldState(); WorldSave.LoadInto(dir); } finally { try { Directory.Delete(dir, true); } catch { } (WorldSave.Home, WorldSave.Current) = (h0, c0); }
            bool kept = GameMode.Survival && GameMode.Had.SetEquals(new[] { Item("oak_log") }); GameMode.Begin(false); PlayerInventory.Hotbar[0] = new ItemStack(Item("stone"), 1); GameMode.Look(3e6); Check(had && kept && GameMode.Had.Count == 0, "in survival it knows what one has had in one's pockets, also when it is gone, and keeps it with the world; in creative it does not count");
            // the pods have a picture
            Check(all.All(d => ItemIcons.KindOf(d) != "model" || ItemIcons.Quads(d).Length > 0), "everything drawn as a block has a picture of it");
        }
        finally { UI.CloseGuide(); UI.CloseScreen(); GameMode.Begin(false); PlayerInventory.Init(); PlayerInventory.Selected = hot; P.on = false; TestWorld(); }
    }
}
