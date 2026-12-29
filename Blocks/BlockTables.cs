namespace CubePlanet;

/// <summary>
/// Per-block lookup tables indexed by block ID (fast arrays for the mesher, generation and physics), built from the block definitions at startup.
/// Sized for every 2-byte ID, so any value found in chunk data can be looked up.
/// </summary>
public static partial class Blocks
{
    const int N = 65536;
    // SPC = special-shaped (plants/vines/cocoa, non-solid); OPQ = hides neighbouring faces; TGR = transparent group (1 leaves, 2 glass, 3 ice, 4+ other groups)
    public static readonly byte[] SPC = new byte[N], OPQ = new byte[N], TGR = new byte[N];
    /// <summary>Cube blocks with see-through pixels (leaves): their faces go with the box models and plants, drawn by the shader that may discard (the others' shader keeps the early depth test).</summary>
    public static readonly bool[] CUTC = new bool[N];
    /// <summary>Underwater plants: special-shaped, non-solid, and they sit inside the water body (water faces next to them are hidden, swimming still works).</summary>
    public static readonly bool[] UWP = new bool[N];
    public static readonly bool[] LOGID = new bool[N], LEAFS = new bool[N];
    /// <summary>Cross sprites placed with a random offset (false: sugar cane, bamboo, seagrass, kelp stand exactly in their cell).</summary>
    public static readonly bool[] JIT = new bool[N];
    /// <summary>Attached models: 1 = vine (planes on supporting sides), 2 = pod (small box on a log).</summary>
    public static readonly byte[] ATT = new byte[N];
    /// <summary>Self-lit blocks (lava, magma, sea lanterns): full light in the mesher, glow in the shader.</summary>
    public static readonly bool[] EMI = new bool[N];
    /// <summary>Block light given off aboard a vessel (BlockDefinition.LightLevel); a ring's sky (BlockDefinition.RingSky).</summary>
    public static readonly byte[] LIGHTL = new byte[N]; public static readonly bool[] RINGSKY = new bool[N];
    /// <summary>Texture layer of each block for sprites and icons (its "side" texture, else "all").</summary>
    public static readonly int[] TEX = new int[N];
    /// <summary>Texture of each face: TEXF[id * 6 + face], faces in the mesher order +x, -x, +y (top), -y, +z, -z.</summary>
    public static readonly int[] TEXF = new int[N * 6];
    public const byte ModelCube = 0, ModelCross = 1, ModelLiquid = 2, ModelAttached = 3, ModelBoxes = 4, ModelFlames = 5;
    public static readonly byte[] MODEL = new byte[N];
    /// <summary>Boxes of "boxes" models (with their face textures).</summary>
    public static readonly BlockDefinition.ModelBox[][] MBOX = new BlockDefinition.ModelBox[N][];
    /// <summary>Collision / selection boxes: null = full block, empty = none. Unknown IDs collide and select like a full block; air has neither.</summary>
    public static readonly BlockBox[][] COLL = new BlockBox[N][], SEL = new BlockBox[N][];
    /// <summary>Definitions by ID (null for unknown IDs).</summary>
    public static readonly BlockDefinition[] DEFS = new BlockDefinition[N];
    /// <summary>Blocks whose look / geometry depends on their state word (rotation, state_overrides): use <see cref="Variant"/>.</summary>
    public static readonly bool[] HASVAR = new bool[N];
    /// <summary>Blocks that can be placed any way up (<see cref="BlockOrient"/>: all but liquids, vines / pods, connecting blocks and blocks
    /// whose own state needs more than 13 bits); VARG: their collision / selection depends on the state word (HASVAR, or turned and not a
    /// full cube), so collision code must read it.</summary>
    public static readonly bool[] ORIENT = new bool[N], VARG = new bool[N];
    /// <summary>Does this block in this state look different from its plain tables (a variant, or turned any way up)?</summary>
    public static bool Varies(int id, int state) => HASVAR[id] || (state & BlockOrient.Mask) != 0 && ORIENT[id];
    /// <summary>Blocks with collision boxes above y = 1 (fences): they also block the lower part of the cell above. AnyTall: some block has them.</summary>
    public static readonly bool[] TALL = new bool[N]; public static bool AnyTall;
    static readonly BlockVariant[][] VARS = new BlockVariant[N][];
    /// <summary>Behaviour of each block (null = none).</summary>
    public static readonly BlockBehavior[] BEH = new BlockBehavior[N];
    /// <summary>Material flags the mesher writes into every vertex (4th byte of the packed normal), read by the shaders.</summary>
    public static readonly int[] MATF = new int[N];
    public static readonly int[][] LODC = new int[N][];
    public static string[] BN = { "air" };
    /// <summary>Highest block ID + 1.</summary>
    public static int Count = 1;

