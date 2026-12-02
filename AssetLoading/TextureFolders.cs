using System.Text.Json;
using StbImageSharp;

namespace CubePlanet;

/// <summary>
/// One kind of texture (block, item or entity), loaded from its folder of PNG files, one file per texture named after it
/// (block_textures/oak_log_top.png), in the order its definitions file lists them:
/// <code>
/// block_texture_definitions.txt:  {"textures": [{"name": "grass"}, {"name": "stone"}, ...]}     (later: per-texture settings)
/// </code>
/// A texture's layer in the GPU texture array is its place in that list + 1 (layer 0 is a magenta checkerboard: missing / no texture).
/// Definitions refer to textures by name. Rows are flipped so row 0 is the bottom of a picture (the mesher's v runs upwards).
/// Block and item pictures are scaled to the layer size if they differ; entity skins keep their size and sit at the top-left of
/// layers as big as the largest skin (Size gives each skin's own size, for its UVs).
/// An old asset folder without the texture folder still loads from its atlas PNG and "id name x y" definitions.
/// </summary>
public sealed class TextureSet
{
    public string Kind = "";
    /// <summary>Layer size in pixels; RGBA layers, layer-major; Count layers (texture count + 1).</summary>
    public int W, H, Count; public byte[] Layers = Array.Empty<byte>();
    public readonly List<string> Names = new();
    readonly Dictionary<string, int> layer = new();
    /// <summary>Each texture's own picture size (entity skins: their UV space).</summary>
    public readonly Dictionary<string, (int w, int h)> Size = new();
    public int Layer(string name) => name != null && layer.TryGetValue(name, out int l) ? l : 0;
    public bool Has(string name) => name != null && layer.ContainsKey(name);
    public string NameOf(int layerIndex) => layerIndex >= 1 && layerIndex <= Names.Count ? Names[layerIndex - 1] : null;
    internal void Add(string name) { Names.Add(name); layer[name] = Names.Count; }
}

public static class TextureFolders
{
    /// <param name="layerSize">layer size for block / item pictures (0: the first picture's size); entities: 0 = the largest skin, power of two</param>
    public static TextureSet Load(string kind, string folder, string defsFile, int layerSize, bool skins, string legacyAtlas = null)
    {
        var set = new TextureSet { Kind = kind };
        string defsPath = AssetPaths.Get(defsFile), dir = AssetPaths.Get(folder);
        string text = File.Exists(defsPath) ? File.ReadAllText(defsPath) : null;
        if (!Directory.Exists(dir) && text != null && text.TrimStart().StartsWith("texture_size:") && legacyAtlas != null) return LoadLegacy(set, defsPath, legacyAtlas);
        // the list: the definitions file, else every PNG of the folder by name
        if (text != null && text.Trim().Length > 0)
            foreach (var e in DefinitionFile.Load(defsPath, "textures"))
            {
                string n = DefinitionFile.Str(e, "name");
                if (n.Length == 0) throw new InvalidDataException($"{defsFile}: a texture without a name");
                if (set.Has(n)) throw new InvalidDataException($"{defsFile}: texture '{n}' is listed twice");
                set.Add(n);
            }
        else if (Directory.Exists(dir)) foreach (var f in Directory.GetFiles(dir, "*.png").OrderBy(f => f, StringComparer.Ordinal)) set.Add(Path.GetFileNameWithoutExtension(f));
        // the pictures
        var pics = new ImageResult[set.Names.Count];
        for (int i = 0; i < pics.Length; i++)
        {
            string p = Path.Combine(dir, set.Names[i] + ".png");
            if (!File.Exists(p)) { Console.Error.WriteLine($"warning: {kind} texture '{set.Names[i]}' has no file {folder}/{set.Names[i]}.png (shows as a checkerboard)"); continue; }
            using var s = File.OpenRead(p); pics[i] = ImageResult.FromStream(s, ColorComponents.RedGreenBlueAlpha);
            set.Size[set.Names[i]] = (pics[i].Width, pics[i].Height);
        }
        int w = layerSize, h = layerSize;
        if (skins)
        {   // entity skins: layers as big as the largest skin (a power of two, at most 256)
            int m = 16; foreach (var p in pics) if (p != null) m = Math.Max(m, Math.Max(p.Width, p.Height));
            w = h = Math.Min(256, (int)BitOperationsCeil(m));
        }
        else if (w <= 0) { var first = pics.FirstOrDefault(p => p != null); w = first?.Width ?? 16; h = first?.Height ?? 16; }
        set.W = w; set.H = h; set.Count = set.Names.Count + 1;
        set.Layers = new byte[w * h * 4 * set.Count];
        for (int l = 0; l < set.Count; l++) Checker(set.Layers, l, w, h);
        for (int i = 0; i < pics.Length; i++)
        {
            var img = pics[i]; if (img == null) continue; int l = i + 1, o = l * w * h * 4;
            if (!skins) Array.Clear(set.Layers, o, w * h * 4);
            if (skins && (img.Width > w || img.Height > h)) { Console.Error.WriteLine($"warning: entity skin '{set.Names[i]}' is larger than {w}x{h}: scaled down"); img = Scale(img, w, h); set.Size[set.Names[i]] = (w, h); }
            else if (skins) Array.Clear(set.Layers, o, w * h * 4);
            else if (img.Width != w || img.Height != h) img = Scale(img, w, h);
            // the picture at the top-left of the layer (image row y -> layer row h - 1 - y)
            for (int y = 0; y < img.Height; y++) Buffer.BlockCopy(img.Data, y * img.Width * 4, set.Layers, o + ((h - 1 - y) * w) * 4, img.Width * 4);
        }
        return set;
    }
    static double BitOperationsCeil(int m) { int p = 1; while (p < m) p <<= 1; return p; }

