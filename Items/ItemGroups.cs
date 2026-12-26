namespace CubePlanet;

/// <summary>
/// The creative window's groups: what each thing is for (MECHANICS.md), worked out from what its block does, so that a new block finds its own place. Things that have been replaced (tag "retired") go on working where they stand and are not offered.
/// </summary>
public static class ItemGroups
{
    public static readonly string[] Names = { "ALL", "BUILD", "HOME", "NATURE", "POWER", "FLUIDS", "AIR", "MAKE", "PARTS", "FARM", "TOOLS", "SHIPS", "ENGINES", "DRIVE" };
    static List<ItemDefinition>[] lists; static int made;
    public static List<ItemDefinition> Offered(int group)
    {
        var all = GameAssets.ItemReg.All; if (lists == null || made != all.Count) { made = all.Count; lists = new List<ItemDefinition>[Names.Length]; for (int i = 0; i < lists.Length; i++) lists[i] = new(); foreach (var d in all) { if (d.HasTag("retired")) continue; lists[0].Add(d); lists[Array.IndexOf(Names, Of(d))].Add(d); } } return lists[Math.Clamp(group, 0, lists.Length - 1)];
    }
    static bool In(string s, string words) => Array.IndexOf(words.Split(' '), s) >= 0;
    /// <summary>What it is for.</summary>
    public static string Of(ItemDefinition d)
    {
        string n = d.IdName; int id = d.PlacesBlockId; if (d.HasTag("food") || n.EndsWith("_spawner") || n.EndsWith("_seeds") || n is "wheat" or "beetroot" or "wooden_hoe" or "raw_meat" or "raw_fish" or "hide" or "feather" or "grow_light") return "FARM"; if (n is "wire_spool") return "POWER"; if (n == "bucket") return "FLUIDS";
        if (id <= 0) return d.Behavior.Length > 0 || n is "arrow" or "detonator" or "multimeter" ? "TOOLS" : "PARTS"; var b = DEFS[id]; string h = b.Behavior; var v = b.Vessel;
        if (In(h, "farmland crop sprinkler")) return "FARM"; if (h == "charge") return "TOOLS";
        if (h == "connecting") return EnergyNet.IsCable(id) ? "POWER" : n.EndsWith("_pipe") ? n == "steam_pipe" ? "POWER" : "FLUIDS" : "BUILD";
        if (In(h, "wheel propeller rotor control_fin coupler pivot ballast_tank catapult balloon gas_turbine") || n is "wing" or "rail" or "arresting_wire" or "tail_hook" or "helm" or "wicker" or "light_panel" || n.StartsWith("envelope")) return n == "gas_turbine" ? "POWER" : "DRIVE";
        if (v?.Engine != null && !v.Engine.Rcs || v?.Tank != null || In(h, "nuclear_engine ion_engine propellant_pump fuelling_arm tank_port") || n == "shadow_shield") return "ENGINES";
        if (In(h, "command_pod cabin hull_frame ring_frame ring_bearing landing_leg parachute heat_shield") || v != null && (v.Engine != null || v.Decoupler || v.DockingPort || v.LaunchPad || v.WheelTorque > 0) || n is "hull_skin" or "hull_skin_thick" or "hull_skin_tiled" or "hull_window" or "hull_nose" or "hull_nose_thick" or "nose_cone" or "fin" or "slip_ring" or "heat_tiles" or "ladder" or "pipe_feedthrough" or "pressure_hull") return "SHIPS";
        if (In(h, "battery solar_panel wind_turbine coal_generator fuel_cell rtg small_reactor reactor reactor_fuel reactor_pump steam_turbine isotope_target transformer generator motor shaft gearbox turbine status_lamp charger cooling_tower cooling_intake radiator_panel spent_fuel melted_core") || n is "wire_connector" or "pylon" or "reactor_wall" or "control_rod" or "steam_generator" or "graphite") return "POWER";
        if (Blocks.LIQ[id] || In(h, "pump mechanical_pump pipe_valve gas_tank compressor liquefier electrolyzer air_separator sabatier spring drain") || n is "tank_wall" or "tank_window") return "FLUIDS";
        if (In(h, "heater radiator thermostat gas_room_valve hatch airlock") || n is "insulation" or "reinforced_glass") return "AIR";
        if (In(h, "smelting electric_furnace industry processor conveyor extractor container miner elevator elevator_car elevator_stop") || n is "guide_rail" || n.StartsWith("drill_")) return "MAKE";
        if (n.EndsWith("_plate") || n.EndsWith("_rod")) return "PARTS"; if (In(h, "lamp bed door sign") || Home(n)) return "HOME"; return Wild(b, n) ? "NATURE" : "BUILD";
    }
    static bool Home(string n) => In(n, "table chair kitchen_counter kitchen_sink stove fridge wardrobe bookshelf desk tv toilet bathtub bathroom_sink potted_plant bench trash_bin shop_shelf shop_counter vending_machine railing ceiling_light lamp_post street_light sun_strip sky_panel sea_lantern") || n.StartsWith("sofa_") || n.StartsWith("carpet_");
    static bool Wild(BlockDefinition b, string n) => b.Model is "cross" or "attached" || n.EndsWith("_ore") || n.EndsWith("_log") || n.EndsWith("_leaves") || n.EndsWith("grass") || n.EndsWith("_ice") || n.Contains("coral") || n.EndsWith("regolith") || In(n, "stone dirt sand gravel sandstone red_sand red_sandstone snow ice clay cactus pumpkin melon deepslate moss_block podzol basalt volcanic_ash magma_block obsidian oil_shale bauxite anorthosite chondrite carbon_stone sulphur sulphur_frost dry_ice tholin meteoric_iron nickel_iron tar silicon_carbide geyser_vent cobblestone mossy_cobblestone");
}
