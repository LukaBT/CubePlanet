namespace CubePlanet;

/// <summary>
/// A ship that turns its nose to a direction by itself and holds it there (VESSELS.md section 76): along its way or back along it, across its orbit, away from the planet or to it, at the target, away from
/// it, or so that its port faces the target's port. Chosen beside the ball in the seat; a vessel keeps it (<see cref="Vessel.HoldTo"/>) when one gets up, and it is saved. Its reaction wheels turn it, its
/// engines' gimbals help while they burn, and its thrusters where the wheels alone would take long. The steering keys go first: while one is held, the pilot turns it. An autopilot flying it does too.
/// <para><b>The target</b> is a vessel, or a free port of one. While it is near (or told to) the ways along and back are those against the target: burning back along them stops the ship beside it.</para>
/// </summary>
public static class Pointing
{
    public const int None = 0, Along = 1, Back = 2, Normal = 3, Anti = 4, Out = 5, In = 6, At = 7, Away = 8, Port = 9, Burn = 10;
    /// <summary>Those that need a target.</summary>
    public static bool Aimed(int mode) => mode is At or Away or Port;
    static readonly string[] said = { "", "along its way", "back along its way", "across its orbit, to its north pole", "across its orbit, to its south pole", "away from the planet", "to the planet", "at the target", "away from the target", "its port facing the target's port", "the way the planned burn pushes" };

    // ---------- the target
    public static Vessel Target; static (int x, int y, int z)? cell;
    /// <summary>Whether the ways are those against the target: null: by itself, when both fly over the air and it is near.</summary>
    public static bool? Against;
    /// <summary>Nearer than this (m) and slower than that (m/s) against it, the ways go by the target.</summary>
    const double NearBy = 5000, Slow = 150;
    public static void Aim(Vessel t, (int x, int y, int z)? port) { Target = t; cell = port; Against = null; }
    public static void Clear() { Target = null; cell = null; Against = null; }
    /// <summary>The target as it is now (gone, broken off, or one's own ship since they docked: none).</summary>
    public static Vessel Now(Vessel me) { if (Target != null && (Target == me || Target.Count == 0 || !Vessels.All.Contains(Target))) Clear(); return Target; }
    /// <summary>The port picked, while it is there and free.</summary>
    public static VesselDocking.Port TargetPort() => Target != null && cell is { } c && VesselDocking.Ports(Target).FirstOrDefault(q => (q.X, q.Y, q.Z) == c) is { } p && !VesselDocking.Docked(Target, p.X, p.Y, p.Z, p.N) ? p : null;
    /// <summary>The ship's own free port that fits (any size where no port is picked), the one that looks most like its nose's way.</summary>
    public static VesselDocking.Port Mine(Vessel v) { int size = TargetPort()?.Size ?? 0; V3 nose = Nose(v); return VesselDocking.Ports(v).Where(q => (size == 0 || q.Size == size) && !VesselDocking.Docked(v, q.X, q.Y, q.Z, q.N)).OrderByDescending(q => M.Dot(q.NW, nose)).FirstOrDefault(); }
    public static V3 Spot => TargetPort() is { } p ? p.Face : Target.ToWorld(Target.CoM);
    /// <summary>How fast the ship moves against the target (both among the stars: over a turning ground two places move past each other).</summary>
    public static V3 SpeedTo(Vessel v) { V3 c = v.ToWorld(v.CoM), s = Target.ToWorld(Target.CoM); return Turning.Seen(c, v.Vel) - Turning.Seen(s, Target.Asleep ? new V3() : Target.Vel); }
    public static bool ByTarget(Vessel v) => Now(v) != null && (Against ?? !v.Asleep && !Target.Asleep && VesselPhysics.OnRails(v.ToWorld(v.CoM), v.BoundsRadius * 2) && (Spot - v.ToWorld(v.CoM)).Len < NearBy && SpeedTo(v).Len < Slow);

