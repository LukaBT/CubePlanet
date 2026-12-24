namespace CubePlanet;

/// <summary>
/// What the universe map says about the body picked: on top what it is and what one can do there, then one page at a time (FACTS, ORBIT, GROUND, MADE OF, MOONS), each number once.
/// Lengths are the game's; life-size ones stand in brackets.
/// </summary>
public static partial class UI
{
    static int mTab;
    static string MNum(double v, string f = "0.00") => v.ToString(f, IC);
    static string MBoth(double gameKm, double scale) => $"{gameKm.ToString(gameKm < 10 ? "0.00" : "N0", IC)} KM ({(gameKm * scale).ToString("N0", IC)})";
    /// <summary>The pages' buttons in a line; the one shown is lit.</summary>
    static string MapTabs(FcBox b, params string[] tabs)
    {
        if (mTab >= tabs.Length) mTab = 0;
        b.Draw(1.8, (x, y, w) => { double bx = x; for (int i = 0; i < tabs.Length; i++) { double bw = TextW(tabs[i], fs) + 7 * fs; if (FcButton(bx, y, bw, tabs[i], i == mTab ? cBlue : cDim, i == mTab)) { mTab = i; fcScroll = 0; } bx += bw + 3 * fs; } }); return tabs[mTab];
    }
    /// <summary>Whether, and how, the ship one sits in flies there: the button, or in a line why there is none.</summary>
    static void MapFly(FcBox a, PlanetDef d)
    {
        if (startScreen || d.Name == World.Planet.Name || mStar != mHome) return; if (FcNear(d.Name) == null && !FcBack(d.Name) && TripPilot.Find(d.Name) == null) return;
        if (!Pilot.Seated) { a.Note("TO FLY THERE: SIT DOWN IN A SHIP'S SEAT FIRST"); return; }
        if (MoonPilot.V == Pilot.V && MoonPilot.To == d.Name) { a.Note("YOUR SHIP IS ON ITS WAY THERE", cGood).Buttons(("SHOW THE FLIGHT", false, () => { ToggleMap(); ToggleFlightComputer(); FcGo(FcTravelPage); })); return; }
        a.Buttons(("FLY THERE", false, () => { ToggleMap(); FcWant(d.Name); }));
    }

