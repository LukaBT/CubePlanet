using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// A trip to any body of the star system in one go: the flights it takes one after another, each flown by <see cref="MoonPilot"/>. From a moon
/// back round its planet first; then to the planet the body is (or goes round), if that is another; then to the moon, if it is one. So from the
/// Moon to one of Jupiter's moons: back round Earth, to Jupiter, to that moon.
/// <para><b>What it costs</b>: the first flight as MoonPilot works it out (from the orbit the ship is in, the days ahead); the ones after it from
/// where the bodies' orbits are on average, by the cheapest way between round orbits (Hohmann: from one round orbit to another, half an ellipse)
/// with a share more for what those leave out (their orbits' tilts and ovals, the corrections, burns that take a while). The trip is only offered
/// when the ship has that much and <see cref="Reserve"/> more.</para>
/// <para>Between flights it waits <see cref="Settle"/> s in the orbit it arrived in (the orbit autopilot may still be making it round), then
/// works out and starts the next one. A flight that fails stops the trip.</para>
/// </summary>
public static class TripPilot
{
    /// <summary>One flight of a trip: to which body, the orbit height wanted there (m; a long orbit round a giant), what it costs (m/s), and
    /// whether it goes back from a moon round its planet.</summary>
    public sealed class Leg { public string To; public double Height, Dv; public bool Long, Back; }
    /// <summary>A trip: its flights, what they cost together and what the ship has; Ok when it has enough.</summary>
    public sealed class Plan { public readonly List<Leg> Legs = new(); public double Dv, Have; public bool Ok; public string Why = "", To = ""; }
    /// <summary>What the estimates leave out (the later flights'): a share more, and so much a flight (m/s).</summary>
    public const double Share = .12, PerLeg = 40;
    /// <summary>How much more than it says it wants in its tanks before it sets off (a share): flown, trips took up to 7 % more than said (to Phobos,
    /// a moon it has to meet rather than orbit: its last flight 451 m/s for 254 said).</summary>
    public const double Reserve = .15;
    /// <summary>How long it stays in an orbit it arrived in before it works out the next flight (s).</summary>
    public const double Settle = 8;

    public static Vessel V; static int id; public static Plan Trip; public static int At; public static string State = ""; public static readonly List<string> Log = new();
    static double wait, clock;

    // ---------- the star system
    /// <summary>Where this world's planet (or the star) is in the universe.</summary>
    static Place Here() { var p = World.Planet.Round?.Planet ?? World.Planet; return p.At ?? Universe.RealPlace(p.Name); }
    /// <summary>Every body of this star system one can fly to: its planets and small bodies (as this save knows them), each with its moons.</summary>
    public static List<(PlanetDef planet, List<PlanetDef> moons)> System()
    {
        var res = new List<(PlanetDef, List<PlanetDef>)>(); var at = Here(); if (at == null) return res;
        foreach (var q in Universe.Planets(at.Universe, at.Star)) { var p = Travel.Known(q); if (p.GameRadius < PlanetDef.GridFrom) continue; res.Add((p, Universe.Moons(p).Where(m => m.GameRadius >= 1).ToList())); }
        return res;
    }
    /// <summary>A body of the system by its name (a planet, a small body or a moon).</summary>
    public static PlanetDef Find(string name) => System().SelectMany(s => s.moons.Prepend(s.planet)).FirstOrDefault(d => d.Name == name);

