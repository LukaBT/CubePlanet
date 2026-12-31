using OpenTK.Windowing.GraphicsLibraryFramework;

namespace CubePlanet;

/// <summary>
/// The universe map (key M; from the start screen too, for the universe typed there): one view from all the stars down to a moon's craters. The wheel zooms, a drag turns it, a
/// click picks a star, planet or moon and shows all there is to know about it, a second click goes close to it.
/// <para><b>Places</b> are life-size km in the star's axes (<see cref="Orrery.PlanetKm"/>), from the star in the middle of the view, at the universe's clock: the same ones the ships fly
/// by. <b>Stars</b>: there are 10^15 of them, so of those round the view as many as fill it are shown: close by all, farther out one cube of space in eight, in 64 and so on, always
/// real ones. <b>Pictures</b> of planets are drawn from their own ground, one at a time, by another run of the game (<see cref="GroundTiles"/>); till then they are one colour.</para>
/// </summary>
public static partial class UI
{
    /// <summary>The mass of a body's air (kg, the real body's): its pressure over all its surface, over its gravity.</summary>
    internal static double AirKg(PlanetDef d) { double r = d.RadiusE * PlanetDef.EarthKm * 1000; return d.Bar * 1e5 * 4 * Math.PI * r * r / Math.Max(d.Gravity, 1e-6); }
    static double MolOf(string name) { int i = Array.IndexOf(Substance.Names, name.ToLowerInvariant()); return i >= 0 ? Substance.M[i] : name == "Methane" ? .016 : name == "Helium" ? .004 : .029; }
    static string Big(double kg) => kg <= 0 ? "0 KG" : kg < 1e6 ? Mass.Text(kg).ToUpperInvariant() : $"{kg / Math.Pow(10, Math.Floor(Math.Log10(kg))):0.00}E{Math.Floor(Math.Log10(kg)):0} KG";
    public static bool mapOpen;
    const double LightYear = 9.4607e12, AUkm = 149.598e6, MapTan = .4142; // (45 degrees high)
    sealed class MapBody
    {
        public PlanetDef Def; public SkyBody Sky; public MapBody Planet; public V3 At, Plain; public double X, Y, Depth, Px; public bool Seen; public List<MapBody> Moons = new(); public string Label; public V3[] Way; public double WayAt; /* (its way round, from its star or planet, and when that was worked out) */
        public double RadiusKm => Def.RadiusE * PlanetDef.EarthKm;
    }
    readonly record struct MapStar(long N, V3 Ly, float R, float G, float B, float Size);
    static int mUni; static long mStar, mHome; static Place mBegan; static bool mSun; static Star mStarIs; static List<MapBody> mSystem = new(); static List<Universe.Belt> mBelts = new();
    /// <summary>The body in the middle of the view (null: the star), the one picked (or the star: mPickStar).</summary>
    static MapBody mBody, mPick; static long mPickStar = long.MinValue;
    static double mYaw = .6, mPitch = .5, mDist, mWantDist; static V3 mOff, mMid, mToCam, mRight, mUp; static double mCx; static double? mWantYaw, mWantPitch; static bool mDown, mMoved; static double mPx, mPy, mScale; static long mLastClick; static object mLastHit; static string mType = ""; static bool mTyping; static double mLast; /// <summary>The place of the ground (its own axes) the view stands over: it goes on with the ground as that turns.</summary>
    static V3? mStick; static string mWorld;
    static MapStar[] mStars = Array.Empty<MapStar>(); static (V3 at, double r, int k, int uni) mStarsFor, mAsked; static Task<MapStar[]> mStarTask;

    static string StarName(long n) => n == Universe.Sun ? "THE SUN" : n == Universe.Middle ? $"THE MIDDLE OF UNIVERSE {mUni}" : $"STAR {mUni}-{n}";
    /// <summary>The universe and the star this game is at; on the start screen those of what is typed there.</summary>
    static (int uni, long star) MapHere() { var p = World.Planet.Round?.Planet ?? World.Planet; var at = startScreen ? PickedPlace() : p.At ?? Universe.RealPlace(p.Name); return at == null ? (1, Universe.Sun) : (at.Universe, at.Star); }
    public static void ToggleMap()
    {
        if (mapOpen) { mapOpen = false; mTyping = false; fcTyping = null; bDrag = -1; MapKeep(); return; }
        sfOpen = false; CloseScreen(); CloseFlightComputer(); settingsOpen = false; toastT = 0; mapOpen = true; mLast = 0; var (u, s) = MapHere(); mUni = u; mHome = s; mBegan = startScreen ? null : Began(); mAbout = false; mStick = null; mType = ""; if (mPage != MsBurns) mPage = MsMenu; MsForget(); lSpot = null; lSay = null; MsChoose(null); mSun = s == Universe.Sun || mBegan?.Star == Universe.Sun; mStarsFor = default; mStars = Array.Empty<MapStar>(); mMid = new V3(); mStar = s; mDist = 0; GoStar(s); mOff = new V3(); if (MapAsLeft()) return;
        var at = startScreen ? PickedPlace() : null; var here = startScreen ? mSystem.SelectMany(b => b.Moons.Prepend(b)).FirstOrDefault(b => b.Def.At == at) : HereBody(); mPick = here; mPickStar = here == null ? s : long.MinValue; mDist = mWantDist = SystemKm() * 3.2; fcScroll = 0; mWorld = World.Planet.Name; if (here != null && !startScreen) { if (MsShip != null) MsView(); else GoBody(here, true); mDist = mWantDist * 2.2; mOff = new V3(); }
    }
    /// <summary>What was picked and looked at when the map was closed: it opens there again, as long as it is the same save (another one, or the start screen: on where one is).</summary>
    static (string save, int uni, long star, string pick, long pickStar, string body, double dist, double yaw, double pitch)? mLeft;
    static string MapSave => startScreen ? "" : WorldSave.Home ?? WorldSave.Current ?? "-";
    static void MapKeep() { if (!startScreen) mLeft = (MapSave, mUni, mStar, mPick?.Def.Name, mPickStar, mBody?.Def.Name, mWantDist, mWantYaw ?? mYaw, mPitch); }
    /// <summary>What is picked on the map, and what stands in its middle.</summary>
    internal static (string pick, string body, double km) MapPicked => (mPick?.Def.Name, mBody?.Def.Name, mWantDist);
    static bool MapAsLeft()
    {
        if (startScreen || mLeft is not { } k || k.save != MapSave || k.uni != mUni) return false; if (k.star != mStar) GoStar(k.star); MapBody Named(string n) => n == null ? null : mSystem.SelectMany(b => b.Moons.Prepend(b)).FirstOrDefault(b => b.Def.Name == n);
        mPick = Named(k.pick); mPickStar = mPick == null ? k.pickStar == long.MinValue ? mStar : k.pickStar : long.MinValue; mBody = Named(k.body); mOff = new V3(); mDist = mWantDist = k.dist; mYaw = k.yaw; mWantYaw = mWantPitch = null; mPitch = k.pitch; fcScroll = 0; return true;
    }
    /// <summary>Where this save began, when one is in another world of it now.</summary>
    static Place Began()
    {
        if (WorldSave.Home == null || WorldSave.Current == WorldSave.Home) return null; try { var d = WorldSave.PlanetOf(WorldSave.ReadInfo(WorldSave.Home)); return d == null ? Universe.RealPlace("Earth") : d.At ?? Universe.RealPlace(d.Name); } catch { return null; }
    }
    /// <summary>Straight there: alone, or with the ship one sits in.</summary>
    static void MapTeleport(FcBox a, PlanetDef d)
    {
        if (startScreen) return; void Act(bool ship) { ToggleMap(); if (!GameMode.Not(NoTeleport)) Travel.Want(d, ship); } if (Travel.HasShip) a.Buttons(("TELEPORT ME", false, () => Act(false)), ("TELEPORT WITH MY SHIP", false, () => Act(true))); else a.Buttons(("TELEPORT ME", false, () => Act(false)));
    }
    static double SystemKm() => mSystem.Count == 0 ? AUkm : mSystem.Where(b => !b.Def.Little).Select(b => b.Def.Distance).DefaultIfEmpty(1).Max() * AUkm;
    /// <summary>A star goes into the middle: its planets and moons with it.</summary>
    static void GoStar(long n)
    {
        if (n == 0 && mSun) n = Universe.Sun; V3 was = mMid + Universe.Where(mUni, mStar) * LightYear; mStar = n; mStarIs = Universe.StarOf(mUni, n); mBelts = Universe.Belts(mUni, n); mSystem = new(); mBody = null; bool own = !startScreen;
        foreach (var p in Universe.Planets(mUni, n))
        {
            var d = !own ? p : n == mHome && (World.Planet.Round?.Planet ?? World.Planet) is var at && at.Name == p.Name ? at with { At = p.At } : Travel.Known(p); var b = new MapBody { Def = d, Sky = new SkyBody(d, false), Plain = Orrery.Plain(d), Label = d.Name.ToUpperInvariant() }; mSystem.Add(b);
            foreach (var m in Universe.Moons(p)) { var md = m with { Round = m.Round with { Planet = d } }; b.Moons.Add(new MapBody { Def = md, Sky = new SkyBody(md, true), Planet = b, Plain = Orrery.Plain(md), Label = md.Name.ToUpperInvariant() }); }
        }
        Glide(was - Universe.Where(mUni, n) * LightYear);
    }
    /// <summary>The view comes from where it was to its new middle, from no farther than a few screens.</summary>
    static void Glide(V3 off) => mOff = mDist > 0 && off.Len > mDist * 3 ? M.Nrm(off) * (mDist * 3) : off;
    /// <summary>A body goes into the middle (null: the star); near: up close.</summary>
    static void GoBody(MapBody b, bool near) { V3 was = mMid; mBody = b; Glide(was - (b?.At ?? new V3())); if (near) mWantDist = (b?.RadiusKm ?? mStarIs.Radius * 695700) * 5; if (near && b != null) mWantYaw = Math.Atan2(-b.At.X, -b.At.Z) + .7; } // (its day side towards us)
    static void GoSystem() { GoBody(null, false); mWantDist = SystemKm() * 3.2; }
    static MapBody HereBody()
    {
        var w = World.Planet; if (startScreen || mStar != mHome || w.Kind == PlanetKind.Star) return null; var p = w.Round?.Planet ?? w; var b = mSystem.FirstOrDefault(q => q.Def.Name == p.Name); return w.IsMoon ? b?.Moons.FirstOrDefault(q => q.Def.Name == w.Name) : b;
    }

