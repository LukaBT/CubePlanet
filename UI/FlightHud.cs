namespace CubePlanet;

/// <summary>
/// The flight display at the bottom of the screen, for whoever sits at a ship's controls or flies free in space (VESSELS.md section 75).
/// <para><b>The ball</b> shows which way the nose points: blue is up from the horizon, brown down, the middle of the ball is the nose, its upper edge the ship's back. Marks on it: <b>prograde</b> (the way
/// one flies; yellow-green), <b>retrograde</b> (back along it), <b>normal</b> and <b>antinormal</b> (across the orbit, to its two poles; violet), <b>out</b> and <b>in</b> (away from the planet and to
/// it, square to the way; cyan), and in blue the way the next burn of an autopilot pushes. One that lies behind stands at the rim as an arrow: turn that way to bring it round.</para>
/// <para>Left of it the ship (throttle and propellant are the arcs round the ball), right of it the orbit; near the ground instead the height over it, how fast one climbs or sinks, and
/// which way and how fast one slides over it, along the ship's two axes, and the thruster keys that push against it.</para>
/// </summary>
public static partial class UI
{
    static readonly Col cPro = new(.72f, .95f, .25f), cNorm = new(.86f, .42f, 1), cRad = new(.3f, .9f, .95f), cBurn = new(.35f, .6f, 1);
    /// <summary>What is flown: where, how fast against the ground, and its axes (the way it points, its right, its back). Null: nobody flies.</summary>
    static (V3 at, V3 vel, V3 f, V3 r, V3 u, Vessel v)? Flown()
    {
        if (Pilot.Seated) { var v = Pilot.V; var (px, py, pz) = Pilot.PodFrame(); V3 x = v.DirToWorld(px), y = v.DirToWorld(py), z = v.DirToWorld(pz); return Pilot.Helm ? (v.ToWorld(v.CoM), v.Asleep ? new V3() : v.Vel, z * -1, x, y, v) : (v.ToWorld(v.CoM), v.Asleep ? new V3() : v.Vel, y, x, z, v); }
        if (P.on && P.space && P.ride == null) return (P.p, P.vel, Camera.C.f, Camera.C.rt, Camera.C.up, null); return null;
    }
    static long hudAt; static double hudGround, hudLow; static Vessel hudFor; static (V3 dir, double dv, double inS, double len)? hudBurn; static (double tw, double full, double dv, double kg, double prop)? hudStage; static List<(string id, double f)> hudTanks = new(); static double hudRcs = double.NaN; static OrbitPlan.Elements hudOrbit; static double hudPeriIn, hudApoIn;
    /// <summary>How high the ground (or water, or what is built there) under a place lies (m from the planet's middle).</summary>
    internal static double GroundUnder(V3 p)
    {
        if (World.Moon is { } m) return m.Far(p); if (World.Void) return 0; V3 g = M.Nrm(p); double len = p.Len, up = len - R; if (up > R * .1 + World.HMAX) return R; double high = LandingSite.Far(g, Math.Max(1, up / 30)).h; /* (from high up a rough look: the exact ground of a new place every time took 9 ms) */ if (World.Planet.Sea > 0) high = Math.Max(high, 0); if (!double.IsNaN(Lakes.gLS)) high = Math.Max(high, Lakes.gLS); double top = R + high;
        for (double h = Math.Min(len, top + 400); h > top; h -= 1) { V3 q = g * h; int b = BlockAccess.GetAt(q.X, q.Y, q.Z); if (b > 0 && !AIRT[b]) return Math.Ceiling(h - R) + R; } return top;
    }
    /// <summary>What takes a moment to work out: four times a second.</summary>
    static void HudMeasure((V3 at, V3 vel, V3 f, V3 r, V3 u, Vessel v) q)
    {
        long now = Environment.TickCount64; if (now < hudAt && hudFor == q.v) return; hudAt = now + 250; hudFor = q.v; hudGround = GroundUnder(q.at); hudLow = 0; hudStage = null; hudTanks.Clear(); hudBurn = null;
        V3 up = M.Nrm(q.at), seen = q.v != null ? Turning.Seen(q.v) : Turning.Seen(q.at, q.vel); hudOrbit = OrbitPlan.Of(q.at, seen); hudPeriIn = hudApoIn = -1;
        if (hudOrbit.Ecc < 1 && hudOrbit.Period > 0) { double e = hudOrbit.Ecc, E = 2 * Math.Atan2(Math.Sqrt(1 - e) * Math.Sin(hudOrbit.Anomaly / 2), Math.Sqrt(1 + e) * Math.Cos(hudOrbit.Anomaly / 2)), t = (E - e * Math.Sin(E)) / (2 * Math.PI) * hudOrbit.Period; t = (t % hudOrbit.Period + hudOrbit.Period) % hudOrbit.Period; hudPeriIn = hudOrbit.Period - t; hudApoIn = (hudOrbit.Period * 1.5 - t) % hudOrbit.Period; }
        else if (hudOrbit.Ecc >= 1) hudPeriIn = MoonPilot.ToLow(q.at, seen, PlanetBody.Mu);
        if (q.v is not { } v) return; double low = double.MaxValue; for (int i = 0; i < 8; i++) low = Math.Min(low, M.Dot(v.ToWorld((i & 1) == 0 ? v.SMinX : v.SMaxX + 1, (i & 2) == 0 ? v.SMinY : v.SMaxY + 1, (i & 4) == 0 ? v.SMinZ : v.SMaxZ + 1) - q.at, up)); hudLow = low > 1e6 || low < -1e6 ? 0 : low;
        var inf = VesselPhysics.Get(v); if (inf.Main.Count > 0 && Bearings.Of(v) == null) { var (tw, full) = LaunchAutopilot.ThrustToWeight(v); var (kg, prop) = LaunchAutopilot.StagePropellant(v); hudStage = (tw, full, LaunchAutopilot.DvLeft(v, true), kg, prop); }
        // what the stage that burns has left, and apart from it its thrusters where they have tanks of their own (all the ship's tank blocks were counted together: 93 % on a stage burnt empty, whose tank is the hull itself)
        hudRcs = double.NaN; var burns = FlightData.Burning(v); if (burns.Count > 0) { foreach (var (id, kg, cap) in FlightData.InTanks(v, burns)) hudTanks.Add((id, kg / cap)); if (hudStage is { } hs && hudTanks.Count > 0) hudStage = hs with { prop = hudTanks.Min(q => q.f) }; }
        var rcsOf = inf.Engines.Where(e => e.D.Rcs).ToList(); if (rcsOf.Count > 0 && !rcsOf.Any(e => e.Fuel.Any(g => burns.Any(b => Array.IndexOf(b.Fuel, g) >= 0)))) hudRcs = Thrusters.Left(v).full;
        var tanks = new SortedDictionary<string, (double f, double cap)>(); if (burns.Count == 0) foreach (var t in inf.Tanks) { double fill = v.Entity(t.X, t.Y, t.Z)?.Num("fill") ?? 0, cap = DEFS[v.Get(t.X, t.Y, t.Z)]?.Vessel?.Tank?.Capacity ?? 0; var (a, b) = tanks.GetValueOrDefault(t.Prop); tanks[t.Prop] = (a + fill, b + cap); } foreach (var (id, t) in tanks) if (t.cap > 0) hudTanks.Add((id, t.f / t.cap));
        var burn = MoonPilot.V == v ? Turning.Stars(() => MoonPilot.Coming()) : OrbitAutopilot.V == v ? Turning.Stars(() => OrbitAutopilot.Coming()) : BurnPlan.Coming(v) is { } mine ? (Turning.ToStars(mine.dir), mine.dv, mine.inS) : null; if (burn is { } bn && bn.dir.Len > 1e-6) hudBurn = (Turning.OfStars(M.Nrm(bn.dir)), bn.dv, bn.inS, OrbitAutopilot.BurnTime(v, bn.dv));
    }

