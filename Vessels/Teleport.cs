using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// Straight to any planet, moon or star of the universe, from the map (TELEPORT ME, TELEPORT WITH MY SHIP). On foot: to the place a new world would begin there; where there is no ground
/// to stand on (a giant, a star, a loose moon), floating beside it. With the ship: into a round orbit, or beside a moon too small to orbit. What is left behind is saved and waits, as on any other way there.
/// </summary>
public static partial class Travel
{
    static (PlanetDef to, bool ship)? wanted;
    /// <summary>Teleport there after this frame's movement (the map asks while the screen is being drawn).</summary>
    public static void Want(PlanetDef to, bool ship) => wanted = (to, ship);
    /// <summary>Has one a ship to take along?</summary>
    public static bool HasShip => Pilot.Seated && Pilot.V.Rock == null;

    /// <summary>The vessel, all that is joined to it, and what is parked in it.</summary>
    static List<Vessel> Whole(Vessel lead)
    {
        var l = new List<Vessel> { lead }; void Add(Vessel v) { if (v != null && v.Rock == null && !l.Contains(v)) l.Add(v); }
        for (int i = 0; i < l.Count; i++)
        {
            var v = l[i]; foreach (var o in Joints.Group(v)) Add(o); if (Bearings.Of(v) is { } b) { Add(b.Ring); Add(b.Spine); }
            foreach (var o in Vessels.All) if (o.Count > 0 && o.Count < v.Count) { V3 q = v.ToLocal(o.ToWorld(o.CoM)); if (q.X > v.MinX && q.X < v.MaxX + 1 && q.Y > v.MinY && q.Y < v.MaxY + 1 && q.Z > v.MinZ && q.Z < v.MaxZ + 1) Add(o); }
        }
        return l;
    }
    /// <summary>A place to be beside this world's body with nothing under one, and the speed that keeps one there: over its day side.</summary>
    static (V3 at, V3 vel) Beside(double room)
    {
        var d = World.Planet; V3 s = Sky.SUN, u = new(s.X, 0, s.Z), y = new(0, 1, 0); u = M.Rot(u.Len > .1 && d.Kind != PlanetKind.Star ? M.Nrm(u) : new V3(1, 0, 0), y, .6); double r = World.R + MoonPilot.Usual(d);
        if (d.Kind == PlanetKind.Star) { r = World.R * 11; if (d.Star.Kind >= StarKind.White) { r = World.R * 24; if (P.on || Pilot.Seated) r = Math.Max(r, Math.Cbrt(PlanetBody.Mu * Math.Pow(300 / (2 * Math.PI), 2))); u = M.Rot(u, M.Nrm(M.Cross(u, y)), -.1); } } /* (one that is in an orbit: no faster than once round in five minutes; near a small one it would be a hundred times a second) */ else if (MoonPilot.Tiny(d)) { if (!World.Void) TerrainGen.Terrain(u.X, u.Y, u.Z, 0); return (u * (Math.Max(d.GameRadius + MoonPilot.Usual(d), (World.Moon?.Far(u) ?? World.R + TerrainGen.gH) + 100) + room), new V3()); }
        if (d.Ring.Thick > 0) { r = World.R * 3.4; u = M.Nrm(u + y * .42); } // (over its rings and outside them, where they are seen whole)
        return (u * r, M.Nrm(M.Cross(y, u)) * Math.Sqrt(PlanetBody.Mu / r));
    }

    /// <summary>To that body, alone or with the ship one sits in. False: it could not (a note says why), everything is as it was.</summary>
    public static bool Teleport(PlanetDef to, bool withShip)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew(); var from = World.Planet; var lead = withShip && HasShip ? Pilot.V : null; bool on = P.on || Pilot.Seated;
        TempSave(from); double hours = Orrery.Hours, days = GameClock.Days; string left = WorldSave.Current, folder = FolderOf(to.Name); bool known = File.Exists(Path.Combine(folder, "world.json")), here = to.Name == from.Name;
        MoonPilot.Abort(); TripPilot.Abort(); if (OrbitAutopilot.V != null) OrbitAutopilot.Abort(); if (PlacePilot.V != null) PlacePilot.Abort(); if (LandingAutopilot.V != null) LandingAutopilot.Abort(); if (LaunchAutopilot.V != null) LaunchAutopilot.Abort(); if (AirlessPilot.V != null) AirlessPilot.Abort(); CapsuleReturn.Abort(); if (DockAutopilot.V != null) DockAutopilot.Abort();
        var party = lead == null ? new List<Vessel>() : Whole(lead); var ids = party.Select(v => v.Id).ToHashSet(); V3 com = lead?.ToWorld(lead.CoM) ?? new(), vel0 = lead?.Vel ?? new(), cam = new V3(C.x, C.y, C.z) - com; double room = lead?.BoundsRadius ?? 0; bool chase = Pilot.Chase;
        void There(V3 at, V3 vel) { C.x = at.X + cam.X; C.y = at.Y + cam.Y; C.z = at.Z + cam.Z; Pilot.Chase = chase; Orrery.Step(new V3(C.x, C.y, C.z)); TimeWarp.Reset(); if (MoonPilot.Tiny(World.Planet) && Pilot.Seated) MoonPilot.StandOff(Pilot.V, out _); UI.Note($"Your ship is {(MoonPilot.Tiny(World.Planet) ? "beside" : "in an orbit round")} {World.Planet.Name}", 6); }

