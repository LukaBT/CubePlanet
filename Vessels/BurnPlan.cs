using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// The burns a player plans for a ship (VESSELS.md section 77), on the universe map: each at a moment of its orbit, with so much speed added along its way, across its orbit and away from the planet.
/// The orbit after it is known before anything burns. They are flown by hand (the ball marks where to point, BURN holds the ship there, the engines stop when the push is made) or by the orbit
/// autopilot (<see cref="OrbitAutopilot.StartOwn"/>).
/// <para>A burn counts down with its ship's own time. Until it begins it is a push against the way the ship flies there; from then on the orbit after it is held fast
/// (<see cref="Burn.Goal"/>), and what is left to do is what still parts the ship from it: a long burn turns with the orbit instead of ending beside it.</para>
/// </summary>
public static class BurnPlan
{
    public sealed class Burn
    {
        /// <summary>Seconds till its middle; the speed it adds (m/s): along the way (less than 0: against it), to the orbit's normal, away from the planet.</summary>
        public double In, Along, Normal, Out;
        public double Dv => Math.Sqrt(Along * Along + Normal * Normal + Out * Out);
        /// <summary>Begun: where and how fast the orbit after it goes at its middle (the stars' axes).</summary>
        internal (V3 r, V3 v)? Goal;
        /// <summary>The same as it was just before the engines lit: the first tick's push is part of the burn.</summary>
        internal (V3 r, V3 v)? Ready;
        internal double Least = double.MaxValue, Idle, Len; internal long LenAt; internal bool Told; internal V3 Aim;
    }
    /// <summary>A burn on the way flown: where, the velocity before and after it.</summary>
    public readonly record struct Leg(Burn Burn, V3 R, V3 Before, V3 After);
    public const int Most = 8;
    static double Mu => VesselPhysics.RailMu > 0 ? VesselPhysics.RailMu : PlanetBody.Mu;

