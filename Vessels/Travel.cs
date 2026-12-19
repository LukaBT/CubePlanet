using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// From one world to another (a planet and its moons). One world at a time is there in blocks; the others are places in the sky (<see cref="Orrery"/>). A ship with the
/// player aboard (or the player alone in free flight) that comes into the reach of a moon's gravity goes over to that moon's world, and back to the
/// planet's when it leaves it: the same place, speed and attitude among the stars, seen from the other world's middle (patched conics).
/// <para><b>What stays</b> is saved: every world has a folder of its own in the save (the one it began on the save's root, the others in worlds/NAME), with what was built
/// there, its vessels, animals and machines. They stand still while one is away; vessels in an orbit are found where it has taken them meanwhile.</para>
/// <para><b>Order</b>: the world left is saved whole; then the ship is written into the other world's folder; only then the first is saved without it. So whatever
/// goes wrong in between, the ship is in one of them.</para>
/// </summary>
public static class Travel
{
    /// <summary>No window (tests): worlds made without anything for the graphics card.</summary>
    public static bool Headless;
    /// <summary>Vessels this near (m) that move with the ship (within so many m/s) come along.</summary>
    public const double Near = 20000, Along = 100;
    /// <summary>How near a body's world begins (m from its middle): where its pull counts more than its planet's, and for one too small for that, a little way
    /// over it. One goes back a little farther out, so as not to flicker between the two.</summary>
    public static double Reach(PlanetDef m) => Math.Max(m.GameReachKm * 1000, m.GameRadius * 3);
    const double In = .985, Back = 1.015;

    static (V3 p, V3 v)? Traveller()
    {
        if (Pilot.Seated) return (Pilot.V.ToWorld(Pilot.V.CoM), Pilot.V.Vel); if (P.ride is { Count: > 0 } r && Vessels.All.Contains(r)) return r.Asleep ? null : (r.ToWorld(r.CoM), r.Vel); return P.on && P.space ? (P.p, P.vel) : null;
    }
    /// <summary>The moons of this planet one could go to, nearest to it first; none on a moon.</summary>
    public static IEnumerable<SkyBody> Moons => World.Planet.IsMoon ? Enumerable.Empty<SkyBody>() : Orrery.Bodies.Where(b => b.IsMoon && b.Def.Shape != MoonShape.Rock).OrderBy(b => b.Def.Round.Km);

    /// <summary>After the vessels and the player moved: into another world if it is time. True when that happened.</summary>
    public static bool Check()
    {
        if (Traveller() is not { } t) return false;
        if (World.Planet.IsMoon) return t.p.Len > Reach(World.Planet) * Back && Go(null);
        foreach (var b in Moons) { var f = Orrery.Of(b); if ((Orrery.Here().Out(t.p) - f.At).Len < Reach(b.Def) * In) return Go(b); }
        return false;
    }

