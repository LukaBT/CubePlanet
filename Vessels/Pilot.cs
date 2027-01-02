using OpenTK.Windowing.GraphicsLibraryFramework;

namespace CubePlanet;

/// <summary>
/// The player seated in a vessel's command pod (right-click the pod). W / S pitch, A / D yaw, Q / E roll, Shift / Ctrl throttle up / down,
/// Z full throttle, X cut, Space next stage, T SAS mode (hold attitude, hold spin, off), C chase camera / inside the pod (and round the boosters flying home), F leave the seat,
/// G the launch autopilot to the station in orbit (on the pad: it waits for the window, flies up and docks; G again: off). The mouse looks around as
/// usual; the chase camera sits behind the vessel along the view.
/// </summary>
public static class Pilot
{
    public static Vessel V; public static int PX, PY, PZ; public static bool Chase = true;
    public static bool Seated => V != null && Vessels.All.Contains(V) && V.Get(PX, PY, PZ) != 0;
    /// <summary>The seat faces where it goes (a helm: boats, planes, cars), not up (a rocket's pod).</summary>
    public static bool Helm => V != null && DEFS[V.Get(PX, PY, PZ)]?.Vessel is { NoseForward: true };
    static double zeroHold;
    /// <summary>A steering key is held: it goes before a direction the ship is held to.</summary>
    public static bool Steering { get; internal set; }

    public static void Sit(Vessel v, int x, int y, int z)
    {
        if (v.Build != null) { UI.Note($"{v.Name} is still being built", 3); return; } if (V != null && V != v) Leave();
        V = v; PX = x; PY = y; PZ = z; v.Pitch = v.Yaw = v.Roll = 0; v.SetRider(Mass(), x, y, z); P.space = false; P.ride = null;
        if (Helm && v.Sas && Rotors.Lifts(v)) { UI.Note("At the helm, on rotors. Shift / Ctrl up and down (let go: it holds its height), W/S ahead and back (let go: it stops), A/D turn, Q/E sideways, X rotors off, T flies it by hand, M goes to a place by itself, C camera, F leave", 8); return; }
        if (Helm) { UI.Note("At the helm. Shift / Ctrl throttle (rotors: how hard they lift; past zero: astern, with propellers or driven wheels), X stop, A/D steer, B brake, W/S pitch, Q/E roll, T SAS, M goes to a place by itself, C camera, F leave", 8); return; }
        UI.Note("Seated. M: the map, where to fly and the autopilot that does. Tab: the ship. Space next stage, Z full throttle, X cut, Shift / Ctrl more and less, W/S A/D Q/E steer, Alt the mouse pointer (buttons beside the ball), C camera, F leave", 8);
    }

    /// <summary>Out of the seat: the player stands beside the pod, aboard the vessel (Riding: floating in orbit, standing on a pad), in
    /// the nearest place the body fits that the seat reaches without going through a block (<see cref="Riding.SpotNear"/>: never in a
    /// wall, a deck or outside the hull). Where there is none: the first free spot around it, else on top of the vessel, moving as the
    /// vessel moves there.</summary>
    public static void Leave()
    {
        var v = V; V = null; UI.Pointer = false; if (v == null) return;
        v.Pitch = v.Yaw = v.Roll = v.Brake = v.RotorClimb = 0; v.RcsTurn = new V3(); v.SetRider(0, 0, 0, 0);
        if (!P.on) return;
        V3 c = v.ToWorld(PX + .5, PY + .5, PZ + .5), up = M.Nrm(c);
        if (Vessels.All.Contains(v) && Riding.SpotNear(v, v.ToLocal(c), (PX, PY, PZ), M.Nrm(v.CellDir(PX, PY, PZ, PodUp(v))), out V3 feet, out var way))
        {
            V3 at = v.ToWorld(feet); Riding.BoardAt(v, Vessels.PointVel(v, at), feet, way); return;
        }
        StandBy(v, c, up);
    }
    /// <summary>The player beside a place of a vessel, or on top of it where there is no room, moving as it moves there.</summary>
    internal static void StandBy(Vessel v, V3 c, V3 up)
    {
        var tries = new List<V3>();
        foreach (var d in new[] { v.Ex, -v.Ex, v.Ez, -v.Ez }) for (double k = 1.3; k <= 4; k += .9) tries.Add(c + d * k - up * .5);
        tries.Add(v.BoundsCentre + up * (v.BoundsRadius + 1));
        foreach (var t in tries) if (!Collision.Pcol(t, PlayerPhysics.HW)) { P.p = t; break; }
        // the player keeps the velocity of the seat's spot on the vessel (its spin included) and from now on falls on their own
        V3 vel = Vessels.PointVel(v, P.p + up * .9);
        if (!v.Asleep && Riding.Near(v, P.p, Riding.Reach)) { var podUp = VesselPhysics.Get(v).Pod == null ? v.DirToLocal(up) : PodUp(v); Riding.Board(v, vel); Riding.TryUp(podUp); return; } // floating: the pod's floor
        PlayerPhysics.StartSpace(vel); PlayerPhysics.SyncCam();
    }