    // ---------- the way with its burns
    /// <summary>Can burns be planned for it: it flies, and something pulls on it.</summary>
    public static bool Can(Vessel v) => v is { Count: > 0, Asleep: false } && Mu > 0 && !OrbitAutopilot.OnGround(v) && !MoonPilot.Tiny(World.Planet);
    /// <summary>Where the ship is and how fast it goes among the stars, in the axes of the view one is in.</summary>
    public static (V3 r, V3 v) Now(Vessel v) => (v.ToWorld(v.CoM), Turning.Seen(v));
    /// <summary>What a burn adds at r to v.</summary>
    static V3 Push(Burn b, V3 r, V3 v) { V3 P(int mode, double by) => by == 0 ? new V3() : (Pointing.Of(mode, r, v, v) ?? new V3()) * by; return P(Pointing.Along, b.Along) + P(Pointing.Normal, b.Normal) + P(Pointing.Out, b.Out); }
    public static List<Leg> Legs(Vessel v)
    {
        var l = new List<Leg>(); if (v.Burns is not { Count: > 0 } bs) return l; var (r, w) = Now(v); double t = 0;
        foreach (var b in bs) { (r, w) = Kepler.Propagate(r, w, Mu, b.In - t); t = b.In; V3 after = w + Push(b, r, w); if (b.Goal is { } g) { r = Turning.OfStars(g.r); after = Turning.OfStars(g.v); } l.Add(new(b, r, w, after)); w = after; } return l;
    }
    /// <summary>The way just before a burn (number i), and at how many seconds from now it begins.</summary>
    public static (V3 r, V3 v, double t) Before(Vessel v, int i) { if (i <= 0) { var (r, w) = Now(v); return (r, w, 0); } var l = Legs(v)[Math.Min(i, v.Burns.Count) - 1]; return (l.R, l.After, l.Burn.In); }
    /// <summary>The push of the next burn that is still to make.</summary>
    public static V3 Left(Vessel v)
    {
        if (v.Burns is not { Count: > 0 } bs) return new V3(); var (r, w) = Now(v); if (bs[0].Goal is { } g) return Wanted(Turning.OfStars(g.r), Turning.OfStars(g.v), r) - w;
        (r, w) = Kepler.Propagate(r, w, Mu, bs[0].In); return Push(bs[0], r, w);
    }
    /// <summary>The velocity over the place r is over for the orbit through g with speed gv. A burn takes a while, and the ship is by then a little higher or lower than that orbit is there: as much
    /// faster or slower as makes up for it, so that it goes as high and comes round as fast (500 m/s to the Moon in 8 s: 0.7 m/s, 600 km there).</summary>
    static V3 Wanted(V3 g, V3 gv, V3 r)
    {
        V3 over = OrbitPlan.VelocityOver(g, gv, r), h = M.Cross(g, gv), n = M.Nrm(h), u = M.Nrm(r - n * M.Dot(r, n)), ev = M.Cross(gv, h) / Mu - g / g.Len; double there = h.Len2 / Mu / (1 + M.Dot(ev, u)); if (!(there > 0) || Math.Abs(there / r.Len - 1) > .2) return over;
        double s = 1 + 2 * Mu * (1 / r.Len - 1 / there) / over.Len2; return s > 0 ? over * Math.Sqrt(s) : over;
    }
    /// <summary>The way the next burn pushes (null: there is none, or it has no speed yet). At its end the way it had: the last few centimetres a second point anywhere.</summary>
    public static V3? Dir(Vessel v) { if (v.Burns is not { Count: > 0 } bs) return null; if (bs[0].Goal != null && bs[0].Aim.Len > 0) return Turning.OfStars(bs[0].Aim); V3 d = Left(v); return d.Len < .01 ? null : M.Nrm(d); }
    /// <summary>How long it burns (s; an estimate, the lit engines' or the next stage's; 0: it has none).</summary>
    public static double Length(Vessel v, Burn b)
    {
        long now = Environment.TickCount64; if (now < b.LenAt) return b.Len; b.LenAt = now + 250; double t = OrbitAutopilot.BurnTime(v, b.Goal != null ? Left(v).Len : b.Dv); return b.Len = double.IsFinite(t) ? t : 0;
    }
    /// <summary>Seconds till the engines have to light.</summary>
    public static double Start(Vessel v, Burn b) => b.In - (b.Goal != null ? 0 : Length(v, b) / 2);
    /// <summary>For the ball: the next burn's direction, speed, seconds till it starts.</summary>
    internal static (V3 dir, double dv, double inS)? Coming(Vessel v) => v.Burns is not { Count: > 0 } bs || Dir(v) is not { } d ? null : (d, Left(v).Len, bs[0].Goal != null ? 0 : Math.Max(0, Start(v, bs[0])));

