namespace CubePlanet;

/// <summary>
/// The substances gases and cryogenic liquids are made of (FLUIDS.md section 1): hydrogen, oxygen, nitrogen, argon, carbon dioxide. Each has
/// its molar mass, its critical point (above the critical temperature it is a gas however hard it is squeezed) and one more point on its
/// vapour pressure curve (the normal boiling point; for carbon dioxide, which has none, its triple point). Between them the curve is
/// ln p = A - B / T (Clausius-Clapeyron), which puts carbon dioxide's vapour pressure at 20 C at 57.5 bar (real: 57.3).
/// </summary>
public static class Substance
{
    public const int H2 = 0, O2 = 1, N2 = 2, Ar = 3, CO2 = 4, Count = 5;
    public static readonly string[] Names = { "hydrogen", "oxygen", "nitrogen", "argon", "carbon dioxide" };
    /// <summary>kg per mol.</summary>
    public static readonly double[] M = { .002016, .031999, .028013, .039948, .04401 };
    /// <summary>Critical temperature (K) and pressure (bar).</summary>
    public static readonly double[] Tc = { 33.19, 154.58, 126.19, 150.69, 304.13 }, Pc = { 12.96, 50.43, 33.96, 48.63, 73.77 };
    /// <summary>A point on the vapour pressure curve: the normal boiling point (K at 1.01325 bar); carbon dioxide's triple point.</summary>
    public static readonly double[] T1 = { 20.28, 90.19, 77.36, 87.30, 216.59 }, P1 = { Atmosphere.Atm, Atmosphere.Atm, Atmosphere.Atm, Atmosphere.Atm, 5.185 };
    /// <summary>Density of the liquid (kg/m^3): at the normal boiling point; carbon dioxide's at 20 C (saturated, 57 bar).</summary>
    public static readonly double[] LiquidDensity = { 70.85, 1141, 806.1, 1395, 773 };

    /// <summary>Vapour pressure (bar) at temperature t; infinite at or above the critical temperature (it cannot be liquid there).</summary>
    public static double VapourBar(int i, double t)
    {
        if (t >= Tc[i]) return double.PositiveInfinity;
        double b = Math.Log(Pc[i] / P1[i]) / (1 / T1[i] - 1 / Tc[i]);
        return Pc[i] * Math.Exp(-b * (1 / t - 1 / Tc[i]));
    }
    /// <summary>Can it be liquid at temperature t at all?</summary>
    public static bool Condensable(int i, double t) => t < Tc[i];
    /// <summary>How well each heats what it streams against (Sutton and Graves, kg / (s m^1.5 atm^.5)).</summary>
    static readonly double[] heats = { .0395, .1201, .1112, .1495, .1210 };
    /// <summary>The same of a mixture (by mass; no gas: 0).</summary>
    public static double HeatOf(double[] comp) { double s = 0, k = 0; if (comp != null) for (int i = 0; i < Count; i++) { s += comp[i] * M[i]; k += comp[i] * M[i] * heats[i]; } return s > 0 ? k / s : 0; }
    /// <summary>kg per mol of a mixture (fractions by mol, any total).</summary>
    public static double MolarMass(double[] comp)
    {
        double s = 0, m = 0; for (int i = 0; i < Count; i++) { s += comp[i]; m += comp[i] * M[i]; }
        return s > 0 ? m / s : 0;
    }
}

/// <summary>
/// What a store holds: mol of each substance as gas and as liquid, and its temperature. The gas is ideal and fills the space the liquid
/// leaves; whatever would be above its vapour pressure is liquid (each substance condenses on its own curve, mixtures are not
/// modelled further). One store keeps this in a gas tank block's numbers or in a room (FLUIDS.md).
/// </summary>
public sealed class Contents
{
    public const double R = 8.314;
    public readonly double[] G = new double[Substance.Count], L = new double[Substance.Count];
    public double T = 293;

