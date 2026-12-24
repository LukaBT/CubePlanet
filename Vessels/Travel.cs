using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// From one world to another: a planet, its moons, and the space round their star that lies between the planets (<see cref="PlanetDef.OfStar"/>). One world at a time is there in blocks; the others are places in the sky (<see cref="Orrery"/>). A ship with the
/// player aboard (or the player alone in free flight) that comes into a body's sphere of influence goes over to that body's world, and to that of
/// what it goes round when it leaves it: a ship always orbits one body, the one whose sphere it is in: the same place, speed and attitude among the stars, seen from the other world's middle (patched conics).
/// <para><b>What stays</b> is saved: every world has a folder of its own in the save (the one it began on the save's root, the others in worlds/NAME), with what was built
/// there, its vessels, animals and machines. They stand still while one is away; vessels in an orbit are found where it has taken them meanwhile.</para>
/// <para><b>Order</b>: the world left is saved whole; then the ship is written into the other world's folder; only then the first is saved without it. So whatever
/// goes wrong in between, the ship is in one of them.</para>
/// </summary>
public static partial class Travel
{
    /// <summary>No window (tests): worlds made without anything for the graphics card.</summary>
    public static bool Headless;
    /// <summary>Vessels this near (m) that move with the ship (within so many m/s) come along.</summary>
    public const double Near = 20000, Along = 100;
    /// <summary>How near a body's world begins (m from its middle): its sphere of influence, from its mass and its planet's or star's (<see cref="PlanetDef.GameReachKm"/>),
    /// and for one too small for that (Phobos's sphere ends inside it), a little way over it. One goes back a little farther out, so as not to flicker between the two.</summary>
    public static double Reach(PlanetDef m) => Math.Max(m.GameReachKm * 1000, m.IsMoon && m.Shape == MoonShape.Rock ? 2000 : m.GameRadius * 3); // (a loose moon: from far enough off that its blocks don't spring up before the window)
    const double In = .985, Back = 1.015;

    static (V3 p, V3 v)? Traveller()
    {
        if (Pilot.Seated) return Seen(Pilot.V.ToWorld(Pilot.V.CoM), Pilot.V.Vel); if (P.ride is { Count: > 0 } r && Vessels.All.Contains(r)) return r.Asleep ? null : Seen(r.ToWorld(r.CoM), r.Vel); return P.on && P.space ? Seen(P.p, P.vel) : null;
        static (V3, V3) Seen(V3 p, V3 vel) => (p, Turning.Seen(p, vel)); // (its speed among the stars, in this world's axes)
    }
    /// <summary>The bodies whose spheres lie in this one: the moons of this planet, nearest to it first; round a star, its planets; none on a moon.</summary>
    public static IEnumerable<SkyBody> Moons => World.Planet.IsMoon ? Enumerable.Empty<SkyBody>() : Orrery.AtStar ? Orrery.Bodies.Where(b => b.Def.GameRadius >= PlanetDef.GridFrom).OrderBy(b => b.Def.Distance) : Orrery.Bodies.Where(b => b.IsMoon).OrderBy(b => b.Def.Round.Km);
    /// <summary>The other planets one could go to, from a planet's world or from between them.</summary>
    public static IEnumerable<SkyBody> Planets => World.Planet.IsMoon || Orrery.Sun == null ? Enumerable.Empty<SkyBody>() : Orrery.Bodies.Where(b => !b.IsMoon && !b.Host && b.Def.GameRadius >= PlanetDef.GridFrom).OrderBy(b => b.Def.Distance);
    /// <summary>What this world's body goes round: a moon's planet, a planet's star; null: nothing (a star, or a planet that is nowhere).</summary>
    public static PlanetDef Parent => World.Planet.IsMoon ? World.Planet.Round.Planet : Orrery.AtStar ? null : Orrery.Sun;
    /// <summary>A planet as this save has it, if one was there already (Earth with the seed typed for it); else as it is given.</summary>
    public static PlanetDef Known(PlanetDef d)
    {
        if (WorldSave.Home == null) return d; try { string f = FolderOf(d.Name); if (!File.Exists(Path.Combine(f, "world.json"))) return d; var j = WorldSave.ReadInfo(f); return (WorldSave.PlanetOf(j) ?? PlanetDef.Earth((double)j["radius"], (int)j["seed"])) with { At = d.At, Name = d.Name }; } catch { return d; }
    }

