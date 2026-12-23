namespace CubePlanet;

/// <summary>The stars of a universe as many as there are of each kind (<see cref="Universe.Rules"/> 2): what each is, its planets, where one begins, and the universes of before, unchanged.</summary>
public static partial class SelfTest
{
    static void StarKindsTest()
    {
        int rules = Universe.Rules; bool on = PlayerPhysics.P.on;
        try
        {
            // ---- stars one knows
            bool Near(double a, double b, double by) => Math.Abs(a / b - 1) < by; var sun = new Star(1, 4.6); var betel = Star.After(17, .0097, 0); var dwarf = Star.After(1.9, 3, 0); var crab = Star.After(10, .0285, 0); var hole = new Star(10, 5, StarKind.Hole, 30); var great = new Star(4.3e6, 10, StarKind.Hole); var old = new Star(1, 10.99, StarKind.Giant, 1);
            Check(Near(sun.Light, 1, .001) && Near(sun.Heat, 5772, .001) && sun.What == "yellow dwarf" && betel.Kind == StarKind.Super && betel.Colour == "red" && betel.Radius is > 500 and < 1100 && betel.Light is > 5e4 and < 2.5e5, $"the Sun is a {sun.What}; one born with 17 Suns ends as a {betel.What} of {betel.Radius:0} Suns' width and {betel.Light:N0} Suns' light (Betelgeuse: some 760 and 100,000)");
            Check(dwarf.Kind == StarKind.White && dwarf.Radius * 695700 is > 6000 and < 11000 && dwarf.Mass is > .5 and < .7 && crab.Kind == StarKind.Neutron && crab.Pulse > 0 && crab.Radius * 695700 is > 10 and < 14 && Near(hole.Radius * 695700, 29.5, .01) && Near(great.Radius * 695700, 1.27e7, .01) && hole.Light < 1e-9 && old.Radius is > 60 and < 260 && old.Swallowed is > .3 and < 1.4,
                $"a white dwarf: {dwarf.Mass:0.00} Suns, {dwarf.Radius * 695700:N0} km; a pulsar: {crab.Mass:0.0} Suns, {crab.Radius * 695700:0} km; a black hole of 10 Suns: {hole.Radius * 695700:0.0} km, the one in the Milky Way's middle: {great.Radius * 695700 / 1e6:0.0} million km; the Sun at its end: {old.Radius:0} times as wide");
            // ---- how many of each
            Universe.Rules = 2; const int N = 600000; var n = new int[7]; int red = 0, wrong = 0; double wide = 0, small = 1e9; object key = new();
            Parallel.For(1, N + 1, s => { var st = Universe.StarOf(7, s); Interlocked.Increment(ref n[(int)st.Kind]); if (st.What == "red dwarf") Interlocked.Increment(ref red); if (!(st.Mass > 0 && st.Light > 0 && st.Radius > 0 && st.Heat > 50 && double.IsFinite(st.Light + st.Radius + st.Heat + st.Life))) Interlocked.Increment(ref wrong); lock (key) { wide = Math.Max(wide, st.Radius); small = Math.Min(small, st.Radius); } });
            double Pct(StarKind k) => n[(int)k] * 100.0 / N; Check(wrong == 0 && red * 100.0 / N is > 60 and < 75 && Pct(StarKind.Brown) is > 14 and < 22 && Pct(StarKind.White) is > 3.5 and < 7 && Pct(StarKind.Giant) is > .1 and < .6 && Pct(StarKind.Neutron) is > .2 and < .8 && Pct(StarKind.Hole) is > .05 and < .3 && wide > 60,
                $"of {N:N0} stars {red * 100.0 / N:0.0} % are red dwarfs, {Pct(StarKind.Brown):0.0} brown ones, {Pct(StarKind.White):0.0} white ones, {Pct(StarKind.Giant):0.00} giants, {Pct(StarKind.Neutron):0.00} neutron stars, {Pct(StarKind.Hole):0.00} black holes; {small * 695700:0} km to {wide:0} Suns wide");
            // ---- their planets
            int planets = 0, bad = 0, alone = 0, frozen = 0, cold = 0; string first = ""; void Bad(string why) { bad++; if (first == "") first = why; } var seen = new HashSet<StarKind>();
            for (long s = 1; s < 9000; s++)
            {
                var st = Universe.StarOf(7, s); if (st.Kind == StarKind.Main && s > 1500) continue; seen.Add(st.Kind); var l = Universe.Planets(7, s); if (l.Count == 0) alone++; int i = 0;
                foreach (var p in l)
                {
                    planets++; i++; if (p.At != new Place(7, s, i) || p.Name != $"7-{s}-{i}" || p.Star != st) Bad($"{p.Name} is not {i}"); if (p.Distance * (1 - p.Oval) < st.Radius / 215) Bad($"{p.Name} goes round inside its star"); if (p.Life && st.Kind != StarKind.Main) Bad($"{p.Name} lives by a {st.What}"); if (!double.IsFinite(p.Temp) || p.Temp < 2.6) Bad($"{p.Name} at {p.Temp} K");
                    if (i <= 2 && Universe.Find($"7:{s}:{i}", out _) != p) Bad($"{p.Name} not found again"); if (st.Kind == StarKind.White && !p.Little) { frozen++; if (p.Temp < 150) cold++; } if (i == 1) foreach (var m in Universe.Moons(p)) if (!double.IsFinite(m.Temp)) Bad(m.Name); var back = PlanetDef.Load(p.Save()); if (back != p) Bad($"{p.Name} is not itself, saved and loaded");
                }
            }
            Check(bad == 0 && planets > 5000 && alone > 15 && seen.Count >= 6 && cold > frozen * .7, $"{planets:N0} planets of {seen.Count} kinds of stars: none inside its star, none alive but by one that burns, each found and saved as it is; {alone} stars have none; {cold} of {frozen} of white dwarfs are frozen {(bad > 0 ? bad + " wrong, the first: " + first : "")}");
            int homes = 0; for (int u = 1; u <= 40; u++) if (Universe.Home(u) is { Life: true } h && h.Star.Kind == StarKind.Main) homes++; Check(homes == 40, $"{homes} of 40 universes begin on a living planet");
            List<Universe.Found> list = null; List<Universe.Found> Look(Func<Star, bool> of, int sort, int keep) { list = null; Universe.Search(7, new V3(), of, sort, keep, (q, _) => list = q); return list; }
            var holes = Look(q => q.Kind == StarKind.Hole, 0, 30); var (hs, _, ly) = holes[0]; double closer = Universe.Near(7, new V3(), Math.Min(ly, 60) - 1e-6).Where(q => Universe.StarOf(7, q.star).Kind == StarKind.Hole).Select(q => q.ly).DefaultIfEmpty(1e9).Min(); Check(hs > 0 && ly < 200 && Near(Universe.Where(7, hs).Len, ly, 1e-9) && closer > ly - 1e-6, $"the nearest black hole of universe 7 is star {hs}, {ly:0} light years off");
            var big = Look(q => q.Radius > 1.5, 1, 50); var tiny = Look(q => q.Radius is > .001 and < .02, 2, 50); var near = Look(q => q.Radius is > .9 and < 1.1, 0, 50); bool Sorted(List<Universe.Found> l, Func<Universe.Found, double> by) => l.Zip(l.Skip(1), (a, b) => by(a) <= by(b)).All(q => q);
            Check(holes.Count == 30 && holes.All(q => q.What.Kind == StarKind.Hole) && Sorted(holes, q => q.Ly) && big.Count == 50 && big.All(q => q.What.Radius > 1.5) && Sorted(big, q => -q.What.Radius) && big[0].What.Radius > 100 && tiny.All(q => q.What.Kind == StarKind.White) && Sorted(tiny, q => q.What.Radius) && near.All(q => q.What.Radius is > .9 and < 1.1) && Sorted(near, q => q.Ly) && near.All(q => Universe.StarOf(7, q.Star) == q.What),
                $"stars found by kind and width: 30 black holes within {holes[^1].Ly:0} light years; the biggest within 500 is {big[0].What.Radius:0} Suns wide ({big[0].What.What}), the smallest white dwarf {tiny[0].What.Radius * 695700:N0} km; the nearest as wide as the Sun {near[0].Ly:0} light years off");
            // ---- a world by one, and its light
            PlanetDef dark = null, hot = null; for (long s = 1; s < 60000 && (dark == null || hot == null); s++) { var st = Universe.StarOf(7, s); if (st.Kind == StarKind.Hole && st.Fed == 0) dark ??= Universe.Planets(7, s).FirstOrDefault(p => !p.NoGround); if (st.Kind == StarKind.Giant && st.Radius > 8) hot ??= Universe.Planets(7, s).FirstOrDefault(p => !p.NoGround && !p.Little); }
            string says = ""; foreach (var p in new[] { dark, hot }) { if (p == null) { says += "none; "; continue; } World.InitWorldData(0, 0, World.TerrainLatest, p); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; Orrery.Step(new V3(0, 0, World.R)); double t = Climate.At(new V3(0, 0, World.R + 2)).T; says += $"{p.Star.What}: {p.Temp - 273.15:0} C, its day {Orrery.SunBright:0.000} as bright; "; if (!double.IsFinite(t) || p == dark && (Orrery.SunBright > .02 || p.Temp > 120) || p == hot && p.Temp < 60) says += "WRONG "; }
            Check(dark != null && hot != null && !says.Contains("WRONG"), $"planets of a black hole and of a giant: {says}");
            {   // a world remembers which stars its universe has
                string dir = Path.Combine(Path.GetTempPath(), "cubeplanet_selftest_stars_" + Environment.ProcessId), home0 = WorldSave.Home, now0 = WorldSave.Current; if (Directory.Exists(dir)) Directory.Delete(dir, true); WorldSave.Home = null; WorldSave.Current = dir; WorldSave.SaveTo(dir, "stars"); Universe.Rules = 1; WorldSave.LoadInto(dir); int after = Universe.Rules; WorldSave.Home = home0; WorldSave.Current = now0; Directory.Delete(dir, true); Check(after == 2, $"a world made with these stars opens with them (rules {after})");
            }
            {   // typed on the start screen: "old:" for a universe as they were made before
                string place = UI.planetStr, uni = UI.universeStr; Program.Stars = Universe.Latest; UI.universeStr = "5"; UI.planetStr = "old:1:2482440092083:8:1"; var moon = UI.PickedPlanet(out string why); int r1 = Universe.Rules; UI.planetStr = "old:0"; var home = UI.PickedPlanet(out _); UI.planetStr = ""; var now = UI.PickedPlanet(out _); int r2 = Universe.Rules; (UI.planetStr, UI.universeStr) = (place, uni); Program.Stars = 1;
                Check(moon is { IsMoon: true } && moon.Temp is > 90 and < 100 && moon.Buried.water == 0 && moon.Sea > 0 && r1 == 1 && home?.At.Universe == 5 && r2 == 2 && now?.At != null && now != home, $"typed with old: before it, a moon of a universe of before is there ({moon?.Name}, {moon?.Temp - 273.15:0} C{why}); without it the stars are the new ones");
            }
            // ---- the universes of before
            Universe.Rules = 1; var was = Universe.StarOf(414, 5); var li = Universe.Planets(414, 0); Check(Universe.StarNumber("middle", out _) == false && was.Kind == StarKind.Main && li.All(p => p.Star.Kind == StarKind.Main) && WorldSave.StarsOf(System.Text.Json.Nodes.JsonNode.Parse("{}")) == 1 && Enumerable.Range(1, 3000).All(s => Universe.StarOf(414, s) is { Kind: StarKind.Main, Mass: >= .12 and <= 4 }), "a universe of before keeps its stars: 0.12 to 4 Suns, all burning");
        }
        finally { Universe.Rules = rules; PlayerPhysics.P.on = on; WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; }
    }
}
