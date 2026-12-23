using OpenTK.Windowing.GraphicsLibraryFramework;

namespace CubePlanet;

/// <summary>
/// The universe map (key M; from the start screen too, for the universe typed there): one view from all the stars down to a moon's craters. The wheel zooms, a drag turns it, a
/// click picks a star, planet or moon and shows all there is to know about it, a second click goes close to it.
/// <para><b>Places</b> are life-size km in the star's axes (<see cref="Orrery.PlanetKm"/>), from the star in the middle of the view, at the universe's clock: the same ones the ships fly
/// by. <b>Stars</b>: there are 10^15 of them, so of those round the view as many as fill it are shown: close by all, farther out one cube of space in eight, in 64 and so on, always
/// real ones. <b>Pictures</b> of planets are drawn from their own ground, one at a time, by another run of the game (<see cref="SkyMaps"/>); till then they are one colour.</para>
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
        public PlanetDef Def; public SkyBody Sky; public MapBody Planet; public V3 At, Plain; public double X, Y, Depth, Px; public bool Seen; public List<MapBody> Moons = new(); public string Label;
        public double RadiusKm => Def.RadiusE * PlanetDef.EarthKm;
    }
    readonly record struct MapStar(long N, V3 Ly, float R, float G, float B, float Size);
    static int mUni; static long mStar, mHome; static Place mBegan; static bool mSun; static Star mStarIs; static List<MapBody> mSystem = new(); static List<Universe.Belt> mBelts = new();
    /// <summary>The body in the middle of the view (null: the star), the one picked (or the star: mPickStar).</summary>
    static MapBody mBody, mPick; static long mPickStar = long.MinValue;
    static double mYaw = .6, mPitch = .5, mDist, mWantDist; static V3 mOff, mMid, mToCam, mRight, mUp; static double mCx; static double? mWantYaw; static bool mDown, mMoved; static double mPx, mPy, mScale; static long mLastClick; static object mLastHit; static string mType = "", mWant; static bool mTyping; static double mLast;
    static MapStar[] mStars = Array.Empty<MapStar>(); static (V3 at, double r, int k, int uni) mStarsFor, mAsked; static Task<MapStar[]> mStarTask;

    static string StarName(long n) => n == Universe.Sun ? "THE SUN" : n == Universe.Middle ? $"THE MIDDLE OF UNIVERSE {mUni}" : $"STAR {mUni}-{n}";
    /// <summary>The universe and the star this game is at; on the start screen those of what is typed there.</summary>
    static (int uni, long star) MapHere() { var p = World.Planet.Round?.Planet ?? World.Planet; var at = startScreen ? PickedPlace() : p.At ?? Universe.RealPlace(p.Name); return at == null ? (1, Universe.Sun) : (at.Universe, at.Star); }
    public static void ToggleMap()
    {
        if (mapOpen) { mapOpen = false; mTyping = false; return; }
        CloseScreen(); CloseFlightComputer(); settingsOpen = false; mapOpen = true; mLast = 0; var (u, s) = MapHere(); mUni = u; mHome = s; mBegan = startScreen ? null : Began(); mSun = s == Universe.Sun || mBegan?.Star == Universe.Sun; mStarsFor = default; mStars = Array.Empty<MapStar>(); mMid = new V3(); mStar = s; mDist = 0; GoStar(s); mOff = new V3();
        var at = startScreen ? PickedPlace() : null; var here = startScreen ? mSystem.SelectMany(b => b.Moons.Prepend(b)).FirstOrDefault(b => b.Def.At == at) : HereBody(); mPick = here; mPickStar = here == null ? s : long.MinValue; mDist = mWantDist = SystemKm() * 3.2; fcScroll = 0;
    }
    /// <summary>Where this save began, when one is in another world of it now.</summary>
    static Place Began()
    {
        if (WorldSave.Home == null || WorldSave.Current == WorldSave.Home) return null; try { var d = WorldSave.PlanetOf(WorldSave.ReadInfo(WorldSave.Home)); return d == null ? Universe.RealPlace("Earth") : d.At ?? Universe.RealPlace(d.Name); } catch { return null; }
    }
    /// <summary>Straight there: alone, or with the ship one sits in.</summary>
    static void MapTeleport(FcBox a, PlanetDef d)
    {
        if (startScreen) return; void Act(bool ship) { ToggleMap(); Travel.Want(d, ship); } if (Travel.HasShip) a.Buttons(("TELEPORT ME", false, () => Act(false)), ("TELEPORT WITH MY SHIP", false, () => Act(true))); else a.Buttons(("TELEPORT ME", false, () => Act(false)));
    }
    static double SystemKm() => mSystem.Count == 0 ? AUkm : mSystem.Where(b => !b.Def.Little).Select(b => b.Def.Distance).DefaultIfEmpty(1).Max() * AUkm;
    /// <summary>A star goes into the middle: its planets and moons with it.</summary>
    static void GoStar(long n)
    {
        if (n == 0 && mSun) n = Universe.Sun; V3 was = mMid + Universe.Where(mUni, mStar) * LightYear; mStar = n; mStarIs = Universe.StarOf(mUni, n); mBelts = Universe.Belts(mUni, n); mSystem = new(); mBody = null; bool own = !startScreen;
        foreach (var p in Universe.Planets(mUni, n))
        {
            var d = own ? Travel.Known(p) : p; var b = new MapBody { Def = d, Sky = new SkyBody(d, false), Plain = Orrery.Plain(d), Label = d.Name.ToUpperInvariant() }; mSystem.Add(b);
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
        V3 v = p - mMid; depth = mDist - M.Dot(v, mToCam); if (depth <= mDist * 1e-4) { x = y = 0; return false; } double k = mScale / depth; x = mCx + M.Dot(v, mRight) * k; y = H / 2.0 - M.Dot(v, mUp) * k; return true;
    }
    static void MapPath(IReadOnlyList<V3> ps, double w, Col c, double a)
    {
        double px = 0, py = 0; bool had = false; foreach (V3 p in ps) { bool ok = MapAt(p, out double x, out double y, out _) && Math.Abs(x) < 1e7 && Math.Abs(y) < 1e7; if (ok && had) GLine(px, py, x, y, w, c, a); had = ok; px = x; py = y; }
    }
    /// <summary>The whole way round of a body, its points closer together near where it is now.</summary>
    static V3[] MapOrbit(MapBody b, double hours)
    {
        if (b.Planet == null && b.Def.Oval > .5)
        {   // a comet's: by how far round it is as seen from its orbit's middle, or it would turn its corner by the star in two steps
            const int K = 220; var c = new V3[2 * K + 1]; double e = b.Def.Oval, year = b.Def.YearHours, mean = 2 * Math.PI * hours / year + b.Sky.Start, E0 = Math.IEEERemainder(mean, 2 * Math.PI), a0 = E0 - e, a1 = E0 + e; for (int i = 0; i < 40; i++) { double m = (a0 + a1) / 2; if (m - e * Math.Sin(m) < E0) a0 = m; else a1 = m; }
            for (int i = -K; i <= K; i++) { double s = i / (double)K, E = a0 + Math.PI * s * (.25 + .75 * s * s); c[i + K] = Orrery.PlanetKm(b.Def, b.Sky.Start, hours + (E - e * Math.Sin(E) - (a0 - e * Math.Sin(a0))) / (2 * Math.PI) * year); } return c;
        }
        const int N = 90; var l = new V3[2 * N + 1]; double half = (b.Planet == null ? b.Def.YearHours : Orbit.Month(b.Def.Round.Km, b.Def.Round.Planet.Mass) / 3600) / 2;
        for (int i = -N; i <= N; i++) { double s = i / (double)N, h = hours + half * s * s * s; l[i + N] = b.Planet == null ? Orrery.PlanetKm(b.Def, b.Sky.Start, h) : b.Planet.At + Orrery.MoonKm(b.Sky, h); } return l;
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
        mAsked = (at, rr, k, mUni); int u = mUni; bool sun = mSun; mStarTask = Task.Run(() => FindStars(u, at, rr, k, sun));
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

    /// <summary>A planet close enough to be more than a dot: its picture on it, its day and night side.</summary>
    static void MapBall(MapBody b, double hours)
    {
        double rad = b.Px, cx = b.X, cy = b.Y, x0 = Math.Max(0, cx - rad), x1 = Math.Min(W, cx + rad), y0 = Math.Max(0, cy - rad), y1 = Math.Min(H, cy + rad); if (x1 <= x0 || y1 <= y0) return; var px = SkyMaps.Want(b.Def); var (ax, ay, az) = Orrery.AxesOf(b.Def, b.Sky, hours);
        V3 light = M.Nrm(b.At * -1), toC = M.Nrm(mMid + mToCam * mDist - b.At), right = M.Nrm(mRight - toC * M.Dot(mRight, toC)), up = M.Cross(toC, right); double st = Math.Max(3 * S, rad / 45);
        int rows = Math.Clamp((int)((y1 - y0) / st), 6, 130), cols = Math.Clamp((int)((x1 - x0) / st), 6, 150), n = cols + 1; var vx = new (float x, float y, float r, float g, float b)[(rows + 1) * n];
        if (b.Def.Bar > .05) for (int i = 3; i >= 1; i--) MapDisc(cx, cy, rad * (1 + i * .012) + i * S * .5, .45f, .65f, 1f, .10f);
        for (int j = 0; j <= rows; j++)
        {
            double sy = y0 + (y1 - y0) * j / rows, v = Math.Clamp((cy - sy) / rad, -1, 1), half = Math.Sqrt(Math.Max(0, 1 - v * v)) * rad, l = Math.Max(x0, cx - half), e = Math.Max(l, Math.Min(x1, cx + half));
            for (int i = 0; i < n; i++)
            {
                double sx = l + (e - l) * i / cols, a = (sx - cx) / rad, c = Math.Sqrt(Math.Max(0, 1 - a * a - v * v)); V3 q = right * a + up * v + toC * c; double lit = (.08 + .92 * M.Sm(-.08, .55, M.Dot(q, light))) * (.75 + .25 * c), r = b.Plain.X, g = b.Plain.Y, bl = b.Plain.Z;
                if (px != null)
                {
                    double la = Math.Asin(Math.Clamp(M.Dot(q, ay), -1, 1)), lo = Math.Atan2(M.Dot(q, ax), M.Dot(q, az)); int tx = Math.Clamp((int)((lo / Math.PI + 1) / 2 * Orrery.MapW), 0, Orrery.MapW - 1), ty = Math.Clamp((int)((.5 - la / Math.PI) * Orrery.MapH), 0, Orrery.MapH - 1), o = (ty * Orrery.MapW + tx) * 4;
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
        if (startScreen || mStar != mHome || PlanetBody.Mu <= 0) return; double wide = mScale / mDist, unit = World.Planet.Scale / 1000, mu = PlanetBody.Mu, reach = Travel.Reach(World.Planet) * 1.01;
        List<V3> Way(V3 r, V3 v)
        {
            var l = new List<V3>(); var s = Kepler.Shape(r, v, mu); if (s.e < 1 && s.apo < reach) { for (int i = -90; i <= 90; i++) { double q = i / 90.0; l.Add(Orrery.ToStar(Kepler.Propagate(r, v, mu, s.period / 2 * q * q * q).r)); } return l; }
            double t = 0; for (int i = 0; i < 500; i++) { var (p, w) = Kepler.Propagate(r, v, mu, t); l.Add(Orrery.ToStar(p)); if (p.Len > reach || p.Len < World.R) break; t += p.Len / Math.Max(1, w.Len) * .04; } return l; // (out of it, or down)
        }
        foreach (var v in Vessels.All)
        {
            if (v.Count < 20 || v.Asleep) continue; V3 c = v.ToWorld(v.CoM); if (c.Len - World.R < World.HMAX + 64 || c.Len * unit * wide < 3 * S) continue; bool mine = Pilot.V == v || P.ride == v; MapPath(Way(c, Turning.Seen(v)), mine ? 1.5 * S : S, cGood, mine ? .9 : .4);
            if (!mine && MapAt(Orrery.ToStar(c), out double x, out double y, out _)) { MapDisc(x, y, 2 * S, cGood.R, cGood.G, cGood.B, 1); GText(v.Name.ToUpperInvariant(), x, y, cGood, .8); }
        }
    }

    // ---------- the whole of it
    static void DrawMap()
    {
        fs = S * (W >= 1180 * S ? 1.25 : 1); lh = 11.5 * fs; (gX, gY, gW, gH2) = (0, 0, W, H); double now = Environment.TickCount64 / 1000.0, dt = mLast == 0 ? .016 : Math.Min(.1, now - mLast); mLast = now; double hours = startScreen ? 0 : Orrery.Hours, side = Math.Min(W * .36, 47 * GW * fs), top = 24 * fs;
        Rect(0, 0, W, H, .008f, .012f, .03f, 1); foreach (var b in mSystem) { b.At = Orrery.PlanetKm(b.Def, b.Sky.Start, hours); foreach (var m in b.Moons) m.At = b.At + Orrery.MoonKm(m.Sky, hours); }

        // ---- the mouse
        bool over = mx < W - side && my > top && my < H - 15 * fs, pickNow = false; if (over && scroll != 0) { mWantDist *= Math.Pow(1.28, -scroll); scroll = 0; } mWantDist = Math.Clamp(mWantDist, (mBody?.RadiusKm ?? mStarIs.Radius * 695700) * 1.35, 7e5 * LightYear);
        mDist *= Math.Pow(mWantDist / mDist, 1 - Math.Exp(-dt * 9)); mOff *= Math.Exp(-dt * 7); mMid = (mBody?.At ?? new V3()) + mOff; if (clicked && over) { clicked = false; mDown = true; mMoved = false; mPx = mx; mPy = my; mTyping = false; }
        if (mDown) { double dx = mx - mPx, dy = my - mPy; if (mMoved || Math.Abs(dx) + Math.Abs(dy) > 4 * S) { mMoved = true; mYaw -= dx * .006 / S; mWantYaw = null; mPitch = Math.Clamp(mPitch + dy * .006 / S, -1.55, 1.55); mPx = mx; mPy = my; } if (!down) { mDown = false; pickNow = !mMoved; } }
        if (mWantYaw is { } wy) { double off = Math.IEEERemainder(wy - mYaw, 2 * Math.PI); mYaw += off * (1 - Math.Exp(-dt * 5)); if (Math.Abs(off) < .002) mWantYaw = null; } mCx = (W - side) / 2;
        mToCam = new V3(Math.Cos(mPitch) * Math.Sin(mYaw), Math.Sin(mPitch), Math.Cos(mPitch) * Math.Cos(mYaw)); mRight = new V3(Math.Cos(mYaw), 0, -Math.Sin(mYaw)); mUp = M.Cross(mToCam, mRight); mScale = H / 2.0 / MapTan;
        object hit = null; double best = 11 * S, hitX = 0, hitY = 0; void Hit(object what, double d, double x, double y) { if (over && d < best) { best = d; hit = what; hitX = x; hitY = y; } }

        // ---- stars
        MapStars(); double far = mDist / LightYear, edge = mStarsFor.r; V3 o = Universe.Where(mUni, mStar); int shown = 0;
        foreach (var s in mStars)
        {
            if (s.N == mStar || !MapAt((s.Ly - o) * LightYear, out double x, out double y, out double depth) || x < 0 || x > W || y < 0 || y > H) continue;
            double fade = Math.Clamp((edge - (s.Ly - mStarsFor.at).Len) / (edge * .3), 0, 1), near = Math.Clamp(far / (depth / LightYear) * 1.1, .6, 2.2), z = s.Size * near * S * (far > .004 ? 1.75 : 1.3); float a = (float)(fade * Math.Clamp(.35 + near * .5, .3, 1)); if (a < .02) continue;
            shown++; if (z > 2.2 * S) Rect(x - z, y - z, 2 * z, 2 * z, s.R, s.G, s.B, a * .13f); Rect(x - z / 2, y - z / 2, z, z, s.R, s.G, s.B, a); if (far > .004 && a > .2) Hit(s.N, Math.Sqrt((x - mx) * (x - mx) + (y - my) * (y - my)), x, y);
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
        MapWays(); foreach (var b in bodies) { b.Seen = MapAt(b.At, out b.X, out b.Y, out b.Depth); b.Px = b.Seen ? b.RadiusKm * mScale / b.Depth : 0; }
        // the sphere of influence of the one picked, and of the one one is in
        void Sphere(MapBody b, Col c, double a)
        {
            if (b == null || !b.Seen || !bodies.Contains(b)) return; double rr = b.Def.GameReachKm * b.Def.Scale * mScale / b.Depth; if (rr < Math.Max(b.Px * 1.15, 5 * S)) return; MapRing(b.X, b.Y, rr, 1.2 * S, c, a, true); if (rr > 26 * fs && rr < H) Text("SPHERE OF INFLUENCE", b.X, b.Y - rr - 9 * fs, fs, c.R, c.G, c.B, (float)a, true);
        }
        var hereB = HereBody(); Sphere(mPick, cWarn, .7); if (hereB != mPick) Sphere(hereB, cGood, .5);

        // ---- the bodies, the farther first
        var tags = new List<(double x, double y, double w)>(); bool Free(double x, double y, double w) { foreach (var q in tags) if (Math.Abs(q.y - y) < 9 * fs && x < q.x + q.w && q.x < x + w) return false; tags.Add((x, y, w)); return true; }
        foreach (var b in bodies.Where(b => b.Seen).OrderByDescending(b => b.Depth))
        {
            if (b.X < -b.Px - 50 || b.X > W + b.Px + 50 || b.Y < -b.Px - 50 || b.Y > H + b.Px + 50) continue; if (b.Def.Comet) MapTail(b); MapGiantRing(b, false); double dot = (b.Planet != null || b.Def.Little ? 1.7 : b.Def.Kind == PlanetKind.Gas ? 3.4 : 2.5) * S, sz = Math.Max(b.Px, dot); if (b.Px < dot) MapDisc(b.X, b.Y, dot, (float)b.Plain.X, (float)b.Plain.Y, (float)b.Plain.Z, 1); else MapBall(b, hours); MapGiantRing(b, true);
            Hit(b, Math.Max(0, Math.Sqrt((b.X - mx) * (b.X - mx) + (b.Y - my) * (b.Y - my)) - sz) - 4 * S, b.X, b.Y); if (b == mPick && b.Px < H) MapRing(b.X, b.Y, sz + 4 * fs, 1.4 * S, cWarn, .9);
            if (b.Px < H * .4 && Free(b.X + sz, b.Y, TextW(b.Label, fs) + 8 * fs)) GText(b.Label + (Universe.Habitable(b.Def) ? " *" : ""), b.X + sz, b.Y, b == mPick ? cWarn : b.Planet == null && !b.Def.Little ? cWhite : cDim);
        }
        if (!startScreen && mStar == mHome && far < .004 && MapAt(Orrery.ToStar(Pilot.Seated ? Pilot.V.ToWorld(Pilot.V.CoM) : P.on ? P.p : new V3(C.x, C.y, C.z)), out double ux, out double uy, out _))
        {
            MapRing(ux, uy, 4 * fs, 1.5 * S, cGood, 1); Rect(ux - S, uy - S, 2 * S, 2 * S, 1, 1, 1, 1); if (Free(ux - 30 * fs, uy + 10 * fs, 60 * fs)) Text(Pilot.Seated ? "YOUR SHIP" : "YOU", ux, uy + 6 * fs, fs, cGood.R, cGood.G, cGood.B, 1, true);
        }
        if (hit is long hn) { MapRing(hitX, hitY, 6 * fs, S, cWhite, .8); GText(StarName(hn), hitX + 4 * fs, hitY - 9 * fs, cWhite); } else if (hit is MapBody hv && hv != mPick) MapRing(hitX, hitY, Math.Max(hv.Px, 3 * S) + 4 * fs, S, cWhite, .8);

        // ---- a click
        if (pickNow && hit != null)
        {
            bool twice = Environment.TickCount64 - mLastClick < 450 && Equals(mLastHit, hit); mLastClick = Environment.TickCount64; mLastHit = hit; fcScroll = 0;
            if (hit is MapBody b) { mPick = b; mPickStar = long.MinValue; GoBody(b, twice); } else { long n = (long)hit; mPick = null; mPickStar = n; if (n != mStar) GoStar(n); else GoBody(null, false); if (twice) mWantDist = SystemKm() * 3.2; }
        }

        // ---- the bar over it, the line under it, what is picked
        Rect(0, 0, W, top, .03f, .05f, .08f, .9f); double bx = 6 * fs, by = 5 * fs; Text($"UNIVERSE {mUni}", bx, by + 3 * fs, fs, cWhite.R, cWhite.G, cWhite.B); bx += TextW($"UNIVERSE {mUni}", fs) + 12 * fs;
        void B(string t, Action act) { double w = TextW(t, fs) + 10 * fs; if (FcButton(bx, by, w, t, cWhite)) act(); bx += w + 4 * fs; }
        if (!startScreen) B("WHERE YOU ARE", () => { if (mStar != mHome) GoStar(mHome); var h = HereBody(); mPick = h; mPickStar = h == null ? mHome : long.MinValue; GoBody(h, h != null); if (h == null) mWantDist = SystemKm() * 3.2; });
        if (mBegan != null && mBegan.Star != mHome) B("WHERE YOU BEGAN", () => { if (mStar != mBegan.Star) GoStar(mBegan.Star); mPick = mSystem.SelectMany(q => q.Moons.Prepend(q)).FirstOrDefault(q => q.Def.At is { } p && p.Planet == mBegan.Planet && p.Moon == mBegan.Moon); mPickStar = mPick == null ? mStar : long.MinValue; fcScroll = 0; GoBody(mPick, mPick != null); if (mPick == null) mWantDist = SystemKm() * 3.2; });
        B("THE PLANETS", GoSystem); B("STARS NEAR IT", () => { GoBody(null, false); mWantDist = 45 * LightYear; }); B("THE WHOLE UNIVERSE", () => { GoBody(null, false); mWantDist = 5.6e5 * LightYear; });
        { string t = mTyping ? "STAR " + mType + (Environment.TickCount64 / 400 % 2 == 0 ? "_" : " ") + " (ENTER)" : "GO TO STAR NUMBER..."; double w = Math.Max(TextW(t, fs), 21 * GW * fs) + 10 * fs; if (FcButton(bx, by, w, t, mTyping ? cWarn : cWhite, mTyping)) { mTyping = true; mType = ""; } }
        { double w = TextW("CLOSE (M)", fs) + 10 * fs; if (FcButton(W - w - 6 * fs, by, w, "CLOSE (M)", cDim)) { ToggleMap(); return; } }
        Rect(0, H - 14 * fs, W - side, 14 * fs, .03f, .05f, .08f, .85f); string few = far < .004 ? "" : mStarsFor.k > 1 ? $"  1 STAR IN {((double)mStarsFor.k * mStarsFor.k * mStarsFor.k).ToString(mStarsFor.k < 1000 ? "N0" : "0.0E0", IC)} IS SHOWN" : $"  {N0(shown)} STARS";
        string line = $"VIEW: {MapLen(mDist * MapTan * 2)}{few}"; foreach (string q in new[] { "DRAG: TURN", "WHEEL: ZOOM", "CLICK: PICK", "TWICE: GO THERE", "*: FIT TO LIVE ON" }) if (TextW(line + "   " + q, fs) < W - side - 12 * fs) line += "   " + q; Text(line, 6 * fs, H - 10.5 * fs, fs, cDim.R, cDim.G, cDim.B);
        Rect(W - side, top, side, H - top, .03f, .05f, .08f, .88f); fcTop = top + 6 * fs; fcBottom = H - 6 * fs; FcBoxes(mPick != null ? MapAbout(mPick) : MapAboutStar(), W - side + 5 * fs, fcTop, side - 13 * fs);
    }
    static string MapLen(double km) => km >= LightYear * .05 ? $"{(km / LightYear).ToString(km > LightYear * 100 ? "N0" : "0.0", IC)} LIGHT YEARS" : km >= AUkm * .1 ? $"{(km / AUkm).ToString(km > AUkm * 100 ? "N0" : "0.00", IC)} AU" : $"{km.ToString("N0", IC)} KM";

    // ---------- what is known of it
    static string MNum(double v, string f = "0.00") => v.ToString(f, IC);
    static string MBoth(double gameKm, double scale) => $"{gameKm.ToString(gameKm < 10 ? "0.00" : "N0", IC)} KM ({(gameKm * scale).ToString("N0", IC)})";
    static List<FcBox> MapAbout(MapBody b)
    {
        var d = b.Def; var l = new List<FcBox>(); double K = Math.Sqrt(d.Scale), esc = Math.Sqrt(2 * d.Gravity * d.GameRadius); string thin = d.Gravity < .1 ? "0.0000" : "0.00";
        var a = new FcBox($"{d.What.ToUpperInvariant()} {b.Label}"); l.Add(a); a.Note(d.Kind == PlanetKind.Gas ? "A GAS GIANT, NO GROUND TO STAND ON" : $"A {(d.Small && d.Shape != MoonShape.Round ? d.Shape == MoonShape.Rock ? "LOOSE " : "LUMPY " : "")}{d.Look.ToString().ToUpperInvariant()} WORLD OF {(d.Carbon > 0 ? "CARBON" : d.Iron > .8 ? "IRON" : d.Kind.ToString().ToUpperInvariant())}", cWhite);
        if (d.Ring is { Thick: > 0 } g) a.Row("ITS RINGS", $"{MNum(g.In)} TO {MNum(g.Out)} RADII, {(g.Thick > .6 ? "DENSE" : "THIN")}"); if (d.Comet) a.Row("ITS TAIL", Orrery.TailKm(d, b.At.Len / AUkm) is > 0 and var tail ? $"{MNum(tail / AUkm)} AU LONG" : "NONE: TOO FAR FROM ITS STAR").Row("NEAREST / FARTHEST", $"{MNum(d.Distance * (1 - d.Oval))} / {MNum(d.Distance * (1 + d.Oval))} AU"); if (HereBody() == b) a.Note("YOU ARE HERE", cGood); if (Universe.Habitable(d)) a.Note("FIT TO LIVE ON", cGood); else if (d.Life) a.Note("IT HAS LIFE", cGood);
        var acts = new List<(string, bool, Action)> { ("GO CLOSE", false, () => GoBody(b, true)) }; if (b.Planet != null) acts.Add(("ITS PLANET", false, () => { mPick = b.Planet; fcScroll = 0; GoBody(b.Planet, true); })); else acts.Add(("ITS STAR", false, () => { mPick = null; mPickStar = mStar; fcScroll = 0; GoSystem(); }));
        if (startScreen && !d.NoGround && (d.IsMoon || d.GameRadius >= PlanetDef.GridFrom)) acts.Add(("START HERE", false, () => { universeStr = mUni.ToString(); planetStr = d.At.Star == Universe.Sun ? d.Name.ToLowerInvariant() : $"{(Universe.Rules < Universe.Latest ? "old:" : "")}{d.At.Star}:{d.At.Planet}{(d.At.Moon > 0 ? ":" + d.At.Moon : "")}"; ToggleMap(); }));
        if (!startScreen && Pilot.Seated && d.Name != World.Planet.Name && (Travel.Moons.Concat(Travel.Planets).Any(q => q.Def.Name == d.Name) || World.Planet.IsMoon && Travel.Parent?.Name == d.Name || TripPilot.Find(d.Name) != null)) acts.Add(("FLY THERE", false, () => { ToggleMap(); ToggleFlightComputer(); FcGo(FcOrbitPage); mWant = d.Name; })); a.Buttons(acts.ToArray()); if (d.NoGround || d.IsMoon || d.GameRadius >= PlanetDef.GridFrom) MapTeleport(a, d);
        var s = new FcBox("SIZE AND PULL (LIFE-SIZE IN BRACKETS)"); l.Add(s);
        s.Row("RADIUS", MBoth(d.GameRadius / 1000, d.Scale)).Row("MASS", $"{(d.Mass < .001 ? d.Mass.ToString("0.0E0", IC) : MNum(d.Mass, "0.000"))} EARTHS").Row("DENSITY", $"{MNum(d.Density / 1000)} T/M3").Row("GRAVITY", $"{MNum(d.Gravity, thin)} M/S2 ({MNum(d.Gravity / PlanetBody.G0, thin)} G)").Row("TO ESCAPE IT", $"{N0(esc)} M/S ({MNum(esc * K / 1000)} KM/S)").Row("LOWEST ORBIT", $"{N0(esc / Math.Sqrt(2))} M/S")
            ; if (!d.NoGround) s.Row("IRON IN IT", $"{MNum(d.Iron * 100, "0")}%");
        var w = new FcBox("DAY, YEAR AND WAY ROUND"); l.Add(w);
        if (d.IsMoon) w.Row("DAY, NOON TO NOON", Turning.DayText(d)).Row("ROUND", b.Planet.Label).Row("DISTANCE", MBoth(d.Round.GameKm, d.Scale)).Row("ONCE ROUND IN", $"{FlightData.Time(d.Round.GameMonth)} ({MNum(d.Round.GameMonth * K / 86400)} DAYS)").Row("OVAL / TILT", $"{MNum(d.Round.Oval, "0.000")} / {MNum(d.Round.Tilt, "0.0")} DEG").Note("ALWAYS THE SAME SIDE TO ITS PLANET");
        else w.Row("DAY, NOON TO NOON", Turning.DayText(d)).Row("YEAR", Turning.YearText(d)).Row("FROM ITS STAR", $"{MNum(d.Distance, "0.000")} AU").Row("IN THE GAME", $"{d.GameDistanceKm.ToString("N0", IC)} KM").Row("LIFE-SIZE: TURNS IN / YEAR", $"{MNum(d.TurnHours, "0.0")} HOURS / {N0(d.YearHours / 24)} DAYS").Row("OVAL / AXIS LEANS", $"{MNum(d.Oval, "0.000")} / {MNum(d.Tilt, "0.0")} DEG");
        if (!startScreen && !Turning.On && d.Name == World.Planet.Name) w.Note($"IN THIS OLDER WORLD THE SUN GOES ROUND IN {Settings.SET.day / 60:0.#} MIN (SETTINGS)");
        w.Row("SUNLIGHT", $"{N0(d.Sunlight)} W/M2 ({MNum(d.Sunlight / PlanetDef.EarthSun)} X EARTH'S)");
        MapMade(l, d);
        var so = new FcBox("SPHERE OF INFLUENCE (SOI)"); l.Add(so); so.Row("RADIUS", MBoth(d.GameReachKm, d.Scale), cWarn).Row("", d.GameReachKm * 1000 < d.GameRadius * 3 ? d.IsMoon && d.Shape == MoonShape.Rock ? "VERY SMALL: 2 KM ARE TAKEN" : "VERY SMALL: 3 RADII ARE TAKEN" : $"{N0(d.GameReachKm * 1000 / d.GameRadius)} TIMES ITS RADIUS").Note($"OUTSIDE IT YOU ORBIT {(b.Planet != null ? b.Planet.Label : StarName(mStar))}");
        if (d.Kind != PlanetKind.Gas)
        {
            bool air = d.Bar >= 1e-4; var c = new FcBox("ITS SURFACE"); l.Add(c); c.Row("WARMTH, ON AVERAGE", $"{MNum(d.Temp - 273.15, "0")} C").Row("AIR", d.AirText.ToUpperInvariant(), air ? null : cBad);
            c.Row("SEA", d.Sea > 0 ? $"{MNum(d.Sea * 100, "0")}%{(d.Look == PlanetLook.Frozen ? ", FROZEN" : "")}" : d.Lakes > 0 ? $"{MNum(d.Lakes * 100, "0")}% LIQUID METHANE" : d.Buried is { water: > 0 } sea ? $"{N0(sea.water)} M DEEP, UNDER {N0(sea.ice)} M OF ICE" : "NONE").Row("LIFE", d.Life ? "PLANTS AND ANIMALS" : "NONE", d.Life ? cGood : null).Row("MOUNTAINS TO", $"{N0(d.Mountains * d.High)} M ({N0(d.Mountains)})").Row("VOLCANOES TO", d.Volcanoes > 0 ? $"{N0(d.Volcanoes * d.High)} M" : "NONE")
                .Row("RADIATION ON IT", Radiation.Text(Radiation.Ground(d)).ToUpperInvariant().Replace('\u039C', '\u00B5')).Row("CRUST", d.Plates ? "MOVING PLATES" : "ONE PIECE").Row("CRATERS", d.Craters > .6 ? "EVERYWHERE" : d.Craters > .2 ? "MANY" : d.Craters > 0 ? "FEW" : "NONE").Row("GEYSERS", d.Vents switch { GeyserKind.Water => "WATER, FROM A SEA UNDER THE ICE", GeyserKind.Nitrogen => "NITROGEN, BY DAY", GeyserKind.Sulphur => "SULPHUR DIOXIDE", GeyserKind.Comet => "WHILE THE STAR IS NEAR", _ => "NONE" }, d.Vents != GeyserKind.None ? cGood : null).Row("SEED OF ITS GROUND", d.Seed.ToString());
        }
        if (b.Moons.Count > 0) { var m = new FcBox($"ITS MOONS ({b.Moons.Count})"); l.Add(m); foreach (var q in b.Moons) m.Row(q.Label, $"R {PlanetDef.Length(q.Def.GameRadius).ToUpperInvariant()}, {N0(q.Def.Round.GameKm)} KM OFF"); MapPicks(m, b.Moons); } else if (b.Planet == null) l.Add(new FcBox("IT HAS NO MOONS"));
        return l;
    }
    /// <summary>What it is made of: all of it, its crust by elements, what lies frozen on it, its air.</summary>
    static void MapMade(List<FcBox> l, PlanetDef d)
    {
        var c = Composition.Of(d); var b = new FcBox("WHAT IT IS MADE OF (BY WEIGHT)"); l.Add(b); if (c.All.Count == 0) b.Note("NOBODY CAN KNOW", cDim); foreach (var (what, pct) in c.All) b.Row(what.ToUpperInvariant(), Composition.Percent(pct)); void Named(string q, Col? k = null) => FcWrap(b, q, k);
        var ores = OreRules.Of(d); if (ores.Count > 0) { b = new FcBox(d.Terrain < 5 ? "ORES IN ITS GROUND (A WORLD OF BEFORE)" : "ORES IN ITS GROUND, AGAINST EARTH"); l.Add(b); foreach (var (id, much) in ores.OrderByDescending(q => q.much)) b.Row(Blocks.DEFS[id].Name.ToUpperInvariant(), OreRules.Say(id, much), much >= 1.3 ? cGood : much < .1 ? cDim : null); }
        if (c.Crust.Count > 0) { b = new FcBox("ITS CRUST"); l.Add(b); Named(c.About, cWhite); foreach (var (what, pct) in c.Crust) if (pct >= .05) b.Row(what.ToUpperInvariant(), Composition.Percent(pct)); }
        if (c.Ices.Count > 0) { b = new FcBox("FROZEN WHERE IT IS COLDEST"); l.Add(b); b.Row("THERE, ON AVERAGE", $"{MNum(Composition.Coldest(d) - 273.15, "0")} C"); foreach (var (what, _) in c.Ices) b.Note(what.ToUpperInvariant(), cBlue); }
        if (c.Air.Count > 0) { b = new FcBox(d.NoGround ? "ITS CLOUD TOPS (BY VOLUME, THEIR MASS IN ALL)" : "ITS AIR (BY VOLUME, ITS MASS IN ALL)"); l.Add(b); double all = AirKg(d), mm = c.Air.Sum(q => q.pct * MolOf(q.what)); foreach (var (what, pct) in c.Air) b.Row(what.ToUpperInvariant(), d.NoGround || mm <= 0 ? Composition.Percent(pct) : $"{Composition.Percent(pct)}   {Big(all * pct * MolOf(what) / mm)}"); if (!d.NoGround && all > 0) b.Row("ALL OF IT", Big(all)); }
    }
    static void MapPicks(FcBox box, List<MapBody> bs) { for (int i = 0; i < bs.Count; i += 3) box.Buttons(bs.Skip(i).Take(3).Select(q => (q.Label, false, (Action)(() => { mPick = q; mPickStar = long.MinValue; fcScroll = 0; GoBody(q, true); }))).ToArray()); }
    static readonly (string name, Func<Star, bool> of)[] MapKinds = { ("RED GIANT", s => s.Kind == StarKind.Giant && s.Radius > 40), ("SUPERGIANT", s => s.Kind == StarKind.Super), ("BLUE STAR", s => s.Kind == StarKind.Main && s.Heat > 12000), ("BROWN DWARF", s => s.Kind == StarKind.Brown), ("WHITE DWARF", s => s.Kind == StarKind.White), ("NEUTRON STAR", s => s.Kind == StarKind.Neutron), ("PULSAR", s => s.Pulse > 0), ("BLACK HOLE", s => s.Kind == StarKind.Hole), ("ONE WITH A DISC", s => s.Kind == StarKind.Hole && s.Fed > 0) };
    static Task<(long star, double ly)> mFind; static string mFinding, mFound; static CancellationTokenSource mFindStop;
    /// <summary>To the nearest star of a rare kind (searched for on other threads), or into the middle.</summary>
    static void MapFind(List<FcBox> l, long n, V3 at)
    {
        if (Universe.Rules < 2) return; if (mFind is { IsCompleted: true } t) { mFind = null; if (t.IsCompletedSuccessfully && t.Result.star > 0) { mFound = $"THE NEAREST {mFinding}: {MNum(t.Result.ly, "N0")} LIGHT YEARS"; long to = t.Result.star; mPick = null; mPickStar = to; fcScroll = 0; GoStar(to); mWantDist = Math.Clamp(SystemKm() * 3.2, mStarIs.Radius * 695700 * 8, 1e12); } else mFound = $"NO {mFinding} NEAR HERE"; }
        var b = new FcBox("THE NEAREST ..."); l.Add(b); int u = mUni; void Go(string name, Func<Star, bool> of) { mFindStop?.Cancel(); var c = mFindStop = new(); mFinding = name; mFound = null; mFind = Task.Run(() => Universe.Nearest(u, at, n, of, c.Token)); }
        for (int i = 0; i < MapKinds.Length; i += 3) b.Buttons(MapKinds.Skip(i).Take(3).Select(k => (k.name, false, (Action)(() => Go(k.name, k.of)))).ToArray()); b.Buttons(("THE BLACK HOLE IN THE MIDDLE", false, () => { mFound = null; mPick = null; mPickStar = Universe.Middle; fcScroll = 0; GoStar(Universe.Middle); mWantDist = mStarIs.Radius * 695700 * 12; }));
        if (mFind != null) b.Note($"LOOKING FOR THE NEAREST {mFinding} ...", cWarn); else if (mFound != null) b.Note(mFound, cGood);
    }
    static List<FcBox> MapAboutStar()
    {
        long n = mStar; var l = new List<FcBox>(); var s = mStarIs; var a = new FcBox(StarName(n)); l.Add(a); a.Note($"{(s.What[0] is 'o' ? "AN" : "A")} {s.What.ToUpperInvariant()}", cWhite); if (n == mHome && !startScreen) a.Note("YOU ARE AT THIS STAR", cGood); V3 w = Universe.Where(mUni, n); a.Buttons(("ITS PLANETS", false, GoSystem), ("GO CLOSE", false, () => GoBody(null, true))); MapTeleport(a, PlanetDef.OfStar(new PlanetDef { Star = s }, new(mUni, n, 0)));
        a.Row("MASS", $"{MNum(s.Mass, s.Mass > 1000 ? "N0" : "0.00")} SUNS").Row("RADIUS", s.Radius < .001 ? $"{MNum(s.Radius * 695700, s.Radius < 1e-4 ? "0.0" : "N0")} KM" : $"{MNum(s.Radius, s.Radius < .1 ? "0.0000" : s.Radius > 50 ? "N0" : "0.00")} SUNS").Row("", MBoth(s.Radius * 695700 / PlanetDef.Game, PlanetDef.Game)).Row(s.Kind == StarKind.Hole ? "ITS DISC OF GAS" : "SURFACE", s.Kind == StarKind.Hole ? s.Fed > 0 ? "GLOWING" : "NONE: ONLY BENT STARLIGHT" : $"{N0(s.Heat)} K").Row("LIGHT", s.Light < 1e-9 ? "NONE" : $"{(s.Light < 1e-4 ? s.Light.ToString("0.0E0", IC) : MNum(s.Light, s.Light > 100 ? "N0" : s.Light < .01 ? "0.0000" : "0.000"))} SUNS").Row("AGE", s.Age < .5 ? $"{MNum(s.Age * 1000, s.Age < .01 ? "0.0" : "N0")} MILLION YEARS" : $"{MNum(s.Age, "0.0")} BILLION YEARS").Row(s.Kind switch { StarKind.Main => "IT SHINES FOR", StarKind.Brown => "IT NEVER SHONE", _ => "IT SHONE FOR" }, s.Kind == StarKind.Brown ? "TOO LIGHT" : n == Universe.Middle ? "NOBODY KNOWS" : s.Life < .5 ? $"{MNum(s.Life * 1000, s.Life < .01 ? "0.0" : "N0")} MILLION YEARS" : $"{MNum(s.Life, s.Life < 20 ? "0.0" : "N0")} BILLION YEARS").Row("LIGHT LIKE EARTH'S AT", s.Light < 1e-9 ? "NOWHERE" : $"{MNum(Math.Sqrt(s.Light), s.Light < .01 ? "0.0000" : "0.00")} AU").Row("SOI", "ALL SPACE BETWEEN ITS PLANETS", cWarn);
        if (s.Born > 0 && s.Kind > StarKind.Brown) a.Row("BORN WITH", $"{MNum(s.Born, "0.0")} SUNS"); if (s.Pulse > 0) a.Row("IT TURNS ONCE IN", $"{MNum(s.Pulse, "0.00")} S"); MapFind(l, n, w); if (n > 0 || n == Universe.Middle) a.Row("FROM STAR 0", $"{MNum(w.Len, "N1")} LIGHT YEARS"); if (n != mHome && mHome > 0) a.Row("FROM YOU", $"{MNum((w - Universe.Where(mUni, mHome)).Len, "N1")} LIGHT YEARS");
        MapMade(l, PlanetDef.OfStar(new PlanetDef { Star = s }, new(mUni, n, 0)));
        var big = mSystem.Where(b => !b.Def.Little).ToList(); var little = mSystem.Where(b => b.Def.Little).ToList(); foreach (var q in mBelts) a.Row(q.Icy ? "BELT OF ICE" : "BELT OF STONES", $"{MNum(q.In, "0.0")} TO {MNum(q.Out, "0.0")} AU");
        var p = new FcBox($"ITS PLANETS ({big.Count})"); l.Add(p); foreach (var b in big) p.Row($"{b.Def.At.Planet}. {(b.Def.Kind == PlanetKind.Gas ? "GIANT" : b.Def.Carbon > 0 ? "CARBON" : b.Def.Iron > .8 ? "IRON" : b.Def.Look.ToString().ToUpperInvariant())}{(Universe.Habitable(b.Def) ? " *" : "")}", $"{MNum(b.Def.Distance, b.Def.Distance < 10 ? "0.00" : "0.0")} AU, R {N0(b.Def.GameRadius / 1000)} KM{(b.Moons.Count > 0 ? $", {b.Moons.Count} MOON{(b.Moons.Count > 1 ? "S" : "")}" : "")}", Universe.Habitable(b.Def) ? cGood : null);
        MapPicks(p, big); if (little.Count == 0) return l; p = new FcBox($"SMALL BODIES ({little.Count})"); l.Add(p); foreach (var b in little) p.Row(b.Label, $"{b.Def.What.ToUpperInvariant()}, {MNum(b.Def.Distance, "0.0")} AU, R {PlanetDef.Length(b.Def.GameRadius).ToUpperInvariant()}"); MapPicks(p, little); return l;
    }

    // ---------- the keyboard
    public static bool MapEditing => mapOpen && mTyping;
    public static void MapChar(char c) { if (c >= '0' && c <= '9' && mType.Length < 16) mType += c; }
    /// <summary>A key while the map is open. True: it was the map's (the game's own time warp and window keys go on).</summary>
    public static bool MapKey(Keys k)
    {
        if (!mapOpen) return false;
        if (mTyping)
        {
            if (k == Keys.Backspace && mType.Length > 0) mType = mType[..^1]; if (k is Keys.Escape or Keys.Enter or Keys.KeyPadEnter) mTyping = false; if (k is Keys.Enter or Keys.KeyPadEnter && long.TryParse(mType, out long n) && n <= Universe.MaxStar) { GoStar(n); mPick = null; mPickStar = mStar; mWantDist = SystemKm() * 3.2; } return true;
        }
        if (k is Keys.Escape or Keys.M or Keys.Tab) { ToggleMap(); return true; } return k is not (Keys.F11 or Keys.F10 or Keys.Period or Keys.Comma or Keys.Slash);
    }
    /// <summary>Benches: "universe", "near", "system", a star's number, or a body's name (and from how many of its radii off).</summary>
    public static void MapShow(string what)
    {
        if (!mapOpen) ToggleMap(); var kv = what.Split(','); string n = kv[0]; if (n == "universe") { GoBody(null, false); mWantDist = 5.6e5 * LightYear; } else if (n == "find") { var k = MapKinds.First(q => q.name.Equals(kv[1].Replace('_', ' '), StringComparison.OrdinalIgnoreCase)); mFindStop = new(); mFinding = k.name; int u = mUni; long but = mStar; V3 at = Universe.Where(u, but); mFind = Task.Run(() => Universe.Nearest(u, at, but, k.of)); mPick = null; mPickStar = mStar; } else if (n == "middle") { mPick = null; mPickStar = Universe.Middle; GoStar(Universe.Middle); mWantDist = mStarIs.Radius * 695700 * 12; } else if (n == "near") { GoBody(null, false); mWantDist = 45 * LightYear; } else if (n == "system") { mPick = null; mPickStar = mStar; GoSystem(); } else if (long.TryParse(n, out long s)) { GoStar(s); mPick = null; mPickStar = mStar; GoSystem(); }
        else if (mSystem.SelectMany(b => b.Moons.Prepend(b)).FirstOrDefault(b => b.Def.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) is { } b) { mPick = b; mPickStar = long.MinValue; GoBody(b, true); if (kv.Length > 1) mWantDist = b.RadiusKm * double.Parse(kv[1], IC); }
        mDist = mWantDist; mOff = new V3(); fcScroll = 0; if (mWantYaw is { } y) mYaw = y; mWantYaw = null;
    }
}