    public const int MatSwayLeaves = 1, MatSwayPlant = 2, MatSwayWater = 4, MatEmissive = 8, MatNoShadow = 16, MatIce = 32;
    /// <summary>Entity skin faces (MovingParts): the texture is the entity skin array, u / v are 8-bit fractions of its layer.</summary>
    public const int MatSkin = 64;
    static readonly int[] GrayLod = { 128, 128, 128 };

    /// <summary>Liquids (model "liquid" with a "level" state: water, lava, oil, liquid oxygen): the liquid simulation moves them.</summary>
    public static readonly bool[] LIQ = new bool[N];
    /// <summary>Per liquid (definition key "liquid"): density kg/m^3 [1000], viscosity = it moves every n-th tick [1], boil = units a second that
    /// boil off an open surface [0].</summary>
    public static readonly double[] LiquidDensity = new double[N], LiquidBoil = new double[N]; public static readonly int[] LiquidVisc = new int[N];
    /// <summary>Liquids drawn as water is, clear and with waves (water; on a world with methane seas methane too).</summary>
    public static readonly bool[] WAT = new bool[N];
    public static bool Wet(int id) => LIQ[id] || UWP[id];
    /// <summary>Colour of a surface block on the distant LOD terrain.</summary>
    public static int[] TileColor(int id) => LODC[id] ?? GrayLod;
    /// <summary>Texture layer + material flags as the mesher's float "layer" vertex component (layer in the low 16 bits, flags above).</summary>
    public static float Lay(int id) => TEX[id] | MATF[id] << 16;
    /// <summary>Same for one face of a cube.</summary>
    public static float Lay(int id, int face) => TEXF[id * 6 + face] | MATF[id] << 16;
    /// <summary>Same for an explicit texture (box faces).</summary>
    public static float LayTex(int id, int tex) => tex | MATF[id] << 16;
    /// <summary>Look and geometry of a block in a given state (cached per state word; thread-safe).</summary>
    public static BlockVariant Variant(int id, int state)
    {
        var a = VARS[id]; if (a == null) return null;
        int low = a.Length >> 3, o = ORIENT[id] ? BlockOrient.Of(state) : 0; // 8 orientation slots of the block's own states (low = 1 << its bits)
        int idx = (state & (low - 1)) | (o * low);
        return a[idx] ??= BlockVariant.Compute(DEFS[id], (uint)((state & (low - 1)) | (o << BlockOrient.Shift)));
    }
    public static BlockBox[] CollisionOf(int id, int state) => Varies(id, state) ? Variant(id, state).Collision : COLL[id];
    public static BlockBox[] SelectionOf(int id, int state) => Varies(id, state) ? Variant(id, state).Selection : SEL[id];
    static bool In(BlockBox[] c, double x, double y, double z) { if (c == null) return true; foreach (var b in c) if (b.Contains(x, y, z)) return true; return false; }
    /// <summary>Is the block-local point (0..1 in each axis) inside the block's collision boxes?</summary>
    public static bool Collides(int id, double x, double y, double z) => In(COLL[id], x, y, z);
    public static bool Collides(int id, int state, double x, double y, double z) => In(CollisionOf(id, state), x, y, z);
    /// <summary>Is the block-local point inside the block's selection boxes?</summary>
    public static bool Selects(int id, double x, double y, double z) => In(SEL[id], x, y, z);
    public static bool Selects(int id, int state, double x, double y, double z) => In(SelectionOf(id, state), x, y, z);

