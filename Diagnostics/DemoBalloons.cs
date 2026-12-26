namespace CubePlanet;

/// <summary>Ready-made things that float in the air (VESSELS.md section 87), built from blocks: a hot-air balloon, an airship, and a floating base for the clouds of Venus. None is placed.</summary>
public static partial class DemoWorld
{
    /// <summary>An envelope round a space: every cell outside it that touches it by a face or an edge (so the cloth holds together round its steps).</summary>
    static void Envelope(Vessel v, int x0, int x1, int y0, int y1, int z0, int z1, Func<int, int, int, bool> inside, Func<int, int, int, string> cloth)
    {
        for (int x = x0 - 1; x <= x1 + 1; x++) for (int y = y0 - 1; y <= y1 + 1; y++) for (int z = z0 - 1; z <= z1 + 1; z++)
        {
            if (inside(x, y, z) || v.Get(x, y, z) != 0) continue; bool near = false;
            for (int a = -1; a <= 1 && !near; a++) for (int b = -1; b <= 1 && !near; b++) for (int c = -1; c <= 1 && !near; c++) if (a * a + b * b + c * c is 1 or 2) near = inside(x + a, y + b, z + c);
            if (near) v.Set(x, y, z, Id(cloth(x, y, z)));
        }
    }
    static void Part(Vessel v, int x, int y, int z, string n, string facing = null) => SelfTest.PutPart(v, x, y, z, Id(n), facing);
    static void Charged(Vessel v) { int b = Id("battery"); foreach (var (x, y, z, id, _) in v.Cells().ToList()) if (id == b) v.Entity(x, y, z)?.SetNum("energy", BatteryBehavior.Capacity); }
    static void Tank(Vessel v, int x, int y, int z, string n, double full) { Part(v, x, y, z, n); v.Entity(x, y, z)?.SetNum("fill", DEFS[Id(n)].Vessel.Tank.Capacity * full); }

    /// <summary>The hot-air balloon: 24 m across, its basket of wicker 5 x 5, the burner in its mouth.</summary>
    internal static Vessel BuildHotAirBalloon(string name)
    {
        var v = new Vessel { Name = name, Asleep = false, Sas = true }; const int B = 6; // (the mouth's lowest layer of air)
        double Rad(int y) { double q = y - B + .5; return q < 0 || q > 27 ? -1 : q < 8 ? 2.6 + (Math.Sqrt(144 - 49) - 2.6) * q / 8 : Math.Sqrt(Math.Max(0, 144 - (q - 15) * (q - 15))); }
        bool In(int x, int y, int z) => Rad(y) is > 0 and var r && x * x + z * z < r * r;
        Part(v, 0, B - 1, 0, "balloon_regulator"); v.Entity(0, B - 1, 0).SetNum("hot", 1);
        string[] c = { "envelope_red", "envelope_yellow", "envelope_white", "envelope_yellow" }; Envelope(v, -12, 12, B, B + 27, -12, 12, In, (x, y, z) => c[((int)Math.Floor(Math.Atan2(z, x) / (Math.PI / 8) + .5) + 16) % 4]);
        for (int x = -2; x <= 2; x++) for (int z = -2; z <= 2; z++) { Part(v, x, 0, z, "wicker"); if (Math.Max(Math.Abs(x), Math.Abs(z)) == 2) Part(v, x, 1, z, "wicker"); }
        foreach (int x in new[] { -2, 2 }) foreach (int z in new[] { -2, 2 }) for (int y = 2; y < B - 1; y++) Part(v, x, y, z, "aluminium_rod", "up");
        foreach (int x in new[] { -2, 2 }) foreach (int z in new[] { -2, 2 }) if (v.Get(x, B - 1, z) == 0) Part(v, x, B - 1, z, "envelope_white");
        Part(v, 0, 1, -1, "helm", "north"); Tank(v, -1, 1, 1, "liquid_methane_tank", .35); return v;
    }

