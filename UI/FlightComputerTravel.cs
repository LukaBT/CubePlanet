using System.Globalization;

namespace CubePlanet;

/// <summary>
/// The flight computer's Travel page (VESSELS.md section 75), beside the globe: to a moon, a planet or any other body of the star system. On top stands what matters now: the flight being flown
/// and its burns, or the answer to the last click (whether the ship can get there, what it costs, and the button that flies it; or why not, and what to do about it). A click always gets an
/// answer, up there, where one sees it. Below: the places to fly to.
/// </summary>
public static partial class UI
{
    static MoonPilot.Verdict mSay; static string mTo; static double mHigh; static bool mLong; static TripPilot.Plan tSay; static string mNo;
    /// <summary>The travel page asked to work out the way to a body (as the map's FLY THERE does).</summary>
    public static void FcWant(string name) { if (!fcOpen) ToggleFlightComputer(); FcGo(FcTravelPage); FcAskWay(name); }
    /// <summary>Asked for: worked out as soon as it can be (another flight stopped, the ship in an orbit). The page goes up to where the answer will stand.</summary>
    static void FcAskWay(string name) { mWant = name; mSay = null; tSay = null; mNo = null; mLong = false; fcScroll = 0; }
    static void FcForget() { mWant = null; mSay = null; tSay = null; mNo = null; }

    /// <summary>Tests: a body clicked on the travel page: the title of the box that then stands on top, how many buttons' boxes follow, and whether the way is still to be worked out.</summary>
    internal static (string top, int boxes, bool waits, bool yes) FcClicked(Vessel v, string name)
    {
        fd = FlightData.Make(v, (Pilot.PX, Pilot.PY, Pilot.PZ), true); fcScroll = 50; if (name != null) FcAskWay(name); int page = fcPage; fcPage = FcTravelPage; var l = Turning.Stars(() => FcTravelBoxes(v, v.ToWorld(v.CoM), OrbitAutopilot.OnGround(v))); fcPage = page; var res = (l.Count > 0 ? l[0].Title : "", l.Count, mWant != null, mSay is { Ok: true } && fcScroll == 0); if (name == null) FcForget(); return res;
    }
    /// <summary>The bodies one can fly straight to from here: the moons round this planet and the other planets (on a moon: null, back round its planet).</summary>
    static SkyBody FcNear(string name) => (Orrery.AtStar ? Enumerable.Empty<SkyBody>() : Travel.Moons).Concat(Travel.Planets).FirstOrDefault(q => q.Def.Name == name);
    static bool FcBack(string name) => World.Planet.IsMoon && World.Planet.Round.Planet.Name == name;
    static void FcLook(Vessel v, string name)
    {
        mNo = null; mSay = null; tSay = null; var m = FcNear(name); bool back = FcBack(name); mTo = name;
        if (m == null && !back) { tSay = TripPilot.Look(v, TripPilot.Find(name), fd.Dv); return; } // (farther: a trip of several flights)
        var d = m?.Def ?? World.Planet.Round.Planet; if (d.NoGround) mLong = true; mHigh = MoonPilot.Usual(d); mSay = MoonPilot.Look(v, m, mHigh, fd.Dv, mLong); // (round a giant a long orbit: a round one low down costs kilometres a second)
    }

    static List<FcBox> FcTravelBoxes(Vessel v, V3 r, bool ground)
    {
        var res = new List<FcBox>(); bool busy = EngineGroups.Auto(v), tiny = MoonPilot.Tiny(World.Planet), stuck = ground && !tiny;
        if (mWant is { } name)
        {   // clicked: worked out now, or what stands in the way
            string up = name.ToUpperInvariant(); var w = new FcBox("TO " + up); if (name == World.Planet.Name) { FcWrap(w, "You are there already", cWarn); w.Buttons(("OK", false, FcForget)); res.Add(w); }
            else if (busy && !MoonPilot.Holding) { FcWrap(w, $"Not yet: an autopilot is flying this ship{(MoonPilot.V == v ? " to " + MoonPilot.To : "")}. Stop it first.", cWarn); w.Buttons(("STOP IT, WORK OUT THE WAY TO " + up, true, () => FcStop(v)), ("LEAVE IT", false, FcForget)); res.Add(w); }
            else if (stuck) { FcWrap(w, "Not yet: the ship is on the ground. A flight starts from an orbit: launch into one, then the way is worked out here by itself.", cWarn); w.Buttons(("LAUNCH INTO AN ORBIT", false, () => FcGo(FcOrbitPage)), ("LEAVE IT", false, FcForget)); res.Add(w); }
            else { FcLook(v, name); mWant = null; }
        }
        FcFlying(v, res); if (busy && !MoonPilot.Holding) return res;
        if (mSay != null) res.Add(FcAnswer(v)); if (tSay != null) res.Add(FcTripAnswer(v));
        if (tiny && !MoonPilot.Holding) { var t = new FcBox(World.Planet.Name.ToUpperInvariant()); res.Add(t); FcTiny(t, v); } FcPlaces(v, res); return res;
    }