        if (here && lead != null)
        {   // up into an orbit of the same body
            var (at, vel) = Beside(room); vel = Turning.Against(at, vel); foreach (var v in party) { v.Pos += at - com; v.Vel = v.Vel - vel0 + vel; v.Asleep = false; v.Home = false; v.Rail = null; v.Throttle = 0; v.SleepT = 0; } There(at, vel); return true;
        }
        if (lead == null && Pilot.Seated) Pilot.Leave();
        try { WorldSave.Save(); } catch (Exception e) { UI.Note("Staying here, the world could not be saved: " + e.Message, 8); return false; }
        JsonObject ships = null; Dictionary<string, (int count, byte[] data)> things = null; JsonArray rooms = null, wires = null; if (lead != null) ships = WorldSave.TakeParty(party, out things, out rooms, out wires);
        JsonNode j = known ? WorldSave.ReadInfo(folder) : null; double lies = Orrery.LiesAt(to, hours, j), seconds = known && !here ? (hours - ((double?)j["sky_hours"] ?? hours)) / Orrery.HoursPerSecond : 0; V3 eye = new(), f = new(), up = new(), place = new(), speed = new();
        // (the same moment there; on foot, where one never was, it is nine in the morning: how its world lies is still open)
        void Moment() { Sky.Epoch = hours; Sky.Day = 0; Sky.Ahead = (double?)j?["sky_ahead"] ?? 0; if (!World.Planet.IsMoon && World.Planet.Kind != PlanetKind.Star) { if (known || lead != null) Sky.SUNA = Orrery.SunFor(lies, World.Planet, hours); else Sky.SetHour(9, true); } Orrery.Season(false); Orrery.Step(new V3(C.x, C.y, C.z)); }
        try
        {
            Into(folder, known, j, to); (eye, f, up) = (new V3(C.x, C.y, C.z), C.f, C.u); Moment(); (place, speed) = Beside(room); speed = Turning.Against(place, speed);
            if (lead != null)
            {
                foreach (var n in ships["vessels"].AsArray()) { n["pos"] = Arr(Vec(n["pos"]) + place - com); n["vel"] = Arr(Vec(n["vel"]) - vel0 + speed); n["home"] = null; n["asleep"] = false; n["throttle"] = 0; } WorldSave.AddParty(folder, ships, things, rooms, wires);
            }
            WorldSave.LoadInto(folder, restorePlayer: false);
        }
        catch (Exception e) { Undo(left, to, e); return false; }

        C.x = eye.X; C.y = eye.Y; C.z = eye.Z; Moment(); if (!known) GameClock.Days = days; InOrbit(seconds, ids);
        if (lead != null) There(place, speed);
        else
        {
            if (Pilot.Seated) Pilot.Leave(); P.ride = null; P.rail = null; P.on = on; P.space = P.fly = false; P.vel = P.vh = new V3(); P.vu = 0; C.f = f; C.u = up;
            if (World.Void && !World.Rock) { V3 u = M.Nrm(place), side = M.Nrm(M.Cross(new V3(0, 1, 0), u)); C.x = place.X; C.y = place.Y; C.z = place.Z; C.f = u * -1; C.u = M.Cross(u, side); }
            if (on) { PlayerPhysics.ToPlayer(); if (World.Void) { P.space = true; if (!World.Rock) P.vel = speed; } else { V3 u = M.Nrm(P.p); TerrainGen.Terrain(u.X, u.Y, u.Z, 0); P.fly = TerrainGen.gH < 0; } } // (nothing but sea there: flying over it)
            TimeWarp.Reset(); Orrery.Step(new V3(C.x, C.y, C.z)); UI.Note($"You are {(World.Void ? "at" : "on")} {World.Planet.Name}", 6);
        }
        try { if (lead != null) WorldSave.Dropped(left, ids); WorldSave.Save(); } catch (Exception e) { UI.Note("Saving failed: " + e.Message, 8); }
        Console.WriteLine($"TELEPORT from {from.Name} to {to.Name} in {clock.ElapsedMilliseconds} ms: {(lead == null ? "on foot" : $"{party.Count} vessel(s)")}{(known ? "" : ", for the first time")}"); return true;
    }
}
