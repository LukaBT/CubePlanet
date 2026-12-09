namespace CubePlanet;

/// <summary>
/// The big station's still part made a ship (VESSELS.md section 22, steps 4 and 5): round its spine, clear of the turning ring, an annular
/// liquid hydrogen tank (20 to 140 m from the axis, its walls Hull Skin), as long as the whole station needs to change its speed by
/// <see cref="DeltaV"/> at the Nuclear Engine's Isp; 16 Nuclear Engines on its front face on a ring of fuel line from its port; an argon
/// tank and Ion Engines for small corrections; a solar deck with batteries on the tank, cabled to the spine's slip rings (the ring's power
/// comes down its spokes from there); two 2 x 2 Docking Hatches on the habitat for landers (big ships keep the axial one, down the clear
/// tube through the tank); a Command Pod in the node to fly it from.
/// </summary>
public static partial class DemoWorld
{
    public const double DeltaV = 2000;
    const int TankIn = 20, TankOut = 140, TankFrom = 8;
    /// <summary>Large solar panels on the deck: 36 E/s each in full sun (the ring takes a few hundred).</summary>
    const int SolarPanels = 50;

    /// <summary>Builds the drive on the spine sp (its axis along local z, f = +1 or -1 out past the frame); returns a line for the log.</summary>
    static string BuildStationDrive(Bearing b, int f, out string why)
    {
        why = null; var sp = b.Spine; var ring = b.Ring;
        int Zo(int o) => f * o;
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int Fc(string n, V3 north)
        {
            var d = DEFS[Id(n)]; var ff = d.State.Find("facing"); if (ff == null) return 0;
            for (int i = 0; i < ff.Values.Length; i++) { int st = (int)ff.With(0, i); if ((VesselPhysics.NorthDir(d, st) - north).Len < .1) return st; }
            return 0;
        }
        void Put(int a, int c, int o, string n, int st = 0) { int id = Id(n); var d = DEFS[id]; sp.Set(a, c, Zo(o), id, st, d.State.Entity.Count > 0 ? new BlockEntity(default, id, d.State) : null); }
        // ---- its length: the dry mass (the station now, the drive's own estimated) and the rocket equation; the annulus' cross-section
        var nuke = DEFS[Id("nuclear_engine")].Vessel.Engine; double rho = Propellants.Density("liquid_hydrogen");
        double area = 0; for (int a = -TankOut; a <= TankOut; a++) for (int c = -TankOut; c <= TankOut; c++) { double r = Math.Sqrt(a * a + c * c); if (r < TankOut - 1.5 && r > TankIn + 1.5) area++; }
        double dry0 = ring.Mass + sp.Mass + 16 * DEFS[Id("nuclear_engine")].Mass + 2 * Math.PI * (TankIn + TankOut) * 1.5 * 40 * 40 + area * 2 * 1.5 * 40 + 30 * 400 + 64 * 2000;
        double ratio = Math.Exp(DeltaV / (nuke.IspVac * VesselPart.G0)), prop = dry0 * (ratio - 1); int len = (int)Math.Ceiling(prop / rho / area) + 2;
        int o0 = TankFrom, o1 = TankFrom + len + 1; // the end walls
        // ---- the tank: an annulus of Hull Skin (a skin a cell and a half thick, so air and liquid can't slip between its cells)
        int skin = Id("hull_skin");
        for (int o = o0; o <= o1; o++)
            for (int a = -TankOut; a <= TankOut; a++)
                for (int c = -TankOut; c <= TankOut; c++)
                {
                    double r = Math.Sqrt(a * a + c * c); if (r > TankOut || r < TankIn) continue;
                    bool wall = r > TankOut - 1.5 || r < TankIn + 1.5 || o == o0 || o == o1;
                    if (wall && sp.Get(a, c, Zo(o)) == 0) sp.Set(a, c, Zo(o), skin);
                }
        // its port in the front wall, the fuel line round the front face on a circle 76 m out, the engines on it, their nozzles out along the axis
        const int Rl = 76; Put(Rl, 0, o1, "tank_port"); sp.Entity(Rl, 0, Zo(o1))?.SetNum("prop", 0);
        var line = new List<(int a, int c)>(); (int a, int c) last = (int.MinValue, 0);
        for (int s = 0; s <= 4000; s++)
        {
            double t = s * 2 * Math.PI / 4000; var q = ((int)Math.Round(Rl * Math.Cos(t)), (int)Math.Round(Rl * Math.Sin(t)));
            if (q == last) continue;
            if (last.a != int.MinValue && q.Item1 != last.a && q.Item2 != last.c) line.Add((q.Item1, last.c)); // four-connected: a pipe joins only face to face
            line.Add(q); last = q;
        }
        int pipe = Id("liquid_pipe"); foreach (var (a, c) in line) sp.Set(a, c, Zo(o1 + 1), pipe);
        int nst = Fc("nuclear_engine", new V3(0, 0, f)), engines = 0;
        for (int e = 0; e < 16; e++) { double t = (e + .5) * 2 * Math.PI / 16; var q = line.OrderBy(p => Math.Pow(p.a - Rl * Math.Cos(t), 2) + Math.Pow(p.c - Rl * Math.Sin(t), 2)).First(); Put(q.a, q.c, o1 + 2, "nuclear_engine", nst); engines++; }
        // ---- the argon tank (5 x 5 x 5 of tank walls by the front face, 40 m out) and four ion engines on a short line from its port
        for (int a = -2; a <= 2; a++) for (int c = 38; c <= 42; c++) for (int o = o1 + 1; o <= o1 + 5; o++)
                    if (Math.Abs(a) == 2 || c is 38 or 42 || o == o1 + 1 || o == o1 + 5) Put(a, c, o, "tank_wall");
        Put(0, 40, o1 + 5, "tank_port"); sp.Entity(0, 40, Zo(o1 + 5))?.SetNum("prop", 3);
        int ist = Fc("ion_engine", new V3(0, 0, f));
        for (int a = -2; a <= 2; a++) sp.Set(a, 40, Zo(o1 + 6), pipe);
        foreach (int a in new[] { -2, -1, 1, 2 }) Put(a, 40, o1 + 7, "ion_engine", ist);
        // ---- the solar deck on top of the tank (+y: the still part is turned to have the sun there), a battery bank, a cable to the slip rings
        int deckC = TankOut + 1, plate = Plate(), plateUp = PlateFacing(plate, "up");
        for (int a = -24; a <= 24; a++) for (int o = o0; o <= o1; o++) if (sp.Get(a, deckC, Zo(o)) == 0) sp.Set(a, deckC, Zo(o), plate, plateUp);
        for (int a = -24; a <= 24; a++) for (int o = o0; o <= o1; o++) if (sp.Get(a, deckC - 1, Zo(o)) == 0 && Math.Sqrt(a * a + (deckC - 1.0) * (deckC - 1)) > TankOut - .2) sp.Set(a, deckC - 1, Zo(o), skin); // (the deck rests on the tank)
        int panel = Id("solar_panel_large"), panels = 0; V3 lookDown = sp.DirToWorld(new V3(0, -1, 0));
        for (int a = -22; a <= 20; a += 3) for (int o = o0 + 1; o + 2 < o1 && panels < SolarPanels; o += 3) if (VesselEditing.Place(sp, a, deckC + 1, Zo(o), panel, lookDown, out _)) panels++;
        int batteries = 0; for (int a = -24; a <= 24; a += 2) { if (sp.Get(a, deckC + 1, Zo(o0)) == 0) { Put(a, deckC + 1, o0, "battery"); batteries++; } }
        for (int a = -24; a <= 24; a++) if (sp.Get(a, deckC + 1, Zo(o0)) == 0) Put(a, deckC + 1, o0, "diamond_cable"); // the batteries and panels joined along the deck's back edge
        // down to the slip rings: along the deck's back edge's outside at o0 - 1, then down to the collar beside a slip ring
        int cable = Id("diamond_cable"), cables = 0, col = 3;
        for (int c = deckC + 1; c >= 0; c--) if (sp.Get(col, c, Zo(o0 - 1)) == 0) { sp.Set(col, c, Zo(o0 - 1), cable); cables++; }
        if (sp.Get(col, deckC + 1, Zo(o0)) == 0) sp.Set(col, deckC + 1, Zo(o0), cable);
        for (int o = o0 - 2; o >= 5; o--) if (sp.Get(col, 0, Zo(o)) == 0) { sp.Set(col, 0, Zo(o), cable); cables++; }
        // ---- the landers' hatches: 2 x 2 Docking Hatches in the habitat's +y and -y walls; a Command Pod in the node
        int hatches = 0; V3 up = sp.DirToWorld(new V3(0, 1, 0));
        foreach (int s in new[] { 1, -1 })
        {
            for (int a = -1; a <= 0; a++) for (int o = 26; o <= 27; o++) sp.Set(a, 4 * s, Zo(o), 0);
            if (PlaceHatch(sp, "docking_hatch_2", new[] { (-1, 4 * s, Zo(26)), (0, 4 * s, Zo(26)), (-1, 4 * s, Zo(27)), (0, 4 * s, Zo(27)) }, up * s)) hatches++;
        }
        bool pod = VesselEditing.Place(sp, 0, -4, Zo(17), Id("command_pod"), sp.DirToWorld(new V3(0, 0, f)), out _);
        // ---- the tank: its room, filled
        var tank = GasRooms.Form(sp.At(Rl, 0, Zo(o1)));
        if (tank == null || tank.Leaking) { why = $"the station's hydrogen tank didn't close ({(tank == null ? "no room" : tank.Holes + " holes")})"; return null; }
        var pe = sp.Entity(Rl, 0, Zo(o1)); BEH[Id("tank_port")].UiSet(pe, "fill", 1);
        var argon = GasRooms.Form(sp.At(0, 40, Zo(o1 + 5))); if (argon != null) BEH[Id("tank_port")].UiSet(sp.Entity(0, 40, Zo(o1 + 5)), "fill", 1);
        TankPortBehavior.Lumps(sp, new[] { (Rl, 0, Zo(o1)), (0, 40, Zo(o1 + 5)) });
        double m = ring.Mass + sp.Mass, mp = TankPortBehavior.Kg(tank), dv = nuke.IspVac * VesselPart.G0 * Math.Log(m / (m - mp));
        double thrust = engines * nuke.ThrustVac;
        return $"DRIVE tank {o1 - o0 - 1} m long ({tank.Free / 1e6:0.00} M m3), {mp / 1e6:0.0} kt of liquid hydrogen; station {m / 1e6:0.0} kt full, {(m - mp) / 1e6:0.0} kt dry: " +
               $"{dv:0} m/s at Isp {nuke.IspVac:0} s; {engines} nuclear engines {thrust / 1e6:0.0} MN ({thrust / m:0.0000} m/s^2, the burn {mp / (engines * nuke.MassFlow) / 3600:0.0} h); " +
               $"{panels} solar panels, {batteries} batteries, {cables} cables to the slip rings; {hatches} lander hatches; pod {(pod ? "in" : "NOT placed")}";
    }
}
