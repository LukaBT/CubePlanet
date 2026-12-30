namespace CubePlanet;

/// <summary>
/// The map's MISSION panel (VESSELS.md section 79), for the ship one sits in: where to, and how. Five things to do (another world, a ship to dock with, land, another orbit, burns of one's own), each asked
/// for in the same way: a target, from the list or clicked on the map; one answer, yes with what it costs or no with the reason; one wide button that flies it. What stands behind the answer folds out.
/// While an autopilot flies, the panel is what it does and the button that stops it.
/// </summary>
public static partial class UI
{
    const int MsMenu = 0, MsWorld = 1, MsDock = 2, MsLand = 3, MsOrbit = 4, MsBurns = 5;
    static int mPage; static bool mAbout; static string msSeen = "";
    // another world: asked for, the answer, what it says if it would not set off
    static string mWant, mTo, mNo; static MoonPilot.Verdict mSay; static TripPilot.Plan tSay; static double mHigh; static bool mLong;
    // the orbit wanted: km, degrees (null: as it is)
    static double wPeri, wApo; static double? wInc, wNode; static bool wSet; static Vessel wV; static OrbitAutopilot.Verdict oSay; static OrbitPlan.Plan oPlan; static long oAt;
    // the place to land, or the vessel whose pad it is
    static LandingSite.Spot lSpot; static LandingSite.Verdict lSay; static long lAt; static bool lHome; static Vessel lShip; static (int id, long at, CapsuleReturn.Verdict say)? lPod;
    // the vessel to dock with
    static Vessel dPick; static (int x, int y, int z)? dPort; static DockAutopilot.Verdict dSay; static MeetPlan.Way dWay; static Task<MeetPlan.Way> dJob; static Vessel dJobFor; static long dAt, dJobAt; static bool dAll, dFound;

    /// <summary>The ship a mission is for: the one one sits in, if it has engines that take it off the ground, at the star the map shows.</summary>
    static Vessel MsShip => !startScreen && mStar == mHome && Pilot.Seated && (Spaceship(Pilot.V) || PlacePilot.Moves(Pilot.V)) ? Pilot.V : null;
    /// <summary>Is it for the way round the body and to others: with engines that push without air (a jet's don't) and a pod that looks up, or up there already? (Else it goes from place to place there.)</summary>
    internal static bool Spaceship(Vessel v) => !(Pilot.V == v && Pilot.Helm) && VesselPhysics.Get(v).Main.Any(e => !e.D.AirBreathing) || BurnPlan.Can(v) && !Low(v);
    /// <summary>Does it only fly about over the ground: in the air (or as low as that) and far slower than what goes round the body?</summary>
    internal static bool Low(Vessel v) { double r = v.ToWorld(v.CoM).Len; return r - R < Math.Max(LaunchAutopilot.AirTop, 5000) && (PlanetBody.Mu <= 0 || Turning.OverGround(v).Len < .4 * Math.Sqrt(PlanetBody.Mu / r)); }
    // the way to a place on this body, by whatever moves the ship (PlacePilot)
    static PlacePilot.Plan pPlan; static V3 pFor;
    static bool MsByPlace(Vessel v, bool ground) => ground || !Spaceship(v) || Low(v) && PlacePilot.Flies(v);
    static bool MsShown => !sfOpen && !mAbout && MsShip != null;
    static void MsGo(int page) { mPage = page; mAbout = false; sfOpen = false; fcScroll = 0; fcTyping = null; fcAsk = null; if (page != MsBurns) bSel = null; MsView(); }
    /// <summary>One step back: from an answer to the list, from there to the five.</summary>
    static void MsBack() { if (mPage == MsWorld && (mTo != null || mWant != null)) MsForget(); else if (mPage == MsDock && dPick != null) MsChoose(null); else if (mPage == MsLand && lSpot != null) { lSpot = null; lSay = null; lShip = null; } else { MsGo(MsMenu); return; } fcScroll = 0; MsView(); }
    static void MsForget() { mWant = mTo = mNo = null; mSay = null; tSay = null; }
    static void MsChoose(Vessel o) { dPick = o; dPort = null; dSay = null; dWay = null; dFound = false; dAt = 0; }
    /// <summary>A world asked for: worked out as soon as it can be (another flight stopped, the ship in an orbit).</summary>
    static void MsAsk(string name) { MsForget(); mWant = name; mLong = false; if (mPage != MsWorld || mAbout) MsGo(MsWorld); fcScroll = 0; MsView(); }
    /// <summary>The map moves to what the page is about: the ship's orbit, the ground, the way to the target.</summary>
    static void MsView()
    {
        if (HereBody() is not { } h || MsShip is not { } v) return; double k = World.Planet.Scale / 1000, own = h.RadiusKm * 3.6; var (r, w) = BurnPlan.Now(v); if (!v.Asleep && PlanetBody.Mu > 0) { var s = Kepler.Shape(r, w, PlanetBody.Mu); own = Math.Max(own, (s.e < 1 && s.apo < Travel.Reach(World.Planet) ? s.apo : r.Len * 1.4) * k * 3.2); }
        string to = mPage == MsWorld ? mWant ?? mTo : null; var t = to == null ? null : MsBody(to); if (mPage == MsLand) own = h.RadiusKm * (Spaceship(v) ? 3.2 : 1.6);
        if (mBody != h && (t == null || t.Planet == h || h.Planet == t)) GoBody(h, false); if (mPage == MsDock && dPick is { Count: > 0 } o && !OrbitAutopilot.OnGround(o)) own = Math.Max(own, o.ToWorld(o.CoM).Len * k * 3.2);
        if (t == null) { mWantDist = own; V3 u = M.Nrm(r), n = M.Cross(r, w); if (mPage == MsLand || n.Len < 1) MsFace(u); else { V3 s0 = Orrery.ToStar(new V3()); n = M.Nrm(n); if ((Orrery.ToStar(n * R) - s0).Y < 0) n = n * -1; MsFace(M.Nrm(u * .72 + n * .7)); /* (an orbit from over it, a little to its pole's side: edge on it is a line) */ } }
        else if (t.Planet == h) { mWantDist = t.Def.Round.Km * 3.4; mWantPitch = .75; } else if (h.Planet == t) { GoBody(t, false); mWantDist = h.Def.Round.Km * 3.4; mWantPitch = .75; } else { GoBody(null, false); mWantDist = Math.Max((t.Planet ?? t).Def.Distance, (h.Planet ?? h).Def.Distance) * AUkm * 3.2; mWantPitch = .75; }
    }
    static MapBody MsBody(string name) => mSystem.SelectMany(b => b.Moons.Prepend(b)).FirstOrDefault(b => b.Def.Name == name);
    /// <summary>The map turned so that a place of the ground (the world's axes) is in its middle.</summary>
    static void MsFace(V3 up) { if (mFlatOn && fBody == mHere) FlatGo(M.Nrm(Turning.ToGround(up))); V3 d = M.Nrm(Orrery.ToStar(up * R) - Orrery.ToStar(new V3())); mWantYaw = Math.Atan2(d.X, d.Z); mWantPitch = Math.Asin(Math.Clamp(d.Y, -.99, .99)); mStick = null; }

