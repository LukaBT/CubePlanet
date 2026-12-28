namespace CubePlanet;

/// <summary>
/// How warm it is at a place, now. (It was one number for a whole planet.)
/// <list type="bullet">
/// <item><b>The year's mean there</b>: the one the ground was made with (<see cref="PlanetTerrain"/>: latitude, height over the sea, the land's own differences), so it is below freezing
/// where snow lies. Higher up it gets colder until the air no longer mixes (a quarter off on Earth; far more over Venus, whose air is deep: <see cref="Atmosphere.Cooler"/>).</item>
/// <item><b>The season</b>: by how much the sun that falls on this latitude in a day now differs from the year's mean, from the planet's tilt and how far round it is; half a season's month
/// late. Less by the sea, more in thin air; and nearer to its star on an oval orbit, warmer all over.</item>
/// <item><b>What a cold night costs</b>: hot ground sends out far more heat than cold ground saves (by its temperature^4), so where day and night are far apart it is colder on average than
/// the same sunlight, evenly spread, would make it: half a degree in a desert on Earth, 14 on Mars (<see cref="Uneven"/>).</item>
/// <item><b>The hour</b>: warmest two hours after noon. A few degrees in moist air, ten in a desert, forty on Mars, next to nothing under Venus's clouds or far from the star.</item>
/// <item><b>Underground</b> neither day nor season reaches; it gets warmer with depth, the more the hotter the planet is inside. <b>Water</b> follows the season slowly, to 4 C in the deep.</item>
/// <item><b>The air itself</b> freezes out on the ground before it gets any colder: Mars's winter pole stays at some -126 C (<see cref="Least"/>).</item>
/// <item><b>Without air</b> there is only the ground: as hot as the sun on it makes it, and at night as cold as a night that long lets it get (the Moon: 110 C and -178 C).</item>
/// </list>
/// What is hot close by (lava, a fire) is <see cref="HeatNear"/>'s: what one feels, not the air.
/// </summary>
public static class Climate
{
    const double Sigma = 5.670374e-8, AU = 149.598e6, Zero = 273.15;
    /// <summary>A place's temperature (K) and what it is the temperature of; the parts it is made of (K).</summary>
    public readonly record struct Now(double T, string Of, double Year, double Season, double Day, double Depth);

    /// <summary>Sunlight here now (W/m^2 straight on), without what hides the sun.</summary>
    static double Light { get { var s = World.Planet.Star; double d = Math.Max(Orrery.SunKm, 1) / AU; return PlanetDef.EarthSun * s.Light / (d * d); } }
    /// <summary>The share of a day's sunlight that falls on a level place (1: straight down all day): latitude and the sun's height over the equator, by their sines.</summary>
    internal static double Daily(double sinLat, double sinSun)
    {
        double cl = Math.Sqrt(Math.Max(0, 1 - sinLat * sinLat)), cs = Math.Sqrt(Math.Max(0, 1 - sinSun * sinSun)), a = sinLat * sinSun, b = cl * cs, h = a >= b ? Math.PI : a <= -b ? 0 : Math.Acos(-a / Math.Max(b, 1e-12)); return (h * a + b * Math.Sin(h)) / Math.PI;
    }
    internal static double Yearly(double sinLat, double sinTilt) { double s = 0; const int n = 24; for (int i = 0; i < n; i++) s += Daily(sinLat, sinTilt * Math.Sin((i + .5) * 2 * Math.PI / n)); return s / n; }
    /// <summary>The sun's hour angle at a place (radians, 0 at noon, + after it).</summary>
    static double Hour(V3 u) => Math.Atan2(Sky.SUN.Z, Sky.SUN.X) - Math.Atan2(u.Z, u.X);

