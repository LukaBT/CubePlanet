namespace CubePlanet;

/// <summary>
/// Animals appear by themselves where they belong (Settings "animals"). Every 4 s one spot 24..72 blocks from the player is tried (loaded
/// land only): its biome comes from the terrain generator, its surface decides what can live there (ground, water surface, under water),
/// and an animal type is picked by weight from those whose "spawn.biomes" list that biome. Nothing spawns when 24 animals are already
/// within 128 blocks, or when that type already has max_near animals within 64 blocks; a group of min..max then appears around the spot.
/// Wild animals (spawned here, number "natural") are not kept for ever, like Minecraft's mobs: farther than 128 blocks from the player they
/// go away, and more than 24 within 128 blocks are thinned where the player does not see them. Animals placed with a spawner always stay.
/// Where there is too little oxygen to breathe none appear, whatever the biome, and wild ones that are there go (penguins and polar bears lived on a frozen moon in nitrogen).
/// So the animals around you stay about 24 however long you play (every animal costs physics and drawing each frame).
/// </summary>
public static class NaturalSpawn
{
    public const int MaxNear = 24; public const double NearRadius = 128, MinDist = 24, MaxDist = 72, Interval = 4;
    static double t;
    /// <summary>Set when a world starts: the first thinning ignores what the camera sees (nothing is drawn yet; old saves may hold too many).</summary>
    public static bool FirstThin = true;

    public static void Tick(double dt)
    {
        if (Settings.SET.animals < .5 || !World.Started || World.Void) return;
        t += dt; if (t < Interval && !FirstThin) return; t = 0;
        V3 c = PlayerPhysics.P.on ? PlayerPhysics.P.p : new V3(C.x, C.y, C.z);
        Thin(c, FirstThin); FirstThin = false; if (!Breathes(Atmosphere.Outside(c.Len))) { Choke(); return; }
        TrySpawnNear(c, Entities.Rng);
    }

    static bool Breathes(Atmosphere.Air a) => a.O2Bar >= Breathing.NoO2;
    /// <summary>Wild animals that stand in air they can't breathe go (one taken along into a room with air stays). Returns how many.</summary>
    public static int Choke()
    {
        int gone = 0; foreach (var e in Entities.All) if (!e.Removed && e.Def.Behavior == "animal" && e.Num("natural") > 0 && BlockPos.TryAt(e.Pos.X, e.Pos.Y, e.Pos.Z, out var p) && !Breathes(Atmosphere.At(p))) { e.Removed = true; gone++; }
        return gone;
    }
    /// <summary>Wild animals farther than <see cref="NearRadius"/> go away; over <see cref="MaxNear"/> within it, the farthest ones out of
    /// sight go (never one within 32 blocks in front of the camera). Returns how many went.</summary>
    public static int Thin(V3 centre, bool evenSeen = false)
    {
        int gone = 0; var near = new List<(Entity e, double d)>();
        foreach (var e in Entities.All)
        {
            if (e.Removed || e.Def.Behavior != "animal") continue;
            double d = (e.Pos - centre).Len;
            if (d <= NearRadius) near.Add((e, d));
            else if (e.Num("natural") > 0) { e.Removed = true; gone++; }
        }
        if (near.Count <= MaxNear) return gone;
        V3 cam = new(C.x, C.y, C.z);
        foreach (var (e, d) in near.OrderByDescending(x => x.d))
        {
            if (near.Count - gone <= MaxNear) break;
            if (e.Num("natural") <= 0) continue;
            V3 rel = e.Pos - cam; double dc = rel.Len;
            bool seen = dc < 64 && M.Dot(rel, C.f) > -2; if (seen && !evenSeen) continue;
            e.Removed = true; gone++;
        }
        return gone;
    }

    /// <summary>Tries one spot around centre; the animals that appeared (none if the spot did not suit anything).</summary>
    public static List<Entity> TrySpawnNear(V3 centre, Random rng)
    {
        var made = new List<Entity>();
        int near = 0; foreach (var e in Entities.All) if (!e.Removed && e.Def.Behavior == "animal" && (e.Pos - centre).Len < NearRadius && ++near >= MaxNear) return made;
        V3 g = EntityPhysics.Up(centre); var (a1, a2) = GridAx(centre, g);
        double ang = rng.NextDouble() * 2 * Math.PI, dist = MinDist + rng.NextDouble() * (MaxDist - MinDist);
        V3 dir = M.Nrm(centre + (a1 * Math.Cos(ang) + a2 * Math.Sin(ang)) * dist);
        return SpawnAt(dir, centre.Len, rng);
    }