    /// <summary>The answer for one flight.</summary>
    static FcBox FcAnswer(Vessel v)
    {
        var b = new FcBox("TO " + mTo.ToUpperInvariant()); if (mNo != null) FcWrap(b, "It did not set off: " + mNo, cBad); else FcWrap(b, mSay.Ok ? "Yes, it can fly there" : "No: " + mSay.Why, mSay.Ok ? cGood : cBad); var d = FcNear(mTo)?.Def ?? World.Planet.Round?.Planet; bool tiny = d != null && MoonPilot.Tiny(d);
        if (mSay.Way is { } w)
        {
            b.Gap().Note("ITS BURNS").Row($"1. LEAVE {World.Planet.Name.ToUpperInvariant()}, IN {FlightData.Time(w.T)}", $"{N0(w.Dv)} M/S").Row($"2. {(tiny ? "STOP BESIDE IT" : "INTO AN ORBIT THERE")}, IN {FlightData.Time(w.Arrive)}", $"{N0(w.Brake)} M/S").Gap();
            b.Row("THE SHIP HAS", $"{N0(mSay.Have)} M/S", mSay.Ok ? null : cBad).Row(tiny ? "IT STOPS" : "ITS ORBIT THERE", tiny ? $"{N0(mHigh)} M OFF" : w.Apo > 0 ? $"{N0(mHigh / 1000)} TO {N0(w.Apo / 1000)} KM UP" : FcKm(mHigh) + " UP");
            if (w.Apo > 0 && !mLong) b.Note("A LONG ORBIT: A ROUND ONE COSTS MORE THAN IT HAS", cWarn);
        }
        var bs = new List<(string, bool, Action)>(); if (mSay.Ok) bs.Add(("FLY THERE", false, () => { if (MoonPilot.Start(v, FcNear(mTo), mHigh, out string why, mLong)) { Note(why, 6); FcForget(); fcScroll = 0; } else mNo = why; }));
        if (mSay.Way is { } o && !tiny && (o.Apo == 0 || mLong)) bs.Add((mLong ? "ROUND ORBIT INSTEAD" : "LONG ORBIT INSTEAD", false, () => { bool l = !mLong; mLong = l; var m = FcNear(mTo); mSay = MoonPilot.Look(v, m, mHigh, fd.Dv, l); mNo = null; }));
        bs.Add((mSay.Ok && mNo == null ? "NO" : "WORK IT OUT AGAIN", false, () => { string n = mTo; bool again = !mSay.Ok || mNo != null; FcForget(); if (again) FcAskWay(n); })); return b.Buttons(bs.ToArray());
    }
    /// <summary>The answer for a trip of several flights.</summary>
    static FcBox FcTripAnswer(Vessel v)
    {
        var t = new FcBox("TRIP TO " + tSay.To.ToUpperInvariant()); if (mNo != null) FcWrap(t, "It did not set off: " + mNo, cBad); else FcWrap(t, tSay.Ok ? "Yes, it can fly there" : "No: " + tSay.Why, tSay.Ok ? cGood : cBad); int n = 0;
        foreach (var l in tSay.Legs) t.Row($"{++n}. {(l.Back ? "BACK TO " : "TO ")}{l.To.ToUpperInvariant()}", l.Dv > 0 ? $"{(n == 1 ? "" : "ABOUT ")}{N0(l.Dv)} M/S" : "");
        if (tSay.Legs.Count > 0 && tSay.Dv > 0) t.Row("ALL OF IT", $"ABOUT {N0(tSay.Dv)} M/S").Row("THE SHIP HAS", $"{N0(tSay.Have)} M/S", tSay.Ok ? null : cBad).Note($"IT SETS OFF WITH {TripPilot.Reserve * 100:0} % MORE THAN THAT IN HAND");
        string to = tSay.To; void Again() { FcForget(); FcAskWay(to); }
        return tSay.Ok && mNo == null ? t.Buttons(("FLY THERE", false, () => { if (TripPilot.Start(v, TripPilot.Find(to), out string why)) { Note(why, 6); FcForget(); fcScroll = 0; } else mNo = why; }), ("NO", false, FcForget)) : t.Buttons(("WORK IT OUT AGAIN", false, Again), ("LEAVE IT", false, FcForget));
    }