    public double GasMol { get { double s = 0; foreach (var x in G) s += x; return s; } }
    public double LiquidMol { get { double s = 0; foreach (var x in L) s += x; return s; } }
    public double Mol => GasMol + LiquidMol;
    public double Kg { get { double s = 0; for (int i = 0; i < Substance.Count; i++) s += (G[i] + L[i]) * Substance.M[i]; return s; } }
    /// <summary>m^3 the liquid takes.</summary>
    public double LiquidVolume { get { double s = 0; for (int i = 0; i < Substance.Count; i++) s += L[i] * Substance.M[i] / Substance.LiquidDensity[i]; return s; } }
    /// <summary>Pressure (bar) in a store of volume v; a store brim-full of liquid reads <see cref="Overfull"/>.</summary>
    public double Bar(double v)
    {
        double gv = v - LiquidVolume, n = GasMol;
        if (gv <= v * 1e-6) return LiquidMol > 0 ? Overfull : 0;
        return n * R * T / gv / 1e5;
    }
    public const double Overfull = 1e6;
    /// <summary>Partial pressure of one substance (bar) in a store of volume v.</summary>
    public double PartialBar(int i, double v) { double gv = v - LiquidVolume; return gv > v * 1e-6 ? G[i] * R * T / gv / 1e5 : 0; }
    /// <summary>The gas's make-up (fractions by mol); with no gas, the liquid's; all zero when empty.</summary>
    public double[] GasComp()
    {
        var c = new double[Substance.Count]; double s = GasMol, l = LiquidMol;
        for (int i = 0; i < Substance.Count; i++) c[i] = s > 0 ? G[i] / s : l > 0 ? L[i] / l : 0;
        return c;
    }
    /// <summary>The whole contents' make-up (gas and liquid, fractions by mol).</summary>
    public double[] Comp()
    {
        var c = new double[Substance.Count]; double s = Mol; if (s <= 0) return c;
        for (int i = 0; i < Substance.Count; i++) c[i] = (G[i] + L[i]) / s;
        return c;
    }
    /// <summary>What pipes and machines call it: <see cref="Gas.LabelOf"/> of the whole contents (0 when empty).</summary>
    public int Label
    {
        get
        {   // Gas.LabelOf of Comp(), without making the array (asked very often)
            double s = 0; int best = 0;
            for (int i = 0; i < G.Length; i++) { double x = G[i] + L[i]; s += x; if (x > G[best] + L[best]) best = i; }
            if (s <= 1e-12) return 0;
            if ((G[best] + L[best]) / s >= .95) return Gas.Of(best);
            double d = 0; for (int i = 0; i < G.Length; i++) d += Math.Abs((G[i] + L[i]) / s - Gas.AirComp[i]);
            return d <= .03 ? Gas.Air : Gas.Mixed;
        }
    }
    public void Clear() { Array.Clear(G); Array.Clear(L); }
    public Contents Clone() { var c = new Contents { T = T }; Array.Copy(G, c.G, G.Length); Array.Copy(L, c.L, L.Length); return c; }
    /// <summary>Adds mol of a mixture (fractions by mol) as gas; call <see cref="Equilibrate"/> after.</summary>
    public void Add(double[] comp, double mol) { double s = 0; foreach (var x in comp) s += x; if (s <= 0 || mol <= 0) return; for (int i = 0; i < G.Length; i++) G[i] += comp[i] / s * mol; }
    bool AnyCondensable() { for (int i = 0; i < G.Length; i++) if (G[i] + L[i] > 0 && Substance.Condensable(i, T)) return true; return false; }

    /// <summary>Splits each substance between gas and liquid in a store of volume v: what would be above its vapour pressure in the space
    /// the liquid leaves is liquid. Above the critical temperature all of it is gas.</summary>
    public void Equilibrate(double v)
    {
        if (!AnyCondensable()) { for (int i = 0; i < G.Length; i++) { G[i] += L[i]; L[i] = 0; } return; }
        {   // nothing liquid and every partial pressure under its vapour pressure: stays as it is
            bool settled = true; double k = R * T / (v * 1e5);
            for (int i = 0; i < G.Length && settled; i++) settled = L[i] == 0 && (G[i] == 0 || !Substance.Condensable(i, T) || G[i] * k < Substance.VapourBar(i, T));
            if (settled) return;
        }
        var n = new double[G.Length]; for (int i = 0; i < G.Length; i++) n[i] = G[i] + L[i];
        double vl = LiquidVolume;
        for (int k = 0; k < 100; k++)
        {
            double gv = Math.Max(v - vl, v * 1e-9), nvl = 0;
            for (int i = 0; i < G.Length; i++)
            {
                double gmax = Substance.Condensable(i, T) ? Substance.VapourBar(i, T) * 1e5 * gv / (R * T) : double.PositiveInfinity;
                G[i] = Math.Min(n[i], gmax); L[i] = n[i] - G[i]; nvl += L[i] * Substance.M[i] / Substance.LiquidDensity[i];
            }
            if (Math.Abs(nvl - vl) <= v * 1e-13) break;
            vl = nvl;
        }
    }

    /// <summary>Mol of a mixture that can still go into a store of volume v before its pressure reaches bar.</summary>
    public double MolUntil(double v, double[] comp, double bar)
    {
        if (bar <= 0 || Bar(v) >= bar) return 0;
        // could anything turn liquid on the way up to bar? Only a substance whose share (now, or of what goes in) at bar reaches its vapour
        // pressure: air's 0.04 % carbon dioxide never does
        bool cond = false; double s = Mol, cs = 0; foreach (var x in comp) cs += x;
        for (int i = 0; i < G.Length && !cond; i++)
        {
            if (L[i] > 0) { cond = true; break; }
            if (!Substance.Condensable(i, T)) continue;
            double share = Math.Max(s > 0 ? (G[i] + L[i]) / s : 0, cs > 0 ? comp[i] / cs : 0);
            cond = share > 0 && bar * share >= Substance.VapourBar(i, T);
        }
        if (!cond) return Math.Max(0, bar * 1e5 * (v - LiquidVolume) / (R * T) - GasMol);
        double BarWith(double x) { var c = Clone(); c.Add(comp, x); c.Equilibrate(v); return c.Bar(v); }
        double lo = 0, hi = Math.Max(1e-6, bar * 1e5 * v / (R * T));
        for (int k = 0; k < 80 && BarWith(hi) < bar; k++) hi *= 2;
        for (int k = 0; k < 60; k++) { double m = (lo + hi) / 2; if (BarWith(m) < bar) lo = m; else hi = m; }
        return lo;
    }

