using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// Vessels are saved apart from the planet's regions, in &lt;world&gt;/vessels/: vessels.json (per vessel: id, name, frame, velocities, where it
/// was built; the seated pilot; a launch autopilot mission) and v.&lt;id&gt;.bin (gzip: its 16^3 chunks with block ids, state words, then its block entities). Block ids are the world's
/// (world.json block_ids remaps them on load like the regions).
/// </summary>
public static class VesselSave
{
    const int Magic = 0x31565043; // "CPV1"
    public sealed class Snap
    {
        public byte[] Json; public Dictionary<int, byte[]> Bins = new(); internal readonly Dictionary<int, (byte[] blocks, byte[][] ents)> Raw = new(); internal JsonObject Root;
        /// <summary>What takes long and touches nothing of the game: the blocks packed, the text made. By whoever writes it, on their own thread.</summary>
        public void Pack()
        {
            foreach (var (id, b) in Raw) { using var ms = new MemoryStream(); using (var gz = new GZipStream(ms, CompressionLevel.Fastest, true)) { gz.Write(b.blocks); foreach (var e in b.ents) gz.Write(e); } Bins[id] = ms.ToArray(); } Raw.Clear();
            if (Root != null) { Json = System.Text.Encoding.UTF8.GetBytes(Root.ToJsonString(new JsonSerializerOptions { WriteIndented = true })); Root = null; }
        }
    }

