namespace CubePlanet;

public static partial class SelfTest
{
    static int FacingOf(int id, string f) { var ff = DEFS[id].State.Find("facing"); if (ff == null) return 0; int i = Array.IndexOf(ff.Values, f); return i < 0 ? 0 : (int)ff.With(0, i); }
    internal static void PutPart(Vessel v, int x, int y, int z, int id, string facing = null) => v.Set(x, y, z, id, facing == null ? 0 : FacingOf(id, facing), DEFS[id].State.Entity.Count > 0 ? new BlockEntity(default, id, DEFS[id].State) : null);

    /// <summary>A small car (VESSELS.md section 50) built from blocks: a hull-skin floor 5 x 5 over four wheels at its corners (4 m apart:
    /// its centre of mass 1.5 m up, it slides before it tips), the front two steering, the back two driven by their motors from a battery
    /// in the middle of the floor (copper cables to them), a helm. Its x to the right, y up, z back
    /// (it drives along -z).</summary>
    internal static Vessel BuildCar(string name)
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int skin = Id("hull_skin"), wheel = Id("wheel"), drive = Id("drive_wheel"), battery = Id("battery"), cable = Id("copper_cable"), helm = Id("helm");
        var v = new Vessel { Name = name, Asleep = false, Sas = false };
        for (int x = -2; x <= 2; x++) for (int z = 0; z <= 4; z++) PutPart(v, x, 1, z, z == 4 || x == 0 && z == 3 ? cable : x == 0 && z == 2 ? battery : skin);
        foreach (int x in new[] { -2, 2 }) { PutPart(v, x, 0, 0, wheel, "north"); PutPart(v, x, 0, 4, drive, "north"); }
        PutPart(v, 0, 2, 1, helm, "north");
        v.Entity(0, 1, 2)?.SetNum("energy", BatteryBehavior.Capacity);
        return v;
    }
    /// <summary>The jet of <see cref="BuildJet"/> on landing gear: a steering nose wheel and two main wheels (no motor: rolling free, with
    /// brakes) just behind its centre of mass, each on a strut a block below the fuselage or wing.</summary>
    internal static Vessel BuildJetOnWheels(string name)
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        var v = BuildJet(name); int skin = Id("hull_skin"), wheel = Id("wheel"), main = Id("drive_wheel");
        int zm = (int)Math.Ceiling(v.CoM.Z);
        PutPart(v, 0, -1, 0, skin); PutPart(v, 0, -2, 0, wheel, "north");
        foreach (int x in new[] { -2, 2 }) { if (v.Get(x, 0, zm) == 0) PutPart(v, x, 0, zm, skin); PutPart(v, x, -1, zm, skin); PutPart(v, x, -2, zm, main, "north"); } // (just behind the wing: a block there to hang them on)
        return v;
    }

    // VESSELS.md section 50: wheels, under the same rules as any vessel, on a planet of the game's own size (its gravity and air): a strip
    // of asphalt 1.5 km long laid a block over the open sea. Run last (Run): the world changes under it.
    static void WheelTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        bool dbg = Environment.GetEnvironmentVariable("WHEEL_DEBUG") != null;
        try
        {
            // ---- a site: open sea (no island) along 1.5 km of the face's x and 260 m across it
            int bi = -1, f = 0, x0 = 0, y0 = 0, z0 = 0; const int Len = 1500, Half = 12, Apron = 220, ApronHalf = 130; // (the strip, and a square at its start for the car to turn on)
            V3 dir0 = new(0, 1, 0), side = new(1, 0, 0);
            for (int t = 0; t < 3000 && bi < 0; t++)
            {
                V3 d = M.Rot(dir0, M.Rot(side, dir0, t * .7), t * .0005), g = d * (R + HMAX + 20); TerrainGen.Terrain(d.X, d.Y, d.Z, 8); if (TerrainGen.gH > -3 || TerrainGen.gI > 0) continue; /* (open sea) */
                int b = P2b(g.X, g.Y, g.Z); if (b < 0) continue; int ff = PF, xx = PX, zz = PZ; var B = bands[b];
                if (xx < 100 || zz < 200 || xx > B.fc * 32 - Len - 100 || zz > B.fc * 32 - 200) continue;
                double H(int x, int z) => Columns.ColsOf(B, ff, x >> 5, z >> 5).h[(x & 31) + 32 * (z & 31)];
                bool sea = true;
                for (int x = -60; x <= Len + 20 && sea; x += 8) for (int z = -Half - 8; z <= Half + 8 && sea; z += 8) sea = H(xx + x, zz + z) < -3;
                if (sea) { bi = b; f = ff; x0 = xx; z0 = zz; y0 = (int)Math.Round(R - B.inner); }
            }
            if (bi < 0) { Check(false, "wheels: an open sea 1.5 km long for the test strip"); return; }
            // the strip: asphalt in the layer a block over the sea (its top 2 m up), 25 m wide, 260 m wide for its first 250, written straight into its chunks
            int asphalt = Id("asphalt");
            for (int x = -30; x <= Len; x++)
                for (int z = x <= Apron ? -ApronHalf : -Half; z <= (x <= Apron ? ApronHalf : Half); z++)
                {
                    if (!Norm(bi, f, x0 + x, y0 + 1, z0 + z)) continue;
                    long k = ck(NB, NF, NX >> 5, NY >> 5, NZ >> 5); int ci = (NX & 31) + 32 * ((NZ & 31) + 32 * (NY & 31));
                    if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = NB, face = NF, cx = NX >> 5, cy = NY >> 5, cz = NZ >> 5 }; AddChunk(c); }
                    ChunkGenerator.Ensure(c); c.built = true; c.d[ci] = (ushort)asphalt; c.solid = c.empty = c.emp = false; c.ver++;
                }
            BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z);
            var (axg, upg, _) = At(0, 2, 0).Axes(); V3 up0 = M.Nrm(upg), along = M.Nrm(axg - up0 * M.Dot(axg, up0));
            double top = At(0, 2, 0).Center.Len - .5; // (the strip's top: its radius)
            V3 Top(int x) => At(x, 2, 0).Center - M.Nrm(At(x, 2, 0).Center) * .5;

            Vessel Place(Vessel v, int x, V3 refL)
            {   // facing along the strip (its front, -z, along the face's x), refL (local) on the strip's top x blocks along, 2 cm up
                V3 s = Top(x), u = M.Nrm(s); v.Ey = u; v.Ez = -M.Nrm(along - u * M.Dot(along, u)); v.Ex = M.Cross(v.Ey, v.Ez);
                v.Pos = s + u * .02 - v.DirToWorld(refL); v.Vel = new V3(); v.AngVel = new V3(); Vessels.Add(v); return v;
            }
            void Run(double secs, Action each = null) { for (double t = 0; t < secs - 1e-9; t += .1) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); each?.Invoke(); } }
            V3 U(Vessel v) => M.Nrm(v.ToWorld(v.CoM));
            V3 Fwd(Vessel v) { V3 u = U(v), fw = -v.Ez; return M.Nrm(fw - u * M.Dot(fw, u)); }
            double Ahead(Vessel v) => M.Dot(v.Vel, Fwd(v));
            double Weight(Vessel v) => v.Mass * PlanetBody.Gravity(v.ToWorld(v.CoM).Len);
            double Heading(Vessel v, V3 h0) { V3 h = Fwd(v); return Math.Atan2(M.Dot(M.Cross(h0, h), U(v)), M.Dot(h0, h)) * 180 / Math.PI; }
            VesselPhysics.Info Inf(Vessel v) => VesselPhysics.Get(v);
            int Hull(Vessel v) => VesselPhysics.Last.Contacts - Inf(v).Wheels.Count(w => w.Touch); // (corners touching besides its tyres)

            // ---- the car set down on its wheels: its springs take its weight, its body clear of the ground; it comes to rest and sleeps
            Vessels.Clear(); GasRooms.Reset();
            var car = Place(BuildCar("car"), 40, new V3(.5, 0, 2.5)); int cells = car.Count; double hullMax = 0;
            Run(2, () => hullMax = Math.Max(hullMax, Hull(car)));
            var wl = Inf(car).Wheels; double loads = wl.Sum(w => w.Load), comp = wl.Max(w => w.Compress), kSpring = wl[0].D.Load * VesselPart.G0 / (wl[0].D.Travel / 3);
            double clear = car.ToWorld(new V3(0, 1, 2)).Len - top;
            Check(wl.All(w => w.Touch) && Math.Abs(loads / Weight(car) - 1) < .03 && comp < wl[0].D.Travel && hullMax == 0 && clear > .7,
                  $"a {car.Mass / 1000:0.00} t car set down on its four wheels: they carry {loads / Weight(car) * 100:0.0}% of its weight, each spring in {wl.Min(w => w.Compress) * 100:0.0} to {comp * 100:0.0} cm (its weight over four, over the spring: {Weight(car) / 4 / kSpring * 100:0.0}), its floor {clear:0.00} m over the ground, nothing else touching");
            double tSleep = 0; while (!car.Asleep && tSleep < 10) { Run(.1); tSleep += .1; }
            Check(car.Asleep, $"standing, it settles and sleeps after {tSleep + 2:0.0} s");

            // ---- driving: its motors from its battery
            V3 h0 = Fwd(car); V3 p0 = car.ToWorld(car.CoM); car.Throttle = 1; double e0 = car.Entity(0, 1, 2).Num("energy"), rolled0 = car.Entity(-2, 0, 4).Num("angle2"), rolled = 0;
            double prevA = rolled0; Run(10, () => { double a = car.Entity(-2, 0, 4).Num("angle2"), da = a - prevA; if (da < -Math.PI) da += 2 * Math.PI; if (da > Math.PI) da -= 2 * Math.PI; rolled += da; prevA = a; });
            double v10 = Ahead(car), dist = M.Dot(car.ToWorld(car.CoM) - p0, h0), e1 = car.Entity(0, 1, 2).Num("energy"), powered = car.Entity(-2, 0, 4).Num("powered");
            var dw = Inf(car).Wheels.First(w => w.D.Power > 0).D; double fMax = 2 * dw.Torque / dw.Radius, vMax = fMax / car.Mass * 10;
            Check(!car.Asleep && v10 > 8 && v10 < vMax * 1.02 && Math.Abs(Heading(car, h0)) < 1 && powered > .99 && e1 < e0 && Math.Abs(-rolled * dw.Radius / dist - 1) < .05,
                  $"full throttle: its two driven wheels (each {dw.Torque:0} N m, {dw.Power:0} E/s) take it to {v10:0.0} m/s in 10 s ({vMax:0.0} at most for their torque), {dist:0} m straight on ({Math.Abs(Heading(car, h0)):0.00} degrees off), using {(e0 - e1):0} E of its battery; its wheels rolled {-rolled * dw.Radius:0} m round (backwards about their axles, +x: forwards along the ground)");

            // ---- steering: A held, its front wheels turn it left; the back ones (no steering) don't turn; no sharper than its tyres hold
            double latMax = 0, slipMax = 0; car.Roll = 1; double yawSign = 0; V3 vPrev = car.Vel; int st = 0;
            Run(4, () =>
            {
                V3 u = U(car), dv = (car.Vel - vPrev) * 10, vh = car.Vel - u * M.Dot(car.Vel, u); vPrev = car.Vel; // (its acceleration across the way it goes)
                double lat = vh.Len > 1 ? Math.Abs(M.Dot(dv, M.Cross(u, vh / vh.Len))) : 0, slip = 0; { V3 at = car.ToWorld(new V3(.5, .5, 4.5)) - car.ToWorld(car.CoM), va = car.Vel + M.Cross(car.AngVel, at); va -= u * M.Dot(va, u); if (va.Len > 1) slip = Math.Abs(Math.Asin(Math.Clamp(M.Dot(va / va.Len, car.Ex), -1, 1))) * 180 / Math.PI; } // (at its back axle: in front of it the car goes round the corner, not along itself)
                latMax = Math.Max(latMax, lat); slipMax = Math.Max(slipMax, slip); yawSign += M.Dot(car.AngVel, u);
                if (dbg && ++st % 2 == 0) Console.WriteLine($"  turn {st / 10.0:0.0} s: {vh.Len:0.0} m/s, yaw {M.Dot(car.AngVel, u) * 180 / Math.PI:0} deg/s, across {lat / 9.81:0.00} g, slip {slip:0.0}, steer {car.Entity(-2, 0, 0).Num("angle") * 180 / Math.PI:0.0} heading {Heading(car, h0):0} loads {string.Join(" ", Inf(car).Wheels.Select(w => $"({w.At.X:0},{w.At.Z:0}) {w.Load:0}{(w.Skid ? "s" : "")}{(w.Touch ? "" : "x")}"))} com {car.CoM.Z:0.0} m {car.Mass:0} g {PlanetBody.Gravity(car.ToWorld(car.CoM).Len):0.0}");
            });
            double aFL = car.Entity(-2, 0, 0).Num("angle"), aFR = car.Entity(2, 0, 0).Num("angle"), aB = car.Entity(-2, 0, 4).Num("angle"), turned = yawSign * .1 * 180 / Math.PI, upright = M.Dot(car.Ey, U(car));
            car.Roll = 0; Check(turned > 200, $"it answers the wheel: {turned / 4:0} degrees a second at {Ahead(car):0} m/s");
            Check(turned > 20 && yawSign > 0 && aFL * aFR > 0 && Math.Abs(aFL) > .01 && aB == 0 && latMax < 1.05 * dw.Grip * PlanetBody.Gravity(car.ToWorld(car.CoM).Len) && slipMax < 10 && upright > .97,
                  $"A held for 4 s: its front wheels turn {aFL * 180 / Math.PI:+0.0;-0.0} degrees (the back ones {aB:0}), it turns left {turned:0} degrees at up to {latMax / 9.81:0.00} g across its way, sliding at most {slipMax:0.0} degrees, staying upright ({Math.Acos(Math.Min(1, upright)) * 180 / Math.PI:0.0} degrees of lean)");

            { car.Throttle = 0; car.Brake = .6; while (Ahead(car) > 5) Run(.1); car.Brake = 0; car.Throttle = .25; car.Roll = -1; yawSign = 0; Run(3, () => yawSign += M.Dot(car.AngVel, U(car))); double slow = -yawSign / 30 * 180 / Math.PI; Check(slow > 30, $"and slowly ({Ahead(car):0.0} m/s): {slow:0} degrees a second the other way"); car.Roll = 0; car.Throttle = 1; Run(4); }

            // ---- brakes: straight again, throttle off, B: it stops as fast as its brakes (or its grip) can, and sleeps
            Run(3); car.Throttle = 0; car.Brake = 1; double vb = Ahead(car); V3 pb = car.ToWorld(car.CoM); V3 hb = Fwd(car); double tb = 0;
            while (Ahead(car) > .05 && tb < 15 && !car.Asleep) { Run(.1); tb += .1; }
            double db = M.Dot(car.ToWorld(car.CoM) - pb, hb), decel = vb * vb / (2 * Math.Max(db, 1e-3)), gNow = PlanetBody.Gravity(car.ToWorld(car.CoM).Len);
            double fb = 4 * Inf(car).Wheels[0].D.Brake / Inf(car).Wheels[0].D.Radius / car.Mass;
            car.Brake = 0; double ts = 0; while (!car.Asleep && ts < 10) { Run(.1); ts += .1; }
            Check(vb > 5 && decel > .8 * Math.Min(fb, dw.Grip * gNow) && decel < 1.1 * Math.Min(fb + .2, dw.Grip * gNow) && car.Asleep,
                  $"braking from {vb:0.0} m/s it stops in {db:0.0} m ({decel / gNow:0.00} g; its brakes give {fb / gNow:0.00} g, its tyres at most {dw.Grip:0.0}); stopped with the throttle at zero it holds and sleeps ({ts:0.0} s)");

            // ---- astern: the throttle past zero turns its motors backwards
            car.Throttle = -1; Run(4); double back = Ahead(car); car.Throttle = 0;
            Check(back < -3, $"the throttle past zero (astern): it backs at {-back:0.0} m/s after 4 s{(back < -3 ? "" : $" ({M.Dot(car.ToWorld(car.CoM) - Top(0), along):0} m on and {M.Dot(car.ToWorld(car.CoM) - Top(0), M.Cross(along, up0)):0} across)")}");
            Check(car.Count == cells && Vessels.All.Count == 1, $"nothing on the car broken ({car.Count} of {cells} blocks)");

            // ---- on another vessel: a stone deck parked (asleep: it doesn't give) 4 m over the strip; the car set down on it stands on its wheels
            {
                Vessels.Clear(); GasRooms.Reset(); int stone = Id("stone");
                var deck = new Vessel { Name = "deck", Asleep = true }; for (int x = 0; x < 10; x++) for (int z = 0; z < 10; z++) deck.Set(x, 0, z, stone);
                Place(deck, 700, new V3(5, -4, 5)); deck.Asleep = true; V3 dp = deck.Pos;
                var c2 = Place(BuildCar("car on a deck"), 700, new V3(.5, -5, 2.5)); double hm = 0, t2 = 0;
                Run(1.5, () => hm = Math.Max(hm, Hull(c2))); bool allOn = Inf(c2).Wheels.All(w => w.Touch); double ld = Inf(c2).Wheels.Sum(w => w.Load) / Weight(c2);
                while (!c2.Asleep && t2 < 10) { Run(.1); t2 += .1; }
                double over = c2.ToWorld(new V3(.5, 0, 2.5)).Len - top;
                Check(allOn && Math.Abs(ld - 1) < .03 && hm == 0 && c2.Asleep && Math.Abs(over - 5) < .2 && (deck.Pos - dp).Len < 1e-9 && deck.Asleep,
                      $"on another vessel's deck (parked) it stands on its four wheels too ({ld * 100:0.0}% of its weight on them, its wheels' bottoms {over - 5:+0.00;-0.00} m off the deck's top) and sleeps ({t2 + 1.5:0.0} s); the deck stays put");
            }

            // ---- the jet on its landing gear: full throttle down the strip, the stick back at 60 m/s: it lifts off and climbs, no tail strike
            Vessels.Clear(); GasRooms.Reset();
            var jet = BuildJetOnWheels("jet"); int jn = jet.Count; jet.Sas = true;
            Place(jet, 10, new V3(.5, -2, .5)); Run(2); int gearOn = Inf(jet).Wheels.Count(w => w.Touch);
            V3 js = jet.ToWorld(jet.CoM), jh = Fwd(jet); jet.Throttle = 1; double tj = 0, offAt = -1, offV = 0, offD = 0, strike = 0, rotV = 0; bool rotate = false;
            double Pitch(Vessel v) => Math.Asin(Math.Clamp(M.Dot(-v.Ez, U(v)), -1, 1)) * 180 / Math.PI;
            while (tj < 90)
            {
                Run(.1); tj += .1;
                bool anyOn = Inf(jet).Wheels.Any(w => w.Touch); strike = Math.Max(strike, Hull(jet));
                if (!rotate && Ahead(jet) > 60) { rotate = true; rotV = Ahead(jet); jet.Pitch = 1; }
                if (rotate && jet.Pitch != 0 && Pitch(jet) > 8) jet.Pitch = 0;
                if (dbg && (int)(tj * 10) % 20 == 0) Console.WriteLine($"  t {tj:0.0} v {Ahead(jet):0.0} pitch {Pitch(jet):+0.0} on {Inf(jet).Wheels.Count(w => w.Touch)} hull {Hull(jet)} alt {jet.ToWorld(jet.CoM).Len - top:0.0}");
                if (!anyOn && offAt < 0) { offAt = tj; offV = jet.Vel.Len; offD = M.Dot(jet.ToWorld(jet.CoM) - js, jh); }
                if (anyOn) offAt = -1;
                if (offAt > 0 && tj - offAt > 20) break;
            }
            double climbAlt = jet.ToWorld(jet.CoM).Len - top;
            Check(gearOn == 3 && offAt > 0 && offD < Len - 100 && offV > 40 && climbAlt > 60 && strike == 0 && jet.Count == jn,
                  $"the jet ({jet.Mass / 1000:0.00} t) on its three wheels, full throttle: the stick back at {rotV:0} m/s, it lifts off after {offD:0} m at {offV:0} m/s and 20 s later is {climbAlt:0} m up; no tail strike, nothing broken");
        }
        finally
        {
            Pilot.V = null; Vessels.Clear(); GasRooms.Reset();
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null;
            TestWorld(); // (the self-test's world back)
        }
    }
}
