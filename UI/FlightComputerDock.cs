namespace CubePlanet;

/// <summary>
/// The flight computer's Docking page (VESSELS.md section 38), beside the globe: the vessels there are, the one picked with its orbit and ports,
/// whether the autopilot can get there and dock (what it costs, or why not), and the button that does it. The way is searched for on a worker
/// thread every few seconds while the page is open.
/// </summary>
public static partial class UI
{
    static Vessel dPick; static (int x, int y, int z)? dPort; static DockAutopilot.Verdict dSay; static MeetPlan.Way dWay; static Task<MeetPlan.Way> dJob; static Vessel dJobFor; static long dAt, dJobAt; static bool dAll, dFound;

    /// <summary>The way flown, or the one found for the vessel picked.</summary>
    static MeetPlan.Way FcDockWay(Vessel v) => DockAutopilot.V == v ? DockAutopilot.Way : dSay?.Way;
    static List<Vessel> FcDockList(Vessel v) => Vessels.All.Where(o => o != v && !Bearings.IsRing(o) && (dAll || VesselDocking.Ports(o).Any())).OrderBy(o => (o.ToWorld(o.CoM) - v.ToWorld(v.CoM)).Len).ToList();
    static void FcAskDock(Vessel v, long now)
    {
        if (dPick != null && !Vessels.All.Contains(dPick)) { dPick = null; dSay = null; dWay = null; dPort = null; dFound = false; }
        if (dPick == null && DockAutopilot.V != v) { dPick = FcDockList(v).FirstOrDefault(o => DockAutopilot.Free(o).Any() && !OrbitAutopilot.OnGround(o)); dAt = 0; dFound = false; dWay = null; } if (DockAutopilot.V == v && dPick != DockAutopilot.Target) { dPick = DockAutopilot.Target; dSay = null; }
        if (dPick == null || DockAutopilot.V == v) return;
        if (dJob is { IsCompleted: true }) { if (dJobFor == dPick && dJob.IsCompletedSuccessfully) { dWay = dJob.Result; dFound = true; dAt = 0; } dJob = null; }
        if (now < dAt) return; dAt = now + 1000; bool fixedNo = DockAutopilot.Cant(v, dPick, fd) != null; if (!fixedNo && dJob == null && (now > dJobAt || dJobFor != dPick)) { var a = DockAutopilot.AskOf(v, dPick); dJobFor = dPick; dJobAt = now + 4000; dJob = Task.Run(() => DockAutopilot.Find(a)); }
        if (fixedNo || dFound) dSay = DockAutopilot.Look(v, dPick, fd, dWay, true);
    }
    static void FcChoose(Vessel o) { if (dPick == o) return; dPick = o; dPort = null; dSay = null; dWay = null; dFound = false; dAt = 0; }