    // ---------- the directions
    /// <summary>The way a ship flies now: against the ground low down, among the stars over the air, or against its target.</summary>
    public static V3 Way(Vessel v) => v.Asleep ? new V3() : ByTarget(v) ? SpeedTo(v) : Turning.Shown(v.ToWorld(v.CoM), v.Vel);
    /// <summary>A direction from where something is and how it moves (null: there is none, it stands still or falls straight).</summary>
    public static V3? Of(int mode, V3 at, V3 way, V3 seen)
    {
        if (mode is Along or Back) return way.Len < .05 ? null : M.Nrm(way) * (mode == Along ? 1 : -1);
        V3 n = M.Cross(at, seen); if (seen.Len < .5 || n.Len < at.Len * seen.Len * 1e-3) return null; n = M.Nrm(n); if (mode is Normal or Anti) return n * (mode == Normal ? 1 : -1);
        V3 o = M.Nrm(M.Cross(seen, n)); return mode is Out or In ? o * (mode == Out ? 1 : -1) : null;
    }
    /// <summary>Against its way, low over the ground, a ship slower than this (m/s) stands up more and more: as good as stopped, its way turns over, and it turned over with it.</summary>
    const double Upright = 12;
    static bool LowOver(V3 c) => !World.Void && !World.Planet.NoGround && c.Len - World.R - Math.Max(0, LandingSite.Far(M.Nrm(c), 30).h) < 300;
    public static V3? Dir(Vessel v, int mode)
    {
        if (mode == Burn) return BurnPlan.Dir(v); V3 c = v.ToWorld(v.CoM); if (mode is Along or Back) { V3 way = Way(v); if (mode == Back && way.Len < Upright && LowOver(c) && !ByTarget(v)) { double w = Math.Clamp((way.Len - Upright / 3) / (Upright * 2 / 3), 0, 1); return M.Nrm((Of(Back, c, way, way) ?? new V3()) * w + M.Nrm(c) * (1 - w)); } return Of(mode, c, way, way); } if (mode < At) return Of(mode, c, new V3(), v.Asleep ? new V3() : Turning.Shown(c, v.Vel));
        if (Now(v) == null) return null; if (mode == Port) return TargetPort() is { } p && Mine(v) != null ? p.NW * -1 : null; V3 to = Spot - c; return to.Len < 1 ? null : M.Nrm(to) * (mode == At ? 1 : -1);
    }
    /// <summary>What points there: the pilot's nose; lining up, the port.</summary>
    static V3 Nose(Vessel v) => Pilot.Seated && Pilot.V == v ? v.DirToWorld(Pilot.PodFrame().y) : VesselPhysics.Get(v).Pod is { } && v.PointNose is { } n ? v.DirToWorld(n) : v.Ey;
    /// <summary>Can this vessel turn itself (reaction wheels), and is there such a direction now?</summary>
    public static bool Can(Vessel v, int mode) => VesselPhysics.Get(v).WheelTorque > 0 && Bearings.Of(v) == null && Dir(v, mode) != null;

    /// <summary>A button: the ship turns there and holds it; the same again: no more. What it says.</summary>
    public static string Press(Vessel v, int mode)
    {
        if (EngineGroups.Auto(v)) return "An autopilot is flying: switch it off first"; if (v.HoldTo == mode || mode == None) { Stop(v); return "Holds the attitude it has"; }
        if (VesselPhysics.Get(v).WheelTorque <= 0) return "This vessel has no reaction wheels to turn it"; if (Bearings.Of(v) != null) return "A ring station does not turn round"; if (v.Asleep) return "It stands on the ground: launch first";
        if (Dir(v, mode) == null) return mode == Burn ? "No burn is planned: click the ship's orbit on the map (M)" : mode == Port ? TargetPort() == null ? "Pick a free port of the target first" : "This ship has no free port that fits it" : mode >= At ? "Pick a target first" : "It hardly moves: there is no such direction now";
        v.HoldTo = mode; v.PointNose = Pilot.Seated && Pilot.V == v ? Pilot.PodFrame().y : null; v.PointWas = null; v.PointDone = false; v.Sas = true; v.HoldSpin = false; return "Points " + said[mode];
    }
    public static void Stop(Vessel v) { if (v.HoldTo == None) return; v.HoldTo = None; Let(v); v.Sas = true; v.HoldSpin = false; }
    static void Let(Vessel v) { v.Pitch = v.Yaw = v.Roll = 0; v.RcsTurn = new V3(); v.PointWas = null; v.PointDone = false; }

