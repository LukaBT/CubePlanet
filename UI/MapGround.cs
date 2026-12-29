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
    static (float x, float y, float r, float g, float b, V3 d, bool hid)[] tileV = new (float, float, float, float, float, V3, bool)[13 * 13]; static V3[] tileD = new V3[13 * 13];

    /// <summary>One tile as n x n pieces: its own picture, over the finest coarser one while that is still coming. at: where a place of it is on the screen, how bright, and whether it is hidden. False: nothing of it is painted yet.</summary>
    static bool GroundTile(int level, int tx, int ty, int n, double first, Func<double, double, (double x, double y, double lit, V3 d, bool hid)> at, bool weather)
    {
        int own = GroundTiles.Get(level, tx, ty, out float shown); if (own < 0) { GroundTiles.Want(level, tx, ty, first); if (level > 2) GroundTiles.Want(level - 3 < 0 ? 0 : level - 3, tx >> Math.Min(3, level), ty >> Math.Min(3, level), first - 1); }
        int under = -1, up = 0; if (own < 0 || shown < 1) for (up = 1; up <= level && under < 0; up++) under = GroundTiles.Get(level - up, tx >> up, ty >> up, out _); up--; if (own < 0 && under < 0) return false;
        for (int j = 0; j <= n; j++) for (int i = 0; i <= n; i++) { var (x, y, lit, d, hid) = at((double)i / n, (double)j / n); tileV[j * (n + 1) + i] = ((float)x, (float)y, (float)lit, (float)lit, (float)lit, d, hid); }
        void Lay(int layer, double u0, double v0, double size, float a)
        {
            const double O = 1.0 / GroundPaint.Px, K = (double)GroundPaint.Own / GroundPaint.Px;
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++)
                {
                    int q = j * (n + 1) + i; if (tileV[q].hid && tileV[q + 1].hid && tileV[q + n + 1].hid && tileV[q + n + 2].hid) continue; double ua = O + K * (u0 + size * i / n), ub = O + K * (u0 + size * (i + 1) / n), va = O + K * (v0 + size * j / n), vb = O + K * (v0 + size * (j + 1) / n);
                    void P(int k, double u, double v) { ref var c = ref tileV[k]; V(c.x, c.y, u, v, c.r, c.g, c.b, a, 4, layer); } P(q, ua, va); P(q + 1, ub, va); P(q + n + 2, ub, vb); P(q, ua, va); P(q + n + 2, ub, vb); P(q + n + 1, ua, vb);
                }
        }
        if (under >= 0) { double size = 1.0 / (1 << up); Lay(under, (tx & (1 << up) - 1) * size, (ty & (1 << up) - 1) * size, size, 1); } if (own >= 0) Lay(own, 0, 0, 1, under >= 0 ? shown : 1);
        if (!weather || !WeatherLook.OnMap || !Weather.Any) return true;
        // the weather over it: what it makes of black and of white says how much of the ground it leaves, and what it puts there
        int m = (n + 1) * (n + 1); if (tileD.Length != m) tileD = new V3[m]; for (int k = 0; k < m; k++) tileD[k] = tileV[k].d; var none = new uint[m]; var full = new uint[m]; Array.Fill(full, 0xFFFFFFu); none = WeatherLook.Tint(tileD, none); full = WeatherLook.Tint(tileD, full);
        void W1(int k) { uint a = none[k], b = full[k]; float left = ((b & 255) - (float)(a & 255)) / 255, h = 1 - left; ref var c = ref tileV[k]; if (h < .004f) V(c.x, c.y, 0, 0, 0, 0, 0, 0, 0, 0); else V(c.x, c.y, 0, 0, (a & 255) / 255f / h * c.r, (a >> 8 & 255) / 255f / h * c.g, (a >> 16 & 255) / 255f / h * c.b, h, 0, 0); }
        for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) { int q = j * (n + 1) + i; if (tileV[q].hid && tileV[q + 1].hid && tileV[q + n + 1].hid && tileV[q + n + 2].hid) continue; W1(q); W1(q + 1); W1(q + n + 2); W1(q); W1(q + n + 2); W1(q + n + 1); }
        return true;
    }
    /// <summary>What the sun leaves in the dark is still to be made out: a map is there to be read.</summary>
    static double MapLight(double sun) => .42 + .6 * M.Sm(-.12, .4, sun);

    // ---------- on its globe
    /// <summary>The ground of a body on its globe: each tile taken apart till its pixels are no bigger than the screen's.</summary>
    static bool GlobeGround(MapBody b, double hours)
    {
        var (ax, ay, az) = Orrery.AxesOf(b.Def, b.Sky, hours); V3 eye = mMid + mToCam * mDist - b.At, toC = M.Nrm(eye), light = M.Nrm(b.At * -1), cam = new(M.Dot(toC, ax), M.Dot(toC, ay), M.Dot(toC, az)); double off = eye.Len / b.RadiusKm; if (off <= 1.0001) return false;
        double edge = 1 / off, seen = Math.Acos(edge), sinE = Math.Sqrt(1 - edge * edge); int finest = GroundPaint.Finest(b.Def), missing = 0, laid = 0; bool here = b == mHere;
        V3 Out(V3 g) => ax * g.X + ay * g.Y + az * g.Z;
        void Node(int level, int tx, int ty)
        {
            double step = Math.PI / (1L << level), la1 = Math.PI / 2 - ty * step, lo0 = -Math.PI + tx * step, la = la1 - step / 2, wide = Math.Cos(Math.Max(0, Math.Abs(la) - step / 2)); V3 mid = OrbitPlan.Dir(la, lo0 + step / 2); double reach = Math.Min(Math.PI, step * .5 * Math.Sqrt(1 + wide * wide) * 1.02), ang = Math.Acos(Math.Clamp(M.Dot(mid, cam), -1, 1)); if (ang - reach > seen) return;
            double near = Math.Max(0, ang - reach), dist = Math.Sqrt(Math.Max(1e-12, off * off + 1 - 2 * off * Math.Cos(near))), ppr = mScale / dist;
            if (level > 2 && ang < seen) { if (MapAt(b.At + Out(mid) * b.RadiusKm, out double sx, out double sy, out _)) { double r = reach * ppr * 1.1; if (sx + r < 0 || sx - r > gW || sy + r < gY || sy - r > H) return; } }
            if (level < finest && (level < 2 || step / GroundPaint.Own * ppr > TileFine && wide > .08)) { for (int j = 0; j < 2; j++) for (int i = 0; i < 2; i++) Node(level + 1, tx * 2 + i, ty * 2 + j); return; }
            int n = level <= 2 ? 12 : level == 3 ? 8 : 6; bool ok = GroundTile(level, tx, ty, n, ang / Math.Max(seen, 1e-6), (u, v) =>
            {
                V3 g = OrbitPlan.Dir(la1 - v * step, lo0 + u * step), q = Out(g); double c = M.Dot(q, toC); bool hid = c < edge; if (hid) { V3 side = q - toC * c; q = side.Len > 1e-9 ? toC * edge + side * (sinE / side.Len) : q; } // (past the edge: drawn up to it)
                MapAt(b.At + q * b.RadiusKm, out double x, out double y, out _); return (x, y, MapLight(M.Dot(q, light)), g, hid);
            }, here); if (ok) laid++; else missing++;
        }
        int at0 = vs.Count; Node(0, 0, 0); Node(0, 1, 0); if (missing == 0) return true; if (laid == 0) { vs.RemoveRange(at0, vs.Count - at0); return false; }
        // (some are not painted at all yet: its picture from far off under them)
        var over = vs.GetRange(at0, vs.Count - at0); vs.RemoveRange(at0, vs.Count - at0); MapBall(b, hours); vs.AddRange(over); return true;
    }
    /// <summary>The place of the ground (its own axes) under a point of the map's screen; null: past its edge.</summary>
    static V3? GroundAt(double sx, double sy) => mFlatOn ? FlatPlace(sx, sy) : GroundAt(mHere, sx, sy);
    static V3? GroundAt(MapBody b, double sx, double sy)
    {
        if (b == null) return null; V3 e = mMid + mToCam * mDist - b.At, d = M.Nrm(mRight * ((sx - mCx) / mScale) + mUp * ((H / 2.0 - sy) / mScale) - mToCam); double p = M.Dot(e, d), q = p * p - e.Len2 + b.RadiusKm * b.RadiusKm; if (q < 0) return null; double t = -p - Math.Sqrt(q); if (t < 0) return null;
        V3 s = M.Nrm(e + d * t); var (ax, ay, az) = Orrery.AxesOf(b.Def, b.Sky, Orrery.Hours); return new V3(M.Dot(s, ax), M.Dot(s, ay), M.Dot(s, az));
    }

    static string FlatAcross() { double m = gW / (fPpr * FlatWide) * Math.Cos(fLat) * fBody.Def.GameRadius; return m < 10000 ? $"{N0(m)} M" : $"{N0(m / 1000)} KM"; }
    static void MapGlobe(MapBody b, double hours)
    {
        if (b.Def.Bar > .05) for (int i = 3; i >= 1; i--) MapDisc(b.X, b.Y, b.Px * (1 + i * .012) + i * S * .5, .45f, .65f, 1f, .10f); GroundTiles.Begin(b.Def); if (!GlobeGround(b, hours)) MapBall(b, hours); GroundTiles.End();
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
        double kx = FlatWide, left = Math.Max(-Math.PI, (0 - mCx) / (fPpr * kx)), right = Math.Min(Math.PI, (gW - mCx) / (fPpr * kx)), top = Math.Min(Math.PI / 2, fLat + (FlatMidY - gY) / fPpr), low = Math.Max(-Math.PI / 2, fLat - (H - FlatMidY) / fPpr); int level = Math.Clamp((int)Math.Ceiling(Math.Log2(fPpr * Math.PI / GroundPaint.Own / TileFine)), 0, GroundPaint.Finest(b.Def)); long cols = 2L << level; double step = Math.PI / (1L << level);
        var (ax, ay, az) = Orrery.AxesOf(b.Def, b.Sky, hours); V3 sun = M.Nrm(b.At * -1); sun = new(M.Dot(sun, ax), M.Dot(sun, ay), M.Dot(sun, az)); Rect(Math.Max(0, mCx + left * fPpr * kx), FlatMidY - (top - fLat) * fPpr, (right - left) * fPpr * kx, (top - low) * fPpr, (float)b.Plain.X * .35f, (float)b.Plain.Y * .35f, (float)b.Plain.Z * .35f, 1);
        long x0 = (long)Math.Floor((fLon + left + Math.PI) / step), x1 = (long)Math.Floor((fLon + right + Math.PI) / step - 1e-9); int y0 = (int)Math.Floor((Math.PI / 2 - top) / step), y1 = Math.Min((1 << level) - 1, (int)Math.Floor((Math.PI / 2 - low) / step - 1e-9)); int n = level <= 2 ? 12 : level <= 4 ? 6 : 3; // (pieces: for the light and the weather on them)
        for (int ty = Math.Max(0, y0); ty <= y1; ty++) for (long tx = x0; tx <= x1; tx++)
            {
                double la = Math.PI / 2 - ty * step, lo = -Math.PI + tx * step - fLon, from = Math.Max(-Math.PI, lo), till = Math.Min(Math.PI, lo + step); double far = Math.Sqrt(Math.Pow((lo + step / 2) * kx, 2) + Math.Pow(la - step / 2 - fLat, 2)) * fPpr / Math.Max(1, gW); int col = (int)(((tx % cols) + cols) % cols);
                if (from > lo || till < lo + step) { FlatCut(level, col, ty, la, lo, from, till, step, kx, sun, b == mHere, far); continue; }
                GroundTile(level, col, ty, n, far, (u, v) => { V3 g = OrbitPlan.Dir(la - v * step, lo + fLon + u * step); return (mCx + (lo + u * step) * fPpr * kx, FlatMidY - (la - v * step - fLat) * fPpr, MapLight(M.Dot(g, sun)), g, false); }, b == mHere);
            }
        FlatGrid(kx, left, right, top, low);
    }
    /// <summary>A tile over the edge of the flat map (half a turn from its middle): what is past it folded onto the edge.</summary>
    static void FlatCut(int level, int col, int ty, double la, double lo, double from, double till, double step, double kx, V3 sun, bool here, double far) =>
        GroundTile(level, col, ty, 12, far, (u, v) => { double o = lo + u * step, c = Math.Clamp(o, from, till); V3 g = OrbitPlan.Dir(la - v * step, o + fLon); return (mCx + c * fPpr * kx, FlatMidY - (la - v * step - fLat) * fPpr, MapLight(M.Dot(g, sun)), g, o < from - 1e-9 || o > till + 1e-9); }, here);
    /// <summary>Lines of latitude and longitude, as many as there is room for, with their degrees.</summary>
    static void FlatGrid(double kx, double left, double right, double top, double low)
    {
        double deg = 180 / Math.PI, want = 150 * S / fPpr * deg; double every = new[] { .001, .002, .005, .01, .02, .05, .1, .2, .5, 1, 2, 5, 10, 15, 30, 45 }.FirstOrDefault(q => q >= want); if (every == 0) every = 45; string f = every < .01 ? "0.000" : every < .1 ? "0.00" : every < 1 ? "0.0" : "0";
        for (double a = Math.Ceiling(low * deg / every) * every; a <= top * deg + 1e-9; a += every) { double y = FlatMidY - (a / deg - fLat) * fPpr; if (y < gY + 2 || y > H - 30 * fs) continue; bool mid = Math.Abs(a) < every * .01; Rect(Math.Max(0, mCx + left * fPpr * kx), y, (right - left) * fPpr * kx, S, 1, 1, 1, mid ? .3f : .13f); string t = mid ? "0" : $"{Math.Abs(a).ToString(f, IC)} {(a < 0 ? "S" : "N")}"; Degree(t, Math.Max(0, mCx + left * fPpr * kx) + 3 * fs, y + 2 * S); }
        for (double o = Math.Ceiling((fLon + left) * deg / every) * every; o <= (fLon + right) * deg + 1e-9; o += every) { double x = mCx + (o / deg - fLon) * fPpr * kx, w = Math.IEEERemainder(o, 360); if (x < 40 * fs || x > gW - 4) continue; Rect(x, Math.Max(gY, FlatMidY - (top - fLat) * fPpr), S, (top - low) * fPpr, 1, 1, 1, Math.Abs(w) < every * .01 ? .3f : .13f); Degree(Math.Abs(w) < every * .01 ? "0" : $"{Math.Abs(w).ToString(f, IC)} {(w < 0 ? "W" : "E")}", x + 3 * S, gY + 3 * fs); }
        static void Degree(string t, double x, double y) { Rect(x - S, y - S, TextW(t, fs * .8) + S, 7 * fs * .8 + 2 * S, 0, 0, 0, .45f); Text(t, x, y, fs * .8, 1, 1, 1, .85f); }
    }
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
