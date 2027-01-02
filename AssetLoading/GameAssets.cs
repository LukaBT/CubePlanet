namespace CubePlanet;

/// <summary>
/// Loads the editor files from Assets/ at startup (before anything else runs): registries for blocks, items and UIs, and the block texture
/// layers. Then builds the per-block tables in <see cref="Blocks"/> and resolves the named block IDs code uses (Blocks.Stone, ...).
/// </summary>
public static class GameAssets
{
    public static BlockRegistry BlockReg;
    public static ItemRegistry ItemReg;
    public static UiRegistry UiReg;
    public static RecipeRegistry RecipeReg;
    public static SoundRegistry SoundReg;
    public static EntityRegistry EntityReg;
    /// <summary>Block texture array: RGBA, layer-major, row 0 = bottom of the face.</summary>
    public static byte[] BlockLayers; public static int BlockLayerCount, BlockTexW, BlockTexH;
    /// <summary>Item icons: RGBA, layer = item ID (= item texture ID).</summary>
    /// <summary>The conveyor's moving belt surface (block texture "conveyor_belt").</summary>
    public static int BeltTexture;
    static readonly Dictionary<string, int> blockTexByName = new();
    /// <summary>A block texture id by its name in block_texture_definitions.txt (0 if missing).</summary>
    public static int BlockTex(string name) => blockTexByName.TryGetValue(name, out int id) ? id : 0;
    /// <summary>Item pictures are also copied into the block texture array (after the block textures, scaled to the block texture size), so
    /// items can be drawn in the world (on conveyor belts): layer = <see cref="ItemWorldBase"/> + item texture id.</summary>
    public static int ItemWorldBase;
    public static float ItemWorldLayer(int item) => ItemReg.Get(item) is { TexLayer: > 0 } d ? ItemWorldBase + d.TexLayer : 0;
    static void AppendItemLayers()
    {
        int bw = BlockTexW, iw = ItemTexW, n = ItemLayerCount; if (bw <= 0 || iw <= 0 || iw % bw != 0 || BlockTexH != bw || ItemTexH != iw) return;
        int f = iw / bw; var res = new byte[BlockLayers.Length + n * bw * bw * 4]; Buffer.BlockCopy(BlockLayers, 0, res, 0, BlockLayers.Length);
        ItemWorldBase = BlockLayerCount;
        for (int l = 0; l < n; l++)
            for (int y = 0; y < bw; y++)
                for (int x = 0; x < bw; x++)
                {
                    int r = 0, g = 0, b = 0, a = 0;
                    for (int sy = 0; sy < f; sy++) for (int sx = 0; sx < f; sx++)
                        {
                            int s = ((l * iw + y * f + sy) * iw + x * f + sx) * 4; int al = ItemLayers[s + 3];
                            r += ItemLayers[s] * al; g += ItemLayers[s + 1] * al; b += ItemLayers[s + 2] * al; a += al;
                        }
                    int o = BlockLayers.Length + ((l * bw + y) * bw + x) * 4;
                    if (a > 0) { res[o] = (byte)(r / a); res[o + 1] = (byte)(g / a); res[o + 2] = (byte)(b / a); }
                    res[o + 3] = (byte)(a / (f * f) >= 128 ? 255 : 0); // cut-out like the block textures
                }
        BlockLayers = res; BlockLayerCount += n;
    }
    /// <summary>The pictures of the creative window's vessels (Vessels/Hangar.cs), cut into tiles as big as an item's picture, after those: each vessel's tiles row by row from its top left.</summary>
    static int vesselBase; static int VesselTiles => Hangar.PicW / ItemTexW * (Hangar.PicH / ItemTexH);
    public static int VesselLayer(int picture) => vesselBase == 0 ? 0 : vesselBase + picture * VesselTiles;
    static void AppendVessels()
    {
        Hangar.Read(); string f = AssetPaths.Get(AssetPaths.VesselPictures); if (!File.Exists(f) || ItemTexW <= 0 || Hangar.PicW % ItemTexW != 0 || Hangar.PicH % ItemTexH != 0) return; StbImageSharp.ImageResult img; using (var s = File.OpenRead(f)) img = StbImageSharp.ImageResult.FromStream(s, StbImageSharp.ColorComponents.RedGreenBlueAlpha);
        int n = img.Width / Hangar.PicW, tw = Hangar.PicW / ItemTexW, size = ItemTexW * ItemTexH * 4; if (n == 0 || img.Height != Hangar.PicH) return; var res = new byte[ItemLayers.Length + n * VesselTiles * size]; Buffer.BlockCopy(ItemLayers, 0, res, 0, ItemLayers.Length);
        for (int p = 0; p < n; p++) for (int t = 0; t < VesselTiles; t++) for (int y = 0; y < ItemTexH; y++) Buffer.BlockCopy(img.Data, ((t / tw * ItemTexH + y) * img.Width + p * Hangar.PicW + t % tw * ItemTexW) * 4, res, ItemLayers.Length + (p * VesselTiles + t) * size + (ItemTexH - 1 - y) * ItemTexW * 4, ItemTexW * 4);
        vesselBase = ItemLayerCount; ItemLayers = res; ItemLayerCount += n * VesselTiles;
    }
    public static byte[] ItemLayers; public static int ItemLayerCount, ItemTexW, ItemTexH;