    /// <summary>The ball and its panels. ground: how much the hotbar takes at the bottom (0 in a seat: it is not shown there).</summary>
    static double DrawFlight()
    {
        if (Flown() is not { } q || World.Void && World.Moon == null && PlanetBody.Mu <= 0) return 0; HudMeasure(q); double u = U, rad = (q.v == null ? 34 : 42) * u, cx = W / 2.0, foot = q.v == null ? 58 * S : 8 * u, cy = H - foot - rad - 17 * u; if (H < 300 || W < 480) return 0;
        bool ball = q.v == null || !Pilot.Helm || VesselPhysics.Get(q.v) is var inf && (inf.Rotors.Count > 0 || inf.Main.Count > 0 || inf.Props.Count > 0 && inf.Fins.Any(f => f.D.Deflect <= 0) && q.v.Hydro is not { InLiquid: true });
        V3 up = M.Nrm(q.at), shown = Turning.Shown(q.at, q.vel); bool stars = shown.X != q.vel.X || shown.Y != q.vel.Y || shown.Z != q.vel.Z || q.at.Len - R > LaunchAutopilot.AirTop; V3 orbitWay = shown, way = shown; bool byTarget = q.v != null && Pointing.ByTarget(q.v); if (byTarget) way = Pointing.SpeedTo(q.v); double speed = way.Len;
        double rim0 = rad + 9 * u, rim1 = rad + 13 * u; Disc(cx, cy, rim1 + 2 * u, new(.02f, .035f, .055f), .5);
        if (ball) DrawBall(q, up, way, orbitWay, cx, cy, rad); else { Disc(cx, cy, rad, new(.05f, .08f, .11f), .9); Arc(cx, cy, rad - .8 * u, rad, 0, 360, cDim, .6); Say(speed < 100 ? speed.ToString("0.0", IC) : N0(speed), cx, cy - 8 * S, cWhite, 2 * S, 0); Say("M/S", cx, cy + 10 * S, cDim, Ts, 0); Say($"{speed * 3.6:0} KM/H", cx, cy + 10 * S + 10 * Ts, cDim, Ts, 0); }
        if (q.v is { } v)
        {   // round the ball: the throttle on the left, the propellant of the stage on the right
            Arc(cx, cy, rim0, rim1, 215, 325, cWhite, .14); double th = Math.Abs(v.Throttle); if (th > .001) Arc(cx, cy, rim0, rim1, 215, 215 + 110 * Math.Min(1, th), v.Throttle < 0 ? cBlue : new(1, .62f, .25f), .95);
            if (hudStage is { prop: > 0 } st) { Arc(cx, cy, rim0, rim1, 35, 145, cWhite, .14); Arc(cx, cy, rim0, rim1, 145 - 110 * Math.Min(1, st.prop), 145, st.prop < .1 ? cBad : st.prop < .25 ? cWarn : cBlue, .95); }
        }
        // over it the speed, what the autopilots do; under it where the nose points
        double sy = cy - rim1 - 14 * S; string mode = q.v is { Asleep: true } ? "LANDED" : byTarget ? "TARGET" : stars ? "ORBIT" : "GROUND"; if (ball) { string t = $"{(speed < 100 ? speed.ToString("0.0", IC) : N0(speed))} M/S"; double tw = TextW(mode + " ", Ts) + TextW(t, S * 1.25) + 10 * u; Panel(cx - tw / 2, sy - 2 * S, tw, 13.5 * S); Say(mode, cx - tw / 2 + 5 * u, sy + (S > 1 ? 2.5 * S : 1), byTarget ? cTarget : stars ? cBlue : cWarn); if (q.v != null && Pointing.Now(q.v) != null && HudClick("BALL SPEED", cx - tw / 2, sy - 2 * S, tw, 13.5 * S, out _)) Pointing.Against = !byTarget; Say(t, cx + tw / 2 - 5 * u, sy + .5 * S, cWhite, S * 1.25, 1); }
        var auto = Hud.Autopilots().Split('\n', StringSplitOptions.RemoveEmptyEntries).Distinct().SelectMany(t => Wrap(t, (int)(W * .5 / (GW * Ts)))).Take(4).ToList();
        if (hudBurn is { } hb) auto.Add($"BURN {(hb.dv < 100 ? hb.dv.ToString("0.0", IC) : N0(hb.dv))} M/S {(hb.len is > .5 and < 1e6 ? $"FOR {FlightData.Time(hb.len)} " : "")}{(hb.inS > 0 ? "IN " + FlightData.Time(hb.inS) : "NOW")}"); double ay = sy - 5 * S - auto.Count * 9.5 * Ts, top = auto.Count > 0 ? ay - 3 * S : sy - 2 * S;
        if (auto.Count > 0) { double aw = auto.Max(t => TextW(t, Ts)) + 10 * u; Rect(cx - aw / 2, ay - 3 * S, aw, auto.Count * 9.5 * Ts + 3 * S, .02f, .035f, .055f, .5f); for (int i = 0; i < auto.Count; i++) Say(auto[i], cx, ay + i * 9.5 * Ts, hudBurn != null && i == auto.Count - 1 ? cBurn : auto[i].Contains("FAILED") ? cBad : cWarn, Ts, 0); }
        if (q.v != null && LandingGuide.Now is { } guide) top = DrawGuide(q.v, guide, cx, cy, top, rim0, rim1);
        double nl = Math.Sqrt(Math.Max(0, 1 - Math.Pow(M.Dot(q.f, up), 2))); V3 east = M.Cross(new V3(0, 1, 0), up); if (ball && east.Len > 1e-3 && nl > .02) { east = M.Nrm(east); V3 north = M.Cross(up, east); double hd = (Math.Atan2(M.Dot(q.f, east), M.Dot(q.f, north)) * 180 / Math.PI + 360) % 360, pt = Math.Asin(Math.Clamp(M.Dot(q.f, up), -1, 1)) * 180 / Math.PI; Say($"{hd:000}\u00B0 {pt:+0;-0;0}\u00B0", cx, cy + rim1 + 3.5 * u, cWhite, Ts, 0); }
        bool buttons = q.v != null && ball && !Pilot.Helm; double px = rim1 + 6 * u, bx0 = buttons ? ButtonsW + 5 * u : 0, pw = Math.Min(122 * u, W / 2.0 - px - bx0 - 4 * S), ph = 2 * rad + 26 * u, py = cy - rad - 13 * u; if (pw < 80 * u) return top;
        if (buttons) DrawButtons(q.v, cx - px - ButtonsW, py, ph); if (q.v != null) { ShipPanel(q.v, cx - px - bx0 - pw, py, pw, ph); DrawTargets(q.v); } double over = q.at.Len + hudLow - hudGround; bool near = !World.Planet.NoGround && !Orrery.AtStar && over < R * .1 && (q.v is not { Asleep: true }); if (byTarget) TargetPanel(q.v, cx + px, py, pw, ph); else if (near) LandingPanel(q, up, over, cx + px, py, pw, ph); else OrbitPanel(q, up, over, cx + px, py, pw, ph); return top;
    }