    /// <summary>A vessel's chunks with block ids and state words.</summary>
    static void Blocks(BinaryWriter w, Vessel v)
    {
        var kept = v.Rock == null ? v.Chunks.Values.ToList() : v.Chunks.Values.Where(c => !c.Natural).ToList(); w.Write(Magic); w.Write(kept.Count); // (a loose moon: what was changed)
        foreach (var c in kept)
        {
            w.Write(c.CX); w.Write(c.CY); w.Write(c.CZ);
            w.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(c.Ids.AsSpan()));
            bool st = c.St != null && c.St.AsSpan().IndexOfAnyExcept((ushort)0) >= 0; w.Write(st);
            if (st) w.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(c.St.AsSpan()));
        }
    }
    /// <summary>The blocks of all vessels as a save writes them, made while a world opens: the first autosave has them ready.</summary>
    public static void Prepare() { foreach (var v in Vessels.All) if (v.Rock == null) BlocksOf(v); }
    static byte[] BlocksOf(Vessel v)
    {   // (as they were written last, if none has changed since: a ring station's million were copied again each minute, a frame of 60 ms and the rubbish of it another two)
        if (v.Rock == null && v.SavedAs is { } sv && sv.ver == v.Ver && sv.ver3 == v.Ver3) return sv.data;
        using var bm = new MemoryStream(1 << 16); using (var w = new BinaryWriter(bm, System.Text.Encoding.UTF8, true)) Blocks(w, v); var blocks = bm.ToArray(); if (v.Rock == null) v.SavedAs = (v.Ver, v.Ver3, blocks); return blocks;
    }
    /// <summary>On the main thread: everything to write (the vessels may change while an autosave writes).</summary>
    public static Snap Take(Action<BinaryWriter, BlockEntity> writeEntity, Func<Vessel, bool> which = null)
    {
        var s = new Snap(); var list = new JsonArray();
        JsonArray Vec(V3 v) => new(v.X, v.Y, v.Z);
        foreach (var v in Vessels.All)
        {
            if (which != null && !which(v)) continue;
            list.Add(new JsonObject
            {
                ["id"] = v.Id, ["name"] = v.Name, ["state"] = v.Asleep ? "landed" : "flying", ["pos"] = Vec(v.Pos), ["ex"] = Vec(v.Ex), ["ey"] = Vec(v.Ey), ["ez"] = Vec(v.Ez),
                ["vel"] = Vec(v.Vel), ["ang_vel"] = Vec(v.AngVel), ["blocks"] = v.Count, ["mass"] = v.Mass,
                ["asleep"] = v.Asleep, ["throttle"] = v.Throttle, ["sas"] = v.Sas, ["water_store"] = v.WaterStore, ["hold_spin"] = v.HoldSpin, ["hook_down"] = v.HookDown, ["boosters_fall"] = v.BoostersFall ? true : null, ["boosters_feed"] = v.BoostersFeed ? true : null, ["lifted_from"] = v.LiftedFrom is { } lf ? new JsonArray(lf.X, lf.Y, lf.Z) : null, ["point"] = v.HoldTo == 0 || Pointing.Aimed(v.HoldTo) ? null : v.HoldTo, ["burns"] = BurnPlan.Save(v), ["rotor_hold"] = v.RotorHold && !double.IsNaN(v.RotorAlt) ? v.RotorAlt : null, ["spin"] = Vec(v.SpinL),
                ["ring"] = RingJson(v),
                ["seams"] = SeamsJson(v),
                ["engines"] = EnginesJson(v),
                ["engine_groups"] = EngineGroups.Save(v), ["rock"] = v.Rock != null ? true : null,
                ["home"] = v.Home ? new JsonObject { ["band"] = v.HomeB, ["face"] = v.HomeF, ["x"] = v.HomeX, ["y"] = v.HomeY, ["z"] = v.HomeZ } : null,
            });
            byte[] blocks = BlocksOf(v);
            // (its machines, some thousands at a time on several cores: nothing changes them meanwhile)
            var ents = v.Ents.ToArray(); const int Some = 2000; var parts = new byte[(ents.Length + Some - 1) / Some + 1][]; parts[0] = BitConverter.GetBytes(ents.Length); Parallel.For(1, parts.Length, i =>
            {
                using var ms = new MemoryStream(1 << 14); using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) // (packed later: Snap.Pack)
                    for (int n = (i - 1) * Some; n < Math.Min(i * Some, ents.Length); n++) { var (k, e) = ents[n]; int x = (int)(k >> 42), y = (int)((k >> 21) & 0x1FFFFF), z = (int)(k & 0x1FFFFF); w.Write(Signed(x)); w.Write(Signed(y)); w.Write(Signed(z)); writeEntity(w, e); }
                parts[i] = ms.ToArray();
            });
            s.Raw[v.Id] = (blocks, parts);
        }
        var root = new JsonObject { ["next_id"] = Vessels.NextId, ["vessels"] = list };
        if (LaunchAutopilot.Save() is { } ap) root["launch_autopilot"] = ap; // a mission flying when saved flies on after loading
        if (OrbitAutopilot.Save() is { } oa) root["orbit_autopilot"] = oa; // (planned again from where it is on loading)
        if (DockAutopilot.Save() is { } da) root["dock_autopilot"] = da;
        if (MoonPilot.Save() is { } mo) root["moon_pilot"] = mo; // (a flight to a moon or back)
        if (PlacePilot.Save() is { } pp) root["place_pilot"] = pp; // (to a place on this body: the way there looked for again)
        if (TripPilot.Save() is { } tr) root["trip_pilot"] = tr; // (a trip of several such flights)
        if (LandingAutopilot.SavePads() is { } lps) root["landing_pads"] = lps; // the named landing pads round the world
        if (LandingAutopilot.SavePad() is { } hp) root["home_pad"] = hp; // where the landing autopilot lands (the pad the last launch left from)
        if (BoosterReturn.Save() is { } br0) root["boosters_home"] = br0; // (side boosters on their way back: planned again on loading)
        if (Bearings.All.Count > 0) root["bearings"] = Bearings.Save();
        if (Joints.Any) root["joints"] = Joints.Save(); // couplings and pivots between vessels
        if (VesselDocking.SaveApart() is { Count: > 0 } ap2) root["undocked_pairs"] = ap2; // (just undocked: not docking again till apart) // ring stations' bearings: which ring turns on which spine, how far round, its spin
        if (Pilot.Seated) root["pilot"] = new JsonObject { ["vessel"] = Pilot.V.Id, ["x"] = Pilot.PX, ["y"] = Pilot.PY, ["z"] = Pilot.PZ }; // seated when saved: seated again on load
        s.Root = root;
        return s;
    }
    static JsonNode RingJson(Vessel v) => v.Ring is { } rg ? new JsonObject { ["n"] = rg.N, ["r"] = rg.Rout, ["layers"] = rg.T, ["width"] = rg.W, ["cx"] = rg.Cx, ["cy"] = rg.Cy, ["z0"] = rg.Z0, ["hull"] = rg.Hull, ["nose"] = rg.Nose, ["tip"] = rg.Tip } : null;
    static JsonNode SeamsJson(Vessel v) => v.Seams.Count == 0 ? null : new JsonArray(v.Seams.Select(sm => (JsonNode)new JsonObject { ["name"] = sm.Name, ["other"] = sm.Other, ["bearing"] = sm.HadBearing, ["touch"] = sm.Touch == null ? null : new JsonArray(sm.Touch.SelectMany(t => new[] { Signed((int)(t.cell >> 42)), Signed((int)((t.cell >> 21) & 0x1FFFFF)), Signed((int)(t.cell & 0x1FFFFF)), t.k }).Select(q => (JsonNode)q).ToArray()), ["cells"] = new JsonArray(sm.Cells.SelectMany(k => new[] { Signed((int)(k >> 42)), Signed((int)((k >> 21) & 0x1FFFFF)), Signed((int)(k & 0x1FFFFF)) }).Select(q => (JsonNode)q).ToArray()) }).ToArray());
    static JsonArray EnginesJson(Vessel v) => new JsonArray(v.Engines.Select(k => (JsonNode)new JsonArray(Signed((int)(k >> 42)), Signed((int)((k >> 21) & 0x1FFFFF)), Signed((int)(k & 0x1FFFFF)))).ToArray());
    /// <summary>What a vessel is besides its blocks: the ring or hull they lie on, its engines lit, its groups, what it was docked from (a saved structure keeps it: <see cref="Blueprint"/>).</summary>
    public static JsonObject Shape(Vessel v) => new() { ["ring"] = RingJson(v), ["seams"] = SeamsJson(v), ["engine_groups"] = EngineGroups.Save(v), ["sas"] = v.Sas, ["boosters_fall"] = v.BoostersFall ? true : null, ["boosters_feed"] = v.BoostersFeed ? true : null };
    internal static void LoadRing(Vessel v, JsonNode n) { if (n["ring"] is JsonObject rj) v.Ring = rj["hull"] is JsonNode hu && (bool)hu ? RingBand.HullSkin((double)rj["r"], (int)rj["width"], (double)rj["cy"], (double)rj["cx"], (double)rj["z0"], (int)rj["n"], rj["nose"] is JsonNode no ? (int)no : 0, rj["tip"] is JsonNode tp ? (double)tp : 0, asSaved: true) : new RingBand((double)rj["r"], (int)rj["layers"], (int)rj["width"], (double)rj["cx"], (double)rj["cy"], (double)rj["z0"], (int)rj["n"]); }
    internal static void LoadParts(Vessel v, JsonNode n)
    {
        if (n["engines"] is JsonArray ea) foreach (var a in ea) v.Engines.Add(Vessel.CellKey((int)a[0], (int)a[1], (int)a[2]));
        if (n["seams"] is JsonArray seamsJ) foreach (var sm in seamsJ.OfType<JsonObject>()) { var ds = new Vessel.DockSeam { Name = (string)sm["name"], Other = (string)sm["other"], HadBearing = sm["bearing"] is JsonNode hb && (bool)hb }; if (sm["cells"] is JsonArray cj) for (int i = 0; i + 2 < cj.Count; i += 3) ds.Cells.Add(Vessel.CellKey((int)cj[i], (int)cj[i + 1], (int)cj[i + 2])); if (sm["touch"] is JsonArray tj) { ds.Touch = new(); for (int i = 0; i + 3 < tj.Count; i += 4) ds.Touch.Add((Vessel.CellKey((int)tj[i], (int)tj[i + 1], (int)tj[i + 2]), (int)tj[i + 3])); } v.Seams.Add(ds); }
        EngineGroups.Load(v, n["engine_groups"]);
    }
    static int Signed(int v21) => (v21 << 11) >> 11;

    public static void Write(string folder, Snap s, Action<string, byte[]> writeAtomic)
    {
        s.Pack(); string dir = Path.Combine(folder, "vessels"); Directory.CreateDirectory(dir);
        foreach (var (id, b) in s.Bins) writeAtomic(Path.Combine(dir, $"v.{id}.bin"), b);
        writeAtomic(Path.Combine(dir, "vessels.json"), s.Json);
        foreach (var f in Directory.GetFiles(dir, "v.*.bin")) // vessels that are gone (put back into the ground)
            if (!int.TryParse(Path.GetFileName(f)[2..^4], out int id) || !s.Bins.ContainsKey(id)) File.Delete(f);
    }

    /// <summary>Fills a with little-endian 16-bit values (as BinaryWriter wrote them) in one read.</summary>
    static void ReadU16(BinaryReader r, ushort[] a)
    {
        var bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan());
        for (int got = 0; got < bytes.Length;) { int n = r.BaseStream.Read(bytes[got..]); if (n <= 0) throw new EndOfStreamException(); got += n; }
        if (!BitConverter.IsLittleEndian) for (int i = 0; i < a.Length; i++) a[i] = System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(a[i]);
    }
    /// <summary>The changed chunks of a loose moon.</summary>
    static void LoadMoon(Vessel v, string bf, Func<int, int> mapBlock, Func<BinaryReader, BlockEntity> readEntity)
    {
        using var r = new BinaryReader(new BufferedStream(new GZipStream(File.OpenRead(bf), CompressionMode.Decompress), 1 << 16)); if (r.ReadInt32() != Magic) return; int nc = r.ReadInt32(); var l = new List<(int x, int y, int z, ushort[] ids, ushort[] st)>(); var ents = new Dictionary<long, BlockEntity>();
        for (int c = 0; c < nc; c++) { int cx = r.ReadInt32(), cy = r.ReadInt32(), cz = r.ReadInt32(); var ids = new ushort[4096]; ReadU16(r, ids); for (int i = 0; i < 4096; i++) ids[i] = (ushort)mapBlock(ids[i]); ushort[] st = null; if (r.ReadBoolean()) ReadU16(r, st = new ushort[4096]); l.Add((cx, cy, cz, ids, st)); }
        int ne = r.ReadInt32(); for (int i = 0; i < ne; i++) { int x = r.ReadInt32(), y = r.ReadInt32(), z = r.ReadInt32(); var e = readEntity(r); if (e != null) ents[Vessel.CellKey(x, y, z)] = e; }
        foreach (var c in l) v.Replace(c.x, c.y, c.z, c.ids, c.st, (x, y, z, id) => ents.TryGetValue(Vessel.CellKey(x, y, z), out var e) && e.BlockId == id ? e : null);
    }
    public static void Load(string folder, Func<int, int> mapBlock, Func<BinaryReader, BlockEntity> readEntity)
    {
        var moon = LooseMoon.Here; Vessels.Clear(); if (moon != null) moon = World.Moon.Make(); // (as it was before anybody came; then what was changed)
        string dir = Path.Combine(folder, "vessels"), jf = Path.Combine(dir, "vessels.json");
        if (!File.Exists(jf)) { if (moon != null) Vessels.Add(moon); return; }
        var j = JsonNode.Parse(File.ReadAllText(jf));
        V3 Vec(JsonNode a) => a is JsonArray v ? new V3((double)v[0], (double)v[1], (double)v[2]) : new V3();
        foreach (var n in j["vessels"]?.AsArray() ?? new JsonArray())
        {
            int id = (int)n["id"]; string bf = Path.Combine(dir, $"v.{id}.bin"); if (n["rock"] is JsonNode) { if (moon != null && File.Exists(bf)) LoadMoon(moon, bf, mapBlock, readEntity); continue; } if (!File.Exists(bf)) continue;
            var v = new Vessel { Id = id, Name = (string)n["name"] ?? "Vessel " + id, Pos = Vec(n["pos"]), Ex = Vec(n["ex"]), Ey = Vec(n["ey"]), Ez = Vec(n["ez"]),
                                 Vel = Vec(n["vel"]), AngVel = Vec(n["ang_vel"]) };
            v.Asleep = n["asleep"] is JsonNode sl ? (bool)sl : true; v.Throttle = n["throttle"] is JsonNode th ? (double)th : 0; v.Sas = n["sas"] is not JsonNode sa || (bool)sa; v.HoldTo = (int?)n["point"] ?? 0; v.Burns = BurnPlan.Load(n["burns"]); v.BoostersFall = n["boosters_fall"] is JsonNode bfl && (bool)bfl; v.BoostersFeed = n["boosters_feed"] is JsonNode bfd && (bool)bfd; if (n["lifted_from"] is JsonArray la) v.LiftedFrom = new V3((double)la[0], (double)la[1], (double)la[2]); v.HookDown = n["hook_down"] is JsonNode hd && (bool)hd; if (n["rotor_hold"] is JsonNode rh) { v.RotorHold = true; v.RotorAlt = (double)rh; }
            v.HoldSpin = n["hold_spin"] is JsonNode hs && (bool)hs; v.SpinL = Vec(n["spin"]);
            if (n["water_store"] is JsonNode ws && (double)ws > 0) VesselWater.SetStore(v, (double)ws);
            LoadRing(v, n); // before its cells: they are placed on it
            LoadParts(v, n);
            if (n["home"] is JsonObject h) { v.Home = true; v.HomeB = (int)h["band"]; v.HomeF = (int)h["face"]; v.HomeX = (int)h["x"]; v.HomeY = (int)h["y"]; v.HomeZ = (int)h["z"]; }
            var cells = new List<(int x, int y, int z, int id, int st)>(); var ents = new Dictionary<long, BlockEntity>();
            // buffered, the chunk arrays read whole: 2-byte reads straight from the decompressor took 19 s for a 300,000-block ring
            using (var r = new BinaryReader(new BufferedStream(new GZipStream(File.OpenRead(bf), CompressionMode.Decompress), 1 << 16)))
            {
                if (r.ReadInt32() != Magic) continue;
                int nc = r.ReadInt32(); var ids = new ushort[4096]; var sts = new ushort[4096];
                for (int c = 0; c < nc; c++)
                {
                    int cx = r.ReadInt32(), cy = r.ReadInt32(), cz = r.ReadInt32();
                    ReadU16(r, ids);
                    bool hasSt = r.ReadBoolean(); if (hasSt) ReadU16(r, sts); else Array.Clear(sts);
                    for (int i = 0; i < 4096; i++)
                    {
                        int b = mapBlock(ids[i]); if (b == 0) continue;
                        cells.Add((cx * 16 + (i & 15), cy * 16 + (i >> 8), cz * 16 + ((i >> 4) & 15), b, sts[i]));
                    }
                }
                int ne = r.ReadInt32();
                for (int i = 0; i < ne; i++) { int x = r.ReadInt32(), y = r.ReadInt32(), z = r.ReadInt32(); var e = readEntity(r); if (e != null) ents[Vessel.CellKey(x, y, z)] = e; }
            }
            foreach (var c in cells) v.Set(c.x, c.y, c.z, c.id, c.st, ents.TryGetValue(Vessel.CellKey(c.x, c.y, c.z), out var e) && e.BlockId == c.id ? e : null);
            Vessels.Add(v);
        }
        if (moon != null) Vessels.Add(moon);
        if (j["next_id"] is JsonNode ni) Vessels.NextId = Math.Max(Vessels.NextId, (int)ni);
        LaunchAutopilot.Load(j["launch_autopilot"] as JsonObject); if (j["moon_pilot"] is JsonObject mp) MoonPilot.Load(mp); TripPilot.Load(j["trip_pilot"] as JsonObject); PlacePilot.Load(j["place_pilot"] as JsonObject);
        LandingAutopilot.Abort(); LandingAutopilot.LoadPad(j["home_pad"]); LandingAutopilot.LoadPads(j["landing_pads"]); BoosterReturn.Load(j["boosters_home"]); OrbitAutopilot.Load(j["orbit_autopilot"] as JsonObject);
        Bearings.Load(j["bearings"]); Joints.Load(j["joints"]);
        VesselDocking.LoadApart(j["undocked_pairs"]); DockAutopilot.Load(j["dock_autopilot"] as JsonObject); // (after the bearings: a ring station's ports)
        if (j["pilot"] is JsonObject pj && Vessels.All.FirstOrDefault(v => v.Id == (int)pj["vessel"]) is { } pv && pv.Get((int)pj["x"], (int)pj["y"], (int)pj["z"]) != 0)
            Pilot.Sit(pv, (int)pj["x"], (int)pj["y"], (int)pj["z"]);
    }
}
