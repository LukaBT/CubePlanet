using System.Text.Json;
using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// Worlds on disk: %APPDATA%/CubePlanet/worlds/&lt;name&gt;/world.json (name, seed, radius, version, player, camera, time, inventory, and the
/// block / item ID tables the save was written with) + regions/*.bin (<see cref="RegionFile"/>) + core.bin (Cartesian core edits).
/// Every touched chunk (player edits, water flow, state changes, block entities) is saved whole; untouched chunks are regenerated from the seed.
/// Loaded chunk records are used as they are instead of generating those chunks (so a later change to the generator does not alter built
/// things). IDs are remapped by name when the asset files changed since the save. Autosave every minute and when the game closes.
/// </summary>
public static class WorldSave
{
    public const int Version = 1;
    public static string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CubePlanet", "worlds");
    /// <summary>Folder of the world being played (null: nothing is saved, e.g. bench runs).</summary>
    public static string Current; public static string CurrentName;
    /// <summary>The save's root folder, and the name of the body whose world is in it (the one it began on). The worlds of others one has flown to are in worlds/NAME in
    /// it (<see cref="Travel"/>); Current is the folder of the one being played.</summary>
    public static string Home, HomeBody;
    /// <summary>A save is opened: where the player is in it (the root's world.json says in which world they were last).</summary>
    public static string Enter(string root)
    {
        Home = root; var j = ReadInfo(root); HomeBody = PlanetOf(j)?.Name ?? "Earth"; string there = (string)j["active"]; if (there != null) { there = Path.Combine(root, there); if (File.Exists(Path.Combine(there, "world.json"))) return there; } return root;
    }

    /// <summary>Saved chunk data by chunk key (guarded by EditLock: chunk workers read it while generating).</summary>
    static readonly Dictionary<long, ushort[]> saved = new();
    public static int SavedCount { get { lock (EditLock) return saved.Count; } }
    public static bool TryGetSaved(long key, out ushort[] d) { lock (EditLock) return saved.TryGetValue(key, out d); }
    /// <summary>Is this chunk stored in the save (call inside EditLock)?</summary>
    public static bool IsSaved(long key) => saved.ContainsKey(key);

    public sealed class Info { public string Name, Folder; public double Radius; public int Seed; public DateTime LastPlayed; public Place At; /* (where in its universe; null: nowhere in one) */ /** <summary>The body its player is on (null: a small planet of before there were others).</summary> */ public string Body; }

