namespace CubePlanet;

/// <summary>
/// Moving a ship with its small thrusters by hand (R in a seat, VESSELS.md). They are blocks of their own, burn hydrogen and oxygen from tanks they touch or are piped to, and push away from their nozzles. While the mode is on the
/// keys that steer push it instead, as one sees it on the screen: A and D left and right, Shift and Ctrl up and down, W away from the eye and S back to it; the SAS keeps it from turning. Each of the three
/// ways one looks is given the ship's axis nearest to it, so it always goes straight along itself; which is which stays while a key is held. The arrows at the ship (<see cref="UI"/>) show the six and their keys.
/// </summary>
public static class Thrusters
{
    static Vessel on; static readonly int[] axis = { 0, 1, 2 }, sign = { 1, 1, 1 };
    /// <summary>Does the pilot move it by its thrusters now?</summary>
    public static bool On => on != null && Pilot.Seated && Pilot.V == on;
    public static bool Has(Vessel v) => v != null && VesselPhysics.Get(v).Engines.Any(e => e.D.Rcs);
    public static string Toggle(Vessel v)
    {
        if (On) { on = null; v.Trans = new V3(); return "Thrusters: steering as usual again"; }
        if (!Has(v)) return "No thrusters on it: RCS Thruster blocks, each touching a hydrogen and an oxygen tank"; if (EngineGroups.Auto(v)) return Pilot.Held(v);
        on = v; v.Sas = true; v.HoldSpin = false; v.Pitch = v.Yaw = v.Roll = 0; v.RcsTurn = new V3(); axis[0] = 0; axis[1] = 1; axis[2] = 2; Pair(v, false); return $"Moving by thrusters: the arrows show the keys. {Keybinds.Name("hook")}: steer again";
    }

    /// <summary>The way (its own frame) each of the six keys pushes it now: right, left, up, down, away, back.</summary>
    public static V3 Way(int k) { var (x, y, z) = Pilot.PodFrame(); int i = k >> 1; V3 a = axis[i] == 0 ? x : axis[i] == 1 ? y : z; return a * (sign[i] * ((k & 1) == 0 ? 1 : -1)); }
    static readonly int[][] Orders = { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } };
    /// <summary>Which of its axes lies nearest to right, up and away on the screen (another one only when it is clearly nearer: at half way they would jump to and fro).</summary>
    static void Pair(Vessel v, bool held)
    {
        if (held) return; var (px, py, pz) = Pilot.PodFrame(); V3[] own = { v.DirToWorld(px), v.DirToWorld(py), v.DirToWorld(pz) }, seen = { Camera.C.rt, Camera.C.up, Camera.C.f }; double Sum(int[] o) => Math.Abs(M.Dot(own[o[0]], seen[0])) + Math.Abs(M.Dot(own[o[1]], seen[1])) + Math.Abs(M.Dot(own[o[2]], seen[2]));
        int[] best = axis; double most = Sum(axis) + .2; foreach (var o in Orders) if (Sum(o) is var s && s > most) { most = s; best = o; } if (best != axis) best.CopyTo(axis, 0); for (int i = 0; i < 3; i++) { double d = M.Dot(own[axis[i]], seen[i]); if (Math.Abs(d) > .15) sign[i] = d < 0 ? -1 : 1; }
    }
    /// <summary>Each frame, right, up and away as asked for (-1..1).</summary>
    internal static void Push(Vessel v, double right, double up, double away)
    {
        bool held = right != 0 || up != 0 || away != 0; Pair(v, held); v.Trans = Way(0) * right + Way(2) * up + Way(4) * away; v.Sas = true; v.RcsTurn = new V3(); if (v.HoldTo == 0) v.Pitch = v.Yaw = v.Roll = 0;
    }

    /// <summary>The torque (N m) its thrusters give about an axis (its own frame), those that would mostly shove it left out, as they do not fire for a turn.</summary>
    public static double Torque(Vessel v, V3 about)
    {
        double s = 0; if (about.Len < 1e-12) return 0; about = M.Nrm(about); foreach (var e in VesselPhysics.Get(v).Engines) if (e.D.Rcs && !e.Out && !EngineGroups.ThrusterOff(v, e.Key)) { V3 t = M.Cross(e.At - v.CoM, e.Dir); double l = t.Len, c = l > 1e-9 ? M.Dot(t / l, about) : 0; if (c > .5 && l > .5) s += e.D.ThrustVac * l * c * c; } return s;
    }
    /// <summary>Thrusters far stronger than what else turns a ship (its wheels and engines, turn: N m) do as much of a turn as is wanted and no more: what is left of a torque (world, N m) the others can't give, as a share of theirs
    /// (RcsTurn). Weak ones only help along, full on. Fired full on for each little turn, those of a Starship burnt a tenth of its propellant on the way down and pushed it 2 km off its pad.</summary>
    internal static V3 Rest(Vessel v, V3 torque, double turn, double have)
    {
        double l = torque.Len, rest = l - turn; if (rest <= 0 || have <= 0) return new V3(); double k = Math.Min(1, rest / have); return k < .04 ? new V3() : new V3(M.Dot(torque, v.Ex), M.Dot(torque, v.Ey), M.Dot(torque, v.Ez)) * (k / l);
    }
    public const double Strong = 2;
    /// <summary>Let go of the keys with the SAS on: strong thrusters stop the turning they gave, down to what its wheels hold.</summary>
    internal static void Steady(Vessel v)
    {
        double w = v.AngVel.Len; if (!v.Sas || v.HoldSpin || w < .008) return; var inf = VesselPhysics.Get(v); V3 torque = VesselPhysics.Mul(VesselPhysics.WorldInertia(v), v.AngVel * -1); double have = Torque(v, new V3(M.Dot(torque, v.Ex), M.Dot(torque, v.Ey), M.Dot(torque, v.Ez))); if (have > Strong * inf.WheelTorque) v.RcsTurn = Rest(v, torque, 0, have);
    }

    /// <summary>How hard its thrusters push it that way (N; its own frame), those switched off or dry left out.</summary>
    public static double Force(Vessel v, V3 way) { double f = 0; foreach (var e in VesselPhysics.Get(v).Engines) if (e.D.Rcs && !e.Out && !v.RcsOff.Contains(e.Key)) f += e.D.ThrustVac * Math.Max(0, M.Dot(e.Dir, way)); return f; }
    /// <summary>What they burn: how full the tanks they reach are, the emptier of the two; for how many seconds of pushing one way it lasts.</summary>
    public static (double full, double secs) Left(Vessel v)
    {
        var inf = VesselPhysics.Get(v); var es = inf.Engines.Where(e => e.D.Rcs).ToList(); if (es.Count == 0) return (0, 0); double full = 1, secs = double.PositiveInfinity;
        foreach (var kind in es.GroupBy(e => (e.D.Fuel, e.D.Mix > 0 ? e.D.Oxidizer : null))) foreach (var (prop, ox) in new[] { (kind.Key.Fuel, false), (kind.Key.Item2, true) })
            {
                if (prop == null) continue; var (_, kg, cap) = FlightData.InTanks(v, kind).FirstOrDefault(q => q.prop == prop);
                full = Math.Min(full, cap > 0 ? kg / cap : 0); double flow = kind.Sum(e => ox ? e.D.OxidizerFlow : e.D.FuelFlow) / 6; if (flow > 0) secs = Math.Min(secs, kg / flow);
            }
        return (full, secs);
    }
}