    /// <summary>The block's material holds air (definition key "airtight"). Unknown IDs act like stone: airtight. Air is not.</summary>
    public static readonly bool[] AIRT = new bool[N];
    static readonly byte[] SEALF = new byte[N];
    /// <summary>Faces a block seals against air in a state, bits in the mesher order +x, -x, +y (top), -y, +z, -z: an airtight block seals a
    /// face its collision boxes cover completely (a full block: all six, a bottom slab: -y, a steel plate: the one it lies on, a closed door:
    /// its side, open: the other). Air passes between two cells unless one of them seals the face between them (vessel cabins, VESSELS.md).</summary>
    public static int SealedFaces(int id, int state)
    {
        if (!AIRT[id]) return 0;
        if (!Varies(id, state)) return SEALF[id];
        var v = Variant(id, state); if (v.SealedPlus1 == 0) v.SealedPlus1 = FaceMask(v.Collision) + 1;
        return v.SealedPlus1 - 1;
    }
    /// <summary>Faces of the cell completely covered by the boxes (null = full block: all six), tested on a 16 x 16 grid (block geometry is in
    /// sixteenths).</summary>
    public static int FaceMask(BlockBox[] boxes)
    {
        if (boxes == null) return 63;
        int mask = 0; const float lo = 1e-4f, hi = 1 - 1e-4f;
        for (int f = 0; f < 6; f++)
        {
            bool all = true;
            for (int i = 0; i < 16 && all; i++)
                for (int j = 0; j < 16 && all; j++)
                {
                    double a = (i + .5) / 16, b = (j + .5) / 16; bool hit = false;
                    foreach (var x in boxes)
                    {
                        hit = f switch
                        {
                            0 => x.X1 >= hi && a >= x.Y0 && a < x.Y1 && b >= x.Z0 && b < x.Z1,
                            1 => x.X0 <= lo && a >= x.Y0 && a < x.Y1 && b >= x.Z0 && b < x.Z1,
                            2 => x.Y1 >= hi && x.Y0 < hi && a >= x.X0 && a < x.X1 && b >= x.Z0 && b < x.Z1,
                            3 => x.Y0 <= lo && a >= x.X0 && a < x.X1 && b >= x.Z0 && b < x.Z1,
                            4 => x.Z1 >= hi && a >= x.X0 && a < x.X1 && b >= x.Y0 && b < x.Y1,
                            _ => x.Z0 <= lo && a >= x.X0 && a < x.X1 && b >= x.Y0 && b < x.Y1,
                        };
                        if (hit) break;
                    }
                    all = hit;
                }
            if (all) mask |= 1 << f;
        }
        return mask;
    }

