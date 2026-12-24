namespace CubePlanet;

/// <summary>
/// The turning of the world one is on about its axis (VESSELS.md section 67). A planet turns once in its own day, a moon once a month (it keeps
/// one side to its planet). There is one clock: the ships', time warp included; the sun, the moons and the ground under a ship all go by it, on
/// the ground as in orbit. Worlds saved before 2026-12-22 don't turn (<see cref="On"/> is false, everything here does nothing): their sky goes
/// round once a "day length" of the settings, and stands still for whoever is over the air.
/// <para><b>Two views.</b> The blocks can't move, so the world's axes stay fixed to its ground, and speeds (<see cref="Vessel.Vel"/>, <see
/// cref="Vessel.AngVel"/>) are against the ground: what contacts, wheels and the air need. An orbit lies still among the stars, not over the
/// ground, so whatever deals with orbits works in the stars' view: <see cref="Stars{T}"/> turns every vessel into axes that don't turn, with
/// their speeds in them, runs its work and turns them back. In there <see cref="W"/> is 0 and the ground moves (<see cref="GroundVel"/>).</para>
/// <para><b>What the ships feel</b>: their orbits are turned back as the ground turns on (<see cref="Kepler.Advance"/>); low down, where they fly
/// step by step, <see cref="Pull"/> is what a turning ground makes of a straight path.</para>
/// </summary>
public static class Turning
{
    /// <summary>Do the bodies of this save turn? Set for new worlds, saved with them.</summary>
    public static bool On;
    static V3 rate; static bool stars;
    /// <summary>How this world turns now (rad/s about its axis, the world's axes); nothing in the stars' view, whose axes don't.</summary>
    public static V3 W => stars ? new V3() : rate;
    /// <summary>The same whatever the view (the world's axes).</summary>
    public static V3 Rate => rate;
    static bool Moves => rate.Len2 > 0;
    /// <summary>Is this the stars' view?</summary>
    public static bool InStars => stars;

    /// <summary>The world turns at this rate from now on. carry: what flies keeps its speed among the stars (a moon goes round faster while it is
    /// near its planet).</summary>
    internal static void Set(V3 w, bool carry)
    {
        V3 d = rate - w; rate = w; if (!carry || d.Len2 == 0) return;
        foreach (var v in Vessels.All) if (!v.Asleep && v.Count > 0) { v.Vel += M.Cross(d, v.ToWorld(v.CoM)); v.AngVel += d; }
        foreach (var b in Bearings.All) { b.Hr += b.Ia * M.Dot(b.Axis, d); b.Vcom += M.Cross(d, Bearings.Body(b).com); }
        if (PlayerPhysics.P.space) PlayerPhysics.P.vel += M.Cross(d, PlayerPhysics.P.p);
    }

    // ---------- speeds
    /// <summary>The speed among the stars of what moves with vel against the ground at p (in the stars' view: it is that already).</summary>
    public static V3 Seen(V3 p, V3 vel) => vel + M.Cross(W, p);
    public static V3 Seen(Vessel v) => Seen(v.ToWorld(v.CoM), v.Asleep && !stars ? new V3() : v.Vel);
    /// <summary>The other way: the speed against the ground.</summary>
    public static V3 Against(V3 p, V3 seen) => seen - M.Cross(W, p);
    /// <summary>How fast the ground (and its air) moves at p, in the view one is in: not at all in the world's own.</summary>
    public static V3 GroundVel(V3 p) => stars ? M.Cross(Orrery.ToStars(rate), p) : new V3();
    /// <summary>A vessel's speed against the ground, whatever the view.</summary>
    public static V3 OverGround(Vessel v) => v.Vel - GroundVel(v.ToWorld(v.CoM));
    /// <summary>What a turning ground makes of a straight path (m/s^2): outward from the axis, and sideways to the way it goes.</summary>
    public static V3 Pull(V3 p, V3 vel) { V3 w = W; return w.Len2 == 0 ? new V3() : M.Cross(w, vel) * -2 - M.Cross(w, M.Cross(w, p)); }
    /// <summary>A place on the ground so many seconds from now, in the view one is in.</summary>
    public static V3 Later(V3 p, double seconds) { if (!stars || !Moves) return p; V3 w = Orrery.ToStars(rate); return M.Rot(p, w / w.Len, w.Len * seconds); }
    /// <summary>A point or direction of the ground as the view one is in has it, and back.</summary>
    public static V3 FromGround(V3 p) => stars ? Orrery.ToStars(p) : p;
    public static V3 ToGround(V3 p) => stars ? Orrery.FromStars(p) : p;

