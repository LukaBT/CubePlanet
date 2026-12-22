using System.Globalization;

namespace CubePlanet;

/// <summary>
/// The flight computer's Orbit and Landing pages (VESSELS.md section 37), beside the globe. Orbit: every number of the orbit flown, the orbit
/// wanted typed in, whether the autopilot can get there (what it costs, or why not) and the button that flies it. Landing: a latitude and
/// longitude typed or clicked on the globe, the ground there, whether it can land there, and the button.
/// </summary>
public static partial class UI
{
    const int FcOrbitPage = 3, FcLandPage = 4, FcDockPage = 5; const double Deg = Math.PI / 180;
    // the orbit wanted: km, deg (tilt and crossing null: as they are)
    static double wPeri = 90, wApo = 90; static double? wInc, wNode; static bool wSet; static Vessel wV; static OrbitAutopilot.Verdict oSay; static OrbitPlan.Plan oPlan; static long oAt;
    static LandingSite.Spot lSpot; static LandingSite.Verdict lSay; static long lAt; static bool lHome; static Vessel lShip; // (lShip: the vessel whose pad was picked)

    /// <summary>The globe on the left, the page's boxes right of it.</summary>
    static void FcSpace(Vessel v, double x, double y, double w, double h) => Turning.Stars(() => FcSpaceNow(v, x, y, w, h)); // (orbits lie still among the stars)
    static void FcSpaceNow(Vessel v, double x, double y, double w, double h)
    {
        V3 r = v.ToWorld(v.CoM), vel = v.Asleep ? new V3() : v.Vel; var el = OrbitPlan.Of(r, v.Vel); bool ground = OrbitAutopilot.OnGround(v), land = fcPage == FcLandPage, dock = fcPage == FcDockPage; long now = Environment.TickCount64;
        if (wV != v) { wV = v; wSet = false; lSpot = null; lShip = null; lSay = null; oSay = null; dPick = null; dSay = null; dPort = null; }
        if (!wSet) { wSet = true; wInc = wNode = null; bool ok = !ground && el.Ecc < 1 && el.PeriAlt > OrbitPlan.Floor; wPeri = ok ? Math.Round(el.PeriAlt / 1000) : 90; wApo = ok ? Math.Round(el.ApoAlt / 1000) : 90; oAt = 0; }
        if (World.Void) lSpot = null; else if (land && lSpot == null && LandingAutopilot.HasPad) FcHome();
        // asked again every second (the plan waits for points of the orbit that come nearer)
        if (dock) FcAskDock(v, now); else if (!land && now >= oAt) { oAt = now + 1000; FcAskOrbit(v, r, ground); }
        if (land && lShip != null && Vessels.All.Contains(lShip) && LandingAutopilot.PadOn(lShip) is { } shp) { V3 t = Turning.ToGround(lShip.ToWorld(shp)); lSpot.Top = t; lSpot.Lat = OrbitPlan.Lat(t); lSpot.Lon = OrbitPlan.Lon(t); } // (the ship's pad: where it has sailed to)
        if (land && lSpot != null && now >= lAt) { lAt = now + 1000; lSay = LandingSite.Look(v, lSpot, fd.Dv); }
        double gw = Math.Min(h, w * .56), gap = 6 * fs; var plan = OrbitAutopilot.V == v ? OrbitAutopilot.Plan : dock ? FcDockWay(v)?.Orbit : land ? lSay?.Orbit?.Plan : oPlan;
        double reach = ground ? R + 100000 : el.Ecc < 1 ? Math.Max(el.Apo, r.Len) : r.Len * 1.5; if (plan != null) foreach (var b in plan.Burns) { var s = Kepler.Shape(b.R, b.VAfter, PlanetBody.Mu); if (s.e < 1) reach = Math.Max(reach, s.apo); } if (dock && dPick != null) { var s = Kepler.Shape(dPick.ToWorld(dPick.CoM), dPick.Vel, PlanetBody.Mu); if (s.e < 1) reach = Math.Max(reach, s.apo); if (FcDockWay(v)?.Meet is { } mt) reach = Math.Max(reach, Math.Max(mt.R.Len, mt.At.Len)); }
        // seen from over the ship, a little to the side its orbit's pole is on (from right above it the orbit would be a line)
        V3 look = land && lSpot != null ? lSpot.Top : Turning.ToGround(ground ? r : M.Nrm(r) * .8 + (el.Normal.Y >= 0 ? el.Normal : -el.Normal) * .6);
        FcGlobe(x, y, gw, h, reach * 1.04, look, () => { gStars = true; try { if (dock) FcOverDock(v, r, vel, el, ground, plan); else FcOver(v, r, vel, el, ground, land, plan); } finally { gStars = false; } }, land ? d => FcPickPlace(d) : null);
        FcBoxes(dock ? FcDockBoxes(v, r, ground) : land ? FcLandBoxes(v, r, ground) : FcOrbitBoxes(v, r, el, ground), x + gw + gap, y, w - gw - gap);
    }
    static void FcAskOrbit(Vessel v, V3 r, bool ground)
    {
        var g = FcGoal(); oPlan = null;
        if (MoonPilot.Tiny(World.Planet)) { oPlan = null; oSay = null; return; } // (nothing can orbit it)
        if (fd.CanSplit && !ground) { oPlan = OrbitPlan.Make(r, v.Vel, g, 60); oSay = new OrbitAutopilot.Verdict { Why = "UNDOCK FIRST (ENGINES PAGE, OR KEY U)", Plan = oPlan, Have = fd.Dv, Dv = oPlan?.Dv ?? 0, Time = oPlan?.Time ?? 0 }; return; }
        oSay = OrbitAutopilot.Look(v, g, fd.Dv); oPlan = oSay.Plan;
    }
    static OrbitPlan.Goal FcGoal() => new() { Peri = Math.Min(wPeri, wApo) * 1000, Apo = Math.Max(wPeri, wApo) * 1000, Inc = wInc * Deg, Node = wNode * Deg };

