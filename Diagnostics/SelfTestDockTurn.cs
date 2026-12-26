namespace CubePlanet;

public static partial class SelfTest
{
    // A rocket docked sideways (VESSELS.md section 17, after the user's try): an upright ship (a pod, a nose cone, cables round its nose port)
    // joins a heavier one whose port faces east, so the ship's up becomes the other's west. Its pod and nose cone turn with it (any way up),
    // the cables of both reconnect across the join, and a pilot in that pod steers and looks in the pod's frame.
    static void DockTurnTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int pod = Id("command_pod"), cone = Id("nose_cone"), port = Id("docking_hatch_1"), cable = Id("copper_cable"), wall = Id("tank_wall");
        int Facing(int id, string f) { var ff = DEFS[id].State.Find("facing"); int i = ff == null ? -1 : Array.IndexOf(ff.Values, f); return i < 0 ? 0 : (int)ff.With(0, i); }
        bool Link(Vessel v, int x, int y, int z, string dir)
        {
            var d = DEFS[v.Get(x, y, z)]; var s = d?.State.Find(dir); return s != null && s.Index((uint)v.StateAt(x, y, z)) == 1;
        }
        var pilotWas = (Pilot.V, Pilot.PX, Pilot.PY, Pilot.PZ);
        try
        {
            Vessels.Clear();
            V3 far = new(0, R * 3, 0);
            // A: a row of tank walls ending in a port facing east, cables on its four sides
            var a = new Vessel { Name = "Hub", Asleep = false, Sas = false, Ex = new V3(1, 0, 0), Ey = new V3(0, 1, 0), Ez = new V3(0, 0, 1), Pos = far };
            for (int x = -12; x <= 0; x++) for (int y = -1; y <= 1; y++) a.Set(x, y, 0, wall);
            a.Set(1, 0, 0, port, Facing(port, "east"));
            foreach (var (y, z) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) a.Set(1, y, z, cable);
            Vessels.Add(a);
            // B: upright, its port facing up on its nose; the pod under it, a nose cone and cables beside the port; turned so its up is A's west
            var b = new Vessel { Name = "Rocket", Asleep = false, Sas = false, Ex = new V3(0, 1, 0), Ey = new V3(-1, 0, 0), Ez = new V3(0, 0, 1), Pos = far + new V3(4, 0, 0) };
            b.Set(0, 0, 0, pod); b.Set(0, 1, 0, port, Facing(port, "up")); b.Set(1, 0, 0, cone);
            foreach (var (x, z) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) b.Set(x, 1, z, cable);
            Vessels.Add(b);
            var pa = VesselDocking.Ports(a).First(); var pb = VesselDocking.Ports(b).First();
            var m = VesselDocking.Dock(pa, pb, out string why);
            // B's cells in A's grid: the pod two cells east of A's port (its up now west), the cone beside it, B's cables round A's port
            (int x, int y, int z) podAt = default, coneAt = default; bool found = false;
            if (m != null) foreach (var (x, y, z, id, _) in m.Cells()) { if (id == pod) { podAt = (x, y, z); found = true; } if (id == cone) coneAt = (x, y, z); }
            int po = found ? BlockOrient.Of(m.StateAt(podAt.x, podAt.y, podAt.z)) : -1, co = m == null ? -1 : BlockOrient.Of(m.StateAt(coneAt.x, coneAt.y, coneAt.z));
            int links = m == null ? 0 : new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }.Count(q => Link(m, 1, q.Item1, q.Item2, "east"));
            // the cables' links are what placing them now would give (none left over from B's grid)
            var before = m?.Cells().Where(c => c.id == cable).Select(c => c.state).ToList();
            if (m != null) VesselEditing.Reconnect(m);
            var after = m?.Cells().Where(c => c.id == cable).Select(c => c.state).ToList();
            Check(m == a && found && podAt == (3, 0, 0) && BlockOrient.Dir[po] == (-1, 0, 0) && BlockOrient.Dir[co] == (-1, 0, 0) && links == 4 && before.SequenceEqual(after),
                  $"a rocket docked sideways: its pod at {podAt} and nose cone way up {(po < 0 ? "?" : BlockOrient.Names[po])} / {(co < 0 ? "?" : BlockOrient.Names[co])} (the hub's west, the rocket's up), {links} of 4 cables joined across the docking ports, the links settled {why}");
            // a pilot in that pod: up is the pod's up, W pitches about the pod's own right
            Pilot.V = m; (Pilot.PX, Pilot.PY, Pilot.PZ) = podAt;
            var (px, py, pz) = Pilot.PodFrame();
            Check((py - new V3(-1, 0, 0)).Len < 1e-9 && Math.Abs(M.Dot(px, py)) < 1e-9 && (M.Cross(px, py) - pz).Len < 1e-9,
                  $"seated in that pod, its frame in the hub's grid: right {px}, up {py}, back {pz}");
        }
        finally { (Pilot.V, Pilot.PX, Pilot.PY, Pilot.PZ) = pilotWas; Vessels.Clear(); }
    }
}
