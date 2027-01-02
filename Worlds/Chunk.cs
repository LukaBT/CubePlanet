namespace CubePlanet;

/// <summary>A 32^3 block chunk of one band face (or of the Cartesian core when core = true) with its meshes and thread claims.</summary>
public class Chunk
{
    public long key; public int band, face, cx, cy, cz;
    public ushort[] d; public bool dirty = true, built, emp, solid, core, empty; // d = block IDs (2 bytes), index x + 32 * (z + 32 * y)
    public int gst; public bool gfail; // generation claim: 0 free, 1 claimed by a worker or the main thread; gfail = a worker threw, the main thread retries
    public Mesh mesh, wmesh, cmesh; // cmesh: the coarse mesh drawn far away (ChunkMeshes.CoarseDist)
    public double mx, my, mz, cr;
    public List<long> wait;
    public int[] cc;
    public SnowCover.Laid snow; // the snow that is laid out in it (SnowCover; null: not looked at, or no place for any)
    public ushort[] st;        // state words (BlockStates), null while every block of the chunk is in its default state
    public long waitStamp = -1;
    public int mst;            // mesh claim: 0 idle, 1 a worker is meshing it
    public bool bare;          // made as on the first day, whatever was changed in it (Built)
    public bool relight;       // re-mesh in the background (a neighbour it was waiting for appeared, light near an edit, flowing water)
    public bool urgent;        // a player edit: re-meshed by the workers before anything else (the old mesh stays until the new one is ready)
    public double shownAt;     // when its last mesh from a worker was put in place (ms)
    public int ver;            // bumped by every block change: a background mesh started before a change is redone
    public int readyWait;      // frames spent waiting for neighbour data before meshing
    public bool mfail;         // background mesh threw: retry on the main thread
    /// <summary>Holds a block giving off light ("light_level": Sea Lantern, Ceiling / Street Light, lava, magma): the mesher lights round it
    /// (cached per version: a change of its blocks looks again).</summary>
    public bool HasLight() { Look(); return hasLight; }
    /// <summary>Holds a block of the power or rotation grid (GridCache keeps those when the chunk goes). Nearly always known from its meshing, on a
    /// worker: looked for when it was dropped, on the main thread, flying fast cost 4 ms a frame and 40 ms in one.</summary>
    public bool HasGrid() { Look(); return hasGrid; }
    void Look()
    {
        var dd = d; if (dd == null) { hasLight = hasGrid = false; return; }
        int v = ver; if (Volatile.Read(ref lookVer) == v) return;
        bool grid = false, lit = false; int last = 0; List<int> l = null; // (runs of one block: looked up once)
        for (int i = 0; i < dd.Length; i++) { int id = dd[i]; if (id != last) { last = id; lit = LIGHTL[id] > 0; if (GridCache.IsGridId(id)) grid = true; } if (lit) (l ??= new()).Add(i); }
        lights = l?.ToArray() ?? Array.Empty<int>(); hasLight = l != null; hasGrid = grid; Volatile.Write(ref lookVer, v);
    }
    int lookVer = int.MinValue; bool hasLight, hasGrid; int[] lights = Array.Empty<int>();
    /// <summary>The cells (indices in d) of its blocks giving off light.</summary>
    public int[] Lights() { Look(); return lights; }
}