    /// <summary>How far it still is to the nearest edge of a sphere (m; less than 0: over it), and how fast one comes near it (m/s).</summary>
    static (double left, double speed) Edge(V3 p, V3 v)
    {
        double left = double.PositiveInfinity, speed = 1, time = double.PositiveInfinity; void See(double l, double s) { double t = l / Math.Max(s, 1); if (t < time) { time = t; left = l; speed = s; } }
        if (Parent != null) See(Reach(World.Planet) * Back - p.Len, v.Len); var here = Orrery.Here(); V3 q = here.Out(p), w = here.Out(v); foreach (var b in Moons) { var f = Orrery.Of(b); See((q - f.At).Len - Reach(b.Def) * In, (w - f.Vel).Len); } return (left, speed);
    }
    /// <summary>The longest tick (s) that can't carry the player's ship far over an edge: half the way there, and half the rest, till it is a second's.</summary>
    public static double MaxDt { get { if (Traveller() is not { } t) return double.PositiveInfinity; var (l, s) = Edge(t.p, t.v); return l <= 0 ? 1 : Math.Max(1, l / Math.Max(1, s) * .5); } }
    /// <summary>Is it over an edge now (the ticks of this frame stop here)?</summary>
    public static bool Due => Traveller() is { } t && Edge(t.p, t.v).left <= 0;

    /// <summary>After the vessels and the player moved: into another world if it is time. True when that happened.</summary>
    public static bool Check()
    {
        if (wanted is { } w) { wanted = null; return Teleport(w.to, w.ship); }
        if (Traveller() is not { } t) return false;
        if (World.Void && !World.Rock && t.p.Len < World.R) { Lost(); return true; }
        if (Parent != null && t.p.Len > Reach(World.Planet) * Back) return Go(null); if (World.Planet.IsMoon) return false;
        foreach (var b in Moons) { var f = Orrery.Of(b); if ((Orrery.Here().Out(t.p) - f.At).Len < Reach(b.Def) * In) return Go(b); }
        return false;
    }