    // ---------- over the globe ----------
    static void FcOver(Vessel v, V3 r, V3 vel, OrbitPlan.Elements el, bool ground, bool land, OrbitPlan.Plan plan)
    {
        double lw = 1.6 * S; bool landing = LandingAutopilot.V == v; V3 n = el.Normal;
        if (!ground)
        {
            GPath(el.Ecc < 1 ? GOrbit(r, vel) : GAway(r, vel), lw, cBlue, .95); if (el.Ecc < 1 && el.Ecc > .002) { V3 nd = M.Cross(new V3(0, 1, 0), n); nd = nd.Len > 1e-9 ? M.Nrm(nd) : new V3(0, 0, 1); V3 p = M.Rot(nd, n, el.ArgPeri); if (el.Peri > R) GDot(p * el.Peri, 2.5 * fs, cBlue, "LOW"); GDot(-p * el.Apo, 2.5 * fs, cBlue, "HIGH"); }
            if (land && plan == null) { var tr = new List<V3>(); V3 u = M.Nrm(r), q = M.Cross(n, u); for (int i = 0; i <= 180; i++) tr.Add((u * Math.Cos(i * Math.PI / 90) + q * Math.Sin(i * Math.PI / 90)) * R); GPath(tr, S, cDim, .55, true); }
        }
        else if (!land && oSay is { Plan: { } }) { var (cr, cv) = LaunchAutopilot.AfterClimb(Turning.Later(r, LaunchAutopilot.PlaneWait(r, FcGoal())), FcGoal()); GPath(GOrbit(cr, cv), S, cWhite, .5, true); }
        if (plan != null)
        {   // the orbits between the burns, the one it ends in, where each burn is
            for (int i = 0; i < plan.Burns.Count; i++) { var b = plan.Burns[i]; bool end = i == plan.Burns.Count - 1; GPath(GOrbit(b.R, b.VAfter), end ? lw : S, end ? cWarn : cWhite, end ? .95 : .4, !end); }
            for (int i = 0; i < plan.Burns.Count; i++) GDot(plan.Burns[i].R, 3.5 * fs, cBad, $"BURN {i + 1}", true);
        }
        foreach (var m in Travel.Moons) { var f = Orrery.Of(m); var here = Orrery.Here(); V3 mr = here.In(f.At), mv = here.In(f.Vel); GPath(GOrbit(mr, mv), S, cDim, .35); GDot(mr, Orrery.AtStar ? 3 * fs : 2 * fs, cDim, m.Def.Name.ToUpperInvariant()); } // (the moons; round a star its planets)
        // the vessels: names of those not on top of each other
        var named = new List<(double x, double y)>(); { var (sx, sy, _) = GAt(r); named.Add((sx, sy)); }
        foreach (var o in Vessels.All)
        {
            if (o == v || o.Count < 20) continue; V3 c = o.ToWorld(o.CoM); var (ox, oy, _) = GAt(c); bool near = named.Any(q => Math.Abs(q.x - ox) + Math.Abs(q.y - oy) < 14 * fs); if (near) continue; named.Add((ox, oy));
            if (c.Len - R > LaunchAutopilot.AirTop) GPath(GOrbit(c, o.Vel), S, cGood, .35, true); GDot(c, 2.5 * fs, cGood, o.Name.ToUpperInvariant());
        }
        if (LandingAutopilot.HasPad) GDot(Turning.FromGround(LandingAutopilot.Home), 2.5 * fs, cWhite, "HOME PAD", true);
        if (land) foreach (var (pn, pt) in LandingAutopilot.Pads) GDot(Turning.FromGround(pt), 2 * fs, cWhite, pn.ToUpperInvariant(), true); // (the world's landing pads)
        if (landing) GPath(GFall(r, vel, R), lw, cWarn, .9, true);
        if (land && lSpot != null && !landing)
        {
            bool ok = lSay is { Ok: true }; var c = !lSpot.Ok || lSay != null && !ok ? cBad : cGood; GDot(Turning.FromGround(lSpot.Top), 4 * fs, c, lHome ? null : "LAND HERE", true); GDot(Turning.FromGround(lSpot.Top), 1.5 * fs, c, null);
            if (ok)
            {   // the way down: out of the orbit that passes over it, turned so that it ends at the place
                V3 g = M.Nrm(lSay.Goal.NormalFrom(n)), u0 = Turning.FromGround(lSpot.Top), u = M.Nrm(u0 - g * M.Dot(u0, g)), q = M.Cross(g, u); double r0 = R + Math.Clamp(lSay.Goal.Peri, LandingSite.From, LandingSite.To); var f = GFall(u * r0, q * (Math.Sqrt(PlanetBody.Mu / r0) - LandingAutopilot.DeorbitDv), lSpot.Top.Len);
                double swept = LaunchAutopilot.Ahead(u, f[^1], g); if (swept < 0) swept += 2 * Math.PI; GPath(f.Select(p => M.Rot(p, g, -swept)).ToList(), lw, cGood, .95);
            }
        }
        GDot(r, 3.5 * fs, cWhite, fd.Name.ToUpperInvariant());
    }

    /// <summary>A way that leaves, or falls in from far off: till the edge of the sphere one is in, or the ground.</summary>
    static List<V3> GAway(V3 r, V3 v)
    {
        var l = new List<V3>(); double reach = Math.Min(Travel.Reach(World.Planet) * 1.02, Math.Max(r.Len * 3, World.R * 400)), t = 0; for (int i = 0; i < 500; i++) { var (p, w) = Kepler.Propagate(r, v, PlanetBody.Mu, t); l.Add(p); if (p.Len > reach && M.Dot(p, w) > 0 || p.Len < R) break; t += p.Len / Math.Max(1, w.Len) * .04; } return l;
    }

