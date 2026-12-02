using Silk.NET.Vulkan;

namespace CubePlanet;

/// <summary>
/// GPU time per part of a frame (Vulkan timestamp queries; nothing under Direct3D 11): Mark(i) writes a timestamp when the GPU finishes the
/// work recorded before it; a frame's results are read when its fence has passed (FIF frames later). Totals in <see cref="Ms"/> (segment i =
/// from mark i-1 to mark i), counted frames in <see cref="Frames"/>. The bench prints them.
/// </summary>
public static unsafe partial class Gpu
{
    public static readonly string[] GpuSegName = { "", "shadows", "terrain", "lod+sky+entities", "water+glass", "scene end", "clouds", "bloom", "composite", "ui" };
    public const int Marks = 10;
    public static readonly double[] GpuMs = new double[Marks]; public static long GpuFrames;
    static QueryPool[] qpools; static readonly bool[] qused = new bool[FIF]; static double tsPeriod; static bool tsOk;

    static void TimerInit()
    {
        vk.GetPhysicalDeviceProperties(phys, out var props); tsPeriod = props.Limits.TimestampPeriod; tsOk = tsPeriod > 0 && props.Limits.TimestampComputeAndGraphics;
        if (!tsOk) return;
        qpools = new QueryPool[FIF];
        for (int i = 0; i < FIF; i++)
        {
            var ci = new QueryPoolCreateInfo { SType = StructureType.QueryPoolCreateInfo, QueryType = QueryType.Timestamp, QueryCount = Marks };
            vk.CreateQueryPool(dev, &ci, null, out qpools[i]);
        }
    }
    /// <summary>At the start of a frame's command buffer (its fence has passed): collect what that frame slot measured last time, then reset.</summary>
    static void TimerFrameStart()
    {
        if (qpools == null) { if (!tsOk && tsPeriod == 0) TimerInit(); if (qpools == null) return; }
        if (qused[fi])
        {
            var r = stackalloc ulong[Marks * 2];
            if (vk.GetQueryPoolResults(dev, qpools[fi], 0, Marks, (nuint)(Marks * 16), r, 16, (QueryResultFlags)(1 | 4) /* 64-bit, with availability */) == Result.Success)
            {
                bool all = true; for (int i = 0; i < Marks; i++) if (r[i * 2 + 1] == 0) { all = false; break; }
                if (all) { for (int i = 1; i < Marks; i++) GpuMs[i] += (r[i * 2] - r[(i - 1) * 2]) * tsPeriod * 1e-6; GpuFrames++; }
            }
        }
        vk.CmdResetQueryPool(cb, qpools[fi], 0, Marks); qused[fi] = false;
        Mark(0);
    }
    /// <summary>Timestamp i (0..Marks-1) after the work recorded so far.</summary>
    public static void Mark(int i)
    {
        if (Dx.On || qpools == null || !frameOn) return;
        vk.CmdWriteTimestamp(cb, PipelineStageFlags.BottomOfPipeBit, qpools[fi], (uint)i);
        if (i == Marks - 1) qused[fi] = true;
    }
}