    static string FcFar(double m) => m < 10000 ? N0(m) + " M" : (m / 1000).ToString("N1", IC) + " KM";
    static List<FcBox> FcDockBoxes(Vessel v, V3 r, bool ground)
    {
        var res = new List<FcBox>(); FcFlying(v, res); bool busy = EngineGroups.Auto(v);
        if (DockAutopilot.V == null && DockAutopilot.Phase == DockAutopilot.Done && DockAutopilot.State.StartsWith("DOCKED")) { var d = new FcBox("DOCKING AUTOPILOT"); res.Add(d); FcWrap(d, DockAutopilot.State, cGood); }
        var l = new FcBox("DOCK WITH (CLICK ONE)"); res.Add(l); var list = FcDockList(v); if (list.Count == 0) l.Note("NO OTHER VESSEL WITH A DOCKING PORT");
        foreach (var o in list.Take(12))
        {
            var c = o; l.Draw(1.25, (x, y, w) =>
            {
                bool on = c == dPick, hot = In(x - 2 * fs, y - 1.5 * fs, w + 4 * fs, 12 * fs); if (FcPress == "PICK " + c.Name) { mx = x + 4; my = y + 2; clicked = true; FcPress = null; hot = true; } if (on || hot) Rect(x - 2 * fs, y - 1.5 * fs, w + 4 * fs, 12 * fs, cBlue.R, cBlue.G, cBlue.B, on ? .3f : .14f);
                string right = OrbitAutopilot.OnGround(c) ? "LANDED" : !DockAutopilot.Free(c).Any() ? "NO FREE PORT" : FcFar((c.ToWorld(c.CoM) - r).Len); int n = Math.Max(4, (int)((w - TextW(right, fs)) / (GW * fs)) - 2); string nm = c.Name.ToUpperInvariant(); Text(nm.Length > n ? nm[..n] : nm, x, y, fs, cWhite.R, cWhite.G, cWhite.B); Text(right, x + w - TextW(right, fs), y, fs, cDim.R, cDim.G, cDim.B);
                if (hot && clicked) { clicked = false; if (!busy) FcChoose(c); }
            });
        }
        if (list.Count > 12) l.Note($"AND {list.Count - 12} MORE, FARTHER AWAY"); int hidden = Vessels.All.Count(o => o != v && !Bearings.IsRing(o) && !VesselDocking.Ports(o).Any()); if (hidden > 0) l.Buttons((dAll ? "ONLY THOSE WITH PORTS" : $"SHOW {hidden} WITHOUT A PORT", false, () => dAll = !dAll));
        if (dPick is not { } t) return res;
        var a = new FcBox("CAN THE AUTOPILOT DOCK THERE?"); res.Add(a);
        if (DockAutopilot.V == v) { a.Note("IT IS ON ITS WAY", cGood); if (DockAutopilot.Way is { } fw) FcDockPlan(a, fw, false); }
        else if (dSay is not { } q) a.Note("LOOKING FOR THE CHEAPEST WAY...", cWarn);
        else
        {
            FcWrap(a, q.Ok ? "YES" : "NO: " + q.Why, q.Ok ? cGood : cBad);
            if (q.Dv > 0)
            {
                a.Row("SPEED CHANGE NEEDED", $"{N0(q.Dv)} M/S").Row("THE SHIP HAS", $"{N0(q.Have)} M/S", q.Have < q.Dv ? cBad : null).Row("LEFT AFTER", $"{N0(Math.Max(0, q.Left))} M/S").Row("TAKES ABOUT", FlightData.Time(q.Time));
                if (q.LongestBurn > 0) a.Row("LONGEST BURN", FlightData.Time(q.LongestBurn)); if (q.Direct) a.Gap().Note("STRAIGHT UP FROM THE PAD, TIMED TO MEET IT", cWhite); else if (q.Close) a.Gap().Note("CLOSE BY: STRAIGHT TO THE APPROACH", cWhite); else if (q.Way != null) { a.Gap(); FcDockPlan(a, q.Way, q.FromPad); }
            }
            if (!double.IsInfinity(q.Thrusters) && q.Distance > 0) a.Row("THRUSTERS HAVE / NEED", $"{q.Thrusters.ToString("0.0", IC)} / {(DockAutopilot.ThrustersNeeded(t) + .5).ToString("0.0", IC)} M/S", q.Thrusters < DockAutopilot.ThrustersNeeded(t) + .5 ? cBad : null);
            if (q.Ok && !busy) a.Buttons((q.FromPad ? "LAUNCH AND DOCK" : "FLY THERE AND DOCK", q.FromPad, () => Note(DockAutopilot.Start(v, t, dPort, out string why) ? why : "Docking autopilot: " + why, 5))); else if (busy) a.Note("AN AUTOPILOT IS FLYING: STOP IT FIRST", cWarn);
        }
        var b = new FcBox(t.Name.ToUpperInvariant()); res.Add(b); V3 rt = t.ToWorld(t.CoM); var br = Bearings.Of(t); double kg = t.Mass + (br != null ? br.Ring.Mass : 0); b.Row("DISTANCE", FcFar((rt - r).Len)).Row("MASS", FcT(kg)); if (br != null) b.Row("A RING STATION, TURNING", $"{Math.Abs(br.Rate) * 60 / (2 * Math.PI):0.00} RPM");
        if (OrbitAutopilot.OnGround(t)) b.Row("OVER", FcLatLon(Turning.ToGround(rt))).Note("ON THE GROUND");
        else
        {
            var e = OrbitPlan.Of(rt, t.Vel); b.Row("LOWEST / HIGHEST POINT", $"{(e.PeriAlt / 1000).ToString("0.0", IC)} / {(e.Ecc < 1 ? (e.ApoAlt / 1000).ToString("N1", IC) : "-")} KM", e.PeriAlt < LaunchAutopilot.AirTop ? cBad : null).Row("TILT", FcDeg(e.Inc)); if (e.Ecc < 1) b.Row("ONCE ROUND", FlightData.Time(e.Period));
            if (!ground) { V3 n = M.Nrm(M.Cross(r, v.Vel)); b.Row("SPEED PAST YOU", $"{(t.Vel - v.Vel).Len.ToString("N1", IC)} M/S").Row("ORBITS TILTED APART", FcDeg(Math.Acos(Math.Clamp(M.Dot(n, e.Normal), -1, 1)))).Row("IT IS AHEAD OF YOU BY", FcDeg(LaunchAutopilot.Ahead(r, rt, n))); }
        }
        var ports = VesselDocking.Ports(t).ToList(); var mine = VesselDocking.Ports(v).FirstOrDefault(); if (ports.Count == 0) b.Note("NO DOCKING PORTS", cBad); var free = DockAutopilot.Free(t); b.Row("DOCKING PORTS", $"{ports.Count}, {free.Count} FREE", free.Count == 0 ? cBad : cGood);
        if (mine != null) b.Row("YOUR PORT", $"{mine.Size} X {mine.Size} M"); int no = 0;
        if (free.Count > 1)
        {
            b.Gap().Note("WHICH PORT (CLICK)"); b.Draw(1.2, (x, y, w) => { if (FcButton(x, y - 1.5 * fs, w, "THE NEAREST", dPort == null ? cBlue : cWhite, dPort == null)) dPort = null; });
            foreach (var p in free.Take(8)) { int k = ++no; var at = (p.X, p.Y, p.Z); bool fit = mine == null || p.Size == mine.Size; b.Draw(1.2, (x, y, w) => { if (FcButton(x, y - 1.5 * fs, w, $"PORT {k}: {p.Size} X {p.Size}, {FcWay(t, p)}{(fit ? "" : " (DOES NOT FIT)")}", !fit ? cDim : dPort == at ? cBlue : cWhite, dPort == at) && fit) dPort = at; }); }
        }
        return res;
    }
    /// <summary>Which way a port faces, as seen from the vessel's own up (its nose).</summary>
    static string FcWay(Vessel t, VesselDocking.Port p) { V3 n = p.N; double ax = Math.Abs(n.X), ay = Math.Abs(n.Y), az = Math.Abs(n.Z); return (ay >= ax && ay >= az ? n.Y > 0 ? "NOSE" : "TAIL" : ax >= az ? n.X > 0 ? "RIGHT SIDE" : "LEFT SIDE" : n.Z > 0 ? "TOP SIDE" : "BOTTOM SIDE") + $", {p.C.Y - t.SMinY:0} M UP"; }
    static void FcDockPlan(FcBox a, MeetPlan.Way w, bool pad)
    {
        int i = 0; if (pad) a.Note("FIRST: THE LAUNCH, INTO ITS PLANE", cWhite); double t0 = w.Orbit?.Time ?? 0, gone = DockAutopilot.V != null ? DockAutopilot.Clock : 0; string When(double t) => DockAutopilot.V != null ? "" : pad ? "   AFTER THE LAUNCH" : "   IN " + FlightData.Time(t); _ = gone;
        if (w.Orbit != null) foreach (var b in w.Orbit.Burns.Take(6)) { a.Note($"{++i}. {b.What}", cWhite); a.Row(When(b.T), $"{b.Dv.Len.ToString("0.0", IC)} M/S"); }
        a.Note($"{++i}. BURN TOWARD IT", cWhite); a.Row(When(t0 + w.Meet.T), $"{w.Meet.Dv1.ToString("0.0", IC)} M/S"); a.Note($"{++i}. MATCH ITS SPEED, 3 KM BEHIND", cWhite); a.Row(When(t0 + w.Meet.Time), $"{w.Meet.Dv2.ToString("0.0", IC)} M/S"); a.Note($"{++i}. COME IN AND DOCK", cWhite); a.Row("", $"ABOUT {DockAutopilot.ApproachDv:0} M/S");
    }

