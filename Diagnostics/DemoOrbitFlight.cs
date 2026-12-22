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
        var j = WorldSave.ReadInfo(w.Folder); World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.LoadInto(w.Folder); World.Started = true; PlayerPhysics.P.on = true;
        if (!Pilot.Seated && Environment.GetEnvironmentVariable("ORBIT_SEAT") is { Length: > 0 } seat && Vessels.All.FirstOrDefault(v => v.Name == seat) is { } sv && VesselPhysics.Get(sv).Pod is { } pd) { LaunchAutopilot.Abort(); Pilot.Sit(sv, pd.x, pd.y, pd.z); }
        if (!Pilot.Seated) { Console.WriteLine("ORBITTEST no pilot seated"); return 1; }
        int k0 = 0; while ((GasRooms.Jobs > 0 || GasRooms.All.Values.Any(r => r.Cells == null)) && k0 < 20000) { GasRooms.Work(50); GasRooms.Tick(.1); k0++; }
        foreach (var o in Vessels.All) VesselPhysics.WeighTanks(o);
        void Rooms(string when)
        {   // what all the vessels' rooms hold (those just split off form again first)
            for (int i = 0; i < 400; i++) { GasRooms.Work(50); GasRooms.Tick(.1); foreach (var o in Vessels.All) foreach (var (_, e) in o.Ents.ToArray()) if (GasRooms.IsValve(e.BlockId)) GasRooms.Request(e.Pos); }
            foreach (var o in Vessels.All) { var rs = GasRooms.All.Values.Where(r => r.Valve.V == o.Id).ToList(); if (rs.Count > 0) Console.WriteLine($"ORBITTEST {when}: {o.Name} {rs.Count} rooms, {rs.Where(r => r.Water > 0).Sum(r => TankPortBehavior.Kg(r)) / 1000:N1} t of liquid, {rs.Sum(r => r.Mol) / 1000:N1} kmol of gas"); }
        }
        if (Environment.GetEnvironmentVariable("ORBIT_JOINT") != null)
        {   // what holds two docked vessels together: the ports, the seams, the cells that touch across them; then undocked
            foreach (var o in Vessels.All)
            {
                var ps = VesselPhysics.Get(o).Ports; Console.WriteLine($"JOINT {o.Id} {o.Name}: {o.Count} blocks, ports {string.Join(" ", ps.Select(q => $"({q.x},{q.y},{q.z} n {q.n.X:0},{q.n.Y:0},{q.n.Z:0} size {q.size} docked {VesselDocking.Docked(o, q.x, q.y, q.z, q.n)})"))}, seams {o.Seams.Count}");
                foreach (var sm in o.Seams)
                {
                    var touch = new List<string>(); int n = 0; var nb = new List<(int x, int y, int z)>(); var planes = new Dictionary<string, int>(); int side = 0, others0 = 0;
                    foreach (var c in o.Cells()) { bool ins = sm.Cells.Contains(Vessel.CellKey(c.x, c.y, c.z)); if (ins) side++; else others0++; o.AroundHold(c.x, c.y, c.z, nb); foreach (var q in nb) if (o.Get(q.x, q.y, q.z) != 0 && sm.Cells.Contains(Vessel.CellKey(q.x, q.y, q.z)) != ins && ins) { n++; string pl = $"{q.x - c.x},{q.y - c.y},{q.z - c.z} at y {c.y}"; planes[pl] = planes.GetValueOrDefault(pl) + 1; if (touch.Count < 40) touch.Add($"{c.x},{c.y},{c.z} {DEFS[c.id].IdName} > {q.x},{q.y},{q.z} {DEFS[o.Get(q.x, q.y, q.z)].IdName}"); } }
                    Console.WriteLine($"JOINT   seam {sm.Name} / {sm.Other}: {side} cells one side, {others0} the other, {n} pairs touch: {string.Join("; ", planes.Select(q => q.Key + ": " + q.Value))}"); foreach (string t in touch) Console.WriteLine("JOINT     " + t);
                }
            }
            if (Pilot.Seated)
            {   // the pilot's vessel against the others near it: its ends in their grid, how fast it moves past, what its cells stand beside
                var me = Pilot.V; Console.WriteLine($"JOINT pilot in {me.Id} {me.Name}; y {me.Cells().Min(c => c.y)}..{me.Cells().Max(c => c.y)}; engines {VesselPhysics.Get(me).Engines.Count(e => !e.D.Rcs)} main {VesselPhysics.Get(me).Engines.Count(e => e.D.Rcs)} rcs, dv {LaunchAutopilot.DvLeft(me):0}, mass {me.Mass / 1000:0} t");
                foreach (var o in Vessels.All.Where(o => o != me && (o.ToWorld(o.CoM) - me.ToWorld(me.CoM)).Len < 2000))
                {
                    int near = 0, inside = 0; var ex = new List<string>(); double lo = 1e9, hi = -1e9; foreach (var c in me.Cells()) { V3 q = o.ToLocal(me.ToWorld(me.Point(c.x + .5, c.y + .5, c.z + .5))); lo = Math.Min(lo, q.Y); hi = Math.Max(hi, q.Y); int x = (int)Math.Floor(q.X), y = (int)Math.Floor(q.Y), z = (int)Math.Floor(q.Z); if (o.Get(x, y, z) != 0) { inside++; if (ex.Count < 25) ex.Add($"mine {c.x},{c.y},{c.z} {DEFS[c.id].IdName} in its {x},{y},{z} {DEFS[o.Get(x, y, z)].IdName}"); } else for (int k = 0; k < 6; k++) if (o.Get(x + DX[k], y + DY[k], z + DZ[k]) != 0) { near++; break; } }
                    Console.WriteLine($"JOINT against {o.Id} {o.Name}: middle {o.ToLocal(me.ToWorld(me.CoM)).X:0.00} {o.ToLocal(me.ToWorld(me.CoM)).Y:0.00} {o.ToLocal(me.ToWorld(me.CoM)).Z:0.00} in its frame, its way {o.ToLocal(me.ToWorld(me.CoM) + me.Ey) - o.ToLocal(me.ToWorld(me.CoM))}, moving past {(me.Vel - o.Vel).Len:0.000} m/s, turning {(me.AngVel - o.AngVel).Len * 57.3:0.000} deg/s; {inside} of my cells inside its, {near} beside; y {lo:0.0}..{hi:0.0}"); foreach (var t in ex) Console.WriteLine("JOINT     " + t);
                }
            }
            if (Pilot.Seated) { var pv = Pilot.V; int off = VesselDocking.Undock(pv); Console.WriteLine($"JOINT undock: {off}, {VesselDocking.UndockRefused ?? "(no reason)"}; vessels {string.Join(", ", Vessels.All.Select(o => $"{o.Name} {o.Count}"))}"); } return 0;
        }
        if (Environment.GetEnvironmentVariable("ORBIT_ROOMS") != null) { Rooms("loaded"); return 0; }
        Vessel V() => Pilot.V; string Shape() { var e = OrbitPlan.Of(V().ToWorld(V().CoM), Turning.Seen(V())); return $"{e.PeriAlt / 1000:0.00} x {e.ApoAlt / 1000:0.00} km, tilt {e.Inc * 180 / Math.PI:0.000}"; }
        double Thr() => DockAutopilot.ThrusterSpeed(V(), FlightData.Make(V(), (Pilot.PX, Pilot.PY, Pilot.PZ), false));
        double Have() => FlightData.Make(V(), (Pilot.PX, Pilot.PY, Pilot.PZ), false).Dv;
        if (V().Seams.Count > 0) { int hatch = GameAssets.BlockReg.Id("docking_hatch_3"); foreach (var c in V().Cells().Where(q => q.id == hatch && DEFS[hatch].PartOf((uint)q.state) == 0).ToList()) HatchBehavior.CloseNow(V().At(c.x, c.y, c.z)); for (int t = 0; t < 60; t++) { VesselPhysics.Tick(.1); BlockActions.Tick(.1); } int off = VesselDocking.Undock(V()); Console.WriteLine($"ORBITTEST undocked: {off} {VesselDocking.UndockRefused}"); if (Environment.GetEnvironmentVariable("ORBIT_SAVEUNDOCK") is { Length: > 0 } un) { WorldSave.SaveTo(WorldSave.FolderFor(un), un); Rooms("the moment after undocking, saved"); } }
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
        double thLast = 0, dvLast = 0, dbgEvery = E("ORBIT_DBG", 50); bool Fly(string what, double limit)
        {
            double t = 0; int seenD = 0, seenO = 0, seenL = 0, seenA = 0; bool saved = false; var v0 = V();
            void Logs()
            {
                if (seenD > DockAutopilot.Log.Count) seenD = 0; for (; seenD < DockAutopilot.Log.Count; seenD++) Console.WriteLine($"ORBITTEST   dock {DockAutopilot.Log[seenD]} [thrusters {Thr():0.0} m/s]"); if (seenA > LaunchAutopilot.Log.Count) seenA = 0; if (seenO > OrbitAutopilot.Log.Count) seenO = 0; if (seenL > LandingAutopilot.Log.Count) seenL = 0;
                for (; seenA < LaunchAutopilot.Log.Count; seenA++) if (LaunchAutopilot.V != null || what.StartsWith("launch") || what.StartsWith("dock")) Console.WriteLine($"ORBITTEST   up {LaunchAutopilot.Log[seenA]} [thrusters {Thr():0.0} m/s]");
                for (; seenO < OrbitAutopilot.Log.Count; seenO++) Console.WriteLine($"ORBITTEST   orbit {OrbitAutopilot.Log[seenO]} [thrusters {Thr():0.0} m/s]"); for (; seenL < LandingAutopilot.Log.Count; seenL++) Console.WriteLine("ORBITTEST   landing " + LandingAutopilot.Log[seenL]);
            }
            double next = 0; while (t < limit && (DockAutopilot.V != null || OrbitAutopilot.V != null || LandingAutopilot.V != null || LaunchAutopilot.V != null))
            {
                double dt = Math.Max(tk, Math.Min(20, Math.Min(Math.Min(OrbitAutopilot.MaxDt, DockAutopilot.MaxDt), Math.Min(LandingAutopilot.MaxDt, LaunchAutopilot.MaxDt)))); if (DockAutopilot.V == v0 && t >= next && Vessels.All.Contains(v0)) { next = t + 5; thLast = Thr(); dvLast = LaunchAutopilot.DvLeft(v0); } VesselPhysics.Tick(dt); t += dt; Logs(); if (Environment.GetEnvironmentVariable("ORBIT_DBG") != null && (int)(t / dbgEvery) != (int)((t - dt) / dbgEvery)) Console.WriteLine($"ORBITTEST   {t:0} s {(DockAutopilot.V != null ? DockAutopilot.State : OrbitAutopilot.State)}{LandingAutopilot.State}; trans {V().Trans.X:0.00} {V().Trans.Y:0.00} {V().Trans.Z:0.00}; turn {V().RcsTurn.Len:0.00}; thrusters {Thr():0.00} m/s"); foreach (var (o, _) in others) if (Vessels.All.Contains(o)) least = Math.Min(least, (o.ToWorld(o.CoM) - V().ToWorld(V().CoM)).Len);
                if (!saved && E("ORBIT_SAVE", 0) > .5 && t > E("ORBIT_SAVEAT", 600) && DockAutopilot.V is { } dv0)
                {
                    saved = true; int dp = DockAutopilot.Phase; string txt = DockAutopilot.Save().ToJsonString(), la = LaunchAutopilot.Save()?.ToJsonString(), oa = OrbitAutopilot.Save()?.ToJsonString(); System.Text.Json.Nodes.JsonObject J(string q) => q == null ? null : System.Text.Json.Nodes.JsonNode.Parse(q) as System.Text.Json.Nodes.JsonObject;
                    DockAutopilot.Load(null); LaunchAutopilot.Load(J(la)); OrbitAutopilot.Load(J(oa)); DockAutopilot.Load(J(txt)); Console.WriteLine($"ORBITTEST   saved and loaded in phase {dp}: {(DockAutopilot.V == dv0 ? $"flies on in phase {DockAutopilot.Phase}" : "LOST " + DockAutopilot.State)}"); seenO = seenD = seenA = 0;
                }
                if (!saved && E("ORBIT_SAVE", 0) > .5 && t > 300 && DockAutopilot.V == null && OrbitAutopilot.V != null && OrbitAutopilot.Phase == OrbitAutopilot.Wait)
                { saved = true; var js = OrbitAutopilot.Save(); string txt = js.ToJsonString(); OrbitAutopilot.Load(System.Text.Json.Nodes.JsonNode.Parse(txt) as System.Text.Json.Nodes.JsonObject); Console.WriteLine($"ORBITTEST   saved and loaded in flight: {(OrbitAutopilot.V != null ? "flies on" : "LOST")}"); seenO = 0; }
            }
            Logs(); Console.WriteLine($"ORBITTEST {what}: {t:0} s"); return t < limit;
        }
        // vessels put into orbits outright: "name:low,high,tilt,node,where;..." (km and degrees; where: the angle from its lowest point)
        foreach (var put in (Environment.GetEnvironmentVariable("ORBIT_PUT") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = put.Split(':'); var o = Vessels.All.First(q => q.Name == kv[0]); var a = kv[1].Split(',').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray(); V3 n = OrbitPlan.NormalOf(a[2] * Math.PI / 180, a[3] * Math.PI / 180), pd0 = OrbitPlan.Dir(0, a[3] * Math.PI / 180), qd = M.Cross(n, pd0); double pr = R + a[0] * 1000, ar = R + a[1] * 1000, ec = (ar - pr) / (ar + pr), sl = (pr + ar) / 2 * (1 - ec * ec), an = a[4] * Math.PI / 180, kk = Math.Sqrt(PlanetBody.Mu / sl);
            o.Pos += (pd0 * Math.Cos(an) + qd * Math.Sin(an)) * (sl / (1 + ec * Math.Cos(an))) - o.ToWorld(o.CoM); o.Vel = (pd0 * -Math.Sin(an) + qd * (ec + Math.Cos(an))) * kk; o.Vel = Turning.Against(o.ToWorld(o.CoM), o.Vel); o.AngVel = new V3(); o.Rail = null; o.Asleep = false; o.Sas = true; Console.WriteLine($"ORBITTEST put {o.Name} into {OrbitPlan.Of(o.ToWorld(o.CoM), Turning.Seen(o)).PeriAlt / 1000:0.0} x {OrbitPlan.Of(o.ToWorld(o.CoM), Turning.Seen(o)).ApoAlt / 1000:0.0} km");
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
            bool ended = Fly(look.FromPad ? "launch " + g : g, 60000); var e = OrbitPlan.Of(V().ToWorld(V().CoM), Turning.Seen(V())); double used = have - Have(), dp = Math.Abs(e.PeriAlt - goal.Peri) / 1000, da = Math.Abs(e.ApoAlt - goal.Apo) / 1000, di = goal.Inc is { } gi ? Math.Abs(e.Inc - gi) * 180 / Math.PI : 0;
            bool ok = ended && OrbitAutopilot.Phase == OrbitAutopilot.Done && dp < Math.Max(1.5, (R + goal.Peri) / 4e5) && da < Math.Max(1.5, (R + goal.Apo) / 4e5) && di < .15; if (!ok) bad++; Console.WriteLine($"ORBITTEST {(ok ? "OK" : "BAD")} {g}: {Shape()}; used {used:0} m/s (said {look.Dv:0}), nearest to another vessel {least:0} m");
        }
        if (Environment.GetEnvironmentVariable("ORBIT_LAND") is { } ls)
            foreach (var one in ls.Split(';'))
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); LandingSite.Spot spot; // (a landing pad by name: as built; else "lat,lon": the nearest flat place)
                if (LandingAutopilot.Pads.FirstOrDefault(q => q.Name == one) is { Name: not null } lp) spot = LandingSite.AtPad(lp.Top, lp.Name); else { var p = one.Split(',').Select(a => double.Parse(a, CultureInfo.InvariantCulture) * Math.PI / 180).ToArray(); spot = LandingSite.Find(p[0], p[1]); } double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds, have = Have(); var look = LandingSite.Look(V(), spot, have);
                Console.WriteLine($"ORBITTEST --- land {one}: {spot.Biome}, {spot.Alt:0} m up, moved {spot.Moved:0} m, {(spot.Ok ? "flat" : spot.Why)} ({ms:0} ms); {(look.Ok ? "CAN" : "CAN'T: " + look.Why)}; turn {look.Turn * 180 / Math.PI:0.0} deg, {look.Dv:0} of {have:0} m/s ({look.DownDv:0} down), t/w {look.Twr:0.0}, {look.LeftKg / 1000:0} t left");
                if (!look.Ok) continue; if (!OrbitAutopilot.Start(V(), look.Goal, out string why, spot.Top)) { Console.WriteLine("ORBITTEST start: " + why); bad++; continue; }
                bool ended = Fly("land " + one, 60000); V3 b = V().ToWorld(new V3(V().CoM.X, V().SMinY, V().CoM.Z)); double off = (M.Nrm(b) - M.Nrm(spot.Top)).Len * R; bool ok = ended && LandingAutopilot.Phase == LandingAutopilot.Landed && off < 15; if (!ok) bad++;
                for (int t = 0; t < 60; t++) VesselPhysics.Tick(1); double tilt = Math.Acos(Math.Clamp(M.Dot(V().Ey, M.Nrm(b)), -1, 1)) * 180 / Math.PI;
                Console.WriteLine($"ORBITTEST {(ok && tilt < 10 ? "OK" : "BAD")} landed {off:0.0} m from the place, tipped {tilt:0.0} deg, asleep {V().Asleep}; used {have - Have():0} m/s (said {look.Dv:0}); ship {V().Count} of {blocks} blocks"); break;
            }
        foreach (string one in (Environment.GetEnvironmentVariable("ORBIT_DOCK") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {   // to the vessel of this name, and docked there
            var tv = Vessels.All.FirstOrDefault(v => v.Name == one); var me = V(); var fd = FlightData.Make(me, (Pilot.PX, Pilot.PY, Pilot.PZ), false); long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); var lk = DockAutopilot.Look(me, tv, fd); double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds; int both = Vessels.All.Sum(v => v.Count); string Fleet() => string.Join(", ", Vessels.All.Select(v => $"{v.Name} {v.Count}")); string before = Fleet();
            var te = OrbitPlan.Of(tv.ToWorld(tv.CoM), Turning.Seen(tv)); Console.WriteLine($"ORBITTEST --- dock {one} ({te.PeriAlt / 1000:0.0} x {te.ApoAlt / 1000:0.0} km, tilt {te.Inc * 180 / Math.PI:0.00}): now {Shape()}, {lk.Distance / 1000:0} km away, planes {lk.Tilt * 180 / Math.PI:0.00} deg apart; {(lk.Ok ? "CAN" : "CAN'T: " + lk.Why)}{(lk.Close ? " (close by)" : lk.Direct ? " (straight up)" : "")}; {lk.Dv:0} of {lk.Have:0} m/s in {lk.Time:0} s; thrusters {lk.Thrusters:0.0} m/s; waiting orbit {(lk.Way?.Wait is { } wg ? $"{wg.Peri / 1000:0} x {wg.Apo / 1000:0} km, {lk.Way.Orbit.Dv:0} m/s" : "none")}; found in {ms:0} ms");
            if (!lk.Ok) continue; if (!DockAutopilot.Start(me, tv, null, out string why)) { Console.WriteLine("ORBITTEST start: " + why); bad++; continue; } double tr = lk.Thrusters, dv0 = LaunchAutopilot.DvLeft(me); bool ended = Fly("dock " + one, 60000);
            bool ok = ended && DockAutopilot.Phase == DockAutopilot.Done && DockAutopilot.State.StartsWith("DOCKED"); var now = Vessels.All.FirstOrDefault(v => v.Name == one) ?? Pilot.V; int lost = both - Vessels.All.Sum(v => v.Count); if (!ok || lost > 0) bad++;
            Console.WriteLine($"ORBITTEST {(ok && lost == 0 ? "OK" : "BAD")} dock {one}: {DockAutopilot.State}, {lost} blocks lost; used {dv0 - dvLast:0} m/s (said {lk.Dv:0}), thrusters {tr:0.0} to {thLast:0.0} m/s; vessels before: {before}; after: {Fleet()}"); if (!ok) break;
        }
        if (Environment.GetEnvironmentVariable("ORBIT_WORLD") is { Length: > 0 } wn) { WorldSave.SaveTo(WorldSave.FolderFor(wn), wn); Console.WriteLine($"ORBITTEST saved as '{wn}'"); }
        Console.WriteLine($"ORBITTEST {(bad == 0 ? "ALL OK" : bad + " BAD")}; others {string.Join(" / ", others.Select(o => $"{o.o.Count - o.Count:+0;-0;0}"))} blocks"); return bad;
    }
}
