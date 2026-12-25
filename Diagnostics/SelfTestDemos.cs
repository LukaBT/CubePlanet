using Keys = OpenTK.Windowing.GraphicsLibraryFramework.Keys;

namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>The ready-made worlds (DemoWorlds.cs): each one of the list is there and opens in this version with all its vessels; picked in the start screen a copy of it is made and opened, twice makes two, and the one it came from stays as it was.</summary>
    static void DemoWorldsTest()
    {
        string root0 = WorldSave.Root, dir = Path.Combine(Path.GetTempPath(), "cubeplanet_demotest_" + Environment.ProcessId); var page = UI.MenuPage; var onStart = UI.OnStart; bool start = UI.startScreen, turns = Turning.On; int rules = Universe.Rules; double energy = EnergyRules.Mult, heat = Reentry.Mult;
        try
        {
            WorldSave.Root = Path.Combine(dir, "worlds"); var l = DemoWorlds.All; int listed = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(DemoWorlds.Root, "list.json"))).AsArray().Count;
            var texts = l.Where(d => d.Text.Contains('{') || d.About.Length > 22 || d.Name != Path.GetFileName(d.Folder)).Select(d => d.Name).ToList(); Check(l.Count == listed && listed >= 10 && texts.Count == 0 && Directory.GetDirectories(DemoWorlds.Root).Length == listed, $"{l.Count} ready-made worlds of {listed} listed{(texts.Count > 0 ? "; wrong: " + string.Join(", ", texts) : "")}");
            // ---- the page: every one of them picked, all its text in the window, a copy opened
            WorldSave.Info began = null; int starts = 0; UI.OnStart = w => { began = w; starts++; }; void Frame(int w = 1280, int h = 720) => UI.MenuFrame(w, h, 0, 0, false); void Press(string b) { UI.FcPress = b; Frame(); if (UI.FcPress != null) { Check(false, "no button " + b); UI.FcPress = null; } }
            UI.ToMenu(); UI.RefreshWorlds(); Frame(); Press("SINGLEPLAYER"); Press("+ NEW WORLD"); Press("READY-MADE"); double past = 0; string at = ""; foreach (var d in l) { Press(d.Name.ToUpperInvariant()); foreach (var (w, h) in new[] { (1280, 720), (1920, 1061), (2560, 1440), (1024, 768), (800, 600) }) { Frame(w, h); if (UI.MenuPast > past) { past = UI.MenuPast; at = $"{d.Name} at {w} x {h}"; } } } Check(past <= 1, $"all of them can be picked, their text in the window{(past > 1 ? $": {past:0} pixels past it on {at}" : "")}");
            string Sum(string folder) { using var sha = System.Security.Cryptography.SHA256.Create(); return string.Join(" ", Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(f => Path.GetRelativePath(folder, f) + Convert.ToHexString(sha.ComputeHash(File.ReadAllBytes(f)))[..12])); }
            var farm = l.First(d => d.Name == "Farm"); string was = Sum(farm.Folder); Press("FARM"); Press("PLAY A COPY"); string first = began?.Name; bool whole = began != null && Sum(began.Folder).Split(' ').Length == was.Split(' ').Length; UI.MenuKey(Keys.Enter); string second = began?.Name; WorldSave.Rename(began, "Mine"); Press("PLAY A COPY"); string third = began?.Name;
            Check(starts == 3 && first == "Farm" && second == "Farm 2" && third == "Farm 3" && whole && WorldSave.List().Count == 3 && Sum(farm.Folder) == was && Directory.GetDirectories(dir).Length == 1, $"copies called {first}, {second}, {third}, {WorldSave.List().Count} worlds in the list, the ready-made one as it was");
            UI.MenuKey(Keys.Escape); bool worlds = UI.MenuPage == UI.Page.Worlds; Check(worlds, "Esc goes back to the worlds");
            // ---- each opens, with everything in it
            var bad = new List<string>(); int ships = 0, chunks = 0;
            foreach (var d in l)
            {
                var c = DemoWorlds.Copy(d); string folder = WorldSave.Enter(c.Folder); var j = WorldSave.ReadInfo(folder); Turning.On = WorldSave.TurnsOf(j); Universe.Rules = WorldSave.StarsOf(j); Sky.Ahead = 0; World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j));
                ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.LoadInto(folder); var lost = ((System.Text.Json.Nodes.JsonObject)j["block_ids"]).Select(b => b.Key).Where(b => !GameAssets.BlockReg.Has(b)).ToList();
                string v = Path.Combine(folder, "vessels", "vessels.json"); int n = File.Exists(v) ? System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(v))["vessels"].AsArray().Count : 0; ships += Vessels.All.Count; chunks += WorldSave.SavedCount;
                if (Vessels.All.Count != n || Vessels.All.Any(q => q.Count == 0) || n + WorldSave.SavedCount == 0 || lost.Count > 0 || !P.on) bad.Add($"{d.Name}: {Vessels.All.Count} of {n} vessels, {WorldSave.SavedCount} chunks{(lost.Count > 0 ? ", without " + string.Join(", ", lost.Take(4)) : "")}"); if (Pilot.Seated) Pilot.Leave(); P.ride = null; WorldSave.ResetWorldState();
            }
            Check(bad.Count == 0, $"all {l.Count} open: {ships} vessels, {chunks} pieces of land built on{(bad.Count > 0 ? "; " + string.Join("; ", bad) : "")}");
        }
        finally
        {
            WorldSave.Root = root0; WorldSave.Home = WorldSave.Current = null; UI.OnStart = onStart; UI.startScreen = start; UI.MenuPage = page; P.on = false; P.ride = null; Vessels.Clear(); WorldSave.ResetWorldState(); GasRooms.Reset(); Turning.On = turns; Universe.Rules = rules; EnergyRules.Mult = energy; Reentry.Mult = heat; World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; UI.RefreshWorlds(); try { Directory.Delete(dir, true); } catch { }
        }
    }
}
