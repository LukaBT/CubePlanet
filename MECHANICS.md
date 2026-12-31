# The game's mechanics

What the game is made of, written down in one place, so that a new block is thought of with all worlds in mind and not only with Earth. Each system has its own file for the details (README.md, FLUIDS.md, VESSELS.md); this one says how they fit together, what every working block owes the player, and which blocks there are for what.

## 1. The ten things the game is about

| | What it is | One rule for all | Where |
|---|---|---|---|
| 1 | **Matter** | A block weighs what it is made of. What goes into a machine comes out of it, as things, gas or tailings. | `Items/Mass.cs`, `Energy/Industry.cs` |
| 2 | **Energy** | Watts and watt hours. A machine gets its share of what its cable carries; what it uses becomes heat where it stands. | `Energy/EnergyNet.cs` |
| 3 | **Rotation** | A shaft carries power. What turns takes a shaft or a cable. | `Energy/Mechanical.cs`, `Energy/Kinetics.cs` |
| 4 | **Fluids** | Gases and liquids are amounts of real substances at a pressure and temperature. They freeze, boil, leak. | `Energy/Gases.cs`, `Energy/GasRooms.cs`, FLUIDS.md |
| 5 | **Rooms** | A closed space holds its own air. A cabin, a tank and a balloon are the same thing with something else in it. | `Energy/GasRooms.cs` |
| 6 | **Heat** | Rooms, ground, air, star and space trade heat. | `Energy/GasRooms.cs`, `Energy/Climate.cs` |
| 7 | **Fire** | Needs oxygen: from the air, from the room (which runs out of it), or from a tank. Open flames spread over what burns, with the wind, not in the rain. | `Energy/Fire.cs`, `Worlds/Flames.cs` |
| 8 | **Life** | Crops need air, 0 to 46 C, light, and wet soil. What grows wild stands frost down to -30 C. | `Energy/Fire.cs` (`Plants`) |
| 9 | **Vessels** | Anything built that moves. A car, a ship and a rocket are one thing; what it can do comes from the blocks on it. | VESSELS.md |
| 10 | **Knowing why** | What does not work says what it lacks and what helps. | `Describe`, `Vessels/WhyNot.cs` |

## 2. What every working block owes

Before a block that does something is added or changed, these questions have an answer, and `MachineWorldsTest` tries them:

1. **No air, thin air, 90 bar, air of another gas.** Never "there is air" or "air has oxygen". Ask `Atmosphere.At`, `Fire.Can`, `Plants.Why`.
2. **Gravity from none to a lot.** Never 9.81. Ask `WaterMachines.G`, `VesselPhysics.GravityAt`. Where nothing weighs anything, say bar and not metres.
3. **Cold and heat, from -220 to 460 C.** Ask `GasRooms.OutsideT`. What gives heat off can't be colder than what is round it.
4. **Sunlight, near and far from a star.** Ask `Orrery.Strength`, `Plants.Sun`.
5. **On the ground, on a vessel, in a ring that turns.** The same block works in all three. A block that works only on a vessel has to have a reason that a player would accept.
6. **Supplies out of a tank.** What a machine takes out of its surroundings it also takes out of a tank, so that it can work where the surroundings have none of it.
7. **It says why.** One line on the HUD, in plain words, with what helps. Too little power is said for every machine by the network itself.
8. **It is in the guide.** A line in plain words on what it is for (`about`), so that one can look it up (H).
9. **There is no other block for it.** If there is one, that one gets a setting, or a bigger size.

## 3. Which blocks a game with these mechanics needs

Written without looking at what there was, then compared.

