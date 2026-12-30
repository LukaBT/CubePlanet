using System.Runtime.InteropServices;

namespace CubePlanet;

/// <summary>
/// To the loudspeakers: Windows' own wave output (winmm; it follows the output one picks in Windows), four small pieces ahead (some 45 ms), filled by a thread of its own. No sound card, or it is pulled out: the game goes on without a word and
/// tries again every few seconds. Recording (<see cref="Record"/>, benches and tests) needs none: the frames themselves say how much time has passed.
/// </summary>
public static unsafe class SoundOut
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Format { public ushort Tag, Channels; public uint Rate, Bytes; public ushort Block, Bits, Extra; }
    [StructLayout(LayoutKind.Sequential)] struct Header { public IntPtr Data; public uint Length, Recorded; public IntPtr User; public uint Flags, Loops; public IntPtr Next, Reserved; }
    [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, uint device, ref Format f, IntPtr call, IntPtr user, uint flags);
    [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, Header* p, uint size);
    [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, Header* p, uint size);
    [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, Header* p, uint size);
    [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);
    const int Pieces = 4, Piece = 540; const uint Done = 1, ByEvent = 0x50000;
    static Thread thread; static volatile bool stop; /** <summary>Is there something to hear it with?</summary> */ public static volatile bool Works; static List<float> tape; static string tapeTo; static double owed; static float[] piece = new float[9600];

    public static void Start() { if (thread != null || !OperatingSystem.IsWindows()) return; stop = false; thread = new Thread(Run) { IsBackground = true, Name = "sound", Priority = ThreadPriority.Highest }; thread.Start(); }
    public static void Stop() { stop = true; thread?.Join(1000); thread = null; }
    static void Run()
    {
        while (!stop) { try { Play(); } catch (Exception x) when (x is DllNotFoundException or EntryPointNotFoundException) { return; } Works = false; for (int i = 0; i < 30 && !stop; i++) Thread.Sleep(100); }
    }
    static void Play()
    {
        using var ready = new AutoResetEvent(false); var f = new Format { Tag = 1, Channels = 2, Rate = Mixer.Rate, Bytes = Mixer.Rate * 4, Block = 4, Bits = 16 }; if (waveOutOpen(out IntPtr h, 0xFFFFFFFF, ref f, ready.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, ByEvent) != 0) return;
        uint size = (uint)sizeof(Header); var hs = (Header*)NativeMemory.AllocZeroed(size * Pieces); var data = (short*)NativeMemory.AllocZeroed(Pieces * Piece * 4); var mix = new float[Piece * 2]; bool good = true;
        for (int i = 0; i < Pieces; i++) { hs[i].Data = (IntPtr)(data + i * Piece * 2); hs[i].Length = Piece * 4; good &= waveOutPrepareHeader(h, hs + i, size) == 0; hs[i].Flags |= Done; }
        long last = Environment.TickCount64; Works = good; while (good && !stop)
        {
            bool any = false; for (int i = 0; i < Pieces && good; i++)
            {
                if ((Volatile.Read(ref hs[i].Flags) & Done) == 0) continue; any = true; Mixer.Render(mix, Piece); short* o = data + i * Piece * 2; for (int k = 0; k < Piece * 2; k++) o[k] = (short)(mix[k] * 32000); hs[i].Flags &= ~Done; good = waveOutWrite(h, hs + i, size) == 0;
            }
            if (any) last = Environment.TickCount64; else if (Environment.TickCount64 - last > 2000) break; ready.WaitOne(20); // (nothing taken for two seconds: that output is gone)
        }
        waveOutReset(h); for (int i = 0; i < Pieces; i++) waveOutUnprepareHeader(h, hs + i, size); waveOutClose(h); NativeMemory.Free(hs); NativeMemory.Free(data);
    }

    // ---------- on a tape (benches, tests)
    public static bool Taping => tape != null;
    public static void Record(string path) { tape = new(); tapeTo = path; owed = 0; }
    /// <summary>What was heard in these seconds, onto the tape.</summary>
    public static void Passed(double dt) { if (tape == null) return; owed += dt * Mixer.Rate; while (owed >= 1) { int n = (int)Math.Min(owed, 512); Mixer.Render(piece, n); for (int i = 0; i < n * 2; i++) tape.Add(piece[i]); owed -= n; } }
    public static float[] Finish() { var t = tape?.ToArray(); tape = null; if (t != null && tapeTo != null) Wav.Write(tapeTo, t); return t; }
}