    // ---------- fields ----------
    /// <summary>A number to type: a click on it (or on another one, or Enter) sets it, an empty one goes back to none.</summary>
    static void FcField(FcBox b, string label, string key, string shown, Action<string> set)
    {
        b.Draw(1.5, (x, y, w) =>
        {
            bool typing = fcTyping as string == key; double bw = w * .44, bx = x + w - bw, h = 13 * fs; Text(label, x, y + 3 * fs, fs, cDim.R, cDim.G, cDim.B); if (FcPress == key) { mx = bx + 4; my = y + 4; clicked = true; FcPress = null; }
            bool hot = In(bx, y, bw, h); Rect(bx, y, bw, h, 1, 1, 1, typing ? .26f : hot ? .18f : .1f); string t = typing ? fcName + (Environment.TickCount64 / 400 % 2 == 0 ? "_" : "") : shown; var c = typing ? cWarn : cWhite; Text(t, bx + 4 * fs, y + 3 * fs, fs, c.R, c.G, c.B);
            if (hot && clicked) { clicked = false; if (!typing) { if (fcTyping is string && fcName.Length > 0) FcCommit(true); FcType(key, set); } }
        });
    }
    static bool FcNumber(string s, out double v) => double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);
    static void FcBadNumber(string s) => Note($"\"{s}\" is not a number", 3);
    static string FcKm(double m) => (m / 1000).ToString(Math.Abs(m) < 1e6 ? "0.00" : "N1", IC) + " KM";
    static string FcDeg(double rad) => (rad / Deg).ToString("0.00", IC) + " DEG";
    /// <summary>A long text in lines of a box.</summary>
    static void FcWrap(FcBox b, string t, Col? c = null)
    {
        const int N = 42; foreach (string part in t.ToUpperInvariant().Split('\n')) { string line = ""; foreach (string word in part.Split(' ')) { if (line.Length > 0 && line.Length + 1 + word.Length > N) { b.Note(line, c); line = " "; } line += (line.Length > 0 && line != " " ? " " : "") + word; } if (line.Trim().Length > 0) b.Note(line, c); }
    }

    // ---------- the orbit page ----------
    static List<FcBox> FcOrbitBoxes(Vessel v, V3 r, OrbitPlan.Elements el, bool ground)
    {
        var res = new List<FcBox>(); FcFlying(v, res); if (MoonPilot.Tiny(World.Planet)) { if (!MoonPilot.Holding || MoonPilot.V != v) { var t = new FcBox(World.Planet.Name.ToUpperInvariant()); res.Add(t); FcTiny(t, v); } FcMoons(v, ground, EngineGroups.Auto(v), res); return res; } // (nothing can orbit it; from beside it a trip anywhere)
        var g = new FcBox("THE ORBIT YOU WANT (CLICK A NUMBER)"); res.Add(g); void Again() => oAt = 0;
        FcField(g, "LOWEST POINT, KM", "peri", wPeri.ToString("0.##", IC), s => { if (FcNumber(s, out double k)) wPeri = k; else FcBadNumber(s); Again(); });
        FcField(g, "HIGHEST POINT, KM", "apo", wApo.ToString("0.##", IC), s => { if (FcNumber(s, out double k)) wApo = k; else FcBadNumber(s); Again(); });
        FcField(g, "TILT, DEG (0 TO 180)", "inc", wInc is { } i0 ? i0.ToString("0.##", IC) : "AS IT IS", s => { if (s.Trim().Length == 0) wInc = null; else if (FcNumber(s, out double k)) wInc = Math.Clamp(k, 0, 180); else FcBadNumber(s); Again(); });
        FcField(g, "CROSSES EQUATOR AT, DEG", "node", wNode is { } n0 ? n0.ToString("0.##", IC) : "AS IT IS", s => { if (s.Trim().Length == 0) wNode = null; else if (FcNumber(s, out double k)) wNode = Math.IEEERemainder(k, 360); else FcBadNumber(s); Again(); });
        if (World.Void) g.Buttons(("AS NOW", false, () => { wSet = false; }), ("KEEP TILT", false, () => { wInc = wNode = null; })); else g.Buttons(("AS NOW", false, () => { wSet = false; }), ("ROUND 90", false, () => { wPeri = wApo = 90; }), ("ROUND 200", false, () => { wPeri = wApo = 200; }), ("KEEP TILT", false, () => { wInc = wNode = null; }));
        var a = new FcBox("CAN THE AUTOPILOT GET THERE?"); res.Add(a); bool busy = EngineGroups.Auto(v);
        if (oSay is { } o)
        {
            bool there = o.Ok && !ground && (o.Plan.Burns.Count == 0 || o.Plan.Dv < .9); FcWrap(a, there ? "YOU ARE IN THAT ORBIT" : o.Ok ? "YES" : "NO: " + o.Why, o.Ok ? cGood : cBad);
            if (o.Plan != null && !there)
            {
                a.Row("SPEED CHANGE NEEDED", $"{N0(o.Dv)} M/S").Row("THE SHIP HAS", $"{N0(o.Have)} M/S", o.Have < o.Dv ? cBad : null).Row("LEFT AFTER", $"{N0(Math.Max(0, o.Left))} M/S").Row("TAKES ABOUT", FlightData.Time(o.Time)); if (o.LongestBurn > 0) a.Row("LONGEST BURN", FlightData.Time(o.LongestBurn));
                a.Gap(); if (o.FromPad) a.Note("FIRST: THE LAUNCH, UP INTO A LOW ORBIT", cWhite); int i = 0; foreach (var b in o.Plan.Burns.Take(8)) { a.Note($"{++i}. {b.What}", cWhite); a.Row(o.FromPad ? "   AFTER THE LAUNCH" : "   IN " + FlightData.Time(b.T), $"{b.Dv.Len.ToString("0.0", IC)} M/S"); }
            }
            if (o.Ok && !there && !busy) a.Buttons((o.FromPad ? "LAUNCH INTO IT" : "FLY IT", o.FromPad, () => { Note(OrbitAutopilot.Start(v, FcGoal(), out string why) ? why : "Orbit autopilot: " + why, 5); }));
            else if (busy) a.Note("AN AUTOPILOT IS FLYING: STOP IT FIRST", cWarn);
        }
        FcMoons(v, ground, busy, res);
        var s = new FcBox("YOUR ORBIT NOW"); res.Add(s); double rl = r.Len; s.Row("OVER", FcLatLon(Turning.ToGround(r))).Row("HEIGHT", FcKm(rl - R));
        if (ground) s.Note("ON THE GROUND: NO ORBIT");
        else
        {
            double up = M.Dot(v.Vel, r / rl); s.Row("SPEED", $"{v.Vel.Len.ToString("N1", IC)} M/S").Row("UP / LEVEL", $"{up.ToString("0.0", IC)} / {Math.Sqrt(Math.Max(0, v.Vel.Len2 - up * up)).ToString("N1", IC)} M/S");
            if (Turning.InStars) s.Row("OVER THE GROUND", $"{Turning.OverGround(v).Len.ToString("N1", IC)} M/S");
            s.Row("LOWEST POINT", FcKm(el.PeriAlt), el.PeriAlt < LaunchAutopilot.AirTop ? cBad : null); if (el.Ecc < 1) s.Row("HIGHEST POINT", FcKm(el.ApoAlt)).Row("ONCE ROUND", $"{FlightData.Time(el.Period)} ({N0(el.Period)} S)");
            s.Row("TILT", FcDeg(el.Inc)).Row("CROSSES EQUATOR AT", FcDeg(el.Node)).Row("OUT OF ROUND (ECCENTRICITY)", el.Ecc.ToString("0.00000", IC));
            if (el.Ecc < 1)
            {
                if (el.Ecc > 1e-5) { double E = 2 * Math.Atan2(Math.Sqrt(1 - el.Ecc) * Math.Sin(el.Anomaly / 2), Math.Sqrt(1 + el.Ecc) * Math.Cos(el.Anomaly / 2)), m = E - el.Ecc * Math.Sin(E), t = m / (2 * Math.PI) * el.Period; t = ((t % el.Period) + el.Period) % el.Period; s.Row("CROSSING TO LOWEST POINT", FcDeg(el.ArgPeri)).Row("PAST THE LOWEST POINT", FcDeg(el.Anomaly)).Row("TO LOWEST / HIGHEST", $"{FlightData.Time(el.Period - t)} / {FlightData.Time((el.Period * 1.5 - t) % el.Period)}"); }
                s.Row("HALF ITS LENGTH", FcKm((el.Peri + el.Apo) / 2)); double esc = Math.Sqrt(2 * PlanetBody.Mu / rl); s.Row("TO LEAVE THE PLANET", $"{N0(esc - v.Vel.Len)} M/S MORE");
                if (el.PeriAlt < LaunchAutopilot.AirTop) s.Note("IT GOES THROUGH THE AIR AND COMES DOWN", cBad);
            }
            else s.Note("IT IS LEAVING " + World.Planet.Name.ToUpperInvariant(), cBad);
        }
        var k2 = new FcBox("ON THE GLOBE"); res.Add(k2); k2.Note("BLUE: YOUR ORBIT NOW", cBlue).Note("YELLOW: THE ORBIT YOU WANT", cWarn).Note("RED RINGS: WHERE IT BURNS", cBad).Note("GREEN: OTHER VESSELS", cGood).Gap().Note($"THE AIR ENDS AT {LaunchAutopilot.AirTop / 1000:0} KM.").Note("TILT 0: ROUND THE EQUATOR, 90: OVER THE POLES,").Note("OVER 90: WESTWARD. TURNING IT COSTS THE MOST."); if (Turning.InStars) k2.Gap().Note("THE GROUND TURNS UNDER THE ORBIT: WHERE IT CROSSES").Note("THE EQUATOR IS COUNTED AMONG THE STARS.");
        return res;
    }

    static MoonPilot.Verdict mSay; static string mTo; static double mHigh; static bool mLong; static TripPilot.Plan tSay;
    /// <summary>The orbit page asked to work out the way to a body (as the map's FLY THERE does).</summary>
    public static void FcWant(string name) { if (!fcOpen) ToggleFlightComputer(); FcGo(FcOrbitPage); mWant = name; }
    /// <summary>The moons one can fly to from here (on a moon: the planet): a click works out the way there, a second one flies it.</summary>
    static void FcMoons(Vessel v, bool ground, bool busy, List<FcBox> res)
    {
        bool onMoon = World.Planet.IsMoon; var moons = Orrery.AtStar ? new List<SkyBody>() : Travel.Moons.ToList(); var planets = Travel.Planets.ToList(); if (!onMoon && moons.Count + planets.Count == 0) return; var b = new FcBox(onMoon ? "BACK TO " + World.Planet.Round.Planet.Name.ToUpperInvariant() : moons.Count > 0 ? "FLY TO A MOON" : "FLY TO A PLANET"); res.Add(b); if (busy) { b.Note("AN AUTOPILOT IS FLYING: STOP IT FIRST", cWarn); return; } if (ground && !(onMoon && MoonPilot.Tiny(World.Planet))) { b.Note("FROM AN ORBIT: FLY INTO ONE FIRST"); return; }
        void Ask(SkyBody m) { var d = m?.Def ?? World.Planet.Round.Planet; mTo = d.Name; mHigh = MoonPilot.Usual(d); mSay = MoonPilot.Look(v, m, mHigh, fd.Dv, mLong); }
        void New(SkyBody m) { mLong = (m?.Def ?? World.Planet.Round.Planet).NoGround; Ask(m); } // (round a giant a long orbit: a round one low down costs kilometres a second, and its moons are far out)
        if (mWant != null) { var m = moons.Concat(planets).FirstOrDefault(q => q.Def.Name == mWant); if (m != null || onMoon && mWant == World.Planet.Round.Planet.Name) New(m); else { tSay = TripPilot.Look(v, TripPilot.Find(mWant), fd.Dv); mSay = null; } mWant = null; } // (from the map: farther ones a trip)
        b.Row("SPHERE OF INFLUENCE YOU ARE IN", World.Planet.Name.ToUpperInvariant()); if (!Orrery.AtStar) b.Row("IT ENDS", $"{N0(Travel.Reach(World.Planet) / 1000)} KM OUT"); if (onMoon) b.Row("HOW FAR", FcKm(World.Planet.Round.GameKm * 1000)).Buttons(("WORK OUT THE WAY", false, () => New(null)));
        else
        {
            V3 r = v.ToWorld(v.CoM); foreach (var m in moons.Take(8)) { double d = (Orrery.Here().Out(r) - Orrery.Of(m).At).Len; b.Row(m.Def.Name.ToUpperInvariant() + (m.Def.IsMoon && m.Def.Shape == MoonShape.Rock ? " (A ROCK)" : ""), $"{N0(d / 1000)} KM, RADIUS {PlanetDef.Length(m.Def.GameRadius).ToUpperInvariant()}"); }
            for (int i = 0; i < Math.Min(8, moons.Count); i += 4) b.Buttons(moons.Skip(i).Take(4).Select(m => (m.Def.Name.ToUpperInvariant(), false, (Action)(() => New(m)))).ToArray());
            if (moons.Count > 0 && planets.Count > 0) b.Gap().Note("OR TO ANOTHER PLANET", cBlue); foreach (var m in planets.Where(q => !q.Def.Little)) b.Row(m.Def.Name.ToUpperInvariant(), $"{m.Def.Distance.ToString("0.00", IC)} AU, {(m.Def.Kind == PlanetKind.Gas ? "GAS GIANT" : m.Def.Look.ToString().ToUpperInvariant())}, R {PlanetDef.Length(m.Def.GameRadius).ToUpperInvariant()}");
            void Picks(List<SkyBody> l) { for (int i = 0; i < l.Count; i += 4) b.Buttons(l.Skip(i).Take(4).Select(m => (m.Def.Name.ToUpperInvariant(), false, (Action)(() => New(m)))).ToArray()); }
            Picks(planets.Where(q => !q.Def.Little).ToList()); var little = planets.Where(q => q.Def.Little).ToList(); if (little.Count > 0) { b.Gap().Note("OR TO A SMALL BODY", cBlue); foreach (var m in little) b.Row(m.Def.Name.ToUpperInvariant(), $"{m.Def.What.ToUpperInvariant()}, {m.Def.Distance.ToString("0.0", IC)} AU, R {PlanetDef.Length(m.Def.GameRadius).ToUpperInvariant()}"); Picks(little); }
        }
        // ---- farther: any body of the star system, by a trip of several flights (TripPilot)
        {
            var near = new HashSet<string>(moons.Concat(planets).Select(q => q.Def.Name)) { World.Planet.Name }; if (onMoon) near.Add(World.Planet.Round.Planet.Name);
            var far = TripPilot.System().Select(s => (s.planet, list: s.moons.Prepend(s.planet).Where(d => !near.Contains(d.Name)).ToList())).Where(s => s.list.Count > 0).ToList();
            if (far.Count > 0)
            {
                b.Gap().Note("FARTHER: A TRIP OF SEVERAL FLIGHTS", cBlue);
                foreach (var (pl, list) in far) { b.Note(list.Contains(pl) ? (list.Count > 1 ? pl.Name.ToUpperInvariant() + " AND ITS MOONS" : pl.Name.ToUpperInvariant()) : "ROUND " + pl.Name.ToUpperInvariant()); for (int i = 0; i < list.Count; i += 4) b.Buttons(list.Skip(i).Take(4).Select(d => (d.Name.ToUpperInvariant(), false, (Action)(() => { tSay = TripPilot.Look(v, d, fd.Dv); mSay = null; }))).ToArray()); }
            }
            if (tSay != null)
            {
                var t = new FcBox("TRIP TO " + tSay.To.ToUpperInvariant()); res.Insert(0, t); FcWrap(t, tSay.Ok ? "YES" : "NO: " + tSay.Why, tSay.Ok ? cGood : cBad); int n = 0;
                foreach (var l in tSay.Legs) t.Row($"{++n}. {(l.Back ? "BACK TO " : "TO ")}{l.To.ToUpperInvariant()}", l.Dv > 0 ? $"{(n == 1 ? "" : "ABOUT ")}{N0(l.Dv)} M/S" : "");
                if (tSay.Legs.Count > 0 && tSay.Dv > 0) t.Row("ALL OF IT", $"ABOUT {N0(tSay.Dv)} M/S").Row("THE SHIP HAS", $"{N0(tSay.Have)} M/S", tSay.Ok ? null : cBad).Note("THE FIRST FLIGHT IS WORKED OUT, THE OTHERS ESTIMATED;").Note("EACH IS WORKED OUT AGAIN WHEN IT STARTS.").Note($"IT SETS OFF WITH {TripPilot.Reserve * 100:0} % MORE THAN THAT IN HAND");
                if (tSay.Ok) t.Buttons(("FLY THERE", false, () => { Note(TripPilot.Start(v, TripPilot.Find(tSay.To), out string why) ? why : "Trip: " + why, 6); tSay = null; }), ("SOMEWHERE ELSE", false, () => tSay = null)); else t.Buttons(("SOMEWHERE ELSE", false, () => tSay = null));
            }
        }
        if (mSay == null) return; b = new FcBox("TO " + mTo.ToUpperInvariant()); if (onMoon != (mTo == World.Planet.Round?.Planet.Name) || !onMoon && !moons.Concat(planets).Any(m => m.Def.Name == mTo)) return;
        res.Insert(0, b); /* (the answer stands first: under the lists it was out of sight) */ FcWrap(b, mSay.Ok ? "YES" : "NO: " + mSay.Why, mSay.Ok ? cGood : cBad); if (mSay.Way is not { } w) { b.Buttons(("SOMEWHERE ELSE", false, () => mSay = null)); return; }
        b.Row("TO GET ON ITS WAY", $"{N0(w.Dv)} M/S").Row("TO STAY THERE", $"{N0(w.Brake)} M/S").Row("THE SHIP HAS", $"{N0(mSay.Have)} M/S", mSay.Ok ? null : cBad).Row("FIRST BURN IN", FlightData.Time(w.T)).Row("THERE IN", FlightData.Time(w.Arrive)); if (!onMoon && moons.Concat(planets).FirstOrDefault(q => q.Def.Name == mTo) is { } tiny && MoonPilot.Tiny(tiny.Def)) b.Row("IT STOPS BESIDE IT", $"{N0(mHigh)} M OFF").Note("TOO SMALL TO ORBIT: THE SHIP COMES TO REST AGAINST IT"); else b.Row("ITS ORBIT THERE", w.Apo > 0 ? $"{N0(mHigh / 1000)} TO {N0(w.Apo / 1000)} KM" : FcKm(mHigh) + " UP"); if (w.Apo > 0) b.Note(mLong ? "A LONG ONE: CHEAP TO GET INTO" : "A LONG ONE: A ROUND ONE COSTS MORE THAN IT HAS", mLong ? null : cWarn); if (!(moons.FirstOrDefault(q => q.Def.Name == mTo) is { } tm && MoonPilot.Tiny(tm.Def)) && (w.Apo == 0 || mLong)) b.Buttons((mLong ? "A ROUND ORBIT INSTEAD" : "A LONG ORBIT INSTEAD", false, () => { mLong = !mLong; Ask(moons.Concat(planets).FirstOrDefault(q => q.Def.Name == mTo)); })); if (w.Arrive > 86400 * 3) b.Note("TIME WARP (KEY .) GOES UP TO 1,000,000 X");
        if (mSay.Ok) b.Buttons(("FLY THERE", false, () => { var m = moons.Concat(planets).FirstOrDefault(q => q.Def.Name == mTo); Note(MoonPilot.Start(v, m, mHigh, out string why, mLong) ? why : "Flight: " + why, 6); mSay = null; }), ("SOMEWHERE ELSE", false, () => mSay = null)); else b.Buttons(("SOMEWHERE ELSE", false, () => mSay = null));
    }
    /// <summary>At a moon nothing can orbit: down onto it, to a stop beside it, away.</summary>
    static void FcTiny(FcBox b, Vessel v)
    {
        V3 r = Turning.ToGround(v.ToWorld(v.CoM)); if (v.Rock != null) { b.Note("YOU SIT IN THE MOON ITSELF: THE SEAT IS BUILT ON IT.").Note("SPACE LETS GO OF WHAT STANDS ON DECOUPLERS."); return; } b.Row("OVER ITS GROUND", $"{N0(Math.Max(0, r.Len - (World.Moon?.Far(r) ?? World.R)))} M").Row("AGAINST IT", $"{Turning.OverGround(v).Len.ToString("0.00", IC)} M/S").Row("ITS PULL", $"{World.Planet.Gravity.ToString("0.0000", IC)} M/S2").Note("TOO SMALL TO ORBIT: YOU STAND STILL BESIDE IT, OR ON IT.").Note($"{N0(Travel.Reach(World.Planet) / 1000)} KM OUT YOU ORBIT {(Travel.Parent?.Name ?? "NOTHING").ToUpperInvariant()} AGAIN.");
        void Do(Func<(bool, string)> f) { var (ok, why) = f(); Note(ok ? why : "Autopilot: " + why, 6); }
        b.Buttons(("TOUCH DOWN ON IT", false, () => Do(() => (MoonPilot.TouchDown(v, out string w), w))), ("STOP BESIDE IT", false, () => Do(() => (MoonPilot.StandOff(v, out string w), w))), ("FLY AWAY", false, () => Do(() => (MoonPilot.FlyAway(v, out string w), w))));
    }
    /// <summary>The autopilot that flies now: what it does, its last notes, the button that stops it.</summary>
    static void FcFlying(Vessel v, List<FcBox> res)
    {
        if (TripPilot.V == v && TripPilot.Trip is { } trip)
        {   // a trip of several flights: where it is in it; between flights (no autopilot flying) only this
            var t = new FcBox("TRIP TO " + trip.To.ToUpperInvariant()); res.Add(t); FcWrap(t, TripPilot.State, cWhite); int n = 0;
            foreach (var l in trip.Legs) { t.Row($"{++n}. {(l.Back ? "BACK TO " : "TO ")}{l.To.ToUpperInvariant()}", (n - 1 < TripPilot.At ? "DONE" : n - 1 == TripPilot.At ? "NOW" : $"ABOUT {N0(l.Dv)} M/S"), n - 1 == TripPilot.At ? cWhite : null); }
            if (MoonPilot.V != v && OrbitAutopilot.V != v) { FcWarpStop(t, v); return; }
        }
        if (DockAutopilot.V == v)
        {
            var d = new FcBox("DOCKING AUTOPILOT FLYING TO " + DockAutopilot.Target.Name.ToUpperInvariant()); res.Add(d); FcWrap(d, DockAutopilot.Step0 + (DockAutopilot.State.Length > 0 ? ": " + DockAutopilot.State : ""), cWhite); FcWarpStop(d, v); d.Gap().Note("ITS LAST NOTES");
            foreach (string l in (LaunchAutopilot.V == v ? LaunchAutopilot.Log : OrbitAutopilot.V == v ? OrbitAutopilot.Log : DockAutopilot.Log).TakeLast(4)) FcWrap(d, l.Trim()); return;
        }
        if (MoonPilot.V == v)
        {
            var b = new FcBox("FLYING TO " + MoonPilot.To.ToUpperInvariant()); res.Add(b); FcWrap(b, MoonPilot.State, cWhite); var burns = MoonPilot.Burns(); if (burns.Count > 0) { b.Gap().Note("ITS BURNS"); int bi = 0; foreach (var (what, inS, dv, done) in burns) { b.Note($"{++bi}. {what}", done ? null : cWhite); b.Row(done ? "DONE" : inS > 0 ? "IN " + FlightData.Time(inS) : "NOW", $"{dv:0} M/S"); } b.Note(TimeWarp.Driving ? "TIME GOES FASTER BY ITSELF UNTIL EACH BURN" : TimeWarp.Auto ? "YOU SET THE TIME WARP (. AND ,) FOR THIS FLIGHT" : "TIME WARP: . FASTER, , SLOWER"); } FcWarpStop(b, v); b.Gap().Note("ITS LAST NOTES"); foreach (string l in MoonPilot.Log.TakeLast(4)) FcWrap(b, l.Trim()); if (MoonPilot.Holding) { var t = new FcBox(World.Planet.Name.ToUpperInvariant()); res.Add(t); FcTiny(t, v); } return;
        }
        if (AirlessPilot.V == v)
        {
            var b = new FcBox("FLYING WITHOUT AIR"); res.Add(b); FcWrap(b, AirlessPilot.State, cWhite); FcWarpStop(b, v); b.Gap().Note("ITS LAST NOTES"); foreach (string l in AirlessPilot.Log.TakeLast(4)) FcWrap(b, l.Trim()); return;
        }
        if (CapsuleReturn.V == v)
        {
            var b = new FcBox("HOME UNDER PARACHUTES"); res.Add(b); FcWrap(b, CapsuleReturn.State, cWhite); FcWarpStop(b, v); b.Gap().Note("ITS LAST NOTES"); foreach (string l in CapsuleReturn.Log.TakeLast(4)) FcWrap(b, l.Trim()); return;
        }
        bool orb = OrbitAutopilot.V == v, lan = LandingAutopilot.V == v, up = LaunchAutopilot.V == v;
        if (orb || lan || up)
        {
            var b = new FcBox(orb ? "ORBIT AUTOPILOT FLYING" : lan ? "LANDING AUTOPILOT FLYING" : "LAUNCH AUTOPILOT FLYING"); res.Add(b); FcWrap(b, orb ? OrbitAutopilot.State : lan ? LandingAutopilot.State : LaunchAutopilot.State, cWhite);
            if (orb && OrbitAutopilot.ThenLand != null) b.Note("THEN IT LANDS", cGood); FcWarpStop(b, v);
            b.Gap().Note("ITS LAST NOTES"); foreach (string l in (orb ? OrbitAutopilot.Log : lan ? LandingAutopilot.Log : LaunchAutopilot.Log).TakeLast(4)) FcWrap(b, l.Trim()); return;
        }
        string bad = fcPage == FcDockPage ? DockAutopilot.Phase == DockAutopilot.Failed ? DockAutopilot.State : null : fcPage == FcLandPage && LandingAutopilot.Phase == LandingAutopilot.Failed && LandingAutopilot.Log.Count > 0 ? LandingAutopilot.State : OrbitAutopilot.Phase == OrbitAutopilot.Failed && OrbitAutopilot.Log.Count > 0 ? OrbitAutopilot.State : null;
        if (!string.IsNullOrEmpty(bad)) { var b = new FcBox("THE AUTOPILOT STOPPED"); res.Add(b); FcWrap(b, bad, cBad); }
    }

    static void FcWarpStop(FcBox b, Vessel v)
    {
        b.Row("TIME WARP (KEYS , AND .)", TimeWarp.Text ?? "OFF", TimeWarp.Level > 0 ? cWarn : null).Buttons(("SLOWER", false, TimeWarp.Slower), ("FASTER", false, TimeWarp.Faster), ("NORMAL SPEED", false, TimeWarp.Stop));
        b.Buttons(("STOP THE AUTOPILOT", true, () => { if (TripPilot.V == v) TripPilot.Abort(); if (MoonPilot.V == v) MoonPilot.Abort(); if (AirlessPilot.V == v) AirlessPilot.Abort(); if (CapsuleReturn.V == v) CapsuleReturn.Abort(); if (DockAutopilot.V == v) DockAutopilot.Abort(); if (OrbitAutopilot.V == v) OrbitAutopilot.Abort(); if (LandingAutopilot.V == v) LandingAutopilot.Abort(); if (LaunchAutopilot.V == v) LaunchAutopilot.Abort(); Note("Autopilot off: the controls are yours", 4); }));
    }

    // ---------- the landing page ----------
    static void FcPickPlace(V3 d) { lSpot = LandingSite.Find(OrbitPlan.Lat(d), OrbitPlan.Lon(d)); lHome = false; lShip = null; lAt = 0; lSay = null; }
    /// <summary>The home pad as the place (built on: not looked for a flat one round it).</summary>
    /// <summary>A named landing pad as the place (built on, as the home pad).</summary>
    static void FcPad(string name, V3 top, Vessel ship = null) { lSpot = LandingSite.AtPad(top, name.ToUpperInvariant() + " PAD"); lHome = true; lShip = ship; lAt = 0; lSay = null; }
    static void FcHome() { V3 h = LandingAutopilot.Home; lSpot = new LandingSite.Spot { Lat = OrbitPlan.Lat(h), Lon = OrbitPlan.Lon(h), Alt = h.Len - R, Top = h, Biome = "Home pad" }; lHome = true; lAt = 0; lSay = null; }
    static (int id, long at, CapsuleReturn.Verdict say)? lPod;
    static List<FcBox> FcLandBoxes(Vessel v, V3 r, bool ground)
    {
        if (World.Void) { var vr = new List<FcBox>(); FcFlying(v, vr); var nb = new FcBox(World.Rock ? World.Planet.Name.ToUpperInvariant() : "NOWHERE TO LAND"); vr.Add(nb); if (World.Rock) { if (MoonPilot.V == null) FcTiny(nb, v); } else nb.Note("THERE IS NO GROUND HERE"); return vr; }
        r = Turning.ToGround(r); var res = new List<FcBox>(); FcFlying(v, res); double? la = lSpot?.Lat / Deg, lo = lSpot?.Lon / Deg;
        var p = new FcBox("WHERE TO LAND (TYPE IT OR CLICK THE GLOBE)"); res.Add(p);
        FcField(p, "LATITUDE (NORTH +)", "lat", la is { } a0 ? a0.ToString("0.000", IC) : "-", s => { if (FcNumber(s, out double k)) FcPickPlace(OrbitPlan.Dir(Math.Clamp(k, -90, 90) * Deg, (lo ?? 0) * Deg)); else FcBadNumber(s); });
        FcField(p, "LONGITUDE (EAST +)", "lon", lo is { } o0 ? o0.ToString("0.000", IC) : "-", s => { if (FcNumber(s, out double k)) FcPickPlace(OrbitPlan.Dir((la ?? 0) * Deg, k * Deg)); else FcBadNumber(s); });
        var bs = new List<(string, bool, Action)>(); if (LandingAutopilot.HasPad) bs.Add(("HOME PAD", false, FcHome)); bs.Add(("UNDER THE SHIP", false, () => FcPickPlace(M.Nrm(r)))); p.Buttons(bs.ToArray());
        if (VesselPhysics.Get(v).Chutes.Count > 0 && !ground)
        {   // a pod with parachutes comes down without its engines
            var c = new FcBox("HOME IN THE POD, UNDER PARACHUTES"); res.Add(c); if (lPod is not { } o || o.id != v.Id || Environment.TickCount64 - o.at > 5000) lPod = o = (v.Id, Environment.TickCount64, CapsuleReturn.Look(v)); var h = o.say;
            if (!h.Ok) FcWrap(c, h.Why, cDim); else { c.Row("BRAKES IN", FlightData.Time(h.In)).Row("THE BURN", $"{N0(h.Dv)} M/S").Row("COMES DOWN ON", h.Ground.ToUpperInvariant()).Row("AT THE GROUND", $"{h.Speed.ToString("0.0", IC)} M/S").Note("LETS GO EVERYTHING BUT THE POD AFTER THE BURN"); if (!EngineGroups.Auto(v)) c.Buttons(("BRING US HOME", true, () => Note(CapsuleReturn.Start(v, out string why) ? why : "Home: " + why, 5))); }
        }
        if (LandingAutopilot.Pads.Count > 0)
        {   // the world's landing pads: each a button that picks it
            var lp = new FcBox("LANDING PADS (CLICK ONE)"); res.Add(lp); var pads = LandingAutopilot.Pads;
            foreach (var (pn, pt) in pads) lp.Row(pn.ToUpperInvariant(), $"{FcLatLon(pt)}, {FcKm(Math.Acos(Math.Clamp(M.Dot(M.Nrm(r), M.Nrm(pt)), -1, 1)) * R)} AWAY");
            for (int i = 0; i < pads.Count; i += 4) lp.Buttons(pads.Skip(i).Take(4).Select(q => (q.Name.ToUpperInvariant(), false, (Action)(() => FcPad(q.Name, q.Top)))).ToArray());
        }
        var ships = Vessels.All.Where(s => s != v && s.Count > 0 && LandingAutopilot.PadOn(s) != null).Take(8).ToList();
        if (ships.Count > 0)
        {   // pads on vessels (a ship's deck): followed as they move
            var sp = new FcBox("PADS ON VESSELS (CLICK ONE: IT FOLLOWS IT)"); res.Add(sp);
            foreach (var s in ships) { V3 t0 = Turning.ToGround(s.ToWorld(LandingAutopilot.PadOn(s).Value)); sp.Row(s.Name.ToUpperInvariant(), $"{FcLatLon(t0)}, {FcKm(Math.Acos(Math.Clamp(M.Dot(M.Nrm(r), M.Nrm(t0)), -1, 1)) * R)} AWAY, {Turning.OverGround(s).Len:0.0} M/S"); }
            for (int i = 0; i < ships.Count; i += 4) sp.Buttons(ships.Skip(i).Take(4).Select(s => (s.Name.ToUpperInvariant(), false, (Action)(() => FcPad(s.Name, s.ToWorld(LandingAutopilot.PadOn(s).Value), s)))).ToArray());
        }
        if (lSpot is { } t)
        {
            p.Row("GROUND", t.Biome).Row("HEIGHT", $"{N0(t.Alt)} M"); if (t.Ok && !lHome) p.Row("FLAT PLACE FOUND", t.Moved < 1 ? "RIGHT THERE" : $"{t.Moved:0} M FROM THERE", cGood); p.Row("FROM THE SHIP", FcKm(Math.Acos(Math.Clamp(M.Dot(M.Nrm(r), M.Nrm(t.Top)), -1, 1)) * R));
        }
        var a = new FcBox("CAN IT LAND THERE?"); res.Add(a); bool busy = EngineGroups.Auto(v);
        if (lSpot == null) a.Note("PICK A PLACE FIRST");
        else if (lSay is { } q)
        {
            FcWrap(a, q.Ok ? "YES" : "NO: " + q.Why, q.Ok ? cGood : cBad);
            if (q.Goal is { Hold: > 0 } gh) { a.Row("FIRST WAITS IN ITS ORBIT", FlightData.Time(gh.Hold)).Note("TILL THE GROUND HAS TURNED THE PLACE UNDER IT"); }
            if (q.Orbit is { Plan: { } })
            {
                a.Row("TURNS ITS ORBIT BY", FcDeg(q.Turn)).Row("TO PASS OVER THE PLACE", $"{N0(Math.Max(0, q.Dv - q.DownDv))} M/S").Row("THE WAY DOWN, ABOUT", $"{N0(q.DownDv)} M/S").Row("THE SHIP HAS", $"{N0(q.Have)} M/S", q.Have < q.Dv ? cBad : null).Row("LEFT AFTER", $"{N0(Math.Max(0, q.Left))} M/S, {FcT(Math.Max(0, q.LeftKg))}");
                if (q.Twr > 0) a.Row("THRUST TO WEIGHT AT TOUCHDOWN", q.Twr.ToString("0.00", IC), q.Twr < 1.3 ? cBad : null); a.Row("READY TO COME DOWN IN", FlightData.Time(q.Orbit.Time + (q.Goal?.Hold ?? 0)));
            }
            if (q.Ok && !busy) a.Buttons(("LAND THERE", true, () => { Note(OrbitAutopilot.Start(v, q.Goal, out string why, lSpot.Top, ship: lShip) ? why : OrbitAutopilot.V == null && (LandingAutopilot.V == v || AirlessPilot.V == v) ? "Landing autopilot on" : "Landing: " + why, 5); }));
            else if (busy) a.Note("AN AUTOPILOT IS FLYING: STOP IT FIRST", cWarn);
        }
        var k2 = new FcBox("ON THE GLOBE"); res.Add(k2); k2.Note("GREEN LINE: THE WAY DOWN", cGood).Note("YELLOW: THE ORBIT THAT PASSES OVER IT", cWarn).Note("BLUE: YOUR ORBIT NOW", cBlue).Gap().Note("IT LOOKS FOR DRY, FLAT GROUND WITHOUT TREES").Note($"WITHIN {LandingSite.Reach:0} M OF THE PLACE YOU PICK.").Note("PLACES UNDER YOUR ORBIT COST THE LEAST.");
        return res;
    }
}
