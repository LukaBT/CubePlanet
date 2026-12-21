namespace CubePlanet;

/// <summary>
/// The Valve as a habitat's regulator (FLUIDS.md section 4, step 3; right click to REGULATED): it holds the room at a total pressure and an
/// oxygen partial pressure (1.013 and 0.21 bar: sea-level air) from the gas tanks on its gas pipes. Oxygen comes first, from tanks holding
/// oxygen; what is still missing of the total comes from nitrogen tanks, then from air tanks. It only adds gas (up to what the walls hold),
/// up to <see cref="Flow"/> mol a second: breathing uses oxygen and makes carbon dioxide (<see cref="Breathing"/>), the regulator puts the
/// oxygen back; nothing takes the carbon dioxide out yet (plants and scrubbers will).
/// </summary>
public static class Regulator
{
    /// <summary>Default targets (bar) and the most it adds a second (mol; about 0.5 m^3 of air a second).</summary>
    public const double Bar = Atmosphere.Atm, O2 = .21, Flow = 20;
    /// <summary>It starts when a pressure is this far (bar) under its target, then fills it right up to the target (a latch per gas).</summary>
    public const double Dead = .001;

    public static void Step(BlockEntity e, GasRoom r, double dt)
    {
        if (r.Leaking || r.Vent || r.Cells == null || dt <= 0) return;
        double perBar = 1e5 * r.Volume / (Contents.R * r.T), budget = Flow * dt, top = Math.Min(r.RegBar, r.MaxBar);
        int shortOf = 0;
        // the dehumidifier: whole units of the vapour in its air into a water tank on its liquid pipes
        if (r.Vapour >= 1 && WaterMachines.PoolAround(e) is { } tank && tank != r)
        {
            int put = tank.PutLiquid((int)Math.Floor(r.Vapour)); r.Vapour -= put; e.SetNum("condensed", e.Num("condensed") + put);
        }
        // oxygen up to its partial pressure (not past what the walls hold)
        double pO2 = r.C.PartialBar(Substance.O2, r.Volume);
        if (r.RegO2 - pO2 > Dead) e.SetNum("fill_o2", 1);
        if (e.Num("fill_o2") > 0 && r.RegO2 - pO2 <= 1e-9) e.SetNum("fill_o2", 0);
        if (e.Num("fill_o2") > 0)
        {
            double want = Math.Min(budget, Math.Min(r.RegO2 - pO2, Math.Max(0, r.MaxBar - r.Bar)) * perBar);
            double got = Draw(e, r, Gas.Oxygen, want); budget -= got; e.SetNum("o2_kg", e.Num("o2_kg") + got * Gas.MolarMass[Gas.Oxygen]);
            if (got < want - 1e-9) { shortOf |= 1; e.SetNum("fill_o2", 0); } // its tanks are empty: the status says so (it tries again each tick)
        }
        // the rest of the total: nitrogen, else air
        double p = r.Bar;
        if (top - p > Dead) e.SetNum("fill_p", 1);
        if (e.Num("fill_p") > 0 && top - p <= 1e-9) e.SetNum("fill_p", 0);
        if (e.Num("fill_p") > 0 && budget > 1e-9)
        {
            double want = Math.Min(budget, (top - p) * perBar);
            double got = Draw(e, r, Gas.Nitrogen, want); e.SetNum("n2_kg", e.Num("n2_kg") + got * Gas.MolarMass[Gas.Nitrogen]);
            if (got < want - 1e-9) { double air = Draw(e, r, Gas.Air, want - got); got += air; e.SetNum("air_kg", e.Num("air_kg") + air * Gas.MolarMass[Gas.Air]); }
            if (got < want - 1e-9) { shortOf |= 2; e.SetNum("fill_p", 0); }
        }
        e.SetNum("short", shortOf);
    }

    /// <summary>Takes up to mol of a gas out of the stores on the valve's gas pipes (not its own room) and puts it, as it is, into the room.</summary>
    static double Draw(BlockEntity e, GasRoom r, int gas, double mol)
    {
        if (mol <= 1e-12) return 0;
        double got = 0; var tally = GasNet.NewTally();
        foreach (var side in GasNet.Sides(e)) { if (mol - got <= 1e-12) break; got += GasNet.Pull(side, e.Pos, gas, mol - got, tally, r.Key); }
        if (got > 0) { var c = r.C; c.Add(tally, got); c.Equilibrate(r.Volume); r.Write(c); }
        return got;
    }

    public static string Status(BlockEntity e)
    {
        int s = (int)e.Num("short");
        string sup = $"  GIVEN {e.Num("o2_kg"):0.00} KG OXYGEN, {e.Num("n2_kg"):0.00} KG NITROGEN, {e.Num("air_kg"):0.00} KG AIR";
        if (e.Num("condensed") > 0) sup += $"  {e.Num("condensed"):0} UNITS OF WATER CONDENSED";
        return sup + ((s & 1) != 0 ? "  NO OXYGEN: PUT OXYGEN TANKS ON ITS GAS PIPES" : "") + ((s & 2) != 0 ? "  SHORT OF GAS: PUT NITROGEN OR AIR TANKS ON ITS GAS PIPES" : "");
    }
}
