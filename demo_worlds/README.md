# Demo worlds

Copy a world's folder into `%APPDATA%\CubePlanet\worlds\` and pick it in the game's world list.

## Big Ring Station

A ring station 90 km up: a ring of radius 200 m, 150 m wide and 40 m high inside (20 % of its radius), spinning at 2.1 rpm for 1 g on
its floor, on a bearing to a still part along its axis. You start standing in the ring's hall.

- Up a spoke (ladders; the gravity fades toward the hub), through the hub and the bearing's passage into the still part: a node with
  chests and windows, a habitat with beds, and at its end a 3 x 3 docking hatch.
- The way out: the airlock on the node's side. Right click its panel (or a hatch) to cycle it: the inner hatch shuts, the chamber is
  vented, the outer hatch opens. Back in the same way.
- The whole station is one room of air at 1 bar.

Made with `CubePlanet --demobigstation "Big Ring Station"`.

## Earth to Ring Station

The same station in orbit, and on a launch pad under its orbit a finished hull rocket: 9 m across, 32 m tall, a nose cut flat for a
3 x 3 docking hatch, oxygen and methane tanks full (504 t), 8 methane engines, reaction wheels and RCS. You start sitting in its pod.

- Press **G**: the launch autopilot waits for the launch window (about 5 minutes from the start; time warp with `.`, back with `,`),
  launches, reaches a parking orbit, transfers up to the station and docks at its hatch: about 51 minutes of game time
  (under 5 minutes with time warp).
- Docked: F leaves the seat, the ladder goes up to the rocket's hatch. Open it and the station's hatch (right click) and float through
  into the station.
- G again during the flight gives you the controls back.

Made with `CubePlanet --demoearthlaunch "Earth to Ring Station"`.