    // ---------- where things are on the screen
    static bool MapAt(V3 p, out double x, out double y, out double depth)
    {
        if (mFlatOn) { depth = 1; V3 q = p - fBody.At; var (ax, ay, az) = Orrery.AxesOf(fBody.Def, fBody.Sky, startScreen ? 0 : Orrery.Hours); (x, y) = FlatAt(new V3(M.Dot(q, ax), M.Dot(q, ay), M.Dot(q, az))); return true; }
        V3 v = p - mMid; depth = mDist - M.Dot(v, mToCam); if (depth <= mDist * 1e-4) { x = y = 0; return false; } double k = mScale / depth; x = mCx + M.Dot(v, mRight) * k; y = H / 2.0 - M.Dot(v, mUp) * k; return true;
    }
    /// <summary>The other ships drawn, where: to be clicked.</summary>
    static readonly List<(Vessel v, double x, double y)> mShips = new();
    static void MapPath(IEnumerable<V3> ps, double w, Col c, double a)
    {
        double px = 0, py = 0; bool had = false; foreach (V3 p in ps) { bool ok = MapAt(p, out double x, out double y, out _) && Math.Abs(x) < 1e7 && Math.Abs(y) < 1e7; if (ok && had) GLine(px, py, x, y, w, c, a); had = ok; px = x; py = y; }
    }
    /// <summary>The whole way round of a body, its points closer together near where it is now.</summary>
    static IEnumerable<V3> MapOrbit(MapBody b, double hours)
    {
        double round = b.Planet == null ? b.Def.YearHours : Orbit.Month(b.Def.Round.Km, b.Def.Round.Planet.Mass) / 3600; if (b.Way == null || Math.Abs(hours - b.WayAt) > round * 1e-4) { b.Way = MapOrbitNow(b, hours); b.WayAt = hours; } // (worked out anew each frame they took 3 ms, all of them hardly another than the last)
        return b.Planet == null ? b.Way : b.Way.Select(p => p + b.Planet.At);
    }
    static V3[] MapOrbitNow(MapBody b, double hours)
    {
        if (b.Planet == null && b.Def.Oval > .5)
        {   // a comet's: by how far round it is as seen from its orbit's middle, or it would turn its corner by the star in two steps
            const int K = 220; var c = new V3[2 * K + 1]; double e = b.Def.Oval, year = b.Def.YearHours, mean = 2 * Math.PI * hours / year + b.Sky.Start, E0 = Math.IEEERemainder(mean, 2 * Math.PI), a0 = E0 - e, a1 = E0 + e; for (int i = 0; i < 40; i++) { double m = (a0 + a1) / 2; if (m - e * Math.Sin(m) < E0) a0 = m; else a1 = m; }
            for (int i = -K; i <= K; i++) { double s = i / (double)K, E = a0 + Math.PI * s * (.25 + .75 * s * s); c[i + K] = Orrery.PlanetKm(b.Def, b.Sky.Start, hours + (E - e * Math.Sin(E) - (a0 - e * Math.Sin(a0))) / (2 * Math.PI) * year); } return c;
        }
        const int N = 90; var l = new V3[2 * N + 1]; double half = (b.Planet == null ? b.Def.YearHours : Orbit.Month(b.Def.Round.Km, b.Def.Round.Planet.Mass) / 3600) / 2;
        for (int i = -N; i <= N; i++) { double s = i / (double)N, h = hours + half * s * s * s; l[i + N] = b.Planet == null ? Orrery.PlanetKm(b.Def, b.Sky.Start, h) : Orrery.MoonKm(b.Sky, h); } return l;
    }
    static void MapDisc(double cx, double cy, double rad, float r, float g, float b, float a)
    {
        if (cx + rad < 0 || cy + rad < 0 || cx - rad > W || cy - rad > H || rad > 4e4) return; int n = Math.Clamp((int)(rad * .8), 10, 96);
        for (int i = 0; i < n; i++) { double p = i * 2 * Math.PI / n, q = (i + 1) * 2 * Math.PI / n; Tri(cx, cy, cx + Math.Cos(p) * rad, cy + Math.Sin(p) * rad, cx + Math.Cos(q) * rad, cy + Math.Sin(q) * rad, r, g, b, a); }
    }
    static void MapRing(double cx, double cy, double rad, double w, Col c, double a, bool dash = false)
    {
        if (rad is > 2e5 or < 2) return; int n = Math.Clamp((int)(rad * .6), 24, 240); for (int i = 0; i < n; i++) if (!dash || i % 2 == 0) { double p = i * 2 * Math.PI / n, q = (i + 1) * 2 * Math.PI / n; GLine(cx + Math.Cos(p) * rad, cy + Math.Sin(p) * rad, cx + Math.Cos(q) * rad, cy + Math.Sin(q) * rad, w, c, a); }
    }