    /// <summary>The places to fly to, a button each: near ones, the other planets, small bodies, and what only a trip of several flights reaches.</summary>
    static void FcPlaces(Vessel v, List<FcBox> res)
    {
        bool onMoon = World.Planet.IsMoon; var moons = Orrery.AtStar ? new List<SkyBody>() : Travel.Moons.ToList(); var planets = Travel.Planets.ToList(); V3 r = v.ToWorld(v.CoM);
        void Place(FcBox b, string name, string far) => b.Draw(1.3, (x, y, w) =>
        {
            string t = name.ToUpperInvariant(); bool hot = In(x - 2 * fs, y - 1.5 * fs, w + 4 * fs, 12 * fs); if (FcPress == t) { mx = x + 4; my = y + 2; clicked = true; hot = true; FcPress = null; } bool on = mTo == name && (mSay != null || tSay != null) || mWant == name;
            Rect(x - 2 * fs, y - 1.5 * fs, w + 4 * fs, 12 * fs, cBlue.R, cBlue.G, cBlue.B, on ? .3f : hot ? .2f : .07f); Text(t, x + 2 * fs, y, fs, cWhite.R, cWhite.G, cWhite.B); Text(far, x + w - TextW(far, fs), y, fs, cDim.R, cDim.G, cDim.B); if (hot && clicked) { clicked = false; FcAskWay(name); }
        });
        string Size(PlanetDef d) => "R " + PlanetDef.Length(d.GameRadius).ToUpperInvariant(); string Kind(PlanetDef d) => d.Kind == PlanetKind.Gas ? "GAS GIANT" : d.Look.ToString().ToUpperInvariant();
        if (onMoon) { var b = new FcBox("BACK"); res.Add(b); Place(b, World.Planet.Round.Planet.Name, $"{N0(World.Planet.Round.GameKm)} KM"); }
        if (moons.Count > 0) { var b = new FcBox(moons.Count > 1 ? "MOONS (CLICK ONE)" : "THE MOON (CLICK IT)"); res.Add(b); foreach (var m in moons) Place(b, m.Def.Name, $"{N0((Orrery.Here().Out(r) - Orrery.Of(m).At).Len / 1000)} KM, {(m.Def.IsMoon && m.Def.Shape == MoonShape.Rock ? "A ROCK, " : "")}{Size(m.Def)}"); }
        var big = planets.Where(q => !q.Def.Little).ToList(); var little = planets.Where(q => q.Def.Little).ToList();
        if (big.Count > 0) { var b = new FcBox("PLANETS (CLICK ONE)"); res.Add(b); foreach (var m in big) Place(b, m.Def.Name, $"{m.Def.Distance.ToString("0.00", IC)} AU, {Kind(m.Def)}, {Size(m.Def)}"); }
        if (little.Count > 0) { var b = new FcBox("SMALL BODIES"); res.Add(b); foreach (var m in little) Place(b, m.Def.Name, $"{m.Def.What.ToUpperInvariant()}, {m.Def.Distance.ToString("0.0", IC)} AU, {Size(m.Def)}"); }
        var near = new HashSet<string>(moons.Concat(planets).Select(q => q.Def.Name)) { World.Planet.Name }; if (onMoon) near.Add(World.Planet.Round.Planet.Name);
        var far = TripPilot.System().Select(s => (s.planet, list: s.moons.Prepend(s.planet).Where(d => !near.Contains(d.Name)).ToList())).Where(s => s.list.Count > 0).ToList(); if (far.Count == 0) return;
        var f = new FcBox("FARTHER: A TRIP OF SEVERAL FLIGHTS"); res.Add(f); foreach (var (pl, list) in far) { f.Note(list.Contains(pl) ? pl.Name.ToUpperInvariant() + (list.Count > 1 ? " AND ITS MOONS" : "") : "ROUND " + pl.Name.ToUpperInvariant(), cBlue); for (int i = 0; i < list.Count; i += 4) f.Buttons(list.Skip(i).Take(4).Select(d => (d.Name.ToUpperInvariant(), false, (Action)(() => FcAskWay(d.Name)))).ToArray()); }
    }

