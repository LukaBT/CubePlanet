using System.Diagnostics;
using Silk.NET.Vulkan;

namespace CubePlanet;

/// <summary>Outline of the targeted block.</summary>
public static class Highlight
{
    public static RayHit TG;
    /// <summary>The targeted vessel block (world corners, see Vessels.CellCorners) when it is nearer than any planet block; else null.</summary>
    public static V3[] VT;
    /// <summary>The vessel block VT outlines (its HUD line), or null.</summary>
    public static BlockPos? VP;
    internal static readonly float[] hlV = new float[24]; internal static readonly V3[] hlP = new V3[8];

    // ---------- marks: outlined cells for a few seconds (what assembling would take, the block that stops it) ----------
    sealed class MarkBox { public V3[] Corners; public float R, G, B; public long Until; }
    static readonly List<MarkBox> marks = new();
    public static void Mark(V3[] corners, float r, float g, float b, double secs) => marks.Add(new MarkBox { Corners = corners, R = r, G = g, B = b, Until = Environment.TickCount64 + (long)(secs * 1000) });
    public static void ClearMarks() => marks.Clear();
    public static int MarkCount => marks.Count;
    /// <summary>World corners of a planet cell (bit 0: x, bit 1: y, bit 2: z).</summary>
    public static V3[] CellCorners(BlockPos p)
    {
        var o = new V3[8];
        for (int i = 0; i < 8; i++)
        {
            int ix = i & 1, iy = (i >> 1) & 1, iz = (i >> 2) & 1;
            if (p.Core) o[i] = new V3(p.X + ix, p.Y + iy, p.Z + iz);
            else { Band B = bands[p.B]; o[i] = GpA(p.F, -PI / 4 + (p.Z + iz) * B.d, -PI / 4 + (p.X + ix) * B.d, B.inner + p.Y + iy); }
        }
        return o;
    }
    static void DrawBox(V3[] w, float r, float g, float b, float fill, double grow)
    {
        double cx = 0, cy = 0, cz = 0;
        for (int i = 0; i < 8; i++) { hlP[i] = new V3(w[i].X - C.x, w[i].Y - C.y, w[i].Z - C.z); cx += hlP[i].X; cy += hlP[i].Y; cz += hlP[i].Z; }
        cx /= 8; cy /= 8; cz /= 8;
        // the outline's corner order (bit 0, bit 1, bit 2) is (z, x, y) for planet cells: the same 8 corners, so the same index list works
        for (int i = 0; i < 8; i++) { hlV[i * 3] = (float)(cx + (hlP[i].X - cx) * grow); hlV[i * 3 + 1] = (float)(cy + (hlP[i].Y - cy) * grow); hlV[i * 3 + 2] = (float)(cz + (hlP[i].Z - cz) * grow); }
        Gpu.Bind(pHlTri); Gpu.PushK(r, g, b, fill); Gpu.DrawDynamicIndexed(hlV, 24, hlIdx, 36, 0);
        Gpu.Bind(pHlLine); Gpu.PushK(r * .2f, g * .2f, b * .2f, .9f); Gpu.DrawDynamicIndexed(hlV, 24, hlIdx, 24, 36);
    }
    internal static void DrawMarks()
    {
        if (marks.Count == 0) return;
        long now = Environment.TickCount64; marks.RemoveAll(m => m.Until < now);
        V3 cam = new(C.x, C.y, C.z);
        foreach (var m in marks) if ((m.Corners[0] - cam).Len < 400) DrawBox(m.Corners, m.R, m.G, m.B, .22f, 1.02);
    }

    /// <summary>The outline's corners from where the targeted vessel block is now (VP): the target is found every other frame, and corners
    /// kept from then were left behind by a fast vessel in the frame between (25 m at 1.5 km/s: the outline flickered).</summary>
    public static void Refresh()
    {
        if (VP is not { } vp) { VT = null; return; }
        VT = vp.Vessel is { } v && v.Get(vp.X, vp.Y, vp.Z) != 0 ? Vessels.CellCorners(v, vp.X, vp.Y, vp.Z) : null;
    }

    internal static void DrawHighlight()
    {
        DrawMarks(); Hologram.Draw(); Refresh(); if (Sheets.Aimed(out var spot, out int held)) DrawBox(Sheets.Corners(spot, Math.Max(.06, Sheets.Thick(held))), .45f, .85f, 1f, .4f, 1.0); // (a plate in the hand: where it goes)
        if (VT != null) { DrawBox(VT, 1f, 1f, 1f, .16f, 1.012); return; }
        if (TG == null) return;
        double cx = 0, cy = 0, cz = 0; var sb = BlockBox.Bounds(Sheets.Is(TG.id) ? CollisionOf(TG.id, TG.state) : SelectionOf(TG.id, TG.state)); // outline the selection boxes (their bounding box)
        for (int i = 0; i < 8; i++)
        {
            V3 o;
            if (TG.core) o = new V3(TG.ci + ((i & 1) != 0 ? sb.X1 : sb.X0), TG.cj + ((i & 2) != 0 ? sb.Y1 : sb.Y0), TG.ck + ((i & 4) != 0 ? sb.Z1 : sb.Z0));
            else { Band B = bands[TG.bi]; o = GpA(TG.f, -PI / 4 + (TG.bz + ((i & 1) != 0 ? sb.Z1 : sb.Z0)) * B.d, -PI / 4 + (TG.bx + ((i & 2) != 0 ? sb.X1 : sb.X0)) * B.d, B.inner + TG.by + ((i & 4) != 0 ? sb.Y1 : sb.Y0)); }
            hlP[i] = new V3(o.X - C.x, o.Y - C.y, o.Z - C.z); cx += hlP[i].X; cy += hlP[i].Y; cz += hlP[i].Z;
        }
        cx /= 8; cy /= 8; cz /= 8;
        for (int i = 0; i < 8; i++) { hlV[i * 3] = (float)(cx + (hlP[i].X - cx) * 1.012); hlV[i * 3 + 1] = (float)(cy + (hlP[i].Y - cy) * 1.012); hlV[i * 3 + 2] = (float)(cz + (hlP[i].Z - cz) * 1.012); }
        Gpu.Bind(pHlTri); Gpu.PushK(1f, 1f, 1f, .16f); Gpu.DrawDynamicIndexed(hlV, 24, hlIdx, 36, 0);
        Gpu.Bind(pHlLine); Gpu.PushK(0f, 0f, 0f, .9f); Gpu.DrawDynamicIndexed(hlV, 24, hlIdx, 24, 36);
    }
}
