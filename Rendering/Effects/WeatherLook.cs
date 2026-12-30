namespace CubePlanet;

/// <summary>
/// The weather as one sees it (<see cref="Weather"/> says what it is): the map the clouds are drawn from, brought up to date in the background; the light, the haze, the waves and the leaves by what it is like
/// round the camera; drops, flakes and sand near it, only where nothing is over them; lightning, by the clock and the place like all the rest.
/// </summary>
public static class WeatherLook
{
    /// <summary>Round the camera now (over the ground there), eased; how thick the air is with it (1/m).</summary>
    public static Weather.Now Here; public static double Rain, Haze, Fog, Dust, Storm, Cover, Flash; public static V3 WindHere;
    static double mapAt = double.NaN, look = 0, since = 9; static Task<(byte[] px, byte[] big, double at, double gone)> making; static double mapGone;
    /// <summary>How far the clouds have gone since the hour the map is of (rad): it is looked up so far back, and moves on between two of them.</summary>
    internal static double SinceMap => on ? Sky.Gone - mapGone : 0; static (PlanetDef p, int level) of; static bool on;
    static double ground;
    /// <summary>The map as it is now.</summary>
    static byte[] Px; public static bool OnMap = true; static byte[] reachOf; static V3 reachAt; static bool reach;
    /// <summary>Does it rain, or is there dust or fog, anywhere one could see it from here? (Else the shader need not look.)</summary>
    static bool InReach()
    {
        if (Px is not { } px) return false; V3 cam = new(C.x, C.y, C.z); if (px == reachOf && (cam - reachAt).Len < 4000) return reach; reachOf = px; reachAt = cam; reach = false; double r = Math.Max(cam.Len, 1), h = Math.Max(0, r - World.R), wide = Math.Min(1.7, 100000 / World.R + Math.Acos(World.R / (World.R + h)) + .05), lat = Math.Asin(Math.Clamp(cam.Y / r, -1, 1)); V3 u = cam / r; const int W = Orrery.MapW, H = Orrery.MapH;
        double c = Math.Cos(wide); for (int y = Math.Max(0, (int)((.5 - (lat + wide) / Math.PI) * H)); y < Math.Min(H, (int)((.5 - (lat - wide) / Math.PI) * H) + 1); y++) { double la = Math.PI / 2 - (y + .5) * Math.PI / H, cl = Math.Cos(la), sl = Math.Sin(la); for (int x = 0; x < W; x++) { int k = (y * W + x) * 4; if (px[k + 1] < 18 && px[k + 2] < 18) continue; double lo = (x + .5) * 2 * Math.PI / W - Math.PI; if (cl * Math.Sin(lo) * u.X + sl * u.Y + cl * Math.Cos(lo) * u.Z > c) return reach = true; } } return false;
    }
    /// <summary>For the map on M: which weather it would be a picture of now (null: none to show).</summary>
    public static object MapOf => OnMap && Weather.Any ? Px : null;
    /// <summary>The weather <paramref name="of"/> as two pictures to lay over the ground, a half of the globe each, like the ground's own tiles of the first level (<see cref="GroundPaint"/>): clouds, rain, snow falling, dust, and how much of the ground each hides.</summary>
    public static byte[][] MapPictures(object of, bool sea)
    {
        const int W = Orrery.MapW, H = Orrery.MapH, N = GroundPaint.Px; var px = (byte[])of; var o = new[] { new byte[N * N * 4], new byte[N * N * 4] };
        Parallel.For(0, N, new ParallelOptions { MaxDegreeOfParallelism = 2 }, j =>
        {
            double y = Math.Clamp((j - .5) / GroundPaint.Own * H - .5, 0, H - 1.001); int b = (int)y; double fy = y - b;
            for (int t = 0; t < 2; t++) for (int i = 0; i < N; i++)
                {
                    double x = (t + (i - .5) / GroundPaint.Own) * W / 2 - .5; int a = (int)Math.Floor(x); double fx = x - a; int A = (a % W + W) % W, B = (A + 1) % W; double P(int c) => (px[(b * W + A) * 4 + c] * (1 - fx) + px[(b * W + B) * 4 + c] * fx) * (1 - fy) + (px[((b + 1) * W + A) * 4 + c] * (1 - fx) + px[((b + 1) * W + B) * 4 + c] * fx) * fy;
                    double cl = M.Sm(.02, .8, P(0) / 127.5 - 1) * .5, rn = M.Sm(.04, .5, P(1) / 255) * .75, du = P(2) / 255 * .7, left = (1 - du) * (1 - cl) * (1 - rn), hides = 1 - left; int q = (j * N + i) * 4;
                    for (int c = 0; c < 3; c++) { double v = (sea ? 200 : c == 0 ? 214 : c == 1 ? 160 : 104) * du; v += (238 - v) * cl; v += ((c == 0 ? 40 : c == 1 ? 92 : 190) - v) * rn; o[t][q + c] = (byte)(hides < .004 ? 238 : Math.Clamp(v / hides, 0, 255)); }
                    o[t][q + 3] = (byte)Math.Clamp(hides * 255 + .5, 0, 255);
                }
        });
        return o;
    }

