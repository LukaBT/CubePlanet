namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 15: blocks any way up. The turns are proper rotations; a block's look, collision and airtight faces turn with it;
    // on the planet a bed and farmland go on a wall (a crop grows out of the farmland's top, not up); aboard a vessel in free fall a wall
    // farm grows from its own water; turning a vessel (docking) turns its blocks' way up
    static void OrientMathTest()
    {
        bool ok = true;
        for (int o = 0; o < BlockOrient.Count; o++)
        {
            var (ux, uy, uz) = BlockOrient.Turn(o, 0, 1, 0); ok &= (ux, uy, uz) == BlockOrient.Dir[o] && BlockOrient.FromDir(ux, uy, uz) == o;
            ok &= BlockOrient.TurnFace(o, 2) == BlockOrient.TurnFace(o, 2) && DX[BlockOrient.TurnFace(o, 2)] == ux && DY[BlockOrient.TurnFace(o, 2)] == uy && DZ[BlockOrient.TurnFace(o, 2)] == uz;
            var v = new V3(.3, -.7, .2); ok &= (BlockOrient.Back(o, BlockOrient.Turn(o, v)) - v).Len < 1e-12;
            var a = BlockOrient.Turn(o, new V3(1, 0, 0)); var b = BlockOrient.Turn(o, new V3(0, 1, 0)); var c = BlockOrient.Turn(o, new V3(0, 0, 1));
            ok &= (M.Cross(a, b) - c).Len < 1e-12; // right-handed: a turn, not a mirror
            var fs = Enumerable.Range(0, 6).Select(f => BlockOrient.TurnFace(o, f)).Distinct().Count(); ok &= fs == 6;
        }
        int st = BlockOrient.With(123, 4); ok &= BlockOrient.Of(st) == 4 && (st & ~BlockOrient.Mask) == 123 && BlockOrient.Keep(st, 7) == BlockOrient.With(7, 4);
        int bed = GameAssets.BlockReg.Id("red_bed"), stone = GameAssets.BlockReg.Id("stone"), farm = GameAssets.BlockReg.Id("farmland");
        int water = GameAssets.BlockReg.Id("water"), cable = GameAssets.BlockReg.Id("copper_cable");
        bool which = ORIENT[bed] && ORIENT[stone] && ORIENT[farm] && ORIENT[GameAssets.BlockReg.Id("wheat")] && !ORIENT[water] && !ORIENT[cable] && VARG[bed] && !VARG[stone];
        int maxBits = GameAssets.BlockReg.All.Where(d => ORIENT[d.Id]).Max(d => d.State.Bits);
        Check(ok && which && maxBits <= BlockOrient.Shift, $"the six ways up are proper turns (faces, inverses); beds, stone, farmland and crops can be turned, water and cables not; the turnable blocks' own states need at most {maxBits} of {BlockOrient.Shift} bits");

        // the look, collision and airtight faces turn: a bed's mattress (y .19..56) turned east lies along x; a block that seals only its bottom
        // turned east seals its west face
        int east = BlockOrient.With(0, 4);
        bool mattress = Collides(bed, east, .3, .5, .5) && !Collides(bed, east, .8, .5, .5) && Collides(bed, 0, .5, .3, .5) && !Collides(bed, 0, .5, .8, .5);
        var plate = GameAssets.BlockReg.All.FirstOrDefault(d => ORIENT[d.Id] && AIRT[d.Id] && SealedFaces(d.Id, 0) == 1 << 3);
        bool seal = plate == null || SealedFaces(plate.Id, east) == 1 << 1;
        int log = GameAssets.BlockReg.All.FirstOrDefault(d => ORIENT[d.Id] && d.HasTag("log") && d.Faces[2] != d.Faces[0])?.Id ?? 0;
        bool logSide = log == 0 || Variant(log, east).Faces[0] == DEFS[log].Faces[2] && Variant(log, east).Faces[2] != DEFS[log].Faces[2];
        Check(mattress && seal && logSide, $"turned blocks: a bed's mattress turned east lies along x, {(plate == null ? "(no bottom-sealing block)" : plate.Name)} sealing its bottom seals its west face turned east, {(log == 0 ? "(no log)" : DEFS[log].Name)} turned east has its rings on the east face");

        // placing mode: upright unless floating or chosen; a seed always grows out of what it is planted on
        int modeWas = BlockOrient.Mode; bool onWas = P.on;
        try
        {
            P.on = false; BlockOrient.Mode = 0; int a0 = BlockOrient.ForPlacing(stone, 1, 0, 0, 0, false), a1 = BlockOrient.ForPlacing(stone, 1, 0, 0, 0, true);
            BlockOrient.Mode = 2; int a2 = BlockOrient.ForPlacing(stone, 0, 0, -1, 0, false), a3 = BlockOrient.ForPlacing(water, 0, 0, -1, 0, false);
            BlockOrient.Mode = 1; int a4 = BlockOrient.ForPlacing(stone, -1, 0, 0, 3, false);
            Check(a0 == 0 && a1 == 4 && a2 == 2 && a3 == 0 && a4 == 3, $"placing: upright on the ground ({a0}), a seed onto its face ({a1}), R = onto the face ({a2}), never water ({a3}), R = upright aboard follows the way up there ({a4})");
        }
        finally { BlockOrient.Mode = modeWas; P.on = onWas; }

        // docking turns a vessel half over about z: a bed upright facing north ends up upside down, still facing north in the grid
        int[,] r = { { -1, 0, 0 }, { 0, -1, 0 }, { 0, 0, 1 } };
        var ff = DEFS[bed].State.Find("facing"); int bw = BlockOrient.With((int)ff.With(0, Array.IndexOf(ff.Values, "north")), 0);
        int tw = VesselDocking.TurnState(bed, bw, r); var tf = BlockOrient.Turn(BlockOrient.Of(tw), VesselPhysics.NorthDir(DEFS[bed], tw & ~BlockOrient.Mask));
        Check(BlockOrient.Of(tw) == 1 && (tf - new V3(0, 0, -1)).Len < 1e-9, $"a vessel turned half over (docking): a bed's way up turns to down ({BlockOrient.Names[BlockOrient.Of(tw)]}), its head still north in the grid");
    }

    /// <summary>On the planet (Phase 4's test ground: p has a 5 x 5 x 3 clear space on a stone floor): a farm and a bed on a wall.</summary>
    static void OrientPlanetTest(BlockPos p)
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        DemoWorld.Summer(); int stone = Id("stone"), farm = Id("farmland"), wheat = Id("wheat"), bed = Id("red_bed");
        for (int k = 0; k < 3; k++) if (p.TryOffset(0, k, 0, out var w)) w.Set(stone); // a wall
        p.TryOffset(1, 0, 0, out var f0); p.TryOffset(2, 0, 0, out var c0); p.TryOffset(1, 1, 0, out var b0);
        var (ax, ay, az) = f0.Axes();
        bool farmOk = BlockActions.Place(f0, farm, -ax, out string why1, false, 4); // onto the wall's east face
        bool uprightCrop = BlockActions.Place(c0, wheat, -ax, out string why2, false, 0); // upright: no farmland under it
        bool sideCrop = BlockActions.Place(c0, wheat, -ax, out string why3, false, 4);
        bool states = BlockOrient.Of(f0.State) == 4 && BlockOrient.Of(c0.State) == 4;
        void Load(BlockPos q) { if (q.Loaded) return; var lc = new Chunk { key = ck(q.B, q.F, q.X >> 5, q.Y >> 5, q.Z >> 5), band = q.B, face = q.F, cx = q.X >> 5, cy = q.Y >> 5, cz = q.Z >> 5 }; AddChunk(lc); ChunkGenerator.Ensure(lc); } Load(c0); // (crops grow in loaded chunks only)
        if (c0.TryOffset(1, 0, 0, out var lamp)) { Load(lamp); lamp.Set(GameAssets.BlockReg.Id("sea_lantern")); } /* (its light too: whether that land was there went by which tests came before) */ Farming.SetMoisture(f0, 8); var ce = BlockStates.EntityOrNew(c0, wheat); int age0 = CropBehavior.AgeOf(wheat, c0.State);
        if (ce != null) { ce.SetNum("timer", 0); BEH[wheat].OnTick(ce, .01); }
        int grew = CropBehavior.AgeOf(wheat, c0.State) - age0, m = Farming.MoistureAt(f0);
        Check(farmOk && !uprightCrop && sideCrop && states && grew == 1 && m == 7 && BlockOrient.Of(c0.State) == 4,
              $"on the planet, farmland onto a wall's side faces out of it; wheat upright beside it has no farmland under it ({why2}); wheat onto the farmland grows sideways, a stage from the farmland's water (moisture {m}{(Plants.Why(c0) is { } no ? ", IT LACKS: " + no : "")})");
        // a bed onto the wall: two cells, both turned; it collides as a bed lying along the wall's face; breaking one part breaks both
        bool bedOk = BlockActions.Place(b0, bed, -az, out string why4, false, 4);
        var parts = new List<(BlockPos pos, int part)>(); BlockActions.Parts(b0, bed, b0.State, parts);
        bool two = parts.Count == 2 && parts.All(q => q.pos.Id == bed && BlockOrient.Of(q.pos.State) == 4);
        V3 c = b0.Center; V3 W(double lx, double ly, double lz) => c + ax * (lx - .5) + ay * (ly - .5) + az * (lz - .5);
        bool coll = Collision.SolidAt(W(.3, .5, .5).X, W(.3, .5, .5).Y, W(.3, .5, .5).Z) && !Collision.SolidAt(W(.8, .5, .5).X, W(.8, .5, .5).Y, W(.8, .5, .5).Z);
        BlockActions.Break(b0); bool gone = parts.All(q => q.pos.Id == 0);
        Check(bedOk && two && coll && gone, $"on the planet a bed goes onto a wall: both cells turned ({why4}), it collides lying along the wall, breaking it removes both cells");
        BlockActions.Break(c0); BlockActions.Break(f0);
    }

    /// <summary>Aboard a vessel in free fall: a wall farm (farmland onto a wall, seeds onto it) grows from its farmland's water; breaking the
    /// farmland breaks the crop; turned blocks mesh.</summary>
    static void OrientVesselTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int modeWas = BlockOrient.Mode; bool onWas = P.on;
        try
        {
            Vessels.Clear(); P.on = false;
            var v = new Vessel { Name = "Garden", Asleep = false, Sas = false };
            V3 up = M.Nrm(new V3(C.x, C.y, C.z)); v.Ey = up; v.Ex = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))); v.Ez = M.Cross(v.Ex, v.Ey);
            v.Pos = up * (R * 3);
            int stone = Id("stone"), farm = Id("farmland"), wheat = Id("wheat");
            for (int x = 0; x <= 6; x++) for (int y = 0; y <= 6; y++) for (int z = 0; z <= 6; z++)
                        if (x == 0 || x == 6 || y == 0 || y == 6 || z == 0 || z == 6) v.Set(x, y, z, stone);
            v.Set(3, 6, 3, GameAssets.BlockReg.Id("sea_lantern")); v.Set(3, 0, 3, GameAssets.BlockReg.Id("valve")); Vessels.Add(v); GasRooms.Form(v.At(3, 0, 3))?.SetAir(1); // (light and air for the crop)
            BlockOrient.Mode = 2; // onto the face clicked (AUTO does the same when the player floats aboard)
            int fo = BlockOrient.ForPlacing(farm, 1, 0, 0, 0, false), so = BlockOrient.ForPlacing(wheat, 1, 0, 0, 0, true);
            bool placed = VesselEditing.Place(v, 1, 3, 3, farm, v.Ex, out string w1, false, fo) && VesselEditing.Place(v, 2, 3, 3, wheat, v.Ex, out string w2, false, so);
            Farming.SetMoisture(v.At(1, 3, 3), 8);
            var e = BlockStates.EntityOrNew(v.At(2, 3, 3), wheat); int age0 = CropBehavior.AgeOf(wheat, v.StateAt(2, 3, 3));
            if (e != null) { e.SetNum("timer", 0); BEH[wheat].OnTick(e, .01); }
            int grew = CropBehavior.AgeOf(wheat, v.StateAt(2, 3, 3)) - age0, m = Farming.MoistureAt(v.At(1, 3, 3));
            int quads = VesselMesh.Build(v).Count;
            VesselEditing.Break(v, 1, 3, 3); bool cropGone = v.Get(2, 3, 3) == 0;
            Check(placed && fo == 4 && so == 4 && grew == 1 && m == 7 && quads > 0 && cropGone,
                  $"aboard in free fall, farmland onto a wall and wheat onto it grow out of the wall from the farmland's water (moisture {m}); breaking the farmland breaks the crop");
        }
        finally { BlockOrient.Mode = modeWas; P.on = onWas; Vessels.Clear(); GasRooms.Reset(); foreach (var en in Entities.All) if (en.Ride != null) en.Removed = true; }
    }
}

