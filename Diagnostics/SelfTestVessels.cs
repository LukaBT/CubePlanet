namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md phase 0: every block has drag_cd and crash_speed; rocket part blocks read their keys, with real numbers
    static void VesselParts()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); int Item(string n) => GameAssets.ItemReg.Id(n);
        var miss = new List<string>();
        for (int i = 1; i < DEFS.Length; i++)
            if (DEFS[i] != null && (!DEFS[i].DragSet || !DEFS[i].CrashSet || DEFS[i].DragCd <= 0 || DEFS[i].DragCd > 2 || DEFS[i].CrashSpeed <= 0)) miss.Add(DEFS[i].IdName);
        Check(miss.Count == 0, $"every block has drag_cd (0..2) and crash_speed (> 0) ({(miss.Count == 0 ? "all" : "missing: " + string.Join(", ", miss.Take(12)))})");
        double Cs(string n) => DEFS[Id(n)].CrashSpeed;
        Check(Cs("glass") < Cs("oak_planks") && Cs("oak_planks") < Cs("stone") && Cs("stone") < Cs("steel_plate") && Cs("oak_leaves") <= Cs("sand"),
              $"crash speeds by material: glass {Cs("glass")}, leaves {Cs("oak_leaves")}, sand {Cs("sand")}, planks {Cs("oak_planks")}, stone {Cs("stone")}, steel {Cs("steel_plate")} m/s");

        var parts = new[] { "command_pod", "liquid_hydrogen_tank", "liquid_oxygen_tank", "rocket_engine", "vacuum_engine", "decoupler", "nose_cone",
                            "fin", "launch_pad", "launch_clamp", "docking_port", "reaction_wheel" };
        var bad = parts.Where(n => Id(n) <= 0 || Item(n) <= 0 || Mass.OfItem(Item(n)) != DEFS[Id(n)].Mass).ToList();
        Check(bad.Count == 0, $"{parts.Length} rocket part blocks, each with its item weighing the same ({(bad.Count == 0 ? "all" : "bad: " + string.Join(", ", bad))})");
        VesselPart P(string n) => DEFS[Id(n)].Vessel;
        Check(P("stone") == null && P("command_pod") is { Command: true, Crew: 1, Sas: true } && P("decoupler") is { Decoupler: true, DecouplerImpulse: > 0 }
              && P("docking_port") is { DockingPort: true } && P("reaction_wheel") is { WheelTorque: > 0 } && P("launch_pad") is { LaunchPad: true }
              && P("launch_clamp") is { LaunchPad: true } && P("rocket_engine") is { LaunchPad: false },
              "part keys: command pod (1 crew, SAS), decoupler, docking port, reaction wheel, launch pad and clamp (tag launch_pad); stone is no part");

        var lh2 = P("liquid_hydrogen_tank").Tank; var lox = P("liquid_oxygen_tank").Tank;
        Check(Math.Abs(lh2.Capacity - .95 * 70.85) < 1e-9 && Math.Abs(lox.Capacity - .95 * 1141) < 1e-9 && DEFS[Id("liquid_hydrogen_tank")].Mass < lh2.Capacity,
              $"tanks hold real liquids: hydrogen {lh2.Capacity:0.0} kg, oxygen {lox.Capacity:0} kg in 0.95 m^3 (empty {DEFS[Id("liquid_hydrogen_tank")].Mass} / {DEFS[Id("liquid_oxygen_tank")].Mass} kg)");
        var en = P("rocket_engine").Engine; var vac = P("vacuum_engine").Engine;
        double flow = 200000 / (452 * VesselPart.G0), sea = en.Thrust(VesselPart.SeaBar);
        Check(Math.Abs(en.MassFlow - flow) < 1e-9 && Math.Abs(en.Thrust(0) - 200000) < 1e-6 && Math.Abs(sea - 200000 * 366.0 / 452) < 1e-6
              && Math.Abs(en.FuelFlow * 6 - en.OxidizerFlow) < 1e-9 && Math.Abs(en.FuelFlow + en.OxidizerFlow - flow) < 1e-9
              && vac.Isp(0) > en.Isp(0) && vac.Thrust(VesselPart.SeaBar) < .5 * vac.Thrust(0) && en.Isp(10) == 0,
              $"engines: H2/O2 {en.Thrust(0) / 1000:0} kN vacuum / {sea / 1000:0} kN at sea level, {en.MassFlow:0.0} kg/s (O/F 6); vacuum engine Isp {vac.Isp(0)} s but {vac.Thrust(VesselPart.SeaBar) / 1000:0} kN at sea level");
        // a first stage of 1 engine, 3 hydrogen + 1 oxygen tanks (O/F 6 by mass: 202 kg + 1,084 kg... the oxygen runs out first)
        double fuel = 3 * lh2.Capacity, ox = lox.Capacity, burn = Math.Min(fuel / en.FuelFlow, ox / en.OxidizerFlow);
        double dry = DEFS[Id("rocket_engine")].Mass + 3 * DEFS[Id("liquid_hydrogen_tank")].Mass + DEFS[Id("liquid_oxygen_tank")].Mass + DEFS[Id("command_pod")].Mass;
        double used = burn * en.MassFlow, dv = en.IspVac * VesselPart.G0 * Math.Log((dry + fuel + ox) / (dry + fuel + ox - used));
        Check(burn > 10 && burn < 60 && dv > 1000 && dv < 4000, $"a pod on 1 engine, 3 hydrogen tanks and 1 oxygen tank: burns {burn:0.0} s, {dv:0} m/s in vacuum (Tsiolkovsky)");
    }
}
