namespace CubePlanet;

/// <summary>
/// Which ores a world has and how much of each (1: as much as Earth), from what it is made of (<see cref="Composition"/>) and what happened to it.
/// An element being there is not enough for an ore: something has to have gathered it.
/// <list type="bullet">
/// <item><b>Life</b>: coal (and oil).</item>
/// <item><b>Hot water in cracks</b>: copper, gold, tin, lead, zinc, redstone, lapis. Most where plates and seas are, some on Mars, which was wet once; Io's volcanoes do it with sulphur.</item>
/// <item><b>Rain in the warm</b>: bauxite, what is left when all else is washed out of the soil.</item>
/// <item><b>Water and air that rust</b>: iron ore, the more iron did not sink to the core the more. Without them iron stays in the rock, or in ilmenite.</item>
/// <item><b>The last of molten granite, full of water</b>: lithium, in long pale crystals. Dry rock makes half as much, black basalt little.</item>
/// <item><b>The last of molten granite, and water with oxygen in it</b>: uranium. What never melted twice has hardly any, ice none.</item>
/// <item><b>Molten rock, cooling</b>: nickel with sulphur at the bottom, ilmenite by the titanium in it (the Moon's dark plains).</item>
/// <item><b>Pressure far down, and a volcano to bring it up</b>: diamonds; in a planet of carbon, everywhere. What can't be there without oxygen (iron ore) is not.</item>
/// <item><b>Nothing at all</b>: meteoric iron, lying where it fell because no air rusts it, and all through small bodies that never melted.</item>
/// </list>
/// </summary>
public static class OreRules
{
    public readonly record struct Vein(int Id, int Deep, int Min, int Max, double Tries, int Size, bool Mountains, bool Dust);
    /// <summary>How much of each ore a body has, against Earth (0: none).</summary>
    public static List<(int id, double much)> Of(PlanetDef p)
    {
        var l = new List<(int, double)>(); if (p.NoGround) return l;
        var c = Composition.Of(p); var kind = c.Kind; var earth = Composition.Earth; double E(string what) => c.Of(what) / Math.Max(1e-6, earth.Of(what)); bool wet = p.Sea > 0 || p.Life, air = p.Bar >= 1e-4, small = kind is Composition.CrustKind.Raw or Composition.CrustKind.Dark, ice = kind == Composition.CrustKind.Ice && !wet;
        bool carbon = kind == Composition.CrustKind.Carbon, metal = kind == Composition.CrustKind.Metal; if (metal || kind == Composition.CrustKind.Comet)
        {   // a bare core has what sank to it with the iron: nickel, gold; a comet only what dust it swept up
            return metal ? new() { (GoldOre, 2.5), (NickelOre, 2.5), (CopperOre, .3), (MeteoricIron, 3) } : new() { (MeteoricIron, .4), (CarbonStone, 1) };
        }
        double hot = wet ? p.Plates ? 1 : .7 : ice ? 0 : kind == Composition.CrustKind.Sulphur ? .5 : small ? .1 : !air ? .04 : p.Look == PlanetLook.Desert && p.Volcanic && p.Temp > 150 ? .35 : p.Look == PlanetLook.Hothouse ? .15 : .06, melted = ice || small ? 0 : 1;
        void Add(int id, double much) { if (much >= .01) l.Add((id, Math.Min(much, 3))); }
        Add(CoalOre, p.Life ? 1 : 0); Add(CopperOre, small ? .15 : hot); Add(IronOre, ice || carbon ? 0 : wet ? Math.Clamp(E("Iron"), .5, 2) : E("Iron") * (small ? .04 : air && p.Temp > 150 && p.Look == PlanetLook.Desert ? .75 : .1)); Add(GoldOre, small ? .3 : hot);
        Add(RedstoneOre, small ? 0 : hot); Add(LapisOre, small ? 0 : hot); Add(DiamondOre, carbon ? 3 : p.Mass > .1 && (p.Plates || p.Volcanic) ? 1 : small ? .08 : 0); Add(EmeraldOre, p.Plates ? 1 : 0);
        double granite = kind == Composition.CrustKind.Granite ? 1 : .35; Add(TinOre, small ? .05 : hot * granite); Add(LeadOre, small ? 0 : hot); Add(ZincOre, small ? 0 : hot); Add(NickelOre, small ? 2 : melted * (kind switch { Composition.CrustKind.Highlands => .3, Composition.CrustKind.Iron => .6, Composition.CrustKind.Sulphur => 1.5, Composition.CrustKind.Basalt => 1.3, _ => 1 }));
        Add(IlmeniteOre, ice ? 0 : E("Titanium")); Add(Bauxite, p.Sea > 0 && p.Look == PlanetLook.Temperate && p.Temp > 278 ? 1 : 0);
        Add(Blocks.Sulphur, ice || small ? 0 : kind == Composition.CrustKind.Sulphur ? 3 : p.Volcanic || p.Plates ? 1 : E("Sulphur") > 10 ? 1 : 0);
        Add(UraniumOre, ice || kind == Composition.CrustKind.Sulphur ? 0 : small ? .03 : carbon ? .3 : hot * granite + (wet ? 0 : .04));
        Add(LithiumOre, small ? 0 : hot * granite * (wet ? 1 : .5));
        Add(MeteoricIron, kind == Composition.CrustKind.Raw ? 3 : kind == Composition.CrustKind.Dark ? 1.2 : wet || p.Bar > .1 && !ice ? 0 : !air ? 1 : ice ? .5 : .3); Add(CarbonStone, ice ? 1 : 0); // (on ice what fell on it is all the rock there is)
        return l;
    }
    /// <summary>The veins of a world's chunks, the old ones first and in their order, so that a world like Earth has them where Earth has them.</summary>
    public static Vein[] Veins(PlanetDef p)
    {
        var much = Of(p); double M(int id) => much.FirstOrDefault(q => q.id == id).much; var l = new List<Vein>(); bool small = Composition.Of(p).Kind is Composition.CrustKind.Raw or Composition.CrustKind.Dark;
        foreach (var o in Ores.ORES) if (M(o.id) is > 0 and var k) l.Add(new(o.id, o.deep, o.dpMin, o.dpMax, o.tries * k, o.size, o.mtn, false));
        if (M(Blocks.Sulphur) is > 0 and var s) l.Add(new(Blocks.Sulphur, Blocks.Sulphur, 3, 120, 1.7 * s, 14, false, false)); if (M(CarbonStone) is > 0 and var c) l.Add(new(CarbonStone, CarbonStone, 1, 400, 2.8 * c, 20, false, false));
        if (M(MeteoricIron) is > 0 and var m) l.Add(small ? new(MeteoricIron, MeteoricIron, 1, 700, 2.2 * m, 12, false, true) : new(MeteoricIron, MeteoricIron, 0, 40, 2 * m, 7, false, true)); if (M(UraniumOre) is > 0 and var u) l.Add(new(UraniumOre, UraniumOre, 18, 260, 2.2 * u, 8, false, false));
        if (M(LithiumOre) is > 0 and var li) l.Add(new(LithiumOre, LithiumOre, 10, 180, 3 * li, 10, false, false)); return l.ToArray(); // (the last, so that all the others stay where they were in worlds begun before it)
    }
    /// <summary>The same for a loose moon: how often each comes, and how many places in a hundred hold a vein.</summary>
    public static ((int id, int often)[] ores, int places) Loose(PlanetDef p)
    {
        var l = Veins(p).Where(v => !v.Mountains).Select(v => (v.Id, often: Math.Max(1, (int)(v.Tries * v.Size * 10)))).ToArray(); return (l, Composition.Of(p).Kind == Composition.CrustKind.Ice ? 14 : 46);
    }
    /// <summary>In a word or two (the map); what Earth has none of is not measured against it.</summary>
    public static string Say(int id, double much) => id == MeteoricIron || id == CarbonStone ? much >= 1 ? "PLENTY" : "SOME" : much < .1 ? "TRACES" : Math.Abs(much - 1) < .15 ? "AS ON EARTH" : $"{much.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} X EARTH'S";
}