    // ---------- the panel
    static List<FcBox> MsBoxes(Vessel v)
    {
        long now = Environment.TickCount64; if (fd == null || fcV != v || now >= fcAt) { fcV = v; fcAt = now + 250; fd = FlightData.Make(v, (Pilot.PX, Pilot.PY, Pilot.PZ), true); }
        if (wV != v) { wV = v; wSet = false; lSpot = null; lShip = null; lSay = null; pPlan = null; oSay = null; dPick = null; dSay = null; dPort = null; MsForget(); }
        if (mPage == MsBurns && BurnShip == v && v.Burns != null) { if (bSel == null || !v.Burns.Contains(bSel)) bSel = v.Burns[0]; return BurnBoxes(v); } // (these are in the world's axes, all the rest in the stars')
        return Turning.Stars(() => MsPages(v, now));
    }
    static List<FcBox> MsPages(Vessel v, long now)
    {
        var res = new List<FcBox>(); V3 r = v.ToWorld(v.CoM); bool ground = OrbitAutopilot.OnGround(v); MsHead(v, r, ground, res); if (MsFlying(v, res)) return res; MsFailed(res);
        switch (mPage)
        {
            case MsWorld: MsWorlds(v, r, ground, res); break; case MsDock: MsDocking(v, r, ground, now, res); break; case MsLand: MsLanding(v, r, ground, now, res); break; case MsOrbit: MsOrbiting(v, r, ground, now, res); break;
            case MsBurns: MsOwn(v, res); break; default: MsStart(v, ground, res); break;
        }
        return res;
    }
    static string MsHow(Vessel v, V3 r, bool ground)
    {
        string p = World.Planet.Name.ToUpperInvariant(); if (ground) return OrbitAutopilot.Afloat(v) ? $"ON THE WATER OF {p}" : $"ON THE GROUND OF {p}"; var e = OrbitPlan.Of(r, v.Vel); return e.Ecc >= 1 ? $"LEAVING {p}" : e.PeriAlt < LaunchAutopilot.AirTop ? r.Len - R < LaunchAutopilot.AirTop ? $"FLYING OVER {p}" : $"ON ITS WAY DOWN TO {p}" : $"IN ORBIT ROUND {p}";
    }
    static void MsHead(Vessel v, V3 r, bool ground, List<FcBox> res)
    {
        var b = new FcBox(fd.Name.ToUpperInvariant()); res.Add(b); b.Note(MsHow(v, r, ground), cWhite); if (!Spaceship(v)) { if (!ground) b.Row("HEIGHT", HudKm(r.Len - R)); return; } var e = OrbitPlan.Of(r, v.Vel);
        if (!ground) b.Row("LOWEST AND HIGHEST", $"{HudKm(e.PeriAlt)} / {(e.Ecc < 1 ? HudKm(e.ApoAlt) : "AWAY")}", e.PeriAlt < LaunchAutopilot.AirTop ? cWarn : null); b.Row("DELTA-V LEFT", $"{N0(fd.Dv)} M/S");
    }
    /// <summary>The five, those that make sense now first.</summary>
    static void MsStart(Vessel v, bool ground, List<FcBox> res)
    {
        if (!Spaceship(v)) { new List<FcBox> { new("WHERE TO?") }.ForEach(q => { res.Add(q); q.Big("GO TO A PLACE", $"ANYWHERE ON {World.Planet.Name.ToUpperInvariant()}", () => MsGo(MsLand)).Note("OR PRESS P: DOWN RIGHT HERE"); }); return; }
        if (MoonPilot.Tiny(World.Planet)) { var tb = new FcBox(World.Planet.Name.ToUpperInvariant()); res.Add(tb); FcTiny(tb, v); }
        if (!MsByPlace(v, ground) && !World.Void && OrbitRescue.Of(v) != OrbitRescue.Trouble.None) { var rb = new FcBox("NOT IN AN ORBIT"); if (MsRescue(rb, v)) res.Add(rb); }
        var b = new FcBox("WHERE TO?"); res.Add(b); bool orbit = !MoonPilot.Tiny(World.Planet) && !World.Void;
        if (ground && orbit) b.Big("LAUNCH INTO AN ORBIT", Weather.Any && WeatherWork.Near(v.ToWorld(v.CoM)) is var lw && (lw.Storm > .3 || lw.Wind.Len * lw.Gust > 14) ? $"{Weather.Name(lw)}, GUSTS OF {lw.Wind.Len * lw.Gust:0} M/S: BETTER WAIT" : "THE AUTOPILOT CLIMBS FROM HERE", () => MsGo(MsOrbit)); if (ground && PlacePilot.Moves(v)) b.Big("GO TO A PLACE", $"ANYWHERE ON {World.Planet.Name.ToUpperInvariant()}", () => MsGo(MsLand));
        b.Big("ANOTHER WORLD", "A MOON, A PLANET, OR HOME AGAIN", () => MsGo(MsWorld)); if (FcDockList(v).Count > 0) b.Big("DOCK WITH A SHIP", "FLY TO A STATION AND DOCK THERE", () => MsGo(MsDock)); if (!ground && !World.Planet.NoGround && !World.Rock) b.Big(MsByPlace(v, ground) ? "GO TO A PLACE" : "LAND", $"PICK A PLACE ON {World.Planet.Name.ToUpperInvariant()}", () => MsGo(MsLand));
        if (!ground && !MoonPilot.Tiny(World.Planet)) { b.Big("ANOTHER ORBIT", "HIGHER, LOWER, ROUNDER, TILTED", () => MsGo(MsOrbit)); b.Big(v.Burns is { Count: > 0 } q ? $"MY OWN BURNS ({q.Count})" : "MY OWN BURNS", "PLAN BY HAND WHERE IT BURNS", () => MsGo(MsBurns)); }
        b.Note(ground ? "OR CLICK A WORLD OR SHIP ON THE MAP" : "OR CLICK IT ON THE MAP: A WORLD, A SHIP,").Note(ground ? "" : "YOUR GREEN PATH TO BURN THERE");
    }
    static FcBox MsTitle(List<FcBox> res, string title) { var b = new FcBox(title.Length > 34 ? title[..34] : title) { Back = MsBack }; res.Add(b); return b; }
    static string Cost(double need, double have) => $"uses {N0(need)} of {N0(have)} m/s";