    static void DrawBall((V3 at, V3 vel, V3 f, V3 r, V3 u, Vessel v) q, V3 up, V3 vel, V3 orbit, double cx, double cy, double rad)
    {
        double u = U; V3 B(V3 d) => new(M.Dot(d, q.r), M.Dot(d, q.u), M.Dot(d, q.f)); V3 n = new V3(0, 1, 0) - up * up.Y; n = n.Len > 1e-3 ? M.Nrm(n) : M.Nrm(M.Cross(up, new V3(1, 0, 0))); V3 L = B(up), No = B(n), Ea = B(M.Cross(n, up));
        // ---- blue over the horizon, brown under it: each piece of the ball cut where the horizon goes through it
        static (float r, float g, float b) Shade(double e, double c, bool sky) { double k = .5 + .5 * c, d = Math.Abs(e); return sky ? ((float)((.42 - .3 * d) * k), (float)((.68 - .36 * d) * k), (float)((.95 - .3 * d) * k)) : ((float)((.55 - .27 * d) * k), (float)((.38 - .2 * d) * k), (float)((.21 - .11 * d) * k)); }
        void Cut(V3 a, V3 b, V3 c)
        {
            Span<V3> p = stackalloc V3[3] { a, b, c }; for (int side = 0; side < 2; side++)
            {
                double s = side == 0 ? 1 : -1; Span<V3> o = stackalloc V3[4]; int m = 0; for (int i = 0; i < 3; i++) { V3 p0 = p[i], p1 = p[(i + 1) % 3]; double e0 = M.Dot(p0, L) * s, e1 = M.Dot(p1, L) * s; if (e0 >= 0) o[m++] = p0; if (e0 >= 0 != e1 >= 0 && m < 4) o[m++] = p0 + (p1 - p0) * (e0 / (e0 - e1)); }
                void Put(V3 w) { var (r, g, bl) = Shade(M.Dot(w, L), Math.Max(0, w.Z), s > 0); V(cx + w.X * rad, cy - w.Y * rad, 0, 0, r, g, bl, 1, 0, 0); } for (int i = 2; i < m; i++) { Put(o[0]); Put(o[i - 1]); Put(o[i]); }
            }
        }
        const int Rings = 7, Sides = 48; V3 P(int j, int i) { double a = i * 2 * Math.PI / Sides, z = j * Math.PI / 2 / Rings, s = Math.Sin(z); return new V3(Math.Sin(a) * s, Math.Cos(a) * s, Math.Cos(z)); }
        for (int j = 0; j < Rings; j++) for (int i = 0; i < Sides; i++) { V3 a = P(j, i), b = P(j, i + 1), c = P(j + 1, i + 1), d = P(j + 1, i); if (j > 0) Cut(a, b, c); Cut(a, c, d); }
        // ---- its lines: heights every 30 degrees, headings every 45, the horizon
        V3 At(double el, double az) { double e = el * Math.PI / 180, a = az * Math.PI / 180; return L * Math.Sin(e) + (No * Math.Cos(a) + Ea * Math.Sin(a)) * Math.Cos(e); }
        void Seg(V3 a, V3 b, double w, Col c, double al) { double z = Math.Min(a.Z, b.Z); if (z > 0) Stroke(cx + a.X * rad, cy - a.Y * rad, cx + b.X * rad, cy - b.Y * rad, w, c, al * Math.Min(1, z * 4)); }
        for (int el = -60; el <= 60; el += 30) { V3 was = At(el, 0); for (int az = 9; az <= 360; az += 9) { V3 now = At(el, az); Seg(was, now, el == 0 ? 1.4 * S : .6 * S, cWhite, el == 0 ? .95 : .4); was = now; } }
        for (int az = 0; az < 360; az += 45) { V3 was = At(-80, az); for (int el = -70; el <= 80; el += 10) { V3 now = At(el, az); Seg(was, now, .6 * S, az == 0 ? new(1, .45f, .38f) : cWhite, az == 0 ? .9 : az % 90 == 0 ? .4 : .2); was = now; } }
        void Tag(string t, V3 p, Col c, double al) { if (p.Z > .35) Say(t, cx + p.X * rad, cy - p.Y * rad - 3.5 * Ts, c, Ts, 0, al * Math.Min(1, (p.Z - .35) * 4)); }
        for (int az = 0; az < 360; az += 90) { Tag(BN8[az / 45], At(6, az), az == 0 ? new(1, .55f, .48f) : cWhite, 1); foreach (int el in new[] { -60, -30, 30, 60 }) Tag(Math.Abs(el).ToString(), At(el, az + 7), cWhite, .4); }
        Arc(cx, cy, rad - .5 * u, rad + 1.2 * u, 0, 360, new(.55f, .62f, .68f), .9);
        var taken = new List<(double x, double y, double w)>(); bool Free(double x, double y, double w) { foreach (var t in taken) if (Math.Abs(t.y - y) < 7.5 * Ts && Math.Abs(t.x - x) * 2 < t.w + w) return false; taken.Add((x, y, w)); return true; }
        void Name(string t, double x, double y, double y2, Col c) { double w = TextW(t, Ts); if (!Free(x, y, w)) { y = y2; if (!Free(x, y, w)) return; } Say(t, x, y, new(0, 0, 0), Ts, 0, .5); Say(t, x - .5 * S, y - .5 * S, c, Ts, 0); }
        // ---- the ways to go
        double sp = vel.Len; bool six = q.v == null || !Pilot.Helm || q.at.Len - R > LaunchAutopilot.AirTop; /* (a plane or a boat: only where it goes) */ if (sp > (q.v == null ? .1 : .5) && q.v is not { Asleep: true })
        {
            for (int m = Pointing.Along; m <= (six ? Pointing.In : Pointing.Back); m++) if (Pointing.Of(m, q.at, vel, orbit) is { } d) Mark(d, m, MarkCol(m));
        }
        if (q.v is { } tv && Pointing.Now(tv) != null) { for (int m = Pointing.At; m <= Pointing.Port; m++) if (Pointing.Dir(tv, m) is { } d) Mark(d, m, cTarget); }
        if (hudBurn is { } hb) Mark(hb.dir, 10, cBurn);
        // ---- the nose
        Col nose = new(1, .66f, .16f); Stroke(cx - 13 * u, cy, cx - 5 * u, cy, 1.5 * u, nose, 1); Stroke(cx + 5 * u, cy, cx + 13 * u, cy, 1.5 * u, nose, 1); Stroke(cx - 5 * u, cy, cx, cy + 4 * u, 1.5 * u, nose, 1); Stroke(cx + 5 * u, cy, cx, cy + 4 * u, 1.5 * u, nose, 1); Disc(cx, cy, .9 * u, nose, 1);

        void Mark(V3 d, int kind, Col c)
        {
            V3 p = B(d); double k = 4.2 * u, lw = 1.1 * u;
            if (p.Z < 0)
            {   // behind: an arrow at the rim, the way to turn; its name outside
                double l = Math.Sqrt(p.X * p.X + p.Y * p.Y), dx = l > 1e-4 ? p.X / l : 0, dy = l > 1e-4 ? -p.Y / l : 1, x0 = cx + dx * (rad + 2 * u), y0 = cy + dy * (rad + 2 * u), x1 = cx + dx * (rad + 7.5 * u), y1 = cy + dy * (rad + 7.5 * u); Tri(x1, y1, x0 - dy * 3.6 * u, y0 + dx * 3.6 * u, x0 + dy * 3.6 * u, y0 - dx * 3.6 * u, c.R, c.G, c.B, .95f); double tw = TextW(markName[kind], Ts) / 2; double ny = cy + dy * (rad - 7 * u) - 3.5 * Ts; Name(markName[kind], cx + dx * (rad - 3 * u - tw), ny, ny - 8 * Ts, c); return;
            }
            double x = cx + p.X * rad * .95, y = cy - p.Y * rad * .95; Symbol(kind, x, y, k, lw, c);
            Name(markName[kind], x, y + k * 1.75, y - k * 1.75 - 7 * Ts, c);
        }
    }
    static readonly string[] markName = { "", "PRO", "RETRO", "NORMAL", "ANTI", "OUT", "IN", "TARGET", "AWAY", "PORT", "BURN" };
    static readonly (double, double)[] Four = { (.7071, .7071), (-.7071, .7071), (.7071, -.7071), (-.7071, -.7071) };