    // ---------- planning
    /// <summary>The flights from here to the body, what they cost, whether the ship has that much (have: its m/s).</summary>
    public static Plan Look(Vessel v, PlanetDef to, double have)
    {
        var res = new Plan { Have = have, To = to?.Name ?? "" }; Plan No(string why) { res.Why = why; return res; }
        if (to == null) return No("NO SUCH BODY IN THIS STAR SYSTEM"); if (to.Name == World.Planet.Name) return No("YOU ARE THERE");
        bool onMoon = World.Planet.IsMoon, atStar = Orrery.AtStar; var mine = onMoon ? World.Planet.Round.Planet : atStar ? null : World.Planet;
        var host = to.IsMoon ? Find(to.Round.Planet.Name) ?? to.Round.Planet : to;
        if (onMoon) res.Legs.Add(new Leg { To = mine.Name, Back = true, Height = MoonPilot.Usual(mine), Long = mine.NoGround });
        if (mine == null || host.Name != mine.Name) res.Legs.Add(new Leg { To = host.Name, Height = MoonPilot.Usual(host), Long = host.NoGround });
        if (to.IsMoon) res.Legs.Add(new Leg { To = to.Name, Height = MoonPilot.Usual(to) });
        if (res.Legs.Count > 0 && res.Legs[^1].To == mine?.Name && !onMoon) return No("YOU ARE THERE");
        // the first flight as MoonPilot works it out from the orbit it is in
        var first = res.Legs[0]; var sky = first.Back ? null : Travel.Moons.Concat(Travel.Planets).FirstOrDefault(b => b.Def.Name == first.To);
        if (!first.Back && sky == null) return No($"{first.To.ToUpperInvariant()} IS NOT IN THIS SKY");
        if (first.Back && MoonPilot.Tiny(World.Planet)) first.Dv = 20; // (from a moon nothing can orbit it flies away: next to nothing)
        else
        {
            var say = MoonPilot.Look(v, sky, first.Height, have, first.Long);
            if (say.Way == null) return No(say.Why); first.Dv = say.Way.All * 1.03 + 15;
        }
        // the rest from where the bodies' orbits are on average
        PlanetDef Def(string n) => Find(n) ?? (n == host.Name ? host : n == to.Name ? to : n == mine?.Name ? mine : null);
        for (int i = 1; i < res.Legs.Count; i++) { var l = res.Legs[i]; var a = Def(res.Legs[i - 1].To); var b = Def(l.To); if (a == null || b == null) return No($"NO WAY FOUND TO {l.To.ToUpperInvariant()}"); l.Dv = Estimate(a, res.Legs[i - 1], b, l) * (1 + Share) + PerLeg; }
        res.Dv = res.Legs.Sum(l => l.Dv); if (res.Dv * (1 + Reserve) > have) return No($"{res.Dv * (1 + Reserve) - have:0} M/S SHORT FOR THE WHOLE WAY (WITH {Reserve * 100:0} % IN HAND)"); res.Ok = true; return res;
    }
    /// <summary>What a flight from body a (in the orbit leg `was` left it in) to body b costs, by the cheapest way between round orbits.</summary>
    static double Estimate(PlanetDef a, Leg was, PlanetDef b, Leg l)
    {
        double rA = a.GameRadius + was.Height, muA = MoonPilot.MuOf(a), muB = MoonPilot.MuOf(b), rB = b.GameRadius + l.Height, apoA = was.Long ? MoonPilot.LongApo(a, rA) : 0, apoB = l.Long ? MoonPilot.LongApo(b, rB) : 0;
        double Arrive(double far) => MoonPilot.Tiny(b) ? far : MoonPilot.BrakeFrom(far, rB, muB, apoB);
        double Leave(double far) => MoonPilot.Tiny(a) ? far : MoonPilot.BrakeFrom(far, rA, muA, apoA);
        if (b.IsMoon && !a.IsMoon)
        {   // from round a planet out to its moon: from the lowest point of its orbit there, then braking at the moon
            double D = b.Round.GameKm * 1000, vp = Math.Sqrt(2 * muA * (1 / rA - 1 / (rA + D))), now = Math.Sqrt(apoA > rA ? 2 * muA * (1 / rA - 1 / (rA + apoA)) : muA / rA);
            double far = Math.Abs(Math.Sqrt(muA / D) - Math.Sqrt(2 * muA * (1 / D - 1 / (rA + D)))); return Math.Abs(vp - now) + Arrive(far); // (from a long orbit reaching past the moon it brakes instead)
        }
        if (a.IsMoon && !b.IsMoon)
        {   // from a moon down round its planet
            double D = a.Round.GameKm * 1000, mu = muB, vp = Math.Sqrt(2 * mu * (1 / rB - 1 / (rB + D))), stay = Math.Sqrt(apoB > rB ? 2 * mu * (1 / rB - 1 / (rB + apoB)) : mu / rB);
            double far = Math.Abs(Math.Sqrt(mu / D) - Math.Sqrt(2 * mu * (1 / D - 1 / (rB + D)))); return Leave(far) + Math.Abs(vp - stay);
        }
        // between planets round the star
        var sun = Orrery.Sun; if (sun == null) return 1e9; double ms = MoonPilot.MuOf(sun), a1 = a.GameDistanceKm * 1000, a2 = b.GameDistanceKm * 1000;
        double f1 = Math.Abs(Math.Sqrt(ms / a1) * (Math.Sqrt(2 * a2 / (a1 + a2)) - 1)), f2 = Math.Abs(Math.Sqrt(ms / a2) * (1 - Math.Sqrt(2 * a1 / (a1 + a2))));
        return Leave(f1) + Arrive(f2);
    }

