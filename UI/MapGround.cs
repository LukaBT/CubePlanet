namespace CubePlanet;

/// <summary>
/// The ground on the map (VESSELS.md section 100): the body looked at, drawn from tiles of latitude and longitude (<see cref="GroundTiles"/>) as fine as the screen shows them, either on its globe or laid out flat. The graphics card
/// puts the pictures on; here only which ones are seen and where their corners lie is worked out.
/// </summary>
public static partial class UI
{
    /// <summary>The part of the screen the map has.</summary>
    static double gX, gY, gW, gH2;
    /// <summary>How many of the screen's pixels one of a tile's may be before the next finer ones are taken.</summary>
    const double TileFine = 1.25;
    /// <summary>The body whose ground is drawn from tiles this frame (null: none is close enough).</summary>
    static MapBody mGround;
    static (float x, float y, float lit, bool hid)[] tileV = new (float, float, float, bool)[13 * 13];
    /// <summary>Where a tile lies in longitude (0 to 1 round the whole body), how wide it is, how many go round there.</summary>
    static (double from, double wide, int round) TileOf(int level, int tx, int ty) { int n = (2 << level) >> GroundPaint.Wide(level, ty); return ((double)tx / n, 1.0 / n, n); }

    /// <summary>One tile as nx x ny pieces: its own picture, over the finest coarser one while that is still coming. at: where a place of it is on the screen, how bright, and whether it is hidden. False: nothing of it is painted yet.</summary>
    static bool GroundTile(int level, int tx, int ty, int nx, int ny, double first, Func<double, double, (double x, double y, double lit, bool hid)> at, bool weather)
    {
        var (from, wide, _) = TileOf(level, tx, ty); int own = GroundTiles.Get(level, tx, ty, out float shown); if (own < 0) GroundTiles.Want(level, tx, ty, first);
        // the coarser ones of the same place: the finest there is lies under it, and all of them stay for when one goes on from here
        int under = -1; double u0 = 0, v0 = 0, su = 1, sv = 1; for (int up = 1; up <= level; up++)
        {
            int l = level - up, y = ty >> up; var (_, w, round) = TileOf(l, 0, y); int x = Math.Min(round - 1, (int)(from * round + 1e-9)), got = GroundTiles.Get(l, x, y, out _); if (got < 0) { if (own < 0 && (up is 2 or 4 || l == 0)) GroundTiles.Want(l, x, y, l == 0 ? -9 : first - up); continue; }
            if (under < 0) { under = got; (u0, su, v0, sv) = (from * round - x, wide * round, (double)(ty & (1 << up) - 1) / (1 << up), 1.0 / (1 << up)); }
        }
        if (own < 0 && under < 0) return false; int row = nx + 1; for (int j = 0; j <= ny; j++) for (int i = 0; i <= nx; i++) { var (x, y, lit, hid) = at((double)i / nx, (double)j / ny); tileV[j * row + i] = ((float)x, (float)y, (float)lit, hid); }
        void Lay(int layer, double u0, double v0, double su, double sv, float a, float mode)
        {
            const double O = 1.0 / GroundPaint.Px, K = (double)GroundPaint.Own / GroundPaint.Px;
            for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++)
                {
                    int q = j * row + i; if (tileV[q].hid && tileV[q + 1].hid && tileV[q + row].hid && tileV[q + row + 1].hid) continue; double ua = O + K * (u0 + su * i / nx), ub = O + K * (u0 + su * (i + 1) / nx), va = O + K * (v0 + sv * j / ny), vb = O + K * (v0 + sv * (j + 1) / ny);
                    void P(int k, double u, double v) { ref var c = ref tileV[k]; V(c.x, c.y, u, v, c.lit, c.lit, c.lit, a, mode, layer); } P(q, ua, va); P(q + 1, ub, va); P(q + row + 1, ub, vb); P(q, ua, va); P(q + row + 1, ub, vb); P(q + row, ua, vb);
                }
        }
        if (under >= 0 && (own < 0 || shown < 1)) Lay(under, u0, v0, su, sv, 1, 4); if (own >= 0) Lay(own, 0, 0, 1, 1, under >= 0 ? shown : 1, 4);
        if (weather && wxShown) { int half = from >= .5 ? 1 : 0; Lay(Gpu.WeatherTile + half, from * 2 - half, (double)ty / (1 << level), wide * 2, 1.0 / (1 << level), 1, 5); } return true;
    }
    /// <summary>The weather over the body one is at, as a picture the graphics card lays over the ground: made anew on another thread when it has changed (worked out for each corner of each tile it took 40 ms a frame).</summary>
    static bool wxShown; static object wxPic; static PlanetDef wxFor; static Task wxTask; static (object of, PlanetDef d, byte[][] px) wxMade;
    static void MapWeather()
    {
        object now = WeatherLook.MapOf; if (wxTask is { IsCompleted: true } t) { if (t.Status != TaskStatus.RanToCompletion) wxTask = null; else if (Gpu.TileRoom >= 2) { wxTask = null; (wxPic, wxFor) = (wxMade.of, wxMade.d); for (int i = 0; i < 2; i++) Gpu.PutTile(Gpu.WeatherTile + i, wxMade.px[i], 0, _ => { }); } }
        if (now != null && wxTask == null && !(ReferenceEquals(now, wxPic) && ReferenceEquals(wxFor, World.Planet))) { var d = World.Planet; bool sea = d.Sea > 0; wxTask = GroundTiles.Aside(() => wxMade = (now, d, WeatherLook.MapPictures(now, sea))); } wxShown = now != null && ReferenceEquals(wxFor, World.Planet);
    }
    /// <summary>What the sun leaves in the dark is still to be made out: a map is there to be read.</summary>
    static double MapLight(double sun) => .42 + .6 * M.Sm(-.12, .4, sun);

    // ---------- on its globe
    /// <summary>The ground of a body on its globe: each tile taken apart till its pixels are no bigger than the screen's.</summary>
    static bool GlobeGround(MapBody b, double hours)
    {
        var (ax, ay, az) = Orrery.AxesOf(b.Def, b.Sky, hours); V3 eye = mMid + mToCam * mDist - b.At, toC = M.Nrm(eye), light = M.Nrm(b.At * -1); double off = eye.Len / b.RadiusKm; if (off <= 1.0001) return false;
        return BallGround(b.Def, ax, ay, az, toC, off, mScale, b.Px, q => { MapAt(b.At + q * b.RadiusKm, out double x, out double y, out _); return (x, y); }, q => MapLight(M.Dot(q, light)), (x, y, r) => !(x + r < 0 || x - r > gW || y + r < gY || y - r > H), b == mHere);
    }
    /// <summary>A body's ground on its ball, for the map and the menus. Its axes and the way to the eye (toC) are in the axes of whoever draws it, the eye off radii from its middle; pix: the screen's pixels for a radius seen from a radius away, px: its size on the screen. put: where a
    /// place of the ball is on the screen; bright: how much light it has; seenAt: is a spot of the screen (and so much round it) looked at. False: nothing of it is painted yet.</summary>
    static bool BallGround(PlanetDef def, V3 ax, V3 ay, V3 az, V3 toC, double off, double pix, double px, Func<V3, (double x, double y)> put, Func<V3, double> bright, Func<double, double, double, bool> seenAt, bool weather)
    {
        V3 cam = new(M.Dot(toC, ax), M.Dot(toC, ay), M.Dot(toC, az)); double edge = 1 / off, seen = Math.Acos(edge), sinE = Math.Sqrt(1 - edge * edge); int finest = GroundPaint.Finest(def), least = px > 100 * S ? 2 : 1, missing = 0;
        V3 Out(V3 g) => ax * g.X + ay * g.Y + az * g.Z;
        void Node(int level, int tx, int ty)
        {
            double step = Math.PI / (1L << level); int wd = GroundPaint.Wide(level, ty); double stepX = step * (1 << wd), la1 = Math.PI / 2 - ty * step, lo0 = -Math.PI + tx * stepX, la = la1 - step / 2, wide = Math.Cos(Math.Max(0, Math.Abs(la) - step / 2)) * (1 << wd); V3 mid = OrbitPlan.Dir(la, lo0 + stepX / 2); double reach = Math.Min(Math.PI, step * .5 * Math.Sqrt(1 + wide * wide) * 1.02), ang = Math.Acos(Math.Clamp(M.Dot(mid, cam), -1, 1)); if (ang - reach > seen) return;
            double near = Math.Max(0, ang - reach), dist = Math.Sqrt(Math.Max(1e-12, off * off + 1 - 2 * off * Math.Cos(near))), ppr = pix / dist;
            if (level > 2 && ang < seen) { var (sx, sy) = put(Out(mid)); if (!seenAt(sx, sy, reach * ppr * 1.1)) return; }
            if (level < finest && (level < least || step / GroundPaint.Own * ppr > TileFine)) { for (int j = 0; j < 2; j++) { int go = 1 << wd + 1 - GroundPaint.Wide(level + 1, ty * 2 + j); for (int i = 0; i < go; i++) Node(level + 1, tx * go + i, ty * 2 + j); } return; } // (near a pole one under another)
            int n = level <= 2 ? 12 : level == 3 ? 8 : 6; if (!GroundTile(level, tx, ty, wd > 0 ? 12 : n, n, ang / Math.Max(seen, 1e-6), (u, v) =>
            {
                V3 g = OrbitPlan.Dir(la1 - v * step, lo0 + u * stepX), q = Out(g); double c = M.Dot(q, toC); bool hid = c < edge; if (hid) { V3 side = q - toC * c; q = side.Len > 1e-9 ? toC * edge + side * (sinE / side.Len) : q; } // (past the edge: drawn up to it)
                var (x, y) = put(q); return (x, y, bright(q), hid);
            }, weather)) missing++;
        }
        int at0 = vs.Count; Node(0, 0, 0); Node(0, 1, 0); if (missing == 0) return true; vs.RemoveRange(at0, vs.Count - at0); return false; // (its first two are not there yet: for a moment, the first time it is ever seen)
    }
    /// <summary>The place of the ground (its own axes) under a point of the map's screen; null: past its edge.</summary>
    static V3? GroundAt(double sx, double sy) => mFlatOn ? FlatPlace(sx, sy) : GroundAt(mHere, sx, sy);
    static V3? GroundAt(MapBody b, double sx, double sy)
    {
        if (b == null) return null; V3 e = mMid + mToCam * mDist - b.At, d = M.Nrm(mRight * ((sx - mCx) / mScale) + mUp * ((H / 2.0 - sy) / mScale) - mToCam); double p = M.Dot(e, d), q = p * p - e.Len2 + b.RadiusKm * b.RadiusKm; if (q < 0) return null; double t = -p - Math.Sqrt(q); if (t < 0) return null;
        V3 s = M.Nrm(e + d * t); var (ax, ay, az) = Orrery.AxesOf(b.Def, b.Sky, Orrery.Hours); return new V3(M.Dot(s, ax), M.Dot(s, ay), M.Dot(s, az));
    }

    static string FlatAcross() { double m = gW / (fPpr * FlatWide) * Math.Cos(fLat) * fBody.Def.GameRadius; return m < 10000 ? $"{N0(m)} M" : $"{N0(m / 1000)} KM"; }
    const double TilesFrom = 24;
    /// <summary>A body as its ball, whatever its size.</summary>
    static void MapGlobe(MapBody b, double hours)
    {
        if (b.Def.Bar > .05) for (int i = 3; i >= 1; i--) MapDisc(b.X, b.Y, b.Px * (1 + i * .012) + i * S * .5, .45f, .65f, 1f, .10f); if (!GroundTiles.On) { MapBall(b, hours); return; }
        GroundTiles.Of(b.Def, b == mGround); if (b.Px < TilesFrom * S || !GlobeGround(b, hours)) MapBall(b, hours); // (a small one: the same picture, made small)
    }

    // ---------- laid out flat
    /// <summary>The map laid out flat: asked for, and drawn this frame (there is a body to lay out). What is in its middle (rad), and the screen's pixels for a radian of latitude, now and where the wheel wants them.</summary>
    static bool mFlat, mFlatOn; static double fLat, fLon, fPpr, fWant; static MapBody fBody; static double fMx, fMy; static bool fDown, fMoved;
    static MapBody FlatOf() { var b = mPick ?? mBody ?? (mStar == mHome ? HereBody() : null); return b == null || b.Def.Kind == PlanetKind.Star ? null : b; }
    static double FlatFit => Math.Min(gW / (2 * Math.PI), (gH2 - 34 * fs) / Math.PI) * .98;
    static double FlatMost(MapBody b) => b.Def.Kind == PlanetKind.Gas ? FlatFit * 24 : b.Def.GameRadius * 5;
    /// <summary>A degree of longitude against one of latitude: as long, seen whole (the whole of it is twice as wide as high), and as long as it is on the ground, close by.</summary>
    static double FlatWide { get { double t = M.Sm(1.4, 7, fPpr / Math.Max(1e-9, FlatFit)); return 1 + (Math.Max(.03, Math.Cos(fLat)) - 1) * t; } }
    /// <summary>Tests: is it laid out flat, what is in its middle, how close; a place of the ground on the screen and back.</summary>
    internal static (bool on, double lat, double lon, double ppr) FlatNow => (mFlat, fLat, fLon, fPpr); internal static (double x, double y) FlatScreen(V3 g) => FlatAt(M.Nrm(g)); internal static V3 FlatGround(double x, double y) => FlatPlace(x, y);
    static double FlatMidY => gY + (gH2 - 14 * fs) / 2;
    /// <summary>Over to the flat map and back: what was in the middle stays there, about as close.</summary>
    static void FlatToggle()
    {
        if (!mFlat)
        {
            if (FlatOf() is not { } b) { Note("Pick a planet or a moon first", 3); return; } mFlat = true; fBody = b; V3 mid = GroundAt(b, mCx, H / 2.0) ?? (b == mHere ? M.Nrm(FlatMe()) : new V3(0, 0, 1)); bool on = mBody == b && mGround == b; fLat = on ? OrbitPlan.Lat(mid) : 0; fLon = OrbitPlan.Lon(mid); fPpr = fWant = on ? Math.Clamp(mScale / Math.Max(1e-6, mDist / b.RadiusKm - 1), FlatFit, FlatMost(b)) : FlatFit; return;
        }
        mFlat = false; if (fBody is not { } c) return; if (mBody != c) GoBody(c, true); mOff = new V3(); mWantDist = mDist = c.RadiusKm * Math.Clamp(1 + mScale / Math.Max(1, fPpr), 1.004, 5); FlatTurn(c, OrbitPlan.Dir(fLat, fLon));
    }
    /// <summary>The globe turned to have a place of the ground in its middle.</summary>
    static void FlatTurn(MapBody b, V3 g) { var (ax, ay, az) = Orrery.AxesOf(b.Def, b.Sky, startScreen ? 0 : Orrery.Hours); V3 q = ax * g.X + ay * g.Y + az * g.Z; mYaw = Math.Atan2(q.X, q.Z); mPitch = Math.Asin(Math.Clamp(q.Y, -.99, .99)); mWantYaw = mWantPitch = null; mStick = null; }
    /// <summary>The flat map moved to a place, so close at least (m across the screen; 0: as it is).</summary>
    static void FlatGo(V3 g, double across = 0) { fLat = OrbitPlan.Lat(g); fLon = OrbitPlan.Lon(g); fMx = mCx; fMy = FlatMidY; if (across > 0 && fBody != null) fWant = Math.Clamp(Math.Max(fWant, gW / (across / fBody.Def.GameRadius)), FlatFit, FlatMost(fBody)); }
    /// <summary>Where one is, over the ground of the body one is at.</summary>
    static V3 FlatMe() => Pilot.Seated ? Pilot.V.ToWorld(Pilot.V.CoM) : P.on ? P.p : new V3(C.x, C.y, C.z);
    static V3 FlatPlace(double sx, double sy) => OrbitPlan.Dir(Math.Clamp(fLat - (sy - FlatMidY) / fPpr, -Math.PI / 2, Math.PI / 2), Math.IEEERemainder(fLon + (sx - mCx) / (fPpr * FlatWide), 2 * Math.PI));
    static (double x, double y) FlatAt(V3 g) => (mCx + Math.IEEERemainder(OrbitPlan.Lon(g) - fLon, 2 * Math.PI) * fPpr * FlatWide, FlatMidY - (OrbitPlan.Lat(g) - fLat) * fPpr);
    /// <summary>The wheel at the pointer, a drag; true: a click that was no drag.</summary>
    static bool FlatInput(MapBody b, double dt, bool over)
    {
        if (fBody != b) { fBody = b; fLat = 0; fPpr = fWant = FlatFit; } if (fPpr <= 0) fPpr = fWant = FlatFit; if (over && scroll != 0) { fWant *= Math.Pow(1.28, scroll); fMx = mx; fMy = my; } scroll = over ? 0 : scroll; fWant = Math.Clamp(fWant, FlatFit, FlatMost(b));
        if (Math.Abs(fWant / fPpr - 1) > 1e-4) { V3 g = FlatPlace(fMx, fMy); double la = OrbitPlan.Lat(g), lo = OrbitPlan.Lon(g); fPpr *= Math.Pow(fWant / fPpr, 1 - Math.Exp(-dt * 11)); fLat = la + (fMy - FlatMidY) / fPpr; for (int i = 0; i < 3; i++) fLon = lo - (fMx - mCx) / (fPpr * FlatWide); } else fPpr = fWant; // (what is under the pointer stays there)
        if (clicked && over) { clicked = false; fDown = true; fMoved = false; fMx = mx; fMy = my; mTyping = false; } bool click = false;
        if (fDown) { double dx = mx - fMx, dy = my - fMy; if (fMoved || Math.Abs(dx) + Math.Abs(dy) > 4 * S) { fMoved = true; fWant = fPpr; fLat += dy / fPpr; fLon -= dx / (fPpr * FlatWide); fMx = mx; fMy = my; } if (!down) { fDown = false; click = !fMoved; } }
        double room = Math.Max(0, Math.PI / 2 - (gH2 - 14 * fs) / 2 / fPpr); fLat = Math.Clamp(fLat, -room, room); fLon = Math.IEEERemainder(fLon, 2 * Math.PI); return click;
    }
    static void DrawFlat(MapBody b, double hours)
    {
        GroundTiles.Of(b.Def, true); double kx = FlatWide, left = Math.Max(-Math.PI, (0 - mCx) / (fPpr * kx)), right = Math.Min(Math.PI, (gW - mCx) / (fPpr * kx)), top = Math.Min(Math.PI / 2, fLat + (FlatMidY - gY) / fPpr), low = Math.Max(-Math.PI / 2, fLat - (H - FlatMidY) / fPpr); int level = Math.Clamp((int)Math.Ceiling(Math.Log2(fPpr * Math.PI / GroundPaint.Own / TileFine)), 0, GroundPaint.Finest(b.Def)); double step = Math.PI / (1L << level);
        var (ax, ay, az) = Orrery.AxesOf(b.Def, b.Sky, hours); V3 sun = M.Nrm(b.At * -1); sun = new(M.Dot(sun, ax), M.Dot(sun, ay), M.Dot(sun, az)); Rect(Math.Max(0, mCx + left * fPpr * kx), FlatMidY - (top - fLat) * fPpr, (right - left) * fPpr * kx, (top - low) * fPpr, (float)b.Plain.X * .35f, (float)b.Plain.Y * .35f, (float)b.Plain.Z * .35f, 1);
        int y0 = (int)Math.Floor((Math.PI / 2 - top) / step), y1 = Math.Min((1 << level) - 1, (int)Math.Floor((Math.PI / 2 - low) / step - 1e-9)); int n = level <= 2 ? 12 : level <= 4 ? 6 : 3; // (pieces: for the light and the weather on them)
        for (int ty = Math.Max(0, y0); ty <= y1; ty++)
        {
            int cols = TileOf(level, 0, ty).round; double stepX = 2 * Math.PI / cols; long x0 = (long)Math.Floor((fLon + left + Math.PI) / stepX), x1 = (long)Math.Floor((fLon + right + Math.PI) / stepX - 1e-9); int nx = stepX > step ? 12 : n;
            for (long tx = x0; tx <= x1; tx++)
            {
                double la = Math.PI / 2 - ty * step, lo = -Math.PI + tx * stepX - fLon, from = Math.Max(-Math.PI, lo), till = Math.Min(Math.PI, lo + stepX); double far = Math.Sqrt(Math.Pow((lo + stepX / 2) * kx, 2) + Math.Pow(la - step / 2 - fLat, 2)) * fPpr / Math.Max(1, gW); int col = (int)(((tx % cols) + cols) % cols);
                if (from > lo || till < lo + stepX) { FlatCut(level, col, ty, la, lo, from, till, step, stepX, kx, sun, b == mHere, far); continue; }
                GroundTile(level, col, ty, nx, n, far, (u, v) => { V3 g = OrbitPlan.Dir(la - v * step, lo + fLon + u * stepX); return (mCx + (lo + u * stepX) * fPpr * kx, FlatMidY - (la - v * step - fLat) * fPpr, MapLight(M.Dot(g, sun)), false); }, b == mHere);
            }
        }
        FlatGrid(kx, left, right, top, low); FlatScale(b, kx);
    }
    /// <summary>A tile over the edge of the flat map (half a turn from its middle): what is past it folded onto the edge.</summary>
    static void FlatCut(int level, int col, int ty, double la, double lo, double from, double till, double step, double stepX, double kx, V3 sun, bool here, double far) =>
        GroundTile(level, col, ty, 12, 12, far, (u, v) => { double o = lo + u * stepX, c = Math.Clamp(o, from, till); V3 g = OrbitPlan.Dir(la - v * step, o + fLon); return (mCx + c * fPpr * kx, FlatMidY - (la - v * step - fLat) * fPpr, MapLight(M.Dot(g, sun)), o < from - 1e-9 || o > till + 1e-9); }, here);
    /// <summary>Lines of latitude and longitude, as many as there is room for, with their degrees.</summary>
    static void FlatGrid(double kx, double left, double right, double top, double low)
    {
        double deg = 180 / Math.PI, want = 150 * S / fPpr * deg; double every = new[] { .001, .002, .005, .01, .02, .05, .1, .2, .5, 1, 2, 5, 10, 15, 30, 45 }.FirstOrDefault(q => q >= want); if (every == 0) every = 45; string f = every < .01 ? "0.000" : every < .1 ? "0.00" : every < 1 ? "0.0" : "0";
        for (double a = Math.Ceiling(low * deg / every) * every; a <= top * deg + 1e-9; a += every) { double y = FlatMidY - (a / deg - fLat) * fPpr; if (y < gY + 2 || y > H - 30 * fs) continue; bool mid = Math.Abs(a) < every * .01; Rect(Math.Max(0, mCx + left * fPpr * kx), y, (right - left) * fPpr * kx, S, 1, 1, 1, mid ? .3f : .13f); string t = mid ? "0" : $"{Math.Abs(a).ToString(f, IC)} {(a < 0 ? "S" : "N")}"; Degree(t, Math.Max(0, mCx + left * fPpr * kx) + 3 * fs, y + 2 * S); }
        for (double o = Math.Ceiling((fLon + left) * deg / every) * every; o <= (fLon + right) * deg + 1e-9; o += every) { double x = mCx + (o / deg - fLon) * fPpr * kx, w = Math.IEEERemainder(o, 360); if (x < 40 * fs || x > gW - 4) continue; Rect(x, Math.Max(gY, FlatMidY - (top - fLat) * fPpr), S, (top - low) * fPpr, 1, 1, 1, Math.Abs(w) < every * .01 ? .3f : .13f); Degree(Math.Abs(w) < every * .01 ? "0" : $"{Math.Abs(w).ToString(f, IC)} {(w < 0 ? "W" : "E")}", x + 3 * S, gY + 3 * fs); }
        static void Degree(string t, double x, double y) { Rect(x - S, y - S, TextW(t, fs * .8) + S, 7 * fs * .8 + 2 * S, 0, 0, 0, .45f); Text(t, x, y, fs * .8, 1, 1, 1, .85f); }
    }
    /// <summary>How long things are there: a round number of metres of the ground as a bar, in the lower left. (Seen whole the map is stretched the more the nearer to a pole: then it says for which latitude it holds, the one in the middle.)</summary>
    static void FlatScale(MapBody b, double kx)
    {
        var (m, px) = FlatBar(b); double x = 10 * fs, y = H - 14 * fs - 9 * fs, k = kx - Math.Cos(fLat); string t = m < 1000 ? $"{N0(m)} M" : $"{(m / 1000).ToString("0.#", IC)} KM"; if (Math.Abs(k) > .02) t += $" AT {Math.Abs(fLat * 180 / Math.PI):0} {(fLat < 0 ? "S" : "N")}";
        Rect(x - 5 * fs, y - 13 * fs, Math.Max(px, TextW(t, fs)) + 10 * fs, 19 * fs, .03f, .05f, .08f, .85f); Text(t, x, y - 10 * fs, fs, 1, 1, 1, 1); double h = 3 * fs; for (int i = 0; i < 4; i++) { float c = i % 2 == 0 ? 1 : .25f; Rect(x + px * i / 4, y, px / 4, h, c, c, c, 1); }
        Rect(x, y, px, S, 1, 1, 1, 1); Rect(x, y + h - S, px, S, 1, 1, 1, 1); Rect(x + px - S, y, S, h, 1, 1, 1, 1);
    }
    /// <summary>The scale's bar: so many metres (1, 2 or 5 and noughts), so many pixels.</summary>
    static (double m, double px) FlatBar(MapBody b)
    {
        double per = fPpr * FlatWide / (Math.Max(.03, Math.Cos(fLat)) * b.Def.GameRadius), most = 130 * fs / per, ten = Math.Pow(10, Math.Floor(Math.Log10(most))), m = most >= 5 * ten ? 5 * ten : most >= 2 * ten ? 2 * ten : ten; return (m, m * per);
    }
    internal static (double m, double px) FlatScaleNow => FlatBar(fBody);
    /// <summary>The way over the ground a ship will take, once round (it turns under the ship): on the flat map.</summary>
    static void FlatTrack(Vessel v, Col c, double a)
    {
        V3 r = v.ToWorld(v.CoM), u = Turning.Seen(v), w = Turning.W; double mu = PlanetBody.Mu; if (v.Asleep || mu <= 0 || r.Len - R < 500 || Low(v)) return; var s = Kepler.Shape(r, u, mu); double T = s.e < 1 ? s.period : 7200, px = 0, py = 0; bool had = false;
        for (int i = 0; i <= 240; i++) { double t = T * i / 240; V3 p = Kepler.Propagate(r, u, mu, t).r; if (p.Len < R) break; if (w.Len2 > 0) p = M.Rot(p, w / w.Len, -w.Len * t); var (x, y) = FlatAt(p); if (had && Math.Abs(x - px) < Math.PI * fPpr * FlatWide) GLine(px, py, x, y, 1.6 * S, c, a * (1 - .6 * i / 240)); had = true; px = x; py = y; }
    }
    static string FcLatLon(V3 d) { double a = OrbitPlan.Lat(d) * 180 / Math.PI, o = OrbitPlan.Lon(d) * 180 / Math.PI; return $"{Math.Abs(a).ToString("0.00", IC)} {(a < 0 ? "S" : "N")} {Math.Abs(o).ToString("0.00", IC)} {(o < 0 ? "W" : "E")}"; }

    /// <summary>A line cut off at the map's edge; a name on a dark ground.</summary>
    static void GLine(double x0, double y0, double x1, double y1, double w, Col c, double a)
    {
        double t0 = 0, t1 = 1, dx = x1 - x0, dy = y1 - y0;
        bool Cut(double p, double q) { if (Math.Abs(p) < 1e-12) return q >= 0; double t = q / p; if (p < 0) { if (t > t1) return false; t0 = Math.Max(t0, t); } else { if (t < t0) return false; t1 = Math.Min(t1, t); } return true; }
        if (mFlatOn && Math.Abs(dx) > Math.PI * fPpr * FlatWide) return; // (over the flat map's edge to its other side)
        if (!Cut(-dx, x0 - gX) || !Cut(dx, gX + gW - x0) || !Cut(-dy, y0 - gY) || !Cut(dy, gY + gH2 - y0) || t1 <= t0) return;
        Line(x0 + dx * t0, y0 + dy * t0, x0 + dx * t1, y0 + dy * t1, w, c.R, c.G, c.B, (float)a);
    }
    static bool GIn(double x, double y, double m = 0) => x >= gX + m && x <= gX + gW - m && y >= gY + m && y <= gY + gH2 - m;
    static void GText(string t, double x, double y, Col c, double a = 1)
    {
        double tw = TextW(t, fs); if (x + 6 * fs + tw > gX + gW) x -= tw + 12 * fs; if (!GIn(x, y - 4 * fs) || !GIn(x + tw, y + 4 * fs)) return;
        Rect(x + 5 * fs, y - 5 * fs, tw + 2 * fs, 10 * fs, 0, 0, 0, .45f); Text(t, x + 6 * fs, y - 3.5 * fs, fs, c.R, c.G, c.B, (float)a);
    }
}
