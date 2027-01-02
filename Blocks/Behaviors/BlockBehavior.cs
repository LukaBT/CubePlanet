namespace CubePlanet;

/// <summary>
/// Game logic of a block, selected by name in the definition ("behavior": "door"). Adding content = a definition; a new class is only needed
/// when no existing behaviour fits. Multiblock placing / breaking and opening a block's UI (ui_id) are handled generically in BlockActions.
/// </summary>
public abstract class BlockBehavior
{
    /// <summary>After the block (all multiblock parts) was placed. p = the part that was placed by the player.</summary>
    public virtual void OnPlace(BlockPos p, int id) { }
    /// <summary>Before the block is removed (state = its state word).</summary>
    public virtual void OnBreak(BlockPos p, int id, int state) { }
    /// <summary>Right click. Return true when handled (nothing gets placed). Blocks with a ui_id open it when this returns false.</summary>
    public virtual bool OnUse(BlockPos p, int id, int state) => false;
    /// <summary>Does right-clicking do something (so holding a block does not place it here)?</summary>
    public virtual bool Usable => false;
    /// <summary>10 times per second for every block entity of this block.</summary>
    public virtual void OnTick(BlockEntity e, double dt) { }
    /// <summary>Ticked only every n-th machine step, with n steps' time (slow things in their thousands: a town's farmland and crops).</summary>
    public virtual int TickEvery => 1;
    /// <summary>A neighbouring cell changed (placed / broken by a player or another block).</summary>
    public virtual void OnNeighborChanged(BlockPos p, int id, BlockPos from) { }
    /// <summary>May the block be placed at 'at'? (seeds only on farmland). why = the message shown when not.</summary>
    public virtual bool CanPlaceAt(BlockPos at, int id, out string why) { why = null; return true; }
    /// <summary>Items the player gets when breaking it (crops: produce and seeds); null = nothing.</summary>
    public virtual IEnumerable<ItemStack> Harvest(BlockPos p, int id, int state) => null;
    /// <summary>Extra text for the HUD's TARGET line (machines: mode, flow, power, charge).</summary>
    public virtual string Describe(BlockEntity e) => "";
    /// <summary>Text for a "{block.key}" placeholder in the block's screen (labels, buttons); null = the entity's number "key".</summary>
    public virtual string UiText(BlockEntity e, string key) => null;
    /// <summary>The screen sets a value (a number box, a button "set:key=v" / "toggle:key" / "cycle:key:n").</summary>
    public virtual void UiSet(BlockEntity e, string key, double v) => e.SetNum(key, v);