    /// <summary>The airship: an envelope 54 m long and 18 m through, silver; under it a gondola of light panels with its helm, a battery, hydrogen, and four electric propellers, rudders in the wash of the
    /// two at the stern. Its bow along -z.</summary>
    internal static Vessel BuildAirship(string name)
    {
        var v = new Vessel { Name = name, Asleep = false, Sas = true }; const double L = 27, Q = 9; const int Y = 14;
        bool In(int x, int y, int z) { double q = z / L; return q * q < 1 && x * x + (y - Y) * (double)(y - Y) < Q * Q * (1 - q * q); }
        Part(v, 0, Y - 9, 0, "balloon_regulator"); Envelope(v, -9, 9, Y - 9, Y + 9, -27, 27, In, (x, y, z) => y - Y is 0 or -1 ? "envelope_blue" : "envelope_silver");
        // the gondola: 5 x 4 x 13, open at its sides, hung on its posts under the regulator
        int f = Y - 14; for (int x = -2; x <= 2; x++) for (int z = -6; z <= 6; z++) { Part(v, x, f, z, "light_panel"); if (v.Get(x, f + 4, z) == 0) Part(v, x, f + 4, z, "light_panel"); if ((Math.Abs(x) == 2 || Math.Abs(z) == 6) && (Math.Abs(x) == 2 && z % 3 == 0 || Math.Abs(z) == 6 && x == 0)) for (int y = f + 1; y < f + 4; y++) Part(v, x, y, z, "light_panel"); else if (Math.Abs(x) == 2 || Math.Abs(z) == 6) Part(v, x, f + 1, z, "light_panel"); }
        for (int x = -2; x <= 2; x++) for (int z = -6; z <= 6; z++) for (int y = f + 5; y < Y - 8 && v.Get(x, y, z) == 0; y++) if (Math.Abs(x) == 2 && Math.Abs(z) % 3 == 0) Part(v, x, y, z, "light_panel");
        Part(v, 0, f + 1, -4, "helm", "north"); Part(v, 0, f + 1, -2, "battery"); Tank(v, 0, f + 1, 0, "liquid_hydrogen_tank", 1);
        // its cables: from the battery along the floor's middle to the regulator's post, and out to the propellers
        for (int y = f + 2; y <= f + 3; y++) Part(v, 0, y, -2, "copper_cable"); for (int z = -2; z <= 4; z++) { if (v.Get(0, f + 4, z) is var a && a != 0 && a != Id("copper_cable") && a != Id("balloon_regulator")) v.Set(0, f + 4, z, 0); if (v.Get(0, f + 4, z) == 0) Part(v, 0, f + 4, z, "copper_cable"); }
        for (int x = -3; x <= 3; x++) if (x != 0) { if (v.Get(x, f + 4, 4) != 0) v.Set(x, f + 4, 4, 0); Part(v, x, f + 4, 4, "copper_cable"); }
        foreach (int x in new[] { -3, 3 }) { Part(v, x, f + 4, 5, "propeller", "south"); Part(v, x, f + 4, 6, "rudder", "east"); Part(v, x, f + 3, 4, "copper_cable"); Part(v, x, f + 3, 5, "propeller", "south"); Part(v, x, f + 3, 6, "rudder", "east"); }
        Charged(v); return v;
    }

