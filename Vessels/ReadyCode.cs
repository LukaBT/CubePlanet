using System.Reflection;

namespace CubePlanet;

/// <summary>
/// The code of what happens all at once and for the first time in the middle of a game (a blast, a crash, a ship falling apart) compiled while the
/// world loads, in the background: compiled as it was first met, a Starship blown up spent half of its slow frames on that. (Methods with loops are
/// compiled optimised from the start: TieredCompilationQuickJitForLoops in the project file; the rest are quick to compile.)
/// </summary>
public static class ReadyCode
{
    static int started;
    static readonly Type[] Of =
    {
        typeof(Explosions), typeof(VesselSplit), typeof(VesselPhysics), typeof(VesselContacts), typeof(FastImpacts), typeof(Buoyancy), typeof(VesselEditing), typeof(VesselDocking),
        typeof(Joints), typeof(EngineGroups), typeof(WheelPhysics), typeof(Rotors), typeof(Propulsion), typeof(Vessel), typeof(VesselMesh), typeof(VesselLight), typeof(VesselWater), typeof(GasRooms),
    };
    /// <summary>Methods compiled, and the time it took (ms).</summary>
    public static int Methods; public static double Ms;
    public static void Start()
    {
        if (Interlocked.Exchange(ref started, 1) != 0) return;
        new Thread(() =>
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); foreach (var t in Of) Make(t);
            Ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "ready code" }.Start();
    }
    static void Make(Type t)
    {
        const BindingFlags all = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        if (t.ContainsGenericParameters) return;
        foreach (var m in t.GetMethods(all))
        {
            if (m.IsAbstract || m.ContainsGenericParameters || m.GetMethodBody() == null) continue;
            try { System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(m.MethodHandle); Methods++; } catch { } // (one that can't be is compiled when it is met)
        }
        foreach (var n in t.GetNestedTypes(all)) Make(n); // (its lambdas and iterators too)
    }
}