    /// <summary>A giant's ring, the half behind it or the one before it.</summary>
    static void MapGiantRing(MapBody b, bool before)
    {
        var g = b.Def.Ring; if (g.Thick <= 0 || b.Px < 3 * S || b.Px > 2e4) return; double t = b.Def.Tilt * Math.PI / 180; V3 n = new(0, Math.Cos(t), -Math.Sin(t)), e = new(1, 0, 0), f = M.Cross(n, e), light = M.Nrm(b.At * -1); const int N = 160, R = 28;
        for (int k = 0; k < R; k++)
        {
            double r0 = g.In + (g.Out - g.In) * k / R, r1 = g.In + (g.Out - g.In) * (k + 1) / R, a = g.Thick * (k == 20 ? .1 : k < 6 ? .25 + .07 * k : .58 + .09 * ((k * 7 + 3) % 5));
            for (int i = 0; i < N; i++)
            {
                double p = i * 2 * Math.PI / N, q = (i + 1) * 2 * Math.PI / N; V3 u = e * Math.Cos((p + q) / 2) + f * Math.Sin((p + q) / 2); if (M.Dot(u, mToCam) > 0 != before) continue; V3 At(double w, double r) => b.At + (e * Math.Cos(w) + f * Math.Sin(w)) * (r * b.RadiusKm);
                if (!MapAt(At(p, r0), out double x0, out double y0, out _) || !MapAt(At(p, r1), out double x1, out double y1, out _) || !MapAt(At(q, r0), out double x2, out double y2, out _) || !MapAt(At(q, r1), out double x3, out double y3, out _)) continue;
                V3 m = u * ((r0 + r1) / 2); double along = M.Dot(m, light), l = along < 0 && (m - light * along).Len < 1 ? .12 : 1; float cr = (float)(.86 * l), cg = (float)(.77 * l), cb = (float)(.62 * l); Tri(x0, y0, x1, y1, x3, y3, cr, cg, cb, (float)a); Tri(x0, y0, x3, y3, x2, y2, cr, cg, cb, (float)a);
            }
        }
    }
    /// <summary>A comet's tail, away from its star.</summary>
    static void MapTail(MapBody b)
    {
        double au = b.At.Len / AUkm, tail = Orrery.TailKm(b.Def, au); if (tail <= 0 || !b.Seen) return; V3 d = M.Nrm(b.At), w = M.Nrm(M.Cross(d, mToCam)); const int N = 14; double fade = Math.Clamp(2.5 * W / Math.Max(1, tail * mScale / b.Depth), 0, 1); if (fade < .02) return; // (close by one is inside it: next to nothing)
        for (int i = 0; i < N; i++)
        {
            double s0 = i / (double)N, s1 = (i + 1.0) / N; V3 At(double s, double side) => b.At + d * (tail * s) + w * (side * tail * (.006 + .07 * s)); if (!MapAt(At(s0, -1), out double x0, out double y0, out _) || !MapAt(At(s0, 1), out double x1, out double y1, out _) || !MapAt(At(s1, -1), out double x2, out double y2, out _) || !MapAt(At(s1, 1), out double x3, out double y3, out _)) return;
            float a = (float)(.5 * fade * (1 - s0) * (1 - s0)); Tri(x0, y0, x1, y1, x3, y3, .7f, .88f, 1f, a); Tri(x0, y0, x3, y3, x2, y2, .7f, .88f, 1f, a);
        }
    }
    /// <summary>The stones of a belt: dots, each on its own way round.</summary>
    static void MapBelt(Universe.Belt b, double hours)
    {
        double px = b.Out * AUkm * mScale / mDist; if (px < 26 * S) return; float fade = (float)(Math.Clamp((px - 26 * S) / (60 * S), 0, 1) * Math.Clamp(2.2 - Math.Log10(Math.Max(1, px / W)), 0, 1)); if (fade <= .01f) return; int n = b.Icy ? 900 : 700; var (r, g, bl) = b.Icy ? (.55f, .68f, .8f) : (.72f, .62f, .5f);
        for (int i = 0; i < n; i++)
        {
            double h(int k) { uint q = (uint)(i * 2654435761u ^ (uint)k * 668265263u); q ^= q >> 15; q *= 2246822519u; q ^= q >> 13; return (q & 0xFFFFFF) / (double)0x1000000; }
            double a = b.In + (b.Out - b.In) * (h(1) + h(2)) / 2, year = 8766 * Math.Sqrt(a * a * a / mStarIs.Mass), w = h(3) * 2 * Math.PI + 2 * Math.PI * hours / year; if (!MapAt(new V3(Math.Cos(w) * a, (h(4) - .5) * .12 * a, -Math.Sin(w) * a) * AUkm, out double x, out double y, out _) || x < 0 || y < 0 || x > W || y > H) continue;
            double z = (.8 + .7 * h(5)) * S; Rect(x - z / 2, y - z / 2, z, z, r, g, bl, fade * (float)(.3 + .5 * h(6)));
        }
    }

