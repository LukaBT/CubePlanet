namespace CubePlanet;

/// <summary>
/// --demoorbit NAME: a saved radius-300,000 world with two ships in the same circular orbit above the air, their docking ports facing each
/// other: a Station (oxygen and hydrogen tanks, a chest of supplies, reaction wheel, pod, docking port on top) and, 25 m behind it, a Shuttle
/// (vacuum engine, tanks, reaction wheel with 8 RCS thrusters around it, pod, docking port on its nose) with the player seated in it.
/// After saving it docks them once without a window (Y in the seat does the same) and reports how it went; the saved world is unchanged.
/// </summary>
public static partial class DemoWorld
{
    /// <summary>Builds the two ships: the station's docking face at stationFace facing -along, the shuttle's gap m behind it (plus an offset
    /// to the side and a small turn, so lining up is part of docking), both in a circular orbit for gravity gm / r^2.</summary>
    /// <param name="tanks">So many more pairs of tanks between the shuttle's engine and the rest of it (a far traveller).</param>
    public static (Vessel station, Vessel shuttle) OrbitShips(V3 stationFace, V3 along, double gm, double gap, V3 sideOffset, double turnDeg, int tanks = 0)
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int F(string block, string f) { var ff = DEFS[Id(block)].State.Find("facing"); return (int)ff.With(0, Array.IndexOf(ff.Values, f)); }
        V3 up = M.Nrm(stationFace); along = M.Nrm(along - up * M.Dot(along, up));
        Vessel Ship(string name, V3 ey, (int x, int y, int z, string b, string f)[] cells, V3 face, V3 faceLocal)
        {
            var v = new Vessel { Name = name, Asleep = false, Sas = true };
            V3 ex = up, ez = M.Cross(ex, ey); v.Ex = ex; v.Ey = ey; v.Ez = ez;
            foreach (var c in cells)
            {
                int id = Id(c.b); var d = DEFS[id];
                v.Set(c.x, c.y, c.z, id, c.f == null ? 0 : F(c.b, c.f), d.State.Entity.Count > 0 ? new BlockEntity(default, id, d.State) : null);
            }
            v.Pos = face - v.DirToWorld(faceLocal);
            Vessels.Add(v); return v;
        }
        var st = Ship("Station", -along, new (int, int, int, string, string)[]
        {
            (0, 0, 0, "liquid_oxygen_tank", null), (0, 1, 0, "liquid_hydrogen_tank", null), (1, 0, 0, "chest", null), (0, 2, 0, "reaction_wheel", null),
            (0, 3, 0, "command_pod", null), (0, 4, 0, "docking_hatch_1", "up"),
        }, stationFace, new V3(.5, 5, .5));
        st.Entity(1, 0, 0).Inv("slots")[0] = new ItemStack(GameAssets.ItemReg.Id("steel_ingot"), 10); st.RefreshContents();
        var sh = Ship("Shuttle", along, new (int, int, int, string, string)[]
        {
            (0, 0, 0, "vacuum_engine", "down"), (0, 1, 0, "liquid_hydrogen_tank", null), (0, 2, 0, "liquid_oxygen_tank", null), (0, 3, 0, "reaction_wheel", null),
            (0, 4, 0, "command_pod", null), (0, 5, 0, "docking_hatch_1", "up"),
            (1, 3, 0, "rcs_thruster", "east"), (-1, 3, 0, "rcs_thruster", "west"), (0, 3, 1, "rcs_thruster", "south"), (0, 3, -1, "rcs_thruster", "north"),
            (1, 2, 0, "rcs_thruster", "down"), (-1, 2, 0, "rcs_thruster", "down"), (0, 2, 1, "rcs_thruster", "up"), (0, 2, -1, "rcs_thruster", "up"),
            // fuel lines: from the hydrogen tank out and up past the lower thrusters to the upper ones (beside the reaction wheel: no fuel there)
            (1, 1, 0, "liquid_pipe", null), (1, 1, 1, "liquid_pipe", null), (1, 2, 1, "liquid_pipe", null), (1, 3, 1, "liquid_pipe", null),
            (-1, 1, 0, "liquid_pipe", null), (-1, 1, -1, "liquid_pipe", null), (-1, 2, -1, "liquid_pipe", null), (-1, 3, -1, "liquid_pipe", null),
        }, stationFace - along * gap + sideOffset, new V3(.5, 6, .5));
        if (tanks > 0)
        {
            var ff = DEFS[Id("vacuum_engine")].State; sh.Set(0, 0, 0, Id("liquid_oxygen_tank"), 0, new BlockEntity(default, Id("liquid_oxygen_tank"), DEFS[Id("liquid_oxygen_tank")].State)); // (the engine's place; it goes under them)
            for (int i = 1; i < tanks * 2; i++) { string n = i % 2 == 1 ? "liquid_hydrogen_tank" : "liquid_oxygen_tank"; sh.Set(0, -i, 0, Id(n), 0, new BlockEntity(default, Id(n), DEFS[Id(n)].State)); }
            sh.Set(0, -tanks * 2, 0, Id("vacuum_engine"), F("vacuum_engine", "down"), ff.Entity.Count > 0 ? new BlockEntity(default, Id("vacuum_engine"), ff) : null);
            foreach (int ex in new[] { -1, 1 }) sh.Set(ex, -tanks * 2 + 1, 0, Id("vacuum_engine"), F("vacuum_engine", "down"), ff.Entity.Count > 0 ? new BlockEntity(default, Id("vacuum_engine"), ff) : null); // (three engines, the outer two beside the lowest tank)
            foreach (int wy in new[] { -tanks / 2, -tanks, -tanks * 3 / 2 }) foreach (int wx in new[] { -1, 1 }) sh.Set(wx, wy, 0, Id("reaction_wheel"), 0); sh.RefreshContents(); // (so long a ship needs more to hold its nose)
        }
        if (turnDeg != 0)
        {   // turned a little about the shuttle's own centre of mass
            V3 c = sh.ToWorld(sh.CoM), ax = M.Nrm(up + sh.Ez * .5); double a = turnDeg * Math.PI / 180;
            sh.Ex = M.Rot(sh.Ex, ax, a); sh.Ey = M.Rot(sh.Ey, ax, a); sh.Ez = M.Rot(sh.Ez, ax, a); sh.Pos = c - sh.DirToWorld(sh.CoM);
        }
        foreach (var v in new[] { st, sh })
        {   // circular orbit at its centre of mass
            V3 c = v.ToWorld(v.CoM); double r = c.Len; V3 rh = c / r, t = M.Nrm(along - rh * M.Dot(along, rh));
            v.Vel = Turning.Against(c, t * Math.Sqrt(gm / r)); v.AngVel = Turning.W * -1; // (still among the stars)
        }
        return (st, sh);
    }

    /// <summary>The docking autopilot flying `chaser` until it docks (or maxSecs pass), in steps of dt; returns the docked vessel or null.</summary>
    public static Vessel FlyDocking(Vessel chaser, double maxSecs, double dt, Action<double> each = null)
    {
        if (!VesselDocking.StartAssist(chaser)) return null;
        int n0 = Vessels.All.Count;
        for (double t = 0; t < maxSecs; t += dt)
        {
            VesselPhysics.Tick(dt); each?.Invoke(t);
            if (Vessels.All.Count < n0) { VesselDocking.StopAssist(); return Vessels.All.FirstOrDefault(v => v == chaser) ?? Vessels.All.OrderByDescending(v => v.Count).First(); }
        }
        VesselDocking.StopAssist(); return null;
    }

    public static int RunOrbit(string name)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOORBIT a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        // above the air: 20 km over where the outside pressure falls below 1e-9 bar
        double h = 50000; while (h < 1e6 && Atmosphere.Outside(R + h).Bar > 1e-9) h += 5000; h += 20000;
        V3 d0 = M.Nrm(new V3(C.x, C.y, C.z)), along = M.Nrm(M.Cross(d0, Math.Abs(d0.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        double gm = PlanetBody.Gravity(R + h) * (R + h) * (R + h);
        Vessels.Clear();
        var (st, sh) = OrbitShips(d0 * (R + h), along, gm, 25, d0 * 1.5 + M.Cross(d0, along) * -1.0, 6);
        P.on = true; P.fly = false; Pilot.Sit(sh, 0, 4, 0);
        C.f = along; C.u = d0; Pilot.Follow();
        double r = st.ToWorld(st.CoM).Len;
        string report = $"DEMOORBIT radius {R:0} m, orbit {h / 1000:0} km up (air there {Atmosphere.Outside(R + h).Bar:0.0e0} bar), speed {st.Vel.Len:0.0} m/s, period {2 * Math.PI * r / st.Vel.Len / 60:0.0} min; " +
                        $"Station {st.Count} blocks {Mass.Text(st.Mass)}, Shuttle {sh.Count} blocks {Mass.Text(sh.Mass)} with you seated ({Mass.Text(sh.RiderMass)}), 25 m apart";
        WorldSave.SaveTo(folder, name);
        Console.WriteLine(report);
        Console.WriteLine($"DEMOORBIT saved '{name}' in {folder}");
        // a dry run, not saved: the autopilot docks the shuttle to the station
        double log = 0; var docked = FlyDocking(sh, 900, .1, t => { if (t >= log) { log += 20; Console.WriteLine($"DEMOORBIT {t,5:0} s  {VesselDocking.AssistState}"); } });
        if (docked == null) { Console.WriteLine("DEMOORBIT the shuttle did not dock in 900 s"); return 1; }
        V3 c = docked.ToWorld(docked.CoM);
        Console.WriteLine($"DEMOORBIT docked: {VesselDocking.LastMessage}; {docked.Count} blocks, {Mass.Text(docked.Mass)}, {(c.Len - R) / 1000:0.000} km up at {docked.Vel.Len:0.00} m/s (circular here {Math.Sqrt(gm / c.Len):0.00}), spin {docked.AngVel.Len * 180 / Math.PI:0.000} deg/s");
        return 0;
    }
}
