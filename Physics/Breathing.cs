namespace CubePlanet;

/// <summary>
/// The player breathes the air around their head (FLUIDS.md step 3). In a sealed room (on the planet or aboard a vessel) that uses up its
/// oxygen and fills it with carbon dioxide at a resting adult's real rates (0.84 kg of oxygen in and 1.0 kg of carbon dioxide out a day:
/// a 27 m^3 cabin loses about 0.001 bar of oxygen an hour); the planet's open air is too big to change. The HUD warns when the oxygen's
/// partial pressure is low (under 0.16 bar: short of breath; under 0.10 or a vacuum: no air) or the carbon dioxide high (1 %: stuffy; 4 %:
/// dangerous). There is no health yet, so nothing more happens.
/// </summary>
public static class Breathing
{
    /// <summary>mol a second (0.84 kg of oxygen and 1.0 kg of carbon dioxide a day).</summary>
    public const double O2PerS = .84 / 86400 / .032, CO2PerS = 1.0 / 86400 / .044;
    /// <summary>Thresholds (bar): oxygen short of breath / no air; carbon dioxide stuffy / dangerous.</summary>
    public const double LowO2 = .16, NoO2 = .10, HighCO2 = .01, BadCO2 = .04;

    /// <summary>The block at the player's head (aboard: in the vessel's grid).</summary>
    public static bool Head(out BlockPos p)
    {
        if (Pilot.Seated) { p = Pilot.V.At(Pilot.PX, Pilot.PY, Pilot.PZ); return true; } // seated: the pod's air (its cabin round it), wherever the chase camera is
        if (P.ride is { } v)
        {
            V3 hl = P.lp + Riding.UpLocal * (Riding.H - .3); v.CellAtLocal(hl, out int x, out int y, out int z); // a ring cell in a ring's band
            p = Cabin.AirOf(v.At(x, y, z), v.ToWorld(hl)); return true;
        }
        V3 e = HeadAt(); if (!BlockPos.TryAt(e.X, e.Y, e.Z, out p)) return false; p = Cabin.AirOf(p, e); return true;
    }
    /// <summary>Where the player's head is: the camera, unless the camera is away watching the launch while the player waits.</summary>
    static V3 HeadAt() => LaunchAutopilot.Watching && P.on && !P.space && P.ride == null ? P.p + M.Nrm(P.p) * PlayerPhysics.EYE : new V3(C.x, C.y, C.z);
    public static GasRoom Room() => Head(out var p) ? GasRooms.Around(p) : null;
    /// <summary>The air the player breathes.</summary>
    public static Atmosphere.Air Air() => Head(out var p) ? Atmosphere.At(p) : Atmosphere.Outside(HeadAt().Len);

    public static void Tick(double dt) { if (P.on && dt > 0 && Room() is { } r) Breathe(r, dt); }

    /// <summary>dt seconds of breathing in a room: its oxygen out, carbon dioxide in (less when the oxygen runs out).</summary>
    public static void Breathe(GasRoom r, double dt)
    {
        if (r.Leaking) return;
        var c = r.C; double o2 = Math.Min(c.G[Substance.O2], O2PerS * dt); if (o2 <= 0) return;
        c.G[Substance.O2] -= o2; c.G[Substance.CO2] += CO2PerS * dt * (o2 / (O2PerS * dt)); c.Equilibrate(r.Volume); r.Write(c);
    }

    /// <summary>A HUD warning, or null when the air is fine.</summary>
    public static string Hud()
    {
        var a = Air(); if (a.IsVacuum) return "\nNO AIR: A VACUUM (NOTHING TO BREATHE)";
        double o2 = a.O2Bar, co2 = a.Gas > 0 && a.Comp is { } c ? a.Bar * c[Substance.CO2] / Math.Max(1e-12, c.Sum()) : 0;
        string w = o2 < NoO2 ? $"NO AIR: OXYGEN {o2:0.000} BAR (UNDER {NoO2:0.00})" : o2 < LowO2 ? $"SHORT OF BREATH: OXYGEN {o2:0.000} BAR (UNDER {LowO2:0.00})" : null;
        string w2 = co2 >= BadCO2 ? $"DANGEROUS CARBON DIOXIDE {co2 / a.Bar * 100:0.0}%" : co2 >= HighCO2 ? $"STUFFY: CARBON DIOXIDE {co2 / a.Bar * 100:0.0}%" : null;
        return w == null && w2 == null ? null : "\n" + string.Join("  ", new[] { w, w2 }.Where(s => s != null));
    }
}