    /// <summary>Outside at p (the world's frame, m), whatever room may be there.</summary>
    public static Now At(V3 p, bool shade = false, bool water = true)
    {
        double r = Math.Max(p.Len, 1), h = r - World.R; V3 u = p / r; var pl = Atmosphere.Planet; var d = World.Planet; double ground = 0; bool sea = false, rock = World.Rock;
        if (rock) ground = World.Moon.Far(p) - World.R; else if (!World.Void) { PlanetTerrain.Land(u.X, u.Y, u.Z, 0); /* (without its lakes: a metre of water more or less is nothing here, and a ship in flight asked for a new map of them each second, 20 ms and more of the game's own thread) */ ground = TerrainGen.gH; sea = ground < 0 && (d.Sea > 0 || SeaId != Water); }
        if (Atmosphere.Outside(r).IsVacuum || World.Void) return Bare(p, u, r, h - ground, shade, pl);

        // ---------- the year, and how high up
        bool own = Atmosphere.Own != null; double shift = own ? 0 : pl.T - Atmosphere.Presets[0].T;
        // ---------- season and hour
        double sl = u.Y, tilt = Math.Sin(Orrery.Tilt), sun = d.IsMoon ? Sky.SUN.Y : tilt * Math.Sin(Orrery.Angle - .5), near = d.Distance * AU / Math.Max(Orrery.SunKm, 1); var here = Of(u, h, ground, sea); double year = here.Year, uneven = here.Uneven;
        double season = here.Season(Daily(sl, sun) - Yearly(sl, tilt), near * near - 1), cz = High(sl, Sky.SUN.Y, Hour(u)), day = here.Span * (cz * (1 - .5 * Orrery.Eclipse) - Daily(sl, Sky.SUN.Y)) / .68;
        if (Under(u, h, ground, year) is { } shut) return shut;
        // ---------- under water, under ground
        if (h < 0 && sea && h > ground || water && (h < Math.Max(0, ground) + 30 || Known(p)) && Underwater(p)) // (well over the land only water somebody brought there: not a reason to work out all the land under a ship)
        {
            double top = Math.Max(Zero - 1.8, year + season * .4 + day * .1), deep = Math.Max(0, sea ? -h : 0); if (SeaId != Water) return new(year, BlockAccess.GetAt(p.X, p.Y, p.Z) == Water ? "WATER" : "METHANE", year, 0, 0, deep); return new(d.Temp > 260 ? Zero + 4 + (top - Zero - 4) * Math.Exp(-deep / 45) : top, "WATER", year, season, day, deep);
        }
        double under = Math.Max(0, ground - h - 1); if (under <= 0) { double t = year + season + day, least = Least(r, pl); return new(Math.Max(t, least), "AIR", year, season, day, 0); }
        year = Zero + shift + PlanetTerrain.YearMean(u, Math.Max(0, ground)) - uneven; return new(Math.Max(year + season * Math.Exp(-under / 12) + day * Math.Exp(-under / 3), Least(r, pl)) + Inside(under), "AIR", year, season, day, under);
    }
    /// <summary>What of a place's warmth does not change (K): the year's mean, what a cold night took from it (gone from it already), how much the season does to it, how much being nearer to the star, how much the hour.</summary>
    internal readonly record struct Place(double Year, double Uneven, double Sun, double Near, double Span)
    {
        public double Season(double sun, double near) => Math.Clamp(Sun * sun, -.3 * (Year + Uneven), .3 * (Year + Uneven)) + Near * near;
        /// <summary>The temperature (C) at an hour like that.</summary>
        public double At(in Then t) => Year - Zero + Season(t.Sun, t.Near) + Span * t.Day;
    }
    /// <summary>What an hour does at a latitude and longitude: the sun of the season against the year's, how much nearer the star is, the hour of the day.</summary>
    internal readonly record struct Then(double Sun, double Near, double Day);
    /// <summary>The same at another hour (u: a direction from the middle): with <see cref="Place"/> how warm it was or will be somewhere, for next to nothing.</summary>
    internal static Then When(V3 u, double hours) => When(u, Orrery.SunThen(hours));
    internal static Then When(V3 u, (double sun, double decl, double late, double km) then)
    {
        var (sun, decl, late, km) = then; double near = World.Planet.Distance * AU / Math.Max(km, 1), sl = u.Y; return new(Daily(sl, late) - Yearly(sl, Math.Sin(Orrery.Tilt)), near * near - 1, (High(sl, decl, sun - Math.Atan2(u.Z, u.X)) - Daily(sl, decl)) / .68);
    }
    /// <summary>How straight down the sun shines on level ground, two hours late.</summary>
    static double High(double sinLat, double sinSun, double hour) => Math.Max(0, sinLat * sinSun + Math.Sqrt(Math.Max(0, (1 - sinLat * sinLat) * (1 - sinSun * sinSun))) * Math.Cos(hour - Math.PI / 6));
    /// <summary>In the air at a place, h over the sea's level, the ground there that high.</summary>
    internal static Place Of(V3 u, double h, double ground, bool sea)
    {
        // the year, and how high up
        var pl = Atmosphere.Planet; var d = World.Planet; double shift = Atmosphere.Own != null ? 0 : pl.T - Atmosphere.Presets[0].T, bar = Math.Max(pl.Bar, 1e-4), low = Zero + shift + PlanetTerrain.YearMean(u, 0), high = Zero + shift + PlanetTerrain.YearMean(u, Math.Max(0, h)), year = Math.Max(high, low * Math.Min(.75, Atmosphere.Cooler(World.R + h)));
        double light = d.Sunlight / PlanetDef.EarthSun, moist = sea ? 1 : d.Sea > 0 ? PlanetTerrain.Moist(u, ground) : 0, sl = u.Y, year1 = Math.Clamp(Math.Pow(d.YearHours / 8766, .3), .3, 2), k = 150 * (1 - .68 * moist) * light * Math.Clamp(Math.Pow(bar, -.2), .4, 3) * year1;
        double swing = Math.Min(.22 * year, (sea ? 1.2 : 3 + 8 * (1 - moist)) * light * Math.Clamp(Math.Pow(bar, -.5), .02, 14) * Math.Clamp(Math.Sqrt(d.Day / 24), .4, 2.5)), uneven = Uneven(swing * Math.Sqrt(Math.Max(0, 1 - sl * sl)), year);
        return new(year - uneven, uneven, k, year * .125 * (1 - .5 * moist), swing * Math.Exp(-Math.Max(0, h - Math.Max(ground, 0)) / 900));
    }
    /// <summary>On the ground there (what <see cref="At"/> says two metres over it).</summary>
    internal static Place OnGround(V3 u, double h) { double was = TerrainGen.gH; PlanetTerrain.Land(u.X, u.Y, u.Z, 0); double ground = TerrainGen.gH; TerrainGen.gH = was; return Of(u, h, ground, ground < 0 && (World.Planet.Sea > 0 || SeaId != Water)); }
    /// <summary>The temperature (K) at which this air begins to freeze out: the heat that sets free keeps the ground from getting any colder (never over the planet's own mean, which its air was
    /// made for).</summary>
    static double Least(double r, Atmosphere.Preset pl)
    {
        var a = Atmosphere.Outside(r); var c = pl.Make; double all = c.Sum(); if (all <= 0) return 0;
        double Of(int gas, int ice) { double bar = a.Bar * c[gas] / all; return bar < 1e-6 ? 0 : ice == 0 ? Frost.DryIceAt(bar) : Frost.GoesAt(ice, bar); } return Math.Min(pl.T, Math.Max(Of(Substance.CO2, 0), Of(Substance.N2, Blocks.NitrogenIce)));
    }
    /// <summary>How much colder (K) than evenly lit it is on average where the air goes up and down by so much in a day, at about year K. The ground under it goes half as far again; the
    /// mean of its T^4 is what the sun gives, so the mean of T is lower by 3/2 of its variance over T (a day's, the sun up half of it: .386 of the way from night to noon, squared).</summary>
    internal static double Uneven(double swing, double year) { double off = .386 * 1.5 * swing / .68; return 1.5 * off * off / year; }
    /// <summary>In the ice over a sea (PlanetTerrain.IceOver), in that sea, and in the rock under one shut in: from the cold on top to where ice melts, evenly by its logarithm, as ice lets heat
    /// through the better the colder it is. Null: not there.</summary>
    static Now? Under(V3 u, double h, double ground, double year)
    {
        if (h > Math.Max(0, ground) + 30) return null; /* (over it, whatever there is: not looked at, with its lakes) */ double ice = PlanetTerrain.IceOver(u, out double from, out double to, out double bottom); if (ice < 2 || h > from - 1) return null; year = Math.Min(year, Zero);
        if (h > to) return new(year * Math.Pow(Zero / year, (from - h) / ice), "ICE", year, 0, 0, from - h); if (h > bottom) return new(Zero, "WATER", year, 0, 0, from - h); return PlanetTerrain.Ocean ? new(Zero + Inside(bottom - h), "ROCK", year, 0, 0, from - h) : null;
    }
    /// <summary>Is the land at p loaded, or changed by somebody?</summary>
    static bool Known(V3 p) { int b = P2b(p.X, p.Y, p.Z); if (b < 0) return false; long k = ck(b, PF, PX >> 5, PY >> 5, PZ >> 5); return chunks.ContainsKey(k) || ecount.ContainsKey(k); }
    static bool Underwater(V3 p) { int b = BlockAccess.GetAt(p.X, p.Y, p.Z); return b > 0 && LIQ[b] && b != Lava; }
    /// <summary>How much warmer it is so far under the ground (K): 25 a kilometre on Earth, life-size, as heights are scaled; less in a small planet that has cooled.</summary>
    static double Inside(double m) { var d = World.Planet; return Math.Min(1500, m * .025 / d.High * Math.Clamp(Math.Pow(d.Mass, .35), .02, 1.6) * (d.Kneaded > .02 || d.Cracked ? 4 : d.Volcanic ? 1 : .6)); }