    /// <summary>The player's kg: the body (the player entity's mass) and everything carried (hotbar, main inventory, the stack on the mouse).</summary>
    public static double Mass() => Body + Carried;
    /// <summary>The player's own kg, without what they carry.</summary>
    public static double Body => GameAssets.EntityReg.All.FirstOrDefault(d => d.IdName == "player")?.Mass ?? 70;
    /// <summary>The kg of everything carried.</summary>
    public static double Carried => PlayerInventory.Hotbar.Sum(CubePlanet.Mass.Of) + PlayerInventory.Main.Sum(CubePlanet.Mass.Of) + CubePlanet.Mass.Of(UI.cursor);
    /// <summary>Each frame: the seat carries what the player carries now.</summary>
    public static void UpdateMass() { if (Seated && Math.Abs(V.RiderMass - Mass()) > 1e-9) V.SetRider(Mass(), PX, PY, PZ); }

    /// <summary>Does it stand on wheels that steer?</summary>
    static bool Drives(Vessel v) { foreach (var w in VesselPhysics.Get(v).Wheels) if (w.Touch && w.D.Steer > 0) return true; return false; }
    /// <summary>Held keys each frame: steering and throttle (menu: nothing held).</summary>
    public static void Controls(KeyboardState kb, double dt, bool menu)
    {
        Steering = false; if (!Seated) return;
        if (menu && !PlayScript.Active) { V.Pitch = V.Yaw = V.Roll = 0; V.RcsTurn = new V3(); return; }
        bool Down(Keys k) => PlayScript.Active ? PlayScript.Down(k) : Keybinds.Down(kb.IsKeyDown, k, true); double K(Keys a, Keys b) => (Down(a) ? 1 : 0) - (Down(b) ? 1 : 0); // (benches: the keys CP_PLAY holds)
        if (VesselDocking.Assist == V) { V.RcsTurn = new V3(); return; } // the docking autopilot has the controls
        if (EngineGroups.Auto(V)) { if (Down(Keys.LeftShift) || Down(Keys.LeftControl)) Refuse(); return; } // so have the others (off: G; Tab, Orbit; P; Tab, Docking)
        if (Thrusters.On) { Steering = false; Thrusters.Push(V, K(Keys.D, Keys.A), K(Keys.LeftShift, Keys.LeftControl), K(Keys.W, Keys.S)); V.Brake = Down(Keys.B) ? 1 : 0; return; } // (R: the steering keys move it)
        // the keys act in the pod's own frame (a pod docked sideways into a station: W still pitches its nose down)
        // (at a helm: A / D turn about its up, Q / E roll about its front)
        var (px, py, pz) = PodFrame(); V3 u = Helm ? px * K(Keys.S, Keys.W) + py * K(Keys.A, Keys.D) + pz * K(Keys.Q, Keys.E) : px * K(Keys.S, Keys.W) + py * K(Keys.E, Keys.Q) + pz * K(Keys.A, Keys.D);
        if (!Helm && K(Keys.A, Keys.D) != 0 && Drives(V)) u += V.DirToLocal(M.Nrm(V.ToWorld(V.CoM))) * K(Keys.A, Keys.D) - pz * K(Keys.A, Keys.D); // (a car round a pod whose nose points up: A and D steer it, they don't roll it over)
        Steering = u.Len2 > 0; if (V.HoldTo != 0 && !Steering) u = new V3(V.Pitch, V.Roll, V.Yaw); /* (held to a direction: Pointing turns it) */ V.Pitch = u.X; V.Roll = u.Y; V.Yaw = u.Z; if (V.HoldTo == 0 || Steering) V.RcsTurn = u; if (V.HoldTo == 0 && !Steering) Thrusters.Steady(V); // the RCS thrusters help turn (and spin up a ring with thrusters at its rim)
        if (VesselDocking.Assist != V) V.Trans = px * K(Keys.L, Keys.J) + py * K(Keys.H, Keys.N) + pz * K(Keys.K, Keys.I);
        // the throttle: 0..1, or -1..1 with propellers or driven wheels (astern); crossing zero it stops there until the key is let go and pressed again
        V.Brake = Down(Keys.B) ? 1 : 0; // (the wheels' brakes, held)
        var pinf = VesselPhysics.Get(V); double thr = K(Keys.LeftShift, Keys.LeftControl), lo = pinf.Props.Count > 0 || pinf.Wheels.Any(w => w.D.Power > 0) ? -1 : 0;
        if (V.Sas && !V.HoldSpin && Rotors.Lifts(V))
        {   // on rotors, the SAS on: up and down, the height held between (Rotors.Assist)
            V.RotorClimb = thr; if (thr > 0 && !V.RotorHold) Rotors.Engage(V); return;
        }
        if (thr > 0 && zeroHold == 0 && V.Throttle < .05 && pinf.Rotors.Count > 0 && pinf.Props.Count == 0 && pinf.Engines.Count == 0 && pinf.Wheels.Count == 0 && !Rotors.Lifts(V))
            UI.Note($"Too heavy for its rotors: {V.Mass / 1000:0.0} t{(Mass() > 500 ? $", {Mass() / 1000:0.0} t of it what you carry" : "")}", 5);
        if (thr == 0) zeroHold = 0;
        else if (zeroHold == 0)
        {
            double was = V.Throttle, now = Math.Clamp(was + thr * dt * .6, lo, 1);
            if (was != 0 && Math.Sign(now) != Math.Sign(was)) { now = 0; zeroHold = 1; }
            V.Throttle = now;
        }
    }

