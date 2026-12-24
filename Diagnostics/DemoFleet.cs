namespace CubePlanet;

/// <summary>
/// --demofleet NAME: the Earth launch world with a fleet (VESSELS.md section 41): a levelled concrete field with ten launch pads in two rows
/// of five, a Starship (booster and ship, no cargo) on each, the player seated in Starship 1; the big ring station in orbit over it as in
/// --demoearthlaunch; and named landing pads round the planet (LandingAutopilot.Pads), which the flight computer's LANDING page lists.
/// The loads come from CP_FLEETBOOST and CP_FLEETSHIP (t).
/// </summary>
public static partial class DemoWorld
{
    /// <summary>The fleet's pads (cells from the field's middle) and the landing pads looked for round the world (name, latitude, longitude in degrees).</summary>
    static readonly (int x, int z)[] FleetPads = { (-80, -28), (-40, -28), (0, -28), (40, -28), (80, -28), (-80, 28), (-40, 28), (0, 28), (40, 28), (80, 28) };
    static readonly (string name, double lat, double lon)[] FleetSites =
    {
        ("Alpha", 0, 60), ("Bravo", 20, 150), ("Charlie", -20, -120), ("Delta", 40, -50), ("Echo", -35, 20), ("Foxtrot", 45, 100), ("Golf", -40, -160), ("Hotel", 10, -20),
    };
    /// <summary>The loads (t): the booster burns out at about 69 km and 1,560 m/s and falls back (its lowest point in the air); the ship finishes the
    /// climb and has about 2,800 m/s left in a 120 km orbit. Heavier ships came down too fast to stop: with 450 t left in orbit the landing burn
    /// began 17 km off at 865 m/s and ran dry; with more in the booster it went into orbit still on it.</summary>
    public const double FleetBoosterProp = 1200, FleetShipProp = 330;
    /// <summary>Half the field (cells) along x and z.</summary>
    const int FleetHx = 112, FleetHz = 72;

    /// <summary>A dry place under dir flat enough for the field (sets bi, f, x0, y0, z0 and loads it).</summary>
    static bool FleetSite(V3 dir) => FieldSite(dir, FleetHx, FleetHz, 10);
    internal static bool FieldSite(V3 dir, int hx, int hz, double rough)
    {
        V3 g = dir * (R + HMAX + 20);
        bi = BlockAccess.P2b(g.X, g.Y, g.Z); f = PF; x0 = PX; z0 = PZ; var B = bands[bi]; int m = Math.Max(hx, hz) + 64;
        if (x0 < m || z0 < m || x0 > B.fc * 32 - m || z0 > B.fc * 32 - m) return false;
        double H(int x, int z) { var col = ColsOf(B, f, x >> 5, z >> 5); return col.h[(x & 31) + 32 * (z & 31)]; }
        double lo = 1e9, hi = -1e9;
        for (int x = -hx; x <= hx; x += 8) for (int z = -hz; z <= hz; z += 8) { double h = H(x0 + x, z0 + z); lo = Math.Min(lo, h); hi = Math.Max(hi, h); }
        if (hi - lo > rough) return false;
        y0 = (int)Math.Floor(R + H(x0, z0) - B.inner + .5);
        LoadSite(-hx - 4, hx + 4, -14, 44, -hz - 4, hz + 4);
        for (int y = -6; y <= 4; y += 2) for (int z = -hz; z <= hz; z += 2) for (int x = -hx; x <= hx; x += 2) if (Blk(bi, f, x0 + x, y0 + y, z0 + z) == Water) return false;
        return true;
    }