    /// <summary>At a moon nothing can orbit: down onto it, to a stop beside it, away.</summary>
    static void FcTiny(FcBox b, Vessel v)
    {
        V3 r = Turning.ToGround(v.ToWorld(v.CoM)); if (v.Rock != null) { b.Note("YOU SIT IN THE MOON ITSELF: THE SEAT IS BUILT ON IT.").Note("SPACE LETS GO OF WHAT STANDS ON DECOUPLERS."); return; } b.Row("OVER ITS GROUND", $"{N0(Math.Max(0, r.Len - (World.Moon?.Far(r) ?? World.R)))} M").Row("AGAINST IT", $"{Turning.OverGround(v).Len.ToString("0.00", IC)} M/S").Row("ITS PULL", $"{World.Planet.Gravity.ToString("0.0000", IC)} M/S2").Note("TOO SMALL TO ORBIT: YOU STAND STILL BESIDE IT, OR ON IT.").Note($"{N0(Travel.Reach(World.Planet) / 1000)} KM OUT YOU ORBIT {(Travel.Parent?.Name ?? "NOTHING").ToUpperInvariant()} AGAIN.");
        void Do(Func<(bool, string)> f) { var (ok, why) = f(); Note(ok ? why : "Autopilot: " + why, 6); }
        b.Buttons(("TOUCH DOWN ON IT", false, () => Do(() => (MoonPilot.TouchDown(v, out string w), w))), ("STOP BESIDE IT", false, () => Do(() => (MoonPilot.StandOff(v, out string w), w))), ("FLY AWAY", false, () => Do(() => (MoonPilot.FlyAway(v, out string w), w))));
    }

    /// <summary>The way flown, or the one just worked out, as places round this body in the stars' view: from its first burn till it is out of this body's sphere, at the moon it goes to, or
    /// (coming back) at its lowest point. Null: none.</summary>
    static List<V3> FcWayPath(out double burnFrom)
    {
        burnFrom = 0; var w = MoonPilot.V != null ? MoonPilot.Phase is MoonPilot.Wait or MoonPilot.Burning ? MoonPilot.Plan : null : mSay is { Way: { } sw } ? sw : null; if (w == null || PlanetBody.Mu <= 0) return null;
        var l = new List<V3>(); double fly = w.Arrive - w.T, reach = Travel.Reach(World.Planet) * 1.01; if (fly <= 0) return null; for (int i = 0; i <= 240; i++) { double q = i / 240.0, t = fly * q * q * (3 - 2 * q); V3 p = Kepler.Propagate(w.R1, w.V1, PlanetBody.Mu, t).r; l.Add(p); if (p.Len > reach) break; } return l;
    }
    static void FcOverWay(V3 r, V3 vel, OrbitPlan.Elements el)
    {
        double lw = 1.6 * S; if (!OrbitAutopilot.OnGround(Pilot.V)) GPath(el.Ecc < 1 ? GOrbit(r, vel) : GAway(r, vel), lw, cBlue, .95);
        foreach (var m in Travel.Moons) { var f = Orrery.Of(m); var here = Orrery.Here(); V3 mr = here.In(f.At), mv = here.In(f.Vel); GPath(GOrbit(mr, mv), S, cDim, .4); GDot(mr, Orrery.AtStar ? 3 * fs : 2 * fs, cDim, m.Def.Name.ToUpperInvariant()); }
        if (FcWayPath(out _) is { Count: > 1 } way) { GPath(way, lw, cWarn, .95); GDot(way[0], 3.5 * fs, cBad, "BURN 1", true); if (Travel.Moons.Any() && !World.Planet.IsMoon && way[^1].Len < Travel.Reach(World.Planet)) GDot(way[^1], 3.5 * fs, cBad, "BURN 2", true); }
        else if (MoonPilot.V == Pilot.V && MoonPilot.Phase == MoonPilot.Arriving && el.Ecc < 1.0e9 && el.Peri > R) { V3 nd = M.Cross(new V3(0, 1, 0), el.Normal); nd = nd.Len > 1e-9 ? M.Nrm(nd) : new V3(0, 0, 1); GDot(M.Rot(nd, el.Normal, el.ArgPeri) * el.Peri, 3.5 * fs, cBad, "BURN 2", true); }
        GDot(r, 3.5 * fs, cWhite, fd.Name.ToUpperInvariant());
    }
}
