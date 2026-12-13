namespace CubePlanet;

/// <summary>
/// Leaving a vessel just undocked from (VESSELS.md sections 32 and 34), before an autopilot turns or burns: on RCS alone, the attitude held, along
/// a ring station's turning axis away from its ring (else straight away from the other's middle) until clear of every vessel's reach, then a
/// push back along the orbit (a push out of the orbit's plane alone swings back through the station half a turn later).
/// </summary>
public sealed class Separation
{
    /// <summary>How fast it backs off (m/s); how far off it turns; the push back along the orbit (m/s: it drifts about three
    /// times that apart, over 1.5 km by the time it would be back).</summary>
    public const double Speed = 1, Clear = 250, AlongSpeed = .7;
    public readonly Vessel V, Away; readonly V3 from, dir; bool leaving; double clock; public string State = "";
    Separation(Vessel v, Vessel away)
    {
        V = v; Away = away; from = v.ToWorld(v.CoM) - away.ToWorld(away.CoM); dir = M.Nrm(from);
        if (Bearings.Of(away) is { } br) { V3 ax = M.Nrm(br.Axis); dir = M.Dot(v.ToWorld(v.CoM) - br.Ring.ToWorld(br.Ring.CoM), ax) >= 0 ? ax : -ax; } // (anywhere else its band, 200 m out, or a spoke sweeps through)
    }
    /// <summary>The leaving to do before v moves on its own: null when no vessel's bounds touch its.</summary>
    public static Separation For(Vessel v)
    {
        foreach (var o in Vessels.All) if (o != v && (o.BoundsCentre - v.BoundsCentre).Len < o.BoundsRadius + v.BoundsRadius + 20) return new Separation(v, o);
        return null;
    }
    /// <summary>One tick; true when it is done (note: what to log).</summary>
    public bool Step(double dt, Action<string> note)
    {
        clock += dt; var v = V; var o = Away; V3 com = v.ToWorld(v.CoM), vel = v.Vel; bool there = Vessels.All.Contains(o); double moved = there ? (com - o.ToWorld(o.CoM) - from).Len : 0;
        bool clear = Vessels.All.All(q => q == v || q.Count == 0 || (com - q.BoundsCentre).Len > q.BoundsRadius + v.BoundsRadius + 20 || VesselContacts.OutsideRingOf(q, v));
        if (there && !leaving && moved > Clear && clear) { leaving = true; note($"{moved:0} m out: on along the orbit, or it would swing back to it"); }
        V3 back = -M.Nrm(there ? o.Vel : vel); 
        // (the push as it stays in the orbit's energy: the speed itself turns away into height as fast as a heavy ship's thrusters build it, and they
        // burnt all their hydrogen after it)
        double pushed = 0; if (there) { V3 oc = o.ToWorld(o.CoM); double mu = VesselPhysics.RailMu; pushed = (o.Vel.Len2 / 2 - mu / oc.Len - vel.Len2 / 2 + mu / com.Len) / Math.Max(1, vel.Len); }
        bool off = leaving && (!there || pushed > AlongSpeed);
        v.Throttle = 0; v.Pitch = v.Yaw = v.Roll = 0; v.RcsTurn = new V3();
        if (!there || off || clock > 1200) { v.Trans = new V3(); note($"{moved:0} m from where it undocked, {(clear ? "clear of" : "STILL NEAR")} {o.Name}"); return true; }
        V3 dv = o.Vel + dir * Speed - vel; dv -= dir * Math.Min(0, M.Dot(dv, dir)); // (never back toward it)
        if (leaving) dv = back;
        if (dv.Len < .05) v.Trans = new V3(); else { V3 loc = new(M.Dot(dv, v.Ex), M.Dot(dv, v.Ey), M.Dot(dv, v.Ez)); v.Trans = loc / Math.Max(Math.Abs(loc.X), Math.Max(Math.Abs(loc.Y), Math.Abs(loc.Z))); }
        State = $"{moved:0} M FROM WHERE IT UNDOCKED{(clear ? "" : ", NOT CLEAR YET")}{(leaving ? $", PUSHING BACK ALONG THE ORBIT: {pushed:0.00} OF {AlongSpeed:0.0} M/S" : "")}"; return false;
    }
}