    /// <summary>The whole map at once (a world has just been opened).</summary>
    public static void Now() { Gpu.SetWeather(Orrery.Twice(Px = Weather.Map(Orrery.Hours))); mapAt = Orrery.Hours; mapGone = Sky.Gone; of = (World.Planet, Weather.Level); on = true; making = null; look = 0; Rain = Haze = Fog = Dust = Storm = Flash = 0; bolts.Clear(); shelter = null; }
    /// <param name="dt">Real seconds.</param><param name="dtW">Those of the ships' clock.</param>
    public static void Step(double dt, double dtW)
    {
        since += dt; if (!ReferenceEquals(of.p, World.Planet) || of.level != Weather.Level) { if (making == null) Now(); return; }
        if (making is { IsCompleted: true } t) { making = null; if (t.Status == TaskStatus.RanToCompletion) { Px = t.Result.px; Gpu.SetWeather(t.Result.big); mapAt = t.Result.at; mapGone = t.Result.gone; } }
        if (making == null && since > .25 && Math.Abs(Orrery.Hours - mapAt) > .006 && !Orrery.AtStar && !World.Rock) { since = 0; double at = Orrery.Hours, gone = Sky.Gone; making = Task.Run(() => { var m = Weather.Map(at); return (m, Orrery.Twice(m), at, gone); }); }
        V3 cam = new(C.x, C.y, C.z); double r = cam.Len; look -= dt; if (look <= 0)
        {
            look = .3; if (!World.Void && !World.Rock && r > 1) { V3 u = cam / r; if (r - World.R < HMAX + 400) { PlanetTerrain.Land(u.X, u.Y, u.Z, 60); ground = Math.Max(0, TerrainGen.gH); } else ground = 0; }
            Here = Weather.Any && r - World.R < Atmosphere.Top ? Weather.At(cam) : default; WindHere = Here.Wind.Len > 0 ? Weather.WindAt(cam, Here, r - World.R - ground) : default;
        }
        double k = 1 - Math.Exp(-dt / 1.5), foot = RC0 - r, under = foot > 0 ? 1 : Math.Clamp(1 + foot / 600, 0, 1), low = r - World.R - ground; void To(ref double a, double b) => a += (b - a) * k;
        bool falls = Here.Falls is Weather.Fall.Rain or Weather.Fall.Snow or Weather.Fall.Methane; To(ref Rain, falls ? Here.Rain * under : 0); To(ref Fog, Here.Fog * Math.Clamp((160 - low) / 80, 0, 1)); To(ref Dust, Here.Dust * Math.Exp(-Math.Max(0, low) / 2500)); To(ref Storm, Here.Storm * under); To(ref Cover, Here.Cover * under);
        Haze = Rain * Rain * (Here.Falls == Weather.Fall.Snow ? 1.6e-3 : 4.5e-4) + Fog * Fog * 1 / 130 + Dust * Dust * 1 / 260; if (Weather.Level == 0) Haze = 0; Strikes(cam, r);
    }

