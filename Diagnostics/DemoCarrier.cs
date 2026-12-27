namespace CubePlanet;

/// <summary>
/// --democarrier NAME: an aircraft carrier (VESSELS.md section 56) on a planet of the game's own size: the self-test's carrier
/// (SelfTest.BuildCarrier: 100 x 20 m, 5 kt, its turbines and batteries driving eight propellers) afloat on the open sea, a jet on its
/// catapult with the player in its seat, and a lander standing on its pad (the landing autopilot's home pad: on the carrier, wherever it
/// sails).
/// In the jet: Z (full throttle, brakes off) and the catapult flings it off the bow at flying speed; pull up as it leaves. R lowers the
/// tail hook: roll onto the stern over the arresting wires with it down and a wire stops it. F to get out; the carrier's helm is on deck
/// at the bow (Shift / Ctrl its throttle, A / D its rudders). In the lander: Z lifts it; P lands it back on the carrier's pad.
/// </summary>
public static partial class DemoWorld
{
    public static int RunCarrierWorld(string name)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOCARRIER a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        // ---- open sea over 30 m deep for 120 m round, near where the game starts
        V3 up0 = M.Nrm(new V3(C.x, C.y, C.z)), side = M.Nrm(M.Cross(up0, Math.Abs(up0.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        bi = -1;
        for (int t = 0; t < 20000 && bi < 0; t++)
        {
            V3 d = M.Rot(up0, M.Rot(side, up0, t * .7), t * .0005), g = d * (R + HMAX + 20); TerrainGen.Terrain(d.X, d.Y, d.Z, 8); if (TerrainGen.gH > -3 || TerrainGen.gI > 0) continue; /* (open sea) */
            int b = P2b(g.X, g.Y, g.Z); if (b < 0) continue; int ff = PF, xx = PX, zz = PZ; var B = bands[b];
            if (xx < 300 || zz < 300 || xx > B.fc * 32 - 300 || zz > B.fc * 32 - 300) continue;
            double H(int x, int z) => Columns.ColsOf(B, ff, x >> 5, z >> 5).h[(x & 31) + 32 * (z & 31)];
            bool deep = true;
            for (int x = -120; x <= 120 && deep; x += 10) for (int z = -120; z <= 120 && deep; z += 10) deep = H(xx + x, zz + z) < -30;
            if (deep) { bi = b; f = ff; x0 = xx; z0 = zz; y0 = (int)Math.Round(R - B.inner); }
        }
        if (bi < 0) { Console.WriteLine("DEMOCARRIER no open sea"); return 1; }
        LoadSite(-120, 120, -60, 30, -120, 120);
        V3 c0 = At(0, 0, 0).Center; if (!Buoyancy.Probe(c0, c0.Len + 20, c0.Len - 20, out double surf, out _)) { Console.WriteLine("DEMOCARRIER no sea surface"); return 1; }
        Vessels.Clear(); GasRooms.Reset(); P.on = false; LandingAutopilot.Pads.Clear();
        V3 u = M.Nrm(c0); var (axg, _, _) = At(0, 0, 0).Axes(); V3 along = M.Nrm(axg - u * M.Dot(axg, u));
        var ship = SelfTest.BuildCarrier("Carrier"); ship.Ey = u; ship.Ez = -along; ship.Ex = M.Cross(ship.Ey, ship.Ez);
        double draft = ship.Mass / (1000 * 20 * 100); ship.Pos = u * (surf - draft + .3) - ship.DirToWorld(new V3(0, 0, 50)); Vessels.Add(ship);
        for (int k = 0; k < 300 && !ship.Asleep; k++) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); }
        // the jet on the catapult (its tail hook up), the lander on the pad
        var jet = SelfTest.BuildJetOnWheels("Jet"); SelfTest.PutPart(jet, 0, -1, 11, GameAssets.BlockReg.Id("tail_hook"), "down"); jet.Sas = true;
        jet.Ex = ship.Ex; jet.Ey = ship.Ey; jet.Ez = ship.Ez; jet.Pos = ship.ToWorld(new V3(-5.5, 8.03, 80.5)) - jet.DirToWorld(new V3(.5, -2, .5)); Vessels.Add(jet);
        V3 padL = LandingAutopilot.PadOn(ship) ?? new V3(6, 8, 60), padW = ship.ToWorld(padL);
        var lander = SelfTest.BuildHopper("Lander", padW + u * .02 - ship.DirToWorld(new V3(.5, 0, .5)), ship.Ex, ship.Ey, ship.Ez);
        for (int k = 0; k < 100; k++) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); }
        for (int k = 0; k < 600 && !(ship.Asleep && jet.Asleep && lander.Asleep); k++) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); }
        LandingAutopilot.SetPad(ship.ToWorld(padL)); // (its home pad: on the carrier)
        Console.WriteLine($"DEMOCARRIER carrier {ship.Mass / 1e6:0.00} kt ({(ship.Asleep ? "afloat, settled" : "not settled")}), jet {jet.Mass / 1000:0.0} t on its catapult ({(jet.Asleep ? "settled" : "not settled")}), lander {lander.Mass / 1000:0.0} t on its pad ({(lander.Asleep ? "settled" : "not settled")}); home pad on {LandingAutopilot.HomeShip?.Name ?? "THE GROUND"}");
        P.on = true; P.fly = false; P.space = false; P.ride = null; C.f = -jet.Ez; C.u = jet.Ey; Camera.CamUpdate(0);
        Pilot.Sit(jet, 0, 1, 2);
        WorldSave.SaveTo(folder, name);
        Console.WriteLine($"DEMOCARRIER saved '{name}' in {folder}");
        return 0;
    }
}