    /// <summary>A place or direction of the stars' view as the world's own axes have it now (from outside that view).</summary>
    public static V3 OfStars(V3 p) => !stars && Moves ? Orrery.FromStars(p) : p;
    /// <summary>The other way: one of the view one is in, in the stars' axes.</summary>
    public static V3 ToStars(V3 p) => !stars && Moves ? Orrery.ToStars(p) : p;

    /// <summary>The attitude of what turns at w (against the ground) after dt s: its own turning among the stars, then the ground's under it.</summary>
    internal static void Back(ref V3 x, ref V3 y, ref V3 z, double dt) { V3 w = W; if (w.Len2 == 0) return; V3 a = w / w.Len; double an = -w.Len * dt; x = M.Rot(x, a, an); y = M.Rot(y, a, an); z = M.Rot(z, a, an); }
    internal static V3 Back(V3 p, double dt) { V3 w = W; return w.Len2 == 0 ? p : M.Rot(p, w / w.Len, -w.Len * dt); }
    /// <summary>A pair on a bearing in its flight: its own step run as if nothing turned, then the ground turned on under it.</summary>
    internal static void Still(Bearing b, double dt, Action step)
    {
        V3 w = W; if (w.Len2 == 0) { step(); return; }
        var s = b.Spine; b.Hr += b.Ia * M.Dot(b.Axis, w); s.AngVel += w; b.Vcom += M.Cross(w, Bearings.Body(b).com);
        stars = true; try { step(); } finally { stars = false; }
        var (_, com, _) = Bearings.Body(b); double rate0 = b.Rate; V3 spinUp = b.Ring.AngAcc; com = Back(com, dt); Back(ref s.Ex, ref s.Ey, ref s.Ez, dt); VesselPhysics.Orthonormalise(s); s.AngVel = Back(s.AngVel, dt) - w; s.Rail?.Turn(w, -dt); s.Accel = Back(s.Accel, dt); s.AngAcc = Back(s.AngAcc, dt);
        b.Vcom = Back(b.Vcom, dt) - M.Cross(w, com); b.Hr -= b.Ia * M.Dot(b.Axis, w); Bearings.Settle(b, com); b.Place(b.Vcom, com, rate0, 0, s.AngAcc); b.Ring.AngAcc = Back(spinUp, dt);
    }