    /// <summary>The three texture kinds (blocks also hold the item pictures appended for the world: <see cref="ItemWorldLayer"/>).</summary>
    public static TextureSet BlockTex_, ItemTex, EntityTex;

    public static void Load()
    {
        // textures first: definitions refer to them by name
        BlockTex_ = TextureFolders.Load("block", AssetPaths.BlockTextures, AssetPaths.BlockTextureDefinitions, 0, false, AssetPaths.BlockAtlas);
        ItemTex = TextureFolders.Load("item", AssetPaths.ItemTextures, AssetPaths.ItemTextureDefinitions, 0, false, AssetPaths.ItemAtlas);
        EntityTex = TextureFolders.Load("entity", AssetPaths.EntityTextures, AssetPaths.EntityTextureDefinitions, 0, true);
        BlockDefinition.TextureLayer = n => BlockTex_.Has(n) ? BlockTex_.Layer(n) : throw new InvalidDataException($"{AssetPaths.BlockDefinitions}: unknown block texture '{n}' (not in {AssetPaths.BlockTextures}/)");
        var bdefs = DefinitionFile.Load(AssetPaths.Get(AssetPaths.BlockDefinitions), "blocks").Select(e => BlockDefinition.Parse(e, AssetPaths.BlockDefinitions));
        BlockReg = new BlockRegistry(bdefs, AssetPaths.BlockDefinitions);
        var idefs = DefinitionFile.Load(AssetPaths.Get(AssetPaths.ItemDefinitions), "items").Select(e => ItemDefinition.Parse(e, AssetPaths.ItemDefinitions));
        ItemReg = new ItemRegistry(idefs, BlockReg, AssetPaths.ItemDefinitions);
        UiReg = new UiRegistry(DefinitionFile.Load(AssetPaths.Get(AssetPaths.UiDefinitions), "uis"), AssetPaths.UiDefinitions);
        RecipeReg = new RecipeRegistry(DefinitionFile.Load(AssetPaths.Get(AssetPaths.RecipeDefinitions), "recipes"), ItemReg, AssetPaths.RecipeDefinitions);
        SoundReg = SoundRegistry.Load();
        EntityReg = new EntityRegistry(DefinitionFile.Load(AssetPaths.Get(AssetPaths.EntityDefinitions), "entities").Select(e => EntityDefinition.Parse(e, AssetPaths.EntityDefinitions)), AssetPaths.EntityDefinitions);
        foreach (var b in BlockReg.All)
        {
            foreach (var (k, snd) in b.Sounds) if (k == "material" ? !SoundReg.IsMaterial(snd) : !SoundReg.Has(snd)) throw new InvalidDataException($"{AssetPaths.BlockDefinitions}: block {b.FullName}: sound '{k}' = '{snd}' is not in {AssetPaths.SoundDefinitions}");
            if (b.UiId.Length > 0) UiReg.Get(b.UiId); // throws if the UI does not exist
        }

        ParticleDefs.Load();

        BlockTexW = BlockTex_.W; BlockTexH = BlockTex_.H; BlockLayers = BlockTex_.Layers; BlockLayerCount = BlockTex_.Count;
        foreach (var b in BlockReg.All)
            foreach (var (slot, t) in b.Textures)
                if (t < 1 || t >= BlockLayerCount)
                    Console.Error.WriteLine($"warning: block {b.FullName} texture '{slot}' = {t} is not a block texture (shows as a checkerboard)");
        ItemTexW = ItemTex.W; ItemTexH = ItemTex.H; ItemLayers = ItemTex.Layers; ItemLayerCount = ItemTex.Count;
        foreach (var it in ItemReg.All) it.TexLayer = ItemTex.Layer(it.IdName); // an item's picture is the item texture named like the item
        AppendItemLayers(); AppendVessels();
        foreach (var n in BlockTex_.Names) blockTexByName.TryAdd(n, BlockTex_.Layer(n));
        BeltTexture = BlockTex("conveyor_belt");
        Blocks.Build(BlockReg);
        BlockGrowth.Build(BlockReg, AssetPaths.BlockDefinitions); // grass spreading, plants sprouting, leaves growing
        EntityReg.Resolve(ItemReg, BlockReg, EntityTex, AssetPaths.EntityDefinitions); // entity skins, drop items
        EntityReg.CheckItems(ItemReg, AssetPaths.ItemDefinitions); // spawners and bows name real entities
        WorldStructures.Load(); // what grows and stands in the world
    }
}