    // ---------- turning
    static void Turn(Vessel v, V3 ax, double ang) { if (ang < 1e-9) return; V3 c = v.ToWorld(v.CoM); v.Ex = M.Rot(v.Ex, ax, ang); v.Ey = M.Rot(v.Ey, ax, ang); v.Ez = M.Rot(v.Ez, ax, ang); VesselPhysics.Orthonormalise(v); v.Pos = c - v.DirToWorld(v.CoM); }
    /// <summary>After a tick: what coasts in time warp has gone on along its orbit, and the direction with it.</summary>
    public static void After()
    {
        foreach (var v in Vessels.All) { if (v.HoldTo == None || !v.PointDone || v.Asleep || v.Count == 0 || Dir(v, v.HoldTo) is not { } dir || v.HoldTo == Port && Mine(v) == null) continue; V3 f = v.HoldTo == Port ? Mine(v).NW : Nose(v), ax = M.Cross(f, dir); if (ax.Len > 1e-9) Turn(v, ax / ax.Len, Math.Atan2(ax.Len, M.Dot(f, dir))); }
    }
    /// <summary>The longest tick (s): short while one is turning; there, it coasts with it however long.</summary>
    public static double MaxDt { get { foreach (var v in Vessels.All) if (v.HoldTo != None && !v.Asleep && v.Count > 0 && !v.PointDone && !EngineGroups.Auto(v)) return .1; return double.PositiveInfinity; } }
    public static void Step(double dt) { List<Vessel> l = null; foreach (var v in Vessels.All) if (v.HoldTo != None && v.Count > 0) (l ??= new()).Add(v); if (l != null) foreach (var v in l) StepOne(v, dt); }
    static void StepOne(Vessel v, double dt)
    {
        if (EngineGroups.Auto(v)) { v.HoldTo = None; v.PointWas = null; v.PointDone = false; return; } if (v.Asleep) { Stop(v); return; }
        if (Aimed(v.HoldTo) && Now(v) == null || v.HoldTo == Port && TargetPort() == null) { bool mine = Pilot.V == v; Stop(v); if (mine) UI.Note("The target is gone: holds the attitude", 3); return; }
        if (Pilot.V == v && Pilot.Steering) { v.PointWas = null; v.PointDone = false; return; } if (Dir(v, v.HoldTo) is not { } dir) { Let(v); return; }
        V3 f = v.HoldTo == Port ? Mine(v).NW : Nose(v), c = v.ToWorld(v.CoM); double ang = Math.Atan2(M.Cross(f, dir).Len, M.Dot(f, dir)); V3 ax = M.Cross(f, dir); ax = ax.Len > 1e-9 ? ax / ax.Len : M.Nrm(M.Cross(f, Math.Abs(f.X) < .9 ? new V3(1, 0, 0) : new V3(0, 1, 0)));
        // time warp, coasting: there already, it is turned on with its orbit, without the wheels
        V3 still = v.AngVel + Turning.W; if (TimeWarp.Level > 0 && (v.PointDone || ang < .06 && still.Len < .05) && !(v.Engines.Count > 0 && v.Throttle > 0) && v.Trans.Len2 == 0 && VesselPhysics.OnRails(c, v.BoundsRadius * 2) && !VesselContacts.Near(v) && !(Joints.Any && Joints.In(v)) && Bearings.Of(v) == null)
        {
            Turn(v, ax, ang); v.AngVel = Turning.W * -1; v.Pitch = v.Yaw = v.Roll = 0; v.RcsTurn = new V3(); v.PointWas = null; v.PointDone = true; return;
        }
        // how fast the direction itself turns: the ship turns along with it (an orbit's way round, a target flying past)
        V3 along = new(); if (v.PointWas is { } was && dt > 0) { V3 r = M.Cross(was, dir); along = r / Math.Max(1e-3, dt); if (along.Len > .3) along = new V3(); } v.PointWas = dir; v.PointDone = false;
        var inf = VesselPhysics.Get(v); var I = VesselPhysics.WorldInertia(v); double tq = inf.WheelTorque + LaunchAutopilot.GimbalTorque(v, inf); if (tq <= 0) return; double a = tq / Math.Max(1, M.Dot(ax, VesselPhysics.Mul(I, ax)));
        // no faster than it can stop again in half the way that is left; near it, softly
        V3 want = ax * Math.Min(Math.Min(Math.Sqrt(2 * a * ang) * .5, ang * 1.2), .5) + along, need = VesselPhysics.Mul(I, (want - v.AngVel) * (1 / .3)) * (1 / tq); double most = Math.Max(Math.Abs(M.Dot(need, v.Ex)), Math.Max(Math.Abs(M.Dot(need, v.Ey)), Math.Abs(M.Dot(need, v.Ez)))); if (most > 1) need = need / most;
        v.Pitch = M.Dot(need, v.Ex); v.Roll = M.Dot(need, v.Ey); v.Yaw = M.Dot(need, v.Ez); v.RcsTurn = ang > .05 && v.Trans.Len2 == 0 && LaunchAutopilot.FlipTime(v) > 40 ? new V3(v.Pitch, v.Roll, v.Yaw) : new V3();
    }
}