    /// <summary>Spawns at the column along unit direction dir (searched from 40 blocks above radius r downward), if the spot suits an animal.</summary>
    public static List<Entity> SpawnAt(V3 dir, double r, Random rng, string onlyBiome = null)
    {
        var made = new List<Entity>(); if (!Breathes(Atmosphere.Outside(r))) return made;
        if (!Surface(dir, r, out var cell, out string on)) return made;
        TerrainGen.Terrain(dir.X, dir.Y, dir.Z, 0); string biome = TerrainGen.BNM[TerrainGen.gB];
        if (onlyBiome != null && biome != onlyBiome) return made;
        var cands = GameAssets.EntityReg.All.Where(d => d.Spawn is { } s && s.On == on && Array.IndexOf(s.Biomes, biome) >= 0).ToList();
        if (cands.Count == 0) return made;
        double tot = cands.Sum(d => d.Spawn.Weight), pick = rng.NextDouble() * tot; var def = cands[^1];
        foreach (var d in cands) { pick -= d.Spawn.Weight; if (pick <= 0) { def = d; break; } }
        V3 at = cell.Center;
        int same = Entities.All.Count(e => !e.Removed && e.Def == def && (e.Pos - at).Len < 64);
        int around = Entities.All.Count(e => !e.Removed && e.Def.Behavior == "animal" && (e.Pos - at).Len < NearRadius);
        int n = Math.Min(Math.Min(rng.Next(def.Spawn.GroupMin, def.Spawn.GroupMax + 1), def.Spawn.MaxNear - same), MaxNear - around);
        V3 g = EntityPhysics.Up(at); var (a1, a2) = GridAx(at, g);
        for (int i = 0; i < n; i++)
        {
            V3 d2 = i == 0 ? M.Nrm(at) : M.Nrm(at + a1 * (rng.NextDouble() * 6 - 3) + a2 * (rng.NextDouble() * 6 - 3));
            if (!Surface(d2, at.Len, out var c2, out string on2) || on2 != on) continue;
            V3 p = on == "underwater" ? c2.Center - EntityPhysics.Up(c2.Center) * (def.Height * .5) : c2.Center - EntityPhysics.Up(c2.Center) * .5 + EntityPhysics.Up(c2.Center) * .01;
            if (on == "ground" && EntityPhysics.Hit(p, def.Width * .5, def.Height)) continue; // no room (under a tree, a ledge)
            var e = Entities.Spawn(def, p); e.SetNum("natural", 1);
            double a = rng.NextDouble() * 2 * Math.PI; e.Look = a1 * Math.Cos(a) + a2 * Math.Sin(a);
            made.Add(e);
        }
        return made;
    }

    /// <summary>
    /// The first free cell of the column from above: "ground" = air (or a plant) on a solid block, "water" = the top cell of water,
    /// "underwater" = a water cell with at least 2 more water cells above it (the column's water deeper than 3).
    /// </summary>
    internal static bool Surface(V3 dir, double r, out BlockPos cell, out string on)
    {
        cell = default; on = "";
        for (double h = r + 40; h > r - 60; h -= 1)
        {
            V3 p = dir * h; if (!BlockPos.TryAt(p.X, p.Y, p.Z, out var c)) continue;
            if (!c.Loaded) return false;
            int id = c.Id; if (id == 0 || (SPC[id] != 0 && !UWP[id])) continue;
            if (LIQ[id] || UWP[id])
            {
                int depth = 0; var q = c;
                while (depth < 3 && q.TryOffset(0, -1, 0, out var b) && b.Loaded && (LIQ[b.Id] || UWP[b.Id])) { depth++; q = b; }
                if (depth >= 3) { cell = q; on = "underwater"; if (Entities.Rng.NextDouble() < .5) return true; }
                cell = c; on = "water"; return true;
            }
            if (!c.TryOffset(0, 1, 0, out var above)) return false;
            cell = above; on = "ground"; return true;
        }
        return false;
    }
}
