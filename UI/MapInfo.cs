namespace CubePlanet;

/// <summary>
/// The map's ABOUT panel (VESSELS.md section 79): the world or star picked, what matters of it on top (what it is, whether one can live there, how to get there), its moons or planets to click, and the rest
/// in parts that fold out. Lengths are the game's; life-size ones stand in brackets.
/// </summary>
public static partial class UI
{
    static string MNum(double v, string f = "0.00") => v.ToString(f, IC);
    static string MBoth(double gameKm, double scale) => $"{gameKm.ToString(gameKm < 10 ? "0.00" : "N0", IC)} KM ({(gameKm * scale).ToString("N0", IC)})";
    static void AboutGo(MapBody b) { mShip = null; mPick = b; mPickStar = long.MinValue; mAbout = true; fcScroll = 0; GoBody(b, true); }
    static List<(double s, Weather.Now n)> wxCome; static long wxAt; static V3 wxOf;
    static List<FcBox> MapAbout(MapBody b)
    {
        var d = b.Def; var l = new List<FcBox>(); double K = Math.Sqrt(d.Scale), esc = Math.Sqrt(2 * d.Gravity * d.GameRadius); string thin = d.Gravity < .1 ? "0.0000" : "0.00"; bool gas = d.Kind == PlanetKind.Gas, here = HereBody() == b;
        var a = new FcBox(b.Label); l.Add(a); a.Note(gas ? $"{d.What.ToUpperInvariant()}: A GAS GIANT, NO GROUND TO STAND ON" : $"{d.What.ToUpperInvariant()}: A {(d.Small && d.Shape != MoonShape.Round ? d.Shape == MoonShape.Rock ? "LOOSE " : "LUMPY " : "")}{d.Look.ToString().ToUpperInvariant()} WORLD OF {(d.Carbon > 0 ? "CARBON" : d.Iron > .8 ? "IRON" : d.Kind.ToString().ToUpperInvariant())}", cWhite);
        if (here || Universe.Habitable(d)) a.Note((here ? "YOU ARE HERE" : "") + (here && Universe.Habitable(d) ? "   " : "") + (Universe.Habitable(d) ? "FIT TO LIVE ON" : ""), cGood);
        if (!here && MsShip != null && (FcNear(d.Name) != null || FcBack(d.Name) || TripPilot.Find(d.Name) != null)) a.Go("FLY THERE", () => MsAsk(d.Name));
        if (startScreen && !d.NoGround && (d.IsMoon || d.GameRadius >= PlanetDef.GridFrom)) a.Go("START HERE", () => { universeStr = mUni.ToString(); planetStr = d.At.Star == Universe.Sun ? d.Name.ToLowerInvariant() : $"{d.At.Star}:{d.At.Planet}{(d.At.Moon > 0 ? ":" + d.At.Moon : "")}"; ToggleMap(); });
        if ((d.NoGround || d.IsMoon || d.GameRadius >= PlanetDef.GridFrom) && d.Name != (mStar == mHome ? World.Planet.Name : null)) MapTeleport(a, d);
        if (here && Weather.Any && new V3(Camera.C.x, Camera.C.y, Camera.C.z) is var at)
        {
            var we = new FcBox("THE WEATHER WHERE YOU ARE"); l.Add(we); var now = WeatherWork.Near(at); we.Row("NOW", Weather.Name(now), cWhite).Row("", Weather.WindText(now, at)); if (wxCome == null || Environment.TickCount64 - wxAt > 5000 || (wxOf - at).Len > 3000) { wxAt = Environment.TickCount64; wxOf = at; wxCome = Weather.Coming(at); }
            foreach (var (sec, n) in wxCome) we.Row($"IN {FlightData.Time(sec)}", $"{Weather.Name(n)}, {n.Wind.Len * (1 + n.Gust) / 2:0} M/S"); if (wxCome.Count == 0) we.Note("NO CHANGE FOR A LONG TIME", cDim); we.Go(WeatherLook.OnMap ? "HIDE IT ON THE MAP" : "SHOW IT ON THE MAP", () => WeatherLook.OnMap = !WeatherLook.OnMap);
        }
        ShipList(l, b); var s = new FcBox("AT A GLANCE (LIFE-SIZE IN BRACKETS)"); l.Add(s); s.Row("RADIUS", MBoth(d.GameRadius / 1000, d.Scale)).Row("GRAVITY", $"{MNum(d.Gravity, thin)} M/S2 ({MNum(d.Gravity / PlanetBody.G0, thin)} G)");
        if (!gas) { s.Row("WARMTH, ON AVERAGE", $"{MNum(d.Temp - 273.15, "0")} C").Row("AIR", d.AirText.ToUpperInvariant(), d.Bar >= 1e-4 ? null : cBad); if (d.Life) s.Row("LIFE", "PLANTS AND ANIMALS", cGood); }
        s.Row("DAY, NOON TO NOON", Turning.DayText(d)).Row(d.IsMoon ? "FROM ITS PLANET" : "FROM ITS STAR", d.IsMoon ? MBoth(d.Round.GameKm, d.Scale) : $"{MNum(d.Distance, d.Distance < 10 ? "0.00" : "0.0")} AU");
        if (b.Moons.Count > 0) { var m = new FcBox(b.Moons.Count == 1 ? "ITS MOON" : $"ITS {b.Moons.Count} MOONS"); l.Add(m); foreach (var q in b.Moons) m.Pick(q.Label + (Universe.Habitable(q.Def) ? " *" : ""), $"R {PlanetDef.Length(q.Def.GameRadius).ToUpperInvariant()}, {N0(q.Def.Round.GameKm)} KM OFF", () => AboutGo(q), c: Universe.Habitable(q.Def) ? cGood : null); }
        var f = Fold("FOR A SHIP"); l.Add(f); f.Row("SPEED IN THE LOWEST ORBIT", $"{N0(esc / Math.Sqrt(2))} M/S").Row("TO ESCAPE IT", $"{N0(esc)} M/S ({MNum(esc * K / 1000)} KM/S)").Row("ITS PULL RULES TO", MBoth(d.GameReachKm, d.Scale)); if (!gas) f.Row("RADIATION ON IT", Radiation.Text(Radiation.Ground(d)).ToUpperInvariant().Replace('\u039C', '\u00B5'));
        var w = Fold("ITS WAY ROUND"); l.Add(w); if (d.IsMoon) w.Row("ONCE ROUND IN", $"{FlightData.Time(d.Round.GameMonth)} (LIFE-SIZE {MNum(d.Round.GameMonth * K / 86400)} DAYS)").Row("TILTED BY", $"{MNum(d.Round.Tilt, "0.0")} DEG"); else { w.Row("YEAR", Turning.YearText(d)).Row("LIFE-SIZE YEAR", $"{N0(d.YearHours / 24)} DAYS"); if (d.Oval > .05) w.Row("NEAREST / FARTHEST", $"{MNum(d.Distance * (1 - d.Oval))} / {MNum(d.Distance * (1 + d.Oval))} AU"); w.Row("ITS AXIS LEANS", $"{MNum(d.Tilt, "0.0")} DEG"); }
        w.Row("SUNLIGHT", $"{N0(d.Sunlight)} W/M2 ({MNum(d.Sunlight / PlanetDef.EarthSun)} X EARTH'S)"); if (d.Ring is { Thick: > 0 } g) w.Row("ITS RINGS", $"{MNum(g.In)} TO {MNum(g.Out)} RADII"); if (d.Comet) w.Row("ITS TAIL", Orrery.TailKm(d, b.At.Len / AUkm) is > 0 and var tail ? $"{MNum(tail / AUkm)} AU LONG" : "NONE: TOO FAR FROM ITS STAR");
        if (!gas)
        {
            var c = Fold("ITS GROUND"); l.Add(c); c.Row("SEA", d.Sea > 0 ? $"{MNum(d.Sea * 100, "0")}%{(d.Look == PlanetLook.Frozen ? ", FROZEN" : "")}" : d.Lakes > 0 ? $"{MNum(d.Lakes * 100, "0")}% LIQUID METHANE" : d.Buried is { water: > 0 } sea ? $"{N0(sea.water)} M DEEP, UNDER {N0(sea.ice)} M OF ICE" : "NONE").Row("MOUNTAINS TO", $"{N0(d.Mountains * d.High)} M"); if (d.Volcanoes > 0) c.Row("VOLCANOES TO", $"{N0(d.Volcanoes * d.High)} M");
            c.Row("CRATERS", d.Craters > .6 ? "EVERYWHERE" : d.Craters > .2 ? "MANY" : d.Craters > 0 ? "FEW" : "NONE"); if (d.Vents != GeyserKind.None) c.Row("GEYSERS", d.Vents switch { GeyserKind.Water => "WATER, FROM A SEA UNDER THE ICE", GeyserKind.Nitrogen => "NITROGEN, BY DAY", GeyserKind.Sulphur => "SULPHUR DIOXIDE", _ => "WHILE THE STAR IS NEAR" }, cGood);
            var ores = OreRules.Of(d); if (ores.Count > 0) { c = Fold("ORES IN IT, AGAINST EARTH", "ores"); l.Add(c); foreach (var (id, much) in ores.OrderByDescending(q => q.much)) c.Row(Blocks.DEFS[id].Name.ToUpperInvariant(), OreRules.Say(id, much), much >= 1.3 ? cGood : much < .1 ? cDim : null); }
        }
        var mk = Fold("WHAT IT IS MADE OF", "made"); l.Add(mk); mk.Row("MASS", $"{(d.Mass < .001 ? d.Mass.ToString("0.0E0", IC) : MNum(d.Mass, "0.000"))} EARTHS").Row("DENSITY", $"{MNum(d.Density / 1000)} T/M3"); if (!mk.Shut) MapMade(l, d); return l;
    }
    /// <summary>What it is made of: all of it, its crust by elements, what lies frozen on it, its air.</summary>
    static void MapMade(List<FcBox> l, PlanetDef d)
    {
        var c = Composition.Of(d); var b = new FcBox("ALL OF IT (BY WEIGHT)"); l.Add(b); if (c.All.Count == 0) b.Note("NOBODY CAN KNOW", cDim); foreach (var (what, pct) in c.All) b.Row(what.ToUpperInvariant(), Composition.Percent(pct));
        if (c.Air.Count > 0) { b = new FcBox(d.NoGround ? "ITS CLOUD TOPS (BY VOLUME)" : "ITS AIR (BY VOLUME, ITS MASS IN ALL)"); l.Add(b); double all = AirKg(d), mm = c.Air.Sum(q => q.pct * MolOf(q.what)); foreach (var (what, pct) in c.Air) b.Row(what.ToUpperInvariant(), d.NoGround || mm <= 0 ? Composition.Percent(pct) : $"{Composition.Percent(pct)}   {Big(all * pct * MolOf(what) / mm)}"); if (!d.NoGround && all > 0) b.Row("ALL OF IT", Big(all)); }
        if (c.Crust.Count > 0) { b = new FcBox("ITS CRUST"); l.Add(b); FcWrap(b, c.About, cWhite); foreach (var (what, pct) in c.Crust) if (pct >= .05) b.Row(what.ToUpperInvariant(), Composition.Percent(pct)); }
        if (c.Ices.Count > 0) { b = new FcBox("FROZEN WHERE IT IS COLDEST"); l.Add(b); b.Row("THERE, ON AVERAGE", $"{MNum(Composition.Coldest(d) - 273.15, "0")} C"); foreach (var (what, _) in c.Ices) b.Note(what.ToUpperInvariant(), cBlue); }
    }
    static List<FcBox> MapAboutStar()
    {
        long n = mStar; var l = new List<FcBox>(); var s = mStarIs; var a = new FcBox(StarName(n)); l.Add(a); a.Note($"{(s.What[0] is 'o' ? "AN" : "A")} {s.What.ToUpperInvariant()}", cWhite); if (n == mHome && !startScreen) a.Note("YOU ARE AT THIS STAR", cGood); V3 w = Universe.Where(mUni, n); if (n != mHome && mHome > 0) a.Row("FROM YOU", $"{MNum((w - Universe.Where(mUni, mHome)).Len, "N1")} LIGHT YEARS"); MapTeleport(a, PlanetDef.OfStar(new PlanetDef { Star = s }, new(mUni, n, 0)));
        var big = mSystem.Where(b => !b.Def.Little).ToList(); var little = mSystem.Where(b => b.Def.Little).ToList(); var p = new FcBox(big.Count == 0 ? "IT HAS NO PLANETS" : "ITS PLANETS   *: FIT TO LIVE ON"); l.Add(p);
        foreach (var b in big) p.Pick(b.Label + (Universe.Habitable(b.Def) ? " *" : ""), $"{(b.Def.Kind == PlanetKind.Gas ? "GAS GIANT" : b.Def.Carbon > 0 ? "CARBON" : b.Def.Iron > .8 ? "IRON" : b.Def.Look.ToString().ToUpperInvariant())}, {MNum(b.Def.Distance, b.Def.Distance < 10 ? "0.00" : "0.0")} AU{(b.Moons.Count > 0 ? $", {b.Moons.Count} MOON{(b.Moons.Count > 1 ? "S" : "")}" : "")}", () => AboutGo(b), c: Universe.Habitable(b.Def) ? cGood : null);
        if (little.Count > 0) { var q = Fold($"SMALL ONES ({little.Count})", "little"); l.Add(q); foreach (var b in little) q.Pick(b.Label, $"{b.Def.What.ToUpperInvariant()}, {MNum(b.Def.Distance, "0.0")} AU", () => AboutGo(b)); }
        var t = Fold("THE STAR ITSELF", "star"); l.Add(t); t.Row("MASS", $"{MNum(s.Mass, s.Mass > 1000 ? "N0" : "0.00")} SUNS").Row("RADIUS", s.Radius < .001 ? $"{MNum(s.Radius * 695700, s.Radius < 1e-4 ? "0.0" : "N0")} KM" : $"{MNum(s.Radius, s.Radius < .1 ? "0.0000" : s.Radius > 50 ? "N0" : "0.00")} SUNS").Row(s.Kind == StarKind.Hole ? "ITS DISC OF GAS" : "SURFACE", s.Kind == StarKind.Hole ? s.Fed > 0 ? "GLOWING" : "NONE: ONLY BENT STARLIGHT" : $"{N0(s.Heat)} K").Row("LIGHT", s.Light < 1e-9 ? "NONE" : $"{(s.Light < 1e-4 ? s.Light.ToString("0.0E0", IC) : MNum(s.Light, s.Light > 100 ? "N0" : s.Light < .01 ? "0.0000" : "0.000"))} SUNS").Row("AGE", s.Age < .5 ? $"{MNum(s.Age * 1000, s.Age < .01 ? "0.0" : "N0")} MILLION YEARS" : $"{MNum(s.Age, "0.0")} BILLION YEARS");
        if (s.Light > 1e-9) t.Row("LIGHT LIKE EARTH'S AT", $"{MNum(Math.Sqrt(s.Light), s.Light < .01 ? "0.0000" : "0.00")} AU"); if (s.Born > 0 && s.Kind > StarKind.Brown) t.Row("BORN WITH", $"{MNum(s.Born, "0.0")} SUNS"); if (s.Pulse > 0) t.Row("IT TURNS ONCE IN", $"{MNum(s.Pulse, "0.00")} S"); foreach (var q in mBelts) t.Row(q.Icy ? "BELT OF ICE" : "BELT OF STONES", $"{MNum(q.In, "0.0")} TO {MNum(q.Out, "0.0")} AU");
        var mk = Fold("WHAT IT IS MADE OF", "made"); l.Add(mk); if (!mk.Shut) MapMade(l, PlanetDef.OfStar(new PlanetDef { Star = s }, new(mUni, n, 0))); return l;
    }

