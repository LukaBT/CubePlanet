namespace CubePlanet;

/// <summary>
/// --demofloat NAME: vessels on the sea (VESSELS.md section 47), every one under the same rules: a barge of planks (sealed hull, a glass
/// cabin on its deck: the player stands on the deck), an open boat (its hold dry), a leaky barge (a glass floor with a hole in it: it
/// fills and sinks once the world is open), an empty Starship set upright on the water (top-heavy, it falls over and floats on its side)
/// and a hydrogen balloon of envelope fabric (it rises until the thinner air holds up just its weight). The world is stepped a minute
/// and a half before saving so what floats has settled; the leaky barge's hole is cut last.
/// </summary>
public static partial class DemoWorld
{
    /// <summary>Open sea at least 20 m deep over 140 x 100 m under dir, with land within 300 m (sets bi, f, x0, y0 = the row just over
    /// the sea's surface, z0; loads it).</summary>
    internal static bool SeaSite(V3 dir)
    {
        // (a quick look first: deep enough here, land in sight somewhere round)
        double At(double a, double b) { V3 e = M.Nrm(M.Cross(dir, Math.Abs(dir.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))), q = M.Nrm(dir * R + e * a + M.Cross(dir, e) * b); TerrainGen.Terrain(q.X, q.Y, q.Z, 8); return TerrainGen.gH; }
        if (At(0, 0) > -20 || TerrainGen.gI > 0) return false; bool near = false; for (int k = 0; k < 120 && !near; k++) near = At(Math.Cos(k * .2618) * (150 + k / 24 * 150), Math.Sin(k * .2618) * (150 + k / 24 * 150)) > 2; if (!near) return false;
        V3 g = dir * (R + HMAX + 20);
        bi = BlockAccess.P2b(g.X, g.Y, g.Z); f = PF; x0 = PX; z0 = PZ; var B = bands[bi];
        if (x0 < 340 || z0 < 340 || x0 > B.fc * 32 - 340 || z0 > B.fc * 32 - 340) return false;
        double H(int x, int z) { var col = ColsOf(B, f, x >> 5, z >> 5); return col.h[(x & 31) + 32 * (z & 31)]; }
        for (int x = -70; x <= 70; x += 6) for (int z = -50; z <= 50; z += 6) if (H(x0 + x, z0 + z) > -20) return false;
        y0 = (int)Math.Round(R - B.inner);
        LoadSite(-200, 200, -40, 140, -200, 200);
        return Blk(bi, f, x0, y0 - 1, z0) == Water;
    }