    // ---------- for the shaders (header.glsl, uWx)
    /// <summary>The map's layer (-1: none), whether anything lies on the ground, the haze round the camera, how much of it is dust; how high dust, fog and rain reach (from the middle), a world of dust?; the haze's colour,
    /// lightning; from where up rain is there at all.</summary>
    internal static void Uniforms(float[] u, int at)
    {
        void V(int i, double a, double b, double c, double d) { u[at + i * 4] = (float)a; u[at + i * 4 + 1] = (float)b; u[at + i * 4 + 2] = (float)c; u[at + i * 4 + 3] = (float)d; }
        bool any = on && Gpu.WeatherLayer >= 0 && !World.Void && !World.Rock && Clouds.Now != null, wet = World.Planet.Sea > 0 && World.SeaId == Water, shut = Clouds.Now?.Closed ?? false, dusty = any && !wet && !shut && World.SeaId == Water;
        V(0, any ? Gpu.WeatherLayer : -1, any && wet && Weather.Level > 0 ? 1 : 0, Haze, Dust / Math.Max(1e-3, Dust + Fog + Rain)); double k = Math.Min(1, Atmosphere.Top / 40000); V(1, World.R + 4200 * k, World.R + ground + 170, RC0 + (RC1 - RC0) * .25, dusty ? 1 : 0);
        V(2, 1, .80, .58, Flash); V(3, shut ? World.R + (RC0 - World.R) * .55 : 0, Weather.Level > 0 && InReach() ? 1 : 0, 0, 0);
    }

    // ---------- what falls near the camera
    const int G = 26; static double[] shelter, next; static int row; static V3 sOrg, nOrg, sE, sN, sU, nE, nN, nU, seat, last; static float[] buf = new float[18 * 2600]; static double clock;
    static double H(int i, int k) { uint h = (uint)(i * 374761393 + k * 668265263); h = (h ^ h >> 13) * 1274126177u; return (h ^ h >> 16) / 4294967296.0; }
    static void Axes(V3 p, out V3 e, out V3 n, out V3 u) { u = M.Nrm(p); e = M.Nrm(M.Cross(Math.Abs(u.Y) < .95 ? new V3(0, 1, 0) : new V3(1, 0, 0), u)); n = M.Cross(u, e); }
    /// <summary>How high what is over (or under) each metre round the camera stands, a few rows of it a frame: vessels count as well as blocks.</summary>
    static void Look(V3 cam)
    {
        if (next == null) { next = new double[G * G]; row = 0; nOrg = cam; Axes(cam, out nE, out nN, out nU); }
        var near = new List<Vessel>(); foreach (var v in Vessels.All) if ((v.ToWorld(v.CoM) - cam).Len < v.BoundsRadius * 2 + 30) near.Add(v);
        for (int k = 0; k < 4 && row < G; k++, row++) for (int x = 0; x < G; x++)
            {
                double top = -99; for (int h = 15; h >= -12; h--)
                {
                    V3 p = nOrg + nE * (x - G / 2 + .5) + nN * (row - G / 2 + .5) + nU * h; int id = BlockAccess.GetAt(p.X, p.Y, p.Z); if (id > 0 && (WeatherWork.Stops(id) || LIQ[id])) { top = h + .5; break; }
                    bool hit = false; foreach (var v in near) { v.CellAtLocal(v.ToLocal(p), out int a, out int b, out int c); if (v.Get(a, b, c) != 0) { hit = true; break; } } if (hit) { top = h + .5; break; }
                }
                next[row * G + x] = top;
            }
        if (row >= G) { (shelter, next) = (next, null); sOrg = nOrg; sE = nE; sN = nN; sU = nU; }
    }
    /// <summary>Is something over p (or is p in it)?</summary>
    static double Over(V3 p, out double h) { V3 d = p - sOrg; h = M.Dot(d, sU); int x = (int)Math.Floor(M.Dot(d, sE) + G / 2), z = (int)Math.Floor(M.Dot(d, sN) + G / 2); return x < 0 || z < 0 || x >= G || z >= G ? -99 : shelter[z * G + x]; }

