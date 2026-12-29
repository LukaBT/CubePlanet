namespace CubePlanet;

/// <summary>
/// Geysers: where they are the ground says (<see cref="PlanetTerrain.Vents"/>), what blows out of them what the body is (<see cref="PlanetDef.Vents"/>).
/// <list type="bullet">
/// <item><b>Water</b> from a sea under the ice a planet's tides keep liquid (Europa, Enceladus): it boils into the emptiness and freezes on the way up.</item>
/// <item><b>Nitrogen</b>, warmed under clear ice by a weak sun: by day only (Triton, Pluto).</item>
/// <item><b>Sulphur dioxide</b>, the strongest (Io).</item>
/// <item><b>A comet's ices</b>: the nearer the sun the harder, nothing beyond three times Earth's distance.</item>
/// </list>
/// Each blows for a while and rests for a while. The jet is a force: so much momentum a second leaves the mouth, spread over a wider and wider circle higher up. A player or a ship gets the share its
/// size stands in the way of; nothing is thrown faster than the jet. What covers the mouth stops it. They are worked out from the clock, not stepped, so they cost nothing where nobody is.
/// </summary>
public static class Geysers
{
    const double Mouth = .6, Wider = .1; static double clock;
    /// <summary>What a person in a suit weighs to a jet (kg), whatever is in the pack, as to a blast (Explosions): a stack of stone there is 170 t.</summary>
    public const double Body = 75;
    /// <summary>How fast it comes out (m/s), how long it is seen (s), its push (N).</summary>
    static (double speed, double life, double push) Of(GeyserKind k) => k switch { GeyserKind.Water => (60, 13, 4500), GeyserKind.Nitrogen => (34, 12, 4000), GeyserKind.Sulphur => (95, 11, 16000), _ => (11, 16, 90) };
    /// <summary>(The list is the last made world's: one of an older version has none, whatever was before it.)</summary>
    public static bool Any => !World.Void && PlanetTerrain.Vents.Length > 0;
    /// <summary>Seconds they have gone on for (a test sets it).</summary>
    public static double Clock { get => clock; set => clock = value; }
    public static void Tick(double dt) { if (dt > 0 && Any) clock += dt; }

    static V3[] known, mouth; static double[] height; static (double at, bool shut)[] looked;
    static double Share(int i, int k) { uint h = (uint)(i * 73856093 ^ k * 19349663 ^ World.SEEDV * 83492791); h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; return (h & 0xFFFFFF) / (double)0x1000000; }
    static void Fresh() { if (known == PlanetTerrain.Vents) return; known = PlanetTerrain.Vents; height = new double[known.Length]; mouth = new V3[known.Length]; Array.Fill(height, double.NaN); looked = new (double, bool)[known.Length]; }
    /// <summary>The middle of a mouth, at the ground.</summary>
    public static V3 At(int i) { Fresh(); if (double.IsNaN(height[i])) { V3 u = known[i]; TerrainGen.Terrain(u.X, u.Y, u.Z, 0); V3 p = u * (World.R + TerrainGen.gH - .5), c = new BlockPos(false, P2b(p.X, p.Y, p.Z), PF, PX, PY, PZ).Center, w = M.Nrm(c); TerrainGen.Terrain(w.X, w.Y, w.Z, 0); height[i] = Math.Ceiling(TerrainGen.gH - .5); mouth[i] = w * (World.R + height[i]); } return mouth[i]; } // (the middle of the column it is in)
    /// <summary>How hard it blew at a time of the clock (0 to 1).</summary>
    public static double Blow(int i, double t)
    {
        double all = World.Planet.Vents switch { GeyserKind.Comet => Near(Orrery.SunKm / 149.598e6, World.Planet), GeyserKind.Nitrogen => M.Sm(.02, .3, M.Dot(PlanetTerrain.Vents[i], Sky.SUN)), _ => 1 }; if (all <= 0) return 0;
        double period = 80 + 130 * Share(i, 1), on = .5 + .4 * Share(i, 2), x = t / period + Share(i, 3); x -= Math.Floor(x); return all * M.Sm(0, .03, x) * M.Sm(on, on - .05, x);
    }
    /// <summary>How much of a comet's ice goes into space at so many AU from its star (0 to 1).</summary>
    public static double Near(double au, PlanetDef comet) => M.Sm(3.4, .8, au / Math.Sqrt(Math.Max(1e-9, comet.Star.Light)));
    /// <summary>Is something over its mouth?</summary>
    static bool Shut(int i)
    {
        Fresh(); if (Math.Abs(looked[i].at - clock) < .5 && looked[i].at > 0) return looked[i].shut; V3 u = known[i], p = At(i); bool shut = false; for (double h = .5; h < 2.6 && !shut; h++) { V3 q = p + u * h; shut = Collision.TerrainSolidAt(q.X, q.Y, q.Z); } looked[i] = (clock, shut); return shut;
    }