    /// <summary>Without air: the ground's surface, or a thing floating over it.</summary>
    static Now Bare(V3 p, V3 u, double r, double over, bool shade, Atmosphere.Preset pl)
    {
        var d = World.Planet; double light = Light * (1 - Orrery.Eclipse), sunny = shade || !Sky.Sunlit(p) ? 0 : 1;
        if (over > 40 || World.Void && !World.Rock)
        {   // a grey ball: sunlight on a quarter of it, and what the body under it gives off
            double seen = .5 * (1 - Math.Sqrt(Math.Max(0, 1 - Math.Pow(Math.Min(1, World.R / r), 2)))), t = d.Kind == PlanetKind.Star ? 0 : d.Temp; return new(Math.Max(2.7, Math.Pow(light * sunny * .7 / (4 * Sigma) + seen * Math.Pow(t, 4), .25)), sunny > 0 ? "IN SUNLIGHT" : "IN SHADOW", 0, 0, 0, 0);
        }
        double full = Math.Pow(d.Sunlight * .88 / Sigma, .25), cold = full * Math.Clamp(.25 * Math.Pow(708 / Math.Max(1, d.Day), .25), .15, .6) * Math.Pow(Math.Max(.01, 1 - u.Y * u.Y), .125), up = World.Rock ? Math.Max(.25, M.Dot(u, Sky.SUN)) : Math.Max(0, M.Dot(u, Sky.SUN));
        if (d.Tides > 0) cold = Math.Pow(Math.Pow(cold, 4) + d.Tides / Sigma, .25); double warm = Math.Pow(Math.Pow(cold, 4) + light * .88 * up * sunny / Sigma, .25); if (over > -1) return new(Math.Max(2.7, warm), "GROUND", 0, 0, 0, 0);
        double mean = Math.Pow(Math.Pow(full * .62 * Math.Pow(Math.Max(.01, 1 - u.Y * u.Y), .125), 4) + d.Tides / Sigma, .25), k = Math.Exp(over + 1); if (over < -6 && Under(u, r - World.R, r - World.R - over, mean) is { } shut) return shut; return new(mean + (warm - mean) * k + Inside(-over - 1), "ROCK", mean, 0, 0, -over);
    }