    /// <summary>A landing pad at a place found dry and flat: a 33 x 33 concrete apron levelled at the ground there, a 15 x 15 pad raised one block in its
    /// middle and four corner posts. Returns the middle of the pad's top (world), or null.</summary>
    static V3? BuildLandingPad(V3 top)
    {
        V3 g = M.Nrm(top) * (R + HMAX + 20);
        bi = BlockAccess.P2b(g.X, g.Y, g.Z); f = PF; x0 = PX; z0 = PZ; var B = bands[bi];
        if (x0 < 48 || z0 < 48 || x0 > B.fc * 32 - 48 || z0 > B.fc * 32 - 48) return null; // (too near a face's edge)
        var col = ColsOf(B, f, x0 >> 5, z0 >> 5); y0 = (int)Math.Floor(R + col.h[(x0 & 31) + 32 * (z0 & 31)] - B.inner + .5);
        LoadSite(-20, 20, -10, 40, -20, 20);
        int stone = Id("stone"), bricks = Id("stone_bricks"), pad = Id("launch_pad"), post = Id("tank_wall");
        for (int x = -16; x <= 16; x++) for (int z = -16; z <= 16; z++)
            {
                for (int y = -6; y <= -2; y++) { int bk = Blk(bi, f, x0 + x, y0 + y, z0 + z); if (bk == 0 || bk == Water || LIQ[bk]) Cell(x, y, z, stone); }
                Cell(x, -1, z, bricks);
                for (int y = 0; y <= 36; y++) Cell(x, y, z, 0);
                if (Math.Abs(x) <= 7 && Math.Abs(z) <= 7) Cell(x, 0, z, pad);
            }
        foreach (var (x, z) in new[] { (-15, -15), (15, -15), (-15, 15), (15, 15) }) for (int y = 0; y <= 2; y++) Cell(x, y, z, post);
        var c = At(0, 0, 0); return c.Center + M.Nrm(c.Center) * .5;
    }

