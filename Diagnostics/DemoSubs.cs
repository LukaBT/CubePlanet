namespace CubePlanet;

/// <summary>
/// --demosubs NAME: a submarine (VESSELS.md section 53) on a planet of the game's own size: the self-test's submarine (SelfTest.BuildSub)
/// afloat over the deep sea, its bed over 60 m down, the player at its helm. (Its Pressure Hull takes 60 bar: no sea here is that deep;
/// a hull of Hull Skin gives in at about 41 m.)
/// N: flood the ballast tanks (dive); H: blow them (rise); let go under water and the SAS holds that depth and keeps it level;
/// Shift / Ctrl: its propeller; A / D: its rudder.
/// </summary>
public static partial class DemoWorld
{
    public static int RunSubsWorld(string name)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOSUBS a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        // ---- deep open sea near where the game starts
        V3 up0 = M.Nrm(new V3(C.x, C.y, C.z)), side = M.Nrm(M.Cross(up0, Math.Abs(up0.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        bi = -1;
        for (int t = 0; t < 20000 && bi < 0; t++)
        {
            V3 d = M.Rot(up0, M.Rot(side, up0, t * .7), t * .0005), g = d * (R + HMAX + 20); TerrainGen.Terrain(d.X, d.Y, d.Z, 8); if (TerrainGen.gH > -3 || TerrainGen.gI > 0) continue; /* (open sea) */
            int b = P2b(g.X, g.Y, g.Z); if (b < 0) continue; int ff = PF, xx = PX, zz = PZ; var B = bands[b];
            if (xx < 200 || zz < 200 || xx > B.fc * 32 - 200 || zz > B.fc * 32 - 200) continue;
            double H(int x, int z) => Columns.ColsOf(B, ff, x >> 5, z >> 5).h[(x & 31) + 32 * (z & 31)];
            bool deep = true;
            for (int x = -40; x <= 40 && deep; x += 8) for (int z = -40; z <= 40 && deep; z += 8) deep = H(xx + x, zz + z) < -60;
            if (deep) { bi = b; f = ff; x0 = xx; z0 = zz; y0 = (int)Math.Round(R - B.inner); }
        }
        if (bi < 0) { Console.WriteLine("DEMOSUBS no deep sea"); return 1; }
        LoadSite(-40, 40, -100, 20, -40, 40);
        V3 c0 = At(0, 0, 0).Center; if (!Buoyancy.Probe(c0, c0.Len + 20, c0.Len - 20, out double surf, out int liq)) { Console.WriteLine("DEMOSUBS no sea surface"); return 1; }
        Vessels.Clear(); GasRooms.Reset(); P.on = false;
        V3 u = M.Nrm(c0); var (axg, _, _) = At(0, 0, 0).Axes(); V3 along = M.Nrm(axg - u * M.Dot(axg, u));
        Vessel Place(Vessel v, V3 refL, double under, V3 off)
        {
            v.Ey = u; v.Ez = -along; v.Ex = M.Cross(v.Ey, v.Ez);
            v.Pos = u * (surf - under) + off - v.DirToWorld(refL); Vessels.Add(v); return v;
        }
        var sub = Place(SelfTest.BuildSub("Submarine", LiquidDensity[liq]), new V3(.5, 0, 6), 3.5, new V3());
        for (int k = 0; k < 200 && !sub.Asleep; k++) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); }
        Console.WriteLine($"DEMOSUBS submarine {sub.Mass / 1000:0.0} t ({(sub.Asleep ? "afloat, settled" : "not settled")}), afloat over the deep sea");
        P.on = true; P.fly = false; P.space = false; P.ride = null; C.f = -sub.Ez; C.u = sub.Ey; Camera.CamUpdate(0);
        Pilot.Sit(sub, 0, 1, 2);
        WorldSave.SaveTo(folder, name);
        Console.WriteLine($"DEMOSUBS saved '{name}' in {folder}");
        return 0;
    }
}
