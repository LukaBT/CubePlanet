using OpenTK.Windowing.GraphicsLibraryFramework;

namespace CubePlanet;

/// <summary>
/// Benches: CP_PLAY plays a world as a player would, in the game loop: "time:action[=arg];..." (seconds from the bench's start), each
/// done once its time has come:
/// <list type="bullet">
/// <item>key=F: a key pressed (as typed: Space twice within 0.3 s toggles flying, F leaves a seat, R the tail hook, P the landing autopilot)</item>
/// <item>hold=W / free=W: a key held down, or let go (W A S D Space LeftShift LeftControl: walking, jumping, flying; in a seat any of its keys)</item>
/// <item>stick=pitch,roll,yaw: the seat's stick held there (-1..1), as the arrow-less keys would; stick=off lets go</item>
/// <item>turn=yaw,pitch: the view turned (degrees)</item>
/// <item>pic=name: a picture, CP_PLAYSHOT_name.png (CP_PLAYSHOT: the path's start), and a line of what is happening</item>
/// <item>set=Name,throttle: a vessel's throttle (someone at its helm); sit=Name: into a vessel's seat</item>
/// <item>log: that line alone; quit: the bench ends</item>
/// </list>
/// Each second a PLAY line: the player (aboard what, flying, height over it) and the vessel being flown.
/// </summary>
public static class PlayScript
{
    static readonly List<(double t, string a, string arg)> steps = Parse(Environment.GetEnvironmentVariable("CP_PLAY"));
    static int next; static double lastLog = -1;
    static readonly HashSet<Keys> held = new();
    static (double p, double r, double y)? stick;
    public static bool Active => steps.Count > 0;
    public static bool Quit, Pressing;