    static void HudRow(string l, string v, double x, double y, double w, Col? c = null) { Say(l, x, y, cDim); Say(v, x + w, y, c ?? cWhite, Ts, 1); }
    static void ShipPanel(Vessel v, double x, double y, double w, double h)
    {
        double u = U, step = 11.4 * Ts, ix = x + 5 * u, iw = w - 10 * u, ry = y + 4 * u; Panel(x, y, w, h); var inf = VesselPhysics.Get(v); string sas = v.HoldTo != 0 ? pointName[v.HoldTo] : v.Sas ? v.HoldSpin ? "SPIN" : "SAS" : "NO SAS", nm = v.Name.ToUpperInvariant(); int n = Math.Max(4, (int)((iw - TextW(sas, Ts)) / (GW * Ts)) - 1); Say(nm.Length > n ? nm[..n] : nm, ix, ry, cBlue); Say(sas, ix + iw, ry, v.Sas ? cGood : cDim, Ts, 1); ry += step * 1.1;
        int all = inf.Engines.Count(e => !e.D.Rcs), burning = inf.Engines.Count(e => !e.D.Rcs && v.Engines.Contains(e.Key) && !e.Out), rcs = inf.Engines.Count(e => e.D.Rcs); HudRow("THROTTLE", $"{v.Throttle * 100:0}%{(v.Throttle < 0 ? " ASTERN" : "")}", ix, ry, iw, v.Throttle != 0 ? new(1, .7f, .35f) : null); ry += step;
        if (all > 0) { HudRow("ENGINES LIT", $"{burning} OF {all}", ix, ry, iw, burning > 0 ? null : cWarn); ry += step; }
        if (hudStage is { } st) { HudRow("T/W", $"{st.tw.ToString("0.00", IC)} OF {st.full.ToString("0.00", IC)}", ix, ry, iw); ry += step; HudRow("DELTA-V", $"{N0(st.dv)} M/S", ix, ry, iw); ry += step; }
        double kgs = Bearings.Of(v) is { } br ? br.Ring.Mass + br.Spine.Mass : v.Mass; HudRow("MASS", CubePlanet.Mass.Text(kgs).ToUpperInvariant(), ix, ry, iw); ry += step; if (rcs > 0 && double.IsNaN(hudRcs) && ry + 2 * step < y + h) { HudRow("THRUSTERS", rcs.ToString(), ix, ry, iw); ry += step; }
        foreach (var (id, f) in rcs > 0 && !double.IsNaN(hudRcs) ? hudTanks.Append(("RCS", hudRcs)) : hudTanks) { if (ry + step > y + h) break; string t = id switch { "liquid_hydrogen" => "H2", "liquid_oxygen" => "O2", "liquid_methane" => "CH4", "liquid_argon" => "AR", _ => id.Replace("liquid_", "").Replace('_', ' ').ToUpperInvariant() }; if (t.Length > 5) t = t[..5]; var c = PropCol(id); double bx = ix + 5.5 * GW * Ts, bw = iw - 10.5 * GW * Ts; Say(t, ix, ry, cDim); Rect(bx, ry + 1.5 * Ts, bw, 4 * Ts, 1, 1, 1, .12f); Rect(bx, ry + 1.5 * Ts, bw * Math.Clamp(f, 0, 1), 4 * Ts, c.R, c.G, c.B, 1); Say($"{f * 100:0}%", ix + iw, ry, f < .1 ? cBad : cWhite, Ts, 1); ry += step; }
    }
    static string HudKm(double m) => Math.Abs(m) < 10000 ? $"{N0(m)} M" : Math.Abs(m) < 1e6 ? $"{(m / 1000).ToString("0.0", IC)} KM" : $"{(m / 1000).ToString("N0", IC)} KM";
    static void OrbitPanel((V3 at, V3 vel, V3 f, V3 r, V3 u, Vessel v) q, V3 up, double over, double x, double y, double w, double h)
    {
        double u = U, step = 11.4 * Ts, ix = x + 5 * u, iw = w - 10 * u, ry = y + 4 * u; Panel(x, y, w, h); bool down = q.v is { Asleep: true }; Say(down ? "STANDING ON " + World.Planet.Name.ToUpperInvariant() : "ROUND " + World.Planet.Name.ToUpperInvariant(), ix, ry, cBlue); ry += step * 1.1; double alt = q.at.Len - R, vs = down ? 0 : M.Dot(q.vel, up); HudRow("ALTITUDE", HudKm(alt), ix, ry, iw); ry += step;
        if (down) { HudRow("PULL HERE", $"{PlanetBody.Gravity(q.at.Len).ToString("0.00", IC)} M/S2", ix, ry, iw); return; } HudRow("UP OR DOWN", $"{vs.ToString("+0.0;-0.0;0.0", IC)} M/S", ix, ry, iw); ry += step; var o = hudOrbit; bool comes = o.PeriAlt < LaunchAutopilot.AirTop && !World.Void;
        if (o.Ecc < 1) { HudRow("HIGHEST", HudKm(o.ApoAlt), ix, ry, iw); ry += step; HudRow("", $"IN {FlightData.Time(hudApoIn)}", ix, ry, iw, cDim); ry += step; }
        HudRow("LOWEST", HudKm(o.PeriAlt), ix, ry, iw, comes ? cBad : null); ry += step; if (hudPeriIn > 0) { HudRow("", $"IN {FlightData.Time(hudPeriIn)}", ix, ry, iw, cDim); ry += step; }
        if (o.Ecc < 1) HudRow("ONCE ROUND", FlightData.Time(o.Period), ix, ry, iw); else Say("LEAVING IT", ix, ry, cWarn); ry += step; HudRow("TILT", $"{(o.Inc * 180 / Math.PI).ToString("0.0", IC)}\u00B0", ix, ry, iw);
    }
    /// <summary>Near the ground: how high, how fast up or down (the arrow on the left), and the slide over the ground on a disc seen from above, the ship's front at the top.</summary>
    static void LandingPanel((V3 at, V3 vel, V3 f, V3 r, V3 u, Vessel v) q, V3 up, double over, double x, double y, double w, double h)
    {
        double u = U, step = 11.4 * Ts, ix = x + 5 * u, iw = w - 10 * u, ry = y + 5 * u; Panel(x, y, w, h); bool wet = q.v?.Hydro is { InLiquid: true }; over = Math.Max(0, over); double vs = M.Dot(q.vel, up); V3 flat = q.vel - up * vs; Say(wet ? "AFLOAT" : over < 10000 ? $"{(over < 100 ? over.ToString("0.0", IC) : N0(over))} M" : HudKm(over), ix, ry, cWhite, S * 1.25); Say(wet ? "" : "OVER GROUND", ix + iw, ry + (S > 1 ? 2 * S : 0), cDim, Ts, 1); ry += step * 1.45;
        // the axes over the ground: ahead (a standing rocket: the way its back is turned from; a plane: its nose) and right
        V3 ahead = Math.Abs(M.Dot(q.f, up)) > .7 ? q.u * (M.Dot(q.f, up) > 0 ? -1 : 1) : q.f; ahead = M.Nrm(ahead - up * M.Dot(ahead, up)); V3 right = M.Cross(ahead, up); double vx = M.Dot(flat, right), vz = M.Dot(flat, ahead), slide = flat.Len;
        double safe = 4, bh = y + h - ry - 6 * u, r = Math.Min(bh / 2 - 6 * Ts, iw * .27), by = ry + r + 2 * u, dx = ix + iw - r - 3 * u; Col cv = vs > -safe ? cGood : over / Math.Max(.1, -vs) < 8 ? cBad : cWarn, cs = slide < 1.5 ? cGood : over < 200 && slide > 5 ? cBad : cWarn;
        // up and down: an arrow from the middle, longer the faster (a step of ten times: a third of it)
        double Long(double v) => Math.Clamp(Math.Log10(1 + Math.Abs(v)) / 3, 0, 1); double vx0 = ix + 5 * u; Rect(vx0 - 3 * u, by - r, 6 * u, 2 * r, 1, 1, 1, .08f); Stroke(vx0 - 4 * u, by, vx0 + 4 * u, by, S, cDim, .8); double len = Long(vs) * r; if (Math.Abs(vs) > .05) Arrow(vx0, by, vx0, by - Math.Sign(vs) * Math.Max(len, 4 * u), 2.6 * u, cv, 1);
        double tx = ix + 13 * u; Say(Math.Abs(vs) < .05 ? "LEVEL" : vs > 0 ? "CLIMBS" : "SINKS", tx, by - r, cDim); Say($"{Math.Abs(vs).ToString(Math.Abs(vs) < 100 ? "0.0" : "0", IC)}", tx, by - r + step * .95, cv, S * 1.25); Say("M/S", tx, by - r + step * .95 + 10.5 * S, cDim); Say("SLIDES", tx, by + r - step * .95 - 10.5 * S * (S > 1 ? 1 : .9), cDim); Say($"{slide.ToString(slide < 100 ? "0.0" : "0", IC)}", tx, by + r - 9 * S, cs, S * 1.25);
        // the slide, from above
        Disc(dx, by, r, new(.05f, .08f, .11f), .9); Arc(dx, by, r - .8 * u, r, 0, 360, cDim, .6); Arc(dx, by, Long(10) * r - .3 * u, Long(10) * r + .3 * u, 0, 360, cDim, .35); Stroke(dx - r, by, dx + r, by, .7 * S, cDim, .4); Stroke(dx, by - r, dx, by + r, .7 * S, cDim, .4); V3 ne = M.Cross(new V3(0, 1, 0), up); if (ne.Len > .02) { V3 no = M.Nrm(M.Cross(up, M.Nrm(ne))); double na = Math.Atan2(M.Dot(no, right), M.Dot(no, ahead)); Say("N", dx + Math.Sin(na) * r * .8, by - Math.Cos(na) * r * .8 - 3.5 * Ts, new(1, .5f, .42f), Ts, 0, .9); }
        double k = slide > .05 ? Long(slide) * r / slide : 0; Col ax = new(1, .55f, .5f), az = new(.5f, .7f, 1); if (Math.Abs(vx) > .1) Arrow(dx, by, dx + vx * k, by, 1.6 * u, ax, .9); if (Math.Abs(vz) > .1) Arrow(dx, by, dx, by - vz * k, 1.6 * u, az, .9); if (slide > .1) Arrow(dx, by, dx + vx * k, by - vz * k, 1.6 * u, cs, 1); else Disc(dx, by, 1.5 * u, cGood, 1);
        double ly = by + r + 5 * u; if (ly + 7 * Ts < y + h) { string sx = $"X {Math.Abs(vx).ToString(Math.Abs(vx) < 100 ? "0.0" : "0", IC)}{(Math.Abs(vx) < .05 ? "" : vx > 0 ? " RIGHT" : " LEFT")}", sz = $"Z {Math.Abs(vz).ToString(Math.Abs(vz) < 100 ? "0.0" : "0", IC)}{(Math.Abs(vz) < .05 ? "" : vz > 0 ? " AHEAD" : " BACK")}"; Say(sx, ix, ly, ax); Say(sz, ix + iw, ly, az, Ts, 1); }
        // which thruster keys push against the slide
        ly += step; if (slide > .3 && ly + 7 * Ts < y + h && q.v is { } v && !EngineGroups.Auto(v) && VesselPhysics.Get(v).Engines.Any(e => e.D.Rcs))
        {
            var (px, py, pz) = Pilot.PodFrame(); V3 stop = flat / -slide; var keys = new List<(string k, double d)>(); string Kn(string id) => Keybinds.Name(id); foreach (var (d, plus, minus) in Thrusters.On ? new[] { (Thrusters.Way(0), Kn(pushKey[0]), Kn(pushKey[1])), (Thrusters.Way(2), Kn(pushKey[2]), Kn(pushKey[3])), (Thrusters.Way(4), Kn(pushKey[4]), Kn(pushKey[5])) } : new[] { (px, Kn("goright"), Kn("goleft")), (py, Kn("goup"), Kn("godown")), (pz, Kn("goback"), Kn("goahead")) }) { double s = M.Dot(v.DirToWorld(d), stop); if (Math.Abs(s) > .35) keys.Add((s > 0 ? plus : minus, -Math.Abs(s))); }
            if (keys.Count > 0) Say("AGAINST IT: " + string.Join(" ", keys.OrderBy(k => k.d).Select(k => k.k)), ix, ly, cDim);
        }
    }
}