    public static void Build(BlockRegistry reg)
    {
        Count = reg.Size; BN = new string[Count]; BN[0] = "air";
        Array.Fill(OPQ, (byte)1); OPQ[0] = 0; Array.Fill(AIRT, true); AIRT[0] = false; Array.Fill(SEALF, (byte)63); SEALF[0] = 0; // unknown IDs act like stone (opaque, solid) and show the checkerboard texture
        COLL[0] = SEL[0] = Array.Empty<BlockBox>();
        var groups = new Dictionary<string, byte> { ["leaves"] = 1, ["glass"] = 2, ["ice"] = 3 };
        foreach (var b in reg.All)
        {
            int i = b.Id; BN[i] = b.IdName;
            OPQ[i] = (byte)(b.RenderLayer == "opaque" ? 1 : 0);
            SPC[i] = (byte)(b.Model is "cross" or "attached" or "flames" ? 1 : 0);
            if (b.ConnectGroup.Length > 0)
            {
                if (!groups.TryGetValue(b.ConnectGroup, out byte g)) groups[b.ConnectGroup] = g = (byte)Math.Min(255, groups.Count + 1);
                TGR[i] = g;
            }
            CUTC[i] = b.Model == "cube" && b.RenderLayer == "cutout"; UWP[i] = b.Waterlogged; LOGID[i] = b.HasTag("log"); LEAFS[i] = b.HasTag("leaves");
            JIT[i] = b.RandomOffset; ATT[i] = (byte)(b.Attach == "vine" ? 1 : b.Attach == "pod" ? 2 : 0); EMI[i] = b.Emissive > 0; LIGHTL[i] = (byte)b.LightLevel; RINGSKY[i] = b.RingSky;
            TEX[i] = b.Texture("side");
            for (int fc = 0; fc < 6; fc++) TEXF[i * 6 + fc] = b.Faces[fc];
            MODEL[i] = b.Model switch { "cross" => ModelCross, "liquid" => ModelLiquid, "attached" => ModelAttached, "boxes" => ModelBoxes, "flames" => ModelFlames, _ => ModelCube };
            MBOX[i] = b.Model == "boxes" ? b.Boxes : null;
            COLL[i] = b.Collision; SEL[i] = b.Selection; DEFS[i] = b;
            AIRT[i] = b.Airtight; SEALF[i] = (byte)(b.Airtight ? FaceMask(b.Collision) : 0);
            HASVAR[i] = b.HasVariants;
            TALL[i] = (b.Collision?.Any(c => c.Y1 > 1) ?? false) || b.Overrides.Any(o => o.Collision?.Any(c => c.Y1 > 1) ?? false); AnyTall |= TALL[i];
            BEH[i] = b.Behavior.Length > 0 ? BlockBehavior.Create(b.Behavior, $"{AssetPaths.BlockDefinitions}: block {b.FullName}") : null;
            ORIENT[i] = b.Model != "liquid" && b.Model != "attached" && b.State.Bits <= BlockOrient.Shift && b.Rotation != "all" && !BlockOrient.Upright.Contains(b.Behavior); // vessel parts too: docked sideways, a pod or a tank turns with its rocket
            if (HASVAR[i] || ORIENT[i]) VARS[i] = new BlockVariant[(1 << Math.Max(1, b.State.Bits)) * 8];
            if (HASVAR[i])
            {   // the default state (word 0) also fills the plain tables, so code that ignores state still sees the default look
                var v0 = Variant(i, 0); MBOX[i] = b.Model == "boxes" ? v0.Boxes : null; COLL[i] = v0.Collision; SEL[i] = v0.Selection;
                for (int fc = 0; fc < 6; fc++) TEXF[i * 6 + fc] = v0.Faces[fc];
            }
            MATF[i] = (b.Sway == "leaves" ? MatSwayLeaves : b.Sway == "plant" ? MatSwayPlant : b.Sway == "underwater" ? MatSwayWater : 0)
                    | (EMI[i] ? MatEmissive : 0) | (b.CastsShadow ? 0 : MatNoShadow) | (b.ConnectGroup == "ice" ? MatIce : 0);
            LODC[i] = b.LodColor;
            LIQ[i] = b.Model == "liquid" && b.State.Find("level") != null;
            LiquidDensity[i] = Electric.Key(null, i, "liquid", "density", 1000); LiquidVisc[i] = Math.Max(1, (int)Electric.Key(null, i, "liquid", "viscosity", 1)); LiquidBoil[i] = Electric.Key(null, i, "liquid", "boil", 0);
        }
        for (int i = 1; i < Count; i++) { BN[i] ??= "unknown_" + i; VARG[i] = HASVAR[i] || ORIENT[i] && (COLL[i] != null || SEL[i] != null); }
        ResolveNames(reg);
    }
}