    // ---------- world list ----------
    public static List<Info> List()
    {
        var l = new List<Info>();
        if (!Directory.Exists(Root)) return l;
        foreach (var dir in Directory.GetDirectories(Root))
        {
            try
            {
                string f = Path.Combine(dir, "world.json"); if (!File.Exists(f)) continue; var i = Head(File.ReadAllBytes(f)); i.Folder = dir; i.Name ??= Path.GetFileName(dir); i.LastPlayed = File.GetLastWriteTime(f); if (i.Radius > 0) l.Add(i);
            }
            catch { } // not a world folder / damaged: not listed
        }
        return l.OrderByDescending(i => i.LastPlayed).ToList();
    }
    /// <summary>What the list shows of a world.json: only its first level is looked at (its blocks' names and grids, most of a megabyte, are passed over).</summary>
    static Info Head(byte[] b)
    {
        var i = new Info(); var r = new Utf8JsonReader(b); string active = null; r.Read(); if (r.TokenType != JsonTokenType.StartObject) throw new InvalidDataException("not a world");
        while (r.Read() && r.TokenType == JsonTokenType.PropertyName)
        {
            string k = r.GetString(); r.Read();
            switch (k)
            {
                case "name": i.Name = r.GetString(); break; case "radius": i.Radius = r.GetDouble(); break; case "seed": i.Seed = r.GetInt32(); break; case "active": active = r.TokenType == JsonTokenType.String ? r.GetString() : null; break;
                case "planet": if (r.TokenType == JsonTokenType.StartObject) { using var d = JsonDocument.ParseValue(ref r); if (d.RootElement.TryGetProperty("name", out var n)) i.Body = n.GetString(); if (d.RootElement.TryGetProperty("at", out var at) && at.ValueKind == JsonValueKind.String) i.At = Place.Parse(at.GetString()); } break;
                default: r.Skip(); break;
            }
        }
        if (active != null) { i.Body = active.Split('/', '\\')[^1]; if (Place.Parse(i.Body.Replace('-', ':')) is { } p) i.At = p; } return i;
    }
    /// <summary>When the world being played was opened (kept in it: the list says so).</summary>
    public static DateTime Opened = DateTime.Now;
    /// <summary>The planet or moon a saved world's player is on, how many vessels there are there, where they were ("aboard Starship") and when it was last opened (null: from before that was kept).</summary>
    public static PlanetDef Look(Info w, out int ships, out string place, out DateTime? opened)
    {
        place = ""; opened = null; var names = new Dictionary<int, string>(); int pilot = -1;
        string folder = w.Folder; var j = ReadInfo(folder); if ((string)j["active"] is { } a && File.Exists(Path.Combine(folder, a, "world.json"))) j = ReadInfo(folder = Path.Combine(folder, a)); ships = 0;
        string v = Path.Combine(folder, "vessels", "vessels.json"); if (File.Exists(v)) try { using var d = JsonDocument.Parse(File.ReadAllBytes(v)); var l = d.RootElement.GetProperty("vessels"); ships = l.GetArrayLength(); foreach (var o in l.EnumerateArray()) names[o.GetProperty("id").GetInt32()] = o.GetProperty("name").GetString(); if (d.RootElement.TryGetProperty("pilot", out var pi) && pi.ValueKind == JsonValueKind.Object) pilot = pi.GetProperty("vessel").GetInt32(); } catch { }
        if (DateTime.TryParse((string)j["opened"], System.Globalization.CultureInfo.InvariantCulture, out var op)) opened = op;
        if (j["player"] is JsonObject pl && pl["pos"] is JsonArray q)
        {
            var at = new V3((double)q[0], (double)q[1], (double)q[2]); double high = at.Len - (double)j["radius"], la = OrbitPlan.Lat(at) * 180 / Math.PI, lo = OrbitPlan.Lon(at) * 180 / Math.PI; string of = null; int ride = pl["ride"] is JsonObject r ? (int)r["vessel"] : -1;
            if (names.TryGetValue(pilot, out of)) place = "flying " + of; else if (names.TryGetValue(ride, out of)) place = "aboard " + of; else if (!(bool)pl["on"]) place = "free camera"; else if (high > 20000) place = FormattableString.Invariant($"{high / 1000:0} km up"); else place = FormattableString.Invariant($"at {Math.Abs(la):0.0} {(la < 0 ? "S" : "N")} {Math.Abs(lo):0.0} {(lo < 0 ? "W" : "E")}");
        }
        return PlanetOf(j);
    }
    /// <summary>Another name for a saved world (its folder keeps its own); it stays where it is in the list.</summary>
    public static void Rename(Info w, string name) { string f = Path.Combine(w.Folder, "world.json"); var at = File.GetLastWriteTime(f); var j = ReadInfo(w.Folder); j["name"] = name; WriteAtomic(f, System.Text.Encoding.UTF8.GetBytes(j.ToJsonString(new JsonSerializerOptions { WriteIndented = true }))); File.SetLastWriteTime(f, at); }
    /// <summary>Where deleted worlds go: beside the others, out of the list.</summary>
    public static string Bin => Path.Combine(Path.GetDirectoryName(Root), "deleted_worlds");
    public static string FolderFor(string name)
    {
        var safe = new string(name.Trim().Select(c => char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' ? c : '_').ToArray()).Trim();
        if (safe.Length == 0) safe = "world";
        return Path.Combine(Root, safe);
    }
    /// <summary>Takes a world out of the list: moved to <see cref="Bin"/>, nothing of it is lost. Where to.</summary>
    public static string Delete(Info w)
    {
        if (!Path.GetFullPath(w.Folder).StartsWith(Path.GetFullPath(Root) + Path.DirectorySeparatorChar) || !Directory.Exists(w.Folder)) throw new IOException("it is not there any more"); Directory.CreateDirectory(Bin); string to = Path.Combine(Bin, Path.GetFileName(w.Folder)); for (int n = 2; Directory.Exists(to); n++) to = Path.Combine(Bin, Path.GetFileName(w.Folder) + " " + n); Directory.Move(w.Folder, to); return to;
    }
    public static void BringBack(Info w, string from) { if (Directory.Exists(w.Folder)) throw new IOException("there is another world in its place"); Directory.Move(from, w.Folder); }
    public static void WriteAtomic(string path, byte[] data) { string tmp = path + ".tmp"; File.WriteAllBytes(tmp, data); for (int i = 0; ; i++) try { File.Move(tmp, path, true); return; } catch (Exception e) when (i < 20 && e is IOException or UnauthorizedAccessException) { if (i >= 20) throw; Thread.Sleep(15); } } // (a virus scanner or an indexer may have the file open for a moment)

    // ---------- save ----------
    // A save is a snapshot taken on the main thread (copies of the touched chunks, entity bytes, core.bin, world.json: a few ms) and the slow
    // part (generating unloaded touched chunks, compressing, writing files) run by Write. Autosave runs Write on a background thread, so the game
    // does not freeze for ~70 ms per 100+ edited chunks every minute; SAVE NOW, closing the game and the self-test write right away.
    static double autosaveT;
    static Task pending;
    public static void Tick(double dt)
    {
        if (Current == null) return;
        if (pending is { IsCompleted: true })
        {
            if (pending.IsFaulted) UI.Note("Saving failed: " + pending.Exception?.GetBaseException().Message, 6); else UI.Note("World saved", 1.5);
            pending = null;
        }
        autosaveT += dt; if (autosaveT < 60 * Math.Clamp(Settings.SET.save, 1, 30) || pending != null) return; autosaveT = 0;
        try { var snap = Snapshot(Current, CurrentName); pending = Task.Run(() => Write(snap)); } catch (Exception e) { UI.Note("Saving failed: " + e.Message, 6); }
    }
    /// <summary>Waits for a running autosave (before saving again, loading or quitting).</summary>
    // ---------- a ship going over to another world (Travel)
    /// <summary>The vessels with what rides in them, the rooms and wires aboard, as a save has them.</summary>
    public static JsonObject TakeParty(List<Vessel> party, out Dictionary<string, (int count, byte[] data)> things, out JsonArray rooms, out JsonArray wires)
    {
        var ids = party.Select(v => v.Id).ToHashSet(); var snap = VesselSave.Take(WriteEntity, v => ids.Contains(v.Id)); snap.Pack(); var root = JsonNode.Parse(System.Text.Encoding.UTF8.GetString(snap.Json)).AsObject(); foreach (string k in new[] { "launch_autopilot", "orbit_autopilot", "dock_autopilot", "landing_pads", "home_pad", "next_id", "moon_pilot" }) root.Remove(k); // (the flight to a moon goes on as it is: MoonPilot.Arrived)
        var bins = new JsonObject(); foreach (var (id, b) in snap.Bins) bins[id.ToString()] = Convert.ToBase64String(b); root["bins"] = bins;
        if (Pilot.Seated && !ids.Contains(Pilot.V.Id)) root.Remove("pilot");
        things = EntitySave.Snapshot(e => e.Ride is { } r && ids.Contains(r.Id)); rooms = new(GasRooms.Save().Where(r => r["valve"] is JsonArray { Count: > 5 } v && ids.Contains((int)v[5])).Select(r => r.DeepClone()).ToArray());
        wires = new(Wires.Save(l => ids.Contains(l.A.V)).Select(w => w.DeepClone()).ToArray()); return root;
    }
    /// <summary>Puts them into the save of another world, so that it opens with them in it.</summary>
    public static void AddParty(string folder, JsonObject ships, Dictionary<string, (int count, byte[] data)> things, JsonArray rooms, JsonArray wires)
    {
        string dir = Path.Combine(folder, "vessels"), f = Path.Combine(dir, "vessels.json"); Directory.CreateDirectory(dir); foreach (var (id, b) in ships["bins"].AsObject()) WriteAtomic(Path.Combine(dir, $"v.{id}.bin"), Convert.FromBase64String((string)b));
        var there = File.Exists(f) ? JsonNode.Parse(File.ReadAllText(f)).AsObject() : new JsonObject(); var ids = ships["vessels"].AsArray().Select(v => (int)v["id"]).ToHashSet();
        foreach (string k in new[] { "vessels", "bearings", "joints", "undocked_pairs" }) { var l = there[k] as JsonArray ?? new JsonArray(); if (k == "vessels") foreach (var old in l.Where(v => ids.Contains((int)v["id"])).ToList()) l.Remove(old); if (ships[k] is JsonArray more) foreach (var n in more) l.Add(n.DeepClone()); if (there[k] == null && l.Count > 0) there[k] = l; }
        there.Remove("pilot"); there.Remove("moon_pilot"); there.Remove("trip_pilot"); there.Remove("place_pilot"); if (ships["pilot"] is { } p) there["pilot"] = p.DeepClone(); WriteAtomic(f, System.Text.Encoding.UTF8.GetBytes(there.ToJsonString()));
        EntitySave.Write(folder, things, "e.aboard.");
        var j = ReadInfo(folder).AsObject(); foreach (var (k, more) in new[] { ("gas_rooms", rooms), ("wires", wires) }) { var l = j[k] as JsonArray; if (l == null) j[k] = l = new JsonArray(); foreach (var n in more) l.Add(n.DeepClone()); } j["entity_next_uid"] = Math.Max((long?)j["entity_next_uid"] ?? 0, Entities.NextUid); WriteAtomic(Path.Combine(folder, "world.json"), System.Text.Encoding.UTF8.GetBytes(j.ToJsonString()));
    }
    /// <summary>Takes vessels that went away out of the save they left, with all that was aboard.</summary>
    public static void Dropped(string folder, HashSet<int> ids)
    {
        string dir = Path.Combine(folder, "vessels"), f = Path.Combine(dir, "vessels.json"); if (!File.Exists(f)) return; var j = JsonNode.Parse(File.ReadAllText(f)).AsObject(); bool Is(JsonNode n) => n != null && ids.Contains((int)n);
        void Out(JsonNode l, Func<JsonNode, bool> which) { if (l is JsonArray a) foreach (var n in a.Where(which).ToList()) a.Remove(n); }
        Out(j["vessels"], v => Is(v["id"])); Out(j["bearings"], b => Is(b["ring"]) || Is(b["spine"])); Out(j["joints"], b => Is(b["a"]) || Is(b["b"])); Out(j["undocked_pairs"], b => Is(b[0]) || Is(b[1])); j.Remove("pilot"); foreach (string k in new[] { "launch_autopilot", "orbit_autopilot", "dock_autopilot", "moon_pilot" }) if (j[k] is { } ap && Is(ap["vessel"])) j.Remove(k);
        WriteAtomic(f, System.Text.Encoding.UTF8.GetBytes(j.ToJsonString())); foreach (int id in ids) { string b = Path.Combine(dir, $"v.{id}.bin"); if (File.Exists(b)) File.Delete(b); }
        var w = ReadInfo(folder).AsObject(); Out(w["gas_rooms"], r => r["valve"] is JsonArray { Count: > 5 } v && Is(v[5])); Out(w["wires"], l => l["a"] is JsonArray { Count: > 6 } p && Is(p[6])); if (w["player"] is JsonObject pl) pl["ride"] = null; WriteAtomic(Path.Combine(folder, "world.json"), System.Text.Encoding.UTF8.GetBytes(w.ToJsonString())); // (what rode in them finds no vessel there and is left out when it is opened)
    }
    /// <summary>Were a save's blocks, items and creatures numbered as they are now?</summary>
    public static bool SameIds(JsonNode j) => j["block_ids"] is JsonObject b && b.Count == GameAssets.BlockReg.All.Count() && GameAssets.BlockReg.All.All(d => (int?)b[d.FullName] == d.Id) && j["item_ids"] is JsonObject i && i.Count == GameAssets.ItemReg.All.Count() && GameAssets.ItemReg.All.All(d => (int?)i[d.FullName] == d.Id) && j["entity_ids"] is JsonObject e && GameAssets.EntityReg.All.All(d => (int?)e[d.FullName] == d.Id);
    public static void WaitPending() { var t = pending; pending = null; try { t?.Wait(); } catch { } }
    /// <summary>A save made and thrown away while a world opens: the first one compiles its code and copies all there is, 80 ms of a frame a minute into the game.</summary>
    public static void Rehearse(string folder, string name) { try { Snapshot(folder, name); } catch { } }
    public static void Save() { if (Current != null) SaveTo(Current, CurrentName); }

    public static void SaveTo(string folder, string name) { WaitPending(); Write(Snapshot(folder, name)); }

    sealed class SaveSnap { public string Folder, Root; public List<RegionFile.Record> Recs = new(); public byte[] Core; public JsonObject World; public (BlockPos p, int id, int st)[] Grid; public Dictionary<string, (int count, byte[] data)> Entities; public VesselSave.Snap Vessels; }

    /// <summary>What the last snapshot took of the game's own thread (ms): chunks and their machines, the core, entities, vessels, world.json.</summary>
    public static readonly double[] SnapMs = new double[5];
    static SaveSnap Snapshot(string folder, string name)
    {
        long tk = System.Diagnostics.Stopwatch.GetTimestamp(); void Lap(int i) { long n = System.Diagnostics.Stopwatch.GetTimestamp(); SnapMs[i] = (n - tk) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; tk = n; }
        var snap = new SaveSnap { Folder = folder };
        // touched band chunks: edited (ecount > 0) or loaded from the save
        var keys = new HashSet<long>();
        lock (EditLock) { foreach (var kv in ecount) if (kv.Value > 0) keys.Add(kv.Key); foreach (var k in saved.Keys) keys.Add(k); }
        var ents = BlockStates.entities.Values.Where(e => e.Pos.V == 0).GroupBy(e => e.Pos.Core ? long.MinValue : ck(e.Pos.B, e.Pos.F, e.Pos.X >> 5, e.Pos.Y >> 5, e.Pos.Z >> 5)).ToDictionary(g => g.Key, g => g.ToList());
        foreach (long k in keys)
        {
            var (bf, cx, cy, cz) = DecodeKey(k); int b = bf / 6, f = bf % 6;
            if (b >= bands.Count) continue;
            var rec = new RegionFile.Record { Band = b, Face = f, Cx = cx, Cy = cy, Cz = cz };
            // loaded chunks are copied now; the others are generated (edits and saved data applied) by Write
            if (chunks.TryGetValue(k, out var ch) && ch.d != null && !ch.core) { rec.D = (ushort[])ch.d.Clone(); var st = ch.st; rec.St = st != null && st.AsSpan().IndexOfAnyExcept((ushort)0) >= 0 ? (ushort[])st.Clone() : null; }
            if (ents.TryGetValue(k, out var el))
            {
                using var ms = new MemoryStream(); using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) foreach (var e in el) WriteEntity(w, e);
                rec.EntityBytes = ms.ToArray(); rec.EntityCount = el.Count;
            }
            snap.Recs.Add(rec);
        }
        Lap(0);
        // the Cartesian core: its edits are few, kept as a list
        using (var ms = new MemoryStream())
        using (var w = new BinaryWriter(ms))
        {
            w.Write(CoreGrid.coreEd.Count); foreach (var kv in CoreGrid.coreEd) { w.Write(kv.Key); w.Write(kv.Value); }
            List<KeyValuePair<long, ushort>> cst; lock (EditLock) cst = BlockStates.states.Where(kv => IsCoreKey(kv.Key)).ToList();
            w.Write(cst.Count); foreach (var kv in cst) { w.Write(kv.Key); w.Write(kv.Value); }
            var ce = ents.TryGetValue(long.MinValue, out var cel) ? cel : new List<BlockEntity>();
            w.Write(ce.Count); foreach (var e in ce) WriteEntity(w, e);
            w.Flush(); snap.Core = ms.ToArray();
        }
        Lap(1); snap.Entities = EntitySave.Snapshot(); // dropped items, animals, projectiles (not the player: world.json)
        Lap(2); snap.Vessels = VesselSave.Take(WriteEntity); Lap(3); // rockets: vessels/ (their own chunks)
        var wj = WorldJson(name); if (Home != null && folder != Home && folder.StartsWith(Home)) snap.Root = Path.Combine(Home, "world.json"); snap.World = wj; snap.Grid = GridCache.Copy(); // (made text by Write, on its own thread)
        Lap(4); return snap;
    }

    static void Write(SaveSnap snap)
    {
        Directory.CreateDirectory(Path.Combine(snap.Folder, "regions"));
        var regions = new Dictionary<string, List<RegionFile.Record>>();
        foreach (var rec in snap.Recs)
        {
            if (rec.D == null)
            {
                var tmp = new Chunk { key = ck(rec.Band, rec.Face, rec.Cx, rec.Cy, rec.Cz), band = rec.Band, face = rec.Face, cx = rec.Cx, cy = rec.Cy, cz = rec.Cz };
                ChunkGenerator.Ensure(tmp); rec.D = tmp.d; rec.St = tmp.st != null && tmp.st.Any(v => v != 0) ? tmp.st : null;
            }
            string rn = RegionFile.NameOf(rec.Band, rec.Face, rec.Cx, rec.Cy, rec.Cz);
            if (!regions.TryGetValue(rn, out var rl)) regions[rn] = rl = new();
            rl.Add(rec);
        }
        foreach (var (rn, recs) in regions) RegionFile.Write(Path.Combine(snap.Folder, "regions", rn), recs, WriteEntity);
        WriteAtomic(Path.Combine(snap.Folder, "core.bin"), snap.Core);
        EntitySave.Write(snap.Folder, snap.Entities);
        VesselSave.Write(snap.Folder, snap.Vessels, WriteAtomic);
        snap.World["grid_cache"] = GridCache.Text(snap.Grid); WriteAtomic(Path.Combine(snap.Folder, "world.json"), System.Text.Encoding.UTF8.GetBytes(snap.World.ToJsonString(new JsonSerializerOptions { WriteIndented = true }))); // last: a world.json on disk means the rest is there
        if (snap.Root != null && File.Exists(snap.Root))
        {   // on another body: the save's root says so (it opens there), and that it was played now
            var r = JsonNode.Parse(File.ReadAllText(snap.Root)); string there = Path.GetRelativePath(Path.GetDirectoryName(snap.Root), snap.Folder).Replace('\\', '/'); if ((string)r["active"] != there) { r["active"] = there; WriteAtomic(snap.Root, System.Text.Encoding.UTF8.GetBytes(r.ToJsonString())); } else File.SetLastWriteTimeUtc(snap.Root, DateTime.UtcNow);
        }
    }
    static bool IsCoreKey(long k) => k >= long.MinValue + 1 && k < long.MinValue + 1 + (1L << 24);

    /// <summary>--newterrain NAME: a copy of a saved world that takes the newest terrain where nothing was built or dug (the chunks that were edited come
    /// along as they are, so their edges may not meet the ground round them); the world itself is left alone.</summary>
    public static int CopyWithNewTerrain(string name)
    {
        var w = List().FirstOrDefault(i => i.Name == name); if (w == null) { Console.WriteLine($"NEWTERRAIN no world '{name}' in {Root}"); return 1; }
        var j = ReadInfo(w.Folder); if (TerrainOf(j) >= World.TerrainLatest) { Console.WriteLine($"NEWTERRAIN '{name}' has the newest terrain already"); return 1; }
        string copy = name + " (new terrain)", to = FolderFor(copy); if (Directory.Exists(to)) { Console.WriteLine($"NEWTERRAIN '{to}' is there already: not touching it"); return 1; }
        foreach (string d in Directory.GetDirectories(w.Folder, "*", SearchOption.AllDirectories)) Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(w.Folder, d))); Directory.CreateDirectory(to);
        foreach (string f in Directory.GetFiles(w.Folder, "*", SearchOption.AllDirectories)) File.Copy(f, Path.Combine(to, Path.GetRelativePath(w.Folder, f)));
        j["name"] = copy; j["terrain"] = World.TerrainLatest; j["planet"] = null; File.WriteAllText(Path.Combine(to, "world.json"), j.ToJsonString()); Console.WriteLine($"NEWTERRAIN made '{copy}' in {to}; '{name}' is as it was"); return 0;
    }
    /// <summary>The terrain version a saved world was made with (none written: 1, before there were any).</summary>
    /// <summary>The energy multiplier a world was made with (EnergyRules; 0: one of before). All worlds of a save have that of the one it began on.</summary>
    /// <summary>Do the bodies of a save turn (<see cref="Turning"/>)? Every world of it does as the one it began on.</summary>
    public static bool TurnsOf(JsonNode j) { try { if (Home != null && Home != Current && File.Exists(Path.Combine(Home, "world.json"))) j = ReadInfo(Home); } catch { } return (bool?)j?["turns"] ?? false; }
    /// <summary>How fast going through air heats ships in this world (Reentry.Mult; none written: a world from before, no heat).</summary>
    public static int StarsOf(JsonNode j) { try { if (Home != null && Home != Current && File.Exists(Path.Combine(Home, "world.json"))) j = ReadInfo(Home); } catch { } return (int?)j?["stars"] ?? 1; } // (the rules its universe's stars are made by: Universe.Rules)
    public static double HeatOf(JsonNode j) { try { if (Home != null && Home != Current && File.Exists(Path.Combine(Home, "world.json"))) j = ReadInfo(Home); } catch { } return (double?)j?["heat"] ?? 0; }
    public static double EnergyOf(JsonNode j) { try { if (Home != null && Home != Current && File.Exists(Path.Combine(Home, "world.json"))) j = ReadInfo(Home); } catch { } return (double?)j?["energy"] ?? 0; }
    public static int TerrainOf(JsonNode j) => j["terrain"] is { } t ? (int)t : 1;
    /// <summary>The planet a saved world is on (terrain version 3; none written: Earth at its radius).</summary>
    public static PlanetDef PlanetOf(JsonNode j) => TerrainOf(j) >= 3 ? PlanetDef.Load(j["planet"]) : null;
    static JsonObject WorldJson(string name)
    {
        JsonArray V(V3 v) => new(v.X, v.Y, v.Z);
        JsonArray Stacks(ItemStack[] a) { var r = new JsonArray(); foreach (var s in a) r.Add(s == null || s.IsEmpty ? null : new JsonObject { ["item"] = s.Def?.FullName ?? "?", ["count"] = s.Count, ["state"] = s.State }); return r; }
        var blocks = new JsonObject(); foreach (var b in GameAssets.BlockReg.All) blocks[b.FullName] = b.Id;
        var items = new JsonObject(); foreach (var i in GameAssets.ItemReg.All) items[i.FullName] = i.Id;
        return new JsonObject
        {
            ["name"] = name, ["opened"] = Opened.ToString("s"), ["version"] = Version, ["seed"] = SEEDV, ["radius"] = R, ["terrain"] = TerrainV, ["planet"] = TerrainV >= 3 ? World.Planet.Save() : null, ["energy"] = EnergyRules.Real ? EnergyRules.Mult : null, ["heat"] = Reentry.Mult > 0 ? Reentry.Mult : null, ["turns"] = Turning.On ? true : null, ["stars"] = Universe.Rules > 1 ? Universe.Rules : null, ["sky_ahead"] = Turning.On ? Sky.Ahead : null, ["saved"] = DateTime.Now.ToString("s"),
            ["camera"] = new JsonObject { ["pos"] = new JsonArray(C.x, C.y, C.z), ["forward"] = V(C.f), ["up"] = V(C.u) },
            ["player"] = new JsonObject { ["on"] = P.on, ["fly"] = P.fly, ["pos"] = V(P.p), ["space"] = P.space || P.ride != null, ["vel"] = V(Riding.WorldVel()), ["selected"] = PlayerInventory.Selected,
                                          // aboard a vessel: which, where in its grid and which way up, so loading puts the player back there (free flight's push out of
                                          // blocks, with the planet's up, could shove them out of a cramped room: through a ring station's bearing)
                                          ["ride"] = P.ride is { } rv && Vessels.All.Contains(rv) ? new JsonObject { ["vessel"] = rv.Id, ["lp"] = V(P.lp), ["up_axis"] = Riding.UpAxis, ["up_sign"] = Riding.UpSign } : null },
            ["sun_angle"] = SUNA, ["sky_day"] = Sky.Day, ["sky_epoch"] = Sky.Epoch, ["sky_lost"] = Sky.Lost, ["sky_hours"] = Orrery.Hours, ["sky_turn"] = Orrery.Turned,
            ["water_reservoir"] = WaterSim.Reservoir, // water cycle: units in the sea / air (springs draw from it)
            ["wires"] = Wires.Save(), // power lines between pylons / connectors
            ["grid_cache"] = null, // grid blocks of unloaded land (put in by Write)
            ["gas_rooms"] = GasRooms.Save(), // sealed rooms: valve, gas, pool
            ["atmosphere"] = Atmosphere.Save(), // the planet's air (earth / mars / venus / none)
            ["wind_clock"] = Kinetics.Clock, // the wind: where it is in its slow changes
            ["wind_set"] = Kinetics.IsNatural ? null : new JsonObject { ["speed"] = Kinetics.WindSpeed, ["from"] = Kinetics.FromBearing }, // wind set in the settings (null = natural)
            ["inventory"] = new JsonObject { ["hotbar"] = Stacks(PlayerInventory.Hotbar), ["main"] = Stacks(PlayerInventory.Main) },
            ["block_ids"] = blocks, ["item_ids"] = items, ["entity_ids"] = EntitySave.IdTable(), ["entity_next_uid"] = Entities.NextUid,
            ["animal_clock"] = GameClock.Save(), // game days (animals' hunger and thirst)
        };
    }

    // ---------- block entities ----------
    static void WriteEntity(BinaryWriter w, BlockEntity e)
    {
        var p = e.Pos; w.Write(p.Core); w.Write(p.B); w.Write(p.F); w.Write(p.X); w.Write(p.Y); w.Write(p.Z); w.Write(e.BlockId);
        w.Write(e.Numbers.Count); foreach (var (k, v) in e.Numbers) { w.Write(k); w.Write(v); }
        w.Write(e.Inventories.Count);
        foreach (var (k, inv) in e.Inventories)
        {
            w.Write(k); w.Write(inv.Length);
            foreach (var s in inv) { bool has = s != null && !s.IsEmpty; w.Write(has ? s.Item : 0); if (has) { w.Write(s.Count); w.Write(s.State); } }
        }
    }
    static int[] blockMap, itemMap; // saved ID -> current ID while loading
    static BlockEntity ReadEntity(BinaryReader r, BlockPos _)
    {
        var p = new BlockPos(r.ReadBoolean(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
        int id = MapBlock(r.ReadInt32());
        var d = id > 0 ? DEFS[id] : null; var e = d != null ? new BlockEntity(p, id, d.State) : null; // a block removed from the game: its data is skipped
        int nn = r.ReadInt32(); for (int i = 0; i < nn; i++) { string k = r.ReadString(); double v = r.ReadDouble(); e?.SetNum(k, v); }
        int ni = r.ReadInt32();
        for (int i = 0; i < ni; i++)
        {
            string k = r.ReadString(); int n = r.ReadInt32(); var inv = e?.Inv(k);
            for (int s = 0; s < n; s++)
            {
                int item = r.ReadInt32(); if (item == 0) continue;
                int count = r.ReadInt32(); uint st = r.ReadUInt32(); item = MapItem(item);
                if (inv != null && s < inv.Length && item != 0) inv[s] = new ItemStack(item, count, st);
            }
        }
        return e;
    }
    static int MapBlock(int id) => blockMap == null ? id : id >= 0 && id < blockMap.Length ? blockMap[id] : 0;
    static int MapItem(int id) => itemMap == null ? id : id >= 0 && id < itemMap.Length ? itemMap[id] : 0;
    /// <summary>Blocks / items renamed since older saves (old full name -> new): their cells and stacks keep working.</summary>
    static readonly Dictionary<string, string> Renamed = new()
    {
        ["base:water_pipe"] = "base:liquid_pipe", ["base:water_turbine"] = "base:liquid_turbine", ["base:water_pump"] = "base:liquid_pump",
        ["base:large_pipe"] = "base:large_liquid_pipe", ["base:pipe_valve"] = "base:liquid_pipe_valve", ["base:liquid_tank_wall"] = "base:tank_wall",
        ["base:liquid_tank_window"] = "base:tank_window", ["base:tank_valve"] = "base:valve", ["base:liquid_tank_valve"] = "base:valve", ["base:hydrogen_tank"] = "base:tank", ["base:gas_tank"] = "base:tank", ["base:high_pressure_gas_tank"] = "base:high_pressure_tank", ["base:gas_tank_valve"] = "base:valve",
        ["base:elevator_3x3"] = "base:elevator_car_3x3", ["base:elevator_5x5"] = "base:elevator_car_5x5",
        ["base:blast_furnace"] = "base:smelter", ["base:copper_smelter"] = "base:smelter", ["base:oxygen_furnace"] = "base:refiner",
        ["base:electrolytic_refinery"] = "base:refiner", ["base:coke"] = "base:coal",
        ["base:compressor"] = "base:gas_compressor", // the item (the old block stays and turns itself into a gas compressor)
        ["base:iron_dust"] = "base:crushed_iron_ore", ["base:gold_dust"] = "base:crushed_gold_ore", ["base:copper_dust"] = "base:crushed_copper_ore",
    };
    static int[] BuildMap(JsonObject saved, Func<string, int> current)
    {
        if (saved == null) return null;
        int max = saved.Select(kv => (int)kv.Value).DefaultIfEmpty(0).Max(); var m = new int[max + 1];
        foreach (var (name, v) in saved) { int id = current(name); if (id == 0 && Renamed.TryGetValue(name, out var nn)) id = current(nn); m[(int)v] = id; }
        return m;
    }

    // ---------- load (after World.InitWorld with the saved radius and seed) ----------
    public static JsonNode ReadInfo(string folder) => JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "world.json")));

    public static void LoadInto(string folder, bool restorePlayer = true)
    {
        WaitPending();
        var j = ReadInfo(folder); EnergyRules.Mult = EnergyOf(j); Reentry.Mult = HeatOf(j); Turning.On = TurnsOf(j); Universe.Rules = StarsOf(j); Sky.Ahead = (double?)j["sky_ahead"] ?? 0; if (Turning.On && restorePlayer) { Sky.Epoch = (double?)j["sky_epoch"] ?? Sky.Epoch; Sky.Day = (double?)j["sky_day"] ?? Sky.Day; } if (Turning.On) Orrery.Season(false); else Turning.Set(new V3(), false); // (the clock first: how the world turns)
        blockMap = BuildMap(j["block_ids"] as JsonObject, n => GameAssets.BlockReg.Has(n) ? GameAssets.BlockReg.Id(n) : 0);
        itemMap = BuildMap(j["item_ids"] as JsonObject, n => GameAssets.ItemReg.Has(n) ? GameAssets.ItemReg.Id(n) : 0);
        try
        {
            string rd = Path.Combine(folder, "regions");
            if (Directory.Exists(rd))
                foreach (var file in Directory.GetFiles(rd, "r.*.bin"))
                    foreach (var rec in RegionFile.Read(file, ReadEntity))
                    {
                        if (rec.Band >= bands.Count) continue;
                        for (int i = 0; i < rec.D.Length; i++) rec.D[i] = (ushort)MapBlock(rec.D[i]);
                        long key = ck(rec.Band, rec.Face, rec.Cx, rec.Cy, rec.Cz);
                        lock (EditLock)
                        {
                            saved[key] = rec.D; ecount.TryAdd(key, 0); // ecount: the loader creates the chunk even where it would skip deep stone
                            if (rec.St != null)
                                for (int y = 0; y < 32; y++) for (int z = 0; z < 32; z++) for (int x = 0; x < 32; x++)
                                            { ushort s = rec.St[x + 32 * (z + 32 * y)]; if (s != 0) BlockStates.states[ekOf(rec.Band, rec.Face, rec.Cx * 32 + x, rec.Cy * 32 + y, rec.Cz * 32 + z)] = s; }
                        }
                        foreach (var e in rec.Entities) BlockStates.entities[e.Pos.Key] = e;
                        if (chunks.TryGetValue(key, out var ch)) { ch.d = null; ch.st = null; ch.gst = 0; ch.dirty = true; } // regenerate from the save
                    }
            string core = Path.Combine(folder, "core.bin");
            if (File.Exists(core))
                using (var r = new BinaryReader(File.OpenRead(core)))
                {
                    int n = r.ReadInt32(); for (int i = 0; i < n; i++) { int k = r.ReadInt32(); CoreGrid.coreEd[k] = (ushort)MapBlock(r.ReadUInt16()); }
                    n = r.ReadInt32(); lock (EditLock) for (int i = 0; i < n; i++) { long k = r.ReadInt64(); BlockStates.states[k] = r.ReadUInt16(); }
                    n = r.ReadInt32(); for (int i = 0; i < n; i++) { var e = ReadEntity(r, default); if (e != null) BlockStates.entities[e.Pos.Key] = e; }
                }
            // entities (dropped items, animals ...): their own files, type IDs remapped by name like blocks
            EntitySave.Load(folder, j["entity_ids"] as JsonObject, MapItem);
            VesselSave.Load(folder, MapBlock, r => ReadEntity(r, default)); VesselSave.Prepare();
            if (j["entity_next_uid"] is JsonNode nu) Entities.NextUid = Math.Max(Entities.NextUid, (long)nu);
        }
        finally { blockMap = itemMap = null; }
        // world state (not the player): the water cycle reservoir and the wind
        WaterSim.Reservoir = j["water_reservoir"] is JsonNode wr ? (double)wr : WaterSim.DefaultReservoir; Kinetics.Clock = j["wind_clock"] is JsonNode wc ? (double)wc : 0;
        if (j["wind_set"] is JsonObject ws) Kinetics.SetWind((double)ws["speed"], (double)ws["from"]); else Kinetics.Natural();
        GameClock.Load(j["animal_clock"]);
        Wires.Load(j["wires"]); GridCache.Load(j["grid_cache"]); GasRooms.Load(j["gas_rooms"]); Tanks.Load(j["tanks"]); Atmosphere.Load(j["atmosphere"]);
        if (!restorePlayer) return;
        // player, camera, time, inventory
        itemMap = BuildMap(j["item_ids"] as JsonObject, n => GameAssets.ItemReg.Has(n) ? GameAssets.ItemReg.Id(n) : 0);
        V3 Vec(JsonNode a) => new((double)a[0], (double)a[1], (double)a[2]);
        var cam = j["camera"]; var cp = Vec(cam["pos"]); C.x = cp.X; C.y = cp.Y; C.z = cp.Z; C.f = Vec(cam["forward"]); C.u = Vec(cam["up"]);
        var pl = j["player"]; P.on = (bool)pl["on"]; P.fly = (bool)pl["fly"]; P.p = Vec(pl["pos"]); PlayerInventory.Selected = Math.Clamp((int)pl["selected"], 0, 9);
        P.vh = new V3(); P.vu = 0; P.space = (bool?)pl["space"] ?? false; P.vel = pl["vel"] != null ? Vec(pl["vel"]) : new V3(); if (P.on) SyncCam();
        if (pl["ride"] is JsonObject rj && Vessels.ById((int)rj["vessel"]) is { } rv && P.on)
        {   // back aboard where they were
            V3 lp = Vec(rj["lp"]); P.p = rv.ToWorld(lp); Riding.Board(rv, P.vel); P.lp = lp; P.p = rv.ToWorld(lp);
            Riding.UpAxis = (int?)rj["up_axis"] ?? 1; Riding.UpSign = (int?)rj["up_sign"] ?? 1; SyncCam();
        }
        SUNA = (double)j["sun_angle"]; Sky.Lost = (double?)j["sky_lost"] ?? 0; if ((double?)j["sky_epoch"] is { } se) Sky.Epoch = se; if (j["sky_day"] is { } sd) Sky.Day = (double)sd;
        else { double t = (Atmosphere.Own != null ? World.Planet.Tilt : Settings.SET.tilt) * Math.PI / 180; V3 g = new(C.x, C.y, C.z); SetHour(12 + (SUNA - Math.Atan2(g.Y * Math.Sin(t) - g.Z * Math.Cos(t), g.X)) / (2 * Math.PI) * 24); } // (saved when the sun still went from west to east: the same hour of the day)
        Orrery.Season(false);
        void Stacks(JsonNode a, ItemStack[] into)
        {
            if (a is not JsonArray arr) return;
            for (int i = 0; i < into.Length && i < arr.Count; i++)
            {
                into[i] = null; var s = arr[i]; if (s == null) continue;
                string n = (string)s["item"]; if (!GameAssets.ItemReg.Has(n)) continue;
                into[i] = new ItemStack(GameAssets.ItemReg.Id(n), (int)s["count"], (uint)s["state"]);
            }
        }
        Stacks(j["inventory"]?["hotbar"], PlayerInventory.Hotbar); Stacks(j["inventory"]?["main"], PlayerInventory.Main);
        itemMap = null;
    }

    /// <summary>Forgets every edit, state, block entity and saved chunk (self-test: save, clear, load).</summary>
    public static void ResetWorldState()
    {
        WaitPending();
        lock (EditLock) { edits.Clear(); ecount.Clear(); BlockStates.states.Clear(); saved.Clear(); }
        BlockStates.entities.Clear(); Entities.Clear(); Vessels.Clear(); CoreGrid.coreEd.Clear(); WaterFlow.Clear(); WaterSim.Reservoir = WaterSim.DefaultReservoir; Kinetics.Clock = 0; Kinetics.Natural(); Wires.Reset(); GridCache.Reset(); BlockLights.Reset(); Tanks.Reset(); Atmosphere.Index = 0; GrowLights.Lit.Clear();
        foreach (var ch in chunks.Values) { ch.d = null; ch.st = null; ch.gst = 0; }
    }

    public static (int bf, int cx, int cy, int cz) DecodeKey(long k)
    {
        long cz = k % 524288; k /= 524288; long cy = k % 262144; k /= 262144; long cx = k % 524288; k /= 524288;
        return ((int)k, (int)cx, (int)cy, (int)cz);
    }
}