    // ---------- flying, or stopped
    /// <summary>What an autopilot does now: its steps, and the one button.</summary>
    static bool MsFlying(Vessel v, List<FcBox> res)
    {
        if (TripPilot.V != v && !(EngineGroups.Auto(v) && !MoonPilot.Holding)) { if (MoonPilot.Holding && MoonPilot.V == v) { var hb = new FcBox(World.Planet.Name.ToUpperInvariant()); res.Add(hb); FcTiny(hb, v); } return false; }
        FcBox b; void Step(string what, string right, bool done, bool now) => b.Row((done ? "DONE  " : now ? "NOW   " : "      ") + what, right, now ? cWhite : done ? cGood : cDim);
        if (TripPilot.V == v && TripPilot.Trip is { } trip)
        {
            b = new FcBox("TRIP TO " + trip.To.ToUpperInvariant()); res.Add(b); int n = 0; foreach (var l in trip.Legs) { int i = n++; Step((l.Back ? "BACK TO " : "TO ") + l.To.ToUpperInvariant(), l.Dv > 0 ? $"{N0(l.Dv)} M/S" : "", i < TripPilot.At, i == TripPilot.At); } b.Gap();
        }
        else { b = new FcBox(PlacePilot.V == v ? "GOING TO A PLACE" : DockAutopilot.V == v ? "DOCKING WITH " + DockAutopilot.Target.Name.ToUpperInvariant() : MoonPilot.V == v ? "FLYING TO " + MoonPilot.To.ToUpperInvariant() : LaunchAutopilot.V == v ? "LAUNCH" : OrbitAutopilot.V == v && OrbitAutopilot.ThenLand == null ? OrbitAutopilot.Flies(v) ? "YOUR OWN BURNS" : "INTO THE NEW ORBIT" : CapsuleReturn.V == v ? "HOME UNDER PARACHUTES" : "LANDING"); res.Add(b); }
        if (MoonPilot.V == v) { bool first = true; int bi = 0; foreach (var (_, inS, dv, done) in MoonPilot.Burns()) { Step(bi++ == 0 ? "LEAVE FOR " + MoonPilot.To.ToUpperInvariant() : "BRAKE THERE", done ? $"{dv:0} M/S" : inS > 0 ? "IN " + FlightData.Time(inS) : "BURNS", done, !done && first); if (!done) first = false; } b.Gap(); }
        string state = PlacePilot.V == v && PlacePilot.Way != PlacePilot.How.Rocket ? PlacePilot.State : MoonPilot.V == v ? MoonPilot.State : DockAutopilot.V == v ? DockAutopilot.Step0 + (DockAutopilot.State.Length > 0 ? ": " + DockAutopilot.State : "") : AirlessPilot.V == v ? AirlessPilot.State : CapsuleReturn.V == v ? CapsuleReturn.State : LandingAutopilot.V == v ? LandingAutopilot.State : LaunchAutopilot.V == v ? LaunchAutopilot.State : OrbitAutopilot.V == v ? OrbitAutopilot.State : TripPilot.V == v ? TripPilot.State : ""; FcWrap(b, state.Split("  ")[0], cWhite); /* (what follows are numbers for whoever tests it) */
        b.Gap().Note("SPEED TIME UP UNDER THE MAP: IT GOES BACK TO 1X BY ITSELF WHEN IT HAS TO").Go("STOP THE AUTOPILOT", () => FcStop(v), true, cBad); return true;
    }
    /// <summary>The last flight stopped by itself: why, till it is read.</summary>
    static void MsFailed(List<FcBox> res)
    {
        string f = PlacePilot.Failed ? PlacePilot.State : TripPilot.State.StartsWith("TRIP FAILED") ? TripPilot.State : MoonPilot.Phase == MoonPilot.Failed && MoonPilot.Log.Count > 0 ? MoonPilot.State : DockAutopilot.Phase == DockAutopilot.Failed ? DockAutopilot.State : LandingAutopilot.Phase == LandingAutopilot.Failed && LandingAutopilot.Log.Count > 0 ? LandingAutopilot.State : OrbitAutopilot.Phase == OrbitAutopilot.Failed && OrbitAutopilot.Log.Count > 0 ? OrbitAutopilot.State : "";
        if (f.Length == 0 || f == msSeen) return; var b = new FcBox("THE LAST FLIGHT STOPPED"); res.Add(b); b.Say(false, f.Replace("TRIP FAILED: ", "").Replace("FAILED: ", "")).Buttons(("OK", false, () => { msSeen = f; MoonPilot.Forget(); TripPilot.Forget(); PlacePilot.Forget(); }));
    }
    /// <summary>What stands in the way of any flight from here.</summary>
    static bool MsFirst(FcBox b, bool ground, string what) { if (!ground || MoonPilot.Tiny(World.Planet)) return false; b.Say(false, what).Go("LAUNCH INTO AN ORBIT FIRST", () => MsGo(MsOrbit)); return true; }

    static OrbitRescue.Verdict msBack; static long msBackAt; static Vessel msBackFor;
    /// <summary>A ship that leaves, or comes down: no way can be planned from there. What is the matter, and the button that brings it back into an orbit; what was asked for is worked out then.</summary>
    static bool MsRescue(FcBox b, Vessel v)
    {
        long now = Environment.TickCount64; if (msBack == null || msBackFor != v || now >= msBackAt) { msBackAt = now + 1000; msBackFor = v; msBack = OrbitRescue.Look(v, fd.Dv); } if (msBack is not { What: not OrbitRescue.Trouble.None } q) return false; string p = World.Planet.Name;
        b.Say(false, q.What == OrbitRescue.Trouble.Leaving ? $"It is flying away from {p}, not round it. It has to go round it first" : $"It comes down again: its path goes through {(LaunchAutopilot.AirTop > 0 ? "the air" : "the ground")} of {p}. It has to go round it first");
        if (!q.Ok) { b.Note("BACK INTO AN ORBIT: IT CAN'T", cBad); FcWrap(b, q.Why, cDim); return true; } b.Go("GET BACK INTO AN ORBIT", () => { bool ok = OrbitRescue.Start(v, fd.Dv, out string why); Note(ok ? why : "It can't: " + why, 5); msBackAt = 0; }).Row("USES", $"{N0(q.Dv)} OF {N0(q.Have)} M/S").Row("A ROUND ORBIT", $"{HudKm(q.High)} UP").Row("BURNS IN", FlightData.Time(q.In)); return true;
    }

