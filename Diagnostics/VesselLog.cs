namespace CubePlanet;

/// <summary>Benches: CP_VESSELLOG = seconds prints each vessel every that often (its speed, height, its wheels on the ground and on rails,
/// how far they are off their rails' lines, its joints): a vehicle watched in the real game loop.</summary>
public static class VesselLog
{
    public static readonly double Every = double.TryParse(Environment.GetEnvironmentVariable("CP_VESSELLOG"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double e) ? e : 0;
    static double next; static readonly bool Detail = Environment.GetEnvironmentVariable("CP_VESSELLOG_WHEELS") != null;
    public static void Step(double el)
    {
        if (Every <= 0 || el < next) return; next = el + Every;
        foreach (var v in Vessels.All)
        {
            if (v.Count == 0) continue; var inf = VesselPhysics.Get(v); var ws = inf.Wheels;
            string wheels = ws.Count == 0 ? "" : $"  wheels {ws.Count(w => w.Touch)}/{ws.Count} on rails {ws.Count(w => w.OnRail)} off-line max {(ws.Any(w => w.OnRail) ? ws.Where(w => w.OnRail).Max(w => Math.Abs(w.RailOff)) : 0):0.00} m flange max {(ws.Count > 0 ? ws.Max(w => w.FlangeForce) / 1000 : 0):0.0} kN";
            if (Detail) foreach (var w in ws)
                {
                    string under = "";
                    if (!w.Touch)
                    {   // (what is under it: the block and whether its chunk is loaded)
                        V3 q = v.ToWorld(w.At) + v.DirToWorld(w.Down) * (w.D.Radius + .05);
                        under = BlockPos.TryAt(q.X, q.Y, q.Z, out var bp) ? $" under: {BN[bp.Loaded ? bp.Id : 0]} loaded {bp.Loaded} cell {bp}" : " under: nothing";
                    }
                    Console.WriteLine($"VESSELLOG   wheel {w.X},{w.Z} of {v.Name}: {(w.Touch ? "touch" : "AIR")} {(w.OnRail ? "rail" : "-")} off {w.RailOff:+0.00;-0.00} load {w.Load / 1000:0.0} kN flange {w.FlangeForce / 1000:0.0} kN upright {w.Upright}{under}");
                }
            Console.WriteLine($"VESSELLOG {el:0.0}s {v.Name}: {(v.Asleep ? "asleep" : "awake")} speed {v.Vel.Len:0.0} m/s height {v.ToWorld(v.CoM).Len - World.R:0.0} m tilt {Math.Acos(Math.Clamp(M.Dot(v.Ey, M.Nrm(v.ToWorld(v.CoM))), -1, 1)) * 180 / Math.PI:0.0} throttle {v.Throttle:0.00}{wheels}{(Joints.In(v) ? $"  joined to {Joints.Group(v).Count - 1}" : "")}");
        }
    }
}