    /// <summary>Which autopilot has a ship's controls, and how to get them back.</summary>
    public static string Held(Vessel v) => (LaunchAutopilot.V == v ? $"The launch autopilot has the controls ({Keybinds.Name("launch")}: off)" : LandingAutopilot.V == v || PlacePilot.V == v ? $"The {(PlacePilot.V == v ? "" : "landing ")}autopilot has the controls ({Keybinds.Name("land")}: off)" : VesselDocking.Assist == v ? $"The docking autopilot has the controls ({Keybinds.Name("dock")}: off)"
        : $"The {(MoonPilot.V == v || TripPilot.V == v ? "mission" : DockAutopilot.V == v ? "docking" : OrbitAutopilot.V == v ? "orbit" : "landing")} autopilot has the controls (off: {Keybinds.Name("map")}, the map)");
    static void Refuse() => UI.Note(Held(V), 3);

    /// <summary>A key pressed while seated; true when it was a flight key.</summary>
    public static bool Key(Keys k)
    {
        if (!Seated) return false;
        if (k >= Keys.D1 && k <= Keys.D9 && UI.GroupKey(V, (int)k - (int)Keys.D0)) return true; // its engine groups
        if (PlacePilot.V == V && k is Keys.Space or Keys.Z or Keys.X or Keys.T or Keys.G or Keys.O && PlacePilot.V == V) { UI.Note("The autopilot has the controls (P: off)", 3); return true; }
        switch (k)
        {
            case Keys.Space:
                if (EngineGroups.Auto(V)) Refuse();
                else UI.Note(VesselSplit.Stage(V), 3);
                return true;
            case Keys.Z when EngineGroups.Auto(V): case Keys.X when EngineGroups.Auto(V): Refuse(); return true; // (an autopilot sets the throttle again the next moment: nothing happened, and nobody knew why)
            case Keys.Z: if (V.Sas && !V.HoldSpin && Rotors.Lifts(V)) { Rotors.Engage(V, 20); UI.Note("Up 20 m, then it holds that height", 3); return true; } V.Throttle = 1; return true;
            case Keys.R:
                if (VesselPhysics.Get(V).Hooks.Count == 0) { UI.Note(Thrusters.Toggle(V), 6); return true; }
                V.HookDown = !V.HookDown; UI.Note(V.HookDown ? $"Tail hook down: it catches an arresting wire it passes over ({Keybinds.Name("hook")}: up)" : "Tail hook up", 3); return true;
            case Keys.O: if (VesselPhysics.Get(V).Chutes.Count == 0) return false; UI.Note(Parachutes.Press(V), 4); return true;
            case Keys.X: V.Throttle = 0; V.RotorHold = false; return true;
            case Keys.T: UI.Note(CycleSas(V), 3); return true;
            case Keys.C: BoosterReturn.NextView(); return true;
            case Keys.F: Leave(); return true;
            case Keys.Y:
                if (VesselDocking.Assist == V) { VesselDocking.StopAssist(); UI.Note("Docking autopilot off", 2); }
                else UI.Note(VesselDocking.StartAssist(V) ? $"Docking autopilot on: flying to the nearest free docking port ({Keybinds.Name("dock")}: off)" : "No free docking port within 500 m", 3);
                return true;
            case Keys.U: { int n = VesselDocking.Undock(V); UI.Note(n > 0 ? $"Undocked ({n})" : VesselDocking.UndockRefused ?? "Not docked", 2); return true; }
            case Keys.G:
                if (LaunchAutopilot.V == V) { LaunchAutopilot.Abort(); UI.Note("Launch autopilot off: the controls are yours", 3); }
                else UI.Note(LaunchAutopilot.StartFromPod(V, out string why) ? why : "Launch autopilot: " + why, 6);
                return true;
            case Keys.P:
                if (PlacePilot.V == V) { PlacePilot.Abort(); UI.Note("Autopilot off: the controls are yours", 3); }
                else if (LandingAutopilot.V == V) { LandingAutopilot.Abort(); UI.Note("Landing autopilot off: the controls are yours", 3); }
                else if (!UI.Spaceship(V) && PlacePilot.Moves(V)) { UI.Note("Looking for a place to come down here", 3); PlacePilot.Soon(V, V.ToWorld(V.CoM)); }
                else UI.Note(LandingAutopilot.Start(V, out string lwhy) ? lwhy : "Landing autopilot: " + lwhy, 6);
                return true;
            case Keys.Q: case Keys.E: case Keys.H: case Keys.N: case Keys.J: case Keys.L: case Keys.I: case Keys.K: case Keys.B: return true; // roll, RCS, brakes (held)
        }
        return false;
    }