    static readonly Dictionary<string, Func<BlockBehavior>> Known = new()
    {
        ["station"] = () => new StationBehavior(), ["torch"] = () => new TorchBehavior(),
        ["door"] = () => new DoorBehavior(), ["snow_layer"] = () => new SnowLayerBehavior(), ["fire"] = () => new FireBehavior(), ["scanner"] = () => new ScannerBehavior(), ["builder"] = () => new BuilderBehavior(),
        ["ring_frame"] = () => new RingFrameBehavior(),
        ["hull_frame"] = () => new HullFrameBehavior(),
        ["ring_bearing"] = () => new RingBearingBehavior(),
        ["tank_port"] = () => new TankPortBehavior(),
        ["propellant_pump"] = () => new PropellantPumpBehavior(),
        ["fuelling_arm"] = () => new FuellingArmBehavior(),
        ["landing_leg"] = () => new LandingLegBehavior(),
        ["parachute"] = () => new ParachuteBehavior(),
        ["heat_shield"] = () => new HeatShieldBehavior(),
        ["ion_engine"] = () => new IonEngineBehavior(),
        ["propeller"] = () => new PropellerBehavior(),
        ["wheel"] = () => new WheelBehavior(),
        ["rotor"] = () => new RotorBehavior(),
        ["coupler"] = () => new CouplerBehavior(), ["pivot"] = () => new PivotBehavior(), ["ballast_tank"] = () => new BallastBehavior(), ["balloon"] = () => new BalloonBehavior(), ["catapult"] = () => new CatapultBehavior(), ["charge"] = () => new ChargeBehavior(),
        ["gas_turbine"] = () => new GasTurbineBehavior(),
        ["control_fin"] = () => new ControlFinBehavior(),
        ["nuclear_engine"] = () => new NuclearEngineBehavior(),
        ["hatch"] = () => new HatchBehavior(),
        ["airlock"] = () => new AirlockBehavior(),
        ["bed"] = () => new BedBehavior(),
        ["container"] = () => new ContainerBehavior(),
        ["smelting"] = () => new SmeltingBehavior(),
        ["stairs"] = () => new StairsBehavior(),
        ["connecting"] = () => new ConnectingBehavior(),
        ["turbine"] = () => new TurbineBehavior(),
        ["pump"] = () => new PumpBehavior(),
        ["battery"] = () => new BatteryBehavior(),
        ["spring"] = () => new SpringBehavior(),
        ["drain"] = () => new DrainBehavior(),
        ["farmland"] = () => new FarmlandBehavior(),
        ["wind_turbine"] = () => new WindTurbineBehavior(),
        ["shaft"] = () => new ShaftBehavior(),
        ["generator"] = () => new GeneratorBehavior(),
        ["coal_generator"] = () => new CoalGeneratorBehavior(),
        ["transformer"] = () => new TransformerBehavior(),
        ["lamp"] = () => new LampBehavior(),
        ["heater"] = () => new HeaterBehavior(),
        ["thermostat"] = () => new ThermostatBehavior(),
        ["radiator"] = () => new RadiatorBehavior(),
        ["sign"] = () => new SignBehavior(),
        ["electric_furnace"] = () => new ElectricFurnaceBehavior(),
        ["motor"] = () => new MotorBehavior(),
        ["solar_panel"] = () => new SolarPanelBehavior(),
        ["gearbox"] = () => new GearboxBehavior(),
        ["processor"] = () => new ProcessorBehavior(),
        ["industry"] = () => new IndustryBehavior(),
        ["air_separator"] = () => new AirSeparatorBehavior(),
        ["liquefier"] = () => new LiquefierBehavior(),
        ["sabatier"] = () => new SabatierBehavior(),
        ["compressor"] = () => new CompressorBehavior(),
        ["gas_room_valve"] = () => new GasRoomValveBehavior(),
        ["pipe_valve"] = () => new PipeValveBehavior(),
        ["miner"] = () => new DrillRigBehavior(),
        ["electrolyzer"] = () => new ElectrolyzerBehavior(),
        ["hydrogen_tank"] = () => new GasTankBehavior(),
        ["gas_tank"] = () => new GasTankBehavior(),
        ["fuel_cell"] = () => new FuelCellBehavior(),
        ["charger"] = () => new ChargerBehavior(),
        ["sprinkler"] = () => new SprinklerBehavior(),
        ["elevator"] = () => new ElevatorBehavior(),
        ["elevator_stop"] = () => new ElevatorStopBehavior(),
        ["elevator_car"] = () => new ElevatorCarBehavior(),
        ["extractor"] = () => new ExtractorBehavior(),
        ["conveyor"] = () => new ConveyorBehavior(),
        ["status_lamp"] = () => new StatusLampBehavior(),
        ["crop"] = () => new CropBehavior(),
        ["command_pod"] = () => new CommandPodBehavior(), ["cabin"] = () => new CabinBehavior(),
        ["reactor"] = () => new ReactorBehavior(),
        ["reactor_fuel"] = () => new ReactorFuelBehavior(),
        ["reactor_pump"] = () => new ReactorPumpBehavior(),
        ["isotope_target"] = () => new IsotopeTargetBehavior(),
        ["spent_fuel"] = () => new RadiantBlockBehavior(1e9, "SPENT FUEL"),
        ["melted_core"] = () => new RadiantBlockBehavior(2e10, "MELTED CORE"),
        ["steam_turbine"] = () => new SteamTurbineBehavior(),
        ["cooling_intake"] = () => new CoolingIntakeBehavior(),
        ["cooling_tower"] = () => new CoolingTowerBehavior(),
        ["small_reactor"] = () => new SmallReactorBehavior(),
        ["rtg"] = () => new RtgBehavior(),
    };
    public static BlockBehavior Create(string name, string owner) =>
        Known.TryGetValue(name, out var f) ? f() : throw new InvalidDataException($"{owner}: unknown behavior '{name}' (known: {string.Join(", ", Known.Keys)})");
}
