namespace CubePlanet;

/// <summary>16^3 cells of a vessel: block ids, state words (null while all are 0) and how many cells are not air.</summary>
public sealed class VesselChunk
{
    public const int S = 16;
    public readonly int CX, CY, CZ;
    public readonly ushort[] Ids = new ushort[S * S * S];
    public ushort[] St;
    public int Count;
    public VesselChunk(int cx, int cy, int cz) { CX = cx; CY = cy; CZ = cz; }
    public static int Index(int x, int y, int z) => (x & 15) + S * ((z & 15) + S * (y & 15));
}

/// <summary>
/// A set of blocks cut out of the planet grid that moves as one rigid body (VESSELS.md). It has its own grid of true 1 m cubes, kept as sparse
/// 16^3 chunks: cell (x, y, z) is block-local east, up, south as it was on the planet when it was assembled. Its frame: the world position of
/// local point (0, 0, 0) and the world directions of the local axes (orthonormal; they may be left-handed, the planet grid can be).
/// Mass, centre of mass and inertia are running sums, updated per cell change.
/// </summary>
public sealed class Vessel
{
    public int Id; public string Name = "Vessel";
    public readonly Dictionary<long, VesselChunk> Chunks = new();
    /// <summary>Block entities of cells (chests, tanks), by <see cref="CellKey"/>. Their Pos is where the block was on the planet.</summary>
    public readonly Dictionary<long, BlockEntity> Ents = new();
    /// <summary>kg each block entity cell is counted with in the sums (its contents change without a cell change: <see cref="RefreshContents"/>).</summary>
    readonly Dictionary<long, double> entMass = new();
    /// <summary>The seated player (body + everything carried), counted at the seat's cell.</summary>
    public double RiderMass; int rx, ry, rz;
    public V3 Pos, Ex = new(1, 0, 0), Ey = new(0, 1, 0), Ez = new(0, 0, 1);
    /// <summary>Velocity of the centre of mass and angular velocity (rad/s about a world axis), both in the planet-centred world frame.</summary>
    public V3 Vel, AngVel;
    /// <summary>Its acceleration from every force but gravity (thrust, drag; world frame, m/s^2), set by each physics step: what makes
    /// the gravity felt aboard (VesselPhysics.FeltAt).</summary>
    public V3 Accel;
    /// <summary>Its orbit while above the ground's reach (VesselPhysics.OnRails), else null.</summary>
    public Kepler.Rail Rail;
    /// <summary>Not simulated: resting on the ground with no engine burning (every vessel starts so when assembled). Woken by thrust,
    /// staging, splitting.</summary>
    public bool Asleep = true;
    /// <summary>Flight controls: throttle 0..1, SAS (hold attitude), steering -1..1 about the local x (pitch), z (yaw) and y (roll) axes.</summary>
    public double Throttle; public bool Sas = true; public double Pitch, Yaw, Roll;
    /// <summary>RCS translation command -1..1 along the local x, y, z axes.</summary>
    public V3 Trans;
    /// <summary>Ignited engines (cell keys); they burn at the throttle until their propellant runs out.</summary>
    public readonly HashSet<long> Engines = new();
    internal VesselPhysics.Info InfoCache; internal double SleepT;
    /// <summary>Where it was assembled: planet cell of local (0, 0, 0); Home = it has not moved since (it can be put back block for block).</summary>
    public bool Home; public int HomeB, HomeF, HomeX, HomeY, HomeZ;
    public int Count;
    public int MinX = int.MaxValue, MinY = int.MaxValue, MinZ = int.MaxValue, MaxX = int.MinValue, MaxY = int.MinValue, MaxZ = int.MinValue;
    /// <summary>Goes up with every cell change (the drawn mesh is rebuilt when it differs).</summary>
    public int Ver;
    internal int MeshVer = -1; internal List<VesselMesh.LQ> Mesh;