    /// <summary>Drops, flakes, sand, splashes, lightning (over the finished picture, the clouds in it; drop.frag looks what is nearer).</summary>
    internal static void Draw(double dt)
    {
        V3 cam = new(C.x, C.y, C.z), moved = last.Len > 0 ? cam - last : new V3(); last = cam; dt = Math.Clamp(dt, 1e-4, .1); clock += dt; Bolts(cam); if (UI.underwater || World.Void || World.Rock) return;
        double rain = Rain, sand = Dust; bool snow = Here.Falls == Weather.Fall.Snow, tar = Here.Falls == Weather.Fall.Methane; if (rain < .03 && sand < .15) { shelter = next = null; return; }
        Look(cam); if (shelter == null) return; Axes(cam, out V3 e, out V3 n, out V3 u); if ((cam - seat).Len > 400) seat = cam; double day = Math.Clamp(.12 + .88 * M.Sm(-.15, .25, M.Dot(u, Sky.SUN)), 0, 1) * (1 - .45 * Math.Clamp(Cover, 0, 1)) + Flash;
        V3 eye = moved / dt; if (eye.Len > 600) eye = new V3(); double fast = tar ? 1.7 : snow ? 1.3 : 9; if (rain >= .03) Fallen(cam, eye, e, n, u, u * -fast + WindHere * (snow ? .75 : .6), (int)(snow ? 2400 * Math.Sqrt(rain) : 2100 * rain + 200), snow ? .013 : tar ? .02 : .0085, snow ? 0 : tar ? .06 : .05, snow, snow ? new(1, 1, 1) : tar ? new(.75, .6, .4) : new(.78, .84, .95), snow ? Math.Min(1, day * 1.8) : day, snow ? .9 : .42, 0);
        if (sand >= .15) Fallen(cam, eye, e, n, u, WindHere * 1.0 - u * .4, (int)(900 * sand), .009, .03, false, new(.86, .66, .44), day, .4, 5000);
        if (!snow && rain > .05) Splashes(cam, rain, day);
    }
    static void Tri(ref int f, V3 a, V3 b, V3 c) { buf[f++] = (float)a.X; buf[f++] = (float)a.Y; buf[f++] = (float)a.Z; buf[f++] = (float)b.X; buf[f++] = (float)b.Y; buf[f++] = (float)b.Z; buf[f++] = (float)c.X; buf[f++] = (float)c.Y; buf[f++] = (float)c.Z; }
    static void Fallen(V3 cam, V3 eye, V3 e, V3 n, V3 u, V3 way, int count, double wide, double trail, bool round, V3 colour, double day, double al, int salt)
    {
        const double B = 22, T = 18; count = Math.Min(count, 2500); V3 d = cam - seat; double cx = M.Dot(d, e), cy = M.Dot(d, u), cz = M.Dot(d, n), vx = M.Dot(way, e) * clock, vy = M.Dot(way, u) * clock, vz = M.Dot(way, n) * clock; V3 seen = way - eye, line = seen * trail; if (line.Len > 1.6) line = line * (1.6 / line.Len); int f = 0;
        static double W(double a, double b) { a /= b; return (a - Math.Floor(a) - .5) * b; }
        for (int i = 0; i < count; i++)
        {
            double sx = 0, sz = 0; if (round) { double a = clock * (.6 + H(i, salt + 5)) + i; sx = Math.Sin(a) * .35; sz = Math.Cos(a * .8) * .35; }
            V3 q = e * W(H(i, salt) * B + vx + sx - cx, B) + u * W(H(i, salt + 1) * T + vy - cy, T) + n * W(H(i, salt + 2) * B + vz + sz - cz, B); double l = q.Len; if (l < .7) continue; if (Over(cam + q, out double h) > h) continue;
            V3 a1 = round ? n * 0 + M.Nrm(M.Cross(q, u)) * (wide * (.6 + .8 * H(i, salt + 3))) : line * .5, s = round ? M.Nrm(M.Cross(q, a1)) * a1.Len : M.Nrm(M.Cross(line, q)) * (wide * (.7 + l * .07)); Tri(ref f, q - a1 - s, q + a1 - s, q + a1 + s); Tri(ref f, q - a1 - s, q + a1 + s, q - a1 + s);
        }
        if (f > 0) { Gpu.Bind(Renderer.pDrop); Gpu.PushK((float)(colour.X * day), (float)(colour.Y * day), (float)(colour.Z * day), (float)al); Gpu.DrawDynamic(buf.AsSpan(0, f), (uint)(f / 3)); }
    }
    static void Splashes(V3 cam, double rain, double day)
    {
        int f = 0, count = (int)(260 * rain); for (int i = 0; i < count; i++)
        {
            double life = clock * 3.2 + H(i, 90), k = life - Math.Floor(life); int g = (int)(Math.Floor(life) % 100000) * 7 + i * 131; int x = (int)(H(g, 91) * G), z = (int)(H(g, 92) * G); double top = shelter[z * G + x]; if (top < -90) continue;
            V3 p = sOrg + sE * (x - G / 2 + H(g, 93)) + sN * (z - G / 2 + H(g, 94)) + sU * (top - .5); for (int s = 0; s < 6; s++) { V3 t = p + sU * .2 * s; if (BlockAccess.GetAt(t.X, t.Y, t.Z) is var id && !(id > 0 && (WeatherWork.Stops(id) || LIQ[id]))) { p = t; break; } }
            p += sU * (.02 + .16 * 4 * k * (1 - k)); V3 q = p - cam; if (q.Len > 11 || q.Len < .5) continue; V3 r = M.Nrm(M.Cross(q, sU)) * .022, v = sU * .02; Tri(ref f, q - r - v, q + r - v, q + r + v); Tri(ref f, q - r - v, q + r + v, q - r + v);
        }
        if (f > 0) { Gpu.Bind(Renderer.pDrop); Gpu.PushK((float)(.8 * day), (float)(.86 * day), (float)(.95 * day), .4f); Gpu.DrawDynamic(buf.AsSpan(0, f), (uint)(f / 3)); }
    }

