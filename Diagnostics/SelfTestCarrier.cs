namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// A carrier (VESSELS.md section 56), from blocks as any vessel: a hull of Hull Skin 20 m wide, 8 m deep and 100 m long (x -10 to 9, y 0 to
    /// 7, z 0 to 99; its bow at z 0, its front -z), stone on its floor for ballast (it floats about 2.3 m deep), four gas turbines between
    /// methane tanks at its stern feeding a row of batteries set in its stern wall (airtight: a cable through the hull would let the sea in),
    /// a propeller behind each of eight of them under the water, three rudders behind each propeller (two were not enough to turn 5,000 t),
    /// a helm on deck at its bow, a pad of launch pad blocks in its deck (7 x 7 round x 6, z 60), a catapult along its deck (x -6, z 20 to 90,
    /// pushing toward its bow) wired under the deck to its batteries, and three arresting wires across its stern (x -4 to 4, z 80, 84, 88).
    /// </summary>
    /// <summary>A lander: one stage of three hydrogen engines (a cross's middle and two arms, the other arms and the corners reaction
    /// wheels: a flat foot), 27 tanks over them, and a pod with two reaction wheels on top; its cell (0, 0, 0) at pos, its grid along ex,
    /// ey, ez; tanks full, falling (awake).</summary>
    internal static Vessel BuildHopper(string name, V3 pos, V3 ex, V3 ey, V3 ez)
    {
        var v = new Vessel { Name = name, Sas = true, Asleep = false, Ex = ex, Ey = ey, Ez = ez, Pos = pos };
        void P(int x, int y, int z, string n, string facing = null)
        {
            int id = GameAssets.BlockReg.Id(n); var d = DEFS[id]; var ff = d.State.Find("facing"); int i = ff == null || facing == null ? -1 : Array.IndexOf(ff.Values, facing);
            v.Set(x, y, z, id, i < 0 ? 0 : (int)ff.With(0, i), d.State.Entity.Count > 0 ? new BlockEntity(default, id, d.State) : null);
        }
        foreach (var (x, z) in new[] { (0, 0), (1, 0), (-1, 0) }) P(x, 0, z, "rocket_engine", "down");
        foreach (var (x, z) in new[] { (0, 1), (0, -1), (1, 1), (-1, 1), (1, -1), (-1, -1) }) P(x, 0, z, "reaction_wheel");
        for (int y = 1; y <= 3; y++) for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++)
                    P(x, y, z, (x == 0 && z == 0) || (y == 2 && Math.Abs(x) + Math.Abs(z) == 1) ? "liquid_oxygen_tank" : "liquid_hydrogen_tank");
        P(0, 4, 0, "command_pod"); P(1, 4, 0, "reaction_wheel"); P(-1, 4, 0, "reaction_wheel");
        Vessels.Add(v); return v;
    }

    internal static Vessel BuildCarrier(string name)
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int skin = Id("hull_skin"), stone = Id("stone"), turbine = Id("gas_turbine"), tank = Id("liquid_methane_tank"), cable = Id("copper_cable"), battery = Id("battery"),
            prop = Id("propeller"), rudder = Id("rudder"), helm = Id("helm"), pad = Id("launch_pad"), catapult = Id("catapult"), wire = Id("arresting_wire");
        var v = new Vessel { Name = name, Asleep = false, Sas = true };
        for (int x = -10; x <= 9; x++) for (int y = 0; y <= 7; y++) for (int z = 0; z <= 99; z++)
                    if (x == -10 || x == 9 || y == 0 || y == 7 || z == 0 || z == 99) PutPart(v, x, y, z, y == 7 && Math.Abs(x - 6) <= 3 && Math.Abs(z - 60) <= 3 ? pad : skin);
        // the catapult in the deck, wired underneath to the batteries' row at the stern; the arresting wires across the stern
        for (int z = 20; z <= 90; z++) PutPart(v, -6, 7, z, catapult, "north");
        for (int z = 20; z <= 98; z++) PutPart(v, -6, 6, z, cable);
        for (int y = 2; y <= 5; y++) PutPart(v, -6, y, 98, cable);
        foreach (int z in new[] { 80, 84, 88 }) for (int x = -4; x <= 4; x++) PutPart(v, x, 7, z, wire);
        // the machinery at the stern: batteries in the wall (a propeller behind each even one), cables along inside, four turbines between tanks
        for (int x = -9; x <= 8; x++) { PutPart(v, x, 1, 99, battery); v.Entity(x, 1, 99)?.SetNum("energy", BatteryBehavior.Capacity); PutPart(v, x, 1, 98, cable); }
        foreach (int x in new[] { -6, -2, 2, 6 })
        {
            PutPart(v, x, 1, 96, turbine, "north"); PutPart(v, x, 1, 97, cable);
            foreach (int t in new[] { x - 1, x + 1 }) { PutPart(v, t, 1, 96, tank); v.Entity(t, 1, 96)?.SetNum("fill", DEFS[tank].Vessel.Tank.Capacity); }
        }
        for (int x = -8; x <= 6; x += 2) PutPart(v, x, 1, 100, prop, "south"); // (its north face astern: it pushes the ship ahead)
        for (int x = -8; x <= 6; x += 2) for (int y = 0; y <= 2; y++) PutPart(v, x, y, 101, rudder, "east"); // (a ship needs rudder: some 2 % of its side under water)
        PutPart(v, 0, 8, 6, helm, "north");
        // its ballast: stone over the floor ahead of the machinery
        for (int x = -9; x <= 8; x++) for (int z = 1; z <= 94; z++) PutPart(v, x, 1, z, stone);
        return v;
    }

    // VESSELS.md section 56: a carrier on a planet of the game's own size, in its sea.
    static void CarrierTest()
    {
        bool dbg = Environment.GetEnvironmentVariable("CARRIER_DEBUG") != null;
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        try
        {
            // ---- a site: open sea over 20 m deep for 600 m along the face's x and 300 m across it
            int bi = -1, f = 0, x0 = 0, y0 = 0, z0 = 0;
            V3 dir0 = new(0, 1, 0), side = new(1, 0, 0);
            for (int t = 0; t < 6000 && bi < 0; t++)
            {
                V3 d = M.Rot(dir0, M.Rot(side, dir0, t * .7), t * .0007 + .05), g = d * (R + HMAX + 20); TerrainGen.Terrain(d.X, d.Y, d.Z, 8); if (TerrainGen.gH > -3 || TerrainGen.gI > 0) continue; /* (open sea) */
                int b = P2b(g.X, g.Y, g.Z); if (b < 0) continue; int ff = PF, xx = PX, zz = PZ; var B = bands[b];
                if (xx < 400 || zz < 400 || xx > B.fc * 32 - 800 || zz > B.fc * 32 - 400) continue;
                double H(int x, int z) => Columns.ColsOf(B, ff, x >> 5, z >> 5).h[(x & 31) + 32 * (z & 31)];
                bool sea = true;
                for (int x = -150; x <= 500 && sea; x += 10) for (int z = -150; z <= 150 && sea; z += 10) sea = H(xx + x, zz + z) < -20 && Columns.ColsOf(B, ff, (xx + x) >> 5, (zz + z) >> 5).ice[((xx + x) & 31) + 32 * ((zz + z) & 31)] == 0; // (and not frozen: it begins to look at the pole)
                if (!sea) continue;
                // (open water, not sea ice: the train test's sea was frozen over, and a ship sat on it)
                V3 cc = new BlockPos(false, b, ff, xx, (int)Math.Round(R - B.inner), zz).Center;
                if (!Buoyancy.Probe(cc, cc.Len + 20, cc.Len - 20, out double sf, out _)) continue;
                V3 above = M.Nrm(cc) * (sf + .5); if (GetAt(above.X, above.Y, above.Z) != 0) continue;
                bi = b; f = ff; x0 = xx; z0 = zz; y0 = (int)Math.Round(R - B.inner);
            }
            if (bi < 0) { Check(false, "carrier: an open sea over 20 m deep, not frozen"); return; }
            BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z);
            V3 c0 = At(0, 0, 0).Center, up0 = M.Nrm(c0);
            if (!Buoyancy.Probe(c0, c0.Len + 20, c0.Len - 20, out double surf, out int liq)) { Check(false, "carrier: the sea's surface"); return; }
            double rho = LiquidDensity[liq];
            var (axg, _, _) = At(0, 0, 0).Axes(); V3 along = M.Nrm(axg - up0 * M.Dot(axg, up0));
            Vessel Place(Vessel v, V3 refL, double under)
            {   // its front (-z) along the face's x, refL (local) under m under the surface
                v.Ey = up0; v.Ez = -along; v.Ex = M.Cross(v.Ey, v.Ez);
                v.Pos = up0 * (surf - under) - v.DirToWorld(refL); v.Vel = new V3(); v.AngVel = new V3(); Vessels.Add(v); return v;
            }
            void Run(double secs, Action each = null) { for (double t = 0; t < secs - 1e-9; t += .1) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); each?.Invoke(); } }
            V3 U(Vessel v) => M.Nrm(v.ToWorld(v.CoM));
            V3 Fwd(Vessel v) { V3 u = U(v), fw = -v.Ez; return M.Nrm(fw - u * M.Dot(fw, u)); }
            double Nose(Vessel v) => Math.Asin(Math.Clamp(M.Dot(-v.Ez, U(v)), -1, 1)) * 180 / Math.PI; // (its nose above the horizon, degrees)
            double Ahead(Vessel v) => M.Dot(v.Vel, Fwd(v));
            double Tilt(Vessel v) => Math.Acos(Math.Clamp(M.Dot(v.Ey, U(v)), -1, 1)) * 180 / Math.PI;
            double Draft(Vessel v) => surf - v.ToWorld(new V3(0, 0, 50)).Len; // (its keel's depth under the surface)
            double Heading(Vessel v, V3 h0) { V3 h = Fwd(v); return Math.Atan2(M.Dot(M.Cross(h0, h), U(v)), M.Dot(h0, h)) * 180 / Math.PI; }
            void Log(Vessel v, string what) { if (dbg) Console.WriteLine($"  {what}: draft {Draft(v):0.00} m, tilt {Tilt(v):0.0}, ahead {Ahead(v):0.00} m/s, asleep {v.Asleep}, held {v.Hydro?.Held:0.000}"); }

            // ---- afloat: level, as deep as its weight needs
            Vessels.Clear(); GasRooms.Reset();
            var ship = Place(BuildCarrier("carrier"), new V3(0, 0, 50), 2.3); int cells = ship.Count; double want = ship.Mass / (rho * 20 * 100);
            double ts = 0; while (!ship.Asleep && ts < 60) { Run(1); ts += 1; } Log(ship, "afloat");
            Check(ship.Asleep && Math.Abs(Draft(ship) - want) < .15 && Tilt(ship) < 1,
                  $"a carrier of {cells} blocks ({ship.Mass / 1e6:0.00} kt; 100 x 20 m, 8 m deep) floats level ({Tilt(ship):0.0} degrees) {Draft(ship):0.00} m deep (its weight over its water: {want:0.00}), and settles ({ts:0} s)");

            // ---- a car parked on its deck, and the helm's throttle up: it sails on its turbines, the car carried along
            var car = BuildCar("car on deck"); car.Ey = ship.Ey; car.Ez = ship.Ez; car.Ex = ship.Ex; car.Pos = ship.ToWorld(new V3(5.5, 8.02, 30)) - car.DirToWorld(new V3(.5, 0, 2.5)); Vessels.Add(car); // (clear of the catapult's run)
            Run(3); car.Asleep = true; car.Vel = ship.Vel; car.AngVel = new V3(); V3 carL0 = ship.ToLocal(car.ToWorld(car.CoM)); // (asleep, as in a world just loaded: the carrier stood still against it as against a wall)
            double e0 = Enumerable.Range(-9, 18).Sum(x => ship.Entity(x, 1, 99)?.Num("energy") ?? 0), burned0 = new[] { -6, -2, 2, 6 }.Sum(x => ship.Entity(x, 1, 96)?.Num("burned") ?? 0);
            ship.Throttle = 1; double v60 = 0; Run(120, () => { if (dbg && (int)(Ahead(ship) * 100) % 50 == 0) { } }); v60 = Ahead(ship); Run(30); double v90 = Ahead(ship); Log(ship, "sailing");
            double burned = new[] { -6, -2, 2, 6 }.Sum(x => ship.Entity(x, 1, 96)?.Num("burned") ?? 0) - burned0, e1 = Enumerable.Range(-9, 18).Sum(x => ship.Entity(x, 1, 99)?.Num("energy") ?? 0);
            double carMoved = (ship.ToLocal(car.ToWorld(car.CoM)) - carL0).Len;
            Check(v90 > 1 && Math.Abs(v90 - v60) < .1 && burned > 0 && e1 > .5 * e0 && carMoved < .5,
                  $"at full throttle its eight propellers take it to {v90:0.0} m/s ({v60:0.00} after two minutes, {v90:0.00} after two and a half: its blunt hull's drag), its turbines burning {burned:0.0} kg of methane to keep its batteries charged ({e1 / e0 * 100:0}%); the car on its deck stays where it was parked ({carMoved * 100:0} cm)");

            // ---- its rudders turn it
            V3 h0 = Fwd(ship); ship.Roll = 1; Run(40); double turned = Heading(ship, h0); ship.Roll = 0; Log(ship, "turning");
            carMoved = (ship.ToLocal(car.ToWorld(car.CoM)) - carL0).Len;
            Check(turned > 10 && Tilt(ship) < 3 && carMoved < 1,
                  $"its rudders turn it {turned:0} degrees in 40 s (heeling {Tilt(ship):0.0} degrees), the car still where it was parked ({carMoved * 100:0} cm)");

            // ---- launched: a jet (its tail hook up) on the catapult, the carrier sailing straight: full throttle, it is flung off the bow at
            //      flying speed and climbs (the stick back as it leaves the catapult)
            ship.Roll = 0; Run(20); V3 hs = Fwd(ship);
            var jet = BuildJetOnWheels("jet"); PutPart(jet, 0, -1, 11, GameAssets.BlockReg.Id("tail_hook"), "down"); jet.Sas = true;
            jet.Ey = ship.Ey; jet.Ez = ship.Ez; jet.Ex = ship.Ex; jet.Pos = ship.ToWorld(new V3(-5.5, 8.03, 80.5)) - jet.DirToWorld(new V3(.5, -2, .5)); jet.Vel = ship.Vel; jet.AngVel = ship.AngVel; Vessels.Add(jet);
            V3 pA = ship.Vel * ship.Mass; Run(4); V3 pRate = (ship.Vel * ship.Mass - pA) / 4; double charged = Enumerable.Range(20, 71).Sum(z => ship.Entity(-6, 7, z)?.Num("charge") ?? 0);
            V3 shipP0 = ship.Vel * ship.Mass, jetP = new V3(), jetV0 = ship.Vel; double deckTop = ship.ToWorld(new V3(0, 8, 50)).Len, recoil = 0, tl = 0, offDeck = -1, vOff = 0, top = 0; bool rotated = false;
            jet.Throttle = 1;
            while (tl < 25)
            {
                Run(.1); tl += .1; V3 rel = jet.Vel - ship.Vel; double relAhead = M.Dot(rel, Fwd(ship));
                if (!rotated && relAhead > 55) { rotated = true; jet.Pitch = 1; }
                if (rotated && jet.Pitch != 0 && Nose(jet) > 8) jet.Pitch = 0;
                double localZ = ship.ToLocal(jet.ToWorld(jet.CoM)).Z;
                if (offDeck < 0 && localZ < 0) { offDeck = tl; vOff = jet.Vel.Len; jetP = (jet.Vel - jetV0) * jet.Mass; recoil = M.Dot(ship.Vel * ship.Mass - shipP0 - pRate * tl, hs); }
                top = Math.Max(top, jet.ToWorld(jet.CoM).Len - deckTop);
                if (dbg && Math.Abs(tl * 10 % 5) < 1e-6) Console.WriteLine($"  launch {tl:0.0} s: {relAhead:0.0} m/s over the deck, its nose {Nose(jet):0.0} degrees up, {jet.ToWorld(jet.CoM).Len - deckTop:0.0} m over it");
            }
            double used = Enumerable.Range(20, 71).Sum(z => ship.Entity(-6, 7, z)?.Num("pushed") ?? 0);
            Check(offDeck > 0 && offDeck < 4 && vOff > 60 && top > 30 && used > 0 && Vessels.All.Contains(jet) && recoil < -.6 * M.Dot(jetP, hs),
                  $"a {jet.Mass / 1000:0.00} t jet on the carrier's catapult ({charged:0} E kept in it), full throttle: off the bow {offDeck:0.0} s later at {vOff:0} m/s (it needs 73 to fly), {top:0} m over the deck 25 s on; the catapult spent {used:0} E ({used * WaterMachines.JoulesPerE / 1e6:0.0} MJ) and the carrier took its push back ({-recoil / 1000:0} kN s astern, past its own speeding up; the jet took {M.Dot(jetP, hs) / 1000:0} ahead, its engine some of it)");
            Vessels.Remove(jet);

            // ---- caught: a jet rolling onto the deck at 45 m/s, its hook down over the wires: it stops on the deck, within the run-out
            var lj = BuildJetOnWheels("landing jet"); PutPart(lj, 0, -1, 11, GameAssets.BlockReg.Id("tail_hook"), "down"); lj.Sas = true; lj.HookDown = true;
            lj.Ey = ship.Ey; lj.Ez = ship.Ez; lj.Ex = ship.Ex; lj.Pos = ship.ToWorld(new V3(.5, 8.03, 76)) - lj.DirToWorld(new V3(.5, -2, .5)); Vessels.Add(lj);
            lj.Vel = ship.Vel + Fwd(ship) * 45; lj.AngVel = ship.AngVel; lj.Throttle = 0; double tc = 0, zCaught = double.NaN, gMax = 0; V3 vPrev = lj.Vel - ship.Vel; bool wasCaught = false;
            while (tc < 15)
            {
                Run(.1); tc += .1; V3 rel = lj.Vel - ship.Vel; gMax = Math.Max(gMax, (rel - vPrev).Len / .1 / 9.81); vPrev = rel;
                if (Carriers.Caught(lj) && !wasCaught) { wasCaught = true; zCaught = ship.ToLocal(lj.ToWorld(lj.CoM)).Z; }
                if (dbg && Math.Abs(tc * 10 % 5) < 1e-6) Console.WriteLine($"  landing {tc:0.0} s: rel {rel.Len:0.0} m/s, deck z {ship.ToLocal(lj.ToWorld(lj.CoM)).Z:0}, {Carriers.HookText(lj)}");
                if (wasCaught && rel.Len < .3) break;
            }
            double zStop = ship.ToLocal(lj.ToWorld(lj.CoM)).Z, onDeck = lj.ToWorld(lj.CoM).Len - deckTop;
            Check(wasCaught && (lj.Vel - ship.Vel).Len < .5 && zStop > 0 && zCaught - zStop < 62 && gMax < 4.5 && onDeck > 0 && onDeck < 4,
                  $"a jet rolling onto the deck at 45 m/s, its hook down: a wire catches it and it stops {zCaught - zStop:0} m on ({Carriers.HookText(lj).ToLowerInvariant()}; at most {gMax:0.0} g), still on the deck {zStop:0} m from the bow");
            Vessels.Remove(lj);

            // ---- a lander falling onto the carrier's pad as it sails: 1.5 km up, 150 m astern of it, 90 m/s down and 10 faster than it; the landing autopilot
            //      follows the pad (where it will be, then its velocity in the landing burn) and sets it down on the pad's middle; it rides on
            V3 padL = LandingAutopilot.PadOn(ship) ?? new V3(); V3 padW = ship.ToWorld(padL), pu = U(ship), fw = Fwd(ship);
            var hop = BuildHopper("lander", padW + pu * 1500 - fw * 150 - ship.DirToWorld(new V3(.5, 0, .5)), ship.Ex, ship.Ey, ship.Ez);
            hop.Vel = ship.Vel - pu * 90 + fw * 10; double hm = hop.Mass; // (coming in on a path near the pad, as the way down from orbit leaves it)
            bool begun = LandingAutopilot.StartOnShip(hop, ship, out string lwhy); double tland = 0;
            double vTouch = 0; while (tland < 200 && LandingAutopilot.V != null) { vTouch = (hop.Vel - Vessels.PointVel(ship, hop.ToWorld(hop.CoM))).Len; Run(.1); tland += .1; }
            bool down = LandingAutopilot.Phase == LandingAutopilot.Landed; string touch = LandingAutopilot.Log.LastOrDefault(l => l.Contains("touched")) ?? LandingAutopilot.Log.LastOrDefault() ?? lwhy;
            if (!down || dbg) foreach (var l in LandingAutopilot.Log) Console.WriteLine("  LANDING " + l);
            Run(10); V3 onPad0 = ship.ToLocal(hop.ToWorld(hop.CoM)); Run(30); V3 onPad1 = ship.ToLocal(hop.ToWorld(hop.CoM));
            V3 foot = ship.ToLocal(hop.ToWorld(new V3(.5, 0, .5))); double offMid = Math.Sqrt((foot.X - padL.X) * (foot.X - padL.X) + (foot.Z - padL.Z) * (foot.Z - padL.Z));
            double hopTilt = Math.Acos(Math.Clamp(M.Dot(hop.Ey, ship.Ey), -1, 1)) * 180 / Math.PI;
            Check(begun && down && offMid < 2 && hopTilt < 5 && vTouch < 3.5 && (onPad1 - onPad0).Len < .3 && Math.Abs(foot.Y - padL.Y) < .3 && Ahead(ship) > 1,
                  $"a {hm / 1000:0.0} t lander falling 1.5 km onto the sailing carrier ({Ahead(ship):0.0} m/s), from 150 m astern: the landing autopilot follows its pad ({touch.Trim()}; {vTouch:0.0} m/s against the deck the step before); it stands {offMid:0.0} m from the pad's middle, tipped {hopTilt:0.0} degrees, and rides on with it (moved {(onPad1 - onPad0).Len * 100:0} cm on the deck in 30 s)");
        }
        finally
        {
            LandingAutopilot.Abort(); Pilot.V = null; Vessels.Clear(); GasRooms.Reset();
            TestWorld(); // (the self-test's world back)
        }
    }
}