    // ---------- stars
    static (float, float, float) StarCol(Star s) => s.Kind == StarKind.Brown ? (.62f, .24f, .15f) : s.Kind == StarKind.Hole ? s.Fed > 0 ? (1f, .72f, .35f) : (.34f, .3f, .42f) : s.Kind == StarKind.Neutron ? (.62f, .7f, 1f) : StarCol(s.Heat);
    static (float, float, float) StarCol(double heat) => heat < 3900 ? (1f, .62f, .42f) : heat < 5200 ? (1f, .8f, .56f) : heat < 6000 ? (1f, .95f, .75f) : heat < 7500 ? (.96f, .97f, 1f) : (.7f, .82f, 1f);
    /// <summary>The stars round the view, found again on another thread when it has gone somewhere else.</summary>
    static void MapStars()
    {
        V3 at = Universe.Where(mUni, mStar) + mMid / LightYear; double r = Math.Clamp(mDist / LightYear * 2.2, 30, 330000); int k = 1; while (r / (10.0 * k) > 8) k *= 2;
        if (mStarTask is { IsCompleted: true }) { if (mStarTask.IsCompletedSuccessfully) { mStars = mStarTask.Result; mStarsFor = mAsked; } mStarTask = null; }
        double rr = k == 1 ? Math.Min(80, r * 1.25) : 80.0 * k; if (mStarTask != null || mStarsFor.uni == mUni && mStarsFor.k == k && (mStarsFor.at - at).Len < mStarsFor.r * .12 && (k > 1 || r <= mStarsFor.r * 1.01 && rr > mStarsFor.r * .6)) return;
        mAsked = (at, rr, k, mUni); int u = mUni; bool sun = mSun; mStarTask = Task.Factory.StartNew(() => FindStars(u, at, rr, k, sun), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default); // (not behind the ground being made round the player)
    }
    static MapStar[] FindStars(int u, V3 at, double r, int k, bool sun)
    {
        var l = new List<MapStar>(); int C(double v) => (int)Math.Floor(v / (10.0 * k)); int n = (int)Math.Ceiling(r / (10.0 * k)); var (cx, cy, cz) = (C(at.X), C(at.Y), C(at.Z));
        void Add(long s)
        {
            V3 p = Universe.Where(u, s); if (s > 0 && (p - at).Len > r || p.Len > 320000) return; var st = Universe.StarOf(u, s == 0 && sun ? Universe.Sun : s); var (a, b, c) = StarCol(st); l.Add(new(s == 0 && sun ? Universe.Sun : s, p, a, b, c, (float)Math.Min(6.5, .75 + 1.05 * Math.Pow(st.Light, .17))));
        }
        for (int x = -n; x <= n; x++) for (int y = -n; y <= n; y++) for (int z = -n; z <= n; z++)
                {
                    if (x * x + y * y + z * z > (n + 1) * (n + 1)) continue; int ix = cx + x, iy = cy + y, iz = cz + z; var h = k == 1 ? null : new Random(ix * 73856093 ^ iy * 19349663 ^ iz * 83492791); int J() => h?.Next(k) ?? 0; // (one of the cubes in this block of them, any: no pattern)
                    long c = Universe.CubeNumber(ix * k + J(), iy * k + J(), iz * k + J()); if (c >= Universe.MaxStar / Universe.PerCube) continue; for (int i = 0; i < Universe.PerCube; i++) if (c * Universe.PerCube + i > 0) Add(c * Universe.PerCube + i);
                }
        Add(0); return l.ToArray();
    }

    /// <summary>A planet a little more than a dot: its ground made small on it (GroundTiles.Far; its plain colour till that is painted), its day and night side.</summary>
    static void MapBall(MapBody b, double hours)
    {
        double rad = b.Px, cx = b.X, cy = b.Y, x0 = Math.Max(0, cx - rad), x1 = Math.Min(W, cx + rad), y0 = Math.Max(0, cy - rad), y1 = Math.Min(H, cy + rad); if (x1 <= x0 || y1 <= y0) return; const int FW = GroundTiles.FarW, FH = GroundTiles.FarH; var px = GroundTiles.Far(b.Def); var (ax, ay, az) = Orrery.AxesOf(b.Def, b.Sky, hours);
        V3 light = M.Nrm(b.At * -1), eye = mMid + mToCam * mDist - b.At, toC = M.Nrm(eye); double off = eye.Len / b.RadiusKm; V3 right = M.Nrm(mRight - toC * M.Dot(mRight, toC)), up = M.Cross(toC, right); double st = Math.Max(3 * S, rad / 45);
        int rows = Math.Clamp((int)((y1 - y0) / st), 6, 130), cols = Math.Clamp((int)((x1 - x0) / st), 6, 150), n = cols + 1; var vx = new (float x, float y, float r, float g, float b)[(rows + 1) * n];
        for (int j = 0; j <= rows; j++)
        {
            double sy = y0 + (y1 - y0) * j / rows, v = Math.Clamp((cy - sy) / rad, -1, 1), half = Math.Sqrt(Math.Max(0, 1 - v * v)) * rad, l = Math.Max(x0, cx - half), e = Math.Max(l, Math.Min(x1, cx + half));
            for (int i = 0; i < n; i++)
            {
                double sx = l + (e - l) * i / cols; V3 ray = M.Nrm(right * ((sx - cx) / mScale) + up * ((cy - sy) / mScale) - toC); double pd = -off * M.Dot(ray, toC), dd = Math.Max(0, pd * pd - off * off + 1); V3 q = M.Nrm(toC * off + ray * (pd - Math.Sqrt(dd))); double lit = MapLight(M.Dot(q, light)), r = b.Plain.X, g = b.Plain.Y, bl = b.Plain.Z;
                if (px != null)
                {
                    double la = Math.Asin(Math.Clamp(M.Dot(q, ay), -1, 1)), lo = Math.Atan2(M.Dot(q, ax), M.Dot(q, az)); int tx = Math.Clamp((int)((lo / Math.PI + 1) / 2 * FW), 0, FW - 1), ty = Math.Clamp((int)((.5 - la / Math.PI) * FH), 0, FH - 1), o = (ty * FW + tx) * 4;
                    r = px[o] / 255.0; g = px[o + 1] / 255.0; bl = px[o + 2] / 255.0;
                }
                vx[j * n + i] = ((float)sx, (float)sy, (float)(r * lit), (float)(g * lit), (float)(bl * lit));
            }
        }
        void P(int i) { var q = vx[i]; V(q.x, q.y, 0, 0, q.r, q.g, q.b, 1, 0, 0); } for (int j = 0; j < rows; j++) for (int i = 0; i < cols; i++) { int a = j * n + i; P(a); P(a + 1); P(a + n + 1); P(a); P(a + n + 1); P(a + n); }
    }

    /// <summary>The ships' ways in the sphere one is in: the player's, the others' with their names.</summary>
    static void MapWays()
    {
        if (startScreen || mStar != mHome || PlanetBody.Mu <= 0 || mFlatOn && fBody != mHere) return; if (mFlatOn) { if (ShipPicked is { } fp) FlatTrack(fp, cWarn, .9); if (Pilot.Seated && Pilot.V != ShipPicked) FlatTrack(Pilot.V, cGood, .9); else if (PlayerPhysics.P.ride is { } fr && fr != ShipPicked) FlatTrack(fr, cGood, .9); return; } double wide = mScale / mDist, unit = World.Planet.Scale / 1000, mu = PlanetBody.Mu, reach = Travel.Reach(World.Planet) * 1.01;
        List<V3> Way(V3 r, V3 v)
        {
            var l = new List<V3>(); var s = Kepler.Shape(r, v, mu); if (s.e < 1 && s.apo < reach)
            {   // (even steps round the ellipse's middle, not in time: a long one turned its lowest place in two of them)
                double a = 1 / (2 / r.Len - v.Len2 / mu), ex = 1 - r.Len / a, ey = M.Dot(r, v) / Math.Sqrt(mu * a), E0 = Math.Atan2(ey, ex); for (int i = 0; i <= 200; i++) { double E = E0 + 2 * Math.PI * i / 200; l.Add(Orrery.ToStar(Kepler.Propagate(r, v, mu, (E - s.e * Math.Sin(E) - E0 + s.e * Math.Sin(E0)) / (2 * Math.PI) * s.period).r)); } return l;
            }
            double t = 0; for (int i = 0; i < 500; i++) { var (p, w) = Kepler.Propagate(r, v, mu, t); l.Add(Orrery.ToStar(p)); if (p.Len > reach || p.Len < World.R) break; t += p.Len / Math.Max(1, w.Len) * .04; } return l; // (out of it, or down)
        }
        // the flight planned (the panel's answer) or flown: its way in blue, where it burns
        if (Pilot.Seated && (MoonPilot.V == Pilot.V || MoonPilot.V == null && MsShown && mPage == MsWorld) && FcWayPath(out _) is { Count: > 1 } plan)
        {
            var ps = plan.Select(p => Orrery.ToStar(Turning.OfStars(p))).ToList(); MapPathOver(ps, 1.7 * S, cBurn, .95); if (MapAt(ps[0], out double bx, out double by, out _) && (ps[0] - ps[^1]).Len * wide > 20 * S) { MapDisc(bx, by, 3 * fs, cBurn.R, cBurn.G, cBurn.B, 1); GText("BURN 1", bx + 3 * fs, by - 9 * fs, cBurn); if (MapAt(ps[^1], out bx, out by, out _)) { MapDisc(bx, by, 3 * fs, cBurn.R, cBurn.G, cBurn.B, 1); GText("BURN 2", bx + 3 * fs, by - 9 * fs, cBurn); } }
        }
        foreach (var v in Vessels.All)
        {
            if (!ShipShown(v) || v.Asleep) continue; V3 c = v.ToWorld(v.CoM); if (c.Len - World.R < World.HMAX + 64 || c.Len * unit * wide < 3 * S) continue; bool mine = Pilot.V == v || P.ride == v; if (Low(v) && (!Spaceship(v) || PlacePilot.Flies(v))) continue; if (v == BurnShip || v == Pointing.Target && BurnShip != null) { if (mine) continue; } else MapPathOver(Way(c, Turning.Seen(v)), mine || v == ShipPicked ? 1.5 * S : S, v == ShipPicked ? cWarn : cGood, mine || v == ShipPicked ? .9 : .4);
            if (!mine && MapAt(Orrery.ToStar(c), out double x, out double y, out _)) { if (MapBehind(Orrery.ToStar(c))) continue; mShips.Add((v, x, y)); MapDisc(x, y, 2 * S, cGood.R, cGood.G, cGood.B, 1); }
        }
    }

