namespace CubePlanet;

/// <summary>
/// Work given to another core that the game's own thread needs later. If nobody has begun it by then, the game does it itself and never stands in the line for a thread: the far terrain and the lakes queue hundreds of
/// jobs for the same threads, and .NET adds about one a second when all are busy, so waiting for one's turn froze the game for a second at a time.
/// </summary>
public sealed class Side
{
    readonly Action work; readonly ManualResetEventSlim done = new(); int begun; Exception error;
    public Side(Action work) { this.work = work; ThreadPool.UnsafeQueueUserWorkItem(_ => Try(), null); }
    bool Try() { if (Interlocked.Exchange(ref begun, 1) != 0) return false; try { work(); } catch (Exception e) { error = e; } finally { done.Set(); } return true; }
    public bool IsCompleted => done.IsSet;
    /// <summary>Done when this returns: by this thread, if no other has begun.</summary>
    public void Now() { if (!Try()) done.Wait(); if (error != null) throw new AggregateException(error); }
}
