namespace CubePlanet;

/// <summary>
/// --demorotors NAME: rotors (VESSELS.md section 51) on a planet of the game's own size: a 60 x 60 m pad of asphalt a block over the open
/// sea, the helicopter of the self-test parked on it (the player at its helm) and the tandem beside it. Both are built from blocks under the
/// same rules as any vessel (SelfTest.BuildHeli, SelfTest.BuildTandem).
/// Shift / Ctrl: how hard the rotors lift (the collective; about 55 % hovers the helicopter); let go of the keys held level and the SAS
/// hovers it; W / S tip it forward and back, A / D turn it, Q / E bank it; X: the rotors idle.
/// </summary>
public static partial class DemoWorld
{
    public static int RunRotorsWorld(string name)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOROTORS a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        const int Half = 30;
        // ---- open sea 160 m round, near where the game starts
        V3 up0 = M.Nrm(new V3(C.x, C.y, C.z)), side = M.Nrm(M.Cross(up0, Math.Abs(up0.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        bi = -1;
        for (int t = 0; t < 4000 && bi < 0; t++)
        {
            V3 d = M.Rot(up0, M.Rot(side, up0, t * .7), t * .0005), g = d * (R + HMAX + 20); TerrainGen.Terrain(d.X, d.Y, d.Z, 8); if (TerrainGen.gH > -3 || TerrainGen.gI > 0) continue; /* (open sea) */
            int b = P2b(g.X, g.Y, g.Z); if (b < 0) continue; int ff = PF, xx = PX, zz = PZ; var B = bands[b];
            if (xx < 200 || zz < 200 || xx > B.fc * 32 - 200 || zz > B.fc * 32 - 200) continue;
            double H(int x, int z) => Columns.ColsOf(B, ff, x >> 5, z >> 5).h[(x & 31) + 32 * (z & 31)];
            bool sea = true;
            for (int x = -80; x <= 80 && sea; x += 8) for (int z = -80; z <= 80 && sea; z += 8) sea = H(xx + x, zz + z) < -3;
            if (sea) { bi = b; f = ff; x0 = xx; z0 = zz; y0 = (int)Math.Round(R - B.inner); }
        }
        if (bi < 0) { Console.WriteLine("DEMOROTORS no open sea"); return 1; }
        LoadSite(-Half - 2, Half + 2, -2, 34, -Half - 2, Half + 2);
        int asphalt = GameAssets.BlockReg.Id("asphalt"), n = 0;
        for (int x = -Half; x <= Half; x++) for (int z = -Half; z <= Half; z++) { SetCell(bi, f, x0 + x, y0 + 1, z0 + z, asphalt); n++; }
        Vessels.Clear(); GasRooms.Reset(); P.on = false;
        var (axg, upg, _) = At(0, 2, 0).Axes(); V3 along = M.Nrm(axg - M.Nrm(upg) * M.Dot(axg, M.Nrm(upg)));
        Vessel Place(Vessel v, int x, int z, V3 refL)
        {
            V3 s = At(x, 2, z).Center - M.Nrm(At(x, 2, z).Center) * .5, u = M.Nrm(s);
            v.Ey = u; v.Ez = -M.Nrm(along - u * M.Dot(along, u)); v.Ex = M.Cross(v.Ey, v.Ez);
            v.Pos = s + u * .02 - v.DirToWorld(refL); Vessels.Add(v); return v;
        }
        var heli = Place(SelfTest.BuildHeli("Helicopter"), 0, -12, new V3(.5, 0, 3));
        var tan = Place(SelfTest.BuildTandem("Tandem"), 0, 12, new V3(.5, 0, 6));
        for (int k = 0; k < 60 && !(heli.Asleep && tan.Asleep); k++) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); }
        Console.WriteLine($"DEMOROTORS pad {2 * Half + 1} m ({n} blocks of asphalt); helicopter {heli.Mass / 1000:0.00} t ({(heli.Asleep ? "parked" : "not settled")}), tandem {tan.Mass / 1000:0.00} t ({(tan.Asleep ? "parked" : "not settled")})");
        P.on = true; P.fly = false; P.space = false; P.ride = null; C.f = -heli.Ez; C.u = heli.Ey; Camera.CamUpdate(0);
        Pilot.Sit(heli, 0, 1, 0);
        WorldSave.SaveTo(folder, name);
        Console.WriteLine($"DEMOROTORS saved '{name}' in {folder}");
        return 0;
    }
}