    // ---------- the whole of it
    static void DrawMap()
    {
        fs = S * (W >= 1180 * S ? 1.25 : 1); lh = 11.5 * fs; double now = Environment.TickCount64 / 1000.0, dt = mLast == 0 ? .016 : Math.Min(.1, now - mLast); mLast = now; double hours = startScreen ? 0 : Orrery.Hours, side = Math.Min(W * .36, 47 * GW * fs), top = 24 * fs; (gX, gY, gW, gH2) = (0, top, W - side, H - top);
        Rect(0, 0, W, H, .008f, .012f, .03f, 1); foreach (var b in mSystem) { b.At = Orrery.PlanetKm(b.Def, b.Sky.Start, hours); foreach (var m in b.Moons) m.At = b.At + Orrery.MoonKm(m.Sky, hours); }

        // ---- the mouse
        mHere = HereBody(); var laid = mFlat ? FlatOf() : null; mFlatOn = laid != null; if (mFlat && laid == null) mFlat = false; mCx = (W - side) / 2; bool over = mx < W - side && my > top && my < H - 15 * fs, pickNow = false; if (mFlatOn) pickNow = FlatInput(laid, dt, over); else if (BurnMouse(over, dt)) clicked = false; double core = mBody?.RadiusKm ?? mStarIs.Radius * 695700; if (over && scroll != 0) { double k = Math.Pow(1.28, -scroll); mWantDist = mWantDist < core * 4 && mWantDist > core ? core + (mWantDist - core) * k : mWantDist * k; scroll = 0; } mWantDist = Math.Clamp(mWantDist, core * (mBody != null ? 1.003 : 1.3), 7e5 * LightYear); // (close by it is the height over the ground that halves)
        { double least = Math.Min(mDist, mWantDist), near = least < core * 2 && least > core * 1.001 ? core * .999 : 0; mDist = near + (mDist - near) * Math.Pow((mWantDist - near) / Math.Max(1e-9, mDist - near), 1 - Math.Exp(-dt * 9)); } mOff *= Math.Exp(-dt * 7); mMid = (mBody?.At ?? new V3()) + mOff; bool low = mBody != null && mBody == mHere && mDist < mBody.RadiusKm * (MsShown && mPage == MsLand ? 6 : 2); if (low && mStick is { } st && !mDown && mWantYaw == null && mWantPitch == null) { var (gx, gy, gz) = Orrery.AxesOf(mBody.Def, mBody.Sky, hours); V3 q = gx * st.X + gy * st.Y + gz * st.Z; mYaw = Math.Atan2(q.X, q.Z); mPitch = Math.Asin(Math.Clamp(q.Y, -1, 1)); } if (clicked && over) { clicked = false; mDown = true; mMoved = false; mPx = mx; mPy = my; mTyping = false; }
        if (mDown) { double dx = mx - mPx, dy = my - mPy; if (mMoved || Math.Abs(dx) + Math.Abs(dy) > 4 * S) { mMoved = true; double turn = .006 / S * (mBody == null ? 1 : Math.Clamp((mDist - mBody.RadiusKm) / mBody.RadiusKm / 1.6, .001, 1)); mYaw -= dx * turn; mWantYaw = mWantPitch = null; mPitch = Math.Clamp(mPitch + dy * turn, -1.55, 1.55); mPx = mx; mPy = my; } if (!down) { mDown = false; pickNow = !mMoved; } }
        if (mWantYaw is { } wy) { double off = Math.IEEERemainder(wy - mYaw, 2 * Math.PI); mYaw += off * (1 - Math.Exp(-dt * 5)); if (Math.Abs(off) < .002) mWantYaw = null; } if (mWantPitch is { } wp) { mPitch += (wp - mPitch) * (1 - Math.Exp(-dt * 5)); if (Math.Abs(wp - mPitch) < .002) mWantPitch = null; } mCx = (W - side) / 2;
        mToCam = new V3(Math.Cos(mPitch) * Math.Sin(mYaw), Math.Sin(mPitch), Math.Cos(mPitch) * Math.Cos(mYaw)); mRight = new V3(Math.Cos(mYaw), 0, -Math.Sin(mYaw)); mUp = M.Cross(mToCam, mRight); mScale = H / 2.0 / MapTan;
        if (low) { V3 q = mToCam; var (gx, gy, gz) = Orrery.AxesOf(mBody.Def, mBody.Sky, hours); mStick = new V3(M.Dot(q, gx), M.Dot(q, gy), M.Dot(q, gz)); } else mStick = null;
        bool ms = MsShown; if (!startScreen && mWorld != World.Planet.Name) { mWorld = World.Planet.Name; mPick = HereBody(); MsForget(); lSpot = null; lSay = null; wSet = false; if (ms) MsGo(MsMenu); } // (come into another world while it is open)
        object hit = null; double best = 11 * S, hitX = 0, hitY = 0; void Hit(object what, double d, double x, double y) { if (over && d < best) { best = d; hit = what; hitX = x; hitY = y; } }

        if (GroundTiles.On) { GroundTiles.Begin(); MapWeather(); }
        // ---- stars
        double far = mFlatOn ? 0 : mDist / LightYear; int shown = 0; var tags = new List<(double x, double y, double w)>(); bool Free(double x, double y, double w) { foreach (var q in tags) if (Math.Abs(q.y - y) < 9 * fs && x < q.x + q.w && q.x < x + w) return false; tags.Add((x, y, w)); return true; }
        if (mFlatOn) { mGround = fBody; if (GroundTiles.On) DrawFlat(fBody, hours); }
        else
        {
        MapStars(); double edge = mStarsFor.r; V3 o = Universe.Where(mUni, mStar);
        foreach (var s in mStars)
        {
            if (s.N == mStar || !MapAt((s.Ly - o) * LightYear, out double x, out double y, out double depth) || x < 0 || x > W || y < 0 || y > H) continue;
            double fade = Math.Clamp((edge - (s.Ly - mStarsFor.at).Len) / (edge * .3), 0, 1), near = Math.Clamp(far / (depth / LightYear) * 1.1, .6, 2.2), z = s.Size * near * S * (far > .004 ? 1.75 : 1.3); float a = (float)(fade * Math.Clamp(.35 + near * .5, .3, 1)); if (a < .02) continue;
            if (sfOpen && !SfAny && !sfSet.Contains(s.N)) a *= .16f; shown++; if (z > 2.2 * S) Rect(x - z, y - z, 2 * z, 2 * z, s.R, s.G, s.B, a * .13f); Rect(x - z / 2, y - z / 2, z, z, s.R, s.G, s.B, a); if (far > .004 && a > .2) Hit(s.N, Math.Sqrt((x - mx) * (x - mx) + (y - my) * (y - my)), x, y);
        }
        if (sfOpen && !SfAny && far > .004) foreach (var q in sfFound)
            {   // those found, whether they are among the ones shown or not
                if (q.Star == mStar || !MapAt((Universe.Where(mUni, q.Star) - o) * LightYear, out double x, out double y, out _) || x < 0 || x > W - side || y < 0 || y > H) continue; var (r, g, b) = StarCol(q.What); MapDisc(x, y, 3.4 * S, r, g, b, .22f); Rect(x - 1.6 * S, y - 1.6 * S, 3.2 * S, 3.2 * S, r, g, b, 1); Hit(q.Star, Math.Sqrt((x - mx) * (x - mx) + (y - my) * (y - my)), x, y);
            }
        void StarMark(long n, string t, Col c) { if (n == mStar || far < .004 || !MapAt((Universe.Where(mUni, n) - o) * LightYear, out double x, out double y, out _)) return; MapRing(x, y, 5 * fs, S, c, .9); GText(t, x + 4 * fs, y, c); }
        if (mHome != mStar) StarMark(mHome, StarName(mHome) + (startScreen ? "" : " (YOU)"), cGood);

        // ---- the star in the middle, its planets' ways round
        if (MapAt(new V3(), out double sx0, out double sy0, out double sd))
        {
            var (r, g, b) = StarCol(mStarIs); double show = Math.Max(mStarIs.Radius * 695700 * mScale / sd, 2.6 * S); for (int i = 5; i >= 1; i--) MapDisc(sx0, sy0, show * (1 + i * i * .13) + i * S, r, g, b, .07f); if (mStarIs.Kind == StarKind.Hole) { MapDisc(sx0, sy0, show * 1.25, r, g, b, mStarIs.Fed > 0 ? .9f : .5f); MapDisc(sx0, sy0, show, 0, 0, 0, 1); } else { MapDisc(sx0, sy0, show, r, g, b, 1); if (mStarIs.Kind is not (StarKind.Brown or StarKind.Super)) MapDisc(sx0, sy0, show * .72, 1, 1, 1, .35f); }
            Hit(mStar, Math.Max(3 * S, Math.Sqrt((sx0 - mx) * (sx0 - mx) + (sy0 - my) * (sy0 - my)) - show), sx0, sy0); if (far > .004) { MapRing(sx0, sy0, 6 * fs, S, mStar == mHome ? cGood : cWarn, .9); GText(StarName(mStar) + (mStar == mHome && !startScreen ? " (YOU)" : ""), sx0 + 5 * fs, sy0, mStar == mHome ? cGood : cWarn); }
        }
        foreach (var b in mBelts) MapBelt(b, hours);
        var bodies = new List<MapBody>(); double wide = mScale / mDist; double Big(double px) => Math.Clamp(2.2 - Math.Log10(Math.Max(1, px / W)) * 1.1, .12, 1); // (pixels a km in the middle; ways far wider than the view fade)
        foreach (var b in mSystem)
        {
            double px = b.Def.Distance * AUkm * wide; if (px < 4 * S) continue; bodies.Add(b); bool lit = b == mPick || mPick?.Planet == b; MapPath(MapOrbit(b, hours), lit ? 1.4 * S : S, lit ? cWarn : cBlue, Math.Clamp((px - 4 * S) / (18 * S), 0, 1) * Big(px) * (lit ? .75 : b.Def.Little ? .17 : .38));
            foreach (var m in b.Moons) { double mp = m.Def.Round.Km * wide; if (mp < 7 * S) continue; bodies.Add(m); MapPath(MapOrbit(m, hours), S, m == mPick ? cWarn : cWhite, Math.Clamp((mp - 7 * S) / (20 * S), 0, 1) * Big(mp) * (m == mPick ? .7 : .28)); }
        }
        foreach (var b in bodies) { b.Seen = MapAt(b.At, out b.X, out b.Y, out b.Depth); b.Px = b.Seen ? b.RadiusKm * mScale / Math.Sqrt(Math.Max(b.Depth * b.Depth - b.RadiusKm * b.RadiusKm, b.RadiusKm * b.RadiusKm * 1e-6)) : 0; }
        // the sphere of influence of the one picked, and of the one one is in
        void Sphere(MapBody b, Col c, double a)
        {
            if (b == null || !b.Seen || !bodies.Contains(b)) return; double rr = b.Def.GameReachKm * b.Def.Scale * mScale / b.Depth; if (rr < Math.Max(b.Px * 1.15, 5 * S)) return; MapRing(b.X, b.Y, rr, 1.2 * S, c, a, true); if (rr > 26 * fs && rr < H) Text("SPHERE OF INFLUENCE", b.X, b.Y - rr - 9 * fs, fs, c.R, c.G, c.B, (float)a, true);
        }
        var hereB = HereBody(); Sphere(mPick, cWarn, .7); if (hereB != mPick) Sphere(hereB, cGood, .5);

        // ---- the bodies, the farther first
        mGround = GroundTiles.On ? bodies.Where(b => b.Seen && b.Px > TilesFrom * S && b.X > -b.Px && b.X < W - side + b.Px && b.Y > -b.Px && b.Y < H + b.Px).MaxBy(b => b.Px) : null; // (the one looked at: the biggest there)
        foreach (var b in bodies.Where(b => b.Seen).OrderByDescending(b => b.Depth))
        {
            if (b.X < -b.Px - 50 || b.X > W + b.Px + 50 || b.Y < -b.Px - 50 || b.Y > H + b.Px + 50) continue; if (b.Def.Comet) MapTail(b); MapGiantRing(b, false); double dot = (b.Planet != null || b.Def.Little ? 1.7 : b.Def.Kind == PlanetKind.Gas ? 3.4 : 2.5) * S, sz = Math.Max(b.Px, dot); if (b.Px < dot) MapDisc(b.X, b.Y, dot, (float)b.Plain.X, (float)b.Plain.Y, (float)b.Plain.Z, 1); else MapGlobe(b, hours); MapGiantRing(b, true);
            Hit(b, Math.Max(0, Math.Sqrt((b.X - mx) * (b.X - mx) + (b.Y - my) * (b.Y - my)) - sz) - 4 * S, b.X, b.Y); if (b == mPick && b.Px < H) MapRing(b.X, b.Y, sz + 4 * fs, 1.4 * S, cWarn, .9);
            if (b.Px < H * .4 && Free(b.X + sz, b.Y, TextW(b.Label, fs) + 8 * fs)) GText(b.Label + (Universe.Habitable(b.Def) ? " *" : ""), b.X + sz, b.Y, b == mPick ? cWarn : b.Planet == null && !b.Def.Little ? cWhite : cDim);
        }
        }
        if (GroundTiles.On) GroundTiles.End(); mShips.Clear(); MapWays(); ShipMarks(); if (ms && MsShip is { } msv && far < .004) Turning.Stars(() => MsDraw(msv)); foreach (var (ship, x, y) in mShips) Hit(ship, Math.Sqrt((x - mx) * (x - mx) + (y - my) * (y - my)), x, y); if (far < .004 && !mFlatOn) DrawBurns(); else { bGrips.Clear(); bHover = null; }
        if (!startScreen && mStar == mHome && far < .004 && (!mFlatOn || fBody == mHere) && MapAt(Orrery.ToStar(Pilot.Seated ? Pilot.V.ToWorld(Pilot.V.CoM) : P.on ? P.p : new V3(C.x, C.y, C.z)), out double ux, out double uy, out _))
        {
            MapRing(ux, uy, 4 * fs, 1.5 * S, cGood, 1); Rect(ux - S, uy - S, 2 * S, 2 * S, 1, 1, 1, 1); if (Free(ux - 30 * fs, uy + 10 * fs, 60 * fs)) { string who = Pilot.Seated ? "YOUR SHIP" : "YOU"; double ww = TextW(who, fs); Rect(ux - ww / 2 - fs, uy + 5 * fs, ww + 2 * fs, 9 * fs, 0, 0, 0, .5f); Text(who, ux, uy + 6 * fs, fs, cGood.R, cGood.G, cGood.B, 1, true); }
        }
        if (bHover != null || bDrag >= 0) hit = null; ShipNames(Free, hit as Vessel, ms && mPage == MsDock); if (hit is long hn) { MapRing(hitX, hitY, 6 * fs, S, cWhite, .8); GText(StarName(hn), hitX + 4 * fs, hitY - 9 * fs, cWhite); } else if (hit is MapBody hv && hv != mPick) MapRing(hitX, hitY, Math.Max(hv.Px, 3 * S) + 4 * fs, S, cWhite, .8);

        // ---- a click
        if (pickNow && bHover is { } bh && BurnShip is { } bv) BurnAt(bv, bh.t);
        else if (pickNow && ms && mPage == MsLand && MsShip is { } lv && !EngineGroups.Auto(lv) && hit is not Vessel && (!mFlatOn || fBody == mHere) && GroundAt(mx, my) is { } gp) { FcPickPlace(gp); fcScroll = 0; }
        else if (pickNow && hit is Vessel dv) { if (ms && mPage == MsDock) MsChoose(dv); else ShipPick(dv, false); }
        else if (pickNow && hit != null)
        {
            mShip = null; bool twice = Environment.TickCount64 - mLastClick < 450 && Equals(mLastHit, hit); mLastClick = Environment.TickCount64; mLastHit = hit; fcScroll = 0; sfOpen = false; fcTyping = null;
            if (hit is MapBody b) { mPick = b; mPickStar = long.MinValue; if (ms && !twice) { if (b != mHere && !EngineGroups.Auto(Pilot.V)) MsAsk(b.Def.Name); } else GoBody(b, twice); } else { long n = (long)hit; if (n != mHome) mAbout = true; mPick = null; mPickStar = n; if (n != mStar) GoStar(n); else GoBody(null, false); if (twice) mWantDist = SystemKm() * 3.2; }
        }

        MapBars(top, side, far, shown); if (!mapOpen) return;
        // ---- the panel: its two pages' names, the page
        double pan = W - side, tab = 0; Rect(pan, top, side, H - top, .03f, .05f, .08f, 1); if (MsShip != null && !sfOpen)
        {
            string about = "ABOUT " + (ShipPicked?.Name.ToUpperInvariant() ?? mPick?.Label ?? StarName(mStar)); double tx = pan + 5 * fs; void T(string t, bool on, Action act) { double w = Math.Min(side * .55, TextW(t, fs) + 14 * fs); if (FcButton(tx, top + 5 * fs, w, t, on ? cBlue : cDim, on)) act(); tx += w + 3 * fs; }
            T("MISSION", !mAbout, () => { mAbout = false; fcScroll = 0; fcTyping = null; if (mStar != mHome) GoStar(mHome); MsView(); }); T(about, mAbout, () => { mAbout = true; fcScroll = 0; fcTyping = null; }); tab = 17 * fs;
        }
        fcTop = top + 6 * fs + tab; fcBottom = H - 6 * fs; FcBoxes(PanelBoxes(), pan + 5 * fs, fcTop, side - 13 * fs);
    }
    /// <summary>Over the map the way from the whole universe down to what is looked at, each step a button; under it how fast time runs and what the mouse does.</summary>
    static void MapBars(double top, double side, double far, int shown)
    {
        Rect(0, 0, W, top, .03f, .05f, .08f, 1); double bx = 6 * fs, by = 5 * fs, end = W - 6 * fs; void Right(string t, Col c, bool on, Action act) { double w = TextW(t, fs) + 10 * fs; end -= w; if (FcButton(end, by, w, t, c, on)) act(); end -= 4 * fs; }
        Right("CLOSE (M)", cDim, false, () => ToggleMap()); if (!mapOpen) return; if (FlatOf() != null) Right(mFlat ? "GLOBE" : "FLAT MAP", cBlue, mFlat, FlatToggle); Right("SEARCH", cWarn, sfOpen, () => { if (sfOpen) SearchEnd(); else { SfOpen(); mTyping = true; mType = ""; } }); if (!startScreen) Right(Pilot.Seated ? "MY SHIP" : "MY PLACE", cGood, false, () => { sfOpen = false; mShip = null; if (mStar != mHome) GoStar(mHome); var h = HereBody(); mPick = h; mPickStar = h == null ? mHome : long.MinValue; mAbout = MsShip == null; if (MsShip != null) MsView(); else { GoBody(h, h != null); if (h == null) mWantDist = SystemKm() * 3.2; } });
        var at = mBody; int now = far > 2000 ? 0 : far > .004 ? 1 : at == null ? 2 : at.Planet == null ? 3 : 4; void Crumb(int no, string t, Action act) { double w = TextW(t, fs) + 8 * fs; if (no > 0) { Text(">", bx + 1 * fs, by + 3 * fs, fs, cDim.R, cDim.G, cDim.B); bx += 9 * fs; } if (bx + w > end) return; if (FcButton(bx, by, w, t, no == now ? cBlue : cWhite, no == now)) act(); bx += w + 2 * fs; }
        Crumb(0, $"UNIVERSE {mUni}", () => { GoBody(null, false); mWantDist = 5.6e5 * LightYear; }); Crumb(1, "NEAR STARS", () => { GoBody(null, false); mWantDist = 45 * LightYear; }); Crumb(2, StarName(mStar), () => { mPick = null; mPickStar = mStar; GoSystem(); }); var pl = at?.Planet ?? at ?? (mPick?.Planet ?? mPick); var mo = at?.Planet != null ? at : null;
        if (pl != null) Crumb(3, pl.Label, () => { mShip = null; mPick = pl; mPickStar = long.MinValue; GoBody(pl, true); }); if (mo != null) Crumb(4, mo.Label, () => { mShip = null; mPick = mo; mPickStar = long.MinValue; GoBody(mo, true); });
        double y = H - 14 * fs, wide = W - side; Rect(0, y, wide, 14 * fs, .03f, .05f, .08f, .85f); string line = far > .004 ? mStarsFor.k > 1 ? $"1 STAR IN {((double)mStarsFor.k * mStarsFor.k * mStarsFor.k).ToString(mStarsFor.k < 1000 ? "N0" : "0.0E0", IC)} IS SHOWN" : $"{N0(shown)} STARS" : mFlatOn ? $"{FlatAcross()} ACROSS" : $"{MapLen(mDist * MapTan * 2)} ACROSS"; if (mGround != null && mx < wide && my > top && my < y && (mFlatOn ? FlatPlace(mx, my) : GroundAt(mGround, mx, my)) is { } gp && GroundTiles.At(mGround.Def, gp) is { } what) line = $"{FcLatLon(gp)}: {(what.land != null ? $"{what.land.ToUpperInvariant()}, {N0(what.high)} M" : "CLOUDS")}"; Text(line, 6 * fs, y + 3.5 * fs, fs, cDim.R, cDim.G, cDim.B);
        const string help = "DRAG: TURN   WHEEL: ZOOM   CLICK: PICK   TWICE: GO THERE", helpFlat = "DRAG: MOVE   WHEEL: ZOOM   CLICK: PICK A SHIP"; string hp = mFlatOn ? helpFlat : help; double hw = TextW(hp, fs); if (hw + TextW(line, fs) + 130 * fs < wide) Text(hp, wide - hw - 6 * fs, y + 3.5 * fs, fs, cDim.R, cDim.G, cDim.B);
        if (startScreen) return; string tt = TimeWarp.Text ?? "TIME 1X"; double tw = Math.Max(TextW(tt, fs), 70 * fs) + 66 * fs, tx = (wide - tw) / 2, ty = y - 17 * fs; Rect(tx, ty, tw, 15 * fs, .03f, .05f, .08f, .85f); if (FcButton(tx + fs, ty + fs, 13 * fs, "<", cWhite)) TimeWarp.Slower(); if (FcButton(tx + tw - 42 * fs, ty + fs, 13 * fs, ">", cWhite)) TimeWarp.Faster(); if (FcButton(tx + tw - 27 * fs, ty + fs, 26 * fs, "1X", TimeWarp.Level > 0 ? cWarn : cDim)) TimeWarp.Stop(); Text(tt, tx + 14 * fs + (tw - 56 * fs) / 2, ty + 4 * fs, fs, TimeWarp.Level > 0 ? cWarn.R : cWhite.R, TimeWarp.Level > 0 ? cWarn.G : cWhite.G, TimeWarp.Level > 0 ? cWarn.B : cWhite.B, 1, true);
    }
    static string MapLen(double km) => km >= LightYear * .05 ? $"{(km / LightYear).ToString(km > LightYear * 100 ? "N0" : "0.0", IC)} LIGHT YEARS" : km >= AUkm * .1 ? $"{(km / AUkm).ToString(km > AUkm * 100 ? "N0" : "0.00", IC)} AU" : $"{km.ToString("N0", IC)} KM";

