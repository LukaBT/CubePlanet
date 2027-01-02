# Demo worlds

In the game: SINGLEPLAYER, + NEW WORLD, READY-MADE. You play a copy; the ones here stay as they are. (By hand: copy a world's folder into
`%APPDATA%\CubePlanet\worlds\`.)

`list.json` has what the game says about each, and the command that makes it. `CubePlanet --makedemos demo_worlds [NAME ...]` makes them all
anew (no window, some 5 minutes): do it when a change should show in them. A new one: a line in the list, then that command.

| World | What it is | Made by |
|---|---|---|
| Space Program | five rockets on their pads, the works that make their parts and fuel, a station in orbit, one round the Moon, a base on it | `--demospaceport` |
| Vehicles | car, helicopters, jets, train, boat, submarine, carrier, Starship at a base in the sea | `--demovehicles` |
| Side Boosters | rockets with two and four boosters that fly home | `--demoboosters` |
| Re-entry | falling into the air as from the Moon, with a heat shield and without | `--demoreentry` |
| Earth to Ring Station | a Starship launches, docks, unloads and lands | `--demoearthlaunch` |
| Big Ring Station | a town in a turning ring | `--demobigstation` |
| Starship Landing | from an orbit back to the pad | `--demolanding` |
| Moon Flight | a Starship on Earth, a base on the Moon to fly to | `--demomoonbase` |
| Moon Base | that base, just landed | `--demomoonbase` |
| Builders | drones that build a house, rockets, a Starship and more out of chests, a scanner that saves a house | `--demobuilders` |
| Ore to Ingots | ten ores into one chest, every kind of ingot out | `--demoingots` |
| Steel Works | iron ore in, steel plates out | `--demosteel` |
| Nuclear Power | a nuclear power station, a small reactor, an RTG | `--demonuclear` |
| Farm | crops with and without water | `--demofarm` |

More about three of them:

## Big Ring Station

A ring station 90 km up that is a town and a ship: a ring of radius 200 m, 200 m wide and 40 m high inside, spinning at 2.1 rpm for 1 g
on its floor, on a bearing to a still part along its axis. You start on the main avenue, by a spoke's plaza.

- Inside the ring: a sky of sky panels with a sun strip, the avenue round the whole ring (street lights, benches, trees), a plaza with
  a fountain and a lift to the ceiling at every spoke, and four districts: the City (apartment towers with furnished flats, lifts,
  roof gardens, shops), the Farms (fields, orchards, a barn, greenhouses), the Village (houses, the water plant, heating, batteries, a
  workshop, a warehouse, a school) and the Lake park (a lake with a beach and a pier, woods, meadows, a playing field). Signs point the
  way.
- Up a spoke (the lift to the ceiling, then the ladder; the gravity fades toward the hub), through the hub and the bearing's passage
  into the still part: a node with chests, windows and the Command Pod, a habitat with beds, a 3 x 3 docking hatch at its end and two
  2 x 2 hatches for landers on its sides.
- Round the still part: a tank of 133,000 t of liquid hydrogen, 16 nuclear engines and 4 ion engines on its front, a solar deck on top
  that powers the ring through the spokes. Sit in the pod, stage (space) and throttle up: the whole station has 2,168 m/s.
- The way out: the airlock on the node's side. Right click its panel (or a hatch) to cycle it. The whole station is one room of air at 1 bar.

Made with `CubePlanet --demobigstation "Big Ring Station"`.

## Built by Hand

A base in the sea with fourteen vehicles, 14,545 blocks, every one put there by a player's click and each made a vessel at its seat. A board beside each says its keys.

- The **jet** stands at the start of its runway (900 m to the north), a **car**, two **helicopters**, a **lander** and a **capsule rocket** on pads beside it, a **hot air balloon** and an **airship**, already filled.
- The **booster rocket** (west): sit in it and press G. Its two boosters fly back and land on the two pads south of it.
- A **train** on its track at the west edge: drive the locomotive back into the wagon and they couple. **Motorboat**, **submarine** and **carrier** lie at the east quay.

Made with `CubePlanet --demobyhand "Built by Hand"`.

## Under the Ice

Europa, on level ice by one of its geysers, where the ice over the sea is thinnest: 127 m of it. You stand before three boards.

- **The lift**: a Heavy Drill Rig has dug through to the sea, and its shaft is a lift now. Stand in the car: Sneak goes down 128 m to the water, Jump up again.
- **The rig** beside it has just begun. Right click it: how deep it is, PARTS: FREE (no pipes needed), and, once it stops at the water, MAKE IT A LIFT.
- **The submarine** hangs in the sea 30 m under the shaft: swim down, right click its seat. N dives, H rises. The sea is 28 km deep; its hull holds 60 bar.

Made with `CubePlanet --demoice "Under the Ice"`.

## Earth to Ring Station

The same station (its town and drive) in orbit, now with a propellant depot at its docking hatch (a 791 t liquid oxygen tank and a
293 t liquid methane tank), and on a launch pad under its orbit a Starship-like tanker, 3,390 t at liftoff: a booster with 33 methane
engines and a ship with 3 methane engines and 3 vacuum engines on one 9 m hull, 123 m tall, the ship's nose cut flat for a 3 x 3 docking
hatch, four landing legs, and its tanks full (932 t of liquid oxygen, 243 t of liquid methane) to deliver. You start sitting in the
ship's pod.

- Press **G**: the launch autopilot waits for the launch window (about 5 minutes from the start; time warp with `.`, back with `,`),
  launches, drops the booster burnt dry at 35 km, steers the ship straight into an orbit that reaches the station's height just behind it, and
  comes round to its axis clear of the turning ring and docks at its axial hatch (down the tube through the station's tank): about 48 minutes of game time.
- Docked: F leaves the seat, the ladder goes up to the ship's hatch. Open it and the station's hatch (right click) and the ship's air
  joins the station's.
- Deliver the propellant: right click the Propellant Pump in the ship's bay, pick oxygen, then methane, and how much (the fuel lines run
  through the docking hatches to the depot's tanks; 2 t a second). 759 t of oxygen and 194 t of methane leave
  102 t and 28 t to fly home.
- Undock (U) and press **P**: the landing autopilot backs the ship away from the station, waits for the deorbit point (about half an
  hour), burns, falls tail first and lands on its pad on its legs. Flown headless, it touched down 0.4 m from the pad's middle at
  3.5 m/s with 450 m/s still in its tanks.
- G again during the flight gives you the controls back.

Made with `CubePlanet --demoearthlaunch "Earth to Ring Station"`; `--demosecs 4000` flies the whole trip without a window (launch,
dock, deliver, undock, land).

## Starship Landing

The Starship's ship alone in orbit 90 km up (its booster dropped), 200 t of propellant in its tanks and no cargo, about 840 km round the
planet from the launch pad it flew from; you sit in its pod. The pad (with its tower) is its home pad.

- Press **P**: the landing autopilot turns it tail first, waits for the deorbit point (about 9 minutes: time warp with `.`, back with
  `,`), burns 180 m/s, falls tail first, holds itself straight on its engines through the thick air, corrects its fall with short
  braking burns, puts its four landing legs out and lands on its 3 sea-level engines on the middle of the pad: about 16 minutes of
  game time. On its legs it stands still (right click a leg: in / out).
- P again gives you the controls back. The HUD shows what it is doing.
- It lands any ship with engines on the pad the last launch left from: after the Earth to Ring Station mission, undock (U) and press P
  (keep at least 150 t of propellant for the trip home).

Made with `CubePlanet --demolanding "Starship Landing"`; `--landsaved "Starship Landing"` loads it and flies the landing without a window.