    /// <summary>The time of year at a latitude (u's), by name; null: there is none to speak of.</summary>
    public static string SeasonName(V3 u)
    {
        if (World.Planet.Kind == PlanetKind.Star || World.Planet.IsMoon || Math.Sin(Orrery.Tilt) < .08) return null; int q = (int)Math.Floor(Orrery.Angle / (Math.PI / 2)); q = ((q % 4) + 4 + (u.Y < 0 ? 2 : 0)) % 4; return q switch { 0 => "SPRING", 1 => "SUMMER", 2 => "AUTUMN", _ => "WINTER" };
    }
}

/// <summary>
/// What is hot near the player's head: lava, magma, a furnace's mouth, a coal generator's fire. Each sends out heat by its temperature^4 and the area one sees of it, falling with the square of
/// the distance; blocks in between stop it. What one feels is where that and the air round one (or nothing but one's own glow, without air) come into balance.
/// </summary>
public static class HeatNear
{
    const int Out = 10, Side = 2 * Out + 1, All = Side * Side * Side, AFrame = 1600;
    static int next = All; static V3 from, ex, ey, ez; static Vessel on; static readonly byte[] hot = new byte[All], full = new byte[All]; static double flux; static string what;
    /// <summary>Heat on one now (W/m^2 of one's skin, all round); the hottest thing it comes from.</summary>
    public static double Flux => flux; public static string What => what;
    /// <summary>Surface temperature (K) and how much of a block's face is that hot.</summary>
    static readonly (string name, double t, double area)[] Kinds = { (null, 0, 0), ("LAVA", 1273, 1), ("MAGMA", 700, 1), ("A FIRE", 1150, .12), ("A HOT OVEN", 900, .06) };
    static byte[] kind; static byte[] KindOf()
    {
        var a = new byte[DEFS.Length]; for (int i = 1; i < DEFS.Length; i++) if (DEFS[i] is { } d) { string n = d.FullName ?? ""; n = n[(n.IndexOf(':') + 1)..]; a[i] = (byte)(n == "lava" ? 1 : n == "magma_block" ? 2 : d.Behavior is "smelting" or "coal_generator" ? 3 : d.Behavior == "electric_furnace" ? 4 : 0); } return a;
    }
    public static void Reset() { next = All; flux = 0; what = null; }

