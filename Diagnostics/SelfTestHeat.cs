namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>What came of a fall into the air: how fast it went in, the blocks burnt, the hottest air and the hottest block's temperature, what its shield has left, how much it leaned from its flight, its parachutes' state at the end.</summary>
    sealed class Dive { public double In, Air, Hot, Near, Left = 1, Lean, T, Low; public int Burnt, Had; public string Id = ""; public Vessel V; }
    /// <summary>A capsule (or the Command Pod with its parachutes: front "pod") falls into the air from an orbit whose far end is reach planet radii out, down to where it is slow again.</summary>
    static Dive DiveFrom(string front, double reach, bool held = false, double low = .3)
    {
        double top = LaunchAutopilot.AirTop, r = World.R + top - 10, rp = World.R + top * low, ra = Math.Max(World.R * reach, r * 1.002), a = (rp + ra) / 2, s = Math.Sqrt(PlanetBody.Mu * (2 / r - 1 / a)), across = Math.Sqrt(PlanetBody.Mu * (2 / rp - 1 / a)) * rp / r;
        V3 up = M.Nrm(new V3(.3, .5, .8)), side = M.Nrm(new V3(0, 1, 0) - up * up.Y) /* (over the poles: the ground's turning hardly changes how fast it meets the air) */, vel = side * across - up * Math.Sqrt(Math.Max(0, s * s - across * across)) - M.Cross(Turning.W, up * r), nose = M.Nrm(vel) * -1; Vessel v;
        if (front == "pod")
        {
            V3 ex = M.Nrm(M.Cross(nose, new V3(.1, .9, .2))); v = new Vessel { Name = "Pod", Asleep = false, Sas = true, Ex = ex, Ey = nose, Ez = M.Cross(ex, nose) }; PutCabin(v, 0, 0, 0, "crew_capsule"); PutPart(v, 0, 4, 0, GameAssets.BlockReg.Id("docking_hatch_1"), "up"); PutPart(v, 0, 4, -1, GameAssets.BlockReg.Id("drogue_parachute"), "up");
            foreach (var (x, z) in new[] { (1, 0), (-1, 0), (0, 1) }) PutPart(v, x, 4, z, GameAssets.BlockReg.Id("parachute"), "up"); Vessels.Add(v); v.RefreshContents(); v.Pos += up * r - v.ToWorld(v.CoM); v.Vel = vel;
        }
        else
        {
            v = BuildCapsule("Capsule", up * r, nose, vel, 0, true); v.Sas = true; if (front != "") for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) PutPart(v, x, -1, z, GameAssets.BlockReg.Id(front)); v.RefreshContents();
        }
        var d = new Dive { In = v.Vel.Len, V = v, Had = v.Count, Low = 1e9 };
        while (d.T < 3000 && Vessels.All.Contains(v) && v.Count > 0)
        {
            VesselPhysics.Tick(.05); d.T += .05; if (held && Vessels.All.Contains(v)) { v.Ey = M.Nrm(v.Vel) * -1; v.Ex = M.Nrm(M.Cross(v.Ey, v.Ez)); v.Ez = M.Cross(v.Ex, v.Ey); v.AngVel = new V3(); } double alt = v.ToWorld(v.CoM).Len - World.R; d.Low = Math.Min(d.Low, alt); if (v.Hot is { } h) { d.Air = Math.Max(d.Air, h.Air); if (h.Near > d.Near) { d.Near = h.Near; d.Hot = h.Hot; d.Id = DEFS[h.Id]?.IdName ?? ""; } }
            if (v.Vel.Len > d.In * .3) d.Lean = Math.Max(d.Lean, Math.Acos(Math.Clamp(-M.Dot(v.Ey, M.Nrm(v.Vel)), -1, 1)) * 180 / Math.PI); if (v.Vel.Len < d.In * .12 || alt < 1500 || alt > top + 500) break;
        }
        d.Burnt = d.Had - v.Count; d.Left = Reentry.Shields(v).left; foreach (var o in Vessels.All.ToList()) Vessels.Remove(o); return d;
    }

    /// <summary>The heat of re-entry (VESSELS.md section 72).</summary>
    static void HeatTest()
    {
        bool wasOn = P.on; double mult = Reentry.Mult; string dir = Path.Combine(Path.GetTempPath(), $"cubeplanet_heat_{Environment.ProcessId}");
        try
        {
            void Go(string world) { World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find(world, out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); Vessels.Clear(); P.on = false; if (Turning.On) Orrery.Season(false); }
            string Say(Dive d) => $"in at {d.In:0} m/s, air {d.Air - 273:0} C, {d.Id} {d.Hot - 273:0} C ({d.Near * 100:0}%), {d.Burnt} of {d.Had} blocks burnt, shield {d.Left * 100:0.0}%, leaned {d.Lean:0} degrees"; const double Moon = 30;
            Go("Earth"); var air = Atmosphere.Outside(World.R); double sg = 1.7415e-4 * Math.Sqrt(1e-3 / 2) * 8e9, got = Reentry.Transfer(air, 1e-3, 2000, 2) * (Reentry.Stopped(air, 2000) - air.T);
            Check(Math.Abs(got / sg - 1) < .05, $"the heat follows Sutton and Graves' law: {got / 1000:0.0} kW/m^2 at 2 km/s in air of 1 g/m^3 (its usual form for air {sg / 1000:0.0}; the constants for its gases are known to a few per cent)");
            Check(Reentry.Stopped(air, 340) < 360 && Reentry.Stopped(air, 1500) is > 1300 and < 1500, $"air stopped from 340 m/s is {Reentry.Stopped(air, 340) - 273:0} C (a plane at the speed of sound), from 1,500 m/s {Reentry.Stopped(air, 1500) - 273:0} C");
            double life = Reentry.LifeSize; Reentry.Mult = life;
            var steel = DiveFrom("", 1); Check(steel.Burnt == 0 && steel.Near > .5, "Earth, from orbit: bare steel just stands it: " + Say(steel));
            var alu = DiveFrom("liquid_oxygen_tank", 1); Check(alu.Burnt > 0, "aluminium does not: " + Say(alu));
            var steelM = DiveFrom("", Moon); Check(steelM.Burnt > 0, "from the Moon steel burns too: " + Say(steelM));
            var sh = DiveFrom("heat_shield", Moon); Check(sh.Burnt == 0 && sh.Left is > .5 and < 1 && sh.Lean < 15, "behind a heat shield nothing burns, it chars a little and keeps the capsule shield first: " + Say(sh));
            var ti = DiveFrom("heat_tiles", 1, held: true); Check(ti.Burnt == 0 && ti.Near > .5, "tiles stand the way down from an orbit, held tiles first: " + Say(ti));
            var pod = DiveFrom("pod", Moon); Check(pod.Burnt == 0 && pod.Near > .4 && pod.Lean < 15, "the Command Pod on its own shield: " + Say(pod));
            Reentry.Mult = 1; var real = DiveFrom("liquid_oxygen_tank", Moon); Check(real.Burnt == 0 && real.Near > .2, "with the heat as it really is at the game's size even aluminium stands it: " + Say(real));
            Reentry.Mult = 0; var off = DiveFrom("liquid_oxygen_tank", Moon); Check(off.Burnt == 0 && off.Near == 0, "a world from before has no heat");
            // ---- kept with the world: the setting and how worn a shield is
            Reentry.Mult = life; var v = BuildCapsule("Worn", M.Nrm(new V3(.3, .5, .8)) * (World.R + 150000), new V3(0, 1, 0), new V3(), 0, true); PutPart(v, 0, -1, 0, GameAssets.BlockReg.Id("heat_shield")); BlockStates.EntityOrNew(v.At(0, -1, 0), GameAssets.BlockReg.Id("heat_shield")).SetNum("worn", .25);
            Directory.CreateDirectory(dir); WorldSave.SaveTo(dir, "heat"); WorldSave.ResetWorldState(); Reentry.Mult = 0; WorldSave.LoadInto(dir, restorePlayer: false); var l = Vessels.All.FirstOrDefault(q => q.Name == "Worn"); Check(l != null && Math.Abs(Reentry.Mult - life) < 1e-9 && Reentry.Shields(l) is (1, > .74 and < .76), $"saved and loaded: x{Reentry.Mult:0.0}, the shield has {(l == null ? 0 : Reentry.Shields(l).left * 100):0}% left");
            foreach (string w in new[] { "Mars", "Venus" })
            {
                Go(w); Reentry.Mult = life; var a = DiveFrom("liquid_oxygen_tank", 1); bool thin = Atmosphere.Planet.Bar < .1; Check(thin ? a.Burnt == 0 : a.Burnt > 0, $"{w}, from orbit: aluminium {(thin ? "stands it" : "burns")}: {Say(a)}");
                var p = DiveFrom("pod", 1); Check(p.Burnt == 0, $"{w}: the Command Pod comes through whole: {Say(p)}");
            }
        }
        finally { Reentry.Mult = mult; P.on = wasOn; Vessels.Clear(); WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (IOException) { } }
    }
}
