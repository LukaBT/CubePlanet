# Fluids: tanks, rooms, gases and liquids (design)

One rule for everything that holds a gas or a liquid:

> A container is described by what it withstands (the pressure difference it holds, whether it is insulated), never by what it holds.
> What it holds, and in which phase, comes from physics.

Before this plan there were four separate ways to store fluids, each tied to its contents: liquid tanks (tank walls, windows and a liquid
tank valve: a liquid plus an air cushion), big gas tanks (the same walls with a gas tank valve: one gas; also a habitat or vacuum chamber, but
only a tank-walled box up to 12 x 12 x 12), the Gas Tank (30 bar) and High-Pressure Gas Tank (200 bar) blocks (one gas), and the rockets'
Liquid Hydrogen / Liquid Oxygen Tanks (a fixed propellant, placed full, never refilled). Vessel cabins (VESSELS.md section 7) would have
been a fifth.

## 1. What is inside: one contents model

Every store (a tank block, a room, later a vessel cabin) holds the same kind of contents (Energy/Fluids.cs):

* mol of each substance, in the gas and in the liquid phase: hydrogen, oxygen, nitrogen, argon, carbon dioxide (water later). Air is a
  real mixture (78.08 % N2, 20.95 % O2, 0.93 % Ar), Mars-like air 95.3 % CO2, 2.7 % N2, 2 % Ar, Venus-like 96.5 % CO2, 3.5 % N2.
* a temperature and the store's volume. Pressure: the gas (ideal) in the space the liquid leaves.
* gas or liquid from one rule: each substance has a critical point (above its critical temperature it can only be a gas, whatever the
  pressure) and a vapour pressure curve below it (through its normal boiling point, or the triple point for CO2, and the critical point:
  ln p = A - B / T). What would be above the vapour pressure condenses. CO2 turns liquid at ~57 bar at 20 C in a pressure tank (real:
  57.3); oxygen, nitrogen and hydrogen never do at room temperature, they need cooling.
* pipes and machines still deal in one gas at a time, by its label: a store's label is the substance that makes up 95 % or more of it,
  else "air" when it is air, else "mixed gas". A pipe carrying air carries the mixture as it is.

Later (step 4): heat leaking in through the walls (U A (T outside - T)), latent heat; cryogenic liquids sit at their boiling point and
boil off; the safety valve vents what goes over the rating.

## 2. Containers differ only by rating

| Block (1 m3) | Holds | Notes | For |
|---|---|---|---|
| Tank | 30 bar | steel, not insulated | water, fuels, low-pressure gas |
| High-Pressure Tank | 200 bar | heavy | gas kept for a long time |
| Cryogenic Tank (step 4) | ~5 bar | insulated, light | LOX, LH2, liquid nitrogen |

1 m3 holds ~15 kg of hydrogen at 200 bar but 71 kg as liquid; ~270 kg of oxygen at 200 bar but 1141 kg as LOX. Rockets want liquid, but
liquid boils off while it waits; compressed gas keeps.

## 3. Rooms (step 2)

Any sealed space of air cells closed by airtight blocks (one flood fill, on the planet and in vessels) is a room holding contents. Every
block gets a pressure rating (ordinary solid blocks ~1-2 bar, glass ~0.3, Tank Wall / Tank Window 20+); a room holds what its weakest wall
holds, beyond that the block blows out and the gas leaks through the hole over seconds. A big tank (tank walls, may hold a liquid pool), a
habitat (1 bar of air), a vacuum chamber and a Mars chamber are the same thing with different contents. Replaces the big gas tank's box
rule and the liquid tank; Atmosphere.At already answers machines, fire and plants from a room.

## 4. One Valve (step 2)

Valve replaces the Liquid Tank Valve and the Gas Tank Valve: in a room's wall it connects pipes to the room (a liquid pipe draws from the
bottom, a gas pipe from the top). Into a habitat it is a regulator: target total pressure and oxygen partial pressure; it adds O2 when
oxygen is low and N2 when the total is low. A compressor behind a valve pumps a room down.

## 5. Machines, one job each

Electrolyzer (water -> H2 + O2), Air Separation Unit (air -> O2, N2), Compressor (higher pressure), Liquefier (step 4: gas -> liquid into
a cryogenic tank; ~0.3 kWh per kg of O2, ~10 kWh per kg of H2), later heaters / coolers and CO2 scrubbers.

## 6. Rockets (step 4)

Engines take propellant from any tank of their stage holding it; the launch pad gets a fuel port that fills a standing rocket's tanks.
Cold-gas RCS from compressed nitrogen and cabin air from the same stores come with it.

## Order of work

1. The contents model: substances, mixtures, gas / liquid, temperature in every gas store; air as a mixture, nitrogen and argon; the
   renames (Tank Wall, Tank Window, Tank, High-Pressure Tank) and old saves. **Done (2026-12-04)**: Energy/Fluids.cs; every gas store
   (tank blocks, big gas tanks) holds Contents; the air separator keeps nitrogen in tanks set to it; the liquid (water) tank, the valves
   and the rocket tanks are unchanged until steps 2 and 4. Stores stay at 20 C until step 4 gives them heat.
2. Rooms by flood fill, ratings, blowouts and leaks, one Valve; the liquid tank becomes a room with a liquid in it. **Done
   (2026-12-04)**: the Gas Tank Valve and the Liquid Tank Valve are the Valve; any closed space behind it is a room (flood fill up to
   20,000 cells, a piece a step); ratings 20 / 1.5 / 0.3 bar (tank blocks / other airtight / glass, windows, doors) on the walls with
   something open behind them; blowouts (past 5 % over the rating; up to that the valve relieves it), choked-flow leaks through holes,
   a hole plugged closes the room again. A room holds a liquid pool (water, in 125 l units) at the bottom, filled layer by layer; the
   gas has the space it leaves; the pool's head counts against the walls under it; liquid poured in is taken in, a burst spills it.
   Right click: sealed (any gas) / vented / sealed for one gas. Old saves: liquid tanks and big gas tanks become rooms. Still to do:
   rooms inside vessels; the pool is a world liquid (water) while Contents holds substances, so liquid oxygen and the like come
   together with it in step 4.
3. The Valve regulator, breathing; a habitat demo on a planet without air. **Regulator and breathing done (2026-12-04)** with the
   station work (VESSELS.md section 14 step 4c): Energy/Regulator.cs, Physics/Breathing.cs. The habitat demo is the space station.
4. Heat and boil-off, the Liquefier, the Cryogenic Tank; rocket tanks become cryogenic tanks filled from the pad.
5. Later: room heating and cooling, CO2 scrubbers, suits.