    // ---------- the keyboard
    public static bool MapEditing => mapOpen && mTyping;
    public static void MapChar(char c) { c = char.ToUpperInvariant(c); if ((char.IsLetterOrDigit(c) || c is ' ' or '-') && mType.Length < 20 && FONT.ContainsKey(c)) mType += c; }
    /// <summary>A key while the map is open. True: it was the map's (the game's own time warp and window keys go on).</summary>
    public static bool MapKey(Keys k)
    {
        if (!mapOpen) return false;
        if (mTyping)
        {
            if (k == Keys.Backspace && mType.Length > 0) mType = mType[..^1]; if (k == Keys.Escape) { mTyping = false; mType = ""; } if (k is Keys.Enter or Keys.KeyPadEnter) { mTyping = false; var h = SearchHits().FirstOrDefault(); h.act?.Invoke(); } return true;
        }
        if (k == Keys.Tab && Pilot.Seated && !startScreen) { ToggleMap(); ToggleFlightComputer(); return true; } if (k is Keys.Escape or Keys.M or Keys.Tab) { ToggleMap(); return true; } return k is not (Keys.F11 or Keys.F10 or Keys.Period or Keys.Comma or Keys.Slash);
    }
    /// <summary>Benches: "universe", "near", "system", a star's number, or a body's name (and from how many of its radii off).</summary>
    public static void MapShow(string what)
    {
        if (!mapOpen) ToggleMap(); mAbout = true; var kv = what.Split(','); string n = kv[0]; if (n == "flat") { gW = W - Math.Min(W * .36, 47 * GW * fs); gH2 = H - 24 * fs; gY = 24 * fs; if (!mFlat) FlatToggle(); if (kv.Length > 2) { FlatGo(OrbitPlan.Dir(double.Parse(kv[1], IC) * Math.PI / 180, double.Parse(kv[2], IC) * Math.PI / 180)); fPpr = fWant = kv.Length > 3 ? Math.Clamp(gW / (double.Parse(kv[3], IC) * 1000 / fBody.Def.GameRadius), FlatFit, FlatMost(fBody)) : FlatFit; } return; } if (n == "globe") { if (mFlat) FlatToggle(); return; } if (n == "ship") { if (Vessels.All.FirstOrDefault(q => q.Name == kv[1]) is { } sv) ShipPick(sv, true); return; } if (n == "universe") { GoBody(null, false); mWantDist = 5.6e5 * LightYear; } else if (n == "found") { if (sfFound.Count > 0) SfGo(sfFound[0].Star); } else if (n == "find") { sfSort = kv.Length > 2 ? int.Parse(kv[2]) : 0; SfOpen(kv[1].Replace('_', ' ').ToUpperInvariant()); if (kv.Length > 4) { sfOn.AsSpan().Clear(); sfLo = Math.Log10(double.Parse(kv[3], IC)); sfHi = Math.Log10(double.Parse(kv[4], IC)); } return; } else if (n == "middle") { mPick = null; mPickStar = Universe.Middle; GoStar(Universe.Middle); mWantDist = mStarIs.Radius * 695700 * 12; } else if (n == "near") { GoBody(null, false); mWantDist = 45 * LightYear; } else if (n == "system") { mPick = null; mPickStar = mStar; GoSystem(); } else if (long.TryParse(n, out long s)) { GoStar(s); mPick = null; mPickStar = mStar; GoSystem(); }
        else if (mSystem.SelectMany(b => b.Moons.Prepend(b)).FirstOrDefault(b => b.Def.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) is { } b) { mPick = b; mPickStar = long.MinValue; GoBody(b, true); if (kv.Length > 1) mWantDist = b.RadiusKm * double.Parse(kv[1], IC); }
        mDist = mWantDist; mOff = new V3(); fcScroll = 0; if (mWantYaw is { } y) mYaw = y; mWantYaw = null;
    }
}
