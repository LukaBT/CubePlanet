namespace CubePlanet;

/// <summary>The creative window's third page (E, EFFECTS; VESSELS.md section 98): what particle_definitions.txt has to summon, each a card with its name and what it is; a click makes it where one looks, at the size picked. Those that last go on till STOP THEM.</summary>
public static partial class UI
{
    static double effectScroll; static int effectSize = 1; static readonly (string name, double by)[] EffectSizes = { ("SMALL", .4), ("USUAL", 1), ("BIG", 2.5), ("HUGE", 6) };
    /// <summary>Where one looks: on the block there, or 12 m ahead.</summary>
    static V3 EffectSpot() { V3 eye = new(C.x, C.y, C.z); var t = BlockEditing.Raycast(60); double far = t != null ? Math.Max(1, (new V3(t.x, t.y, t.z) - eye).Len - .2) : 12; return eye + C.f * far; }
    static void DrawEffectPage(double x0, double y0, double pw, double ph, double k, string q)
    {
        var l = ParticleDefs.Effects.Values.Where(d => d.Listed && (q.Length == 0 || (d.Name + " " + d.About).ToLowerInvariant().Replace(' ', '_').Contains(q))).ToList(); int going = Particles.Emitters.Count(e => e.Def.Endless); double foot = 22 * k, top = y0 + 24 * k, view = ph - 28 * k - foot, gap = 3 * k, cw = (pw - 8 * k - 3 * k - gap) / 2, ch = 30 * k; int rows = (l.Count + 1) / 2; double most = Math.Max(0, rows * (ch + gap) - gap - view);
        if (l.Count == 0) Text(ParticleDefs.Effects.Count > 0 ? "NOTHING MATCHES" : "NO EFFECTS: ASSETS/PARTICLE_DEFINITIONS.TXT IS MISSING", x0 + 4 * k, top + 4 * k, k * .6, .7f, .7f, .75f); if (In(x0, y0, pw, ph)) { effectScroll -= scroll * (ch + gap); scroll = 0; } effectScroll = Math.Clamp(effectScroll, 0, most);
        if (most > 0) { double bh = view * view / (view + most), by = top + (view - bh) * effectScroll / most; Rect(x0 + pw - 3 * k, top, 2 * k, view, 1, 1, 1, .12f); Rect(x0 + pw - 3 * k, by, 2 * k, bh, 1, 1, 1, .6f); }
        for (int i = 0; i < l.Count; i++)
        {
            var d = l[i]; double x = x0 + 4 * k + i % 2 * (cw + gap), y = top + i / 2 * (ch + gap) - effectScroll; bool press = FcPress == "SUMMON " + d.Name.ToUpperInvariant(); if (press) { FcPress = null; clicked = true; } if (!press && (y + ch < top || y > top + view)) continue;
            bool hot = press || In(x, y, cw, ch) && my >= top && my <= top + view; double c0 = Math.Max(y, top), c1 = Math.Min(y + ch, top + view); Rect(x, c0, cw, c1 - c0, 1, 1, 1, hot ? .17f : .06f); double tx = x + 3 * k, ty = y + 3 * k, ts = k * .55; int n = Math.Max(6, (int)((cw - 6 * k) / (GW * ts)));
            void Line(string t, float r, float g, float b) { foreach (string s in Wrap(t, n)) { if (ty + 8 * ts > y + ch) return; if (ty >= top && ty + 7 * ts <= top + view) Text(s, tx, ty, ts, r, g, b); ty += 9 * ts; } } Line(d.Name.ToUpperInvariant(), 1, 1, 1); Line(d.About.ToUpperInvariant(), .72f, .76f, .8f);
            if (hot && clicked) { clicked = false; V3 at = EffectSpot(); CloseScreen(); if (Particles.Summon(d.IdName, at, d.Size * EffectSizes[effectSize].by, C.f * -1) != null && d.Endless) Note($"{d.Name}: goes on until you stop it (E, EFFECTS)", 4); return; }
        }
        double fy = y0 + ph - foot, bw = 30 * k; Rect(x0, fy, pw, foot, .16f, .17f, .2f, 1); for (int i = 0; i < EffectSizes.Length; i++) if (PalButton(EffectSizes[i].name, x0 + 4 * k + i * (bw + 2 * k), fy + 6 * k, bw, 10 * k, k, effectSize == i, cBlue)) effectSize = i;
        double sw = 46 * k; if (going > 0 && PalButton($"STOP ALL {going}", x0 + pw - sw - 6 * k, fy + 6 * k, sw, 10 * k, k, false, cBad)) { foreach (var e in Particles.Emitters) if (e.Def.Endless) e.Stop(); }
    }
}
