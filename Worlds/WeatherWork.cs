namespace CubePlanet;

/// <summary>
/// What the weather does (<see cref="Weather"/> says what it is): the wind at a place, for whoever feels it; rain into farmland under the open sky and into what holds water; the light clouds and dust take from solar panels.
/// Rain comes out of the water cycle's reservoir (<see cref="WaterSim.Reservoir"/>), so no water is made. It falls <see cref="Faster"/> times faster into tanks than its millimetres say: a level is an eighth of a metre.
/// </summary>
public static class WeatherWork
{
    public const double Faster = 12;
    sealed record Spot(double At, Weather.Now Now, double Ground); static readonly System.Collections.Concurrent.ConcurrentDictionary<long, Spot> near = new(); static (PlanetDef p, int level) of;
    static Spot At(V3 p)
    {
        if (!ReferenceEquals(of.p, World.Planet) || of.level != Weather.Level || near.Count > 4000) { near.Clear(); of = (World.Planet, Weather.Level); }
        V3 u = M.Nrm(p); double lat = Math.Asin(Math.Clamp(u.Y, -1, 1)), lon = Math.Atan2(u.X, u.Z), s = 1200 / Math.Max(World.R, 1), now = Orrery.Hours; long k = ((long)Math.Floor(lat / s) << 32) ^ (uint)(int)Math.Floor(lon * Math.Max(.05, Math.Cos(Math.Floor(lat / s) * s)) / s);
        if (near.TryGetValue(k, out var q) && Math.Abs(now - q.At) < .0035) return q; double g = TerrainGen.gH; PlanetTerrain.Land(u.X, u.Y, u.Z, 0); double h = Math.Max(0, TerrainGen.gH); TerrainGen.gH = g; return near[k] = new(now, Weather.At(p), h); // (asked for by many: each place some 1.2 km wide is worked out every ten seconds or so)
    }
    /// <summary>The weather near p, not older than a few seconds.</summary>
    public static Weather.Now Near(V3 p) => Weather.Any ? At(p).Now : default;
    /// <summary>The wind at p (m/s, against the ground), gusts and all.</summary>
    public static V3 Blow(V3 p) { if (!Weather.Any) return default; double h = p.Len - World.R; if (h > Atmosphere.Top) return default; var s = At(p); return Weather.WindAt(p, s.Now, h - s.Ground); }
    /// <summary>The same on average: what a flight to come is worked out with.</summary>
    public static V3 Mean(V3 p) { if (!Weather.Any) return default; double h = p.Len - World.R; if (h > Atmosphere.Top) return default; var s = At(p); return Weather.WindAt(p, s.Now, h - s.Ground, false); }
    /// <summary>The same so many seconds from now: a way down takes minutes, and the wind there is another by then. (It is known: the weather follows from the hour.)</summary>
    public static V3 Mean(V3 p, double ahead)
    {
        if (ahead < 10 || !Weather.Any) return Mean(p); double h = p.Len - World.R; if (h > Atmosphere.Top) return default; var s = At(p); const double Each = 15; if (later.Count > 6000 || !ReferenceEquals(laterOf, World.Planet)) { later.Clear(); laterOf = World.Planet; }
        long at = (long)Math.Floor((Orrery.Hours / Orrery.HoursPerSecond + ahead) / Each); V3 u = M.Nrm(p); var k = ((int)Math.Floor(u.X * World.R / 1500), (int)Math.Floor(u.Y * World.R / 1500), (int)Math.Floor(u.Z * World.R / 1500), at, Weather.Level, Weather.Test);
        if (!later.TryGetValue(k, out var n)) later[k] = n = Weather.At(p, (at + .5) * Each * Orrery.HoursPerSecond); return Weather.WindAt(p, n, h - s.Ground, false);
    }
    static readonly System.Collections.Concurrent.ConcurrentDictionary<(int, int, int, long, int, double), Weather.Now> later = new(); static PlanetDef laterOf;
    /// <summary>The share of the sun's light that comes through the weather there.</summary>
    public static double Light(V3 p) { if (!Weather.Any) return 1; double r = p.Len; if (r > RC1) return 1; var n = Near(p); return r > RC0 ? 1 - .8 * n.Dust : n.Light; }
    /// <summary>How hard it rains on a block of the ground (0: snow, or something is over it).</summary>
    public static double RainOn(BlockPos p) { if (!Weather.Any || p.V != 0) return 0; var n = Near(p.Center); return n.Falls != Weather.Fall.Rain || p.Center.Len > RC0 || !OpenTo(p) ? 0 : n.Rain; }
    /// <summary>Does rain stop at this block? Everything solid and all that is airtight, glass too; not leaves, plants, fences.</summary>
    public static bool Stops(int id) => id > 0 && (Blocks.OPQ[id] != 0 || Blocks.AIRT[id]);
    internal static bool OpenTo(BlockPos p) { for (int i = 1; i <= 64; i++) if (!p.TryOffset(0, i, 0, out var q) || !q.Loaded) return true; else if (Stops(q.Id)) return false; return true; } // (the open sky)

