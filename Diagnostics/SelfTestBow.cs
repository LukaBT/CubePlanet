namespace CubePlanet;

public static partial class SelfTest
{
    // bow and arrows (draw, shoot, ammo, damage, stuck arrows picked up again) and the animals (shy ones flee, rabbits hop, ducks float,
    // drops min..max)
    static void BowAnimalTest()
    {
        int Item(string n) => GameAssets.ItemReg.Id(n);
        var reg = GameAssets.EntityReg;
        var animals = reg.All.Where(d => d.Behavior == "animal").Select(d => d.IdName).ToList();
        bool spawners = animals.All(a => GameAssets.ItemReg.All.Any(i => i.Behavior == "spawn_entity" && DefinitionFile.Str(i.Json, "properties.definition.entity") == "base:" + a));
        Check(animals.Count >= 5 && spawners && reg.Get("rabbit").Hop && reg.Get("goat").JumpHeight > 2, $"animals load, each with a spawner item ({string.Join(", ", animals)})");

        var (_, _, g0) = SpotInFront(24); int bi = BlockAccess.P2b(g0.X, g0.Y, g0.Z); int f = PF, x0 = PX + 40, y0 = PY + 40, z0 = PZ;
        var made = new List<Chunk>();
        for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                {
                    long k = ck(bi, f, (x0 >> 5) + dx, (y0 >> 5) + dy, (z0 >> 5) + dz);
                    if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = bi, face = f, cx = (x0 >> 5) + dx, cy = (y0 >> 5) + dy, cz = (z0 >> 5) + dz }; AddChunk(c); made.Add(c); }
                    ChunkGenerator.Ensure(c); c.built = true;
                }
        BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z);
        for (int y = -1; y <= 6; y++) for (int z = -12; z <= 12; z++) for (int x = -12; x <= 12; x++)
                    SetCell(bi, f, x0 + x, y0 + y, z0 + z, y == -1 || ((Math.Abs(x) == 12 || Math.Abs(z) == 12) && y <= 4) ? Stone : 0);
        V3 floor0 = At(0, 0, 0).Center - At(0, 0, 0).Center.Nrm() * .5, up = EntityPhysics.Up(floor0); var (a1, a2) = GridAx(floor0, up);
        double H(V3 p) => M.Dot(p - floor0, up);
        void Run(double secs) { for (double t = 0; t < secs; t += .05) Entities.Tick(.05); }
        bool keepOn = P.on; var keepP = P.p; var keepHot = PlayerInventory.Hotbar.Select(s => s?.Clone()).ToArray(); int keepSel = PlayerInventory.Selected;
        double kx = C.x, ky = C.y, kz = C.z; var kf = C.f;
        Entities.Clear(); Array.Clear(PlayerInventory.Hotbar); Array.Clear(PlayerInventory.Main);
        // the player stands 8 blocks behind the room's centre, looking along a1 (level)
        P.on = true; P.p = floor0 - a1 * 8; Entities.Player = Entities.Spawn("player", P.p);
        void Eye() { V3 e = P.p + up * PlayerPhysics.EYE; C.x = e.X; C.y = e.Y; C.z = e.Z; }
        Eye(); C.f = a1;
        PlayerInventory.Selected = 0; PlayerInventory.Hotbar[0] = new ItemStack(Item("bow"), 1); PlayerInventory.Hotbar[3] = new ItemStack(Item("arrow"), 3);

        // ---- drawing: hold for 1 s, release -> a full-speed arrow, one arrow used; a tap shoots nothing; half a draw is slower
        for (int i = 0; i < 20; i++) Bow.Update(.05, true);
        Bow.Update(.05, false);
        var a = Entities.All.FirstOrDefault(e => e.Def.IdName == "arrow");
        Check(a != null && Math.Abs(a.Vel.Len - 50) < 1 && PlayerInventory.Hotbar[3]?.Count == 2 && (long)a.Num("owner") == Entities.Player.Uid,
              $"a fully drawn bow shoots an arrow at {a?.Vel.Len ?? 0:0.0} blocks/s and uses one arrow ({PlayerInventory.Hotbar[3]?.Count} left)");
        Entities.Clear(); Entities.Player = Entities.Spawn("player", P.p);
        Bow.Update(.05, true); Bow.Update(.05, false);
        var half = Bow.Shoot(PlayerInventory.Hotbar[0], .5);
        Check(Entities.Count("arrow") == 1 && half != null && half.Vel.Len < 40 && half.Vel.Len > 20 && PlayerInventory.Hotbar[3]?.Count == 1,
              $"a tap shoots nothing; half a draw shoots at {half?.Vel.Len ?? 0:0.0} blocks/s, as (p^2 + 2p) / 3 of full speed");
        PlayerInventory.Hotbar[3] = null; Entities.Clear(); Entities.Player = Entities.Spawn("player", P.p);
        Check(Bow.Shoot(PlayerInventory.Hotbar[0], 1) == null && Entities.Count("arrow") == 0, "no arrows in the inventory: the bow does not shoot");

        // ---- an arrow kills a rabbit (3 health); boars killed drop 3..5 meat and 1..2 hide each
        PlayerInventory.Hotbar[3] = new ItemStack(Item("arrow"), 10);
        P.on = false; // a shy rabbit runs from a walking player: the player is in free camera mode for this shot
        var rabbit = Entities.Spawn("rabbit", floor0 - a1 * 4); rabbit.SetNum("ai_t", 99); rabbit.SetNum("walk", 0); // sitting still in the line of fire
        Run(.5);
        V3 eye = P.p + up * PlayerPhysics.EYE; C.f = M.Nrm(rabbit.Center - eye);
        Bow.Shoot(PlayerInventory.Hotbar[0], 1); C.f = a1;
        Run(1);
        P.on = true;
        Check(rabbit.Removed, $"a full-draw arrow kills a rabbit (health {rabbit.Num("health")})");
        Entities.Clear(); Entities.Player = Entities.Spawn("player", P.p);
        int meat = 0, hide = 0, boars = 0; bool inRange = true;
        for (int k = 0; k < 6; k++)
        {
            var boar = Entities.Spawn("boar", floor0 + a2 * 6 + a1 * (k - 2) * 2);
            for (int i = 0; i < 30 && !boar.Removed; i++) { boar.HurtT = 0; boar.Beh.Hurt(boar, 4, boar.Pos + a1); }
            Entities.Tick(.05); boars += boar.Removed ? 1 : 0;
            int m = Entities.All.Where(e => !e.Removed && e.Item?.Item == Item("raw_meat")).Sum(e => e.Item.Count), h = Entities.All.Where(e => !e.Removed && e.Item?.Item == Item("hide")).Sum(e => e.Item.Count);
            inRange &= m - meat >= 3 && m - meat <= 5 && h - hide >= 1 && h - hide <= 2; meat = m; hide = h;
        }
        Check(boars == 6 && inRange, $"6 boars killed drop 3..5 meat and 1..2 hide each ({meat} meat, {hide} hide)");
        Entities.Clear(); Entities.Player = Entities.Spawn("player", P.p);

        // ---- a stuck arrow is picked up again when the player walks by
        C.f = a2; int arrows0 = PlayerInventory.Hotbar[3].Count;
        var st = Bow.Shoot(PlayerInventory.Hotbar[0], 1); Run(1);
        bool stuck = st != null && st.Num("stuck") > 0 && !st.Removed;
        if (st != null) { P.p = st.Pos - up * M.Dot(st.Pos - floor0, up) - a2 * .5; Entities.Player.Pos = P.p; }
        Run(1);
        Check(stuck && st.Removed && PlayerInventory.Hotbar[3].Count == arrows0, $"an arrow stuck in the wall is picked up again (stuck {stuck}, arrows {arrows0 - 1} -> {PlayerInventory.Hotbar[3].Count})");
        P.p = floor0 - a1 * 8; Entities.Clear(); Entities.Player = Entities.Spawn("player", P.p);

        // ---- shy animals run from a player who comes close; rabbits move in hops; boars do not run
        var r2 = Entities.Spawn("rabbit", floor0 + a1 * 2); Run(.5);
        P.p = r2.Pos - a1 * 2.5; Entities.Player.Pos = P.p; double d0 = (r2.Pos - P.p).Len; bool hopped = false;
        for (int i = 0; i < 40; i++) { Entities.Tick(.05); hopped |= H(r2.Pos) > .15; }
        Check((r2.Pos - P.p).Len > d0 + 2 && hopped, $"a rabbit hops away from a player 2.5 blocks away ({d0:0.0} -> {(r2.Pos - P.p).Len:0.0} blocks)");
        var boar2 = Entities.Spawn("boar", P.p + a2 * 2); Run(.3); boar2.SetNum("ai_t", 99); boar2.SetNum("walk", 0); var b0 = boar2.Pos; Run(1);
        Check((boar2.Pos - b0).Len < .3, "a boar (no flee_radius) does not run from the player");
        Entities.Clear();

        // ---- ducks float on water
        for (int y = 0; y <= 2; y++) for (int z = 4; z <= 8; z++) for (int x = 4; x <= 8; x++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, Water, 8);
        var duck = Entities.Spawn("duck", At(6, 0, 6).Center); duck.SetNum("ai_t", 99); duck.SetNum("walk", 0);
        Run(5);
        Check(H(duck.Pos) > 2.2 && H(duck.Pos) < 3.4, $"a duck floats on the water's surface (feet at {H(duck.Pos):0.00}, water top 3)");
        for (int y = 0; y <= 2; y++) for (int z = 4; z <= 8; z++) for (int x = 4; x <= 8; x++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, 0);
        WaterSim.WAct.Clear(); WaterSim.wactQ.Clear();

        Entities.Clear(); P.on = keepOn; P.p = keepP; Array.Clear(PlayerInventory.Main); for (int i = 0; i < 10; i++) PlayerInventory.Hotbar[i] = keepHot[i]; PlayerInventory.Selected = keepSel;
        C.x = kx; C.y = ky; C.z = kz; C.f = kf; Bow.DrawT = 0;
        for (int y = -1; y <= 6; y++) for (int z = -12; z <= 12; z++) for (int x = -12; x <= 12; x++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, 0);
        foreach (var c in made) FreeChunk(c);
    }
}