    // ---------- search
    /// <summary>What is typed: worlds of the star shown, ships, a star by its number; under it the stars by kind and size.</summary>
    static List<FcBox> SearchBoxes()
    {
        var l = new List<FcBox>(); var a = new FcBox("GO TO A WORLD, A SHIP OR A STAR"); l.Add(a); a.Draw(1.7, (x, y, w) => { bool go = RowHit("SEARCH FIELD", x, y, w, 14 * fs, out bool hot); Rect(x, y, w, 14 * fs, 1, 1, 1, mTyping ? .24f : hot ? .16f : .1f); string t = mType.Length > 0 || mTyping ? mType + (mTyping && Environment.TickCount64 / 400 % 2 == 0 ? "_" : "") : "TYPE A NAME, OR A STAR'S NUMBER"; var c = mType.Length > 0 ? cWhite : cDim; Text(t, x + 4 * fs, y + 3.5 * fs, fs, c.R, c.G, c.B); if (go) mTyping = true; });
        foreach (var (name, what, act) in SearchHits().Take(8)) a.Pick(name, what, act); if (mType.Length > 0 && !SearchHits().Any()) a.Note("NOTHING OF THAT NAME HERE", cWarn); if (mType.Length == 0 && mBegan != null && mBegan.Star != mHome) a.Pick("WHERE YOU BEGAN", "", () => { SearchEnd(); GoStar(mBegan.Star); var b = mSystem.SelectMany(q => q.Moons.Prepend(q)).FirstOrDefault(q => q.Def.At is { } p && p.Planet == mBegan.Planet && p.Moon == mBegan.Moon); if (b != null) AboutGo(b); else { mPick = null; mPickStar = mStar; GoSystem(); } });
        l.AddRange(SfBoxes()); return l;
    }
    static void SearchEnd() { sfOpen = false; mTyping = false; mType = ""; mAbout = true; fcScroll = 0; }
    static IEnumerable<(string name, string what, Action act)> SearchHits()
    {
        string q = mType.Trim(); if (q.Length == 0) yield break; foreach (var b in mSystem.SelectMany(b => b.Moons.Prepend(b)).Where(b => b.Label.Contains(q)).OrderBy(b => b.Label.StartsWith(q) ? 0 : 1).ThenBy(b => b.Label.Length)) { var c = b; yield return (c.Label, c.Def.What.ToUpperInvariant(), () => { SearchEnd(); AboutGo(c); }); }
        if (MsShip != null) foreach (var v in Vessels.All.Where(v => v != Pilot.V && v.Count > 0 && v.Name.ToUpperInvariant().Contains(q))) { var o = v; yield return (o.Name.ToUpperInvariant(), "SHIP", () => { SearchEnd(); MsGo(MsDock); MsChoose(o); MsView(); }); }
        if (long.TryParse(q, out long n) && n > 0 && n <= Universe.MaxStar) yield return ($"STAR {n}", "BY ITS NUMBER", () => { SearchEnd(); GoStar(n); mPick = null; mPickStar = mStar; mWantDist = SystemKm() * 3.2; }); if ("THE SUN".Contains(q) && q.Length > 1 && mStar != Universe.Sun && (mHome == Universe.Sun || mSun)) yield return ("THE SUN", "STAR", () => { SearchEnd(); GoStar(Universe.Sun); mPick = null; mPickStar = mStar; GoSystem(); });
    }
}