    /// <summary>Over the globe: both orbits, the waiting orbit, the way over and where the two meet.</summary>
    static void FcOverDock(Vessel v, V3 r, V3 vel, OrbitPlan.Elements el, bool ground, OrbitPlan.Plan plan)
    {
        double lw = 1.6 * S; if (!ground) GPath(GOrbit(r, vel), lw, cBlue, .95); var w = FcDockWay(v); bool flying = DockAutopilot.V == v;
        if (dPick is { } t) { V3 rt = t.ToWorld(t.CoM); if (!OrbitAutopilot.OnGround(t)) GPath(GOrbit(rt, t.Vel), lw, cGood, .95); GDot(rt, 4 * fs, cGood, t.Name.ToUpperInvariant(), true); }
        if (plan != null && (!flying || OrbitAutopilot.V == v)) for (int i = 0; i < plan.Burns.Count; i++) { var b = plan.Burns[i]; GPath(GOrbit(b.R, b.VAfter), S, cWhite, .45, true); GDot(b.R, 3 * fs, cBad, $"BURN {i + 1}", true); }
        if (w?.Meet is { Fly: > 0 } m && (!flying || DockAutopilot.Phase != DockAutopilot.Near))
        {
            bool away = flying && DockAutopilot.Phase is DockAutopilot.Coast or DockAutopilot.Fixing or DockAutopilot.Matching; var ps = new List<V3>(); V3 a = m.R, b = m.VAfter; double mu = PlanetBody.Mu; for (int i = 0; i <= 90; i++) ps.Add(Kepler.Propagate(a, b, mu, m.Fly * i / 90).r);
            GPath(ps, lw, cWarn, .95); if (!away) GDot(m.R, 3 * fs, cBad, "LEAVE", true); GDot(m.At, 3.5 * fs, cWarn, "MEET IT", true);
        }
        foreach (var o in Vessels.All) if (o != v && o != dPick && o.Count >= 20 && !Bearings.IsRing(o) && (dPick == null || (o.ToWorld(o.CoM) - dPick.ToWorld(dPick.CoM)).Len > 20000) && VesselDocking.Ports(o).Any()) GDot(o.ToWorld(o.CoM), 2 * fs, cDim, o.Name.ToUpperInvariant());
        GDot(r, 3.5 * fs, cWhite, fd.Name.ToUpperInvariant());
    }
}