    public static int RunFleetWorld(string name)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOFLEET a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        double h = 50000; while (h < 1e6 && Atmosphere.Outside(R + h).Bar > 1e-9) h += 5000; h += 20000;
        V3 up0 = M.Nrm(new V3(C.x, C.y, C.z)), side = M.Nrm(M.Cross(up0, Math.Abs(up0.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        bool site = false; for (int t = 0; t < 2000 && !site; t++) site = FleetSite(M.Rot(up0, M.Rot(side, up0, t * .7), t * .002));
        if (!site) { Console.WriteLine("DEMOFLEET no dry flat place for the field"); return 1; }
        int fbi = bi, ff = f, fx = x0, fy = y0, fz = z0;
        Vessels.Clear(); GasRooms.Reset(); LandingAutopilot.Pads.Clear(); P.on = false;
        // the ring station over it, as in the Earth launch world (G from Starship 1's pod flies the timed mission to it)
        V3 padUp = M.Nrm(At(FleetPads[0].x, 0, FleetPads[0].z).Center), nrm = M.Nrm(M.Cross(padUp, Math.Abs(padUp.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        double r2 = R + h, n2 = Math.Sqrt(PlanetBody.Mu / (r2 * r2 * r2)), ang = LaunchAutopilot.GuidedLead(r2) - n2 * EarthLead;
        V3 stUp = M.Rot(padUp, nrm, ang), fwd = M.Nrm(M.Cross(nrm, stUp));
        var station = BuildBigStation(stUp, fwd, h, out string why); if (station == null) { Console.WriteLine("DEMOFLEET " + why); return 1; }
        (bi, f, x0, y0, z0) = (fbi, ff, fx, fy, fz);
        // the field: levelled, concrete with a gravel edge, cleared above; the ten pads
        int stone = Id("stone"), bricks = Id("stone_bricks"), gravel = Id("gravel"), pad = Id("launch_pad");
        for (int x = -FleetHx; x <= FleetHx; x++) for (int z = -FleetHz; z <= FleetHz; z++)
            {
                for (int y = -12; y <= -2; y++) { int bk = Blk(bi, f, x0 + x, y0 + y, z0 + z); if (bk == 0 || bk == Water || LIQ[bk]) Cell(x, y, z, stone); }
                Cell(x, -1, z, Math.Abs(x) <= FleetHx - 8 && Math.Abs(z) <= FleetHz - 8 ? bricks : gravel);
                for (int y = 0; y <= 40; y++) Cell(x, y, z, 0);
            }
        foreach (var (px, pz) in FleetPads) for (int x = -7; x <= 7; x++) for (int z = -7; z <= 7; z++) Cell(px + x, 0, pz + z, pad);
        // the fleet: a Starship on each pad, no cargo
        double boost = EnvNum("CP_FLEETBOOST", FleetBoosterProp) * 1000, ship = EnvNum("CP_FLEETSHIP", FleetShipProp) * 1000; StarshipTanker = false;
        var fleet = new List<Vessel>();
        for (int k = 0; k < FleetPads.Length; k++)
        {
            var (px, pz) = FleetPads[k]; var b = At(px, 1, pz); var (ax, upg, az) = b.Axes();
            V3 ey = M.Nrm(upg), ex = M.Nrm(ax - ey * M.Dot(ax, ey)), ez = az - ey * M.Dot(az, ey); ez = M.Nrm(ez - ex * M.Dot(ez, ex));
            var v = BuildStarship(b.Center - (ex + ey + ez) * .5, ex, ey, ez, boost, ship, 0, out string rep);
            if (v == null) { Console.WriteLine($"DEMOFLEET Starship {k + 1}: {rep}"); return 1; }
            v.Name = $"Starship {k + 1}"; fleet.Add(v); if (k == 0) Console.WriteLine("DEMOFLEET each: " + rep);
        }
        // the player in Starship 1's pod; its pad the home pad
        var s1 = fleet[0]; var (sx, sy, sz) = StarshipPod;
        P.on = true; P.fly = false; P.space = false; P.ride = null; P.p = s1.ToWorld(sx + .5, sy + .1, sz + 1.5); C.f = s1.Ex; C.u = s1.Ey;
        Camera.CamUpdate(0); Pilot.Sit(s1, sx, sy, sz);
        var c1 = At(FleetPads[0].x, 0, FleetPads[0].z); LandingAutopilot.SetPad(c1.Center + M.Nrm(c1.Center) * .5);
        Console.WriteLine($"DEMOFLEET field at {OrbitPlan.Lat(padUp) * 180 / Math.PI:0.00}, {OrbitPlan.Lon(padUp) * 180 / Math.PI:0.00}; {fleet.Count} Starships, {fleet.Sum(v => v.Count)} blocks; delta-v {LaunchAutopilot.DvLeft(s1):0} m/s each");
        // the landing pads round the world: the nearest dry, flat place to each, a little further on when there is none
        foreach (var (pn, la, lo) in FleetSites)
        {
            V3? top = null; LandingSite.Spot spot = null;
            for (int t = 0; t < 12 && top == null; t++)
            {
                spot = LandingSite.Find((la + (t / 4) * 4 * (t % 2 == 0 ? 1 : -1)) * Math.PI / 180, (lo + (t % 4) * 5) * Math.PI / 180); if (!spot.Ok) continue;
                top = BuildLandingPad(spot.Top);
            }
            if (top is not { } tp) { Console.WriteLine($"DEMOFLEET no landing pad near {pn} ({la}, {lo}): {spot?.Why}"); continue; }
            LandingAutopilot.Pads.Add((pn, tp));
            Console.WriteLine($"DEMOFLEET landing pad {pn}: {OrbitPlan.Lat(tp) * 180 / Math.PI:0.00}, {OrbitPlan.Lon(tp) * 180 / Math.PI:0.00}, {tp.Len - R:0} m up, {spot.Biome}, {Math.Acos(Math.Clamp(M.Dot(M.Nrm(tp), padUp), -1, 1)) * R / 1000:0} km from the field");
        }
        WorldSave.SaveTo(folder, name);
        Console.WriteLine($"DEMOFLEET saved '{name}' in {folder}");
        return 0;
    }
}
