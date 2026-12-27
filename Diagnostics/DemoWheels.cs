namespace CubePlanet;

/// <summary>
/// --demowheels NAME: wheels (VESSELS.md section 50) on a planet of the game's own size: an asphalt runway 1.5 km long laid a block over the
/// open sea (25 m wide, a 160 m square at its start), the car of the self-test parked on the square (the player at its helm) and the jet on
/// its landing gear at the runway's start, facing down it. Both are built from blocks under the same rules as any vessel
/// (SelfTest.BuildCar, SelfTest.BuildJetOnWheels).
/// Car: Shift / Ctrl throttle (past zero: astern), A / D steer, B brake. Jet: Z full throttle, from about 60 m/s hold S to lift its nose.
/// </summary>
public static partial class DemoWorld
{
    public static int RunWheelsWorld(string name)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOWHEELS a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        const int Len = 1500, Half = 12, Apron = 220, ApronHalf = 80;
        // ---- open sea (no island) along 1.5 km of a face's x and 180 m across it, near where the game starts
        V3 up0 = M.Nrm(new V3(C.x, C.y, C.z)), side = M.Nrm(M.Cross(up0, Math.Abs(up0.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        bi = -1;
        for (int t = 0; t < 4000 && bi < 0; t++)
        {
            V3 d = M.Rot(up0, M.Rot(side, up0, t * .7), t * .0005), g = d * (R + HMAX + 20); TerrainGen.Terrain(d.X, d.Y, d.Z, 8); if (TerrainGen.gH > -3 || TerrainGen.gI > 0) continue; /* (open sea) */
            int b = P2b(g.X, g.Y, g.Z); if (b < 0) continue; int ff = PF, xx = PX, zz = PZ; var B = bands[b];
            if (xx < 200 || zz < 200 || xx > B.fc * 32 - Len - 200 || zz > B.fc * 32 - 200) continue;
            double H(int x, int z) => Columns.ColsOf(B, ff, x >> 5, z >> 5).h[(x & 31) + 32 * (z & 31)];
            bool sea = true;
            for (int x = -60; x <= Len + 20 && sea; x += 8) for (int z = -ApronHalf - 8; z <= ApronHalf + 8 && sea; z += 8) sea = H(xx + x, zz + z) < -3;
            if (sea) { bi = b; f = ff; x0 = xx; z0 = zz; y0 = (int)Math.Round(R - B.inner); }
        }
        if (bi < 0) { Console.WriteLine("DEMOWHEELS no open sea 1.5 km long"); return 1; }
        LoadSite(-40, Len + 10, -2, 34, -ApronHalf - 2, ApronHalf + 2);
        int asphalt = GameAssets.BlockReg.Id("asphalt"), n = 0;
        for (int x = -30; x <= Len; x++)
            for (int z = x <= Apron ? -ApronHalf : -Half; z <= (x <= Apron ? ApronHalf : Half); z++) { SetCell(bi, f, x0 + x, y0 + 1, z0 + z, asphalt); n++; }
        Vessels.Clear(); GasRooms.Reset(); P.on = false;
        var (axg, upg, _) = At(0, 2, 0).Axes(); V3 along = M.Nrm(axg - M.Nrm(upg) * M.Dot(axg, M.Nrm(upg)));
        Vessel Place(Vessel v, int x, int z, V3 refL)
        {
            V3 s = At(x, 2, z).Center - M.Nrm(At(x, 2, z).Center) * .5, u = M.Nrm(s);
            v.Ey = u; v.Ez = -M.Nrm(along - u * M.Dot(along, u)); v.Ex = M.Cross(v.Ey, v.Ez);
            v.Pos = s + u * .02 - v.DirToWorld(refL); Vessels.Add(v); return v;
        }
        var car = Place(SelfTest.BuildCar("Car"), 60, -30, new V3(.5, 0, 2.5));
        var jet = Place(SelfTest.BuildJetOnWheels("Jet"), 235, 0, new V3(.5, -2, .5)); jet.Sas = true;
        for (int k = 0; k < 60 && !(car.Asleep && jet.Asleep); k++) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); }
        Console.WriteLine($"DEMOWHEELS runway {Len} m ({n} blocks of asphalt); car {car.Mass / 1000:0.00} t ({(car.Asleep ? "parked" : "not settled")}), jet {jet.Mass / 1000:0.00} t on {VesselPhysics.Get(jet).Wheels.Count} wheels ({(jet.Asleep ? "parked" : "not settled")})");
        P.on = true; P.fly = false; P.space = false; P.ride = null; C.f = -car.Ez; C.u = car.Ey; Camera.CamUpdate(0);
        Pilot.Sit(car, 0, 2, 1);
        WorldSave.SaveTo(folder, name);
        Console.WriteLine($"DEMOWHEELS saved '{name}' in {folder}");
        return 0;
    }
}
