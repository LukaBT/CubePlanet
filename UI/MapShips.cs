namespace CubePlanet;

/// <summary>
/// The ships on the map (VESSELS.md section 100): every one of the world one is in, in flight or standing on the ground, to be clicked, there or in the list of the body it is at. The ABOUT panel then tells how it goes and what it is,
/// and takes one there. Those left in other worlds stand in the list of their body.
/// </summary>
public static partial class UI
{
    /// <summary>So many blocks make a ship; what is smaller is a bit of a wreck.</summary>
    public const int ShipFrom = 12;
    static Vessel mShip; static FlightData shFd; static long shAt; static bool shAll;
    /// <summary>The ship picked, while the panel is about it.</summary>
    static Vessel ShipPicked { get { if (mShip != null && (mShip.Count == 0 || !Vessels.All.Contains(mShip) || startScreen || mStar != mHome || mPick == null || mPick != HereBody())) mShip = null; /* (another body picked: about that) */ return mShip; } }
    internal static string MapShipPicked => ShipPicked?.Name;
    static bool ShipShown(Vessel v) => v.Rock == null && (v.Count >= ShipFrom || Visit.HasSeat(v)) && !(Bearings.IsRing(v));
    static void ShipPick(Vessel v, bool go) { mShip = v; mAbout = true; sfOpen = false; fcScroll = 0; fcAsk = null; shAt = 0; if (HereBody() is { } h) { mPick = h; mPickStar = long.MinValue; if (go) ShipSee(v); } }
    /// <summary>The map over to where it is.</summary>
    static void ShipSee(Vessel v)
    {
        if (HereBody() is not { } h) return; V3 c = v.ToWorld(v.CoM); double high = c.Len - R; if (mFlat) { fBody = h; FlatGo(M.Nrm(c), high < 5000 ? 4000 : 0); return; } if (mBody != h) GoBody(h, false); MsFace(M.Nrm(c)); double k = World.Planet.Scale / 1000; mWantDist = high < 5000 ? h.RadiusKm * 1.02 : Math.Max(h.RadiusKm * 2.4, c.Len * k * 3);
    }
    static List<Vessel> ShipsHere() { V3 me = FlatMe(); return Vessels.All.Where(ShipShown).OrderBy(v => OrbitAutopilot.OnGround(v) ? 1 : 0).ThenBy(v => (v.ToWorld(v.CoM) - me).Len).ToList(); }
    /// <summary>In the panel about a body: its ships.</summary>
    static void ShipList(List<FcBox> l, MapBody b)
    {
        if (startScreen) return; const int First = 7;
        if (HereBody() == b)
        {
            var ships = ShipsHere(); if (ships.Count == 0) return; var a = new FcBox(ships.Count == 1 ? "A SHIP HERE" : $"{ships.Count} SHIPS HERE"); l.Add(a); V3 me = FlatMe();
            foreach (var v in ships.Take(shAll ? 60 : First)) { var o = v; a.Pick(o.Name.ToUpperInvariant(), Pilot.V == o ? "YOU ARE IN IT" : OrbitAutopilot.OnGround(o) ? $"{(OrbitAutopilot.Afloat(o) ? "ON THE WATER" : "ON THE GROUND")}, {FcFar((o.ToWorld(o.CoM) - me).Len)}" : $"{HudKm(o.ToWorld(o.CoM).Len - R)} UP", () => ShipPick(o, true), c: OrbitAutopilot.OnGround(o) ? null : cGood); }
            if (ships.Count > First) a.Pick(shAll ? "FEWER" : $"ALL {ships.Count}", "", () => shAll = !shAll); return;
        }
        var left = Visit.LeftAt(b.Def); if (left.Count == 0) return; var w = new FcBox(left.Count == 1 ? "A SHIP YOU LEFT THERE" : $"{left.Count} SHIPS YOU LEFT THERE"); l.Add(w); w.Note("CLICK: TELEPORT TO IT"); foreach (var (id, name, blocks) in left.Take(shAll ? 60 : First)) w.Pick(name.ToUpperInvariant(), $"{N0(blocks)} BLOCKS", () => { ToggleMap(); Visit.Want(b.Def, id, false); }); if (left.Count > First) w.Pick(shAll ? "FEWER" : $"ALL {left.Count}", "", () => shAll = !shAll);
    }
    /// <summary>The panel about a ship: how it goes, what it is, and there.</summary>
    static List<FcBox> ShipAbout(Vessel v)
    {
        long now = Environment.TickCount64; if (shFd == null || shFd.V != v || now >= shAt) { shFd = FlightData.Make(v, null, false); shAt = now + 500; } var l = new List<FcBox>(); bool ground = OrbitAutopilot.OnGround(v), mine = Pilot.V == v; V3 c = v.ToWorld(v.CoM), me = FlatMe(); double high = c.Len - R;
        var a = new FcBox(v.Name.ToUpperInvariant()) { Back = () => { mShip = null; fcScroll = 0; } }; l.Add(a); a.Note(Turning.Stars(() => MsHow(v, v.ToWorld(v.CoM), ground)), cWhite); if (mine) a.Note("YOU SIT IN IT", cGood); else if (PlayerPhysics.P.ride == v) a.Note("YOU ARE ABOARD", cGood);
        if (!mine) { if (Visit.HasSeat(v)) a.Buttons(("TELEPORT TO IT", false, () => ShipGo(v, false)), ("INTO ITS SEAT", false, () => ShipGo(v, true))); else a.Buttons(("TELEPORT TO IT", false, () => ShipGo(v, false))); }
        if (!mine && MsShip is { } my && VesselDocking.Ports(v).Any()) a.Go("DOCK MY SHIP WITH IT", () => { MsGo(MsDock); MsChoose(v); MsView(); });
        var w = new FcBox("NOW"); l.Add(w); V3 g = M.Nrm(c); w.Row("PLACE", FcLatLon(g)); double over = high - Math.Max(0, LandingSite.Far(g, 30).h); if (ground) w.Row(OrbitAutopilot.Afloat(v) ? "FLOATS AT" : "STANDS AT", $"{N0(high)} M"); else w.Row("HEIGHT", HudKm(high)).Row("OVER THE GROUND", HudKm(Math.Max(0, over)));
        if (!ground)
        {
            V3 seen = Turning.Seen(v); double up = M.Dot(v.Vel, g); w.Row("SPEED", $"{N0(Turning.Shown(c, v.Vel).Len)} M/S").Row(up >= 0 ? "CLIMBS" : "SINKS", $"{Math.Abs(up).ToString(Math.Abs(up) < 10 ? "0.0" : "N0", IC)} M/S");
            if (PlanetBody.Mu > 0 && !Low(v)) { var o = Turning.Stars(() => OrbitPlan.Of(v.ToWorld(v.CoM), v.Vel)); var q = new FcBox("ITS ORBIT"); l.Add(q); q.Row("LOWEST", HudKm(o.PeriAlt), o.PeriAlt < LaunchAutopilot.AirTop ? cWarn : null).Row("HIGHEST", o.Ecc < 1 ? HudKm(o.ApoAlt) : "AWAY"); if (o.Ecc < 1) q.Row("ONCE ROUND IN", FlightData.Time(o.Period)); q.Row("TILTED BY", $"{(Math.Acos(Math.Clamp(o.Normal.Y, -1, 1)) * 180 / Math.PI).ToString("0.0", IC)} DEG"); }
        }
        if (!mine) w.Row("FROM YOU", FcFar((c - me).Len));
        var s = new FcBox("THE SHIP"); l.Add(s); s.Row("WEIGHT", Mass.Text(v.Mass)).Row("BLOCKS", N0(v.Count)).Row("SIZE", $"{v.MaxX - v.MinX + 1} X {v.MaxY - v.MinY + 1} X {v.MaxZ - v.MinZ + 1} M"); if (shFd.Dv > 0) s.Row("DELTA-V LEFT", $"{N0(shFd.Dv)} M/S");
        foreach (var p in shFd.Props) if (p.Cap > 0) s.Row(p.Name.ToUpperInvariant() + (p.Thrusters ? " (THRUSTERS)" : ""), $"{Mass.Text(p.Kg)}, {p.Kg / p.Cap * 100:0}%", p.Kg / p.Cap < .1 ? cBad : null); int ports = VesselDocking.Ports(v).Count(); if (ports > 0) s.Row("DOCKING PORTS", $"{DockAutopilot.Free(v).Count} OF {ports} FREE"); s.Row("SEAT", Visit.HasSeat(v) ? "YES" : "NONE", Visit.HasSeat(v) ? null : cDim);
        return l;
    }
    static void ShipGo(Vessel v, bool seat) { ToggleMap(); if (!Progress.Not(NoTeleport)) Visit.Want(v, seat); } internal const string NoTeleport = "No teleporting in this world: fly there";

