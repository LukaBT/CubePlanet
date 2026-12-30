namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// Every machine tried in every kind of place (MachineWorlds, MECHANICS.md): what it needs to be given it has, so it must work everywhere, but for what takes something out of its surroundings; and where it does not work it must say why.
    /// </summary>
    static void MachineWorldsTest()
    {
        var f = MachineWorlds.Found; f.Clear(); MachineWorlds.Run(new[] { "earth", "mars", "moon", "venus", "titan", "europa" }); var cols = f.Keys.Select(k => k.world).Distinct().ToArray();
        Check(cols.Length == 8, $"machines tried in {cols.Length} places: {string.Join(", ", cols)}");
        double N(string r, string c) => f.TryGetValue((r, c), out var v) ? v.n : double.NaN; string Bad(string r, Func<string, bool> works) => string.Join(", ", cols.Where(c => f.ContainsKey((r, c)) && (N(r, c) > 0) != works(c)).Select(c => $"{r} in {c}: {N(r, c):0.##} ({f[(r, c)].says})"));
        void Works(string what, Func<string, bool> where, params string[] rigs) { var bad = rigs.Select(r => Bad(r, where)).Where(b => b.Length > 0).ToList(); var none = rigs.Where(r => !f.Keys.Any(k => k.rig == r)).ToList(); Check(bad.Count + none.Count == 0, what + (bad.Count + none.Count > 0 ? ": not " + string.Join("; ", bad.Concat(none)) : "")); }
        bool Any(string c) => true; bool Earth(string c) => c == "earth"; bool Air(string c) => c is "earth" or "mars" or "venus" or "titan";
        Works("what gets all it needs works in every place", Any, "coal_generator + O2 tank", "gas_turbine + CH4 + O2 tank", "fuel_cell + H2 + O2", "rtg", "furnace + O2 tank", "electric_furnace", "jaw_crusher", "smelter + liquid O2", "millstone (motor)", "millstone (cable)", "plate_mill, plates", "plate_mill, rods", "extractor + belt", "electrolyzer (water tank)", "liquefier (O2)", "sabatier_reactor", "charger", "liquid_pump (tank to tank)", "drill rig");
        Works("a fire without an oxygen tank burns only where the air has oxygen", Earth, "coal_generator", "furnace (coal)", "gas_turbine + CH4 tank", "fuel_cell + H2");
        Works("crops grow only where there is air, warmth and light", Earth, "wheat, lit and wet"); Works("not in the dark, not even on Earth", c => false, "wheat, wet, no light");
        Works("a wind turbine turns where there is air to blow", c => c is "earth" or "titan", "wind_turbine"); Works("air is taken out of the air where there is some", Air, "gas_compressor (air in)");
        var mute = f.Where(k => k.Value.n <= 0 && k.Value.says.Length == 0).Select(k => $"{k.Key.rig} in {k.Key.world}").ToList(); Check(mute.Count == 0, $"what does not work says why{(mute.Count > 0 ? ": not " + string.Join(", ", mute) : "")}");
        // one rule for a fire: closed in, it uses the room's oxygen up and goes out
        Check(f.TryGetValue(("coal_generator", "moon"), out var g) && g.says.Contains("PUT AN OXYGEN TANK"), "a coal generator on the Moon says what it lacks: " + g.says);
    }

    /// <summary>The creative window's groups: everything offered is in one, none too big to look through, what has been replaced in none.</summary>
    static void ItemGroupsTest()
    {
        bool loud = Environment.GetEnvironmentVariable("SELFTEST_VERBOSE") != null; var all = ItemGroups.Offered(0); int sum = 0; var big = new List<string>();
        for (int i = 1; i < ItemGroups.Names.Length; i++) { var l = ItemGroups.Offered(i); sum += l.Count; if (l.Count is 0 or > 130) big.Add($"{ItemGroups.Names[i]} {l.Count}"); if (loud) Console.WriteLine($"GROUP {ItemGroups.Names[i]} {l.Count}: {string.Join(" ", l.Select(d => d.IdName))}"); }
        Check(sum == all.Count && all.Count == GameAssets.ItemReg.All.Count, $"all {all.Count} things are in one group each"); Check(big.Count == 0, $"every group can be looked through{(big.Count > 0 ? ": not " + string.Join(", ", big) : "")}");
        var twice = GameAssets.BlockReg.All.Where(d => d.KindOf != null && GameAssets.ItemReg.ItemForBlock(d.Id) != GameAssets.ItemReg.Id(d.KindOf)).Select(d => d.IdName).ToList(); Check(twice.Count == 0 && !GameAssets.ItemReg.Has("gas_pipe") && !GameAssets.ItemReg.Has("liquid_methane_tank"), $"one pipe and one propellant tank in the hand, whatever they carry{(twice.Count > 0 ? ": not " + string.Join(", ", twice) : "")}");
    }

    /// <summary>A vessel that does not go says why (WhyNot): the ready-made jet, helicopter and car with their engines off, then with nothing left in tanks and batteries; filled again they go.</summary>
    static void WhyNotTest()
    {
        bool wasOn = P.on; try
        {
            World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); Vessels.Clear(); GasRooms.Reset(); V3 along = M.Nrm(M.Cross(new V3(0, 1, 0), M.Nrm(new V3(.3, .5, .8)))); P.on = false; P.ride = null;
            V3 land = default; bool field = false; for (int i = 0; i < 4000 && !field; i++) { land = LandingSite.Find(.03 + .004 * (i % 60), i * .37) is { Ok: true, Rough: < 4, Alt: > 3 } s ? s.Top : default; field = land.Len > 0 && DemoWorld.FieldSite(M.Nrm(land), 60, 60, 14); } Check(field, "a field to stand on"); if (!field) return;
            V3 u = M.Nrm(land); for (double r = land.Len + 30; r > land.Len - 30; r -= .5) if (BlockAccess.GetAt(u.X * r, u.Y * r, u.Z * r) is not 0) { land = u * (Math.Ceiling(r - R) + R); break; } P.on = true; P.fly = false; P.p = land; P.vel = new V3(); P.space = false; C.x = land.X + u.X * PlayerPhysics.EYE; C.y = land.Y + u.Y * PlayerPhysics.EYE; C.z = land.Z + u.Z * PlayerPhysics.EYE; C.f = M.Nrm(along - u * M.Dot(along, u)); C.u = u; C.rt = M.Cross(C.f, u);
            void Run(double secs) { for (double t = 0; t < secs; t += .1) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); } }
            foreach (var (name, word) in new[] { ("Jet", "OUT OF"), ("Helicopter", "POWER"), ("Car", "BATTERIES ARE EMPTY") })
            {
                int had = Vessels.All.Count; string said = Hangar.Spawn(Hangar.Find(name)); if (Vessels.All.Count == had) { Check(false, $"{name}: {said}"); continue; } var v = Hangar.Last; if (VesselPhysics.Get(v).Pod is { } seat) Pilot.Sit(v, seat.Item1, seat.Item2, seat.Item3); Run(3); var main = VesselPhysics.Get(v).Main;
                if (main.Count > 0) { foreach (var e in main) v.Engines.Remove(e.Key); string off = WhyNot.Of(v) ?? ""; Check(off.Contains("ENGINES ARE OFF"), $"{name}, engines off: {off}"); foreach (var e in main) v.Engines.Add(e.Key); }
                foreach (var c in v.Cells().ToList()) if (DEFS[c.id].Vessel?.Tank != null) BlockStates.EntityOrNew(v.At(c.x, c.y, c.z), c.id).SetNum("fill", 0); else if (BEH[c.id] is BatteryBehavior) v.Entity(c.x, c.y, c.z)?.SetNum("energy", 0); v.RefreshContents(); EnergyNet.Changed();
                v.Throttle = name == "Helicopter" ? 0 : 1; v.RotorClimb = 1; v.Asleep = false; Run(3); double still = Turning.OverGround(v).Len, lever = Math.Max(v.Throttle, v.RotorClimb); string why = WhyNot.Of(v) ?? ""; Check(why.Contains(word) && still < .5 && lever > .9, $"{name}, tanks and batteries empty ({still:0.0} m/s, throttle still at {lever * 100:0}%): {why}");
                double m0 = v.Mass; string did = WhyNot.Fill(v); if (name == "Helicopter") Rotors.Engage(v, 20); double goes = 0; for (int q = 0; q < 24; q++) { Run(.5); goes = Math.Max(goes, Turning.OverGround(v).Len); } string stops = WhyNot.Of(v) ?? ""; if (name == "Car") { v.SetRider(400000, Pilot.PX, Pilot.PY, Pilot.PZ); string full = WhyNot.Of(v) ?? ""; Check(full.Contains("IN YOUR POCKETS"), $"a car whose driver carries 400 t of blocks: {full}"); } Check(did.StartsWith("Filled") && (goes > 1.5 || stops.Contains("STEP")), $"{name}: {did}; then it goes, up to {goes:0.0} m/s in 12 s{(goes > 1.5 ? "" : ": " + stops)}"); Pilot.Leave(); Vessels.Clear(); GasRooms.Reset();
            }
        }
        finally { Pilot.V = null; P.on = wasOn; P.ride = null; Vessels.Clear(); GasRooms.Reset(); }
    }

    /// <summary>One pipe, one propellant tank (BlockKinds): what is put down finds out what it carries from what it is put against or from the first thing that flows; an empty hand turns it, all of the line or one block; two lines of different kinds side by side stay apart.</summary>
    static void KindsTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); var bar = PlayerInventory.Hotbar.ToArray(); int sel = PlayerInventory.Selected; PlayerInventory.Selected = 0; PlayerInventory.Hotbar[0] = null; try
        {
            Vessels.Clear(); GasRooms.Reset(); PipeContents.Reset(); V3 far = new V3(0, 1, 0) * (R * 4 + 9000); var v = new Vessel { Name = "Kinds", Ex = new V3(1, 0, 0), Ey = new V3(0, 1, 0), Ez = new V3(0, 0, 1), Pos = far };
            for (int x = 0; x <= 12; x++) v.Set(x, 0, 0, Id("stone"), 0, null); Vessels.Add(v); bool on = P.on; P.on = false;
            string At(int x, int y, int z) => DEFS[v.Get(x, y, z)]?.IdName ?? "air"; string Put(int x, int y, int z, string n, (int, int, int)? against = null) { if (!VesselEditing.Place(v, x, y, z, Id(n), v.Ey * -1, out string why, false, 0, against)) return why; return At(x, y, z); }
            Check(Put(0, 1, 0, "pipe") == "pipe" && Put(1, 1, 0, "pipe") == "pipe", "a pipe beside nothing carries whatever comes"); Put(2, 1, 0, "tank"); Check(At(0, 1, 0) == "gas_pipe" && At(1, 1, 0) == "gas_pipe", $"a gas tank put at its end: the whole line is a gas pipe ({At(0, 1, 0)}, {At(1, 1, 0)})");
            v.Set(0, 3, 0, Id("stone"), 0, null); v.Set(0, 2, 0, Id("stone"), 0, null); Put(1, 2, 0, "liquid_pipe"); string p2 = Put(1, 3, 0, "pipe", (0, -1, 0)); bool apart = DEFS[Id("gas_pipe")].State.Find("up") is { } upF && upF.Index((uint)v.StateAt(1, 1, 0)) == 0 && DEFS[Id("liquid_pipe")].State.Find("down") is { } dn && dn.Index((uint)v.StateAt(1, 2, 0)) == 0;
            Check(p2 == "liquid_pipe" && apart, $"put against a liquid pipe it is one ({p2}), and a gas pipe right under them stays apart");
            Put(5, 1, 0, "pipe"); Put(6, 1, 0, "pipe"); PipeContents.Claim(v.At(6, 1, 0), 10000 + Gas.Oxygen); BlockKinds.Step(); Check(At(5, 1, 0) == "gas_pipe" && At(6, 1, 0) == "gas_pipe", "gas flows through a pipe that knew nothing: the line is a gas pipe");
            BlockKinds.Next(v.At(5, 1, 0)); Check(At(5, 1, 0) == "steam_pipe" && At(6, 1, 0) == "steam_pipe", "an empty hand turns the whole line"); BlockKinds.Next(v.At(5, 1, 0), true); Check(At(5, 1, 0) == "liquid_pipe" && At(6, 1, 0) == "steam_pipe", "sneaking, one block of it");
            PipeContents.Claim(v.At(5, 1, 0), Water); PipeContents.Claim(v.At(5, 1, 0), Id("oil")); Check(PipeContents.CanCarry(v.At(5, 1, 0), Water) && PipeContents.CanCarry(v.At(5, 1, 0), Id("oil")) && !PipeContents.CanCarry(v.At(5, 1, 0), Lava), "two things side by side in one pipe, not a third");
            BlockKinds.Picked(Id("liquid_methane_tank")); string t1 = Put(8, 1, 0, "liquid_oxygen_tank"), t2 = Put(9, 1, 0, "liquid_oxygen_tank"); double m0 = v.Mass; BlockKinds.Next(v.At(8, 1, 0)); string t3 = At(8, 1, 0), t4 = At(9, 1, 0); double cap = DEFS[Id(t3)].Vessel.Tank.Capacity;
            Check(t1 == "liquid_methane_tank" && t2 == t1 && t3 == t4 && t3 != t1 && Math.Abs((v.Entity(8, 1, 0)?.Num("fill") ?? 0) - cap) < .01, $"tanks are of the kind last chosen ({t1}); turned, both are {t3}, as full as they were ({cap:0} kg)");
            var fresh = new Vessel { Name = "Weighed", Ex = v.Ex, Ey = v.Ey, Ez = v.Ez, Pos = far }; foreach (var c in v.Cells().ToList()) fresh.Set(c.x, c.y, c.z, c.id, c.state, null); Check(Math.Abs(v.Mass - fresh.Mass) < 1, $"and it weighs what they do now: {m0:0} kg before, {v.Mass:0} after, {fresh.Mass:0} built like that"); P.on = on;
            // ---- one radiator, two sizes: each cools a room (a thermostat on its cables), and a machine (on its liquid pipes)
            var res = new List<string>(); foreach (string kind in new[] { "radiator", "radiator_panel" })
            {
                Vessels.Clear(); GasRooms.Reset(); var h = new Vessel { Name = "Warm", Ex = v.Ex, Ey = v.Ey, Ez = v.Ez, Pos = far }; for (int x = 0; x <= 4; x++) for (int y = 0; y <= 4; y++) for (int z = 0; z <= 4; z++) if (x is 0 or 4 || y is 0 or 4 || z is 0 or 4) h.Set(x, y, z, Id("tank_wall"), 0, null); Vessels.Add(h);
                void Add(int x, int y, int z, string n) { h.Set(x, y, z, 0, 0, null); if (!VesselEditing.Place(h, x, y, z, Id(n), h.Ey * -1, out string why)) res.Add($"{n}: {why}"); }
                P.on = false; Add(4, 2, 2, "valve"); Add(2, 4, 2, "battery"); h.Entity(2, 4, 2).SetNum("energy", BatteryBehavior.Capacity); Add(2, 3, 2, "thermostat"); Add(2, 5, 2, "copper_cable"); Add(2, 6, 2, kind); P.on = on; var room = GasRooms.Form(h.At(4, 2, 2)); if (room == null) { res.Add("no room"); continue; }
                room.SetAir(1); room.Temp = 305; var th = h.Entity(2, 3, 2); th.SetNum("on", 1); th.SetNum("target_c", 10); EnergyNet.Changed(); for (int i = 0; i < 100; i++) BlockActions.Tick(.1); var rad = h.Ents.Values.First(e => BEH[e.BlockId] is RadiatorBehavior); double cooled = rad.Num("w"); int on1 = CoolingLoop.Of(rad.Pos).Panels.Count; double hot = RadiatorBehavior.Watts(rad, 500);
                if (cooled <= 100 || on1 != 1 || hot < cooled * 3) res.Add($"{kind}: takes {cooled:0} W out of the room ({RadiatorBehavior.Faces(rad)} m2), {on1} on its loop, {hot:0} W for a reactor; {BEH[rad.BlockId].Describe(rad)}"); else Console.WriteLine($"KINDS {kind}: {cooled:0} W out of a room at {room.Temp - 273.15:0} C, {hot:0} W out of a reactor");
            }
            Check(res.Count == 0, $"both radiators cool a room and a reactor{(res.Count > 0 ? ": not " + string.Join("; ", res) : "")}");
        }
        finally { Array.Copy(bar, PlayerInventory.Hotbar, bar.Length); PlayerInventory.Selected = sel; PipeContents.Reset(); Vessels.Clear(); GasRooms.Reset(); }
    }
}
