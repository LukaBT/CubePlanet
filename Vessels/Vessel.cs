namespace CubePlanet;

/// <summary>16^3 cells of a vessel: block ids, state words (null while all are 0) and how many cells are not air.</summary>
public sealed class VesselChunk
{
    public const int S = 16;
    public readonly int CX, CY, CZ;
    /// <summary>Its blocks. A loose moon's chunk works them out when first asked (<see cref="LooseMoon.Fill"/>): most of its inside never is.</summary>
    public ushort[] Ids => ids ?? Dig(); ushort[] ids;
    /// <summary>A loose moon's chunk that nobody has changed: plain ground, nothing in it that works, shines or holds anything. Full: solid all through.</summary>
    public bool Natural; public readonly bool Full; readonly LooseMoon from;
    ushort[] Dig() { var a = new ushort[S * S * S]; from.Fill(CX, CY, CZ, a); return Interlocked.CompareExchange(ref ids, a, null) ?? a; } // (asked by many threads at once: each gets the same)
    internal VesselChunk(LooseMoon rock, int cx, int cy, int cz, bool full) { (CX, CY, CZ) = (cx, cy, cz); from = rock; Natural = true; Full = full; Count = full ? S * S * S : 0; }
    /// <summary>Solid, and nobody has been in it.</summary>
    public bool Solid => Full && Natural;
    public ushort[] St;
    public int Count;
    public VesselChunk(int cx, int cy, int cz) { CX = cx; CY = cy; CZ = cz; ids = new ushort[S * S * S]; }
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
    /// <summary>Velocity of the centre of mass and angular velocity (rad/s about a world axis), both in the planet-centred world frame, whose axes are fixed to the ground: where the planet turns (<see cref="Turning"/>) its speed among the stars is another.</summary>
    public V3 Vel, AngVel;
    /// <summary>Its acceleration from every force but gravity (thrust, drag; world frame, m/s^2), set by each physics step: what makes
    /// the gravity felt aboard (VesselPhysics.FeltAt).</summary>
    public V3 Accel;
    /// <summary>The ground's push on it (m/s^2, world, smoothed: VesselPhysics), part of Accel: a vessel resting on the ground feels its weight
    /// aboard, not free fall.</summary>
    public V3 ContactAcc;
    /// <summary>How fast its spin changed in the last physics step (rad/s^2, world frame): torque, and the wobble of a body turning about
    /// other than a principal axis. With AngVel it makes the spin part of the gravity felt aboard (VesselPhysics.Spin).</summary>
    public V3 AngAcc;
    /// <summary>Its orbit while above the ground's reach (VesselPhysics.OnRails), else null.</summary>
    public Kepler.Rail Rail;
    /// <summary>Not simulated: resting on the ground with no engine burning (every vessel starts so when assembled). Woken by thrust,
    /// staging, splitting.</summary>
    /// <summary>Held up by the ground or another vessel in the last physics step (not saved).</summary>
    public bool Standing;
    public bool Asleep { get => asleep && Build == null || Rock != null || Build != null && Carrier is not { Asleep: false }; set => asleep = value; } bool asleep = true;
    /// <summary>A loose moon: it lies still in the middle of its world whatever lands on it, and what it is made of comes from its map (null: a vessel).</summary>
    public LooseMoon Rock;
    /// <summary>The builder that is still at work on it (<see cref="BuilderBehavior"/>; null: it is whole): it stays where it is, nobody sits in it, and what does not hold together yet stays together.</summary>
    public BlockEntity Build { get => build == null || BlockStates.entities.TryGetValue(build.Pos.Key, out var b) && b == build ? build : Left(); set => build = value; } BlockEntity build; internal bool Flies;
    /// <summary>Its builder is gone: what there is of it is nobody's, and flies on if it did.</summary>
    BlockEntity Left() { build = null; if (Flies) asleep = false; return null; }
    /// <summary>The ship whose builder is at work on it: until it is whole it goes where that one goes (<see cref="BuilderBehavior.Carry"/>), touches nothing and docks with nothing. Null: it is whole, or is built on the ground.</summary>
    public Vessel Carrier => build == null ? null : Build?.Pos.Vessel;
    /// <summary>The box of what was built on it over its ground (Beyond: a room reaching out of it is open).</summary>
    int bx0 = int.MaxValue, by0 = int.MaxValue, bz0 = int.MaxValue, bx1 = int.MinValue, by1 = int.MinValue, bz1 = int.MinValue;
    void Built(int x, int y, int z) { if (!Rock.Over(x, y - 3, z) && !Rock.Over(x, y, z) && !Rock.Over(x, y + 3, z)) return; bx0 = Math.Min(bx0, x); by0 = Math.Min(by0, y); bz0 = Math.Min(bz0, z); bx1 = Math.Max(bx1, x); by1 = Math.Max(by1, y); bz1 = Math.Max(bz1, z); }
    /// <summary>A loose moon gets its chunks, all at once.</summary>
    internal void Grown(IEnumerable<VesselChunk> made, int most)
    {
        double stone = CellMass(Blocks.Stone, null); foreach (var c in made)
        {
            Chunks[CellKey(c.CX, c.CY, c.CZ)] = c; Count += c.Count; double m = c.Count * stone, x = c.CX * 16 + 8, y = c.CY * 16 + 8, z = c.CZ * 16 + 8, s = 256 / 12.0; Mass += m; sx += m * x; sy += m * y; sz += m * z; // (as heavy as that much stone: no ship feels what its ores add)
            qxx += m * (x * x + s); qyy += m * (y * y + s); qzz += m * (z * z + s); qxy += m * x * y; qxz += m * x * z; qyz += m * y * z;
        }
        MinX = MinY = MinZ = SMinX = SMinY = SMinZ = -most - 1; MaxX = MaxY = MaxZ = SMaxX = SMaxY = SMaxZ = most; Ver++;
    }
    /// <summary>A chunk of a loose moon as it was saved, in place of the one its map gives.</summary>
    internal void Replace(int cx, int cy, int cz, ushort[] ids, ushort[] st, Func<int, int, int, int, BlockEntity> entity)
    {
        long k = CellKey(cx, cy, cz); if (!Chunks.TryGetValue(k, out var c)) Chunks[k] = c = new VesselChunk(cx, cy, cz) { Natural = false }; var d = c.Ids; c.Natural = false; int n = 0; for (int i = 0; i < d.Length; i++) { d[i] = ids[i]; if (ids[i] != 0) n++; } Count += n - c.Count; c.Count = n; c.St = st;
        for (int i = 0; i < d.Length; i++)
        {
            if (d[i] == 0) continue; int x = cx * 16 + (i & 15), y = cy * 16 + (i >> 8), z = cz * 16 + ((i >> 4) & 15); Built(x, y, z); if (entity(x, y, z, d[i]) is not { } e) continue;
            long q = CellKey(x, y, z); double m = CellMass(d[i], e, st?[i] ?? 0); Ents[q] = e; entMass[q] = m; if (HoldsMass(e)) massEnts.Add(q); if (Id != 0) e.Pos = At(x, y, z); if (Listed) BlockStates.entities[e.Pos.Key] = e;
        }
        Ver++; PartVer++;
    }
    /// <summary>Flight controls: throttle 0..1, SAS (hold attitude), steering -1..1 about the local x (pitch), z (yaw) and y (roll) axes.</summary>
    public double Throttle; public bool Sas = true; public double Pitch, Yaw, Roll, Brake; // (Brake: the wheels' brakes, 0..1: the pilot holding B)
    /// <summary>SAS mode with <see cref="Sas"/> on: false holds the attitude (brakes any turning), true holds the spin <see cref="SpinL"/>
    /// (a spinning station keeps its spin; steering changes it and the SAS then holds the new one).</summary>
    public bool HoldSpin;
    /// <summary>Its side boosters just fall when they are let go, though they could fly home (<see cref="BoosterReturn"/>: the player's word); where it took off (its feet, against the ground; null: not from a standstill). Saved.</summary>
    public bool BoostersFall; public V3? LiftedFrom;
    /// <summary>Its side boosters keep the tanks of the stage they hang on full while they burn, through the pump lines of their Side Decouplers (<see cref="SideBoosters.Feed"/>; the player's word). Saved.</summary>
    public bool BoostersFeed;
    /// <summary>Its tail hooks lowered (R at the helm): only a lowered hook catches an arresting wire (Carriers).</summary>
    public bool HookDown;
    /// <summary>The direction its nose is held to (<see cref="Pointing"/>; 0: none); of a pod built in crooked, which way (local) that nose is; the direction a step ago; is it there and coasting with it?</summary>
    public List<BurnPlan.Burn> Burns; public int HoldTo; public V3? PointNose; internal V3? PointWas; internal bool PointDone;
    /// <summary>Where vessels docked into this one: for each docking, the cells (CellKey) one side had (the smaller), so undocking parts the
    /// two along it and nowhere else (VesselDocking.Undock). Saved.</summary>
    public List<DockSeam> Seams = new();
    /// <summary>The pilot's engine groups, and the thrusters switched off with one (cell keys). Saved.</summary>
    public readonly List<EngineGroup> Groups = new(); public readonly HashSet<long> RcsOff = new();
    /// <summary>A docking's seam: the cells one side brought (CellKey), and the names of that side and the other, given back on undocking.</summary>
    public sealed class DockSeam { public HashSet<long> Cells = new(); public string Name, Other; public bool HadBearing; /** <summary>The blocks that touched across the docking when it was made: a cell of <see cref="Cells"/>' side and its face (Next) toward the other's. Undocking cuts only these and the ports: blocks built across since hold the two together. Null: docked before they were kept.</summary> */ public HashSet<(long cell, int k)> Touch; }
    /// <summary>The spin the SAS holds in HoldSpin mode, about the local axes (rad/s): constant in the vessel's own frame for a clean spin.</summary>
    public V3 SpinL;
    /// <summary>RCS translation command -1..1 along the local x, y, z axes.</summary>
    public V3 Trans;
    /// <summary>RCS turning command -1..1 about the local x, y, z axes (as Pitch, Roll, Yaw): the RCS thrusters whose push turns the vessel
    /// that way fire (spinning up a ring with thrusters at its rim). The pilot's steering keys set it; autopilots that steer with
    /// Pitch / Roll / Yaw leave it alone.</summary>
    public V3 RcsTurn;
    /// <summary>A ring's spin-up (local, along its axis; the bearing's autopilot): every engine on it whose push turns it that way fires,
    /// RCS thrusters and main engines alike (spin engines at its rim). Apart from RcsTurn, which the pilot's turn keys set: those must not
    /// light a rocket's main engines.</summary>
    public V3 SpinTurn;
    /// <summary>Ignited engines (cell keys); they burn at the throttle until their propellant runs out.</summary>
    public readonly HashSet<long> Engines = new();
    /// <summary>Its hot blocks after or while going fast through air (Reentry; null: none).</summary>
    public Reentry.State Hot;
    internal VesselPhysics.Info InfoCache; internal double SleepT;
    /// <summary>Its cells against a liquid it is in (Buoyancy: made when first in one).</summary>
    internal Buoyancy.Space Hydro;
    /// <summary>The tilt its control fins' SAS holds (Propulsion.Apply): the way up as it saw it (its own frame) when the controls were let
    /// go: its pitch and bank, its course free; null: none yet.</summary>
    internal V3? FinHold;
    /// <summary>How fast the SAS turns it about the vertical besides (rad/s): an autopilot that brings its nose round to where it goes.</summary>
    internal double FinTurn;
    /// <summary>Flown on its rotors with their help (Rotors.Assist): on, the climb the pilot asks for (-1..1, Shift / Ctrl), the height it holds (m
    /// from the planet's middle; NaN: from where it is when let go).</summary>
    public bool RotorHold; public double RotorClimb, RotorAlt = double.NaN; internal double RotorDown;
    /// <summary>Its loose water and ice (VesselWater; made when first looked at).</summary>
    internal VesselWater.Wet Wet;
    /// <summary>Resting on the ground: how long it has stayed put (within 3 cm and a quarter of a degree of where it was then).</summary>
    internal double SteadyT, StuckT; internal V3 SteadyAt, SteadyUp, StuckAt, StuckUp, StuckFwd;
    /// <summary>Where it was assembled: planet cell of local (0, 0, 0); Home = it has not moved since (it can be put back block for block).</summary>
    public bool Home; public int HomeB, HomeF, HomeX, HomeY, HomeZ;
    public int Count;
    public int MinX = int.MaxValue, MinY = int.MaxValue, MinZ = int.MaxValue, MaxX = int.MinValue, MaxY = int.MinValue, MaxZ = int.MinValue;
    /// <summary>Goes up with every cell change (the drawn mesh is rebuilt when it differs).</summary>
    public int Ver;
    /// <summary>Goes up when a cell that physics reads as a part changes (an engine, tank, decoupler, pod, docking port, reaction wheel, fuel
    /// line, tank port, hull frame: <see cref="VesselPhysics.IsPart"/>): a plain block placed or broken keeps the vessel's analysis
    /// (VesselPhysics.Info) and only its shape-dependent parts are made again. On a ring station of a million blocks the whole analysis took
    /// 23 ms after every block a player placed.</summary>
    public int PartVer;
    internal int MeshVer = -1; internal List<VesselMesh.LQ> Mesh;
    /// <summary>The drawn mesh by 16^3 chunk (VesselMesh.Sections), the chunks whose section a change since made stale (a cell's own and its
    /// neighbours': their faces against it), and the list of sections (null: to be made again).</summary>
    internal Dictionary<long, VesselMesh.Section> MeshByChunk; internal readonly HashSet<long> MeshDirty = new(); internal List<VesselMesh.Section> MeshSections;
    /// <summary>Its light (VesselLight) and the mesh sections to make again for a change of light only (a few a frame, nearest first).</summary>
    internal VesselLight.Data Light; internal readonly HashSet<long> LightDirty = new();
    /// <summary>A cell drawn again (its look changed without the cell: a sign's text).</summary>
    public void Redraw(int x, int y, int z) => MarkMesh(Wrap(x), y, z);
    void MarkMesh(int x, int y, int z)
    {
        if (MeshByChunk == null) return;
        if (!VesselWater.Quiet) VesselLight.NoteEdit(this, x, y, z); // (a room measured again after it: its light made again round here)
        MeshDirty.Add(CellKey(x >> 4, y >> 4, z >> 4));
        for (int k = 0; k < 6; k++) MeshDirty.Add(CellKey(Wrap(x + DX[k]) >> 4, (y + DY[k]) >> 4, (z + DZ[k]) >> 4));
    }