    // ---------- cells ----------
    public static long CellKey(int x, int y, int z) => ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);
    VesselChunk ChunkOf(int x, int y, int z, bool make)
    {
        int cx = x >> 4, cy = y >> 4, cz = z >> 4; long k = CellKey(cx, cy, cz);
        if (Chunks.TryGetValue(k, out var c) || !make) return c;
        c = new VesselChunk(cx, cy, cz); Chunks[k] = c; return c;
    }
    public int Get(int x, int y, int z) => ChunkOf(x, y, z, false) is { } c ? c.Ids[VesselChunk.Index(x, y, z)] : 0;
    public int StateAt(int x, int y, int z) => ChunkOf(x, y, z, false) is { St: { } st } ? st[VesselChunk.Index(x, y, z)] : 0;
    public BlockEntity Entity(int x, int y, int z) => Ents.TryGetValue(CellKey(x, y, z), out var e) ? e : null;
    public static (int x, int y, int z) Unkey(long k) => ((int)(k >> 42) << 11 >> 11, (int)((k >> 21) & 0x1FFFFF) << 11 >> 11, (int)(k & 0x1FFFFF) << 11 >> 11);
    /// <summary>Its cell as a block position (behaviours, block entities).</summary>
    public BlockPos At(int x, int y, int z) => BlockPos.InVessel(Id, x, y, z);
    /// <summary>In <see cref="Vessels.All"/>: its block entities are in BlockStates.entities too, by their vessel cell's key, so they tick and
    /// are found like the planet's.</summary>
    internal bool Listed;

    /// <summary>Sets a cell (id 0 = air), its state word and block entity; keeps the mass sums.</summary>
    public void Set(int x, int y, int z, int id, int state = 0, BlockEntity e = null)
    {
        var c = ChunkOf(x, y, z, id != 0); if (c == null) return;
        int i = VesselChunk.Index(x, y, z); long key = CellKey(x, y, z);
        int old = c.Ids[i];
        if (old != 0) { AddMass(x, y, z, -(entMass.TryGetValue(key, out double em) ? em : CellMass(old, null))); c.Count--; Count--; }
        if (Ents.Remove(key, out var was) && Listed && BlockStates.entities.TryGetValue(At(x, y, z).Key, out var g) && g == was) BlockStates.entities.Remove(At(x, y, z).Key);
        entMass.Remove(key);
        c.Ids[i] = (ushort)id;
        if (state != 0) (c.St ??= new ushort[VesselChunk.S * VesselChunk.S * VesselChunk.S])[i] = (ushort)state; else if (c.St != null) c.St[i] = 0;
        if (id != 0)
        {
            double m = CellMass(id, e);
            if (e != null) { Ents[key] = e; entMass[key] = m; if (Id != 0) e.Pos = At(x, y, z); if (Listed) BlockStates.entities[e.Pos.Key] = e; }
            AddMass(x, y, z, m); c.Count++; Count++;
            MinX = Math.Min(MinX, x); MinY = Math.Min(MinY, y); MinZ = Math.Min(MinZ, z); MaxX = Math.Max(MaxX, x); MaxY = Math.Max(MaxY, y); MaxZ = Math.Max(MaxZ, z);
        }
        else if (c.Count == 0) Chunks.Remove(CellKey(c.CX, c.CY, c.CZ));
        Ver++; if (Listed) { Interlocked.Increment(ref BlockAccess.EditVer); GasRooms.Edited(-Id, 0, x, y, z); }
    }
    /// <summary>Sets a cell as a block position does (BlockPos.Set): its block entity stays when the block does not change.</summary>
    public void SetKeep(int x, int y, int z, int id, int state)
    {
        var e = Entity(x, y, z); int old = Get(x, y, z);
        Set(x, y, z, id, state, e?.BlockId == id ? e : null);
        if (GridCache.IsGridId(id) || GridCache.IsGridId(old)) EnergyNet.Changed();
    }
    /// <summary>Changes only the state word of a cell (doors, facing, a machine's part).</summary>
    public void SetState(int x, int y, int z, int state)
    {
        var c = ChunkOf(x, y, z, false); if (c == null) return; int i = VesselChunk.Index(x, y, z);
        if (state != 0) (c.St ??= new ushort[VesselChunk.S * VesselChunk.S * VesselChunk.S])[i] = (ushort)state; else if (c.St != null) c.St[i] = 0;
        Ver++; if (Listed) { Interlocked.Increment(ref BlockAccess.EditVer); GasRooms.Edited(-Id, 0, x, y, z); } // a door opening or closing
    }
    /// <summary>Gives a cell its block entity (made after the block was set); false when the cell holds another block.</summary>
    public bool Attach(int x, int y, int z, BlockEntity e)
    {
        if (Get(x, y, z) != e.BlockId) return false;
        long key = CellKey(x, y, z); double was = entMass.TryGetValue(key, out double w) ? w : CellMass(e.BlockId, null), now = CellMass(e.BlockId, e);
        AddMass(x, y, z, now - was); Ents[key] = e; entMass[key] = now;
        if (Id != 0) e.Pos = At(x, y, z); if (Listed) BlockStates.entities[e.Pos.Key] = e;
        return true;
    }
    public IEnumerable<(int x, int y, int z, int id, int state)> Cells()
    {
        foreach (var c in Chunks.Values)
            for (int i = 0; i < c.Ids.Length; i++)
                if (c.Ids[i] != 0) yield return (c.CX * 16 + (i & 15), c.CY * 16 + (i >> 8), c.CZ * 16 + ((i >> 4) & 15), c.Ids[i], c.St?[i] ?? 0);
    }

    /// <summary>Changes the kg a cell holds (propellant burnt) without changing the block: mass sums only.</summary>
    public void AdjustMass(int x, int y, int z, double dm)
    {
        AddMass(x, y, z, dm); long k = CellKey(x, y, z); if (entMass.ContainsKey(k)) entMass[k] += dm;
    }
    /// <summary>Recounts what the block entities hold (chests filled or emptied through their window, tanks): returns true if the mass changed.</summary>
    public bool RefreshContents()
    {
        bool changed = false;
        foreach (var (k, e) in Ents)
        {
            var (x, y, z) = Unkey(k);
            double now = CellMass(Get(x, y, z), e), was = entMass.TryGetValue(k, out double w) ? w : 0;
            if (Math.Abs(now - was) > 1e-9) { AddMass(x, y, z, now - was); entMass[k] = now; changed = true; }
        }
        return changed;
    }
    /// <summary>The seated player's kg at seat cell (x, y, z) (0: nobody seated).</summary>
    public void SetRider(double kg, int x, int y, int z)
    {
        if (RiderMass != 0) AddMass(rx, ry, rz, -RiderMass);
        RiderMass = kg; rx = x; ry = y; rz = z;
        if (kg != 0) AddMass(x, y, z, kg);
    }
    /// <summary>Shrinks the bounds to the cells there are (after cells left: splitting, breaking).</summary>
    public void RecomputeBounds()
    {
        MinX = MinY = MinZ = int.MaxValue; MaxX = MaxY = MaxZ = int.MinValue;
        foreach (var (x, y, z, _, _) in Cells()) { MinX = Math.Min(MinX, x); MinY = Math.Min(MinY, y); MinZ = Math.Min(MinZ, z); MaxX = Math.Max(MaxX, x); MaxY = Math.Max(MaxY, y); MaxZ = Math.Max(MaxZ, z); }
        if (Count == 0) MinX = MinY = MinZ = MaxX = MaxY = MaxZ = 0;
    }

    // ---------- mass ----------
    /// <summary>kg in one cell: the block (a multiblock's mass shared by its parts) and what its block entity holds (items, tank propellant).</summary>
    public static double CellMass(int id, BlockEntity e)
    {
        var d = id > 0 && id < DEFS.Length ? DEFS[id] : null; if (d == null) return 0;
        double m = d.Mass / Math.Max(1, d.Parts.Length);
        if (e != null) { foreach (var s in e.AllItems()) m += CubePlanet.Mass.Of(s); if (d.Vessel?.Tank != null) m += e.Num("fill"); }
        else if (d.Vessel?.Tank != null) m += d.State.Find("fill")?.DefNumber ?? 0; // a tank with no block entity yet holds its default (full)
        return m;
    }
    public double Mass; double sx, sy, sz, qxx, qyy, qzz, qxy, qxz, qyz; // sum m, sum m c, sum m c c^T (c = cell centre, local)
    void AddMass(int x, int y, int z, double m)
    {
        double cx = x + .5, cy = y + .5, cz = z + .5;
        Mass += m; sx += m * cx; sy += m * cy; sz += m * cz;
        qxx += m * cx * cx; qyy += m * cy * cy; qzz += m * cz * cz; qxy += m * cx * cy; qxz += m * cx * cz; qyz += m * cy * cz;
    }
    /// <summary>Centre of mass in local coordinates (cells are 1 m; cell (x, y, z) spans x..x+1).</summary>
    public V3 CoM => Mass > 0 ? new V3(sx / Mass, sy / Mass, sz / Mass) : new V3();
    /// <summary>Inertia tensor about the centre of mass in local axes (kg m^2): every cell a uniform 1 m cube.</summary>
    public double[,] Inertia()
    {
        V3 g = CoM; double m = Mass, self = Mass / 6;
        // about the local origin: sum m (|c|^2 1 - c c^T) + cube self-inertia; then the parallel axis theorem to the centre of mass
        double ixx = qyy + qzz + self - m * (g.Y * g.Y + g.Z * g.Z), iyy = qxx + qzz + self - m * (g.X * g.X + g.Z * g.Z), izz = qxx + qyy + self - m * (g.X * g.X + g.Y * g.Y);
        double ixy = -(qxy - m * g.X * g.Y), ixz = -(qxz - m * g.X * g.Z), iyz = -(qyz - m * g.Y * g.Z);
        return new[,] { { ixx, ixy, ixz }, { ixy, iyy, iyz }, { ixz, iyz, izz } };
    }

    // ---------- frame ----------
    public V3 ToWorld(double x, double y, double z) => Pos + Ex * x + Ey * y + Ez * z;
    public V3 ToWorld(V3 l) => ToWorld(l.X, l.Y, l.Z);
    public V3 ToLocal(V3 w) { V3 d = w - Pos; return new V3(M.Dot(d, Ex), M.Dot(d, Ey), M.Dot(d, Ez)); }
    public V3 DirToWorld(V3 l) => Ex * l.X + Ey * l.Y + Ez * l.Z;
    public V3 BoundsCentre => ToWorld((MinX + MaxX + 1) * .5, (MinY + MaxY + 1) * .5, (MinZ + MaxZ + 1) * .5);
    public double BoundsRadius => .5 * Math.Sqrt(Sq(MaxX - MinX + 1) + Sq(MaxY - MinY + 1) + Sq(MaxZ - MinZ + 1)) + .5;
    static double Sq(double v) => v * v;

    /// <summary>Inside one of the collision boxes of a vessel block (world point).</summary>
    public bool SolidAt(V3 w)
    {
        V3 l = ToLocal(w); int x = (int)Math.Floor(l.X), y = (int)Math.Floor(l.Y), z = (int)Math.Floor(l.Z);
        int id = Get(x, y, z); if (id == 0) return false;
        return Collides(id, HASVAR[id] ? StateAt(x, y, z) : 0, l.X - x, l.Y - y, l.Z - z);
    }
    public bool SelectsAt(V3 l, out int x, out int y, out int z)
    {
        x = (int)Math.Floor(l.X); y = (int)Math.Floor(l.Y); z = (int)Math.Floor(l.Z);
        int id = Get(x, y, z); if (id == 0) return false;
        return Selects(id, HASVAR[id] ? StateAt(x, y, z) : 0, l.X - x, l.Y - y, l.Z - z);
    }
}