    /// <summary>Looks a little further round the head each frame; a whole look takes six.</summary>
    public static void Step(V3 head, Vessel v)
    {
        kind ??= KindOf(); if (next >= All) { next = 0; from = head; on = v; if (v != null) (ex, ey, ez) = (v.Ex, v.Ey, v.Ez); else { ey = M.Nrm(head); ex = M.Nrm(M.Cross(Math.Abs(ey.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0), ey)); ez = M.Cross(ex, ey); } }
        int end = Math.Min(All, next + AFrame); for (; next < end; next++)
        {
            V3 w = from + ex * (next % Side - Out) + ey * (next / Side % Side - Out) + ez * (next / (Side * Side) - Out); int id = World.Void ? 0 : BlockAccess.GetAt(w.X, w.Y, w.Z); BlockPos at = default; bool ship = false;
            if (id == 0 && on != null && Vessels.All.Contains(on)) { on.CellAtLocal(on.ToLocal(w), out int x, out int y, out int z); id = on.Get(x, y, z); if (id != 0) { ship = true; if (kind[id] > 2) at = on.At(x, y, z); } }
            int k = id < kind.Length ? kind[id] : 0; if (k > 2 && !(ship || BlockPos.TryAt(w.X, w.Y, w.Z, out at)) || k > 2 && !Lit(id, at)) k = 0; hot[next] = (byte)k; full[next] = (byte)(id != 0 && (k == 1 || AIRT[id]) ? 1 : 0);
        }
        if (next >= All) Sum(head);
    }
    static bool Lit(int id, BlockPos at) => DEFS[id].State.Find("lit") is { } f && f.Value((uint)at.State) != 0;
    static int I(int x, int y, int z) => x + Out + Side * (y + Out + Side * (z + Out));
    static void Sum(V3 head)
    {
        double sum = 0, most = 0; string top = null; V3 d0 = head - from, me = new(M.Dot(d0, ex), M.Dot(d0, ey), M.Dot(d0, ez)); Span<double> by = stackalloc double[Kinds.Length];
        for (int z = -Out; z <= Out; z++) for (int y = -Out; y <= Out; y++) for (int x = -Out; x <= Out; x++)
                {
                    int k = hot[I(x, y, z)]; if (k == 0) continue; V3 d = me - new V3(x, y, z); double r = Math.Max(d.Len, .8); if (r > Out + .5) continue; d = d / r; double seen = 0;
                    void Face(int ax, int ay, int az) { double c = d.X * ax + d.Y * ay + d.Z * az; if (c <= 0) return; int nx = x + ax, ny = y + ay, nz = z + az; if (Math.Abs(nx) > Out || Math.Abs(ny) > Out || Math.Abs(nz) > Out || full[I(nx, ny, nz)] == 0) seen += c; }
                    Face(1, 0, 0); Face(-1, 0, 0); Face(0, 1, 0); Face(0, -1, 0); Face(0, 0, 1); Face(0, 0, -1); if (seen <= 0) continue;
                    bool open = true; for (double s = 1; s < r - .7 && open; s += .5) { V3 q = new V3(x, y, z) + d * s; int a = (int)Math.Round(q.X), b = (int)Math.Round(q.Y), c = (int)Math.Round(q.Z); if ((a, b, c) != (x, y, z) && Math.Abs(a) <= Out && Math.Abs(b) <= Out && Math.Abs(c) <= Out && full[I(a, b, c)] != 0 && (a, b, c) != ((int)Math.Round(me.X), (int)Math.Round(me.Y), (int)Math.Round(me.Z))) open = false; }
                    if (!open) continue; var (_, t, area) = Kinds[k]; double q0 = 5.670374e-8 * Math.Pow(t, 4) * area * seen / (Math.PI * r * r) / 4; sum += q0; by[k] += q0;
                }
        for (int k = 1; k < by.Length; k++) if (by[k] > most) { most = by[k]; top = Kinds[k].name; }
        flux = Math.Min(sum, 5.670374e-8 * Math.Pow(1273, 4) / 2); what = top;
    }
    /// <summary>What one feels (K) in air of that temperature and pressure, with the heat near.</summary>
    public static double Feels(double air, double bar) => Feels(air, bar, flux);
    public static double Feels(double air, double bar, double q)
    {
        if (q < 1) return air; double c = 10 * Math.Min(4, Math.Sqrt(Math.Max(0, bar))), s = 5.670374e-8, lo = air, hi = 1500; for (int i = 0; i < 30; i++) { double t = (lo + hi) / 2; if (c * (t - air) + s * (Math.Pow(t, 4) - Math.Pow(air, 4)) < q) lo = t; else hi = t; } return lo;
    }
}
