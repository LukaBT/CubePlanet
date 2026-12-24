namespace CubePlanet;

/// <summary>
/// Sign and Sign Post (VESSELS.md section 22): right click to write on it (up to <see cref="MaxLines"/> lines of <see cref="MaxChars"/>,
/// capitals, the HUD's 5x7 letters); the text is drawn on its front (MovingParts.AddSigns), as large as fits the board. Number "size": how
/// many blocks wide its lettering may run (a builder's street and district names: 3 makes a board's text run 3 blocks wide, centred on it).
/// The text is the block entity's <see cref="BlockEntity.Text"/>.
/// </summary>
public sealed class SignBehavior : BlockBehavior
{
    public const int MaxLines = 4, MaxChars = 24;
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override bool Usable => true;
    public override bool OnUse(BlockPos p, int id, int state)
    {
        var e = BlockStates.EntityOrNew(p, id); if (e == null) return false;
        UI.OpenSign(e, id); return true;
    }
    public override string Describe(BlockEntity e) => e.Text.Length > 0 ? "SIGN: " + e.Text.Replace("\n", " / ") : "SIGN: RIGHT CLICK TO WRITE ON IT";
    public static bool IsSign(int id) => id > 0 && BEH[id] is SignBehavior;
    public static string[] Lines(BlockEntity e) { var t = e.Text; return t.Length == 0 ? Array.Empty<string>() : t.ToUpperInvariant().Split('\n'); }

    /// <summary>Its letters: each a quad (block-local corners: bottom left, top left, top right, bottom right) and its glyph's texture.</summary>
    public static IEnumerable<(V3 bl, V3 tl, V3 tr, V3 br, int tex)> Glyphs(BlockEntity e)
    {
        var lines = Lines(e); if (lines.Length == 0) yield break;
        var (mid, right, up, n, w, h) = Face(e);
        int longest = Math.Max(1, lines.Max(l => l.Length)); double s = Math.Min(w / (longest * .75), h / lines.Length); // a glyph's quad: 12 of its 16 pixels wide a letter
        for (int li = 0; li < lines.Length; li++)
        {
            string l = lines[li]; double ly = ((lines.Length - 1) / 2.0 - li) * s;
            for (int i = 0; i < l.Length; i++)
            {
                if (l[i] == ' ') continue; int tex = GameAssets.BlockTex("glyph_" + (int)l[i]); if (tex == 0) continue;
                V3 c = mid + right * ((i - (l.Length - 1) / 2.0) * s * .75) + up * ly, hr = right * (s / 2), hu = up * (s / 2);
                yield return (c - hr - hu, c - hr + hu, c + hr + hu, c + hr - hu, tex);
            }
        }
    }
    /// <summary>Its text changed: a vessel's sign is drawn in its mesh, made again where it is.</summary>
    public static void Changed(BlockEntity e) { if (e.Pos.V != 0 && e.Pos.Vessel is { } v) v.Redraw(e.Pos.X, e.Pos.Y, e.Pos.Z); }
    /// <summary>Where its lettering goes, in its cell's block-local coordinates (0..1): the middle of the board's front face, the way the
    /// text runs (right, as read from in front), up, out of the face, and the room for it (width, height).</summary>
    public static (V3 mid, V3 right, V3 up, V3 outN, double w, double h) Face(BlockEntity e)
    {
        var d = DEFS[e.BlockId]; var p = e.Pos; int st = p.State;
        V3 n = VesselPhysics.NorthDir(d, st); n = new V3(n.X, 0, n.Z); n = n.Len2 > 1e-9 ? M.Nrm(n) : new V3(0, 0, -1); // its front: the model's north (-z), turned
        V3 up = new(0, 1, 0), right = M.Cross(-n, up); // read from in front, looking along -n
        bool post = d.IdName == "sign_post";
        double front = post ? .05 : -.375, cy = post ? .7 : .5; // the board's front face, out from the middle of the cell (a wall sign's hangs at the back of it)
        double s = Math.Max(1, e.Num("size"));
        return (new V3(.5, cy, .5) + n * (front + .006), right, up, n, .86 * s, (post ? .42 : .52) * s);
    }
}