    /// <summary>T: SAS holding the attitude -> holding the spin there is now -> off -> holding the attitude.</summary>
    public static string CycleSas(Vessel v)
    {
        if (v.HoldTo != 0) { Pointing.Stop(v); return "SAS holds the attitude it has"; }
        if (v.Sas && !v.HoldSpin)
        {
            v.HoldSpin = true; v.SpinL = VesselPhysics.SpinNow(v);
            return $"SAS holds the spin ({Rpm(v.AngVel.Len):0.00} rpm): steering changes it, then it holds the new one";
        }
        if (v.Sas) { v.Sas = false; v.HoldSpin = false; return "SAS off"; }
        v.Sas = true; v.HoldSpin = false; return "SAS on: holds the attitude (brakes any turning)";
    }
    public static double Rpm(double w) => w * 60 / (2 * Math.PI);
    static string SasText(Vessel v) => !v.Sas ? "OFF" : v.HoldSpin ? $"HOLD SPIN {Rpm(v.SpinL.Len):0.00} RPM" : "ON";
    /// <summary>"  SPIN 4.2 RPM, 9.8 M/S^2 AT 50 M" while the vessel turns faster than 0.1 rpm (else "").</summary>
    public static string SpinText(Vessel v)
    {
        var (w, g, r) = VesselPhysics.SpinInfo(v); if (Rpm(w) < .1) return "";
        return $"  SPIN {Rpm(w):0.00} RPM, {g:0.00} M/S^2 ({g / PlanetBody.G0:0.00} G) AT {r:0} M FROM THE AXIS";
    }