    static List<(double, string, string)> Parse(string s)
    {
        var l = new List<(double, string, string)>(); if (string.IsNullOrWhiteSpace(s)) return l;
        foreach (var part in s.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var ta = part.Split(':', 2); if (ta.Length < 2 || !double.TryParse(ta[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double t)) continue;
            var aa = ta[1].Split('=', 2); l.Add((t, aa[0].Trim(), aa.Length > 1 ? aa[1].Trim() : ""));
        }
        return l.OrderBy(x => x.Item1).ToList();
    }
    static double[] Nums(string a) => a.Split(',').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();

    /// <summary>One frame at el s: the steps due now (press: a key typed into the game).</summary>
    public static void Step(double el, Action<Keys> press)
    {
        while (next < steps.Count && steps[next].t <= el && Gpu.ShotPath == null)
        {
            var (t, a, arg) = steps[next++];
            switch (a)
            {
                case "key": Pressing = true; try { press(Enum.Parse<Keys>(arg)); } finally { Pressing = false; } Say(el, $"pressed {arg}"); break;
                case "hold": held.Add(Enum.Parse<Keys>(arg)); Say(el, $"holding {arg}"); break;
                case "free": held.Remove(Enum.Parse<Keys>(arg)); Say(el, $"let go of {arg}"); break;
                case "stick": if (arg == "off") stick = null; else { var n = Nums(arg); stick = (n[0], n[1], n[2]); } Say(el, $"stick {arg}"); break;
                case "turn": { var n = Nums(arg); Camera.Turn(n[0] * Math.PI / 180, n[1] * Math.PI / 180); break; }
                case "pic": Gpu.ShotPath = (Environment.GetEnvironmentVariable("CP_PLAYSHOT") ?? "play") + "_" + arg + ".png"; Say(el, "picture " + arg); break;
                case "set": { var kv = arg.Split(','); if (Vessels.All.FirstOrDefault(o => o.Name == kv[0]) is { } sv) { sv.Throttle = double.Parse(kv[1], System.Globalization.CultureInfo.InvariantCulture); sv.Asleep = false; } Say(el, $"{kv[0]}'s throttle at {kv[1]} (someone at its helm)"); break; }
                case "sit": { if (Vessels.All.FirstOrDefault(o => o.Name == arg) is { } sv && VesselPhysics.Get(sv).Pod is { } pod) { if (Pilot.Seated) Pilot.Leave(); Pilot.Sit(sv, pod.x, pod.y, pod.z); } Say(el, $"into {arg}'s seat"); break; }
                case "dump":
                    {   // dump=Vessel,block: each such block's state on that vessel (its entity's numbers, its network)
                        var kv = arg.Split(','); int bid = GameAssets.BlockReg.Id(kv[1]);
                        if (Vessels.All.FirstOrDefault(o => o.Name == kv[0]) is { } dv)
                            foreach (var c in dv.Cells().Where(c => c.id == bid).Take(6))
                            {
                                var e = dv.Entity(c.x, c.y, c.z);
                                Console.WriteLine($"PLAY dump {kv[1]} ({c.x},{c.y},{c.z}): {(e == null ? "no entity" : string.Join(" ", e.Numbers.Select(n => $"{n.Key}={n.Value:0.###}")) + $" pos.V {e.Pos.V} net {EnergyNet.NetOf.ContainsKey(e.Pos.Key)}")}");
                            }
                        break;
                    }
                case "log": Say(el, arg); break;
                case "quit": Quit = true; break;
            }
        }
        if (el >= lastLog + 1) { lastLog = Math.Floor(el); Say(el, null); }
    }
    static void Say(double el, string what)
    {
        var P = PlayerPhysics.P; string where;
        if (Pilot.Seated) where = $"seated in {Pilot.V.Name}";
        else if (P.ride is { } v) { V3 l = v.ToLocal(P.p); where = $"aboard {v.Name} at ({l.X:0.0}, {l.Y:0.0}, {l.Z:0.0}), {(P.fly ? "FLYING" : Riding.Ground ? "standing" : Riding.Floating ? "floating" : "in the air")}"; }
        else where = $"{(P.space ? "free flight" : P.fly ? "FLYING over the planet" : P.gnd ? "on the ground" : P.wet ? "in water" : "in the air")}";
        string fl = Pilot.V is { } pv ? $" | {pv.Name}: {pv.Vel.Len:0.0} m/s, {pv.ToWorld(pv.CoM).Len - World.R:0} m up, throttle {pv.Throttle:0.00}{(pv.HookDown ? ", hook down" : "")}{(Carriers.HookText(pv) is { Length: > 0 } ht ? ", " + ht : "")}" : "";
        string land = LandingAutopilot.V != null || LandingAutopilot.Phase is LandingAutopilot.Landed or LandingAutopilot.Failed ? " | landing: " + (LandingAutopilot.V != null ? LandingAutopilot.State : LandingAutopilot.Log.LastOrDefault()?.Trim()) : "";
        string others = string.Join(", ", Vessels.All.Where(o => o.Count > 0 && o != Pilot.V).Take(8).Select(o => $"{o.Name} {o.Vel.Len:0.0} m/s{(o.Asleep ? " asleep" : "")}"));
        Console.WriteLine($"PLAY {el,5:0.0}s {(what != null ? "[" + what + "] " : "")}{where}, speed {(P.ride != null || P.space ? Riding.WorldVel() : P.vh + PlayerPhysics.UpVec(P.p) * P.vu).Len:0.0} m/s{fl}{land} | {others}{(UI.toast is { Length: > 0 } t ? " | note: " + t : "")}");
    }
    /// <summary>Does the script hold k? (The seat's keys: Pilot.Controls.)</summary>
    public static bool Down(Keys k) => held.Contains(k);
    /// <summary>The keys the script holds, in place of the keyboard's (benches ignore the keyboard).</summary>
    public static void Input(ref double fw, ref double sd, ref bool jump, ref bool sneak, ref bool ctrl)
    {
        if (held.Count == 0) return;
        fw = (held.Contains(Keys.W) ? 1 : 0) - (held.Contains(Keys.S) ? 1 : 0); sd = (held.Contains(Keys.D) ? 1 : 0) - (held.Contains(Keys.A) ? 1 : 0);
        jump = held.Contains(Keys.Space); sneak = held.Contains(Keys.LeftShift); ctrl = held.Contains(Keys.LeftControl);
    }
    /// <summary>The seat's stick, where the script holds it.</summary>
    public static void Stick() { if (stick is { } s && Pilot.Seated) { Pilot.V.Pitch = s.p; Pilot.V.Roll = s.r; Pilot.V.Yaw = s.y; } }
}