    // ---------- the stars' view
    readonly record struct State(V3 Pos, V3 Vel, V3 Ang, V3 X, V3 Y, V3 Z)
    {
        public static State Of(Vessel v) => new(v.Pos, v.Vel, v.AngVel, v.Ex, v.Ey, v.Ez);
        static bool Eq(V3 a, V3 b) => a.X == b.X && a.Y == b.Y && a.Z == b.Z;
        public bool Same(State o) => Eq(Pos, o.Pos) && Eq(Vel, o.Vel) && Eq(Ang, o.Ang) && Eq(X, o.X) && Eq(Y, o.Y) && Eq(Z, o.Z);
        public void Give(Vessel v) { v.Pos = Pos; v.Vel = Vel; v.AngVel = Ang; v.Ex = X; v.Ey = Y; v.Ez = Z; }
    }
    static readonly Dictionary<Vessel, (State ground, State stars)> both = new(); static int depth;
    /// <summary>Every vessel (one that came to be meanwhile too) turned into the other view. One nothing has touched since comes back exactly as it was.</summary>
    static void Swap(bool to)
    {
        V3 wq = Orrery.ToStars(rate); stars = to;
        foreach (var v in Vessels.All)
        {
            var now = State.Of(v); if (both.TryGetValue(v, out var b) && now.Same(to ? b.ground : b.stars)) { (to ? b.stars : b.ground).Give(v); continue; }
            V3 com = v.ToWorld(v.CoM); State o;
            if (to) { V3 u = now.Vel + M.Cross(rate, com), w = now.Ang + rate; o = new(Orrery.ToStars(now.Pos), Orrery.ToStars(u), Orrery.ToStars(w), Orrery.ToStars(now.X), Orrery.ToStars(now.Y), Orrery.ToStars(now.Z)); both[v] = (now, o); }
            else { V3 u = now.Vel - M.Cross(wq, com), w = now.Ang - wq; o = new(Orrery.FromStars(now.Pos), Orrery.FromStars(u), Orrery.FromStars(w), Orrery.FromStars(now.X), Orrery.FromStars(now.Y), Orrery.FromStars(now.Z)); both[v] = (o, now); }
            o.Give(v);
        }
    }
    static T In<T>(bool to, Func<T> f)
    {
        if (!Moves || stars == to) return f(); if (depth++ == 0) both.Clear();
        Swap(to); try { return f(); } finally { Swap(!to); depth--; }
    }
    /// <summary>f run in the stars' view: the vessels' places, speeds and attitudes in axes that don't turn.</summary>
    public static T Stars<T>(Func<T> f) => In(true, f);
    public static void Stars(Action f) => In(true, () => { f(); return 0; });
    /// <summary>f run in the ground's view (from within the stars').</summary>
    public static T Ground<T>(Func<T> f) => In(false, f);
    public static void Ground(Action f) => In(false, () => { f(); return 0; });

    /// <summary>The speed to show: against the ground low down, over the air the one among the stars (what an orbit goes by).</summary>
    public static V3 Shown(V3 p, V3 vel) => World.Void || p.Len - World.R > LaunchAutopilot.AirTop ? Seen(p, vel) : vel;

    // ---------- how long
    static string Hours(double s) => s < 6000 ? $"{s / 60:0} MIN" : s < 36000 ? $"{s / 3600:0.0} HOURS ({s / 60:0} MIN)" : $"{(s / 3600).ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} HOURS";
    /// <summary>How long a body's day is, in real time.</summary>
    public static string DayText(PlanetDef d) => double.IsInfinity(SunDay(d)) ? "NONE: ONE SIDE ALWAYS TO ITS STAR" : Hours(SunDay(d));
    /// <summary>How long a planet's year is: in real time, and how many of its own days.</summary>
    public static string YearText(PlanetDef d) { double n = d.GameYear / SunDay(d); return Hours(d.GameYear) + (n > 0 ? $" = {n.ToString(n < 10 ? "0.0" : "N0", System.Globalization.CultureInfo.InvariantCulture)} OF ITS DAYS" : ""); }
    /// <summary>A body's day from noon to noon in the game's seconds (none: it keeps a side to its star).</summary>
    public static double SunDay(PlanetDef d) { var p = d.Round?.Planet ?? d; double r = 1 / d.TurnHours - Math.Sign(Math.Cos(p.Tilt * Math.PI / 180)) / p.YearHours; return d.Locked || Math.Abs(r) < 1e-9 ? double.PositiveInfinity : Math.Abs(1 / r) * 3600 / Math.Sqrt(d.Scale); }
    /// <summary>A day on the ground here in real seconds without time warp: this world's own, or the settings' where it doesn't turn.</summary>
    public static double DaySeconds => On ? SunDay(World.Planet) : Settings.SET.day;
}