    /// <summary>The cloud base: a deck of light panels 25 m square between four balloons of 36 m, a pressure cabin on it with a command pod's air, batteries, solar panels on its rim and hydrogen; the
    /// middle of the deck open to the sky. For where the air is some 1 bar and nobody can live on the ground: 44 km up on Venus.</summary>
    internal static Vessel BuildCloudBase(string name)
    {
        var v = new Vessel { Name = name, Asleep = false, Sas = true }; const int D = 12, Ra = 18, Far = 28, Cy = 12; int no = 0;
        foreach (var (cx, cz) in new[] { (-Far, -Far), (Far, -Far), (-Far, Far), (Far, Far) })
        {
            bool In(int x, int y, int z) => (x - cx) * (x - cx) + (y - Cy) * (y - Cy) + (z - cz) * (z - cz) < Ra * Ra; string main = no++ % 2 == 0 ? "envelope_white" : "envelope_yellow";
            // its regulator where the cloth meets the arm from the deck's corner, a battery and an isotope generator beside it
            int sx = Math.Sign(cx), sz = Math.Sign(cz), k = D + 1; while (!In(sx * (k + 1), 0, sz * k)) k++;
            Part(v, sx * (k + 1), 0, sz * k, "balloon_regulator"); v.Entity(sx * (k + 1), 0, sz * k).SetNum("spare", 1); Part(v, sx * k, 0, sz * k, "battery"); Part(v, sx * k, 1, sz * k, "rtg"); Envelope(v, cx - Ra, cx + Ra, Cy - Ra, Cy + Ra, cz - Ra, cz + Ra, In, (x, y, z) => Math.Abs(y - Cy) <= 1 ? "envelope_silver" : main);
            for (int i = D; i <= k; i++) for (int a = -1; a <= 1; a++) for (int b = -1; b <= 1; b++) { int x = sx * i + a, z = sz * i + b; if (v.Get(x, 0, z) == 0 && !In(x, 0, z)) Part(v, x, 0, z, "light_panel"); }
        }
        for (int x = -D; x <= D; x++) for (int z = -D; z <= D; z++) if (v.Get(x, 0, z) == 0) Part(v, x, 0, z, "light_panel");
        for (int q = -D; q <= D; q++) foreach (var (x, z) in new[] { (q, -D), (q, D), (-D, q), (D, q) }) if (Math.Abs(q) < D - 1 && v.Get(x, 1, z) == 0) Part(v, x, 1, z, "aluminium_rod", "up"); // (a rail)
        // the cabin: 7 x 5 x 5 outside at the deck's south edge, a hatch 2 x 2 toward its middle, windows, a command pod's seat, bed, chest, its valve
        const int cz0 = 6; for (int x = -3; x <= 3; x++) for (int y = 1; y <= 5; y++) for (int z = cz0; z <= cz0 + 4; z++) if (Math.Abs(x) == 3 || y == 5 || z == cz0 || z == cz0 + 4) Part(v, x, y, z, y == 3 && z == cz0 + 4 && Math.Abs(x) < 3 ? "tank_window" : "light_panel");
        for (int x = 0; x <= 1; x++) for (int y = 1; y <= 2; y++) v.Set(x, y, cz0, 0); Part(v, 2, 1, cz0 + 1, "command_pod"); Part(v, -2, 1, cz0 + 3, "valve"); Part(v, -2, 1, cz0 + 1, "chest"); Part(v, 0, 4, cz0 + 2, "ceiling_light"); Part(v, 2, 1, cz0 + 2, "battery");
        void HatchAt(int hz) { var d = DEFS[Id("pressure_hatch_2")]; bool In4((int x, int y, int z) o) => o.x is 0 or 1 && o.y is 0 or 1 && o.z == 0; foreach (string way in new[] { "north", "south", "east", "west" }) { var at = d.Parts.Select(q => BlockActions.PartOffset(way, 0, q)).ToList(); int lx = at.Min(q => q.Item1), ly = at.Min(q => q.Item2); if (!at.All(q => In4((q.Item1 - lx, q.Item2 - ly, q.Item3)))) continue; uint word = d.State.Find("facing") is { } f ? (uint)f.With(0, Array.IndexOf(f.Values, way)) : 0; for (int i = d.Parts.Length - 1; i >= 0; i--) v.Set(at[i].Item1 - lx, 1 + at[i].Item2 - ly, hz, d.Id, (int)d.State.Apply(word, d.Parts[i].State), i == 0 ? new BlockEntity(default, d.Id, d.State) : null); break; } } HatchAt(cz0);
        // the airlock before it: a chamber of 2 x 2 x 3 with a hatch at either end, its panel, a compressor and a bottle of air (section 16)
        for (int x = -1; x <= 2; x++) for (int y = 1; y <= 3; y++) for (int z = 2; z <= 5; z++) if ((x is -1 or 2 || y == 3 || z == 2) && !(z == 2 && x is 0 or 1 && y < 3)) Part(v, x, y, z, "light_panel");
        HatchAt(2); v.Set(2, 1, 4, 0); foreach (string way in new[] { "west", "east" }) { Part(v, 2, 1, 4, "airlock_panel", way); if (VesselPhysics.NorthDir(DEFS[Id("airlock_panel")], v.StateAt(2, 1, 4)).X < -.5) break; }
        Part(v, 3, 1, 4, "gas_compressor", "east"); // (its back on the panel, its front on the bottle)
        var co = v.Entity(3, 1, 4); co.SetNum("target", 200); co.SetNum("on", 1); Part(v, 4, 1, 4, "high_pressure_tank"); Part(v, 3, 1, 3, "battery"); var bottle = new TankStore(v.Entity(4, 1, 4)); bottle.Set(Gas.Air, bottle.MolAt(150), Gas.AirComp); for (int x = -9; x <= -6; x++) Tank(v, x, 1, cz0 + 4, "liquid_hydrogen_tank", 1);
        Charged(v); return v;
    }

    /// <summary>In the air at a pose: filled so that it floats there, holding that height.</summary>
    internal static List<Vessel> Afloat(Vessel v, V3 pos, V3 ex, V3 ey, V3 ez, out string said)
    {
        v.Ex = ex; v.Ey = ey; v.Ez = ez; v.Pos = pos; Vessels.Add(v); v.RefreshContents(); VesselEditing.Reconnect(v); foreach (var c in VesselPhysics.Get(v).Balloons) GasRooms.Form(v.At(c.X, c.Y, c.Z));
        int valve = Id("valve"), panel = Id("airlock_panel"); foreach (var c in v.Cells().Where(q => q.id == valve || q.id == panel).ToList()) { var r = GasRooms.Form(v.At(c.x, c.y, c.z)); r?.SetAir(Regulator.Bar); if (r != null) r.Temp = 293; }
        said = Balloons.Fill(v, true); if (VesselPhysics.Get(v).Balloons.FirstOrDefault() is { } b) { var e = v.Entity(b.X, b.Y, b.Z); e.SetNum("holds", 1); e.SetNum("hold", v.ToWorld(v.CoM).Len - World.R); } return new() { v };
    }
}
