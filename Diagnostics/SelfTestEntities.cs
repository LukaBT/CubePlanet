namespace CubePlanet;

public static partial class SelfTest
{
    // entities: definitions, item drops from broken blocks (and chest contents), falling / resting / floating, merging into stacks, pickup,
    // despawning, freezing in unloaded land, arrows (hit an animal, stick in a wall), an animal walking, saving and reloading every entity
    static void EntityTest()
    {
        Entities.Reseed(); // (the deer's wandering: the same whichever tests ran before)
        int Item(string n) => GameAssets.ItemReg.Id(n);
        var reg = GameAssets.EntityReg;
        Check(reg.Has("player") && reg.Get("item").Behavior == "item" && reg.Get("arrow").Behavior == "projectile" && reg.Get("deer").Model.Length > 0 && reg.Get("deer").SkinLayer > 0,
              $"entity definitions load: {string.Join(", ", reg.All.Select(d => d.IdName + "/" + (d.Behavior == "" ? "-" : d.Behavior)))}");
        Check(!reg.Get("player").Saved && reg.Get("item").Saved, "the player is saved in world.json, not in the entity files");

        var (_, _, g0) = SpotInFront(24); int bi = BlockAccess.P2b(g0.X, g0.Y, g0.Z); int f = PF, x0 = PX, y0 = PY + 40, z0 = PZ;
        var made = new List<Chunk>();
        for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                {
                    long k = ck(bi, f, (x0 >> 5) + dx, (y0 >> 5) + dy, (z0 >> 5) + dz);
                    if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = bi, face = f, cx = (x0 >> 5) + dx, cy = (y0 >> 5) + dy, cz = (z0 >> 5) + dz }; AddChunk(c); made.Add(c); }
                    ChunkGenerator.Ensure(c); c.built = true;
                }
        BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z);
        // a closed stone room 20 x 20, floor at y -1, walls 4 high
        for (int y = -1; y <= 6; y++) for (int z = -10; z <= 10; z++) for (int x = -10; x <= 10; x++)
                    SetCell(bi, f, x0 + x, y0 + y, z0 + z, y == -1 || ((Math.Abs(x) == 10 || Math.Abs(z) == 10) && y <= 3) ? Stone : 0);
        double H(V3 p) => M.Dot(p - At(0, 0, 0).Center, EntityPhysics.Up(At(0, 0, 0).Center)) + .5; // height above the floor
        void Run(double secs) { for (double t = 0; t < secs; t += .05) Entities.Tick(.05); }
        Entities.Clear(); bool keepOn = P.on; var keepP = P.p;
        IEnumerable<Entity> Items(int item) => Entities.All.Where(e => !e.Removed && e.Item is { IsEmpty: false } s && s.Item == item);

        // ---- breaking a block drops its item as an entity (not into the inventory); it falls and comes to rest on the floor
        At(0, 2, 0).Set(Stone); At(0, 1, 0).Set(0); At(0, 0, 0).Set(0);
        int stone = Item("stone"); int inv0 = PlayerInventory.Hotbar.Concat(PlayerInventory.Main).Where(s => s != null && s.Item == stone).Sum(s => s.Count);
        BlockActions.Break(At(0, 2, 0));
        var drop = Items(stone).FirstOrDefault();
        int inv1 = PlayerInventory.Hotbar.Concat(PlayerInventory.Main).Where(s => s != null && s.Item == stone).Sum(s => s.Count);
        Check(drop != null && drop.Item.Count == 1 && inv1 == inv0 && At(0, 2, 0).Id == 0, $"breaking stone drops a stone item entity ({drop?.ToString() ?? "none"}), not into the inventory");
        Run(3);
        Check(drop != null && drop.OnGround && Math.Abs(H(drop.Pos)) < .05, $"the dropped item falls and rests on the floor (height {(drop == null ? -1 : H(drop.Pos)):0.000}, on ground {drop?.OnGround})");

        // ---- chest contents drop when the chest is broken
        var chestP = At(4, 0, 4); BlockActions.Place(chestP, Chest, new V3(1, 0, 0), out _);
        var ce = BlockStates.entities[chestP.Key]; ce.Inv("slots")[0] = new ItemStack(Item("coal"), 20); ce.Inv("slots")[5] = new ItemStack(Item("iron_ingot"), 3);
        BlockActions.Break(chestP);
        Check(Items(Item("coal")).Sum(e => e.Item.Count) == 20 && Items(Item("iron_ingot")).Sum(e => e.Item.Count) == 3 && Items(Item("chest")).Count() == 1,
              "a broken chest drops itself and everything it held");

        // ---- merging: 30 single items close together become one stack; 40 + 40 become 64 + 16; other items and far items stay apart
        Entities.Clear();
        V3 c0 = At(-5, 0, -5).Center - At(-5, 0, -5).Center.Nrm() * .5; var (a1, a2) = GridAx(c0, EntityPhysics.Up(c0));
        for (int i = 0; i < 30; i++) Entities.DropItem(new ItemStack(stone, 1), c0 + a1 * (i % 5 * .1) + a2 * (i / 5 * .1), new V3(), 0);
        Entities.DropItem(new ItemStack(Item("dirt"), 1), c0 + a1 * .2, new V3(), 0);
        Entities.DropItem(new ItemStack(stone, 1), c0 + a1 * 4, new V3(), 0); // 4 blocks away
        Run(1);
        var stacks = Items(stone).OrderByDescending(e => e.Item.Count).ToList();
        Check(stacks.Count == 2 && stacks[0].Item.Count == 30 && stacks[1].Item.Count == 1 && Items(Item("dirt")).Count() == 1,
              $"30 stone items lying together merge into one stack; the far one and the dirt stay apart ({string.Join(", ", Entities.All.Select(e => e.Item?.ToString()))})");
        Entities.Clear();
        Entities.DropItem(new ItemStack(stone, 40), c0, new V3(), 0); Entities.DropItem(new ItemStack(stone, 40), c0 + a1 * .3, new V3(), 0);
        Run(.5);
        var two = Items(stone).Select(e => e.Item.Count).OrderBy(n => n).ToList();
        Check(two.SequenceEqual(new[] { 16, 64 }), $"40 + 40 stone merge up to a full stack: {string.Join(" + ", two)}");

        // ---- pickup: not before the pickup delay, then into the inventory when the player is close
        Entities.Clear();
        P.on = true; P.p = At(0, 0, 0).Center - At(0, 0, 0).Center.Nrm() * .5; Entities.Player = Entities.Spawn("player", P.p);
        Array.Clear(PlayerInventory.Main); var keepHot = PlayerInventory.Hotbar.Select(s => s?.Clone()).ToArray(); Array.Clear(PlayerInventory.Hotbar);
        var near = Entities.DropItem(new ItemStack(Item("coal"), 7), P.p + a1 * .8, new V3(), 2);
        var far = Entities.DropItem(new ItemStack(Item("coal"), 5), P.p + a1 * 6, new V3(), 0);
        Run(1);
        bool waited = !near.Removed && PlayerInventory.Hotbar[0] == null;
        Run(1.5);
        Check(waited && near.Removed && PlayerInventory.Hotbar[0]?.Item == Item("coal") && PlayerInventory.Hotbar[0].Count == 7 && !far.Removed,
              $"items are picked up after their delay (2 s) when the player is close, not from 6 blocks away (slot 1: {PlayerInventory.Hotbar[0]})");
        // a full inventory leaves the rest on the ground
        for (int i = 0; i < PlayerInventory.Hotbar.Length; i++) PlayerInventory.Hotbar[i] = new ItemStack(Item("dirt"), 64);
        for (int i = 0; i < 27; i++) PlayerInventory.Main[i] = new ItemStack(Item("dirt"), i == 0 ? 60 : 64);
        var many = Entities.DropItem(new ItemStack(Item("dirt"), 10), P.p, new V3(), 0);
        Run(.3);
        Check(!many.Removed && many.Item.Count == 6 && PlayerInventory.Main[0].Count == 64, $"a nearly full inventory takes what fits, the rest stays on the ground ({many.Item})");
        // Q: throws one held item forward; it cannot be picked up again at once
        Array.Clear(PlayerInventory.Main); Array.Clear(PlayerInventory.Hotbar); PlayerInventory.Selected = 0; PlayerInventory.Hotbar[0] = new ItemStack(Item("coal"), 3);
        C.x = P.p.X + P.p.Nrm().X * 1.6; C.y = P.p.Y + P.p.Nrm().Y * 1.6; C.z = P.p.Z + P.p.Nrm().Z * 1.6; C.f = a1;
        Entities.DropHeld(false); var thrown = Entities.All.LastOrDefault(e => e.Item?.Item == Item("coal") && !e.Removed && e != far);
        Run(1);
        Check(PlayerInventory.Hotbar[0]?.Count == 2 && thrown != null && !thrown.Removed && M.Dot(thrown.Pos - P.p, a1) > 2, $"Q throws one held item forward ({(thrown == null ? 0 : M.Dot(thrown.Pos - P.p, a1)):0.0} blocks), not picked up again at once");
        Array.Clear(PlayerInventory.Hotbar); keepHot.CopyTo(PlayerInventory.Hotbar, 0);
        P.on = keepOn; P.p = keepP; Entities.Clear();

        // ---- items float up in water
        for (int y = 0; y <= 3; y++) for (int z = 5; z <= 7; z++) for (int x = 5; x <= 7; x++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, Water, 8);
        var fl = Entities.DropItem(new ItemStack(Item("oak_planks"), 1), At(6, 0, 6).Center, new V3(), 0);
        double h0 = H(fl.Pos); Run(4);
        Check(H(fl.Pos) > 3, $"items float up in water (height {h0:0.0} -> {H(fl.Pos):0.0})");
        for (int y = 0; y <= 3; y++) for (int z = 5; z <= 7; z++) for (int x = 5; x <= 7; x++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, 0);
        WaterSim.WAct.Clear(); WaterSim.wactQ.Clear(); Entities.Clear();

        // ---- despawn after despawn_time (5 minutes); frozen in unloaded land
        var old = Entities.DropItem(new ItemStack(stone, 1), At(0, 0, 0).Center, new V3(), 0); old.Age = reg.Get("item").DespawnTime - .1;
        V3 farAway = At(0, 0, 0).Center.Nrm() * (World.R + 20) * -1; // the other side of the planet: not loaded
        var frozen = Entities.DropItem(new ItemStack(stone, 1), farAway, new V3(), 0);
        Run(.5);
        Check(old.Removed && !frozen.Removed && (frozen.Pos - farAway).Len < 1e-9 && frozen.Age == 0, "items despawn after 5 minutes; entities in unloaded land do not move or age");
        Entities.Clear();

        // ---- an arrow hits a deer (health down, knocked back, runs away); another sticks in the wall
        var deer = Entities.Spawn("deer", At(0, 0, 0).Center - At(0, 0, 0).Center.Nrm() * .5);
        Run(1); double hp0 = deer.Num("health");
        V3 from = deer.Center + a1 * 6;
        var arrow = Entities.Spawn("arrow", from - EntityPhysics.Up(from) * .125, -a1 * 40); arrow.SetNum("owner", -1);
        Run(.5);
        Check(arrow.Removed && deer.Num("health") < hp0 && deer.Num("flee") > 0, $"an arrow hits the deer ({hp0} -> {deer.Num("health"):0.0} health) and it runs away");
        var arrow2 = Entities.Spawn("arrow", deer.Center + a2 * 3 + a1 * 3, a2 * 30); Run(1);
        Check(arrow2.Num("stuck") > 0 && !arrow2.Removed && arrow2.Vel.Len < 1e-9, $"an arrow that hits the wall sticks in it (stuck {arrow2.Num("stuck")}, removed {arrow2.Removed}, speed {arrow2.Vel.Len:0.00})");
        // the deer keeps to the room's floor while it wanders and runs (no falling through, no leaving the walls)
        double minH = 9, maxD = 0; V3 start = deer.Pos; double moved = 0;
        for (int i = 0; i < 400; i++) { Entities.Tick(.05); minH = Math.Min(minH, H(deer.Pos)); maxD = Math.Max(maxD, Math.Max(Math.Abs(M.Dot(deer.Pos - At(0, 0, 0).Center, a1)), Math.Abs(M.Dot(deer.Pos - At(0, 0, 0).Center, a2)))); moved = Math.Max(moved, (deer.Pos - start).Len); }
        Check(minH > -.05 && maxD < 9.5 && moved > 1, $"the deer walks around on the floor (moved up to {moved:0.0} blocks, lowest {minH:0.00}, inside the walls {maxD:0.0} < 9.5)");
        for (int i = 0; i < 20 && !deer.Removed; i++) { deer.HurtT = 0; deer.Beh.Hurt(deer, 3, deer.Pos + a1); Entities.Tick(.05); }
        Check(Entities.Count("deer") == 0, "the deer dies when its health runs out");

        // ---- saving: every entity (with its stack, numbers, uid, position) comes back; the player's entity is not saved
        Entities.Clear(); P.on = true; P.p = At(0, 0, 0).Center; Entities.Player = Entities.Spawn("player", P.p); P.on = keepOn; P.p = keepP;
        var s1 = Entities.DropItem(new ItemStack(Item("wheat"), 12), At(2, 0, 2).Center, new V3(), 1.5);
        var d1 = Entities.Spawn("deer", At(-3, 0, 1).Center); d1.SetNum("health", 7);
        var ar = Entities.Spawn("arrow", At(1, 0, -3).Center); ar.SetNum("stuck", 1); ar.Look = a2;
        string Dump() => string.Join("|", Entities.All.Where(e => e.Def.Saved).OrderBy(e => e.Uid).Select(e =>
            $"{e.Uid}:{e.Def.IdName}:{e.Pos.X:0.000},{e.Pos.Y:0.000},{e.Pos.Z:0.000}:{e.Look.X:0.00}:{e.Item}:{string.Join(",", e.Numbers.OrderBy(n => n.Key).Select(n => $"{n.Key}={n.Value:0.###}"))}"));
        string before = Dump(); long nextUid = Entities.NextUid;
        string dir = Path.Combine(Path.GetTempPath(), "cubeplanet_selftest_entities_" + Environment.ProcessId);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        WorldSave.SaveTo(dir, "entities");
        var files = Directory.Exists(Path.Combine(dir, EntitySave.Folder)) ? Directory.GetFiles(Path.Combine(dir, EntitySave.Folder)) : Array.Empty<string>();
        var info = WorldSave.ReadInfo(dir);
        Check(files.Length >= 1 && files.All(p => Path.GetFileName(p).StartsWith("e.")) && info["entity_ids"]?["base:deer"] != null, $"entities saved in {files.Length} region file(s) with the entity ID table in world.json");
        Entities.Clear();
        WorldSave.LoadInto(dir, restorePlayer: false);
        Check(Dump() == before && Entities.All.Count == 3 && Entities.NextUid == nextUid, $"entities reload identical (3: item stack, deer with its health, stuck arrow; no player entity)\n  before {before}\n  after  {Dump()}");
        // a type removed from the game is skipped, the rest loads: rename the deer in the ID table
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "world.json")));
        var ids = json["entity_ids"].AsObject(); var deerId = ids["base:deer"].GetValue<int>(); ids.Remove("base:deer"); ids["base:old_deer"] = deerId;
        File.WriteAllText(Path.Combine(dir, "world.json"), json.ToJsonString());
        Entities.Clear(); WorldSave.LoadInto(dir, restorePlayer: false);
        Check(Entities.All.Count == 2 && Entities.Count("deer") == 0 && Entities.Count("item") == 1, "an entity type missing from the game is skipped when loading, the others load");
        // the next save removes entity files of regions that are empty now
        Entities.Clear(); WorldSave.SaveTo(dir, "entities");
        Check(Directory.GetFiles(Path.Combine(dir, EntitySave.Folder)).Length == 0, "saving again with no entities deletes the old entity files");
        Directory.Delete(dir, true);

        for (int y = -1; y <= 6; y++) for (int z = -10; z <= 10; z++) for (int x = -10; x <= 10; x++) { BlockStates.entities.Remove(At(x, y, z).Key); SetCell(bi, f, x0 + x, y0 + y, z0 + z, 0); }
        Entities.Clear();
        foreach (var c in made) FreeChunk(c);
    }
    static V3 Nrm(this V3 v) => M.Nrm(v);
}