    // ---------- open water and empty tanks round the player
    const int Reach = 48; static double wait; static readonly Random pick = new();
    public static void Tick(double dt)
    {
        if (!Weather.Any || World.Planet.Sea <= 0 || SeaId != Water || (wait -= dt) > 0) return; wait = 1; V3 cam = new(C.x, C.y, C.z); var n = Near(cam); if (n.Falls != Weather.Fall.Rain || n.Rain < .05 || cam.Len > RC0 || cam.Len < World.R - 60) return;
        // (a level is 125 mm; so many columns are looked at that each gets its share)
        double each = n.Mm * Faster / 3600 / 125; int look = (int)Math.Ceiling(Math.Min(400, each * (2 * Reach + 1) * (2 * Reach + 1))); if (!BlockPos.TryAt(cam.X, cam.Y, cam.Z, out var at)) return;
        for (int i = 0; i < look; i++) if (at.TryOffset(pick.Next(-Reach, Reach + 1), 0, pick.Next(-Reach, Reach + 1), out var c)) Into(c);
    }
    /// <summary>A level of rain into the column of c: onto water that is not full, or onto a floor that holds it with walls all round. True: it took it.</summary>
    internal static bool Into(BlockPos c)
    {
        BlockPos top = c; bool found = false; for (int y = 40; y >= -60; y--) if (c.TryOffset(0, y, 0, out var q) && q.Loaded && q.Id != 0) { top = q; found = true; break; } if (!found) return false; int id = top.Id;
        if (id == Water) { var w = WaterSim.Wcell(top.B, top.F, top.X, top.Y, top.Z); if (!w.ok || WaterSim.Wl(w) >= 8 && !Held(top, 1)) return false; return !WaterSim.AboveSea(top.B, top.F, top.X, top.Y, top.Z) && Math.Abs(top.Center.Len - World.R) > 1.2 && Add(w.id == Water && WaterSim.Wl(w) >= 8 ? WaterSim.Wcell(top.B, top.F, top.X, top.Y + 1, top.Z) : w); }
        if (Blocks.OPQ[id] == 0 || id == Grass || id == Dirt || id == Sand || id == Gravel || !Held(top, 1)) return false; return Add(WaterSim.Wcell(top.B, top.F, top.X, top.Y + 1, top.Z)); // (earth drinks it)
    }
    static bool Add(WC w) { if (!w.ok || WaterSim.AddWater(w, 1) == 0) return false; WaterSim.Reservoir--; return true; }
    /// <summary>Are there walls within eight blocks on all four sides, so high over it?</summary>
    static bool Held(BlockPos p, int up)
    {
        if (!p.TryOffset(0, up, 0, out var s)) return false; foreach (var d in WaterSim.N4) { bool wall = false; for (int k = 1; k <= 8 && !wall; k++) { if (!s.TryOffset(d[0] * k, 0, d[1] * k, out var q) || !q.Loaded) return false; int id = q.Id; if (id != 0 && id != Water) { if (!Stops(id)) return false; wall = true; } } if (!wall) return false; }
        return true;
    }
}
