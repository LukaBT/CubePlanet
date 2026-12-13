using System.Globalization;

namespace CubePlanet;

public static partial class DemoWorld
{
    /// <summary>
    /// --orbittest NAME (no window, nothing saved): a saved world with its pilot in a pod flown through a list of orbits, then down onto a place; what
    /// was said it would cost against what it did. ORBIT_GOALS="low,high,tilt;..." (km, km, degrees; a missing tilt: as it is), ORBIT_LAND="lat,lon"
    /// (degrees), ORBIT_TICK (s a tick, 1), ORBIT_FALL (slowed by this share and sinking first), ORBIT_WORLD (the world saved under this name at the end), ORBIT_SAVE=1: in the middle of each flight the world's vessels are saved and loaded again.
    /// </summary>
    public static int RunOrbitTest(string name)
    {
        double E(string k, double d) => double.TryParse(Environment.GetEnvironmentVariable(k), NumberStyles.Float, CultureInfo.InvariantCulture, out double x) ? x : d; double tk = E("ORBIT_TICK", 1);
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name); if (w == null) { Console.WriteLine($"ORBITTEST no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder); World.InitWorldData((double)j["radius"], (int)j["seed"]); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.LoadInto(w.Folder); World.Started = true; PlayerPhysics.P.on = true;
        if (!Pilot.Seated) { Console.WriteLine("ORBITTEST no pilot seated"); return 1; }
        int k0 = 0; while ((GasRooms.Jobs > 0 || GasRooms.All.Values.Any(r => r.Cells == null)) && k0 < 20000) { GasRooms.Work(50); GasRooms.Tick(.1); k0++; }
        foreach (var o in Vessels.All) VesselPhysics.WeighTanks(o);
        Vessel V() => Pilot.V; string Shape() { var e = OrbitPlan.Of(V().ToWorld(V().CoM), V().Vel); return $"{e.PeriAlt / 1000:0.00} x {e.ApoAlt / 1000:0.00} km, tilt {e.Inc * 180 / Math.PI:0.000}"; }
        double Have() => FlightData.Make(V(), (Pilot.PX, Pilot.PY, Pilot.PZ), false).Dv;
        if (V().Seams.Count > 0) { int hatch = GameAssets.BlockReg.Id("docking_hatch_3"); foreach (var c in V().Cells().Where(q => q.id == hatch && DEFS[hatch].PartOf((uint)q.state) == 0).ToList()) HatchBehavior.CloseNow(V().At(c.x, c.y, c.z)); for (int t = 0; t < 60; t++) { VesselPhysics.Tick(.1); BlockActions.Tick(.1); } int off = VesselDocking.Undock(V()); Console.WriteLine($"ORBITTEST undocked: {off} {VesselDocking.UndockRefused}"); }
        VesselPhysics.WeighTanks(V());
        if (E("ORBIT_KEEP", 0) is > 0 and double keep)
        {   // as after its cargo was handed over: this many tonnes of propellant left, in the engines' ratio
            foreach (var (x, y, z, _) in VesselPhysics.Get(V()).FuelPorts) if (TankPortBehavior.Tank(V().At(x, y, z)) is { Holds: > 0 } room) { double want = keep * 1000 * (DEFS[room.Holds].IdName == "liquid_oxygen" ? 3.6 / 4.6 : 1 / 4.6); room.Water *= Math.Min(1, want / TankPortBehavior.Kg(room)); }
            VesselPhysics.WeighTanks(V()); Console.WriteLine($"ORBITTEST keeps {V().LumpMass / 1000:0} t of propellant, {V().Mass / 1000:0} t in all");
        }
        if (E("ORBIT_REST", 0) is > 0 and double rest)
        {   // what lies on the ground (a booster let go): does it come to rest?
            V3 c0 = new(), x0 = new(1, 0, 0), y0 = x0;
            for (double t = 0; t < rest; t += 1) { VesselPhysics.Tick(1); if ((int)t % 3 == 0) foreach (var o in Vessels.All.Where(q => q.ToWorld(q.CoM).Len - R < 5000)) { V3 c = o.ToWorld(o.CoM); Console.WriteLine($"ORBITTEST rest {t:0} s {o.Name}: {c.Len - R:0.000} m, {o.Vel.Len:0.00000} m/s, spin {o.AngVel.Len:0.000000}, asleep {o.Asleep}, sleepT {o.SleepT:0.00} steadyT {o.SteadyT:0.00}, contacts {VesselPhysics.Last.Contacts}, up {M.Dot(o.Ey, M.Nrm(c)):0.00000}, moved {(c - c0).Len:0.000} m, turned {Math.Acos(Math.Clamp(M.Dot(o.Ex, x0), -1, 1)) * 57.3:0.00} / {Math.Acos(Math.Clamp(M.Dot(o.Ey, y0), -1, 1)) * 57.3:0.00} deg"); c0 = c; x0 = o.Ex; y0 = o.Ey; } }
            return 0;
        }
        int bad = 0; double least = 1e9; var others = Vessels.All.Where(o => o != V()).Select(o => (o, o.Count)).ToList(); int blocks = V().Count;
        bool Fly(string what, double limit)
        {
            double t = 0; int seenO = 0, seenL = 0, seenA = 0; bool saved = false; var v0 = V();
            void Logs()
            {
                if (seenA > LaunchAutopilot.Log.Count) seenA = 0; if (seenO > OrbitAutopilot.Log.Count) seenO = 0; if (seenL > LandingAutopilot.Log.Count) seenL = 0;
                for (; seenA < LaunchAutopilot.Log.Count; seenA++) if (LaunchAutopilot.V != null || what.StartsWith("launch")) Console.WriteLine("ORBITTEST   up " + LaunchAutopilot.Log[seenA]);
                for (; seenO < OrbitAutopilot.Log.Count; seenO++) Console.WriteLine("ORBITTEST   orbit " + OrbitAutopilot.Log[seenO]); for (; seenL < LandingAutopilot.Log.Count; seenL++) Console.WriteLine("ORBITTEST   landing " + LandingAutopilot.Log[seenL]);
            }
            while (t < limit && (OrbitAutopilot.V != null || LandingAutopilot.V != null || LaunchAutopilot.V != null))
            {
                double dt = Math.Max(tk, Math.Min(20, Math.Min(OrbitAutopilot.MaxDt, Math.Min(LandingAutopilot.MaxDt, LaunchAutopilot.MaxDt)))); VesselPhysics.Tick(dt); t += dt; Logs(); if (Environment.GetEnvironmentVariable("ORBIT_DBG") != null && (int)(t / 50) != (int)((t - dt) / 50)) Console.WriteLine($"ORBITTEST   {t:0} s {OrbitAutopilot.State}{LandingAutopilot.State}; trans {V().Trans.Len:0.00}; thrusters' {string.Join(" ", FlightData.Make(V(), null, false).Props.Where(q => q.Thrusters).Select(q => $"{q.Id[7..]} {q.Full * 100:0}%"))}"); foreach (var (o, _) in others) if (Vessels.All.Contains(o)) least = Math.Min(least, (o.ToWorld(o.CoM) - V().ToWorld(V().CoM)).Len);
                if (!saved && E("ORBIT_SAVE", 0) > .5 && t > 300 && OrbitAutopilot.V != null && OrbitAutopilot.Phase == OrbitAutopilot.Wait)
                { saved = true; var js = OrbitAutopilot.Save(); string txt = js.ToJsonString(); OrbitAutopilot.Load(System.Text.Json.Nodes.JsonNode.Parse(txt) as System.Text.Json.Nodes.JsonObject); Console.WriteLine($"ORBITTEST   saved and loaded in flight: {(OrbitAutopilot.V != null ? "flies on" : "LOST")}"); seenO = 0; }
            }
            Logs(); Console.WriteLine($"ORBITTEST {what}: {t:0} s"); return t < limit;
        }
        if (E("ORBIT_FALL", 0) is > 0 and double slow)
        {   // thrown into a fall: this much slower and sinking at 60 m/s (its way out, "OUT OF THE FALL")
            OrbitAutopilot.Abort(); V3 u = M.Nrm(V().ToWorld(V().CoM)); V().Vel = V().Vel * (1 - slow) - u * 60; V().Rail = null; Console.WriteLine($"ORBITTEST --- thrown into a fall: {Shape()}");
        }
        foreach (var g in (Environment.GetEnvironmentVariable("ORBIT_GOALS") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = g.Split(',').Select(a => double.Parse(a, CultureInfo.InvariantCulture)).ToArray(); var goal = new OrbitPlan.Goal { Peri = p[0] * 1000, Apo = p[1] * 1000, Inc = p.Length > 2 ? p[2] * Math.PI / 180 : null }; double have = Have();
            var look = OrbitAutopilot.Look(V(), goal, have); Console.WriteLine($"ORBITTEST --- {g}: now {Shape()}; {(look.Ok ? "CAN" : "CAN'T: " + look.Why)}; {look.Plan?.Burns.Count} burns, {look.Dv:0} of {have:0} m/s, {look.Time:0} s{(look.Plan != null ? ": " + string.Join(", ", look.Plan.Burns.Select(b => $"{b.What} {b.Dv.Len:0.0}")) : "")}");
            if (!look.Ok) continue; if (!OrbitAutopilot.Start(V(), goal, out string why)) { Console.WriteLine("ORBITTEST start: " + why); bad++; continue; }
            bool ended = Fly(look.FromPad ? "launch " + g : g, 60000); var e = OrbitPlan.Of(V().ToWorld(V().CoM), V().Vel); double used = have - Have(), dp = Math.Abs(e.PeriAlt - goal.Peri) / 1000, da = Math.Abs(e.ApoAlt - goal.Apo) / 1000, di = goal.Inc is { } gi ? Math.Abs(e.Inc - gi) * 180 / Math.PI : 0;
            bool ok = ended && OrbitAutopilot.Phase == OrbitAutopilot.Done && dp < Math.Max(1.5, (R + goal.Peri) / 4e5) && da < Math.Max(1.5, (R + goal.Apo) / 4e5) && di < .15; if (!ok) bad++; Console.WriteLine($"ORBITTEST {(ok ? "OK" : "BAD")} {g}: {Shape()}; used {used:0} m/s (said {look.Dv:0}), nearest to another vessel {least:0} m");
        }
        if (Environment.GetEnvironmentVariable("ORBIT_LAND") is { } ls)
            foreach (var one in ls.Split(';'))
            {
                var p = one.Split(',').Select(a => double.Parse(a, CultureInfo.InvariantCulture) * Math.PI / 180).ToArray(); long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); var spot = LandingSite.Find(p[0], p[1]); double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds, have = Have(); var look = LandingSite.Look(V(), spot, have);
                Console.WriteLine($"ORBITTEST --- land {one}: {spot.Biome}, {spot.Alt:0} m up, moved {spot.Moved:0} m, {(spot.Ok ? "flat" : spot.Why)} ({ms:0} ms); {(look.Ok ? "CAN" : "CAN'T: " + look.Why)}; turn {look.Turn * 180 / Math.PI:0.0} deg, {look.Dv:0} of {have:0} m/s ({look.DownDv:0} down), t/w {look.Twr:0.0}, {look.LeftKg / 1000:0} t left");
                if (!look.Ok) continue; if (!OrbitAutopilot.Start(V(), look.Goal, out string why, spot.Top)) { Console.WriteLine("ORBITTEST start: " + why); bad++; continue; }
                bool ended = Fly("land " + one, 60000); V3 b = V().ToWorld(new V3(V().CoM.X, V().SMinY, V().CoM.Z)); double off = (M.Nrm(b) - M.Nrm(spot.Top)).Len * R; bool ok = ended && LandingAutopilot.Phase == LandingAutopilot.Landed && off < 15; if (!ok) bad++;
                for (int t = 0; t < 60; t++) VesselPhysics.Tick(1); double tilt = Math.Acos(Math.Clamp(M.Dot(V().Ey, M.Nrm(b)), -1, 1)) * 180 / Math.PI;
                Console.WriteLine($"ORBITTEST {(ok && tilt < 10 ? "OK" : "BAD")} landed {off:0.0} m from the place, tipped {tilt:0.0} deg, asleep {V().Asleep}; used {have - Have():0} m/s (said {look.Dv:0}); ship {V().Count} of {blocks} blocks"); break;
            }
        if (Environment.GetEnvironmentVariable("ORBIT_WORLD") is { Length: > 0 } wn) { WorldSave.SaveTo(WorldSave.FolderFor(wn), wn); Console.WriteLine($"ORBITTEST saved as '{wn}'"); }
        Console.WriteLine($"ORBITTEST {(bad == 0 ? "ALL OK" : bad + " BAD")}; others {string.Join(" / ", others.Select(o => $"{o.o.Count - o.Count:+0;-0;0}"))} blocks"); return bad;
    }
}