| For | Needed | There is | What was done |
|---|---|---|---|
| Making power | sun, wind, water, burning, nuclear, from tanks | solar panels, wind turbines, liquid turbine, coal generator, gas turbine, fuel cell, RTG, small reactor, power station reactor | The gas turbine worked only on vessels: now anywhere, out of methane tanks or its liquid pipes. Coal and gas burn with an oxygen tank where there is no oxygen. |
| Keeping and moving it | battery, cables, long lines, voltage steps | all of them | Kept. The five cables differ in how much they carry and lose. |
| Turning things | shaft, gearbox, motor, generator | all of them | Kept. |
| Moving liquids and gases | one pipe, one pump, a stronger one, a valve | liquid, gas, steam, large and two double pipes; three pumps | **One pipe** (two tubes; it finds out by itself what it carries, `Blocks/BlockKinds.cs`). A pump takes a cable or a shaft: the mechanical pump is gone. |
| Keeping propellant | one tank, a port for big ones | a tank each for hydrogen, oxygen, methane | **One propellant tank**, set to any of the four (argon is new). |
| Crushing | a small and a big one | millstone, jaw crusher | The millstone takes a cable or a shaft and is called **Small Crusher**; the jaw crusher is the **Crusher**. |
| Rolling metal | one mill | plate mill, rod mill | **Merged** into the **Rolling Mill**, with a button: plates or rods. |
| Smelting | coal, electric, big | furnace, electric furnace, smelter, and what refines | Kept. Fires burn with oxygen out of a gas or liquid tank. |
| Air to breathe | gas valve, heater, thermostat, radiator, hatches | all of them, and a second radiator for reactors | **One radiator** in two sizes: on a thermostat's cables it cools a room, on liquid pipes a reactor or a turbine. |
| Taking gases apart and together | electrolyzer, air separator, compressor, liquefier, sabatier | all, three in two sizes | Kept. |
| Docking | hatches in three sizes | those, and a docking port with no way through | The port is gone: a hatch does the same and one can go through it. |
| Growing food | soil, water, light, seeds | farmland, sprinkler, grow light, crops | Crops grew on the Moon in a vacuum, and in the dark. They follow the rule now and wait, unharmed, till they have what they need. Grass and leaves don't spread without air. |
| Starting with nothing | tools, a bench, an anvil, light | nothing: the machines were made of parts only they could make | The survival game mode: workbench, anvil, torch, three grades of pickaxe, axe and shovel; the furnace, the small crusher, the sawmill and the recipes that were there do the rest (README, Game modes). |
| Finding things | a creative window that is sorted | one list of 530 | 13 groups by what things are for. A new block finds its own group (`Items/ItemGroups.cs`). |

What is replaced is taken out: worlds made before lose those blocks. Worlds made by older rules (ground, stars, energy) don't open any more. A new kind of an old thing is a setting or a kind (`kind_of`), not a new item.

## 4. What was tried where

`CubePlanet --machineworlds [earth mars ...]` gives each machine all it needs, on the ground of each world and on a ship in orbit, and prints what it did. What it found, and what was done:

| Machine | Was | Is |
|---|---|---|
| Wheat | ripe everywhere, vacuum and darkness included | only with air, warmth, light |
| Furnace, coal generator, smelter | nothing without oxygen in the air, tank or no tank | work everywhere with an oxygen tank |
| Gas turbine | nothing on any ground | works on the ground of every world, and fills batteries |
| Small reactor | made as much in Venus's 460 C as in space's cold | makes what the difference in heat gives |
| Furnace | said nothing | says what it lacks |
| Electric furnace and others | slow on a weak cable, without a word | GETS ONLY 40% OF THE POWER IT WANTS |
| Pump in orbit | LIFT 1021110 OF 7142277 | PUSHES 0.8 BAR OF 6 |

## 5. A vessel that does not go

With somebody at its controls and the throttle open, a vessel that stands still says why after two seconds: engines off, out of fuel, no oxygen for jets, batteries empty, too heavy (with both numbers), wheels broken off or not on the ground, a step in the ground before its wheels, brakes on. Its throttle stays where it was put (it fell back to nothing half a second later, by the rule that lets a vessel at rest sleep). Space starts one that has no stages. FILL TANKS AND BATTERIES is on its SHIP page. A jet out of the VESSELS page is turned the way with the most level ground, and says so when that is too little.