    // ---------- flying
    /// <summary>Starts a trip to the body: its first flight now.</summary>
    public static bool Start(Vessel v, PlanetDef to, out string why)
    {
        var p = Look(v, to, LaunchAutopilot.DvLeft(v, true)); if (!p.Ok) { why = p.Why; return false; }
        Abort(); if (!Begin(v, p.Legs[0], out why)) return false;
        V = v; id = v.Id; Trip = p; At = 0; clock = 0; wait = -1; Log.Clear(); Note($"to {p.To}: {string.Join(", then ", p.Legs.Select(l => l.To))}; about {p.Dv:0} m/s of {p.Have:0}");
        why = $"Trip to {p.To}: {p.Legs.Count} flights, {string.Join(", ", p.Legs.Select(l => l.To))}"; return true;
    }
    /// <summary>One flight of it, by MoonPilot (from a moon nothing can orbit: away from it).</summary>
    static bool Begin(Vessel v, Leg l, out string why)
    {
        if (l.Back && MoonPilot.Tiny(World.Planet)) return MoonPilot.FlyAway(v, out why);
        var sky = l.Back ? null : Travel.Moons.Concat(Travel.Planets).FirstOrDefault(b => b.Def.Name == l.To); if (!l.Back && sky == null) { why = $"{l.To} is not in this sky"; return false; }
        return MoonPilot.Start(v, sky, l.Height, out why, l.Long);
    }
    /// <summary>The longest tick it allows (s): short while it hands over from one flight to the next.</summary>
    public static double MaxDt => V == null ? double.PositiveInfinity : MoonPilot.V != null || OrbitAutopilot.V != null ? double.PositiveInfinity : .5;
    public static void Step(double dt)
    {
        if (V == null) return; clock += dt;
        if (!Vessels.All.Contains(V)) { var again = Vessels.ById(id); if (again == null) { if (MoonPilot.V == null) Fail("the ship is gone"); return; } V = again; } // (its world changed: the ship read in again)
        var leg = Trip.Legs[At];
        bool beside = MoonPilot.To == leg.To && (MoonPilot.Holding || MoonPilot.V == null && MoonPilot.State.StartsWith("STANDING BESIDE")); // (a moon nothing can orbit: it stops beside it)
        if (!beside && (MoonPilot.V == V || OrbitAutopilot.V == V)) { State = $"TRIP TO {Trip.To.ToUpperInvariant()}, FLIGHT {At + 1} OF {Trip.Legs.Count}: {MoonPilot.State}"; wait = -1; return; }
        if (MoonPilot.Phase == MoonPilot.Failed) { Fail($"flight {At + 1} to {leg.To} failed: {MoonPilot.State}"); return; }
        if (World.Planet.Name != leg.To && !beside) { Fail($"flight {At + 1} to {leg.To} stopped short"); return; }
        if (At == Trip.Legs.Count - 1) { Note($"arrived at {Trip.To}: {LaunchAutopilot.DvLeft(V, true):0} m/s left"); State = "ARRIVED AT " + Trip.To.ToUpperInvariant(); V = null; id = 0; return; }
        if (wait < 0) { wait = clock + Settle; Note($"at {leg.To}: {LaunchAutopilot.DvLeft(V, true):0} m/s left"); }
        State = $"TRIP TO {Trip.To.ToUpperInvariant()}: AT {leg.To.ToUpperInvariant()}, THE NEXT FLIGHT IN {Math.Max(0, wait - clock):0} S"; if (clock < wait) return;
        var next = Trip.Legs[At + 1]; if (!Begin(V, next, out string why)) { Fail($"flight {At + 2} to {next.To}: {why}"); return; }
        At++; wait = -1; Note($"flight {At + 1} of {Trip.Legs.Count}: to {next.To}");
    }
    public static void Abort() { V = null; id = 0; Trip = null; At = 0; State = ""; }
    public static void Forget() { if (V == null) State = ""; }
    static void Fail(string why) { Note("FAILED: " + why); State = "TRIP FAILED: " + why.ToUpperInvariant(); V = null; id = 0; }
    static void Note(string s) { Log.Add($"{clock,8:0} s  {s}"); if (MoonPilot.Loud) Console.WriteLine("TRIP " + Log[^1]); }
    public static string HudLine() => V == null ? null : "\n" + State;

    // ---------- saved with the world it is in
    public static JsonObject Save()
    {
        if (V == null || Trip == null) return null; var legs = new JsonArray(); foreach (var l in Trip.Legs) legs.Add(new JsonObject { ["to"] = l.To, ["height"] = l.Height, ["dv"] = l.Dv, ["long"] = l.Long, ["back"] = l.Back });
        return new JsonObject { ["vessel"] = V.Id, ["to"] = Trip.To, ["at"] = At, ["legs"] = legs, ["dv"] = Trip.Dv };
    }
    public static void Load(JsonObject j)
    {
        // (none saved: a world it has just come into keeps the trip flying, its ship read in there; another world opened ends it)
        if (j == null) { if (V != null && Vessels.ById(id) == null) Abort(); return; }
        Abort(); if ( Vessels.ById((int)j["vessel"]) is not { } v || j["legs"] is not JsonArray legs) return;
        var p = new Plan { To = (string)j["to"], Dv = (double)j["dv"], Ok = true }; foreach (var n in legs) p.Legs.Add(new Leg { To = (string)n["to"], Height = (double)n["height"], Dv = (double)n["dv"], Long = (bool)n["long"], Back = (bool)n["back"] });
        V = v; id = v.Id; Trip = p; At = Math.Clamp((int)j["at"], 0, p.Legs.Count - 1); clock = 0; wait = -1;
    }
}