    static TextureSet LoadLegacy(TextureSet set, string defsPath, string atlas)
    {
        var tdef = TextureDefinitionFile.Load(defsPath);
        set.W = tdef.Width; set.H = tdef.Height;
        set.Layers = AtlasLoader.LoadLayers(AssetPaths.Get(atlas), tdef, out set.Count);
        // names by old id (the layer stays the id); ids without a texture get a placeholder name
        var byId = tdef.Entries.ToDictionary(e => e.id, e => e.name);
        for (int id = 1; id < set.Count; id++) { set.Add(byId.TryGetValue(id, out var n) && !set.Has(n) ? n : "#" + id); set.Size[set.Names[^1]] = (set.W, set.H); }
        return set;
    }

    static ImageResult Scale(ImageResult img, int w, int h)
    {   // nearest neighbour (pixel art stays sharp; going down by whole factors it averages instead)
        var d = new byte[w * h * 4]; int fx = img.Width / w, fy = img.Height / h;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (fx >= 2 && fy >= 2 && img.Width % w == 0 && img.Height % h == 0)
                {
                    int r = 0, g = 0, b = 0, a = 0;
                    for (int sy = 0; sy < fy; sy++) for (int sx = 0; sx < fx; sx++) { int s = ((y * fy + sy) * img.Width + x * fx + sx) * 4; int al = img.Data[s + 3]; r += img.Data[s] * al; g += img.Data[s + 1] * al; b += img.Data[s + 2] * al; a += al; }
                    int o = (y * w + x) * 4; if (a > 0) { d[o] = (byte)(r / a); d[o + 1] = (byte)(g / a); d[o + 2] = (byte)(b / a); } d[o + 3] = (byte)(a / (fx * fy) >= 128 ? 255 : 0);
                }
                else { int s = ((y * img.Height / h) * img.Width + x * img.Width / w) * 4; Buffer.BlockCopy(img.Data, s, d, (y * w + x) * 4, 4); }
            }
        return new ImageResult { Width = w, Height = h, Data = d, Comp = ColorComponents.RedGreenBlueAlpha, SourceComp = ColorComponents.RedGreenBlueAlpha };
    }
    static void Checker(byte[] d, int layer, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int o = ((layer * h + y) * w + x) * 4; bool m = ((x * 2 / w) + (y * 2 / h)) % 2 == 0;
                d[o] = (byte)(m ? 255 : 0); d[o + 1] = 0; d[o + 2] = (byte)(m ? 255 : 0); d[o + 3] = 255;
            }
    }
}
