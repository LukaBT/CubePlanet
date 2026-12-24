namespace CubePlanet;

/// <summary>Compass and UP / DOWN markers.</summary>
public static partial class UI
{
    // ---------- compass / UP-DOWN markers ----------
    static void NavMark(V3 d, string label, string sub, float[] col, double al)
    {
        double x = M.Dot(d, Camera.C.rt), y = M.Dot(d, Camera.C.up), z = M.Dot(d, Camera.C.f), t = Math.Tan(Camera.C.fov / 2); double sx = 0, sy = 0, ex = 0, ey = -1; bool on = false; double w = W, h = H;
        if (z > .02) { double px = x / (z * t * Camera.C.asp), py = y / (z * t); if (Math.Abs(px) < .9 && Math.Abs(py) < .88) { on = true; sx = w / 2 + px * w / 2; sy = h / 2 - py * h / 2; } }
        if (!on)
        {
            double l = Math.Sqrt(x * x + y * y); if (l > 1e-3) { ex = x / l; ey = y / l; }
            double mx_ = w / 2 - 46, my_ = h / 2 - 70, k = Math.Min(mx_ / (Math.Abs(ex) > 1e-6 ? Math.Abs(ex) : 1e-6), my_ / (Math.Abs(ey) > 1e-6 ? Math.Abs(ey) : 1e-6));
            sx = w / 2 + ex * k; sy = h / 2 - ey * k;
        }
        float r = col[0], g = col[1], b = col[2], a = (float)al;
        if (on) { Circle(sx, sy, 9 * S * .8, false, 2, r, g, b, a); Circle(sx, sy, 2.5 * S * .8, true, 0, r, g, b, a); }
        else
        {
            double ang = Math.Atan2(-ey, ex), c = Math.Cos(ang), s = Math.Sin(ang);
            (double, double) T(double px, double py) => (sx + px * c - py * s, sy + px * s + py * c);
            var p0 = T(12 * S * .8, 0); var p1 = T(-8 * S * .8, -9 * S * .8); var p2 = T(-4 * S * .8, 0); var p3 = T(-8 * S * .8, 9 * S * .8);
            Tri(p0.Item1, p0.Item2, p1.Item1, p1.Item2, p2.Item1, p2.Item2, r, g, b, a); Tri(p0.Item1, p0.Item2, p2.Item1, p2.Item2, p3.Item1, p3.Item2, r, g, b, a);
        }
        double ly = sy + (on ? 22 * S * .8 : (sy > h / 2 ? -24 * S : 24 * S));
        Text(label, sx, ly, S * 1.1, r, g, b, a, true); Text(sub, sx, ly + (sy > h / 2 && !on ? -14 * S : 14 * S), S * .8, r, g, b, a * .8f, true);
    }
    static readonly string[] BN8 = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
    static string airText, roomText, raysText, mixText; static int raysFrame = -100; static int airFrame = -100; static bool shaded;
    /// <summary>Is the sun hidden here by what stands near (a wall, a roof, a hill)?</summary>
    internal static bool Shade(V3 p) { for (double s = 1.2; s < 60; s += s < 12 ? .8 : 3) { V3 q = p + Sky.SUN * s; int b = World.Rock ? 0 : BlockAccess.GetAt(q.X, q.Y, q.Z); if (b > 0 && AIRT[b]) return true; if (World.Rock && LooseMoon.Here is { } m) { m.CellAtLocal(m.ToLocal(q), out int x, out int y, out int z); if (m.Get(x, y, z) != 0) return true; } } return false; }
    /// <summary>The air where the camera is (a sealed room's gas, else the planet's air at that height) and its temperature, looked up every
    /// 10 frames; in a room a second line: sealed or leaking, and its heat (put in, radiated away through its outer walls, taken by air going out).</summary>
    internal static string AirLine(bool now = false)
    {
        if (!now && airText != null && (uint)(ChunkLoader.frameNo - airFrame) < 10) return airText;
        airFrame = ChunkLoader.frameNo; var C = Camera.C; GasRoom room = null; shaded = Atmosphere.Airless && Shade(new V3(C.x, C.y, C.z));
        Atmosphere.Air a;
        // aboard a vessel the cell around the head is the vessel's (the planet's cell there is its sky: the HUD said VACUUM in the ring's hall)
        if (Riding.HeadCell(out var bp) || BlockPos.TryAt(C.x, C.y, C.z, out bp)) { room = Atmosphere.RoomAt(bp); a = Atmosphere.At(bp); }
        else a = Atmosphere.Outside(Math.Sqrt(C.x * C.x + C.y * C.y + C.z * C.z));
        envBar = a.Bar; envO2 = a.O2Bar; envMix = a.Bar <= 0 ? null : room != null ? room.C.G : a.Comp ?? CubePlanet.Gas.CompOf(a.Gas); envRoom = room == null ? null : RoomShort(room, new V3(C.x, C.y, C.z)); envLeak = room is { Leaking: true }; envFeelOf = null;
        roomText = room == null ? null : RoomLine(room, new V3(C.x, C.y, C.z)); mixText = room != null ? room.Mol > 1e-9 ? MixLine(room.C.G, null) : null : a.Bar > 0 ? MixLine(a.Comp ?? CubePlanet.Gas.CompOf(a.Gas), a.Density) : null;
        // (outside: the place's own, by the sun, the season, the height; in a room the room's; what is hot close by is felt besides)
        string tag = RoomTag(room, a.Indoor), heat = ""; double t = a.T; if (room == null) { var place = Climate.At(new V3(C.x, C.y, C.z), shaded); t = envT = place.T; if (a.Bar <= 0) { double f0 = HeatNear.Feels(t, 0); if (Math.Abs(f0 - t) >= 1 && HeatNear.What != null) (envFeel, envFeelOf) = (f0 - 273.15, HeatNear.What); return airText = $"VACUUM  {place.Of} {t - 273.15:0} C" + Heat(t, f0); } if (place.Of is "WATER" or "METHANE") tag = $" ({place.Of})"; }
        string Heat(double from, double to) => to - from < 1 || HeatNear.What == null ? "" : $"  FEELS LIKE {to - 273.15:0} C ({HeatNear.What})"; envT = t; { double f1 = HeatNear.Feels(t, a.Bar); if (f1 - t >= 1 && HeatNear.What != null) (envFeel, envFeelOf) = (f1 - 273.15, HeatNear.What); } heat = Heat(t, HeatNear.Feels(t, a.Bar)); string temp = $"{t - 273.15:0.0} C"; tag += heat;
        return airText = a.Bar <= 0 ? (room != null ? $"VACUUM {temp}{tag}" : "VACUUM") : $"{(a.Gas > 0 ? CubePlanet.Gas.Name(a.Gas).ToUpperInvariant() + " " : "")}{BarText(a.Bar)} BAR {temp}{tag}";
    }
    /// <summary>The tag after the air's temperature: " (SEALED ROOM)" only for a room known to have no hole, " (LEAKING ROOM)" while it
    /// leaks, " (ROOM)" while it is still being measured.</summary>
    public static string RoomTag(GasRoom room, bool indoor)
    {
        if (room == null) return indoor ? " (ROOM)" : "";
        return room.Leaking ? " (LEAKING ROOM)" : room.Cells == null ? " (ROOM)" : " (SEALED ROOM)";
    }
    /// <summary>The same in a few words, for the air panel.</summary>
    static string RoomShort(GasRoom r, V3 from)
    {
        double near = double.MaxValue; if (r.Leaking && r.HoleCells is { } hs) foreach (var h in hs) near = Math.Min(near, (h.Center - from).Len); return r.Cells == null ? "ROOM: BEING MEASURED" : r.Leaking ? $"ROOM {r.Free:#,0} M3: LEAKS, {r.Holes} M2 OF HOLES{(near < 1e9 ? $", NEAREST {near:0} M AWAY" : "")}" : $"ROOM {r.Free:#,0} M3: SEALED{(Math.Abs(r.HeatInW) + Math.Abs(r.HeatOutW) > 1 ? $", HEAT IN {Watts(r.HeatInW)}, OUT {Watts(r.HeatOutW)}" : "")}";
    }
    /// <summary>A room's state for the HUD: "ROOM 123,456 M3 SEALED  HEAT IN 5.00 MW  RADIATES 1.50 MW" (or LEAKING, its holes).</summary>
    public static string RoomLine(GasRoom r, V3 from)
    {
        double near = double.MaxValue; if (r.Leaking && r.HoleCells is { } hs) foreach (var h in hs) near = Math.Min(near, (h.Center - from).Len);
        string state = r.Cells == null ? "BEING MEASURED" : r.Leaking ? $"LEAKING ({r.Holes} M2 OF HOLES{(near < 1e9 ? $", NEAREST {near:0} M AWAY" : "")})" : "SEALED, NO LEAK";
        string heat = r.Valve.V == 0 || r.Cells == null ? "" : $"  HEAT IN {Watts(r.HeatInW)}  RADIATES {Watts(r.HeatOutW)}{(r.CoolW > 1 ? $"  RADIATORS TAKE {Watts(r.CoolW)}" : "")}{(r.AirOutW > 1 ? $"  AIR GOING OUT TAKES {Watts(r.AirOutW)}" : "")}";
        return $"ROOM {r.Free:#,0} M3 {state}{heat}";
    }
    /// <summary>A gas's make-up gas by gas, the most first: its share by volume and its mass: in a room (mol of each) the kg there, outside (fractions) the kg in a cubic metre of air of that density.</summary>
    public static string MixLine(double[] g, double? density)
    {
        if (g == null) return null; double mol = g.Sum(), kg = 0; for (int i = 0; i < Substance.Count; i++) kg += g[i] * Substance.M[i]; if (mol <= 0 || kg <= 0) return null; var parts = new List<string>();
        foreach (int i in Enumerable.Range(0, Substance.Count).Where(i => g[i] / mol >= 1e-5).OrderByDescending(i => g[i]))
        {
            double share = g[i] / mol, m = g[i] * Substance.M[i]; string mass = density is { } d ? $"{Grams(d * m / kg)}/M3" : Mass.Text(m).ToUpperInvariant();
            parts.Add($"{Substance.Names[i].ToUpperInvariant()} {Composition.Percent(share * 100)} {mass}");
        }
        return string.Join("   ", parts);
    }
    static string Grams(double kg) => kg >= 1 ? $"{kg:0.00} KG" : kg >= 1e-3 ? $"{kg * 1000:0.#} G" : kg >= 1e-6 ? $"{kg * 1e6:0.#} MG" : $"{kg * 1e9:0.##} UG";
    /// <summary>Power with a unit: "-120 W", "5.00 MW".</summary>
    public static string Watts(double w) { double a = Math.Abs(w); return a >= 1e9 ? $"{w / 1e9:0.00} GW" : a >= 1e6 ? $"{w / 1e6:0.00} MW" : a >= 1e3 ? $"{w / 1e3:0.0} KW" : $"{w:0} W"; }
    /// <summary>A pressure with about 4 significant digits: "1.013", "92.000", "0.0003", "2.10E-5".</summary>
    public static string BarText(double bar) => bar >= 1000 ? bar.ToString("0") : bar >= 1 ? bar.ToString("0.000") : bar >= 1e-3 ? bar.ToString("0.0000") : bar.ToString("0.00E0");
    /// <summary>Under the compass: where that is (latitude and longitude, the time of day, the season, the ground), and the time warp. The air, the warmth and the radiation have
    /// their dials (<see cref="DrawAir"/>).</summary>
    static void DrawPlace(double y)
    {
        var C = Camera.C; double r = Math.Sqrt(C.x * C.x + C.y * C.y + C.z * C.z); V3 u = new(C.x / r, C.y / r, C.z / r); double ts = Ts;
        if (!World.Void && !Orrery.AtStar)
        {
            double la = Math.Asin(Math.Clamp(u.Y, -1, 1)) * 180 / Math.PI, lo = Math.Atan2(u.X, u.Z) * 180 / Math.PI, h = LocalHour(); string at = $"{Math.Abs(la).ToString("0.00", IC)}\u00B0{(la < 0 ? "S" : "N")}  {Math.Abs(lo).ToString("0.00", IC)}\u00B0{(lo < 0 ? "W" : "E")}", when = $"{(int)h:00}:{(int)(h % 1 * 60):00}"; bool high = r - World.R > LaunchAutopilot.AirTop;
            string rest = $"{World.Planet.Name.ToUpperInvariant()}  {when}{(Climate.SeasonName(u) is { } sn ? "  " + sn : "")}{(high ? "" : "  " + BiomeName(new V3(C.x, C.y, C.z)).ToUpperInvariant())}"; double w = Math.Max(TextW(at, S), TextW(rest, ts)) + 10 * S; Rect(W / 2.0 - w / 2, y - 2 * S, w, 9.5 * S + 9.5 * ts + 2 * S, .02f, .035f, .055f, .4f);
            Say(at, W / 2.0, y, cWhite, S, 0); y += 9.5 * S; Say(rest, W / 2.0, y, cDim, ts, 0); y += 10.5 * ts;
        }
        else { Say(World.Void && !Orrery.AtStar ? "IN SPACE BESIDE " + World.Planet.Name.ToUpperInvariant() : $"BETWEEN THE PLANETS, ROUND {World.Planet.Name.ToUpperInvariant()}", W / 2.0, y, cDim, ts, 0); y += 10.5 * ts; }
        if (TimeWarp.Text is { } wt) Say(wt, W / 2.0, y + 2 * S, cWarn, S, 0);
    }
    static void DrawNav()
    {
        var C = Camera.C; if (!World.Started) return;
        double r = Math.Sqrt(C.x * C.x + C.y * C.y + C.z * C.z); if (r < .5) return; V3 g = new(C.x / r, C.y / r, C.z / r);
        if (Camera.CoreView())
        {
            double al = Math.Min(1, r / 6);
            NavMark(g, "UP", "surface " + Math.Max(0, Math.Round(World.R - r)), new[] { .56f, .89f, .53f }, al);
            NavMark(-g, "DOWN", "centre " + Math.Round(r), new[] { 1f, .7f, .42f }, al);
            if (r < 4) Text("PLANET CENTRE - WEIGHTLESS", W / 2.0, 34, S * 1.2, 1, 1, 1, 1, true);
            DrawPlace(52 * S * .7);
            return;
        }
        double d = g.Y; V3 n = new(-g.X * d, 1 - g.Y * d, -g.Z * d); double nl = n.Len, cy = 34 * S * .7;
        if (nl < .02) { Text("POLE", W / 2.0, cy, S * 1.2, 1, 1, 1, 1, true); DrawPlace(cy + 18 * S); return; }
        n = n / nl; V3 e = M.Cross(n, g); double hd = ((Math.Atan2(M.Dot(C.f, e), M.Dot(C.f, n)) * 180 / Math.PI) + 360) % 360, sc = Math.Min(4, W * .42 / 80) * S * .6;
        Rect(W / 2.0 - 58 * sc, cy - 15 * S * .6, 116 * sc, 30 * S * .6, 0, 0, 0, .28f);
        for (int b = 0; b < 360; b += 15)
        {
            double dl = ((b - hd + 540) % 360) - 180; if (Math.Abs(dl) > 54) continue; double x = W / 2.0 + dl * sc, al = 1 - Math.Abs(dl) / 66;
            float[] col = b == 0 ? new[] { 1f, .42f, .35f } : new[] { 1f, 1f, 1f };
            if (b % 45 == 0) Text(BN8[b / 45], x, cy - 4 * S, b % 90 == 0 ? S * 1.2 : S * .9, col[0], col[1], col[2], (float)al, true); else Rect(x - .5, cy - 4 * S * .6, 1, 8 * S * .6, 1, 1, 1, (float)al);
        }
        Tri(W / 2.0, cy + 17 * S * .6, W / 2.0 - 5 * S * .6, cy + 25 * S * .6, W / 2.0 + 5 * S * .6, cy + 25 * S * .6, 1, 1, 1, 1);
        Text(BN8[(int)Math.Round(hd / 45) % 8] + " " + Math.Round(hd) + "\u00B0", W / 2.0, cy + 30 * S * .6, S * .9, 1, 1, 1, 1, true);
        DrawPlace(cy + 30 * S * .6 + 11 * S);
    }
}