    // ---------- another world
    /// <summary>The bodies one can fly straight to from here: the moons round this planet and the other planets (on a moon: null, back round its planet).</summary>
    static SkyBody FcNear(string name) => (Orrery.AtStar ? Enumerable.Empty<SkyBody>() : Travel.Moons).Concat(Travel.Planets).FirstOrDefault(q => q.Def.Name == name);
    static bool FcBack(string name) => World.Planet.IsMoon && World.Planet.Round.Planet.Name == name;
    static void MsLook(Vessel v, string name)
    {
        mNo = null; mSay = null; tSay = null; var m = FcNear(name); bool back = FcBack(name); mTo = name;
        if (m == null && !back) { tSay = TripPilot.Look(v, TripPilot.Find(name), fd.Dv); return; } // (farther: a trip of several flights)
        var d = m?.Def ?? World.Planet.Round.Planet; if (d.NoGround) mLong = true; mHigh = MoonPilot.Usual(d); mSay = MoonPilot.Look(v, m, mHigh, fd.Dv, mLong); // (round a giant a long orbit: a round one low down costs kilometres a second)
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
    static void MsWorlds(Vessel v, V3 r, bool ground, List<FcBox> res)
    {
        string to = mWant ?? mTo; if (to == null) { MsPlaces(v, r, MsTitle(res, "WHICH WORLD?").Note("CLICK IT, HERE OR ON THE MAP"), res); return; } var b = MsTitle(res, "TO " + to.ToUpperInvariant());
        if (to == World.Planet.Name) { b.Say(true, "You are there"); return; } if (mWant != null) { if (MsFirst(b, ground, "A flight there starts from an orbit") || MsRescue(b, v)) return; MsLook(v, mWant); mWant = null; }
        void Again() => MsAsk(to); if (mNo != null) b.Say(false, "It did not set off: " + mNo);
        if (tSay != null)
        {
            if (mNo == null) b.Say(tSay.Ok, tSay.Ok ? $"Yes, in {tSay.Legs.Count} flights: {Cost(tSay.Dv, tSay.Have)}" : "No: " + tSay.Why); if (tSay.Ok && mNo == null) b.Go("FLY THERE", () => { if (TripPilot.Start(v, TripPilot.Find(to), out string why)) { Note(why, 5); MsForget(); mPage = MsMenu; } else mNo = why; }); else b.Buttons(("ASK AGAIN", false, Again));
            var f = Fold("THE FLIGHTS", "legs"); res.Add(f); int n = 0; foreach (var l in tSay.Legs) f.Row($"{++n}. {(l.Back ? "BACK TO " : "TO ")}{l.To.ToUpperInvariant()}", l.Dv > 0 ? $"{N0(l.Dv)} M/S" : ""); return;
        }
        if (mSay == null) return; var d = FcNear(to)?.Def ?? World.Planet.Round?.Planet; bool tiny = d != null && MoonPilot.Tiny(d); var w = mSay.Way;
        if (mNo == null) b.Say(mSay.Ok, mSay.Ok ? $"Yes, in {FlightData.Time(w.Arrive)}: {Cost(w.All, mSay.Have)}" : "No: " + mSay.Why); if (mSay.Ok && mNo == null) b.Go("FLY THERE", () => { if (MoonPilot.Start(v, FcNear(to), mHigh, out string why, mLong)) { Note(why, 5); MsForget(); mPage = MsMenu; } else mNo = why; }); else b.Buttons(("ASK AGAIN", false, Again));
        if (w == null) return; var g = Fold("ITS BURNS", "burns"); res.Add(g); g.Row($"1. LEAVE {World.Planet.Name.ToUpperInvariant()}, IN {FlightData.Time(w.T)}", $"{N0(w.Dv)} M/S").Row($"2. {(tiny ? "STOP BESIDE IT" : "INTO AN ORBIT THERE")}, IN {FlightData.Time(w.Arrive)}", $"{N0(w.Brake)} M/S").Row(tiny ? "IT STOPS" : "ITS ORBIT THERE", tiny ? $"{N0(mHigh)} M OFF" : w.Apo > 0 ? $"{N0(mHigh / 1000)} TO {N0(w.Apo / 1000)} KM UP" : HudKm(mHigh) + " UP");
        if (!tiny && (w.Apo == 0 || mLong)) g.Buttons((mLong ? "A ROUND ORBIT THERE" : "A LONG ORBIT THERE (CHEAPER)", false, () => { mLong = !mLong; var m = FcNear(to); mSay = Turning.Stars(() => MoonPilot.Look(v, m, mHigh, fd.Dv, mLong)); mNo = null; }));
    }
    static void MsPlaces(Vessel v, V3 r, FcBox near, List<FcBox> res)
    {
        bool onMoon = World.Planet.IsMoon; var moons = Orrery.AtStar ? new List<SkyBody>() : Travel.Moons.ToList(); var planets = Travel.Planets.ToList(); string Au(PlanetDef d) => $"{(d.Kind == PlanetKind.Gas ? "GAS GIANT" : d.Look.ToString().ToUpperInvariant())}, {d.Distance.ToString("0.0", IC)} AU";
        if (onMoon) near.Pick(World.Planet.Round.Planet.Name.ToUpperInvariant(), "BACK TO IT", () => MsAsk(World.Planet.Round.Planet.Name)); foreach (var m in moons) near.Pick(m.Def.Name.ToUpperInvariant(), $"{(m.Def.Shape == MoonShape.Rock ? "A ROCK" : "MOON")}, {N0((Orrery.Here().Out(r) - Orrery.Of(m).At).Len / 1000)} KM", () => MsAsk(m.Def.Name)); foreach (var m in planets.Where(q => !q.Def.Little)) near.Pick(m.Def.Name.ToUpperInvariant(), Au(m.Def), () => MsAsk(m.Def.Name));
        var little = planets.Where(q => q.Def.Little).ToList(); if (little.Count > 0) { var b = Fold($"SMALL ONES ({little.Count})", "little"); res.Add(b); foreach (var m in little) b.Pick(m.Def.Name.ToUpperInvariant(), $"{m.Def.What.ToUpperInvariant()}, {m.Def.Distance.ToString("0.0", IC)} AU", () => MsAsk(m.Def.Name)); }
        var known = new HashSet<string>(moons.Concat(planets).Select(q => q.Def.Name)) { World.Planet.Name }; if (onMoon) known.Add(World.Planet.Round.Planet.Name);
        var other = Fold("MOONS OF OTHER PLANETS"); int far = 0; foreach (var (pl, all) in TripPilot.System()) { var l = all.Prepend(pl).Where(d => !known.Contains(d.Name)).ToList(); if (l.Count == 0) continue; far += l.Count; var b = other; if (!l.Contains(pl)) b.Note(pl.Name.ToUpperInvariant(), cBlue); foreach (var d in l) b.Pick(d.Name.ToUpperInvariant(), d.IsMoon ? $"R {PlanetDef.Length(d.GameRadius).ToUpperInvariant()}" : Au(d), () => MsAsk(d.Name)); }
        if (far > 0) res.Add(other);
    }

    // ---------- dock
    /// <summary>The way flown, or the one found for the vessel picked.</summary>
    static MeetPlan.Way FcDockWay(Vessel v) => DockAutopilot.V == v ? DockAutopilot.Way : dSay?.Way;
    static List<Vessel> FcDockList(Vessel v) => Vessels.All.Where(o => o != v && !Bearings.IsRing(o) && (dAll || VesselDocking.Ports(o).Any())).OrderBy(o => OrbitAutopilot.OnGround(o) ? 1 : 0).ThenBy(o => (o.ToWorld(o.CoM) - v.ToWorld(v.CoM)).Len).ToList();
    static void FcAskDock(Vessel v, long now)
    {
        if (dPick != null && !Vessels.All.Contains(dPick)) { dPick = null; dSay = null; dWay = null; dPort = null; dFound = false; }
        if (DockAutopilot.V == v && dPick != DockAutopilot.Target) { dPick = DockAutopilot.Target; dSay = null; }
        if (dPick == null || DockAutopilot.V == v) return;
        if (dJob is { IsCompleted: true }) { if (dJobFor == dPick && dJob.IsCompletedSuccessfully) { dWay = dJob.Result; dFound = true; dAt = 0; } dJob = null; }
        if (now < dAt) return; dAt = now + 1000; bool fixedNo = DockAutopilot.Cant(v, dPick, fd) != null; if (!fixedNo && dJob == null && (now > dJobAt || dJobFor != dPick)) { var a = DockAutopilot.AskOf(v, dPick); dJobFor = dPick; dJobAt = now + 4000; dJob = Task.Run(() => DockAutopilot.Find(a)); }
        if (fixedNo || dFound) dSay = DockAutopilot.Look(v, dPick, fd, dWay, true);
    }

    static string FcFar(double m) => m < 10000 ? N0(m) + " M" : (m / 1000).ToString("N0", IC) + " KM";
    internal static string Far(double m) => FcFar(m).Replace(" KM", " km").Replace(" M", " m");
    static void MsDocking(Vessel v, V3 r, bool ground, long now, List<FcBox> res)
    {
        FcAskDock(v, now); if (dPick is not { } t)
        {
            var l = MsTitle(res, "WHICH SHIP?").Note("CLICK IT, HERE OR ON THE MAP"); var list = FcDockList(v); if (list.Count == 0) l.Note("NO OTHER VESSEL HAS A DOCKING PORT"); foreach (var o in list.Take(14)) l.Pick(o.Name.ToUpperInvariant(), OrbitAutopilot.OnGround(o) ? "ON THE GROUND" : !DockAutopilot.Free(o).Any() ? "NO FREE PORT" : FcFar((o.ToWorld(o.CoM) - r).Len), () => { MsChoose(o); MsView(); }, c: DockAutopilot.Free(o).Any() && !OrbitAutopilot.OnGround(o) ? null : cDim); if (list.Count > 14) l.Note($"AND {list.Count - 14} MORE, FARTHER AWAY"); return;
        }
        var b = MsTitle(res, "DOCK WITH " + t.Name.ToUpperInvariant()); if (!ground && MsRescue(b, v)) return; if (dSay is not { } q) { b.Note("LOOKING FOR THE CHEAPEST WAY ...", cWarn); return; } b.Say(q.Ok, q.Ok ? $"Yes, in {FlightData.Time(q.Time)}: {Cost(q.Dv, q.Have)}" : "No: " + q.Why);
        if (q.Ok) b.Go(q.FromPad ? "LAUNCH AND DOCK" : "FLY THERE AND DOCK", () => Note(DockAutopilot.Start(v, t, dPort, out string why) ? why : "Docking autopilot: " + why, 5), q.FromPad); b.Row("IT IS AWAY", FcFar((t.ToWorld(t.CoM) - r).Len)); b.Buttons((Pointing.Target == t ? "IT IS THE BALL'S TARGET" : "SHOW IT ON THE BALL", false, () => PickTarget(t, dPort)));
        var free = DockAutopilot.Free(t); var mine = VesselDocking.Ports(v).FirstOrDefault(); if (free.Count > 1)
        {
            var p = Fold($"WHICH OF ITS {free.Count} PORTS", "ports"); res.Add(p); p.Pick("THE NEAREST", "", () => dPort = null, dPort == null); int no = 0; foreach (var f in free.Take(10)) { int k = ++no; var at = (f.X, f.Y, f.Z); bool fit = mine == null || f.Size == mine.Size; p.Pick($"PORT {k}: {f.Size} X {f.Size} M", fit ? FcWay(t, f) : "DOES NOT FIT", () => { if (fit) dPort = at; }, dPort == at, fit ? null : cDim); }
        }
        if (q.Way != null && !q.Direct && !q.Close) { var g = Fold("ITS BURNS", "burns"); res.Add(g); FcDockPlan(g, q.Way, q.FromPad); }
    }
    /// <summary>Which way a port faces, as seen from the vessel's own up (its nose).</summary>
    static string FcWay(Vessel t, VesselDocking.Port p) { V3 n = p.N; double ax = Math.Abs(n.X), ay = Math.Abs(n.Y), az = Math.Abs(n.Z); return (ay >= ax && ay >= az ? n.Y > 0 ? "NOSE" : "TAIL" : ax >= az ? n.X > 0 ? "RIGHT SIDE" : "LEFT SIDE" : n.Z > 0 ? "TOP SIDE" : "BOTTOM SIDE") + $", {p.C.Y - t.SMinY:0} M UP"; }
    static void FcDockPlan(FcBox a, MeetPlan.Way w, bool pad)
    {
        int i = 0; if (pad) a.Note("FIRST: THE LAUNCH, INTO ITS PLANE", cWhite); double t0 = w.Orbit?.Time ?? 0, gone = DockAutopilot.V != null ? DockAutopilot.Clock : 0; string When(double t) => DockAutopilot.V != null ? "" : pad ? "   AFTER THE LAUNCH" : "   IN " + FlightData.Time(t); _ = gone;
        if (w.Orbit != null) foreach (var b in w.Orbit.Burns.Take(6)) { a.Note($"{++i}. {b.What}", cWhite); a.Row(When(b.T), $"{b.Dv.Len.ToString("0.0", IC)} M/S"); }
        a.Note($"{++i}. BURN TOWARD IT", cWhite); a.Row(When(t0 + w.Meet.T), $"{w.Meet.Dv1.ToString("0.0", IC)} M/S"); a.Note($"{++i}. MATCH ITS SPEED, 3 KM BEHIND", cWhite); a.Row(When(t0 + w.Meet.Time), $"{w.Meet.Dv2.ToString("0.0", IC)} M/S"); a.Note($"{++i}. COME IN AND DOCK", cWhite); a.Row("", $"ABOUT {DockAutopilot.ApproachDv:0} M/S");
    }


    // ---------- land
    static void FcPickPlace(V3 d) { lSpot = LandingSite.Find(OrbitPlan.Lat(d), OrbitPlan.Lon(d)); lSpot.Asked = M.Nrm(d) * (R + Math.Max(0, LandingSite.Ground(M.Nrm(d)).h)); lHome = false; lShip = null; lAt = 0; lSay = null; }
    /// <summary>A pad as the place (built on: not looked for a flat one round it).</summary>
    static void FcPad(string name, V3 top, Vessel ship = null) { lSpot = LandingSite.AtPad(top, name.ToUpperInvariant() + " PAD"); lSpot.Asked = top; lHome = true; lShip = ship; lAt = 0; lSay = null; fcScroll = 0; MsFace(top); }
    static void MsLanding(Vessel v, V3 r, bool ground, long now, List<FcBox> res)
    {
        if (World.Planet.NoGround) { MsTitle(res, "LAND").Say(false, "There is no ground here"); return; } bool byPlace = MsByPlace(v, ground); if (!byPlace && OrbitRescue.Of(v) != OrbitRescue.Trouble.None && VesselPhysics.Get(v).Chutes.Count == 0) { MsRescue(MsTitle(res, "LAND"), v); return; } V3 gr = Turning.ToGround(r); string Away(V3 p) => FcFar(Math.Acos(Math.Clamp(M.Dot(M.Nrm(gr), M.Nrm(p)), -1, 1)) * R) + " AWAY";
        if (lShip != null && Vessels.All.Contains(lShip) && LandingAutopilot.PadOn(lShip) is { } shp) { V3 t = Turning.ToGround(lShip.ToWorld(shp)); lSpot.Top = lSpot.Asked = t; lSpot.Lat = OrbitPlan.Lat(t); lSpot.Lon = OrbitPlan.Lon(t); } // (the ship's pad: where it has sailed to)
        if (lSpot is not { } s)
        {
            var l = MsTitle(res, "WHERE?").Note("CLICK THE GROUND, WHEEL TO GO CLOSER", cWhite); if (LandingAutopilot.HasPad) l.Pick("HOME PAD", Away(LandingAutopilot.Home), () => FcPad("Home", LandingAutopilot.Home)); foreach (var (pn, pt) in LandingAutopilot.Pads) l.Pick(pn.ToUpperInvariant(), Away(pt), () => FcPad(pn, pt));
            foreach (var o in Vessels.All.Where(o => o != v && o.Count > 0 && LandingAutopilot.PadOn(o) != null).Take(8)) l.Pick(o.Name.ToUpperInvariant() + "'S DECK", Away(Turning.ToGround(o.ToWorld(LandingAutopilot.PadOn(o).Value))), () => FcPad(o.Name, Turning.ToGround(o.ToWorld(LandingAutopilot.PadOn(o).Value)), o)); l.Pick("RIGHT UNDER THE SHIP", "", () => { FcPickPlace(M.Nrm(gr)); MsFace(gr); });
            if (VesselPhysics.Get(v).Chutes.Count > 0 && !byPlace)
            {   // a pod with parachutes comes down without its engines
                if (lPod is not { } o || o.id != v.Id || now - o.at > 5000) lPod = o = (v.Id, now, CapsuleReturn.Look(v)); var h = o.say; var c = new FcBox("OR HOME IN THE POD, UNDER PARACHUTES"); res.Add(c); c.Say(h.Ok, h.Ok ? $"Yes: down on {h.Ground}, at {h.Speed.ToString("0.0", IC)} m/s. Everything but the pod is let go" : "No: " + h.Why); if (h.Ok) c.Go("BRING US HOME", () => Note(CapsuleReturn.Start(v, out string why) ? why : "Home: " + why, 5), true);
            }
            var f = Fold("TYPE A PLACE", "latlon"); res.Add(f); double la = 0, lo = 0; FcField(f, "LATITUDE (NORTH +)", "lat", "-", q => { if (FcNumber(q, out la)) { FcPickPlace(OrbitPlan.Dir(Math.Clamp(la, -90, 90) * Deg, OrbitPlan.Lon(gr))); MsFace(lSpot.Top); } else FcBadNumber(q); }); FcField(f, "LONGITUDE (EAST +)", "lon", "-", q => { if (FcNumber(q, out lo)) { FcPickPlace(OrbitPlan.Dir(OrbitPlan.Lat(gr), lo * Deg)); MsFace(lSpot.Top); } else FcBadNumber(q); }); return;
        }
        if (byPlace)
        {
            if (pPlan == null || pPlan.V != v || pPlan.Ship != lShip || (pFor - lSpot.Asked).Len > .5) { pFor = lSpot.Asked; pPlan = PlacePilot.Look(v, lSpot.Asked, lShip); } PlacePilot.Work(pPlan, 2); var g = MsTitle(res, lHome ? $"GO TO THE {s.Biome.ToUpperInvariant()}" : "GO TO THIS PLACE"); var q = pPlan;
            if (q.Working) g.Note("LOOKING FOR A WAY THERE", cWhite); else { g.Say(q.Ok, q.Ok ? $"Yes. {PlacePilot.Doing(q.Way)}, about {FlightData.Time(q.Seconds).ToLowerInvariant()}{(double.IsNaN(q.Share) ? "" : $", with {Math.Max(1, q.Share * 100):0}% of what it runs on")}. It ends {q.Ends}" : "No. " + q.Why); if (q.Ok && Weather.Any) { var wt = Weather.At(q.End, Orrery.Hours + q.Seconds * Orrery.HoursPerSecond); g.Note($"THE WEATHER THERE THEN: {Weather.Name(wt)}, {Weather.WindText(wt, q.End)}", wt.Storm > .3 || wt.Wind.Len > 12 ? cWarn : null); } if (q.Ok) g.Go("GO THERE", () => { Note(PlacePilot.Start(q, out string why) ? why : "It can't: " + why, 6); pPlan = null; }); }
            g.Row("PLACE", FcLatLon(pFor)).Row("IT IS", Away(pFor)).Note("CLICK THE GROUND FOR ANOTHER PLACE"); return;
        }
        if (now >= lAt) { lAt = now + 1000; lSay = LandingSite.Look(v, s, fd.Dv); } if (OrbitRescue.Of(v) != OrbitRescue.Trouble.None) { MsRescue(MsTitle(res, "LAND"), v); return; } var b = MsTitle(res, lHome ? $"LAND ON THE {s.Biome.ToUpperInvariant()}" : $"LAND IN THE {s.Biome.ToUpperInvariant()}");
        if (lSay is { } a) { b.Say(a.Ok, a.Ok ? $"Yes: it {Cost(a.Dv, a.Have)}{(a.Goal?.Hold > 0 ? $". First {FlightData.Time(a.Goal.Hold).ToLowerInvariant()} in its orbit, till the ground has turned the place under it" : "")}" : "No: " + a.Why); if (a.Ok) b.Go("LAND THERE", () => Note(OrbitAutopilot.Start(v, a.Goal, out string why, s.Top, ship: lShip) ? why : OrbitAutopilot.V == null && (LandingAutopilot.V == v || AirlessPilot.V == v) ? "Landing autopilot on" : "Landing: " + why, 5), true); }
        b.Row("PLACE", FcLatLon(s.Top)).Row("HEIGHT", $"{N0(s.Alt)} M").Row("IT IS", Away(s.Top)); if (s.Ok && !lHome && s.Moved >= 1) b.Note($"THE NEAREST FLAT PLACE, {s.Moved:0} M FROM YOUR CLICK"); b.Note("CLICK THE GROUND FOR ANOTHER PLACE");
    }

    // ---------- another orbit
    static OrbitPlan.Goal FcGoal() => new() { Peri = Math.Min(wPeri, wApo) * 1000, Apo = Math.Max(wPeri, wApo) * 1000, Inc = wInc * Deg, Node = wNode * Deg };
    /// <summary>The lowest round one worth having (km), and one a radius of the body up.</summary>
    static double LowKm => Math.Ceiling(OrbitPlan.Floor / 10000 + .5) * 10; static double HighKm => Math.Max(LowKm * 2, Math.Round(World.R / 10000) * 10);
    static void MsOrbiting(Vessel v, V3 r, bool ground, long now, List<FcBox> res)
    {
        if (MoonPilot.Tiny(World.Planet)) { MsTitle(res, "ORBIT").Say(false, $"Nothing can orbit {World.Planet.Name}"); return; } var el = OrbitPlan.Of(r, v.Vel); if (!wSet) { wSet = true; wInc = wNode = null; bool ok = !ground && el.Ecc < 1 && el.PeriAlt > OrbitPlan.Floor; wPeri = ok ? Math.Round(el.PeriAlt / 1000) : LowKm; wApo = ok ? Math.Round(el.ApoAlt / 1000) : LowKm; oAt = 0; }
        if (now >= oAt) { oAt = now + 1000; var g = FcGoal(); if (fd.CanSplit && !ground) oSay = new OrbitAutopilot.Verdict { Why = "UNDOCK FIRST (KEY U)", Plan = OrbitPlan.Make(r, v.Vel, g, 60), Have = fd.Dv }; else oSay = OrbitAutopilot.Look(v, g, fd.Dv); oPlan = oSay.Plan; }
        if (!ground && OrbitRescue.Of(v) is var trouble && (trouble == OrbitRescue.Trouble.Leaving || trouble == OrbitRescue.Trouble.Falling && oSay is { Ok: false })) { if (now >= oAt) { oAt = now + 1000; oSay = OrbitAutopilot.Look(v, FcGoal(), fd.Dv); } MsRescue(MsTitle(res, "ANOTHER ORBIT"), v); return; } /* (one that only comes down it can help itself, mostly) */ var b = MsTitle(res, ground ? "LAUNCH INTO WHICH ORBIT?" : "WHICH ORBIT?"); void Again() => oAt = 0; void Round(double km) { wPeri = wApo = km; Again(); }
        FcField(b, "LOWEST POINT, KM", "peri", wPeri.ToString("0.##", IC), s => { if (FcNumber(s, out double k)) wPeri = k; else FcBadNumber(s); Again(); }); FcField(b, "HIGHEST POINT, KM", "apo", wApo.ToString("0.##", IC), s => { if (FcNumber(s, out double k)) wApo = k; else FcBadNumber(s); Again(); });
        b.Buttons(($"LOW ({LowKm:0})", false, () => Round(LowKm)), ($"HIGH ({HighKm:0})", false, () => Round(HighKm)), ("AS IT IS", false, () => { wSet = false; }));
        if (oSay is { } o)
        {
            bool there = o.Ok && !ground && (o.Plan.Burns.Count == 0 || o.Plan.Dv < .9); b.Say(o.Ok, there ? "It is in that orbit now" : o.Ok ? $"Yes, in {FlightData.Time(o.Time)}: {Cost(o.Dv, o.Have)}" : "No: " + o.Why); if (o.Ok && !there) b.Go(ground ? "LAUNCH" : "FLY IT", () => Note(OrbitAutopilot.Start(v, FcGoal(), out string why) ? why : "Orbit autopilot: " + why, 5), ground);
            var t = Fold("ITS TILT", "tilt"); res.Add(t); FcField(t, "TILT, DEGREES (0 TO 180)", "inc", wInc is { } i0 ? i0.ToString("0.##", IC) : "AS IT IS", s => { if (s.Trim().Length == 0) wInc = null; else if (FcNumber(s, out double k)) wInc = Math.Clamp(k, 0, 180); else FcBadNumber(s); Again(); }); FcField(t, "CROSSES THE EQUATOR AT", "node", wNode is { } n0 ? n0.ToString("0.##", IC) : "AS IT IS", s => { if (s.Trim().Length == 0) wNode = null; else if (FcNumber(s, out double k)) wNode = Math.IEEERemainder(k, 360); else FcBadNumber(s); Again(); }); t.Note("0: OVER THE EQUATOR, 90: OVER THE POLES").Note("TURNING AN ORBIT COSTS THE MOST"); if (!ground) t.Row("NOW", FcDeg(el.Inc)); t.Buttons(("KEEP IT AS IT IS", false, () => { wInc = wNode = null; Again(); }));
            if (o.Plan is { Burns.Count: > 0 } && !there) { var f = Fold("ITS BURNS", "burns"); res.Add(f); if (o.FromPad) f.Note("FIRST THE LAUNCH, INTO A LOW ORBIT", cWhite); int i = 0; foreach (var q in o.Plan.Burns.Take(8)) f.Note($"{++i}. {q.What}", cWhite).Row(o.FromPad ? "   AFTER THE LAUNCH" : "   IN " + FlightData.Time(q.T), $"{q.Dv.Len.ToString("0.0", IC)} M/S"); }
        }
    }

    // ---------- burns of one's own (none yet; else MapBurns.cs)
    static void MsOwn(Vessel v, List<FcBox> res)
    {
        var b = MsTitle(res, "YOUR OWN BURNS"); if (!BurnPlan.Can(v)) { b.Say(false, "The ship has to fly for that"); return; } b.Note("CLICK YOUR GREEN PATH WHERE IT SHALL BURN,", cWhite).Note("THEN PULL THE GRIPS TO ADD SPEED.", cWhite).Note("BLUE IS WHERE YOU WILL GO.", cBurn).Go("PUT ONE ON MY PATH", BurnFirst);
    }

    // ---------- on the map: blue what is planned, pink the target
    /// <summary>What the page is about, drawn over the map: the orbits between its burns, the way over, the place to land. In the stars' view.</summary>
    static void MsDraw(Vessel v)
    {
        V3 r = v.ToWorld(v.CoM), vel = v.Asleep ? new V3() : v.Vel; bool ground = OrbitAutopilot.OnGround(v), flies = EngineGroups.Auto(v); void Way(IEnumerable<V3> l, double w, Col c, double a, bool dash = false) { if (!mFlatOn || l.All(q => q.Len < R * 1.02)) MapPathOver(l.Select(Orrery.ToStar), w * S, c, a, dash); } /* (flat, an orbit is no line over the ground: FlatTrack) */ void Mark(V3 p, string t, Col c, bool ring = true) { V3 q = Orrery.ToStar(p); if (!MapAt(q, out double x, out double y, out _) || MapBehind(q)) return; if (ring) MapRing(x, y, 4 * fs, 1.6 * S, c, 1); else MapDisc(x, y, 3 * fs, c.R, c.G, c.B, 1); if (t != null) BurnText(t, x + 3 * fs, y - 9 * fs, c); }
        List<V3> Orbit(V3 p, V3 u) => WayAhead.Points(p, u, 0).Select(q => q.P).ToList(); if (OrbitAutopilot.Flies(v)) return; var plan = OrbitAutopilot.V == v ? OrbitAutopilot.Plan : flies ? null : mPage == MsOrbit ? oPlan : mPage == MsLand ? lSay?.Orbit?.Plan : mPage == MsDock ? FcDockWay(v)?.Orbit : null;
        if (!flies && mPage == MsOrbit && ground && oSay is { Plan: { } }) { var (cr, cv) = LaunchAutopilot.AfterClimb(Turning.Later(r, LaunchAutopilot.PlaneWait(r, FcGoal())), FcGoal()); Way(Orbit(cr, cv), 1.6, cBurn, .9); }
        if (plan != null) { for (int i = 0; i < plan.Burns.Count; i++) { var b = plan.Burns[i]; bool end = i == plan.Burns.Count - 1; Way(Orbit(b.R, b.VAfter), end ? 1.7 : 1, cBurn, end ? .95 : .4); } for (int i = 0; i < plan.Burns.Count; i++) Mark(plan.Burns[i].R, $"BURN {i + 1}", cBurn, false); }
        if (mPage == MsDock && !flies || DockAutopilot.V == v)
        {
            var t = DockAutopilot.V == v ? DockAutopilot.Target : dPick; if (t is { Count: > 0 }) { V3 rt = t.ToWorld(t.CoM); if (!OrbitAutopilot.OnGround(t)) Way(Orbit(rt, t.Vel), 1.4, cTarget, .85); Mark(rt, t.Name.ToUpperInvariant(), cTarget); }
            if (FcDockWay(v)?.Meet is { Fly: > 0 } m && (DockAutopilot.V != v || DockAutopilot.Phase != DockAutopilot.Near)) { var ps = new List<V3>(); for (int i = 0; i <= 90; i++) ps.Add(Kepler.Propagate(m.R, m.VAfter, PlanetBody.Mu, m.Fly * i / 90).r); Way(ps, 1.7, cBurn, .95); if (DockAutopilot.V != v) Mark(m.R, "LEAVE", cBurn, false); Mark(m.At, "MEET IT", cTarget); }
        }
        if (LandingAutopilot.V == v) Way(Fall(r, vel, R), 1.7, cBurn, .95, true);
        bool byPlace = MsByPlace(v, ground); var pl = PlacePilot.V == v ? PlacePilot.Now : byPlace && mPage == MsLand ? pPlan : null; if (pl is { Ok: true }) { var ps = new List<V3>(); V3 p0 = Turning.ToGround(r); foreach (V3 q in PlacePilot.Path(pl)) { var (t, far) = Surface.To(p0, q); for (int i = 0; i <= 12; i++) ps.Add(Turning.FromGround(Surface.Go(M.Nrm(p0), t, far * i / 12) * (R * 1.001))); p0 = q; } Way(ps, 1.7, cBurn, .95); Mark(Turning.FromGround(pl.End), PlacePilot.V == v ? "THERE" : null, cTarget); }
        if (mPage != MsLand || flies) return; foreach (var (pn, pt) in LandingAutopilot.Pads) Mark(Turning.FromGround(pt), pn.ToUpperInvariant(), cWhite); if (lSpot is not { } s) return; bool yes = lSay is { Ok: true }; if (byPlace) yes = false; var c = byPlace ? pPlan is { Working: false, Ok: false } ? cBad : cTarget : !s.Ok || lSay != null && !yes ? cBad : cTarget; V3 u0 = Turning.FromGround(byPlace ? s.Asked : s.Top); Mark(u0, byPlace ? "GO HERE" : "LAND HERE", c); Mark(u0, null, c, false);
        if (yes && lSay.Goal != null)
        {   // the way down: out of the orbit that passes over it, turned so that it ends at the place
            V3 g = M.Nrm(lSay.Goal.NormalFrom(M.Nrm(M.Cross(r, vel)))), u = M.Nrm(u0 - g * M.Dot(u0, g)), q = M.Cross(g, u); double r0 = R + Math.Clamp(lSay.Goal.Peri, LandingSite.From, LandingSite.To); var f = Fall(u * r0, q * (Math.Sqrt(PlanetBody.Mu / r0) - LandingAutopilot.DeorbitDv), s.Top.Len); double swept = LaunchAutopilot.Ahead(u, f[^1], g); if (swept < 0) swept += 2 * Math.PI; Way(f.Select(p => M.Rot(p, g, -swept)), 1.7, cBurn, .95);
        }
    }
    /// <summary>The way a body falls from (r, v) till the ground, without the air (it comes down a little earlier).</summary>
    static List<V3> Fall(V3 r, V3 v, double ground) { var l = new List<V3> { r }; double mu = VesselPhysics.RailMu > 0 ? VesselPhysics.RailMu : PlanetBody.Mu; for (double t = 0; t < 4000; t += 8) { (r, v) = Kepler.Propagate(r, v, mu, 8); l.Add(r); if (r.Len < ground) break; } return l; }

    /// <summary>What the panel shows now.</summary>
    static List<FcBox> PanelBoxes() => sfOpen ? SearchBoxes() : !mAbout && MsShip is { } v ? MsBoxes(v) : ShipPicked is { } s ? ShipAbout(s) : mPick != null ? MapAbout(mPick) : MapAboutStar();
    /// <summary>Tests: the page shown, its boxes' titles, what the map stands on and how wide it looks.</summary>
    internal static (int page, bool about, string titles, string body, double km) MsNow() { var l = PanelBoxes(); return (mPage, mAbout, string.Join(" / ", l.Select(b => b.Title)), mBody?.Def.Name, mWantDist); }
    /// <summary>What the first page offers somebody in this vessel's seat, and its boxes' titles.</summary>
    internal static (string titles, List<string> goes) MsOffers(Vessel v) { fd = FlightData.Make(v, (Pilot.PX, Pilot.PY, Pilot.PZ), true); int page = mPage; mPage = MsMenu; var l = Turning.Stars(() => MsPages(v, Environment.TickCount64)); mPage = page; return (string.Join(" / ", l.Select(b => b.Title)), l.SelectMany(b => b.Bigs).ToList()); }
    internal static (bool ok, string why) MsAnswer => mPage switch { MsWorld => (mSay is { Ok: true } || tSay is { Ok: true }, mSay?.Why ?? tSay?.Why), MsDock => (dSay is { Ok: true }, dSay?.Why), MsLand => (lSay is { Ok: true }, lSay?.Why), MsOrbit => (oSay is { Ok: true }, oSay?.Why), _ => (false, null) };
    /// <summary>The place of the ground in the middle of the view.</summary>
    internal static V3? MsMiddle() => GroundAt(mCx, H / 2.0);
    internal static LandingSite.Spot MsSpot => lSpot; internal static Vessel MsDockWith => dPick;
    /// <summary>Where a place of the ground (its own axes) is on the map's screen.</summary>
    internal static (double x, double y)? MsScreen(V3 ground) { V3 p = Orrery.ToStar(ground); return MapAt(p, out double x, out double y, out _) && !MapBehind(p) ? (x, y) : null; }
    /// <summary>Tests: a world asked for in the panel: the title of the box that answers, how many boxes there are, whether the way is still to be worked out, and whether it can go.</summary>
    internal static (string top, int boxes, bool waits, bool yes) MsClicked(Vessel v, string name)
    {
        fd = FlightData.Make(v, (Pilot.PX, Pilot.PY, Pilot.PZ), true); int page = mPage; if (name == null) { MsForget(); return default; } MsForget(); mWant = name; mPage = MsWorld; var l = Turning.Stars(() => { var res = new List<FcBox>(); if (!MsFlying(v, res)) MsWorlds(v, v.ToWorld(v.CoM), OrbitAutopilot.OnGround(v), res); return res; }); mPage = page; return (l.Count > 0 ? l[0].Title : "", l.Count, mWant != null, mSay is { Ok: true });
    }
    /// <summary>Whatever autopilot flies it is off.</summary>
    internal static void StopPilots(Vessel v)
    {
        if (PlacePilot.V == v) PlacePilot.Abort();
        if (TripPilot.V == v) TripPilot.Abort(); if (MoonPilot.V == v) MoonPilot.Abort(); if (AirlessPilot.V == v) AirlessPilot.Abort(); if (CapsuleReturn.V == v) CapsuleReturn.Abort(); if (DockAutopilot.V == v) DockAutopilot.Abort(); if (OrbitAutopilot.V == v) OrbitAutopilot.Abort(); if (LandingAutopilot.V == v) LandingAutopilot.Abort(); if (LaunchAutopilot.V == v) LaunchAutopilot.Abort(); if (VesselDocking.Assist == v) VesselDocking.StopAssist();
    }
    static void FcStop(Vessel v)
    {
        StopPilots(v); Note("Autopilot off: the controls are yours", 4);
    }

}