    /// <summary>The ships drawn where they are: those that stand on the ground as squares, on the side one sees.</summary>
    static void ShipMarks()
    {
        if (startScreen || mStar != mHome || mHere == null || mFlatOn && fBody != mHere) return; var drawn = new HashSet<Vessel>(mShips.Select(q => q.v)); bool close = mFlatOn ? fPpr > FlatFit * 3 : mHere.Px > 260 * S; var pick = ShipPicked;
        foreach (var v in Vessels.All)
        {
            if (drawn.Contains(v) || Pilot.V == v || !ShipShown(v)) continue; V3 p = Orrery.ToStar(v.ToWorld(v.CoM)); if (!close && v != pick || MapBehind(p) || !MapAt(p, out double x, out double y, out _) || !GIn(x, y)) continue; mShips.Add((v, x, y)); bool fly = !OrbitAutopilot.OnGround(v); var c = fly ? cGood : cWhite; double z = 2 * S; Rect(x - z - S, y - z - S, 2 * z + 2 * S, 2 * z + 2 * S, 0, 0, 0, .7f); Rect(x - z, y - z, 2 * z, 2 * z, c.R, c.G, c.B, 1);
        }
    }
    /// <summary>Their names, each once: the one picked, the one under the pointer, then those in flight and (from close by) on the ground, as far as there is room. What the mission's page names itself (the target to dock with) is left to it.</summary>
    static void ShipNames(Func<double, double, double, bool> free, Vessel over, bool dock)
    {
        var pick = ShipPicked; bool Named(Vessel v) => MsShown && v == dPick || DockAutopilot.V != null && v == DockAutopilot.Target;
        void Name(Vessel v, double x, double y, Col c, bool always) { string t = (v == over && dock ? "CLICK: DOCK WITH " : "") + v.Name.ToUpperInvariant(); if (Named(v)) return; if (free(x + 5 * fs, y, TextW(t, fs) + 4 * fs) || always) GText(t, x, y, c, always ? 1 : .85); }
        int Turn(Vessel v) => v == pick ? 0 : v == over ? 1 : OrbitAutopilot.OnGround(v) ? 3 : 2; bool close = mFlatOn ? fPpr > FlatFit * 20 : mHere != null && mDist < mHere.RadiusKm * 1.25;
        foreach (var (v, x, y) in mShips.OrderBy(q => Turn(q.v))) { int k = Turn(v); if (k < 2) MapRing(x, y, 6 * fs, k == 0 ? 1.6 * S : S, k == 0 ? cWarn : cWhite, 1); if (k < 3 || close) Name(v, x, y, k == 0 ? cWarn : k == 1 || k == 3 ? cWhite : cGood, k < 2); }
    }
}