    /// <summary>The seat's pod axes in its vessel's grid (right, up, back: the grid's own axes for an upright pod; turned with it when it was
    /// docked into another vessel's grid).</summary>
    static V3 PodUp(Vessel v) { int id = v.Get(PX, PY, PZ); return BlockOrient.Turn(BlockOrient.Can(id) ? BlockOrient.Of(v.StateAt(PX, PY, PZ)) : 0, new V3(0, 1, 0)); }
    public static (V3 x, V3 y, V3 z) PodFrame()
    {
        if (V == null) return (new V3(1, 0, 0), new V3(0, 1, 0), new V3(0, 0, 1));
        int id = V.Get(PX, PY, PZ), o = BlockOrient.Can(id) ? BlockOrient.Of(V.StateAt(PX, PY, PZ)) : 0;
        if (Helm) { var (n, up) = Propulsion.Axes(V, PX, PY, PZ, id, V.StateAt(PX, PY, PZ)); return (M.Cross(up, -n), up, -n); } // (right, up, back: its facing turned too)
        V3 T(V3 d) => V.CellDir(PX, PY, PZ, BlockOrient.Turn(o, d)); // in the pod cell's axes (a ring cell's: bent with the ring)
        return (T(new V3(1, 0, 0)), T(new V3(0, 1, 0)), T(new V3(0, 0, 1)));
    }

    /// <summary>Before the camera update: the camera behind the vessel (chase) or in the pod; the player's body goes with the seat.</summary>
    public static void Follow(double dt = 0)
    {
        if (V != null && !Seated) { Leave(); return; }
        if (!Seated) return;
        V3 seat = V.ToWorld(PX + .5, PY + .5, PZ + .5), cam = seat; if (!Chase && Cabin.Of(V.Get(PX, PY, PZ)) != null) cam += V.DirToWorld(PodFrame().y) * Cabin.Eyes;
        var watch = Chase ? BoosterReturn.Watched : null; if (watch != null) { cam = watch.BoundsCentre - C.f * (watch.BoundsRadius * 2.6 + 6); double low = watch.BoundsCentre.Len - watch.BoundsRadius + 1; if (cam.Len < low && watch.Standing) cam = cam * (low / cam.Len); } // (a booster on its way home)
        else if (Chase) { double d = V.BoundsRadius * 2.2 + 4; var (off, far) = Parachutes.View(V); cam = V.BoundsCentre + off - C.f * Math.Max(d, far); }
        if (Chase && PlanetTerrain.Inside(V.BoundsCentre)) { double roof = PlanetTerrain.Roof(V.BoundsCentre) - 1.5; if (cam.Len > roof) cam = cam * (roof / cam.Len); } // (in a sea shut in under the ice: under it)
        else if (Chase && V.Hydro is { InLiquid: true } hy && cam.Len < hy.LevelR + 2) cam = cam * ((hy.LevelR + 2) / cam.Len); // (afloat: the camera stays over the water)
        C.x = cam.X; C.y = cam.Y; C.z = cam.Z;
        P.gv = V.DirToWorld(PodFrame().y); // the view levels to the pod's up
        if (Chase && (Helm || Settings.SET.camship < .5)) P.gv = Level(M.Nrm((watch ?? V).ToWorld((watch ?? V).CoM)), dt); else upFor = null; // (from outside the planet stays down: the ship turns, the view doesn't. Or, by choice, it turns with the ship)
        P.p = seat - V.DirToWorld(PodFrame().y) * .5; P.vh = new V3(); P.vu = 0;
    }
    static V3 viewUp; static Vessel upFor;
    /// <summary>Which way is up for the camera outside: away from the planet. In fast time warp it stays as it is (an orbit in a second or two would whirl it round), and comes back softly.</summary>
    static V3 Level(V3 up, double dt)
    {
        if (upFor != V || dt <= 0) { upFor = V; return viewUp = up; } if (TimeWarp.Level > 0 && TimeWarp.Actual > 25) return viewUp; double a = Math.Acos(Math.Clamp(M.Dot(viewUp, up), -1, 1)); if (a < .02) return viewUp = up;
        V3 ax = M.Cross(viewUp, up); if (ax.Len < 1e-6) ax = M.Cross(viewUp, Math.Abs(viewUp.X) < .9 ? new V3(1, 0, 0) : new V3(0, 1, 0)); return viewUp = M.Nrm(M.Rot(viewUp, M.Nrm(ax), a * Math.Min(1, dt * 4)));
    }