    /// <summary>Fallen into a giant or a star: what fell is gone, the player is back where the world began.</summary>
    static void Lost()
    {
        string what = Orrery.AtStar ? World.Planet.Star.Kind == StarKind.Hole ? "lost in the black hole" : "burnt up in the star" : $"crushed deep in {World.Planet.Name}"; if (Pilot.Seated) Pilot.Leave(); foreach (var v in Vessels.All.Where(v => v.Count > 0 && v.ToWorld(v.CoM).Len < World.R + 2000).ToList()) Vessels.Remove(v); P.ride = null;
        if (WorldSave.Home == null) { P.p = M.Nrm(P.p) * (World.R * 1.5); P.space = true; P.vel = new V3(); return; }
        double hours = Orrery.Hours; WorldSave.Save(); World.Leave(); string folder = WorldSave.Current = WorldSave.Home; var j = WorldSave.ReadInfo(folder); Open((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); V3 eye = new(C.x, C.y, C.z); WorldSave.LoadInto(folder, restorePlayer: false); if (Pilot.Seated) Pilot.Leave(); P.ride = null;
        Sky.Epoch = hours; Sky.Day = 0; if (!World.Planet.IsMoon) Sky.SUNA = Orrery.SunFor((double?)j["sky_turn"] ?? 0, World.Planet, hours); Orrery.Season(false); P.space = P.fly = false; P.vel = P.vh = new V3(); P.vu = 0; P.on = true; C.x = eye.X; C.y = eye.Y; C.z = eye.Z; PlayerPhysics.ToPlayer(); TimeWarp.Reset(); WorldSave.Save(); UI.Note($"Your ship was {what}. You are back where you began", 10);
    }

    static JsonArray Arr(V3 v) => new(v.X, v.Y, v.Z);
    static V3 Vec(JsonNode a) => a is JsonArray v ? new V3((double)v[0], (double)v[1], (double)v[2]) : new V3();
    static string Safe(string name) => new(name.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_').ToArray());
    /// <summary>The folder of a body's world in the save.</summary>
    static string FolderOf(string body) => body == WorldSave.HomeBody ? WorldSave.Home : Path.Combine(WorldSave.Home, "worlds", Safe(body));

    /// <summary>Over to the world of a moon (round a star: of a planet), or (null) to that of what this one goes round. False: it could not (a note says why), everything is as it was.</summary>
    public static bool Go(SkyBody moon)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew(); PlanetDef from = World.Planet, to = moon?.Def ?? Parent; if (to == null) return false; bool up = moon == null && !from.IsMoon, down = moon != null && Orrery.AtStar; // (from a planet out to its star, or in from there)
        TempSave(from);
        double hours = Orrery.Hours; var a = up ? Orrery.HereInStar() : Orrery.Here(); string left = WorldSave.Current, folder = FolderOf(to.Name); bool known = File.Exists(Path.Combine(folder, "world.json"));
        try { WorldSave.Save(); } catch (Exception e) { UI.Note("Staying here, the world could not be saved: " + e.Message, 8); return false; }

        // ---------- who goes
        var lead = Pilot.Seated ? Pilot.V : P.ride; var t = Traveller() ?? (P.p, Turning.Seen(P.p, P.vel)); V3 turned = Turning.W; var party = Vessels.All.Where(v => v == lead || v.Count > 0 && !v.Asleep && (v.ToWorld(v.CoM) - t.p).Len < Near && (Turning.Seen(v) - t.v).Len < Along).ToList(); var ids = party.Select(v => v.Id).ToHashSet(); var middles = party.ToDictionary(v => v.Id, v => v.ToWorld(v.CoM));
        foreach (var v in party) { if (OrbitAutopilot.V == v) OrbitAutopilot.Abort(); if (LandingAutopilot.V == v) LandingAutopilot.Abort(); if (LaunchAutopilot.V == v) LaunchAutopilot.Abort(); if (DockAutopilot.V == v || DockAutopilot.Target == v) DockAutopilot.Abort(); }
        var ships = WorldSave.TakeParty(party, out var things, out var rooms, out var wires);
        bool space = P.on && P.space, ride = P.on && P.ride != null && ids.Contains(P.ride.Id); int rideId = ride ? P.ride.Id : 0; V3 lp = P.lp, lv = P.lv, pp = P.p, pv = P.vel, cf = C.f, cu = C.u, cam = new V3(C.x, C.y, C.z) - t.p; int upA = Riding.UpAxis, upS = Riding.UpSign; bool chase = Pilot.Chase; double days = GameClock.Days;

        // ---------- the other world, as it is there
        JsonNode j = known ? WorldSave.ReadInfo(folder) : null; double lies = Orrery.LiesAt(to, hours, j); var b = up ? new Orrery.Frame(new(), new(), new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)) : down ? Orrery.PlanetInStar(moon, 0, lies) : moon != null ? Orrery.Of(moon) : Orrery.PlanetFrame(lies); double seconds = known ? (hours - ((double?)j["sky_hours"] ?? hours)) / Orrery.HoursPerSecond : 0;
        V3 Dir(V3 w) => b.In(a.Out(w)); V3 Place(V3 w) => b.In(a.Out(w) + a.At - b.At); V3 Speed(V3 p, V3 w) => Turning.Against(Place(p), b.In(a.Out(w + M.Cross(turned, p)) + a.Vel - b.Vel)); // (speeds are against each world's ground: among the stars in between)
        try
        {
            Into(folder, known, j, to); if (Turning.On) { Sky.Epoch = hours; Sky.Day = 0; Sky.Ahead = (double?)j?["sky_ahead"] ?? 0; Orrery.Season(false); }
            foreach (var n in ships["vessels"].AsArray())
            {
                V3 pos = Vec(n["pos"]), com = middles[(int)n["id"]]; n["vel"] = Arr(Speed(com, Vec(n["vel"]))); n["pos"] = Arr(Place(pos)); n["ang_vel"] = Arr(Dir(Vec(n["ang_vel"]) + turned) - Turning.W); foreach (string k in new[] { "ex", "ey", "ez" }) n[k] = Arr(Dir(Vec(n[k]))); n["home"] = null; n["burns"] = null; // (planned against the other body)
            }
            if (ships["bearings"] is JsonArray pairs) foreach (var n in pairs) n.AsObject().Remove("vcom"); // (from the vessels again, in this world's frame)
            WorldSave.AddParty(folder, ships, things, rooms, wires); WorldSave.LoadInto(folder, restorePlayer: false);
        }
        catch (Exception e)
        { Undo(left, to, e); return false; }

        // ---------- the same moment there
        Sky.Epoch = hours; Sky.Day = 0; if (!up && !World.Planet.IsMoon) Sky.SUNA = Orrery.SunFor(lies, World.Planet, hours); Orrery.Season(false); if (!known) GameClock.Days = days;
        InOrbit(seconds, ids);
        C.f = M.Nrm(Dir(cf)); C.u = M.Nrm(Dir(cu)); V3 at = Place(t.p) + Dir(cam); C.x = at.X; C.y = at.Y; C.z = at.Z; Pilot.Chase = chase;
        if (ride && Vessels.ById(rideId) is { } rv) { P.p = rv.ToWorld(lp); Riding.Board(rv, rv.Vel); P.lp = lp; P.lv = lv; P.p = rv.ToWorld(lp); Riding.UpAxis = upA; Riding.UpSign = upS; } else if (space) { P.space = true; P.ride = null; P.p = Place(pp); P.vel = Speed(pp, pv); P.rail = null; }
        Orrery.Step(new V3(C.x, C.y, C.z)); MoonPilot.Arrived(); TimeWarp.Reset();
        try { WorldSave.Dropped(left, ids); WorldSave.Save(); } catch (Exception e) { UI.Note("Saving failed: " + e.Message, 8); }
        UI.Note(moon != null ? $"In {to.Name}'s sphere of influence: you orbit {to.Name} now" : $"Out of {from.Name}'s sphere of influence: you orbit {(to.Kind == PlanetKind.Star && to.Name == "Sun" ? "the Sun" : to.Name)} now", 6); Console.WriteLine($"TRAVEL from {from.Name} to {to.Name} in {clock.ElapsedMilliseconds} ms: {party.Count} vessel{(party.Count == 1 ? "" : "s")}{(known ? $", {seconds:0} s after the last time" : ", for the first time")}"); return true;
    }
    /// <summary>A world that is not saved gets a save for the trip.</summary>
    static void TempSave(PlanetDef from)
    {
        if (WorldSave.Current == null) { WorldSave.Home = WorldSave.Current = Path.Combine(Path.GetTempPath(), "cubeplanet_trip_" + Environment.ProcessId); WorldSave.CurrentName = "trip"; WorldSave.HomeBody = from.Name; if (Directory.Exists(WorldSave.Home)) Directory.Delete(WorldSave.Home, true); } // (a world that is not saved: for the trip)
    }
    /// <summary>The world of a body opened, not filled yet: as it was saved, or new.</summary>
    static void Into(string folder, bool known, JsonNode j, PlanetDef to)
    {
        World.Leave(); WorldSave.Current = folder; if (known) Open((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); else Open(0, 0, World.TerrainLatest, to);
        if (!known) { Vessels.NextId = 1_000_000 * (1 + (Directory.Exists(Path.Combine(WorldSave.Home, "worlds")) ? Directory.GetDirectories(Path.Combine(WorldSave.Home, "worlds")).Length : 0)); WorldSave.SaveTo(folder, WorldSave.CurrentName); } // (numbers of their own: a vessel keeps its number wherever it goes)
        else if (!WorldSave.SameIds(j)) { WorldSave.LoadInto(folder, restorePlayer: false); WorldSave.SaveTo(folder, WorldSave.CurrentName); WorldSave.ResetWorldState(); } // (saved by another version of the game: its blocks' numbers brought up to date first)
    }
    /// <summary>It went wrong: back to the world left, as it was saved whole.</summary>
    static void Undo(string left, PlanetDef to, Exception e)
    {
        Console.WriteLine("TRAVEL failed: " + e); World.Leave(); WorldSave.Current = left; var k = WorldSave.ReadInfo(left); Open((double)k["radius"], (int)k["seed"], WorldSave.TerrainOf(k), WorldSave.PlanetOf(k)); WorldSave.LoadInto(left); UI.Note("Could not go over to " + to.Name + ": " + e.Message, 10);
    }
    /// <summary>Ships left in an orbit of this world were on their way meanwhile.</summary>
    static void InOrbit(double seconds, HashSet<int> ids)
    {
        if (seconds <= 0) return; var (then, was) = Orrery.At(-seconds); var now = Orrery.Here(); V3 On(V3 p) => now.In(then.Out(p)); // (the ground has turned on under them meanwhile)
        foreach (var v in Vessels.All) if (!ids.Contains(v.Id) && !v.Asleep && VesselPhysics.OnRails(v.ToWorld(v.CoM), v.BoundsRadius * 2)) { 
                V3 c = v.ToWorld(v.CoM); var (r, w) = Kepler.Propagate(c, v.Vel + M.Cross(was, c), PlanetBody.Mu, seconds); if (!Turning.On) { v.Pos += r - c; v.Vel = w; continue; }
                v.Ex = On(v.Ex); v.Ey = On(v.Ey); v.Ez = On(v.Ez); v.AngVel = On(v.AngVel + was) - Turning.W; r = On(r); v.Pos = r - v.DirToWorld(v.CoM); v.Vel = Turning.Against(r, On(w));
            } // (those left in an orbit went on in it)
    }
    static void Open(double radius, int seed, int terrain, PlanetDef planet) { if (Headless) { World.InitWorldData(radius, seed, terrain, planet); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; } else World.InitWorld(radius, seed, terrain, planet); }
}
