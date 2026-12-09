namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 23: animals aboard, brought by the player. On a ring spinning at 1 g with a floor of grass, a sheep's spawner used
    // on the floor puts a sheep aboard (riding: its place in the ring's grid), not a wild one; it stands on the floor, walks round the ring
    // with it, and hungry it grazes the ring's grass (grass -> dirt). On the planet, a sheep put on a landed vessel's deck boards it and goes
    // where the vessel goes.
    static void AnimalsAboardTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        bool onWas = P.on, flyWas = P.fly, coreWas = P.core; V3 pWas = P.p; double cx0 = C.x, cy0 = C.y, cz0 = C.z; V3 cf0 = C.f, cu0 = C.u;
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = p => p * (-gm / Math.Pow(p.Len, 3)); VesselPhysics.MuOverride = gm;
        var made = new List<Entity>();
        try
        {
            Vessels.Clear(); P.on = false; // (no player near: a sheep would run from one)
            const int T = 14, Wd = 9; var rb = new RingBand(60, T, Wd); int N = rb.N, RX = Vessel.RX;
            var v = new Vessel { Name = "Pasture Ring", Asleep = false, Sas = false, Ring = rb };
            v.Ey = M.Nrm(face); v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = face;
            int wall = Id("tank_wall"), grass = Id("grass");
            for (int i = 0; i < N; i++) for (int k = 0; k < Wd; k++) { v.Set(RX + i, 0, k, wall); v.Set(RX + i, 1, k, grass); }
            Vessels.Add(v); v.Vel = along * Math.Sqrt(gm / v.ToWorld(v.CoM).Len);
            v.AngVel = v.Ez * Math.Sqrt(9.81 / 58.5); // 1 g on the grass
            int Grass() { int n = 0; foreach (var c in v.Cells()) if (c.id == grass) n++; return n; }
            int grass0 = Grass();
            // the spawner, used on the grass's top face (looking down at it)
            int X = RX + 50; const int Z = 4;
            V3 top = v.ToWorld(v.Point(X + .5, 2, Z + .5)), down = v.DirToWorld(v.CellDir(X, 1, Z, new V3(0, -1, 0)));
            V3 eye = top - down * 1.5; C.x = eye.X; C.y = eye.Y; C.z = eye.Z; C.f = down;
            var held = new ItemStack(GameAssets.ItemReg.Id("sheep_spawner"), 1);
            bool spawned = Entities.SpawnOnVessel(held, v, X, 1, Z, top);
            var sheep = Entities.All.LastOrDefault(e => e.Def.IdName == "sheep" && !e.Removed); if (sheep != null) made.Add(sheep);
            void Run(double secs) { for (double t = 0; t < secs; t += .05) { VesselPhysics.Tick(.05); Entities.Tick(.05); } }
            Run(3);
            double Layer() => v.GridCoords(sheep.LPos, true).Y; // its feet's layer in the band (the grass's top: 2)
            Check(spawned && sheep != null && sheep.Ride == v && sheep.Num("natural") <= 0 && sheep.OnGround && Math.Abs(Layer() - 2) < .05,
                  $"a sheep's spawner used on a spinning ring's grass puts a sheep aboard ({(sheep?.Ride == v ? "riding the ring" : "NOT aboard")}, not a wild one): after 3 s it stands on the grass (its feet at layer {(sheep == null ? 0 : Layer()):0.00}, on the ground {sheep?.OnGround})");
            if (sheep == null) return;
            // it walks round the ring with it
            V3 g0 = v.GridCoords(sheep.LPos, true), l0 = sheep.LPos;
            sheep.SetNum("walk", 1); sheep.SetNum("ai_t", 60); sheep.SetNum("explore", 0); sheep.Look = v.DirToWorld(v.CellDir(X, 2, Z, new V3(1, 0, 0))); sheep.LLook = v.CellDir(X, 2, Z, new V3(1, 0, 0)); // (aboard its facing is kept in the ring's grid)
            sheep.SetNum("food", sheep.Def.Needs.FoodCap); sheep.SetNum("water", sheep.Def.Needs.WaterCap);
            Run(8);
            V3 g1 = v.GridCoords(sheep.LPos, true); double walked = (sheep.LPos - l0).Len; // (in the ring's frame: along its floor)
            Check(sheep.Ride == v && walked > 3 && Math.Abs(g1.Y - 2) < .05,
                  $"it walks round the ring on its grass: {walked:0.0} m in 8 s, its feet still at layer {g1.Y:0.00}, aboard {sheep.Ride == v}");
            // hungry, it grazes the ring's grass
            sheep.SetNum("food", sheep.Def.Needs.FoodCap * .1); double food0 = sheep.Num("food");
            Run(40);
            int eaten = grass0 - Grass();
            Check(eaten > 0 && sheep.Num("food") > food0 && sheep.Ride == v,
                  $"hungry, it grazes the ring's grass: {eaten} blocks eaten (grass -> dirt), its food {food0:0.00} -> {sheep.Num("food"):0.00} kg, still aboard");

            // ---- on the planet: a sheep put on a landed vessel's deck boards it and goes with it
            Vessels.Clear(); VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null;
            C.x = cx0; C.y = cy0; C.z = cz0; C.f = cf0; C.u = cu0; // (the spot in front of the camera: back on the planet)
            var (upw, _, gnd) = SpotInFront(20); int bi = BlockAccess.P2b(gnd.X, gnd.Y, gnd.Z); int f = PF, x0 = PX, y0 = PY + 30, z0 = PZ;
            for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                    {
                        long kk = ck(bi, f, (x0 >> 5) + dx, (y0 >> 5) + dy, (z0 >> 5) + dz);
                        if (!chunks.TryGetValue(kk, out var ch)) { ch = new Chunk { key = kk, band = bi, face = f, cx = (x0 >> 5) + dx, cy = (y0 >> 5) + dy, cz = (z0 >> 5) + dz }; AddChunk(ch); }
                        ChunkGenerator.Ensure(ch); ch.built = true;
                    }
            int stone = Id("stone");
            for (int y = -1; y <= 10; y++) for (int z = -8; z <= 8; z++) for (int x = -8; x <= 8; x++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, y == -1 ? stone : 0);
            var bp = new BlockPos(false, bi, f, x0, y0, z0); var (ax, upg, az) = bp.Axes();
            V3 ey = M.Nrm(upg), ex = M.Nrm(ax - ey * M.Dot(ax, ey)), ez = M.Cross(ex, ey);
            var deck = new Vessel { Name = "Landed Deck", Asleep = true, Sas = false }; deck.Ex = ex; deck.Ey = ey; deck.Ez = ez;
            for (int x = 0; x <= 6; x++) for (int z = 0; z <= 6; z++) deck.Set(x, 0, z, stone);
            deck.Pos = bp.Center - ey * .5 - ex * 3.5 - ez * 3.5; Vessels.Add(deck); // its deck on the ground, 7 x 7
            var s2 = Entities.Spawn("sheep", deck.ToWorld(new V3(3.5, 1.3, 3.5))); made.Add(s2);
            for (double t = 0; t < 2; t += .05) Entities.Tick(.05);
            bool boarded = s2.Ride == deck;
            V3 before = s2.Pos; deck.Pos += ey * 10; EntityRiding.Sync(s2); // the vessel lifted 10 m (it took off)
            for (double t = 0; t < 1; t += .05) Entities.Tick(.05);
            double rose = M.Dot(s2.Pos - before, ey);
            Check(boarded && s2.Ride == deck && rose > 9.5,
                  $"on the planet a sheep put on a landed vessel's deck boards it ({(boarded ? "aboard" : "NOT aboard")}) and goes with it: the vessel 10 m up, the sheep {rose:0.00} m up, still aboard {s2.Ride == deck}");
        }
        finally
        {
            foreach (var e in made) e.Removed = true;
            Vessels.Clear(); P.ride = null; P.on = onWas; P.fly = flyWas; P.core = coreWas; P.p = pWas; C.x = cx0; C.y = cy0; C.z = cz0; C.f = cf0; C.u = cu0;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
}