    // ---------- cells ----------
    public static long CellKey(int x, int y, int z) => ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);
    VesselChunk ChunkOf(int x, int y, int z, bool make)
    {
        int cx = x >> 4, cy = y >> 4, cz = z >> 4; long k = CellKey(cx, cy, cz);
        if (Chunks.TryGetValue(k, out var c) || !make) return c;
        c = new VesselChunk(cx, cy, cz); Chunks[k] = c; return c;
    }
    public int Get(int x, int y, int z) { x = Wrap(x); return ChunkOf(x, y, z, false) is { } c ? c.Ids[VesselChunk.Index(x, y, z)] : 0; }
    /// <summary>The chunk with this chunk key (CellKey of its chunk coordinates), or null (a cache of lookups: VesselWater.Cells).</summary>
    internal VesselChunk ChunkByKey(long k) => Chunks.TryGetValue(k, out var c) ? c : null;
    public int StateAt(int x, int y, int z) { x = Wrap(x); return ChunkOf(x, y, z, false) is { St: { } st } ? st[VesselChunk.Index(x, y, z)] : 0; }
    public BlockEntity Entity(int x, int y, int z) => Ents.TryGetValue(CellKey(Wrap(x), y, z), out var e) ? e : null;
    public static (int x, int y, int z) Unkey(long k) => ((int)(k >> 42) << 11 >> 11, (int)((k >> 21) & 0x1FFFFF) << 11 >> 11, (int)(k & 0x1FFFFF) << 11 >> 11);
    /// <summary>Its cell as a block position (behaviours, block entities).</summary>
    public BlockPos At(int x, int y, int z) => BlockPos.InVessel(Id, Wrap(x), y, z);
    /// <summary>In <see cref="Vessels.All"/>: its block entities are in BlockStates.entities too, by their vessel cell's key, so they tick and
    /// are found like the planet's.</summary>
    internal bool Listed;

    /// <summary>Sets a cell (id 0 = air), its state word and block entity; keeps the mass sums.</summary>
    public void Set(int x, int y, int z, int id, int state = 0, BlockEntity e = null)
    {
        x = Wrap(x);
        var c = ChunkOf(x, y, z, id != 0); if (c == null) return;
        int i = VesselChunk.Index(x, y, z); long key = CellKey(x, y, z); if (Rock != null) { _ = c.Ids; c.Natural = false; if (id != 0) Built(x, y, z); }
        int old = c.Ids[i], oldSt = c.St != null ? c.St[i] : 0;
        if (old != 0) { AddMass(x, y, z, -(entMass.TryGetValue(key, out double em) ? em : CellMass(old, null, oldSt))); c.Count--; Count--; if (InRing(x)) RingCount--; }
        massEnts.Remove(key);
        if (Ents.Remove(key, out var was) && Listed && BlockStates.entities.TryGetValue(At(x, y, z).Key, out var g) && g == was) BlockStates.entities.Remove(At(x, y, z).Key);
        entMass.Remove(key);
        c.Ids[i] = (ushort)id;
        if (state != 0) (c.St ??= new ushort[VesselChunk.S * VesselChunk.S * VesselChunk.S])[i] = (ushort)state; else if (c.St != null) c.St[i] = 0;
        if (id != 0)
        {
            double m = CellMass(id, e, state);
            if (e != null) { Ents[key] = e; entMass[key] = m; if (HoldsMass(e)) massEnts.Add(key); if (Id != 0) e.Pos = At(x, y, z); if (Listed) BlockStates.entities[e.Pos.Key] = e; }
            AddMass(x, y, z, m); c.Count++; Count++; if (InRing(x)) RingCount++;
            Grow(x, y, z);
        }
        else if (c.Count == 0 && Rock == null) Chunks.Remove(CellKey(c.CX, c.CY, c.CZ)); // (a loose moon's, dug out whole: kept, or its ground would be there again)
        // water trading places with air (VesselWater, Quiet): what the vessel is made of for physics stays (its mass is kept as it goes)
        if (VesselWater.Quiet && (old == 0 || old == Blocks.Water) && (id == 0 || id == Blocks.Water)) { Ver2++; Ver3++; } else Ver++;
        if (VesselPhysics.IsPart(old) || VesselPhysics.IsPart(id)) PartVer++;
        MarkMesh(x, y, z); VesselLight.Changed(this, x, y, z, old, id);
        if (Listed)
        {
            if (!VesselWater.Quiet) { Interlocked.Increment(ref BlockAccess.EditVer); GasRooms.Edited(-Id, 0, x, y, z); } // (water moving into an empty cell changes no room)
            VesselWater.Changed(this, x, y, z, old, id);
        }
    }
    /// <summary>Sets a cell as a block position does (BlockPos.Set): its block entity stays when the block does not change.</summary>
    public void SetKeep(int x, int y, int z, int id, int state)
    {
        x = Wrap(x); var e = Entity(x, y, z); int old = Get(x, y, z);
        Set(x, y, z, id, state, e?.BlockId == id ? e : null);
        if (GridCache.IsGridId(id) || GridCache.IsGridId(old)) EnergyNet.Changed();
    }
    /// <summary>A water cell's level (VesselWater: 1..8 eighths of a cell; state 0 is full): its mass goes with it; nothing else changes.</summary>
    public void SetWaterLevel(int x, int y, int z, int level)
    {
        x = Wrap(x); var c = ChunkOf(x, y, z, false); if (c == null) return; int i = VesselChunk.Index(x, y, z);
        if (c.Ids[i] != Blocks.Water) return;
        int was = c.St?[i] ?? 0, st = level >= 8 ? 0 : level; if (was == st) return;
        AddMass(x, y, z, CellMass(Blocks.Water, null, st) - CellMass(Blocks.Water, null, was));
        if (st != 0) (c.St ??= new ushort[VesselChunk.S * VesselChunk.S * VesselChunk.S])[i] = (ushort)st; else if (c.St != null) c.St[i] = 0;
        MarkMesh(x, y, z); Ver2++; Ver3++;
    }
    /// <summary>Changes only the state word of a cell (doors, facing, a machine's part).</summary>
    public void SetState(int x, int y, int z, int state)
    {
        x = Wrap(x); var c = ChunkOf(x, y, z, false); if (c == null) return; int i = VesselChunk.Index(x, y, z);
        int was = c.St?[i] ?? 0, id = c.Ids[i]; c.Natural = false;
        if (state != 0) (c.St ??= new ushort[VesselChunk.S * VesselChunk.S * VesselChunk.S])[i] = (ushort)state; else if (c.St != null) c.St[i] = 0;
        MarkMesh(x, y, z);
        if (ShapeChanges(id, was, state)) Ver++; else Ver3++; // (a crop growing or farmland drying: its look changes, not what physics reads)
        if (was != state && VesselPhysics.IsPart(id)) PartVer++; // (an engine turned)
        // a door opening or closing changes the rooms; a crop growing or farmland drying (its faces sealed the same) doesn't: a ring's fields
        // would have its hall of millions of cells filled again and again
        if (Listed && Blocks.SealedFaces(id, was) != Blocks.SealedFaces(id, state)) { Interlocked.Increment(ref BlockAccess.EditVer); GasRooms.Edited(-Id, 0, x, y, z); }
    }
    /// <summary>Gives a cell its block entity (made after the block was set); false when the cell holds another block.</summary>
    public bool Attach(int x, int y, int z, BlockEntity e)
    {
        x = Wrap(x); if (Get(x, y, z) != e.BlockId) return false;
        long key = CellKey(x, y, z); double was = entMass.TryGetValue(key, out double w) ? w : CellMass(e.BlockId, null), now = CellMass(e.BlockId, e);
        AddMass(x, y, z, now - was); Ents[key] = e; entMass[key] = now; if (HoldsMass(e)) massEnts.Add(key);
        if (Id != 0) e.Pos = At(x, y, z); if (Listed) BlockStates.entities[e.Pos.Key] = e;
        return true;
    }
    public IEnumerable<(int x, int y, int z, int id, int state)> Cells() => Of(Chunks.Values);
    /// <summary>The cells where something may be that somebody put there: all of a vessel's; of a loose moon only those of the chunks that were changed (its millions
    /// of others are plain ground). For everything that looks for machines, lamps, water, legs.</summary>
    public IEnumerable<(int x, int y, int z, int id, int state)> Made() => Rock == null ? Cells() : Of(Chunks.Values.Where(c => !c.Natural));
    static IEnumerable<(int x, int y, int z, int id, int state)> Of(IEnumerable<VesselChunk> chunks)
    {
        foreach (var c in chunks)
            for (int i = 0; i < c.Ids.Length; i++)
                if (c.Ids[i] != 0) yield return (c.CX * 16 + (i & 15), c.CY * 16 + (i >> 8), c.CZ * 16 + ((i >> 4) & 15), c.Ids[i], c.St?[i] ?? 0);
    }

    /// <summary>Changes the kg a cell holds (propellant burnt) without changing the block: mass sums only.</summary>
    public void AdjustMass(int x, int y, int z, double dm)
    {
        AddMass(x, y, z, dm); long k = CellKey(x, y, z); if (entMass.ContainsKey(k)) entMass[k] += dm;
    }
    /// <summary>The block entities whose mass can change (an inventory, a tank's propellant, a ballast tank's water): what <see cref="RefreshContents"/> weighs again
    /// every step (a ring's tens of thousands of crops and farmland hold none).</summary>
    readonly HashSet<long> massEnts = new();
    static bool HoldsMass(BlockEntity e) => e.Inventories.Count > 0 || DEFS[e.BlockId]?.Vessel is { } p && (p.Tank != null || p.Ballast != null);
    /// <summary>Recounts what the block entities hold (chests filled or emptied through their window, tanks): returns true if the mass changed.
    /// most: weigh at most this many, going round them step by step (physics, every step: a ring's frame has thousands of propellant tanks
    /// and a town hundreds of chests; burning already takes its propellant's mass off as it goes, so only what a hand moves waits a little).</summary>
    public bool RefreshContents(int most = int.MaxValue)
    {
        bool changed = false;
        if (massEnts.Count <= most) { foreach (var k in massEnts) changed |= Reweigh(k); return changed; }
        if (massRound == null || massRound.Count != massEnts.Count) { massRound = massEnts.ToList(); massAt = 0; }
        for (int i = 0; i < most; i++) { if (massAt >= massRound.Count) massAt = 0; changed |= Reweigh(massRound[massAt++]); }
        return changed;
    }
    List<long> massRound; int massAt;
    bool Reweigh(long k)
    {
        if (!Ents.TryGetValue(k, out var e)) return false;
        var (x, y, z) = Unkey(k);
        double now = CellMass(Get(x, y, z), e), was = entMass.TryGetValue(k, out double w) ? w : 0;
        if (Math.Abs(now - was) <= 1e-9) return false;
        AddMass(x, y, z, now - was); entMass[k] = now; return true;
    }
    /// <summary>The seated player's kg at seat cell (x, y, z) (0: nobody seated).</summary>
    public void SetRider(double kg, int x, int y, int z)
    {
        if (RiderMass != 0) AddMass(rx, ry, rz, -RiderMass);
        RiderMass = kg; rx = x; ry = y; rz = z;
        if (kg != 0) AddMass(x, y, z, kg);
    }
    /// <summary>The bounds (local cells, as a box in the vessel's own frame) take in cell (x, y, z): a ring cell where it is on the ring, with a
    /// cell's margin (its curved cell is at most about a metre and a quarter across). A whole ring's cells take in the whole ring; a piece
    /// broken off it only its own place. (Each ring cell took in the whole ring: a single floor plate cut loose from a big station was a
    /// 400 m vessel, and its contacts with the ring went through the ring's whole shell, 400 times a frame: the game froze.)</summary>
    void Grow(int x, int y, int z)
    {
        if (InRing(x))
        {
            V3 c = Point(x + .5, y + .5, z + .5);
            int x0 = (int)Math.Floor(c.X - 1), x1 = (int)Math.Floor(c.X + 1), y0 = (int)Math.Floor(c.Y - 1), y1 = (int)Math.Floor(c.Y + 1), z0 = (int)Math.Floor(c.Z - 1), z1 = (int)Math.Floor(c.Z + 1);
            MinX = Math.Min(MinX, x0); MinY = Math.Min(MinY, y0); MinZ = Math.Min(MinZ, z0); MaxX = Math.Max(MaxX, x1); MaxY = Math.Max(MaxY, y1); MaxZ = Math.Max(MaxZ, z1);
            return;
        }
        MinX = Math.Min(MinX, x); MinY = Math.Min(MinY, y); MinZ = Math.Min(MinZ, z); MaxX = Math.Max(MaxX, x); MaxY = Math.Max(MaxY, y); MaxZ = Math.Max(MaxZ, z);
        SMinX = Math.Min(SMinX, x); SMinY = Math.Min(SMinY, y); SMinZ = Math.Min(SMinZ, z); SMaxX = Math.Max(SMaxX, x); SMaxY = Math.Max(SMaxY, y); SMaxZ = Math.Max(SMaxZ, z);
    }
    /// <summary>Is cell (x, y, z) beyond the vessel (open space: a room reaching it is open)? Ring cells: outside the band's layers or width.</summary>
    public bool Beyond(int x, int y, int z) => Rock != null ? Rock.Over(x, y, z) && (x < bx0 - 1 || x > bx1 + 1 || y < by0 - 1 || y > by1 + 1 || z < bz0 - 1 || z > bz1 + 1) : InRing(x) ? y < 0 || y >= Ring.T || z < 0 || z >= Ring.W
                                                         : (x < SMinX || x > SMaxX || y < SMinY || y > SMaxY || z < SMinZ || z > SMaxZ) && !InHull(x, y, z); // straight: its straight cells' box (a ring's takes in the whole ring), or inside a hull's skin
    /// <summary>Is straight cell (x, y, z) inside a hull's skin (its middle within its circle, along its length): the vessel's inside however
    /// few blocks are there (a nose's empty top).</summary>
    public bool InHull(int x, int y, int z)
    {
        if (Ring is not { Hull: true } r || RingCount == 0) return false;
        V3 c = new(x + .5, y + .5, z + .5); double w = r.FromVessel(c).Z - r.Z0; return w > 0 && w < r.W && r.Inside(c);
    }

    /// <summary>Shrinks the bounds to the cells there are (after cells left: splitting, breaking).</summary>
    public void RecomputeBounds()
    {
        if (Rock != null) return; // (a loose moon's stay)
        MinX = MinY = MinZ = int.MaxValue; MaxX = MaxY = MaxZ = int.MinValue; SMinX = SMinY = SMinZ = int.MaxValue; SMaxX = SMaxY = SMaxZ = int.MinValue;
        foreach (var (x, y, z, _, _) in Cells()) Grow(x, y, z);
        if (Count == 0) MinX = MinY = MinZ = MaxX = MaxY = MaxZ = 0;
    }

    // ---------- mass ----------
    /// <summary>kg in one cell: the block (a multiblock's mass shared by its parts) and what its block entity holds (items, tank propellant).</summary>
    public static double CellMass(int id, BlockEntity e, int state = 0)
    {
        var d = id > 0 && id < DEFS.Length ? DEFS[id] : null; if (d == null) return 0;
        double m = d.Mass / Math.Max(1, d.Parts.Length);
        if (id == Blocks.Ice && DEFS[Blocks.Water] is { } wd) m = wd.Mass; // ice aboard is frozen water (VesselWater: as high as the water was): it weighs what the water did
        if ((id == Blocks.Water || id == Blocks.Ice) && state is > 0 and < 8) m *= state / 8.0; // a vessel's water or ice cell part full (VesselWater levels)
        if (e != null) { foreach (var s in e.AllItems()) m += CubePlanet.Mass.Of(s); if (d.Vessel?.Tank != null) m += e.Num("fill"); if (d.Vessel?.Ballast != null) m += e.Num("water"); m += IndustryBehavior.WaterKg(e); }
        else if (d.Vessel?.Tank != null) m += d.State.Find("fill")?.DefNumber ?? 0; // a tank with no block entity yet holds its default (full)
        return m;
    }
    /// <summary>Water in its store (levels: VesselWater.SetStore), from its drains, for its springs.</summary>
    public double WaterStore;
    public double Mass; double sx, sy, sz, qxx, qyy, qzz, qxy, qxz, qyz; // sum m, sum m c, sum m c c^T (c = cell centre, local)
    void AddMass(int x, int y, int z, double m)
    {
        // at the cell's centre in the vessel's frame (a ring cell's on the ring). A ring cell holds a whole block's mass however narrow it
        // is (at most 25 % narrower): what is placed and broken stays the same kg
        V3 p = Point(x + .5, y + .5, z + .5); double cx = p.X, cy = p.Y, cz = p.Z;
        Mass += m; sx += m * cx; sy += m * cy; sz += m * cz;
        qxx += m * cx * cx; qyy += m * cy * cy; qzz += m * cz * cz; qxy += m * cx * cy; qxz += m * cx * cz; qyz += m * cy * cz;
    }
    // ---------- lumps: mass that is not a block's (a tank port's liquid, spread over its tank's cells) ----------
    readonly Dictionary<long, (double m, V3 c, (double xx, double yy, double zz, double xy, double xz, double yz) q)> lumps = new();
    /// <summary>A lump of mass m with its middle at c and its mean second moments q (per kg, about the local origin), in place of what it
    /// was (0: none).</summary>
    public void SetLump(long key, double m, V3 c, (double xx, double yy, double zz, double xy, double xz, double yz) q)
    {
        if (lumps.TryGetValue(key, out var o))
        {
            if (Math.Abs(o.m - m) < 1e-9 * Math.Max(1, m) && o.c.X == c.X && o.c.Y == c.Y && o.c.Z == c.Z) return;
            Lump(o.m, o.c, o.q, -1); lumps.Remove(key);
        }
        if (m > 0) { lumps[key] = (m, c, q); Lump(m, c, q, 1); }
        Ver2++;
    }
    /// <summary>The lumps whose keys are not given go (their tanks left the vessel).</summary>
    public void DropLumpsBut(HashSet<long> keep) { foreach (var k in lumps.Keys.Where(k => !keep.Contains(k)).ToList()) SetLump(k, 0, default, default); }
    public double LumpMass => lumps.Values.Sum(l => l.m);
    /// <summary>Its lumps (key, mass, middle, mean second moments: <see cref="SetLump"/>).</summary>
    public List<(long key, double m, V3 c, (double xx, double yy, double zz, double xy, double xz, double yz) q)> LumpList() => lumps.Select(kv => (kv.Key, kv.Value.m, kv.Value.c, kv.Value.q)).ToList();
    void Lump(double m, V3 c, (double xx, double yy, double zz, double xy, double xz, double yz) q, int sign)
    {
        double s = sign * m; Mass += s; sx += s * c.X; sy += s * c.Y; sz += s * c.Z;
        qxx += s * q.xx; qyy += s * q.yy; qzz += s * q.zz; qxy += s * q.xy; qxz += s * q.xz; qyz += s * q.yz;
    }
    /// <summary>Changes of the lumps (the mass moved without a block changing).</summary>
    public int Ver2;
    /// <summary>Changes of a block's state that alter neither its collision nor any vessel part (crops, farmland, lamps lit): drawn anew, but
    /// what physics knows of the vessel (VesselPhysics.Info, made again on every <see cref="Ver"/>) stays: a ring's fields would have it
    /// gone through every cell of the ring each frame.</summary>
    public int Ver3;
    /// <summary>Its blocks as the last save wrote them, and the state of <see cref="Ver"/> and <see cref="Ver3"/> then.</summary>
    internal (int ver, int ver3, byte[] data)? SavedAs;
    /// <summary>The highest land round it (FastImpacts): over where (a direction), how far round (m), how high (m), in which world.</summary>
    internal (V3 at, double rad, double top, int gen)? LandBelow;
    static bool ShapeChanges(int id, int a, int b)
    {
        if (a == b) return false; var d = id > 0 ? DEFS[id] : null; if (d == null) return false;
        if (d.Vessel != null || Blocks.SealedFaces(id, a) != Blocks.SealedFaces(id, b)) return true;
        if (!VARG[id]) return false;
        for (int q = 0; q < 27; q++) { double fx = .1 + .4 * (q % 3), fy = .1 + .4 * (q / 3 % 3), fz = .1 + .4 * (q / 9); if (Collides(id, a, fx, fy, fz) != Collides(id, b, fx, fy, fz)) return true; }
        return false;
    }
    /// <summary>Centre of mass in local coordinates (cells are 1 m; cell (x, y, z) spans x..x+1). A ring vessel's is held on its ring's axis
    /// (where its Ring Frame was), wherever its blocks are: only where it is along the axis is its own. So a ring never shakes or wobbles
    /// however its mass lies, and a ship with a ring on it handles as if balanced.</summary>
    public V3 CoM => Mass <= 0 ? new V3() : Ring is { Hull: false } r ? new V3(r.Cx, r.Cy, sz / Mass) : new V3(sx / Mass, sy / Mass, sz / Mass);
    /// <summary>Inertia tensor about the centre of mass in local axes (kg m^2): every cell a uniform 1 m cube. A ring vessel's is about its
    /// held centre of mass and made even about its ring's axis (z: the two moments across it averaged, no products), so that axis is
    /// always a principal one: its spin about it stays put (no wobble).</summary>
    public double[,] Inertia()
    {
        V3 g = CoM; double m = Mass, self = Mass / 6;
        // about the local origin: sum m (|c|^2 1 - c c^T) + cube self-inertia; then the parallel axis theorem to the centre of mass
        double ixx = qyy + qzz + self - m * (g.Y * g.Y + g.Z * g.Z), iyy = qxx + qzz + self - m * (g.X * g.X + g.Z * g.Z), izz = qxx + qyy + self - m * (g.X * g.X + g.Y * g.Y);
        double ixy = -(qxy - m * g.X * g.Y), ixz = -(qxz - m * g.X * g.Z), iyz = -(qyz - m * g.Y * g.Z);
        if (Ring is { Hull: false }) { double t = (ixx + iyy) / 2; ixx = iyy = t; ixy = ixz = iyz = 0; }
        return new[,] { { ixx, ixy, ixz }, { ixy, iyy, iyz }, { ixz, iyz, izz } };
    }

    // ---------- ring band (RingBand) ----------
    /// <summary>The ring band of this vessel (null: none); its cells are x = RX + i around, y = layer, z along the axis.</summary>
    public RingBand Ring;
    /// <summary>Where ring cells start in x; every x from RX / 2 up is a ring cell (straight cells never get near).</summary>
    public const int RX = 1 << 19;
    public bool InRing(int x) => x >= RX / 2 && Ring != null;
    /// <summary>A ring cell's x wrapped around the ring into RX .. RX + N - 1 (other cells as they are).</summary>
    public int Wrap(int x)
    {
        if (x < RX / 2 || Ring == null) return x;
        int i = (x - RX) % Ring.N; if (i < 0) i += Ring.N; return RX + i;
    }
    /// <summary>Cell coordinates (a cell's (x, y, z) plus its block-local 0..1) to a point in the vessel's frame: straight cells as they are,
    /// ring cells bent onto the ring (x around, y inward, z along the axis).</summary>
    public V3 Point(double x, double y, double z)
    {
        if (x < RX / 2 || Ring is not { } r) return new V3(x, y, z);
        double a = (x - RX) * r.Da, rho = Math.Max(0, r.RoutAt(z) - y * r.Th); // (a hull's nose narrows along)
        return r.ToVessel(r.Cx + rho * Math.Cos(a), r.Cy + rho * Math.Sin(a), r.Z0 + z);
    }
    public V3 Point(V3 g) => Point(g.X, g.Y, g.Z);
    /// <summary>Ring coordinates of a point in the vessel's frame (continuous: x RX .. RX + N, y = layers in from the outer face, z along the
    /// axis), whether or not a ring cell is there.</summary>
    public V3 RingCoords(V3 l)
    {
        var r = Ring; V3 b = r.FromVessel(l); double dx = b.X - r.Cx, dy = b.Y - r.Cy, a = Math.Atan2(dy, dx); if (a < 0) a += 2 * Math.PI;
        double u = a / r.Da; if (u >= r.N) u -= r.N;
        return new V3(RX + u, (r.RoutAt(b.Z - r.Z0) - Math.Sqrt(dx * dx + dy * dy)) / r.Th, b.Z - r.Z0);
    }
    /// <summary>Cell coordinates of a local point in the grid of a ring cell (ring: true) or of a straight one: where a block goes next to one.</summary>
    public V3 GridCoords(V3 l, bool ring) => ring && Ring != null ? RingCoords(l) : l;
    /// <summary>The ring cell holding local point l (inside the band) and l's block-local place in it (0..1).</summary>
    public bool RingCellAt(V3 l, out int x, out int y, out int z, out V3 f)
    {
        x = y = z = 0; f = default; if (Ring == null) return false;
        V3 g = RingCoords(l); double fx = Math.Floor(g.X), fy = Math.Floor(g.Y), fz = Math.Floor(g.Z);
        if (fy < 0 || fy >= Ring.T || fz < 0 || fz >= Ring.W) return false;
        x = Wrap((int)fx); y = (int)fy; z = (int)fz; f = new V3(g.X - fx, g.Y - fy, g.Z - fz); return true;
    }
    /// <summary>The cell holding local point l: a ring cell inside the band, else the straight cell there.</summary>
    public void CellAtLocal(V3 l, out int x, out int y, out int z)
    {
        if (RingCellAt(l, out x, out y, out z, out _)) return;
        x = (int)Math.Floor(l.X); y = (int)Math.Floor(l.Y); z = (int)Math.Floor(l.Z);
    }
    /// <summary>A cell's block-local axes (x, y, z) in the vessel's frame: the vessel's own for straight cells; around, inward and along the
    /// axis at a ring cell's middle.</summary>
    public (V3 x, V3 y, V3 z) CellAxes(int x, int y, int z)
    {
        if (!InRing(x)) return (new V3(1, 0, 0), new V3(0, 1, 0), new V3(0, 0, 1));
        double a = (Wrap(x) - RX + .5) * Ring.Da, c = Math.Cos(a), s = Math.Sin(a); var r = Ring;
        double k = r.Nose > 0 ? r.SlopeAt(z + .5) : 0, n = Math.Sqrt(1 + k * k); // up a hull's nose: along and inward tilt with its side
        return (r.ToVessel(-s, c, 0), r.ToVessel(-c / n, -s / n, k / n), r.ToVessel(k * c / n, k * s / n, 1 / n));
    }
    /// <summary>A direction in a cell's block-local axes, in the vessel's frame.</summary>
    public V3 CellDir(int x, int y, int z, V3 d) { var (a, b, c) = CellAxes(x, y, z); return a * d.X + b * d.Y + c * d.Z; }
    /// <summary>A world direction in a cell's block-local axes.</summary>
    public V3 DirToCell(int x, int y, int z, V3 w)
    {
        var (a, b, c) = CellAxes(x, y, z); V3 l = new(M.Dot(w, Ex), M.Dot(w, Ey), M.Dot(w, Ez)); return new V3(M.Dot(l, a), M.Dot(l, b), M.Dot(l, c));
    }

    // ---------- the seam between straight cells and the ring's band (VESSELS.md section 18, step 2) ----------
    /// <summary>Ring cells (in the band) the vessel has.</summary>
    public int RingCount;
    /// <summary>The box of its straight cells alone (the bounds take in a ring's whole disc): beyond it a straight cell is open space.</summary>
    public int SMinX = int.MaxValue, SMinY = int.MaxValue, SMinZ = int.MaxValue, SMaxX = int.MinValue, SMaxY = int.MinValue, SMaxZ = int.MinValue;
    /// <summary>The face (DX / DY / DZ order: +x, -x, +y, -y, +z, -z) a direction points out of most.</summary>
    public static int FaceOf(V3 d)
    {
        int a = Math.Abs(d.X) >= Math.Abs(d.Y) && Math.Abs(d.X) >= Math.Abs(d.Z) ? 0 : Math.Abs(d.Y) >= Math.Abs(d.Z) ? 1 : 2;
        return a * 2 + (d[a] > 0 ? 0 : 1);
    }
    static V3 Unit(int k) => new(DX[k], DY[k], DZ[k]);
    /// <summary>
    /// The cell across face k (DX / DY / DZ order) of cell (x, y, z), and back: which of its faces meets that one. Within a grid, the
    /// neighbour (around a ring: back to its start) and the opposite face. Across the seam: out of the ring's band (its inner face toward
    /// the axis, its outer face, its two sides) the straight cell one cell beyond the face's middle; from a straight cell into the band
    /// the ring cell there, so a spoke built out to the band's inner face meets the ring's cells. The two grids' cells are not the same
    /// size (a ring cell is 10 % narrower at the inner face), so this is not one to one: <see cref="Around"/> also has the cells whose
    /// step lands here.
    /// </summary>
    public (int x, int y, int z) Next(int x, int y, int z, int k, out int back)
    {
        back = k ^ 1;
        if (Ring is not { } r) return (x + DX[k], y + DY[k], z + DZ[k]);
        if (InRing(x))
        {
            int ny = y + DY[k], nz = z + DZ[k];
            if (ny >= 0 && ny < r.T && nz >= 0 && nz < r.W) return (Wrap(x + DX[k]), ny, nz);
            V3 p = Point(x + .5 + DX[k], y + .5 + DY[k] * (.5 + .5 / r.Th), z + .5 + DZ[k]); // half a metre beyond this face's middle, out of the band
            back = FaceOf(-CellDir(x, y, z, Unit(k)));
            return ((int)Math.Floor(p.X), (int)Math.Floor(p.Y), (int)Math.Floor(p.Z));
        }
        int sx = x + DX[k], sy = y + DY[k], sz = z + DZ[k];
        if (r.Hull)
        {   // a hull's skin: a step from inside its circle to outside (or back) goes through it (the skin cell there)
            if (RingCount == 0 || DY[k] != 0 && r.Nose == 0 || r.Inside(new V3(x + .5, y + .5, z + .5)) == r.Inside(new V3(sx + .5, sy + .5, sz + .5))) return (sx, sy, sz);
            V3 mid = new(x + .5 + DX[k] * .5, y + .5 + DY[k] * .5, z + .5 + DZ[k] * .5); V3 g = RingCoords(mid);
            int hk = (int)Math.Floor(g.Z);
            if (DY[k] != 0) hk = Math.Clamp(hk, r.NoseAt, r.W - 1); // up (or down) through the nose's narrowing side: the panel over it
            else if (hk < 0 || hk >= r.W) return (sx, sy, sz); // past its ends
            int hx = Wrap((int)Math.Floor(g.X)); var (a, b, c) = CellAxes(hx, 0, hk); V3 d = -Unit(k);
            back = FaceOf(new V3(M.Dot(d, a), M.Dot(d, b), M.Dot(d, c))); return (hx, 0, hk);
        }
        if (RingCount > 0 && RingCellAt(new V3(sx + .5, sy + .5, sz + .5), out int rx, out int ry, out int rz, out _))
        {
            var (a, b, c) = CellAxes(rx, ry, rz); V3 d = -Unit(k);
            back = FaceOf(new V3(M.Dot(d, a), M.Dot(d, b), M.Dot(d, c))); return (rx, ry, rz);
        }
        return (sx, sy, sz);
    }
    public (int x, int y, int z) Next(int x, int y, int z, int k) => Next(x, y, z, k, out _);
    /// <summary>Could (x, y, z) touch a cell of the other grid: a ring cell on the band's surface when there are straight cells, a straight
    /// cell within a cell and a half of the band when there are ring cells.</summary>
    public bool NearSeam(int x, int y, int z)
    {
        if (Ring is not { } r) return false;
        if (InRing(x)) return SMaxX >= SMinX && (y == 0 || y == r.T - 1 || z == 0 || z == r.W - 1);
        if (RingCount == 0) return false;
        V3 b = r.FromVessel(new V3(x + .5, y + .5, z + .5)); double dx = b.X - r.Cx, dy = b.Y - r.Cy, rho = Math.Sqrt(dx * dx + dy * dy), zz = b.Z - r.Z0;
        if (r.Hull) return rho > r.RinAt(zz + 1) - 1.5 && rho < r.RoutAt(zz - 1) + 1.5 && zz > -1.5 && zz < r.W + 1.5; // (its nose narrows)
        return rho > r.Rin - 1.5 && rho < r.Rout + 1.5 && zz > -1.5 && zz < r.W + 1.5;
    }
    /// <summary>Every cell sharing a face with (x, y, z), into o (cleared; it may repeat one): the six <see cref="Next"/>, and at the seam also
    /// the cells of the other grid with a face on this one (whose Next is this cell), so holding together works the same both ways.</summary>
    public void Around(int x, int y, int z, List<(int x, int y, int z)> o)
    {
        o.Clear();
        for (int k = 0; k < 6; k++) o.Add(Next(x, y, z, k));
        if (!NearSeam(x, y, z)) return;
        bool ring = InRing(x); var self = (x, y, z);
        for (int k = 0; k < 6; k++)
        {
            var m = o[k]; if (InRing(m.x) == ring) continue; // stayed in this grid
            for (int j = -1; j < 6; j++)
            {
                var c = j < 0 ? m : (InRing(m.x) ? Wrap(m.x + DX[j]) : m.x + DX[j], m.y + DY[j], m.z + DZ[j]);
                if (Get(c.Item1, c.Item2, c.Item3) == 0) continue;
                for (int k2 = 0; k2 < 6; k2++) if (Next(c.Item1, c.Item2, c.Item3, k2) == self) { o.Add((c.Item1, c.Item2, c.Item3)); break; }
            }
        }
    }
    /// <summary>
    /// The cells that hold (x, y, z) on (splitting: what still holds together): <see cref="Around"/>, and at a hull's skin also its welds.
    /// A block whose side crosses the skin's circle (a deck's or a bulkhead's trimmed edge) holds on to the straight block across it and to
    /// the skin panels there, the one it meets and those just above and below (a bulkhead at a nose's foot is welded to the hull's top rim);
    /// and a panel to every block so welded to it.
    /// </summary>
    public void AroundHold(int x, int y, int z, List<(int x, int y, int z)> o)
    {
        Around(x, y, z, o);
        if (Ring is not { Hull: true } r || RingCount == 0) return;
        if (!InRing(x))
        {
            if (!NearSeam(x, y, z)) return;
            foreach (var w in Welds(x, y, z)) o.Add(w);
            // on the end of a hull without a nose: the panels it stands on (they hold it, below: so the same seen from its side)
            bool top = y == (int)Math.Round(r.Z0 + r.W); if (r.Nose == 0 && (top || y == (int)Math.Round((double)r.Z0) - 1) && HullFrameBehavior.Reach(r, x, z) is var (near, far) && near < r.Rout && far > r.Rin)
            { int hz = top ? r.W - 1 : 0; for (int i = 0; i < r.N; i++) if (Get(RX + i, 0, hz) != 0 && Next(RX + i, 0, hz, top ? 4 : 5) == (x, y, z)) o.Add((RX + i, 0, hz)); }
            return;
        }
        // a nose's panels hold nothing past its top across their end faces (a ship docked on a blunt nose's hatch sits on the panels' ends;
        // from its side nothing reaches the panels: Around is one way there)
        if (r.Nose > 0) o.RemoveAll(c => !InRing(c.x) && r.FromVessel(new V3(c.x + .5, c.y + .5, c.z + .5)).Z - r.Z0 >= r.W); // (a plain cylinder's end caps may sit past its ends, held by its panels)
        // a panel: the straight blocks near it welded to it
        V3 pt = Point(x + .5, .5, z + .5); int px = (int)Math.Floor(pt.X), pz = (int)Math.Floor(pt.Z), py = (int)Math.Floor(pt.Y);
        for (int yy = py - 1; yy <= py + 1; yy++) for (int xx = px - 2; xx <= px + 2; xx++) for (int zz = pz - 2; zz <= pz + 2; zz++)
                    if (Get(xx, yy, zz) != 0 && Welds(xx, yy, zz).Contains((x, y, z))) o.Add((xx, yy, zz));
    }
    /// <summary>A straight cell's welds across a hull's skin (AroundHold): for each side of it that crosses the skin's circle, the straight
    /// cell across it and the panels there (the one it meets, and those above and below).</summary>
    List<(int x, int y, int z)> Welds(int x, int y, int z)
    {
        var o = new List<(int x, int y, int z)>(); var r = Ring; bool inside = r.Inside(new V3(x + .5, y + .5, z + .5));
        for (int k = 0; k < 6; k++)
        {
            if (DY[k] != 0) continue;
            int sx = x + DX[k], sz = z + DZ[k]; if (r.Inside(new V3(sx + .5, y + .5, sz + .5)) == inside) continue;
            V3 g = RingCoords(new V3(x + .5 + DX[k] * .5, y + .5, z + .5 + DZ[k] * .5)); int hk = (int)Math.Floor(g.Z); if (hk < -1 || hk >= r.W) continue; // (above its top nothing is cut by it: a ship docked on a blunt nose's hatch is not welded to it)
            o.Add((sx, y, sz)); int hx = Wrap((int)Math.Floor(g.X));
            for (int d = -1; d <= 1; d++) if (hk + d >= 0 && hk + d < r.W) o.Add((hx, 0, hk + d));
        }
        return o;
    }
    /// <summary>Would a straight cell at (x, y, z) reach into the ring's band (more than 10 cm: a flat cube end against its curved inner face
    /// pokes in a little)? The band is for its curved cells only.</summary>
    public bool InBand(int x, int y, int z)
    {
        if (Ring == null || InRing(x)) return false;
        if (Ring.Hull) return CutBySkin(x, y, z);
        for (int i = 0; i < 27; i++)
            if (RingCellAt(new V3(x + .1 + .4 * (i % 3), y + .1 + .4 * (i / 3 % 3), z + .1 + .4 * (i / 9)), out _, out _, out _, out _)) return true;
        return false;
    }

    /// <summary>Would a whole block in straight cell (x, y, z) poke through a hull's skin (more than 2 cm into it from either side)? Inside
    /// the circle the cells it cuts stay open (VESSELS.md section 19: the gaps hide behind the smooth skin); outside it fins and the like
    /// may stand against it.</summary>
    public bool CutBySkin(int x, int y, int z) => CutBySkin(x, y, z, out _);
    /// <param name="near">how near the axis the cell comes (m)</param>
    public bool CutBySkin(int x, int y, int z, out double near)
    {
        near = 0; var r = Ring; if (r is not { Hull: true }) return false;
        V3 lo = r.FromVessel(new V3(x, y, z)), hi = r.FromVessel(new V3(x + 1, y + 1, z + 1));
        if (hi.Z <= r.Z0 + .02 || lo.Z >= r.Z0 + r.W - .02) return false; // above or below it
        double p0 = lo.X - r.Cx, p1 = hi.X - r.Cx, q0 = lo.Y - r.Cy, q1 = hi.Y - r.Cy;
        double np = p0 > 0 ? p0 : p1 < 0 ? -p1 : 0, nq = q0 > 0 ? q0 : q1 < 0 ? -q1 : 0; // the box's nearest and farthest from the axis
        double fp = Math.Max(Math.Abs(p0), Math.Abs(p1)), fq = Math.Max(Math.Abs(q0), Math.Abs(q1));
        near = Math.Sqrt(np * np + nq * nq); double far = Math.Sqrt(fp * fp + fq * fq);
        double w0 = Math.Max(0, lo.Z - r.Z0), w1 = Math.Min(r.W, hi.Z - r.Z0); // the skin's radii over the cell's height (its nose narrows up it)
        return far > r.RinAt(w1) + .02 && near < r.RoutAt(w0) - .02;
    }
    /// <summary>A block cut to the skin: a plain one (no machine, no multiblock), which in a cell the skin cuts is trimmed to the skin's inner
    /// face (drawn, collided with, selected), so a deck or a bulkhead of plates meets the skin all round (VESSELS.md section 19, step 4).</summary>
    public static bool CutsToSkin(BlockDefinition d) => d != null && string.IsNullOrEmpty(d.Behavior) && d.Parts.Length == 0 && d.Model is "cube" or "boxes" && !d.HasTag("hull_skin");
    /// <summary>Is there room for a block cut to the skin in straight cell (x, y, z): the skin cuts it and some of it is inside (5 cm or more).</summary>
    public bool CutFits(int x, int y, int z) => CutBySkin(x, y, z, out double near) && near < Ring.RinAt(Math.Max(0, Ring.FromVessel(new V3(x, y, z)).Z - Ring.Z0)) - .05;
    /// <summary>
    /// A hull's skin broken off at its top (its nose, panels off the top): the curved band ends at the highest skin cell left (its nose's
    /// curve kept below that: <see cref="RingBand.Trimmed"/>), so the blocks above are plain cubes again, not cut to a skin that is gone;
    /// no skin left, no band. Its Hull Frame's BUILD / REPAIR puts the whole skin back. True when the band changed.
    /// </summary>
    public bool TrimHull()
    {
        if (Ring is not { Hull: true } r) return false;
        int top = -1; if (RingCount > 0) foreach (var c in Cells()) if (InRing(c.x) && c.z > top) top = c.z;
        if (top + 1 >= r.W) return false;
        Ring = top < 0 ? null : r.Trimmed(top + 1); Ver++; MeshByChunk = null; MeshSections = null; MeshDirty.Clear();
        return true;
    }
    /// <summary>Is local point l in a hull's skin or beyond its inner face, within its length (where a cut block is trimmed away)?</summary>
    public bool PastSkin(V3 l)
    {
        if (Ring is not { Hull: true } r) return false;
        V3 b = r.FromVessel(l); double dp = b.X - r.Cx, dq = b.Y - r.Cy;
        double ri = r.RinAt(b.Z - r.Z0); return b.Z > r.Z0 && b.Z < r.Z0 + r.W && dp * dp + dq * dq > ri * ri;
    }

    // ---------- frame ----------
    /// <summary>A point in the vessel's frame, or in cell coordinates of a ring cell (bent onto the ring: <see cref="Point"/>), to the world.</summary>
    public V3 ToWorld(double x, double y, double z)
    {
        if (x >= RX / 2 && Ring != null) { V3 p = Point(x, y, z); x = p.X; y = p.Y; z = p.Z; }
        return Pos + Ex * x + Ey * y + Ez * z;
    }
    public V3 ToWorld(V3 l) => ToWorld(l.X, l.Y, l.Z);
    public V3 DirToLocal(V3 d) => new(M.Dot(d, Ex), M.Dot(d, Ey), M.Dot(d, Ez));
    public V3 ToLocal(V3 w) { V3 d = w - Pos; return new V3(M.Dot(d, Ex), M.Dot(d, Ey), M.Dot(d, Ez)); }
    public V3 DirToWorld(V3 l) => Ex * l.X + Ey * l.Y + Ez * l.Z;
    public V3 BoundsCentre => ToWorld((MinX + MaxX + 1) * .5, (MinY + MaxY + 1) * .5, (MinZ + MaxZ + 1) * .5);
    public double BoundsRadius => .5 * Math.Sqrt(Sq(MaxX - MinX + 1) + Sq(MaxY - MinY + 1) + Sq(MaxZ - MinZ + 1)) + .5;
    static double Sq(double v) => v * v;

    /// <summary>Inside one of the collision boxes of a vessel block (world point).</summary>
    public bool SolidAt(V3 w) => SolidLocal(ToLocal(w));
    /// <summary>Inside one of the collision boxes of a vessel block (point in the vessel's frame): a straight cell's, or a ring cell's (its
    /// boxes bent with it).</summary>
    /// <summary>Does the block in a cell take up the point (fx, fy, fz) in it? Ice of a few levels (VesselWater) only its bottom eighths.</summary>
    bool CellCollides(int id, int x, int y, int z, double fx, double fy, double fz)
    {
        if (id == Blocks.Ice && StateAt(x, y, z) is int st && st is > 0 and < 8) return fy < st / 8.0;
        return Collides(id, VARG[id] ? StateAt(x, y, z) : 0, fx, fy, fz);
    }
    bool CellSelects(int id, int x, int y, int z, double fx, double fy, double fz)
    {
        if (id == Blocks.Ice && StateAt(x, y, z) is int st && st is > 0 and < 8) return fy < st / 8.0;
        return Selects(id, VARG[id] ? StateAt(x, y, z) : 0, fx, fy, fz);
    }
    /// <summary>No block in any cell, straight or ring, that the local box lo..hi could reach: a fast "nothing to hit here" for the
    /// player's hitbox, which otherwise tests thousands of points a frame (false: a block may be there, or a ring cell range across the
    /// ring's seam, so test it point by point).</summary>
    public bool NoCellsIn(V3 lo, V3 hi)
    {
        for (int x = (int)Math.Floor(lo.X); x <= (int)Math.Floor(hi.X); x++)
            for (int y = (int)Math.Floor(lo.Y); y <= (int)Math.Floor(hi.Y); y++)
                for (int z = (int)Math.Floor(lo.Z); z <= (int)Math.Floor(hi.Z); z++)
                    if (x < RX / 2 && Get(x, y, z) != 0) return false;
        if (Ring is not { } r) return true;
        // the ring's cells: the box's corners in ring coordinates
        double x0 = 1e18, x1 = -1e18, y0 = 1e18, y1 = -1e18, z0 = 1e18, z1 = -1e18;
        for (int i = 0; i < 8; i++)
        {
            V3 g = RingCoords(new V3((i & 1) == 0 ? lo.X : hi.X, (i & 2) == 0 ? lo.Y : hi.Y, (i & 4) == 0 ? lo.Z : hi.Z));
            x0 = Math.Min(x0, g.X); x1 = Math.Max(x1, g.X); y0 = Math.Min(y0, g.Y); y1 = Math.Max(y1, g.Y); z0 = Math.Min(z0, g.Z); z1 = Math.Max(z1, g.Z);
        }
        if (x1 - x0 > r.N / 2) return false; // across the seam
        // (a tenth of a cell more each way: within a box a couple of metres across the band's bend from its corners is under a centimetre)
        const double e = .1;
        int ya = Math.Max(0, (int)Math.Floor(y0 - e)), yb = Math.Min(r.T - 1, (int)Math.Floor(y1 + e)), za = Math.Max(0, (int)Math.Floor(z0 - e)), zb = Math.Min(r.W - 1, (int)Math.Floor(z1 + e));
        if (ya > yb || za > zb) return true; // off the band
        for (int x = (int)Math.Floor(x0 - e); x <= (int)Math.Floor(x1 + e); x++)
            for (int y = ya; y <= yb; y++)
                for (int z = za; z <= zb; z++)
                    if (Get(x, y, z) != 0) return false;
        return true;
    }
    public bool SolidLocal(V3 l)
    {
        int x = (int)Math.Floor(l.X), y = (int)Math.Floor(l.Y), z = (int)Math.Floor(l.Z), id = Get(x, y, z);
        if (id != 0 && CellCollides(id, x, y, z, l.X - x, l.Y - y, l.Z - z) && !(PastSkin(l) && CutBySkin(x, y, z))) return true; // (a block cut to a hull's skin: not past it)
        if (Elevator.OnVessels > 0 && Elevator.SolidOnVessel(this, l)) return true; // an elevator car's floor
        if (Ring == null || !RingCellAt(l, out x, out y, out z, out var f)) return false;
        id = Get(x, y, z); return id != 0 && CellCollides(id, x, y, z, f.X, f.Y, f.Z);
    }
    public bool SelectsAt(V3 l, out int x, out int y, out int z)
    {
        if (Ring != null && RingCellAt(l, out x, out y, out z, out var f) && Get(x, y, z) is int rid && rid != 0 && CellSelects(rid, x, y, z, f.X, f.Y, f.Z)) return true;
        x = (int)Math.Floor(l.X); y = (int)Math.Floor(l.Y); z = (int)Math.Floor(l.Z);
        int id = Get(x, y, z); if (id == 0 || PastSkin(l) && CutBySkin(x, y, z)) return false;
        return CellSelects(id, x, y, z, l.X - x, l.Y - y, l.Z - z);
    }
}
