using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// Straight to a ship, from the map (VESSELS.md section 100): aboard it beside its seat, or into the seat. One moves as the ship does at that place from the first moment on (<see cref="Vessels.PointVel"/>, <see cref="Riding"/>):
/// beside a station in its orbit one floats there and is not left behind by it. To a ship left in another world: over to that world first.
/// </summary>
public static class Visit
{
    static (int id, bool seat)? due; static (int id, string world, bool seat)? after; static double till;
    /// <summary>After this frame's movement (the map asks while the screen is being drawn).</summary>
    public static void Want(Vessel v, bool seat) => due = (v.Id, seat);
    /// <summary>The same to one that was left in the world of another body.</summary>
    public static void Want(PlanetDef world, int id, bool seat) { after = (id, world.Name, seat); till = Renderer.NowMs + 120000; Travel.Want(world, false); }
    public static void Step()
    {
        if (after is { } a) { if (World.Planet.Name == a.world) { due = (a.id, a.seat); after = null; } else if (Renderer.NowMs > till) after = null; } // (Travel has been there first)
        if (due is not { } d) return; due = null; if (Vessels.ById(d.id) is not { Count: > 0 } v) { UI.Note("That ship is gone", 4); return; } UI.Note(To(v, d.seat), 5);
    }
    public static bool HasSeat(Vessel v) => VesselPhysics.Get(v).Pod != null;

    /// <summary>There now; what to tell.</summary>
    public static string To(Vessel v, bool seat)
    {
        if (Pilot.Seated && Pilot.V != v) Pilot.Leave(); var P = PlayerPhysics.P; if (P.ride != null && P.ride != v) P.ride = null; P.on = true; P.fly = P.space = false; P.rail = null; P.vel = P.vh = new V3(); P.vu = 0; TimeWarp.Reset();
        if (VesselPhysics.Get(v).Pod is { } pod) { if (Pilot.V != v) Pilot.Sit(v, pod.x, pod.y, pod.z); if (!seat) Pilot.Leave(); }
        else { V3 c = v.ToWorld(v.CoM); Pilot.StandBy(v, c, M.Nrm(c)); }
        if (!Pilot.Seated) { V3 eye = new(Camera.C.x, Camera.C.y, Camera.C.z), to = v.ToWorld(v.CoM) - eye; if (to.Len > 1.5) Camera.C.f = M.Nrm(to); }
        return Pilot.Seated ? $"You sit in {v.Name}" : $"You are {(P.ride == v ? "aboard" : "at")} {v.Name}{(!v.Asleep && VesselPhysics.OnRails(v.ToWorld(v.CoM), v.BoundsRadius * 2) ? ", and go round with it" : "")}";
    }

    // ---------- those in other worlds
    static readonly Dictionary<string, (DateTime at, List<(int id, string name, int blocks)> l)> left = new();
    /// <summary>The ships left in the world of another body (from its save); small bits of wrecks not.</summary>
    public static List<(int id, string name, int blocks)> LeftAt(PlanetDef d)
    {
        var none = new List<(int, string, int)>(); if (WorldSave.Home == null) return none; string f = Path.Combine(Travel.FolderOf(d.Name), "vessels", "vessels.json"); if (!File.Exists(f)) return none; var at = File.GetLastWriteTimeUtc(f); if (left.TryGetValue(f, out var q) && q.at == at) return q.l;
        var l = none; try { foreach (var n in JsonNode.Parse(File.ReadAllText(f))["vessels"].AsArray()) { int blocks = (int?)n["count"] ?? (int?)n["blocks"] ?? 999; if (blocks >= UI.ShipFrom) l.Add(((int)n["id"], (string)n["name"], blocks)); } } catch { } left[f] = (at, l); return l;
    }
}