    /// <summary>The push (N) of the jet that p is in on something so big across it (m^2), moving so; the jet's axis beside p (m from the middle).</summary>
    public static V3 Push(V3 p, V3 vel, double area, double wide, out V3 axis)
    {
        axis = p; if (!Any || p.Len2 < 1) return new(); int i = PlanetTerrain.VentNear(M.Nrm(p), out double near); if (i < 0 || near > 220) return new(); var (speed, life, push) = Of(World.Planet.Vents);
        V3 u = PlanetTerrain.Vents[i], at = At(i), d = p - at; double z = M.Dot(d, u), top = speed * life; if (z < -1.5 || z > top) return new(); z = Math.Max(z, 0); V3 side = d - u * M.Dot(d, u); double off = side.Len, r = Mouth + Wider * z; if (off > r + wide) return new();
        double blow = Blow(i, clock - z / speed); if (blow <= 0 || Shut(i)) return new(); axis = at + u * z; double hit = Math.Max(0, 1 - Math.Pow(Math.Max(0, off - wide) / r, 2)), slip = Math.Clamp(1 - M.Dot(vel, u) / speed, 0, 1.5);
        V3 way = off > 1e-6 ? M.Nrm(u + side * (Wider * Math.Min(1, off / r) / off)) : u; return way * (push * blow * hit * slip * slip * Math.Min(1, area / (Math.PI * r * r)) * (1 - z / top));
    }
    /// <summary>On a ship: its drag area turned to the jet; off its middle it turns it over.</summary>
    internal static void On(Vessel v, double[] cda, Func<int, V3> face, V3 com, ref V3 F, ref V3 T)
    {
        if (!Any) return; V3 u = M.Nrm(com); double area = 0; for (int k = 0; k < 6; k++) area += cda[k] * Math.Max(0, -M.Dot(face(k), u)); double wide = v.BoundsRadius * .6; V3 f = Push(com, v.Vel, area, wide, out V3 axis); if (f.Len2 <= 0) return;
        F += f; V3 arm = axis - com; if (arm.Len > wide) arm = arm * (wide / arm.Len); T += M.Cross(arm, f) * .5;
    }

    /// <summary>What is seen of them from the camera, the nearest ones in more puffs (each a particle: "geyser_..." of particle_definitions.txt).</summary>
    internal static void Draw(V3 cam)
    {
        if (!Any) return; var k = World.Planet.Vents; var (speed, life, _) = Of(k); double far = Math.Max(30000, (cam.Len - World.R) * 2); string what = k switch { GeyserKind.Sulphur => "geyser_sulphur", GeyserKind.Nitrogen => "geyser_nitrogen", _ => "geyser_ice" }, dark = k switch { GeyserKind.Nitrogen => "geyser_soot", GeyserKind.Comet => "geyser_dust", _ => what }; double part = k == GeyserKind.Nitrogen ? .55 : .2;
        foreach (var (i, dist) in PlanetTerrain.Vents.Select((u, i) => (i, dist: (u * World.R - cam).Len)).Where(q => q.dist < far).OrderBy(q => q.dist).Take(20))
        {
            if (Blow(i, clock) <= 0 && Blow(i, clock - life) <= 0 && Blow(i, clock - life / 2) <= 0 || dist < 400 && Shut(i)) continue; { V3 half = PlanetTerrain.Vents[i] * (World.R + speed * life * .5); if (!Camera.Vis(half.X, half.Y, half.Z, speed * life * .6)) continue; } /* (out of sight) */ V3 u = PlanetTerrain.Vents[i], at = At(i), e = M.Nrm(M.Cross(Math.Abs(u.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0), u)), n = M.Cross(u, e); int many = (int)Math.Clamp(480 * Math.Min(1, 450 / Math.Max(1, dist)), 60, 480);
            double step = 1.0 / many, on = clock / life / step; long first = (long)Math.Floor(on); for (int j = 0; j < many; j++)
            {   // (one leaves the mouth every step: the youngest first)
                double q = (on - first + j) * step; long nth = first - j; double b = Blow(i, clock - q * life); if (b <= 0) continue; int turn = (int)(nth % 1000003); double z = speed * life * Math.Pow(q, 1.35) * (1 - .25 * q), r = (Mouth * .5 + Wider * 1.1 * z) * Math.Sqrt(Share(turn, 5)), a = Share(turn, 6) * 2 * Math.PI;
                double size = (.35 + .034 * z) * (.6 + .8 * Share(turn, 7)) * Math.Min(1, (1 - q) * 2.5) * Math.Sqrt(b) * (1 + .8 * Math.Min(1, dist / 3000)); if (size > .05) ParticleDraw.Put(Share(turn, 8) < part ? dark : what, at + u * z + (e * Math.Cos(a) + n * Math.Sin(a)) * r, size * 1.5, q, (float)Share(turn, 9));
            }
        }
    }
}