    static List<FcBox> MapAbout(MapBody b)
    {
        var d = b.Def; var l = new List<FcBox>(); double K = Math.Sqrt(d.Scale), esc = Math.Sqrt(2 * d.Gravity * d.GameRadius); string thin = d.Gravity < .1 ? "0.0000" : "0.00"; bool gas = d.Kind == PlanetKind.Gas;
        var a = new FcBox(b.Label); l.Add(a); a.Note(gas ? $"{d.What.ToUpperInvariant()}: A GAS GIANT, NO GROUND TO STAND ON" : $"{d.What.ToUpperInvariant()}: A {(d.Small && d.Shape != MoonShape.Round ? d.Shape == MoonShape.Rock ? "LOOSE " : "LUMPY " : "")}{d.Look.ToString().ToUpperInvariant()} WORLD OF {(d.Carbon > 0 ? "CARBON" : d.Iron > .8 ? "IRON" : d.Kind.ToString().ToUpperInvariant())}", cWhite);
        if (HereBody() == b) a.Note("YOU ARE HERE", cGood); if (Universe.Habitable(d)) a.Note("FIT TO LIVE ON", cGood); MapFly(a, d);
        var acts = new List<(string, bool, Action)> { ("GO CLOSE", false, () => GoBody(b, true)) }; if (b.Planet != null) acts.Add(("ITS PLANET", false, () => { mPick = b.Planet; fcScroll = 0; GoBody(b.Planet, true); })); else acts.Add(("ITS STAR", false, () => { mPick = null; mPickStar = mStar; fcScroll = 0; GoSystem(); }));
        if (startScreen && !d.NoGround && (d.IsMoon || d.GameRadius >= PlanetDef.GridFrom)) acts.Add(("START HERE", false, () => { universeStr = mUni.ToString(); planetStr = d.At.Star == Universe.Sun ? d.Name.ToLowerInvariant() : $"{(Universe.Rules < Universe.Latest ? "old:" : "")}{d.At.Star}:{d.At.Planet}{(d.At.Moon > 0 ? ":" + d.At.Moon : "")}"; ToggleMap(); }));
        a.Buttons(acts.ToArray()); if ((d.NoGround || d.IsMoon || d.GameRadius >= PlanetDef.GridFrom) && d.Name != (mStar == mHome ? World.Planet.Name : null)) MapTeleport(a, d);
        var tabs = new List<string> { "FACTS", "ORBIT" }; if (!gas) tabs.Add("GROUND"); tabs.Add("MADE OF"); if (b.Moons.Count > 0) tabs.Add($"MOONS ({b.Moons.Count})"); string tab = MapTabs(a, tabs.ToArray());
        if (tab == "FACTS")
        {
            var s = new FcBox("AT A GLANCE (LIFE-SIZE IN BRACKETS)"); l.Add(s); s.Row("RADIUS", MBoth(d.GameRadius / 1000, d.Scale)).Row("GRAVITY", $"{MNum(d.Gravity, thin)} M/S2 ({MNum(d.Gravity / PlanetBody.G0, thin)} G)");
            if (!gas) s.Row("WARMTH, ON AVERAGE", $"{MNum(d.Temp - 273.15, "0")} C").Row("AIR", d.AirText.ToUpperInvariant(), d.Bar >= 1e-4 ? null : cBad).Row("RADIATION ON IT", Radiation.Text(Radiation.Ground(d)).ToUpperInvariant().Replace('\u039C', '\u00B5')).Row("LIFE", d.Life ? "PLANTS AND ANIMALS" : "NONE", d.Life ? cGood : null);
            s.Row("DAY, NOON TO NOON", Turning.DayText(d)); if (!startScreen && !Turning.On && HereBody() == b) s.Note($"IN THIS OLDER WORLD THE SUN GOES ROUND IN {Settings.SET.day / 60:0.#} MIN (SETTINGS)");
            var f = new FcBox("FOR A SHIP"); l.Add(f); f.Row("LOWEST ORBIT", $"{N0(esc / Math.Sqrt(2))} M/S").Row("TO ESCAPE IT", $"{N0(esc)} M/S ({MNum(esc * K / 1000)} KM/S)").Row("ITS PULL RULES TO", MBoth(d.GameReachKm, d.Scale), cWarn).Note($"OUTSIDE THAT YOU ORBIT {(b.Planet != null ? b.Planet.Label : StarName(mStar))}");
        }
        else if (tab == "ORBIT")
        {
            var w = new FcBox(d.IsMoon ? "ITS WAY ROUND " + b.Planet.Label : "ITS WAY ROUND ITS STAR"); l.Add(w);
            if (d.IsMoon) w.Row("DISTANCE", MBoth(d.Round.GameKm, d.Scale)).Row("ONCE ROUND IN", $"{FlightData.Time(d.Round.GameMonth)} ({MNum(d.Round.GameMonth * K / 86400)} DAYS)").Row("OUT OF ROUND", MNum(d.Round.Oval, "0.000")).Row("TILT OF ITS WAY", $"{MNum(d.Round.Tilt, "0.0")} DEG").Note("ALWAYS THE SAME SIDE TO ITS PLANET");
            else { w.Row("DISTANCE", $"{MNum(d.Distance, "0.000")} AU").Row("IN THE GAME", $"{d.GameDistanceKm.ToString("N0", IC)} KM").Row("YEAR", Turning.YearText(d)).Row("LIFE-SIZE YEAR", $"{N0(d.YearHours / 24)} DAYS").Row("LIFE-SIZE: TURNS ONCE IN", $"{MNum(d.TurnHours, "0.0")} HOURS").Row("OUT OF ROUND", MNum(d.Oval, "0.000")); if (d.Oval > .05) w.Row("NEAREST / FARTHEST", $"{MNum(d.Distance * (1 - d.Oval))} / {MNum(d.Distance * (1 + d.Oval))} AU"); w.Row("ITS AXIS LEANS", $"{MNum(d.Tilt, "0.0")} DEG"); }
            w.Row("SUNLIGHT", $"{N0(d.Sunlight)} W/M2 ({MNum(d.Sunlight / PlanetDef.EarthSun)} X EARTH'S)"); if (d.Ring is { Thick: > 0 } g) w.Row("ITS RINGS", $"{MNum(g.In)} TO {MNum(g.Out)} RADII, {(g.Thick > .6 ? "DENSE" : "THIN")}"); if (d.Comet) w.Row("ITS TAIL", Orrery.TailKm(d, b.At.Len / AUkm) is > 0 and var tail ? $"{MNum(tail / AUkm)} AU LONG" : "NONE: TOO FAR FROM ITS STAR");
        }
        else if (tab == "GROUND")
        {
            var c = new FcBox("ITS GROUND"); l.Add(c); c.Row("SEA", d.Sea > 0 ? $"{MNum(d.Sea * 100, "0")}%{(d.Look == PlanetLook.Frozen ? ", FROZEN" : "")}" : d.Lakes > 0 ? $"{MNum(d.Lakes * 100, "0")}% LIQUID METHANE" : d.Buried is { water: > 0 } sea ? $"{N0(sea.water)} M DEEP, UNDER {N0(sea.ice)} M OF ICE" : "NONE").Row("MOUNTAINS TO", $"{N0(d.Mountains * d.High)} M ({N0(d.Mountains)})").Row("VOLCANOES TO", d.Volcanoes > 0 ? $"{N0(d.Volcanoes * d.High)} M" : "NONE")
                .Row("CRUST", d.Plates ? "MOVING PLATES" : "ONE PIECE").Row("CRATERS", d.Craters > .6 ? "EVERYWHERE" : d.Craters > .2 ? "MANY" : d.Craters > 0 ? "FEW" : "NONE").Row("GEYSERS", d.Vents switch { GeyserKind.Water => "WATER, FROM A SEA UNDER THE ICE", GeyserKind.Nitrogen => "NITROGEN, BY DAY", GeyserKind.Sulphur => "SULPHUR DIOXIDE", GeyserKind.Comet => "WHILE THE STAR IS NEAR", _ => "NONE" }, d.Vents != GeyserKind.None ? cGood : null);
            var ores = OreRules.Of(d); if (ores.Count > 0) { c = new FcBox(d.Terrain < 5 ? "ORES IN IT (A WORLD OF BEFORE)" : "ORES IN IT, AGAINST EARTH"); l.Add(c); foreach (var (id, much) in ores.OrderByDescending(q => q.much)) c.Row(Blocks.DEFS[id].Name.ToUpperInvariant(), OreRules.Say(id, much), much >= 1.3 ? cGood : much < .1 ? cDim : null); }
        }
        else if (tab == "MADE OF") { var m = new FcBox("HOW HEAVY"); l.Add(m); m.Row("MASS", $"{(d.Mass < .001 ? d.Mass.ToString("0.0E0", IC) : MNum(d.Mass, "0.000"))} EARTHS").Row("DENSITY", $"{MNum(d.Density / 1000)} T/M3"); MapMade(l, d); }
        else foreach (var q in b.Moons) { var m = new FcBox(q.Label + (Universe.Habitable(q.Def) ? " *" : "")); l.Add(m); m.Row("RADIUS", PlanetDef.Length(q.Def.GameRadius).ToUpperInvariant()).Row("DISTANCE", $"{N0(q.Def.Round.GameKm)} KM"); MapPicks(m, new() { q }); }
        return l;
    }
    /// <summary>What it is made of: all of it, its crust by elements, what lies frozen on it, its air.</summary>
    static void MapMade(List<FcBox> l, PlanetDef d)
    {
        var c = Composition.Of(d); var b = new FcBox("ALL OF IT (BY WEIGHT)"); l.Add(b); if (c.All.Count == 0) b.Note("NOBODY CAN KNOW", cDim); foreach (var (what, pct) in c.All) b.Row(what.ToUpperInvariant(), Composition.Percent(pct));
        if (c.Air.Count > 0) { b = new FcBox(d.NoGround ? "ITS CLOUD TOPS (BY VOLUME)" : "ITS AIR (BY VOLUME, ITS MASS IN ALL)"); l.Add(b); double all = AirKg(d), mm = c.Air.Sum(q => q.pct * MolOf(q.what)); foreach (var (what, pct) in c.Air) b.Row(what.ToUpperInvariant(), d.NoGround || mm <= 0 ? Composition.Percent(pct) : $"{Composition.Percent(pct)}   {Big(all * pct * MolOf(what) / mm)}"); if (!d.NoGround && all > 0) b.Row("ALL OF IT", Big(all)); }
        if (c.Crust.Count > 0) { b = new FcBox("ITS CRUST"); l.Add(b); FcWrap(b, c.About, cWhite); foreach (var (what, pct) in c.Crust) if (pct >= .05) b.Row(what.ToUpperInvariant(), Composition.Percent(pct)); }
        if (c.Ices.Count > 0) { b = new FcBox("FROZEN WHERE IT IS COLDEST"); l.Add(b); b.Row("THERE, ON AVERAGE", $"{MNum(Composition.Coldest(d) - 273.15, "0")} C"); foreach (var (what, _) in c.Ices) b.Note(what.ToUpperInvariant(), cBlue); }
    }
    static void MapPicks(FcBox box, List<MapBody> bs) { for (int i = 0; i < bs.Count; i += 3) box.Buttons(bs.Skip(i).Take(3).Select(q => ((bs.Count == 1 ? "GO TO " : "") + q.Label, false, (Action)(() => { mPick = q; mPickStar = long.MinValue; mTab = 0; fcScroll = 0; GoBody(q, true); }))).ToArray()); }
    static List<FcBox> MapAboutStar()
    {
        long n = mStar; var l = new List<FcBox>(); var s = mStarIs; var a = new FcBox(StarName(n)); l.Add(a); a.Note($"{(s.What[0] is 'o' ? "AN" : "A")} {s.What.ToUpperInvariant()}", cWhite); if (n == mHome && !startScreen) a.Note("YOU ARE AT THIS STAR", cGood); V3 w = Universe.Where(mUni, n);
        a.Buttons(("ITS PLANETS", false, GoSystem), ("GO CLOSE", false, () => GoBody(null, true)), (sfFound.Count > 0 ? "BACK TO THE LIST" : "FIND STARS", false, () => SfOpen())); MapTeleport(a, PlanetDef.OfStar(new PlanetDef { Star = s }, new(mUni, n, 0)));
        var big = mSystem.Where(b => !b.Def.Little).ToList(); var little = mSystem.Where(b => b.Def.Little).ToList(); var tabs = new List<string> { $"PLANETS ({big.Count})", "THE STAR", "MADE OF" }; if (little.Count > 0) tabs.Add("SMALL BODIES"); string tab = MapTabs(a, tabs.ToArray());
        if (tab == "THE STAR")
        {
            var t = new FcBox("THE STAR"); l.Add(t);
            t.Row("MASS", $"{MNum(s.Mass, s.Mass > 1000 ? "N0" : "0.00")} SUNS").Row("RADIUS", s.Radius < .001 ? $"{MNum(s.Radius * 695700, s.Radius < 1e-4 ? "0.0" : "N0")} KM" : $"{MNum(s.Radius, s.Radius < .1 ? "0.0000" : s.Radius > 50 ? "N0" : "0.00")} SUNS").Row("IN THE GAME", MBoth(s.Radius * 695700 / PlanetDef.Game, PlanetDef.Game)).Row(s.Kind == StarKind.Hole ? "ITS DISC OF GAS" : "SURFACE", s.Kind == StarKind.Hole ? s.Fed > 0 ? "GLOWING" : "NONE: ONLY BENT STARLIGHT" : $"{N0(s.Heat)} K").Row("LIGHT", s.Light < 1e-9 ? "NONE" : $"{(s.Light < 1e-4 ? s.Light.ToString("0.0E0", IC) : MNum(s.Light, s.Light > 100 ? "N0" : s.Light < .01 ? "0.0000" : "0.000"))} SUNS").Row("AGE", s.Age < .5 ? $"{MNum(s.Age * 1000, s.Age < .01 ? "0.0" : "N0")} MILLION YEARS" : $"{MNum(s.Age, "0.0")} BILLION YEARS").Row(s.Kind switch { StarKind.Main => "IT SHINES FOR", StarKind.Brown => "IT NEVER SHONE", _ => "IT SHONE FOR" }, s.Kind == StarKind.Brown ? "TOO LIGHT" : n == Universe.Middle ? "NOBODY KNOWS" : s.Life < .5 ? $"{MNum(s.Life * 1000, s.Life < .01 ? "0.0" : "N0")} MILLION YEARS" : $"{MNum(s.Life, s.Life < 20 ? "0.0" : "N0")} BILLION YEARS").Row("LIGHT LIKE EARTH'S AT", s.Light < 1e-9 ? "NOWHERE" : $"{MNum(Math.Sqrt(s.Light), s.Light < .01 ? "0.0000" : "0.00")} AU");
            if (s.Born > 0 && s.Kind > StarKind.Brown) t.Row("BORN WITH", $"{MNum(s.Born, "0.0")} SUNS"); if (s.Pulse > 0) t.Row("IT TURNS ONCE IN", $"{MNum(s.Pulse, "0.00")} S"); if (n > 0 || n == Universe.Middle) t.Row("FROM STAR 0", $"{MNum(w.Len, "N1")} LIGHT YEARS"); if (n != mHome && mHome > 0) t.Row("FROM YOU", $"{MNum((w - Universe.Where(mUni, mHome)).Len, "N1")} LIGHT YEARS"); foreach (var q in mBelts) t.Row(q.Icy ? "BELT OF ICE" : "BELT OF STONES", $"{MNum(q.In, "0.0")} TO {MNum(q.Out, "0.0")} AU");
        }
        else if (tab == "MADE OF") MapMade(l, PlanetDef.OfStar(new PlanetDef { Star = s }, new(mUni, n, 0)));
        else if (tab == "SMALL BODIES") { var p = new FcBox("CLICK ONE BELOW"); l.Add(p); foreach (var b in little) p.Row(b.Label, $"{b.Def.What.ToUpperInvariant()}, {MNum(b.Def.Distance, "0.0")} AU, R {PlanetDef.Length(b.Def.GameRadius).ToUpperInvariant()}"); MapPicks(p, little); }
        else { var p = new FcBox(big.Count == 0 ? "IT HAS NO PLANETS" : "CLICK ONE BELOW   *: FIT TO LIVE ON"); l.Add(p); foreach (var b in big) p.Row($"{b.Def.At.Planet}. {(b.Def.Kind == PlanetKind.Gas ? "GIANT" : b.Def.Carbon > 0 ? "CARBON" : b.Def.Iron > .8 ? "IRON" : b.Def.Look.ToString().ToUpperInvariant())}{(Universe.Habitable(b.Def) ? " *" : "")}", $"{MNum(b.Def.Distance, b.Def.Distance < 10 ? "0.00" : "0.0")} AU, R {N0(b.Def.GameRadius / 1000)} KM{(b.Moons.Count > 0 ? $", {b.Moons.Count} MOON{(b.Moons.Count > 1 ? "S" : "")}" : "")}", Universe.Habitable(b.Def) ? cGood : null); MapPicks(p, big); }
        return l;
    }
}