    // ---------- planning
    public static Burn Add(Vessel v, double inS) { var l = v.Burns ??= new(); if (l.Count >= Most) return null; var b = new Burn { In = inS }; l.Add(b); Changed(v, b); return b; }
    public static void Remove(Vessel v, Burn b) { v.Burns?.Remove(b); if (v.Burns is { Count: 0 }) v.Burns = null; Changed(v, null); }
    public static void Clear(Vessel v) { v.Burns = null; Changed(v, null); }
    /// <summary>After a change by hand: in order again, and an autopilot that flies them thinks again.</summary>
    public static void Changed(Vessel v, Burn b)
    {
        if (v.Burns != null) foreach (var q in v.Burns) q.Ready = null; if (b != null) { if (b.Goal != null) Loose(v); b.LenAt = 0; b.Told = false; } v.Burns?.Sort((p, q) => p.In.CompareTo(q.In)); if (v.Burns == null) { Warp = false; if (v.HoldTo == Pointing.Burn) Pointing.Stop(v); } if (OrbitAutopilot.Flies(v)) OrbitAutopilot.Again();
    }
    /// <summary>A burn made the push that turns the velocity before it into this one.</summary>
    public static void Set(Burn b, Leg at, V3 after) { V3 d = after - at.Before; double On(int mode) => Pointing.Of(mode, at.R, at.Before, at.Before) is { } u ? M.Dot(d, u) : 0; b.Along = On(Pointing.Along); b.Normal = On(Pointing.Normal); b.Out = On(Pointing.Out); }
    /// <summary>Begun and left off: what is missing is the burn now.</summary>
    static void Loose(Vessel v) { var b = v.Burns[0]; if (b.Goal is not { } g) return; var (r, w) = Now(v); (r, w) = Kepler.Propagate(r, w, Mu, b.In); Set(b, new(b, r, w, w), Turning.OfStars(g.v)); b.Goal = b.Ready = null; b.Least = double.MaxValue; b.Idle = 0; b.LenAt = 0; }
    /// <summary>It begins: the orbit after it stands from now on.</summary>
    internal static void Hold(Vessel v) { if (v.Burns is not { Count: > 0 } bs || bs[0].Goal != null) return; var l = Legs(v)[0]; bs[0].Aim = Turning.ToStars(M.Nrm(l.After - l.Before)); bs[0].Goal = bs[0].Ready ?? (Turning.ToStars(l.R), Turning.ToStars(l.After)); bs[0].Least = double.MaxValue; bs[0].Idle = 0; }
    internal static void Drop(Vessel v) { if (v.Burns is not { Count: > 0 } bs) return; bs.RemoveAt(0); if (bs.Count == 0) v.Burns = null; }
    /// <summary>Too late for it this time: all of them a round later, as often as it takes to have so many seconds. False: the ship does not come round again.</summary>
    internal static bool Later(Vessel v, double lead)
    {
        if (v.Burns is not { Count: > 0 } bs) return true; Loose(v); var (r, w) = Now(v); var s = Kepler.Shape(r, w, Mu); if (s.e >= 1 || s.apo > Travel.Reach(World.Planet) || s.peri < World.R + LaunchAutopilot.AirTop) return false; double miss = lead - Start(v, bs[0]); if (miss <= 0) return true; double by = Math.Ceiling(miss / s.period) * s.period; foreach (var b in bs) { b.In += by; b.Told = false; } return true;
    }
    /// <summary>Why the autopilot can't fly them (null: it can).</summary>
    public static string No(Vessel v) => v.Burns is not { Count: > 0 } bs ? "no burn is planned" : !Can(v) ? "it does not fly" : VesselPhysics.Get(v).Main.Count == 0 ? "this vessel has no engines" : Bearings.Of(v) != null ? "undock first" : bs.All(b => b.Dv < .05) ? "the burns have no speed yet" : null;