    /// <summary>"  PROPELLERS 2: 31.4 KN" (their thrust, powered) on a vessel with propellers.</summary>
    static string PropText(Vessel v, VesselPhysics.Info inf)
    {
        if (inf.Props.Count == 0) return "";
        double t = 0, pw = 0; foreach (var p in inf.Props) { t += p.Thrust; pw += v.Entity(p.X, p.Y, p.Z)?.Num("powered") ?? 0; }
        return $"  PROPELLERS {inf.Props.Count}: {t / 1000:0.0} KN{(v.Throttle != 0 && pw < inf.Props.Count * .99 ? $" (POWERED {pw / inf.Props.Count * 100:0}%)" : "")}";
    }
    /// <summary>"WINGS: AOA 6 DEG  LIFT 12.0 KN (95% OF ITS WEIGHT)  STALL" on a vessel with wings (fins that don't turn) moving through
    /// air or water: the angle the flow meets them at (by their area), what they lift (up), and whether any is past its stall.</summary>
    static string WingText(Vessel v, VesselPhysics.Info inf, V3 up, double r)
    {
        double area = 0, aoa = 0, lift = 0; bool stall = false;
        foreach (var f in inf.Fins)
        {
            lift += M.Dot(f.Fw, up); if (f.D.Deflect > 0 || f.Speed < 3) continue;
            area += f.D.Area; aoa += f.Aoa * f.D.Area; stall |= f.Aoa > Propulsion.Stall;
        }
        if (area <= 0 || v.Asleep) return "";
        double w = v.Mass * PlanetBody.Gravity(r);
        return $"\nWINGS: AOA {aoa / area * 180 / Math.PI:0} DEG  LIFT {lift / 1000:0.0} KN ({lift / Math.Max(w, 1) * 100:0}% OF ITS WEIGHT){(stall ? "  STALL" : "")}";
    }
    /// <summary>Its wheels: how many on the ground, braking, skidding.</summary>
    static string WheelText(Vessel v, VesselPhysics.Info inf)
    {
        if (inf.Wheels.Count == 0) return ""; if (v.Asleep) return $"\nWHEELS: {inf.Wheels.Count}, STANDING STILL";
        int on = inf.Wheels.Count(w => w.Touch), rail = inf.Wheels.Count(w => w.OnRail); bool skid = inf.Wheels.Any(w => w.Skid);
        bool hold = v.Throttle == 0 && (Joints.Any ? Joints.Speed(v) : v.Vel.Len) < WheelPhysics.HoldBelow && on > 0;
        return $"\nWHEELS: {on} OF {inf.Wheels.Count} ON THE GROUND{(rail > 0 ? $" ({rail} ON RAILS)" : "")}{(v.Brake > 0 ? "  BRAKES" : hold ? "  HOLDING" : "")}{(skid ? "  SKIDDING" : "")}";
    }
    /// <summary>"BALLAST 4: 62% FULL  HOLDING 40 M  DEPTH 40.2 M" on a vessel with ballast tanks: how full they are, what they do (H: blow,
    /// N: flood; SAS: hold the depth), and how deep it is.</summary>
    static string HookHud(Vessel v, VesselPhysics.Info inf)
    {
        if (inf.Hooks.Count == 0) return ""; string t = Carriers.HookText(v);
        return $"\nTAIL HOOK {(v.HookDown ? "DOWN" : "UP")} (R){(t != "" ? "  " + t : "")}";
    }
    static string BallastText(Vessel v, VesselPhysics.Info inf, V3 com)
    {
        if (inf.Ballast.Count == 0) return ""; double w = 0, cap = 0;
        foreach (var t in inf.Ballast) { w += v.Entity(t.X, t.Y, t.Z)?.Num("water") ?? 0; cap += t.D.Volume * 1000; }
        double d = Ballast.Depth(v, com); string mode = Ballast.Mode(v);
        return $"\nBALLAST {inf.Ballast.Count}: {w / Math.Max(cap, 1) * 100:0}% FULL{(mode != "" ? "  " + mode : "")}{(double.IsNaN(d) ? "" : $"  DEPTH {d:0.0} M")}  (H: BLOW  N: FLOOD)";
    }
    /// <summary>"JOINED: 5 VESSELS, 31.3 T  COUPLINGS 2 (45 KN)  PIVOTS 2" on a vessel joined to others (Joints): what it pulls or carries.</summary>
    static string JointText(Vessel v)
    {
        if (!Joints.Any || !Joints.In(v)) return "";
        var g = Joints.Group(v); var js = Joints.All.Where(j => g.Contains(j.A)).ToList(); var cpl = js.Where(j => j.Kind == Joint.Kinds.Ball).ToList(); int piv = js.Count - cpl.Count;
        return $"\nJOINED: {g.Count} VESSELS, {CubePlanet.Mass.Text(g.Sum(u => u.Mass))}{(cpl.Count > 0 ? $"  COUPLINGS {cpl.Count} ({cpl.Max(j => j.Force) / 1000:0} KN)" : "")}{(piv > 0 ? $"  PIVOTS {piv}" : "")}";
    }
    /// <summary>"ROTORS 2: LIFT 21.4 KN (99% OF ITS WEIGHT)  POWER 310 KW  HOVERING" on a vessel with rotors: their push up, the power they
    /// take (POWERED: less than they ask for), and whether the SAS holds it still over the ground.</summary>
    static string RotorText(Vessel v, VesselPhysics.Info inf, V3 up, double r)
    {
        if (inf.Rotors.Count == 0) return ""; double lift = 0, pw = 0, got = 0; int on = 0;
        foreach (var c in inf.Rotors) { lift += M.Dot(c.Fw, up); pw += c.Power; if (v.Entity(c.X, c.Y, c.Z) is { } e && e.Num("load") > 0) { on++; got += e.Num("powered"); } }
        bool helped = v.Sas && !v.HoldSpin && Rotors.Lifts(v);
        if (on == 0) return $"\nROTORS {inf.Rotors.Count}: STILL ({(helped ? "SHIFT: TAKE OFF" : "THROTTLE: COLLECTIVE")})";
        double w = v.Mass * PlanetBody.Gravity(r);
        return $"\nROTORS {inf.Rotors.Count}: LIFT {lift / 1000:0.0} KN ({lift / Math.Max(w, 1) * 100:0}% OF ITS WEIGHT)  POWER {pw / 1000:0} KW{(got < on * .99 ? $" (POWERED {got / on * 100:0}%)" : "")}{(helped && v.RotorHold ? $"\n  SHIFT CTRL: UP DOWN{(v.RotorClimb == 0 && !double.IsNaN(v.RotorAlt) ? $" (HOLDING {v.RotorAlt - R:0} M)" : "")}  W S: AHEAD BACK  A D: TURN  Q E: SIDEWAYS  T: BY HAND" : Rotors.Hovering(v) ? "  HOVERING" : "")}";
    }
    /// <summary>What a vessel has that the flight display has no gauge for: propellers, its spin, wings, rotors, wheels, couplings, ballast, hook, parachutes, the heat of a re-entry.</summary>
    public static string Extras()
    {
        if (!Seated) return null; var v = V; var inf = VesselPhysics.Get(v); V3 com = v.ToWorld(v.CoM); double r = com.Len; string one = (PropText(v, inf) + SpinText(v)).Trim(); if (Mass() > 500) one += $"{(one == "" ? "" : "  ")}YOU CARRY {CubePlanet.Mass.Text(Mass())}";
        return (one == "" ? "" : "\n" + one) + WingText(v, inf, com / r, r) + RotorText(v, inf, com / r, r) + WheelText(v, inf) + JointText(v) + BallastText(v, inf, com) + Balloons.HudText(v, inf) + HookHud(v, inf) + Parachutes.HudText(v, inf) + Reentry.HudText(v) + (VesselDocking.Assist == v ? "\n" + VesselDocking.AssistState : "");
    }
    /// <summary>All of it in lines of text (benches).</summary>
    public static string HudLine()
    {
        if (!Seated) return null;
        var v = V; var inf = VesselPhysics.Get(v); V3 com = v.ToWorld(v.CoM); double r = com.Len, alt = r - R, vs = M.Dot(v.Vel, com / r);
        var fuel = new SortedDictionary<string, (double f, double cap)>(); // (each propellant its tanks hold: how full)
        foreach (var t in inf.Tanks)
        {
            double f = v.Entity(t.X, t.Y, t.Z)?.Num("fill") ?? 0, cap = DEFS[v.Get(t.X, t.Y, t.Z)]?.Vessel?.Tank?.Capacity ?? 0;
            var (a, b) = fuel.GetValueOrDefault(t.Prop); fuel[t.Prop] = (a + f, b + cap);
        }
        string Short(string p) => p switch { "liquid_hydrogen" => "H2", "liquid_oxygen" => "O2", "liquid_methane" => "CH4", _ => p.Replace("liquid_", "").ToUpperInvariant() };
        string tanks = fuel.Count == 0 ? "  H2 -  O2 -" : string.Concat(fuel.Select(kv => $"  {Short(kv.Key)} {pct(kv.Value.f, kv.Value.cap)}"));
        int burning = inf.Engines.Count(e => !e.D.Rcs && v.Engines.Contains(e.Key) && !e.Out), all = inf.Engines.Count(e => !e.D.Rcs), rcs = inf.Engines.Count(e => e.D.Rcs);
        string pct(double a, double b) => b > 0 ? $"{a / b * 100:0}%" : "-";
        // thrust to weight, and the stage's propellant with the speed it gives, on a vessel with engines of its own (not a station's)
        string stage = ""; if (all > 0 && Bearings.Of(v) == null) { var (tw, twMax) = LaunchAutopilot.ThrustToWeight(v); var (kg, full) = LaunchAutopilot.StagePropellant(v); stage = $"\nTHRUST TO WEIGHT {tw:0.00} (FULL {twMax:0.00})" + (full > 0 ? $"  STAGE PROPELLANT {CubePlanet.Mass.Text(kg)} ({full * 100:0}%)" : "") + $"  {LaunchAutopilot.DvLeft(v, true):0} M/S LEFT"; }
        return $"\n{v.Name.ToUpperInvariant()}  ALT {alt:0} M  SPEED {Turning.Shown(com, v.Vel).Len:0.0} M/S  VERT {vs:+0.0;-0.0} M/S  MASS {(Bearings.Of(v) is { } pbr ? $"{CubePlanet.Mass.Text(pbr.Ring.Mass + pbr.Spine.Mass)} (THIS PART {CubePlanet.Mass.Text(v.Mass)}, " : $"{CubePlanet.Mass.Text(v.Mass)} (")}YOU {CubePlanet.Mass.Text(v.RiderMass)})" +
               $"\nTHROTTLE {(v.Throttle < 0 ? $"ASTERN {-v.Throttle * 100:0}%" : $"{v.Throttle * 100:0}%")}{PropText(v, inf)}  ENGINES {burning}/{all}{(rcs > 0 ? $"  RCS {rcs}" : "")}{tanks}  SAS {SasText(v)}  {(v.Asleep ? "LANDED" : "FLYING")}{SpinText(v)}" +
               stage + WingText(v, inf, com / r, r) + RotorText(v, inf, com / r, r) + WheelText(v, inf) + JointText(v) + BallastText(v, inf, com) + Balloons.HudText(v, inf) + HookHud(v, inf) + Parachutes.HudText(v, inf) + Reentry.HudText(v) + (VesselDocking.Assist == v ? "\n" + VesselDocking.AssistState : "") +
               $"\nAIR {Atmosphere.Outside(r).Bar:0.000} BAR  G {PlanetBody.Gravity(r):0.00}  ORBIT SPEED HERE {PlanetBody.OrbitSpeed(r):0} M/S{PlayerPhysics.OrbitText(com, Turning.Seen(v))}";
    }
}
