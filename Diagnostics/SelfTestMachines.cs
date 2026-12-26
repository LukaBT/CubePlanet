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
        var old = GameAssets.ItemReg.All.Where(d => d.HasTag("retired")).ToList(); Check(sum == all.Count && all.Count + old.Count == GameAssets.ItemReg.All.Count, $"all {all.Count} things offered are in one group each, {old.Count} replaced ones in none"); Check(big.Count == 0, $"every group can be looked through{(big.Count > 0 ? ": not " + string.Join(", ", big) : "")}");
        Check(old.Count >= 3 && old.All(d => d.PlacesBlockId > 0 && (BEH[d.PlacesBlockId] != null || DEFS[d.PlacesBlockId].Vessel != null)), "what has been replaced still works where it stands: " + string.Join(", ", old.Select(d => d.IdName)));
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
                double m0 = v.Mass; string did = WhyNot.Fill(v); if (name == "Helicopter") Rotors.Engage(v, 20); double goes = 0; for (int q = 0; q < 24; q++) { Run(.5); goes = Math.Max(goes, Turning.OverGround(v).Len); } string stops = WhyNot.Of(v) ?? ""; Check(did.StartsWith("Filled") && (goes > 1.5 || stops.Contains("STEP")), $"{name}: {did}; then it goes, up to {goes:0.0} m/s in 12 s{(goes > 1.5 ? "" : ": " + stops)}"); Pilot.Leave(); Vessels.Clear(); GasRooms.Reset();
            }
        }
        finally { Pilot.V = null; P.on = wasOn; P.ride = null; Vessels.Clear(); GasRooms.Reset(); }
    }
}