    // ---------- with the ship's time
    /// <summary>Time runs fast by itself till shortly before the next burn.</summary>
    public static bool Warp;
    static double Lead(Vessel v) => OrbitAutopilot.Lead(v) + 15;
    static Vessel Mine => Pilot.Seated && Pilot.V is { Burns.Count: > 0 } v && !EngineGroups.Auto(v) ? Pilot.V : null;
    /// <summary>The longest tick (s): none may jump over a burn the player waits for.</summary>
    public static double MaxDt => Mine is { } v && !v.Burns[0].Told && v.Burns[0].Dv > .05 ? Math.Clamp((Start(v, v.Burns[0]) - Lead(v)) / 2, .1, 50000) : double.PositiveInfinity;
    /// <summary>A burn is near: this frame's fast ticks end here.</summary>
    internal static bool Near;
    /// <summary>After a tick of dt s.</summary>
    public static void After(double dt) { foreach (var v in Vessels.All) if (v.Burns is { Count: > 0 } bs) { foreach (var b in bs) b.In -= dt; Tick(v, dt); } }
    static void Tick(Vessel v, double dt)
    {
        bool mine = Pilot.Seated && Pilot.V == v; void Say(string s, double t = 6) { if (mine) UI.Note(s, t); } if (v.Count == 0 || v.Asleep) { v.Burns = null; Warp &= !mine; return; } if (OrbitAutopilot.Flies(v)) return;
        if (EngineGroups.Auto(v)) { v.Burns = null; Warp &= !mine; Say("Your planned burns are dropped: an autopilot flies its own way"); return; }
        var b = v.Burns[0]; bool on = v.Throttle > 0 && v.Engines.Count > 0, push = v.Trans.Len2 > 0; if (b.Dv < .05 && b.Goal == null) { if (b.In < 0) { Drop(v); Say("A planned burn without any speed has passed"); } return; }
        if (b.Goal == null)
        {
            double len = Length(v, b), start = b.In - len / 2; if (mine && !b.Told && start <= Lead(v)) { b.Told = true; Warp = false; Near = true; if (TimeWarp.Level > 0) TimeWarp.Stop(); Say($"Planned burn in {FlightData.Time(Math.Max(0, start)).ToLowerInvariant()}: the BURN button points the ship", 8); }
            if (!on && !push && b.In < len + 60) { var l = Legs(v)[0]; b.Ready = (Turning.ToStars(l.R), Turning.ToStars(l.After)); }
            if (on && b.In < len + 60 && Dir(v) is { } to && M.Dot(to, Thrust(v)) > .8 || push && Math.Abs(b.In) < 30) Hold(v);
            else if (b.In < -len / 2 - 5) { if (Later(v, Lead(v) + 30)) Say("The planned burn was missed: it waits for the next time round"); else { v.Burns = null; Say("The planned burn was missed, and the ship does not come by there again"); } }
            return;
        }
        double fine = Math.Max(.4, b.Dv * .01), left = Left(v).Len; if (left > fine) b.Aim = Turning.ToStars(M.Nrm(Left(v))); b.Least = Math.Min(b.Least, left); b.Idle = on || push ? 0 : b.Idle + dt;
        if (left < .05 || b.Least < fine && (left > b.Least + .01 || b.Idle > .5))
        {
            if (on) v.Throttle = 0; Drop(v); var (r, w) = Now(v); var s = Kepler.Shape(r, w, Mu); bool more = v.Burns != null; if (!more && v.HoldTo == Pointing.Burn) Pointing.Stop(v);
            Say($"Burn done, {left:0.0} m/s off: now {(s.peri - World.R) / 1000:0.0} {(s.e < 1 ? $"to {(s.apo - World.R) / 1000:0.0} km up" : "km up at the lowest, and away")}{(more ? $"; the next in {FlightData.Time(Math.Max(0, Start(v, v.Burns[0]))).ToLowerInvariant()}" : "")}", 8); return;
        }
        if (on) { double tick = LaunchAutopilot.MaxThrust(v) / v.Mass * dt; if (left < tick * v.Throttle * 1.5) v.Throttle = Math.Min(v.Throttle, left * .7 / tick); } // (its last ticks: no more than is left, a light ship's engines give half a metre a second in each)
        if (b.Idle > 20) { Loose(v); Say($"The burn was left off: {b.Dv:0.0} m/s of it are missing"); }
    }
    /// <summary>The way its lit engines push it.</summary>
    static V3 Thrust(Vessel v) { V3 f = new(); foreach (var e in VesselPhysics.Get(v).Main) if (v.Engines.Contains(e.Key) && !e.Out) f += e.Dir * e.D.ThrustVac; return f.Len > 0 ? v.DirToWorld(M.Nrm(f)) : v.Ey; }

    // ---------- saving (one begun: what is left of it)
    public static JsonArray Save(Vessel v)
    {
        if (v.Burns is not { Count: > 0 } bs) return null; var a = new JsonArray(); foreach (var b in bs) { var q = b; if (b.Goal is { } g) { var (r, w) = Now(v); (r, w) = Kepler.Propagate(r, w, Mu, b.In); q = new Burn { In = b.In }; Set(q, new(q, r, w, w), Turning.OfStars(g.v)); } a.Add(new JsonObject { ["in"] = q.In, ["along"] = q.Along, ["normal"] = q.Normal, ["out"] = q.Out }); } return a;
    }
    public static List<Burn> Load(JsonNode j) => j is JsonArray { Count: > 0 } a ? a.Select(n => new Burn { In = (double)n["in"], Along = (double)n["along"], Normal = (double)n["normal"], Out = (double)n["out"] }).ToList() : null;
}