public static partial class SelfTest
{
    /// <summary>--orientshow (a bench): a stone wall in front of the camera with blocks placed onto its face, turned toward the camera
    /// (VESSELS.md section 15): farmland with ripe wheat growing out of it, a bed, a log, a furnace, a chest, a slab, stairs; the camera is
    /// put in front of it.</summary>
    public static void OrientShow()
    {
        var (up, fwd, ground) = SpotInFront(6);
        V3 g = Ground(ground + fwd * 3 + up * 6, up) + up * .5;
        if (!BlockPos.TryAt(g.X, g.Y, g.Z, out var foot)) return;
        int Id(string n) => GameAssets.BlockReg.Id(n);
        // a flat wall on the cell grid: its face toward the camera along the cell's horizontal axis nearest it
        var (ax, ay, az) = foot.Axes(); V3 toCam = -fwd; double dx = M.Dot(toCam, ax), dz = M.Dot(toCam, az);
        var (nx, nz) = Math.Abs(dx) >= Math.Abs(dz) ? (Math.Sign(dx), 0) : (0, Math.Sign(dz));
        var (sx, sz) = (-nz, nx);
        for (int i = -9; i <= 9; i++)
            for (int k = 0; k < 9; k++)
            {
                if (Math.Abs(i) <= 6 && k < 5 && foot.TryOffset(sx * i, k, sz * i, out var w)) w.Set(Id("stone"));
                for (int d = 1; d <= 9; d++) if (foot.TryOffset(sx * i + nx * d, k, sz * i + nz * d, out var e)) e.Set(0); // a clear view of it
            }
        int o = BlockOrient.FromDir(nx, 0, nz);
        string[] row = { "farmland", "red_bed", "oak_log", "furnace", "chest", "oak_slab", "farmland", "stone_brick_stairs" };
        for (int i = 0; i < row.Length; i++)
        {
            int col = -4 + i / 2 * 3, k = 1 + i % 2 * 2;
            if (!foot.TryOffset(sx * col + nx, k, sz * col + nz, out var at)) continue;
            BlockActions.Place(at, Id(row[i]), fwd + (ax * sx + az * sz) * .1, out string why, false, o);
            if (row[i] == "farmland")
            {
                Farming.SetMoisture(at, 8);
                if (BlockOrient.Above(at, out var c)) { BlockActions.Place(c, Id("wheat"), fwd, out _, false, o); var age = DEFS[Id("wheat")].State.Find("age"); BlockStates.Set(c, (int)age.With((uint)c.State, age.Count - 1)); }
            }
            Console.WriteLine($"ORIENTSHOW {row[i]} onto the wall, {(BlockOrient.Can(Id(row[i])) ? "way up " + BlockOrient.Names[o] : "stays upright")}: {(at.Id == Id(row[i]) ? "placed" : "NOT placed " + why)}");
        }
        // the camera 8 m in front of the wall, a little above, looking at it
        if (!foot.TryOffset(0, 2, 0, out var mc)) return;
        V3 mid = mc.Center, cam = mid + (ax * nx + az * nz) * 8 + up * 1.5;
        C.x = cam.X; C.y = cam.Y; C.z = cam.Z; C.f = M.Nrm(mid - cam); C.u = M.Nrm(up - C.f * M.Dot(up, C.f));
    }
}