    // ---------- lightning: in each patch of some 12 km, every few seconds, struck or not by the hour, the place and how strong the storm is there
    readonly record struct Bolt(V3 Foot, V3 Top, double At, int Seed); static readonly List<Bolt> bolts = new(); static long slot = -1; const double Every = 2.7; /* the share of these in which a patch of 400 m is hit in the heart of a storm: once in four minutes */ const double NearShare = .012;
    /// <summary>What it struck last (the ground there), and when (the ships' clock, s).</summary>
    public static (V3 at, double when) Struck;
    static void Strikes(V3 cam, double r)
    {
        double t = Orrery.Hours / Orrery.HoursPerSecond; long s = (long)Math.Floor(t / Every); Flash = 0; if (!Weather.Any || Storm < .02 && Here.Storm < .02 && r - World.R > 20000) { slot = s; return; }
        if (s != slot && TimeWarp.Level == 0)
        {
            slot = s; bolts.RemoveAll(b => t - b.At > 2 || t < b.At - Every * 2); double lat = Math.Asin(Math.Clamp(cam.Y / r, -1, 1)), lon = Math.Atan2(cam.X, cam.Z); In(.04, .75, 0); In(400 / World.R, NearShare, 9173); // (far off, to be seen; and in patches of 400 m, where it can hit what one knows)
            void In(double size, double often, int salt)
            {
                int j0 = (int)Math.Floor(lat / size); for (int j = j0 - 1; j <= j0 + 1; j++)
                {
                    double c = Math.Max(.05, Math.Cos((j + .5) * size)), wide = size / c; int i0 = (int)Math.Floor(lon / wide); for (int i = i0 - 1; i <= i0 + 1; i++)
                    {
                        int h = (int)(s % 1000003) * 31 + i * 7919 + j * 104729 + salt; double la = (j + H(h, 1)) * size, lo = (i + H(h, 2)) * wide; if (Math.Abs(la) > 1.55 || H(h, 3) > often) continue; V3 u = new(Math.Cos(la) * Math.Sin(lo), Math.Sin(la), Math.Cos(la) * Math.Cos(lo)); if (H(h, 3) > often * Weather.At(u * World.R, Orrery.Hours).Storm) continue; /* (with the hour told, it does not look at the ground there) */
                        PlanetTerrain.Land(u.X, u.Y, u.Z, 0); double g = World.R + Math.Max(0, TerrainGen.gH); bool dry = Here.Falls == Weather.Fall.Acid; V3 foot = dry ? u * (RC0 - 3000) : Flames.Struck(u, g); bolts.Add(new(foot, u * (RC0 + 150), t + H(h, 4) * Every, h)); Sounds.Thunder(foot, u * (RC0 + 150), H(h, 4) * Every); if (!dry) Struck = (foot, t);
                    }
                }
            }
        }
        foreach (var b in bolts) { double age = t - b.At; if (age < 0 || age > .7) continue; double far = (b.Foot - cam).Len, f = Math.Exp(-age * 7) * (.55 + .45 * Math.Sin(age * 70)); Flash = Math.Max(Flash, f * Math.Exp(-far / 9000)); }
    }
    /// <summary>One so far ahead of the camera, now (pictures).</summary>
    internal static void Test(double m) { V3 cam = new(C.x, C.y, C.z), u = M.Nrm(cam), f = M.Nrm(C.f - u * M.Dot(C.f, u)), p = M.Nrm(cam + f * m); for (int i = 0; i < 14; i++) bolts.Add(new(p * (World.R + ground), p * (RC0 + 150), Orrery.Hours / Orrery.HoursPerSecond + i * .25, (int)(m * 7) + i)); Sounds.Thunder(p * (World.R + ground), p * (RC0 + 150), 0); }
    static void Bolts(V3 cam)
    {
        double t = Orrery.Hours / Orrery.HoursPerSecond; int f = 0; foreach (var b in bolts)
        {
            double age = t - b.At; if (age < 0 || age > .32 || f > buf.Length - 1500) continue; double far = (b.Foot - cam).Len, w = .4 + far * .0021; V3 way = b.Top - b.Foot, a = M.Nrm(M.Cross(way, new V3(.3, .8, .5))), c = M.Nrm(M.Cross(way, a)); double len = way.Len;
            void Line(V3 from, V3 dir, int parts, double wide, int k, double jag) { V3 p = from; for (int i = 1; i <= parts; i++) { double z = i / (double)parts, j = jag * len / parts * (i == parts && k == 0 ? 0 : 1); V3 q = from + dir * z + a * ((H(b.Seed + i, k + 11) - .5) * j) + c * ((H(b.Seed + i, k + 12) - .5) * j), m = p - cam, o = q - cam, s = M.Nrm(M.Cross(o - m, m)) * wide; Tri(ref f, m - s, o - s, o + s); Tri(ref f, m - s, o + s, m + s); p = q; } }
            Line(b.Top, way * -1, 16, w, 0, 2.4); Line(b.Top - way * .35, way * -.3 + a * (len * .22), 7, w * .5, 20, 1.2); Line(b.Top - way * .55, way * -.25 - c * (len * .2), 6, w * .45, 40, 1.2);
        }
        if (f > 0) { Gpu.Bind(Renderer.pDrop); Gpu.PushK(.93f, .95f, 1f, .95f); Gpu.DrawDynamic(buf.AsSpan(0, f), (uint)(f / 3)); }
    }
}