    /// <summary>Takes up to mol out of the gas (what a gas outlet gives: the liquid boils to make up for it); the substances taken are added
    /// to got (mol each) when given. Returns the mol taken.</summary>
    public double Take(double v, double mol, double[] got = null)
    {
        // what leaves has the gas's make-up; the liquid boils to make up for it (taken from each substance's total, gas and liquid)
        double taken = 0;
        for (int k = 0; k < 40 && mol - taken > 1e-12; k++)
        {
            Equilibrate(v); var c = GasComp(); double want = mol - taken, step = 0;
            for (int i = 0; i < G.Length; i++)
            {
                double d = Math.Min(G[i] + L[i], want * c[i]); if (d <= 0) continue;
                double fromG = Math.Min(G[i], d); G[i] -= fromG; L[i] -= d - fromG; step += d; if (got != null) got[i] += d;
            }
            taken += step; if (step <= 1e-15) break;
        }
        Equilibrate(v);
        for (int i = 0; i < G.Length; i++) { if (G[i] < 1e-15) G[i] = 0; if (L[i] < 1e-15) L[i] = 0; }
        return taken;
    }
    /// <summary>The safety valve: lets gas out until the pressure is down to bar.</summary>
    public double VentTo(double v, double bar)
    {
        double out_ = 0;
        for (int k = 0; k < 60 && Bar(v) > bar * (1 + 1e-12); k++)
        {
            double p = Bar(v); if (p >= Overfull) { int i = Array.IndexOf(L, L.Max()); double d = L[i] * .01 + 1e-9; L[i] -= Math.Min(L[i], d); out_ += d; continue; }
            double gv = v - LiquidVolume, excess = GasMol - bar * 1e5 * gv / (R * T);
            if (excess <= 0) break;
            out_ += Take(v, excess);
        }
        return out_;
    }

    // ---- saving: in a block entity's numbers ("fg0".."fg4" gas, "fl0".."fl4" liquid, "ft" temperature) or as JSON
    public void SaveTo(BlockEntity e)
    {
        for (int i = 0; i < G.Length; i++) { Put(e, "fg" + i, G[i]); Put(e, "fl" + i, L[i]); }
        e.SetNum("ft", T);
        static void Put(BlockEntity e, string k, double x) { if (x != 0) e.SetNum(k, x); else e.Numbers.Remove(k); }
    }
    public static Contents LoadFrom(BlockEntity e)
    {
        var c = new Contents { T = e.Numbers.TryGetValue("ft", out double t) && t > 0 ? t : 293 };
        for (int i = 0; i < c.G.Length; i++) { c.G[i] = e.Num("fg" + i); c.L[i] = e.Num("fl" + i); }
        return c;
    }
    public System.Text.Json.Nodes.JsonObject ToJson()
    {
        var g = new System.Text.Json.Nodes.JsonArray(); var l = new System.Text.Json.Nodes.JsonArray();
        for (int i = 0; i < G.Length; i++) { g.Add(G[i]); l.Add(L[i]); }
        return new System.Text.Json.Nodes.JsonObject { ["gas"] = g, ["liquid"] = l, ["t"] = T };
    }
    public static Contents FromJson(System.Text.Json.Nodes.JsonNode n)
    {
        var c = new Contents(); if (n == null) return c;
        c.T = (double?)n["t"] ?? 293;
        for (int i = 0; i < c.G.Length; i++) { c.G[i] = (double?)n["gas"]?[i] ?? 0; c.L[i] = (double?)n["liquid"]?[i] ?? 0; }
        return c;
    }
    /// <summary>"OXYGEN 12.3 KG" / "AIR 3.2 KG (N2 78% O2 21%)" / "CARBON DIOXIDE 40 KG, 25.1 KG OF IT LIQUID".</summary>
    public string Text()
    {
        if (Mol <= 1e-9) return "EMPTY";
        int lab = Label; string s = $"{Gas.Name(lab).ToUpperInvariant()} {Mass.Text(Kg)}";
        if (lab == Gas.Mixed)
        {
            var c = Comp(); var parts = new List<string>();
            for (int i = 0; i < c.Length; i++) if (c[i] >= .005) parts.Add($"{Short[i]} {c[i] * 100:0}%");
            s += " (" + string.Join(" ", parts) + ")";
        }
        double lk = 0; for (int i = 0; i < L.Length; i++) lk += L[i] * Substance.M[i];
        if (lk > 1e-6) s += $", {Mass.Text(lk)} OF IT LIQUID";
        return s;
    }
    static readonly string[] Short = { "H2", "O2", "N2", "AR", "CO2" };
}