    public static int RunFloatWorld(string name)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOFLOAT a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        V3 up0 = M.Nrm(new V3(C.x, C.y, C.z)), side = M.Nrm(M.Cross(up0, Math.Abs(up0.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        bool site = false; for (int t = 0; t < 4000 && !site; t++) site = SeaSite(M.Rot(up0, M.Rot(side, up0, t * .7), t * .001));
        if (!site) { Console.WriteLine("DEMOFLOAT no open sea near land"); return 1; }
        Vessels.Clear(); GasRooms.Reset(); P.on = false;
        int planks = Id("oak_planks"), glass = Id("glass"), fabric = Id("envelope_fabric"), valve = Id("valve");
        var (ax, upg, az) = At(0, 0, 0).Axes();
        V3 ey = M.Nrm(upg), ex = M.Nrm(ax - ey * M.Dot(ax, ey)), ez = az - ey * M.Dot(az, ey); ez = M.Nrm(ez - ex * M.Dot(ez, ex));
        V3 Corner(int x, int y, int z) => At(x, y, z).Center - (ex + ey + ez) * .5; // (a cell's low corner, world)
        Vessel New(string nm, int x, int y, int z) { var v = new Vessel { Name = nm, Asleep = false, Sas = false }; v.Ex = ex; v.Ey = ey; v.Ez = ez; v.Pos = Corner(x, y, z); return v; }
        // a hull of planks w x h x l (its deck the top layer, none: open), its floor glass or not
        void Hull(Vessel v, int w, int h, int l, bool deck, bool glassFloor)
        {
            for (int x = 0; x < w; x++) for (int y = 0; y < h; y++) for (int z = 0; z < l; z++)
                    if (x == 0 || x == w - 1 || y == 0 || z == 0 || z == l - 1 || deck && y == h - 1) v.Set(x, y, z, y == 0 && glassFloor ? glass : planks);
        }
        // ---- the barge: 9 x 4 x 24, a glass cabin on its deck at the stern; it starts with its bottom at the surface
        var barge = New("Barge", -20, 0, -12); Hull(barge, 9, 4, 24, true, false);
        for (int x = 2; x <= 6; x++) for (int y = 4; y <= 6; y++) for (int z = 17; z <= 21; z++)
                    if (x == 2 || x == 6 || z == 17 || z == 21 || y == 6) barge.Set(x, y, z, y == 6 ? planks : glass);
        barge.Set(4, 4, 17, 0); barge.Set(4, 5, 17, 0); // its door
        Vessels.Add(barge);
        // ---- an open boat, 5 x 3 x 12
        var boat = New("Open boat", -2, 0, -6); Hull(boat, 5, 3, 12, false, false); Vessels.Add(boat);
        // ---- the leaky barge: 7 x 4 x 14 with a glass floor (afloat while sealed; the hole is cut before saving)
        var leaky = New("Leaky barge", 12, 0, -7); Hull(leaky, 7, 4, 14, true, true); Vessels.Add(leaky);
        // ---- a Starship, empty, upright on the water
        StarshipTanker = false;
        var ship = BuildStarship(Corner(45, 1, 0), ex, ey, ez, 0, 0, 0, out string rep);
        if (ship == null) { Console.WriteLine("DEMOFLOAT Starship: " + rep); return 1; }
        ship.Name = "Starship"; ship.Asleep = false;
        // ---- a hydrogen balloon of envelope fabric, 12 m across, 20 m over the water
        var balloon = New("Balloon", -40, 20, 20);
        int Plate(int k) { var ff = DEFS[fabric].State.Find("facing"); for (int i = 0; ff != null && i < ff.Values.Length; i++) { int st = (int)ff.With(0, i); if (Blocks.SealedFaces(fabric, st) == 1 << k) return st; } return 0; }
        const int L = 12;
        for (int i = 0; i < L; i++) for (int j = 0; j < L; j++)
            {
                balloon.Set(-1, i, j, fabric, Plate(0)); balloon.Set(L, i, j, fabric, Plate(1)); balloon.Set(i, -1, j, fabric, Plate(2));
                balloon.Set(i, L, j, fabric, Plate(3)); balloon.Set(i, j, -1, fabric, Plate(4)); balloon.Set(i, j, L, fabric, Plate(5));
            }
        balloon.Set(-1, 6, 6, valve, 0, new BlockEntity(default, valve, DEFS[valve].State)); Vessels.Add(balloon);
        var gas = GasRooms.Form(balloon.At(-1, 6, 6)); gas?.Set(Gas.Hydrogen, gas.MolAt(1.0));
        V3 site0 = At(0, 0, 0).Center; Console.WriteLine($"DEMOFLOAT sea at {OrbitPlan.Lat(site0) * 180 / Math.PI:0.000}, {OrbitPlan.Lon(site0) * 180 / Math.PI:0.000}: barge {barge.Mass / 1000:0} t, open boat {boat.Mass / 1000:0} t, leaky barge {leaky.Mass / 1000:0} t, Starship {ship.Mass / 1000:0} t ({ship.Count} blocks), balloon {balloon.Mass:0} kg + {gas?.Kg ?? 0:0} kg hydrogen in {gas?.Free ?? 0:0} m^3");
        // ---- let it settle
        double Up(Vessel v) => Math.Acos(Math.Clamp(M.Dot(v.Ey, M.Nrm(v.ToWorld(v.CoM))), -1, 1)) * 180 / Math.PI;
        string State(Vessel v) => $"{v.Name}: {(v.Hydro is { InLiquid: true } h ? $"held {h.Held * 100:0} %, {h.Disp:0} m^3 under, " : "")}tilt {Up(v):0.0} deg, centre {v.ToWorld(v.CoM).Len - R:0.0} m, {v.Vel.Len:0.00} m/s{(v.Asleep ? ", asleep" : "")}";
        var all = new[] { barge, boat, leaky, ship, balloon };
        var sw = new System.Diagnostics.Stopwatch(); double worst = 0;
        for (int s = 0; s <= 90; s++)
        {
            if (s % 15 == 0) Console.WriteLine($"DEMOFLOAT t {s} s: " + string.Join("; ", all.Where(Vessels.All.Contains).Select(State)));
            for (int k = 0; k < 10; k++) { long t0 = sw.ElapsedTicks; sw.Start(); VesselPhysics.Tick(.1); sw.Stop(); if (s > 0) worst = Math.Max(worst, (sw.ElapsedTicks - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency); }
        }
        Console.WriteLine($"DEMOFLOAT physics {sw.Elapsed.TotalMilliseconds / 91:0.0} ms a second of game time, worst 0.1 s tick {worst:0.0} ms (the first second's graphs and falling over included in the mean)");
        double Ms(long x) => x * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        Console.WriteLine($"DEMOFLOAT water: graphs {Ms(Buoyancy.TBuild):0} ms ({Buoyancy.NBuild}), looks {Ms(Buoyancy.TTick):0} ms ({Buoyancy.NTick}), steps {Ms(Buoyancy.TStep):0} ms ({Buoyancy.NStep}), drag faces {Ms(Buoyancy.TUnder):0} ms; Starship graph {ship.Hydro?.N} cells, near {ship.Hydro?.Near.Count}");
        foreach (var v in all) { V3 c = v.ToWorld(v.CoM); Console.WriteLine($"DEMOFLOAT {v.Name} at {OrbitPlan.Lat(c) * 180 / Math.PI:0.000000}, {OrbitPlan.Lon(c) * 180 / Math.PI:0.000000}"); }
        // the leak, and the player on the barge's deck
        leaky.Set(3, 0, 7, 0); leaky.Asleep = false;
        P.on = true; P.fly = false; P.space = false; P.ride = null; P.p = barge.ToWorld(4.5, 4.05, 8.5); C.f = barge.DirToWorld(new V3(1, 0, 0)); C.u = barge.Ey;
        Camera.CamUpdate(0);
        WorldSave.SaveTo(folder, name);
        Console.WriteLine($"DEMOFLOAT saved '{name}' in {folder}");
        return 0;
    }
}