    static JsonArray Arr(V3 v) => new(v.X, v.Y, v.Z);
    static V3 Vec(JsonNode a) => a is JsonArray v ? new V3((double)v[0], (double)v[1], (double)v[2]) : new V3();
    static string Safe(string name) => new(name.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_').ToArray());
    /// <summary>The folder of a body's world in the save.</summary>
    static string FolderOf(string body) => body == WorldSave.HomeBody ? WorldSave.Home : Path.Combine(WorldSave.Home, "worlds", Safe(body));

    /// <summary>Over to a moon's world, or (null) to the planet's. False: it could not (a note says why), everything is as it was.</summary>
    public static bool Go(SkyBody moon)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew(); PlanetDef from = World.Planet, to = moon?.Def ?? from.Round.Planet; if (to.Kind == PlanetKind.Gas) { UI.Note($"{to.Name} has no ground: its world is not made", 6); return false; }
        if (WorldSave.Current == null) { WorldSave.Home = WorldSave.Current = Path.Combine(Path.GetTempPath(), "cubeplanet_trip"); WorldSave.CurrentName = "trip"; WorldSave.HomeBody = from.Name; if (Directory.Exists(WorldSave.Home)) Directory.Delete(WorldSave.Home, true); } // (a world that is not saved: for the trip)
        double hours = Orrery.Hours; var a = Orrery.Here(); string left = WorldSave.Current, folder = FolderOf(to.Name); bool known = File.Exists(Path.Combine(folder, "world.json"));
        try { WorldSave.Save(); } catch (Exception e) { UI.Note("Staying here, the world could not be saved: " + e.Message, 8); return false; }

        // ---------- who goes
        var lead = Pilot.Seated ? Pilot.V : P.ride; var t = Traveller() ?? (P.p, P.vel); var party = Vessels.All.Where(v => v == lead || v.Count > 0 && !v.Asleep && (v.ToWorld(v.CoM) - t.p).Len < Near && (v.Vel - t.v).Len < Along).ToList(); var ids = party.Select(v => v.Id).ToHashSet();
        foreach (var v in party) { if (OrbitAutopilot.V == v) OrbitAutopilot.Abort(); if (LandingAutopilot.V == v) LandingAutopilot.Abort(); if (LaunchAutopilot.V == v) LaunchAutopilot.Abort(); if (DockAutopilot.V == v || DockAutopilot.Target == v) DockAutopilot.Abort(); }
        var ships = WorldSave.TakeParty(party, out var things, out var rooms, out var wires);
        bool space = P.on && P.space, ride = P.on && P.ride != null && ids.Contains(P.ride.Id); int rideId = ride ? P.ride.Id : 0; V3 lp = P.lp, lv = P.lv, pp = P.p, pv = P.vel, cf = C.f, cu = C.u, cam = new V3(C.x, C.y, C.z) - t.p; int upA = Riding.UpAxis, upS = Riding.UpSign; bool chase = Pilot.Chase; double days = GameClock.Days;

        // ---------- the other world, as it is there
        JsonNode j = known ? WorldSave.ReadInfo(folder) : null; var b = moon != null ? Orrery.Of(moon) : Orrery.PlanetFrame((double?)j?["sky_turn"] ?? 0); double seconds = known ? (hours - ((double?)j["sky_hours"] ?? hours)) / Orrery.HoursPerSecond : 0;
        V3 Dir(V3 w) => b.In(a.Out(w)); V3 Place(V3 w) => b.In(a.Out(w) + a.At - b.At); V3 Speed(V3 w) => b.In(a.Out(w) + a.Vel - b.Vel);
        try
        {
            World.Leave(); WorldSave.Current = folder; if (known) Open((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); else Open(0, 0, World.TerrainLatest, to);
            if (!known) { Vessels.NextId = 1_000_000 * (1 + (Directory.Exists(Path.Combine(WorldSave.Home, "worlds")) ? Directory.GetDirectories(Path.Combine(WorldSave.Home, "worlds")).Length : 0)); WorldSave.SaveTo(folder, WorldSave.CurrentName); } // (numbers of their own: a vessel keeps its number wherever it goes)
            else if (!WorldSave.SameIds(j)) { WorldSave.LoadInto(folder, restorePlayer: false); WorldSave.SaveTo(folder, WorldSave.CurrentName); WorldSave.ResetWorldState(); } // (saved by another version of the game: its blocks' numbers brought up to date first)
            foreach (var n in ships["vessels"].AsArray()) { n["pos"] = Arr(Place(Vec(n["pos"]))); n["vel"] = Arr(Speed(Vec(n["vel"]))); foreach (string k in new[] { "ex", "ey", "ez", "ang_vel" }) n[k] = Arr(Dir(Vec(n[k]))); n["home"] = null; }
            WorldSave.AddParty(folder, ships, things, rooms, wires); WorldSave.LoadInto(folder, restorePlayer: false);
        }
        catch (Exception e)
        {   // back to where it was saved whole
            Console.WriteLine("TRAVEL failed: " + e); World.Leave(); WorldSave.Current = left; var k = WorldSave.ReadInfo(left); Open((double)k["radius"], (int)k["seed"], WorldSave.TerrainOf(k), WorldSave.PlanetOf(k)); WorldSave.LoadInto(left); UI.Note("Could not go over to " + to.Name + ": " + e.Message, 10); return false;
        }

        // ---------- the same moment there
        Sky.Epoch = hours; Sky.Day = 0; if (moon == null) Sky.SUNA = Orrery.SunFor((double?)j?["sky_turn"] ?? 0, World.Planet, hours); Sky.SunVec(); if (!known) GameClock.Days = days;
        if (seconds > 0) foreach (var v in Vessels.All) if (!ids.Contains(v.Id) && !v.Asleep && VesselPhysics.OnRails(v.ToWorld(v.CoM), v.BoundsRadius * 2)) { V3 c = v.ToWorld(v.CoM); var (r, w) = Kepler.Propagate(c, v.Vel, PlanetBody.Mu, seconds); v.Pos += r - c; v.Vel = w; } // (those left in an orbit went on in it)
        C.f = M.Nrm(Dir(cf)); C.u = M.Nrm(Dir(cu)); V3 at = Place(t.p) + Dir(cam); C.x = at.X; C.y = at.Y; C.z = at.Z; C.orbit = false; Pilot.Chase = chase;
        if (ride && Vessels.ById(rideId) is { } rv) { P.p = rv.ToWorld(lp); Riding.Board(rv, rv.Vel); P.lp = lp; P.lv = lv; P.p = rv.ToWorld(lp); Riding.UpAxis = upA; Riding.UpSign = upS; } else if (space) { P.space = true; P.ride = null; P.p = Place(pp); P.vel = Speed(pv); P.rail = null; }
        Orrery.Step(new V3(C.x, C.y, C.z)); MoonPilot.Arrived(); TimeWarp.Reset();
        try { WorldSave.Dropped(left, ids); WorldSave.Save(); } catch (Exception e) { UI.Note("Saving failed: " + e.Message, 8); }
        UI.Note(moon != null ? $"{to.Name}'s gravity takes over: this is its world now" : $"Leaving {from.Name}: {to.Name}'s gravity takes over", 6); Console.WriteLine($"TRAVEL from {from.Name} to {to.Name} in {clock.ElapsedMilliseconds} ms: {party.Count} vessel{(party.Count == 1 ? "" : "s")}{(known ? $", {seconds:0} s after the last time" : ", for the first time")}"); return true;
    }
    static void Open(double radius, int seed, int terrain, PlanetDef planet) { if (Headless) { World.InitWorldData(radius, seed, terrain, planet); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; } else World.InitWorld(radius, seed, terrain, planet); }
}
