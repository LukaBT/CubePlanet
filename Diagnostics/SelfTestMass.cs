namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>Every block weighs what it is made of times how big it is: solid ones of a known material as that is, nothing heavier than its cells of steel could be (but what holds lead or uranium), shapes of one material in proportion.</summary>
    static void MassTest()
    {
        bool loud = Environment.GetEnvironmentVariable("SELFTEST_VERBOSE") != null;
        double Volume(BlockDefinition d) { var b = d.Model == "boxes" ? d.Boxes.Select(q => q.Box).ToArray() : null; return b == null ? 1 : b.Sum(q => (q.X1 - q.X0) * (q.Y1 - q.Y0) * (q.Z1 - q.Z0)); }
        // what a cubic metre of it weighs (kg), by what it is; the light decks and walls of stations are hollow, and say so by their names
        var of = new (string names, double least, double most)[]
        {
            ("stone deepslate anorthosite prismarine_bricks", 2550, 2950), ("cobblestone mossy_cobblestone stone_bricks concrete_white concrete_grey concrete_dark launch_pad", 2200, 2600), ("sandstone cut_sandstone red_sandstone carbon_stone", 2100, 2500), ("basalt", 2800, 3100), ("obsidian", 2300, 2600),
            ("dirt grass jungle_grass savanna_grass taiga_grass swamp_grass lush_grass sand red_sand gravel dark_regolith regolith iron_regolith clay podzol", 1200, 2050), ("terracotta red_terracotta white_terracotta brick_red brick_yellow roof_red roof_grey tiles_white tiles_dark tiles_checker", 1700, 2300),
            ("glass sea_lantern reinforced_glass", 2100, 2700), ("packed_ice blue_ice", 900, 930), ("ice", 999, 1001) /* (a block of water frozen: all of its 1,000 kg, as it melts into a block again) */, ("snow", 100, 500), ("oak_log oak_planks acacia_log acacia_planks birch_log jungle_log cherry_log parquet", 550, 900), ("spruce_log spruce_planks palm_log palm_planks", 400, 650), ("hay_bale", 80, 250), ("coal_ore", 1300, 2200), ("iron_ore deepslate_iron_ore uranium_ore", 3500, 4500),
            ("meteoric_iron nickel_iron", 7500, 8000), ("graphite", 2000, 2300), ("silicon_carbide", 3000, 3300), ("sulphur", 1900, 2100), ("dry_ice", 1400, 1650), ("nitrogen_ice", 950, 1100), ("methane_ice", 420, 530), ("tar", 1000, 1300),
        };
        var bad = new List<string>(); int n0 = 0; foreach (var (names, least, most) in of) foreach (string n in names.Split(' ')) { var d = DEFS[GameAssets.BlockReg.Id(n)]; n0++; if (d.Mass < least || d.Mass > most) bad.Add($"{n} {d.Mass:0} ({least:0} to {most:0})"); }
        foreach (var (n, rho) in new[] { ("water", 1000.0), ("liquid_oxygen", 1141), ("liquid_hydrogen", 70.85), ("liquid_methane", 422.6), ("liquid_argon", 1395), ("oil", 870), ("lava", 2600) }) { n0++; var d = DEFS[GameAssets.BlockReg.Id(n)]; if (Math.Abs(d.Mass / rho - 1) > .02) bad.Add($"{n} {d.Mass:0}, not {rho:0}"); }
        // a metal's plate is a sixteenth of a cubic metre of it (drawn thicker), its rod a 256th
        foreach (var (m, rho) in new[] { ("steel", 7850.0), ("copper", 8960), ("aluminium", 2700), ("titanium", 4506), ("bronze", 8800), ("brass", 8500) }) { n0 += 2; double p = DEFS[GameAssets.BlockReg.Id(m + "_plate")].Mass, r = DEFS[GameAssets.BlockReg.Id(m + "_rod")].Mass; if (Math.Abs(p / (rho / 16) - 1) > .02) bad.Add($"{m} plate {p:0}"); if (Math.Abs(r / (rho / 256) - 1) > .02) bad.Add($"{m} rod {r:0.0}"); }
        Check(bad.Count == 0, $"{n0} blocks weigh what a cubic metre of their material does, or their share of it{(bad.Count > 0 ? ": not " + string.Join(", ", bad) : "")}");
        // slabs and stairs: their share of the whole block
        bad.Clear(); int n1 = 0; foreach (var (part, whole, share) in new[] { ("oak_slab", "oak_planks", .5), ("oak_vertical_slab", "oak_planks", .5), ("oak_stairs", "oak_planks", .75), ("stone_slab", "stone", .5), ("cobblestone_slab", "cobblestone", .5), ("stone_brick_stairs", "stone_bricks", .75), ("concrete_slab", "concrete_grey", .5), ("concrete_stairs", "concrete_grey", .75), ("roof_red_stairs", "roof_red", .75), ("roof_grey_stairs", "roof_grey", .75), ("turf_slab", "grass", .5) }) { n1++; double a = DEFS[GameAssets.BlockReg.Id(part)].Mass, b = DEFS[GameAssets.BlockReg.Id(whole)].Mass * share; if (Math.Abs(a / b - 1) > .02) bad.Add($"{part} {a:0}, not {b:0}"); }
        Check(bad.Count == 0, $"{n1} slabs and stairs weigh their share of the whole block{(bad.Count > 0 ? ": " + string.Join(", ", bad) : "")}");
        // no block heavier than its cells full of steel (what is drawn far beyond its one cell, a wind turbine on its tower, a bit 9 m wide, is not a cell's worth)
        bad.Clear(); int n2 = 0; for (int i = 1; i < DEFS.Length; i++) if (DEFS[i] is { Mass: > 0 } d) { n2++; if (d.IdName is "wind_turbine_large" or "drill_bit_9") continue; double most = 7850 * Math.Max(1, d.Parts.Length); if (d.Mass > most) bad.Add($"{d.IdName} {d.Mass:0} kg in {Math.Max(1, d.Parts.Length)} m3"); }
        Check(bad.Count == 0, $"none of {n2} blocks is heavier than solid steel of its size{(bad.Count > 0 ? ": " + string.Join(", ", bad) : "")}");
        for (int i = 1; i < DEFS.Length; i++) if (DEFS[i] is { } d && loud && d.Mass > 0) { int cells = Math.Max(1, d.Parts.Length); double k = d.Mass / cells; if (k > 4300 || d.Parts.Length > 0) Console.WriteLine($"  MASS {d.IdName} {d.Mass:0} kg, {cells} cells: {k:0} a cell{(d.Cabin != null ? " (cabin)" : "")}, drawn {Volume(d):0.00}"); }
    }
}
