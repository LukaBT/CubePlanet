# Vessels: design (rockets first; later planes, ships, submarines, trains)

A **vessel** is a set of blocks cut out of the planet grid that moves as one rigid body with its own small Cartesian block grid.
Nothing here is built yet: this is the plan to agree on first. Open questions for the user are at the end.

---

## 1. What the planet gives us already (and what it forces)

* **The planet grid is curved.** Above the core, blocks live in bands on a cube-sphere: each cell is a wedge, about 0.8-1.6 m wide
  depending on height and band (at R = 1200 near the surface ~1.2 m), 1 m tall. Only the core is Cartesian. A vessel tilts and rotates,
  so it can't stay in that grid: it gets its **own grid of true 1 m cubes** (Mass.cs already says "a block is 1 m^3", so masses stay right).
  Consequence: a rocket gets a little narrower (up to ~20%) at the moment it becomes a vessel. Hiding that pop: a short fade/flash at launch.
* **Mass**: every block and item already has `mass` (Items/Mass.cs). Vessel mass = blocks + their contents (tank gas, chest items).
* **Gravity**: g(r) = 9.81 x GravK(r) = 9.81 (R / r)^2 above the surface: exactly a point mass, mu = 9.81 R^2. So Kepler orbits are exact.
* **Air**: Atmosphere.Outside(r).Density already gives kg/m^3 by height. (But see question 2: the sky is thin compared to the scale height.)
* **Gases**: hydrogen / oxygen / liquid oxygen, gas tanks with pV = nRT, gas rooms. Rocket propellant reuses them.
* **Precedents**: the core is already a second grid kind next to the bands (BlockPos.Core); elevator cars are already moving solid
  geometry hooked into Collision.SolidAt and drawn by MovingParts; GasRooms already tracks a sealed room's gas.

## 2. Data: the vessel grid

```
Vessel
  Id, Name, State (Landed / Flying / OnRails / Docked-into-another)
  Grid: Dictionary<(cx,cy,cz), VesselChunk>   sparse 16^3 chunks
        VesselChunk = ushort[4096] ids + state words + block entities (same layout and serialisation as world chunks)
  Pose: Pos (double V3, planet-centred, of grid cell 0,0,0), Rot (double quaternion)
  Vel, AngVel (world frame)
  Mass, CoM (local), Inertia tensor (local)   kept as running sums: m, sum m r, sum m r r^T -> O(1) per block change or fuel burnt
  Aero: per face direction (6) the exposed area and its centre of pressure (recomputed when blocks change)
  Shell: outer surface sample points for collision (recomputed when blocks change)
  Cabins: list of sealed air spaces (section 7)
  Orbit (when OnRails): state vector at epoch (r0, v0, t0) + derived elements
  Parts: index of engines, tanks, decouplers, docking ports, command blocks, reaction wheels (found when blocks change)
```

* **Why chunks, why 16.** The options were:
  * one dense array over the bounding box: simplest and fastest for one rocket, but it must be re-allocated whenever something is built
    outside the box, and docking long arms at right angles makes a mostly empty box (a 200 x 200 x 10 L-shaped station = 400,000 cells
    for a few thousand blocks);
  * a dictionary of single blocks: no wasted space, but slow for meshing and flood fills, and each block costs ~40 bytes instead of 2;
  * sparse chunks: small vessels touch a few chunks, huge stations / ships only allocate where blocks are, an edit re-meshes only its chunk,
    and saving / state words / block entities reuse the world chunk code.
  16 rather than 32: a 3 x 3 x 30 rocket in 32^3 chunks is 2 chunks x 32,768 cells (99% air) and every edit re-meshes 32,768 cells;
  in 16^3 it is 2-4 chunks of 4,096 cells. 8^3 would make the per-chunk overhead and the chunk-border handling dominate.
* **BlockPos gets a third kind**: vessel id + local x, y, z (today: band cell or core cell). Then `Id`, `State`, `TryOffset`, block entities
  and behaviours work inside a vessel unchanged: a chest, a tank, later a generator inside a rocket. 323 uses of BlockPos: phase 1 only
  makes the read/write paths vessel-aware; machine behaviours are checked one by one later.
* **Saving**: a new folder in the world, `<world>/vessels/`: `vessels.json` (id, name, state, pose, velocities, orbit + epoch, cabin gas, docking history, stages) and one
  `vessels/v.<id>.bin` per vessel (its chunks, deflate, the RegionFile chunk format). The world clock must be saved exactly (orbits are
  functions of time).
* Vessels are never "terrain" again. A landed rocket stays a vessel lying on the ground (like KSP). An explicit "weld into the world"
  could come later, only when it sits within a few degrees of the local grid.

## 3. Making a vessel (assembly)

To the game the rocket and the ground are both just blocks, and blocks that touch are connected. The **launch pad** gives the rule:

1. Build a floor of **launch pad** blocks (any shape, at least under the rocket) and build the rocket on top of it. Launch clamps (pad blocks
   that stand up and hold the rocket's side) count as pad too.
2. Place a **command block** (pod / control seat) in the rocket and use it: "Assemble".
3. Flood fill from the command block through face-connected non-air blocks, in the planet grid. The fill never enters a pad block, and never
   goes to a cell at or below the pad's top layer (local y <= pad y): everything below the pad surface is the world, whatever it is.
4. Everything else it reaches is rocket, any block type. So a ladder or tower beside the rocket that touches it is pulled in too, and
   through it the fill may reach the terrain beside the pad.
5. Refused, with the place highlighted ("this ladder touches the rocket"), when the fill reaches a block no player placed (not in
   World.edits: generated terrain), more than a size cap (e.g. 20,000 blocks), or when the rocket does not stand on a pad block at all.
   Fix: leave a 1-block gap, or make that block a pad / clamp.
6. Before confirming, the whole set is outlined with its block count, mass and centre of mass, so a mistake is seen before anything moves.
7. The local frame = the planet grid's axes at the command block (GridAx u, v and radial up), so block facings (engines, stairs,
   decouplers) map 1:1.
8. Blocks, states and block entities move from the world into the vessel grid; the world cells become air. Each cell keeps its integer
   (x, y, z) in the planet grid, so the shape is the same block for block, only reshaped: curved wedges become exact 1 m cubes.
9. One band and one cube face only: a build across a band boundary (columns don't line up there: 1 below = 2 above) or a face seam is
   refused. At R = 1200 the surface band runs from 768 to 1536, so only very tall towers ever hit this.

## 4. Flight physics (rigid body)

Fixed step 50 Hz (substeps under high thrust or near contact), double precision, planet-centred frame that lies still in the ground (it turns with the planet: section 67; in older worlds
the planet does not spin and the sun moves). Forces each step:

* **Gravity**: m g(r) toward the centre at the CoM (no torque).
* **Thrust**: each active engine pushes along its facing at its block position -> force + torque (off-centre engines make it turn; that is the
  point). Engine keys: thrust and Isp at sea level and in vacuum (interpolated by outside pressure), propellant mix (e.g. H2 + O2, mass ratio),
  gimbal angle, throttle. Mass flow = F / (Isp g0), taken from tanks it can reach (same stage: connected without crossing a decoupler).
  Fuel burnt changes Mass / CoM / Inertia (running sums).
* **Drag** (flat-plate / Newtonian per face): for each of the 6 local face directions, the exposed area A_n (faces with no vessel block
  further out along that line: the silhouette from that side) and its centre of pressure. With air velocity v (vessel velocity; later minus
  wind), for each n facing the flow: F = -1/2 rho |v|^2 Cd A_n (n . v_hat) v_hat at that centre of pressure, plus a small skin-friction term
  on faces parallel to the flow. O(6) per step. Torque comes out for free, so fins behind the CoM stabilise and a nose-heavy rocket flies
  straight: real aerodynamic stability without special cases. Nose cone / slope blocks have a lower `drag_cd`.
* **Steering**: reaction wheels (torque, electric), engine gimbal, later RCS thrusters (small engines, same code). An SAS in the command block
  holds attitude (PD controller on angular velocity / heading).
* **Contacts**: shell sample points (corners / face centres of exposed faces, in the world frame) tested against Collision.SolidAt (the
  curved terrain) -> impulse along the terrain normal + friction, at the point (gives torque: a rocket tips over). Impact speed above a
  block's `crash_speed` destroys it (-> may split, section 5). A vessel resting with tiny velocities is put to sleep.
* Entities and the player collide with vessels the way they collide with elevator cars (a SolidAt hook that tests the point in each nearby
  vessel's local frame).

## 5. Splitting: decouplers, broken blocks

One routine for every case where blocks leave a vessel (decoupler fired, block broken, block destroyed in a crash):

1. Remove the block(s) (a decoupler goes with one chosen side, or is used up).
2. Flood fill the vessel grid from one remaining block; if not everything is reached, each connected component becomes its own vessel.
3. Each new vessel keeps the pose, and gets v_i = v + omega x (CoM_i - CoM) and the same omega (momentum and angular momentum are conserved
   automatically). A decoupler adds a small separation impulse, equal and opposite on both parts.
4. Stages: the command block holds an ordered list of actions (engines on, decouplers fire); Space fires the next stage.

## 6. Orbits "on rails" (Kepler), and switching

While a vessel is not thrusting, above the atmosphere (r > R + AT), not touching anything and no other vessel near, it goes **on rails**:

* Store the state vector at an epoch (r0, v0, t0) and the derived elements (a, e, i, argument of periapsis, ascending node, mean anomaly at
  epoch). Position at any time t = Kepler(t): solve Kepler's equation by Newton iteration (universal variables, so ellipses, parabolas and
  escape hyperbolas all work with one code path). Nothing is integrated, nothing drifts, time warp is free and exact, an orbit costs
  nothing when unloaded.
* When the time when the path enters the atmosphere (r = R + AT) or hits the surface can be solved in advance from the elements, the
  vessel wakes up exactly then.
* **Thrust or any force** -> leave rails: the current state vector from the elements becomes the physics state; the 50 Hz integrator takes
  over; when the burn ends (and the other conditions hold) the new elements are computed once from (r, v) at that moment. So the elements
  change only when something acts on the vessel, never each frame.
* The game shows the predicted path, apoapsis / periapsis, period, and later manoeuvre nodes, all straight from the elements.
* Rotation on rails: keep omega and integrate it analytically (torque-free); or simpler, stop spinning on rails like KSP.

Self-check targets: after one period the position returns within 1e-6 m; physics -> rails -> physics gives no jump; a vacuum ballistic shot
matches the closed formula; a vertical climb matches Tsiolkovsky's dv = Isp g0 ln(m0 / m1) when gravity and drag are subtracted; a falling
block reaches the analytic terminal velocity.

## 7. Cabins: air inside

* Each block definition gets `airtight` (default: true for full solid cubes, false for chests, fences, leaves, plants, open doors,
  anything with holes); shaped blocks can give a per-face mask (a slab is sealed on its flat face). A hatch is airtight when closed.
* Flood fill over the vessel's bounding box + 1: start from the outside, walk through air cells and non-airtight blocks. Everything reached is
  outside. Every air cell not reached belongs to a sealed **cabin**; each connected group is one cabin (volume = its cells; a non-airtight
  block inside a cabin counts as part of it).
* Each cabin is a gas store like GasRoom (gas, mol, T, pV = nRT): Atmosphere.At answers with the cabin's air for the player and machines
  inside. A cabin made on the ground holds the outside air it enclosed.
* A block change only re-runs the fill when it touches a cabin or opens one to the outside. A new hole = the cabin is no longer sealed:
  the gas leaks out through the hole as choked orifice flow (seconds, not instant), then the cabin is gone until sealed again.
* The same code later does submarine and ship hulls (water instead of air floods in) and could replace GasRooms' cuboid-only rule on the
  planet (any sealed room becomes a habitat).

## 8. Docking

Docking port blocks (a facing, a ring). Two ports of different vessels dock when all hold for ~0.5 s:

* distance between port faces < 0.3 m and sideways offset < 0.2 m;
* facings opposite within 5 degrees;
* roll about the port axis within 5 degrees of a multiple of 90 (needed so the two grids line up: the merged grid has to be one of the
  24 cube rotations of the other);
* relative velocity < 0.3 m/s, relative angular velocity < 2 degrees/s.

Then: compute the integer transform (one of the 24 rotations + integer offset) that puts vessel B's grid into A's; check every B block lands
on an empty A cell (else refuse: "the vessels would overlap"); snap B onto A (the small correction), copy B's blocks into A. New velocity
= total momentum / total mass; new omega = I_new^-1 x total angular momentum about the new CoM. Cabins are re-filled (two cabins joined
through open hatches become one; their gases mix). Remember the pair of ports, so "Undock" is a split at that port (section 5) with a small push.

## 9. Rendering

* Each vessel chunk is meshed in its local Cartesian frame with the existing mesher's Cartesian path (the core already uses one) and drawn
  with a model matrix (rotation + position relative to the camera; the renderer is camera-relative already). Re-mesh only on block change.
* Lighting: sky light from above in local space is wrong when the rocket tilts; first version uses full sky light outside, dark inside
  sealed cabins, block lights as usual. Shadow pass includes vessels.
* Engine flames (animated quads scaled by throttle), later re-entry glow.

## 10. The player

* Phase one: the player **sits** in the command block (camera follows the vessel, keys steer, Space stages, X cuts throttle). Leaving
  the seat on the ground is fine; in flight it means walking / floating in space (EVA), which needs the next point.
* Later (needed for ships, trains and big stations): **walking on a moving vessel**: when the player stands on or is inside a vessel,
  their position is kept in that vessel's local frame and their physics runs there, with gravity rotated into it plus the vessel's
  acceleration (so in orbit everything inside floats, under thrust you are pressed to the floor).
* Building onto a vessel: block ray cast in the vessel's local frame; placing / breaking goes through the vessel-kind BlockPos.

## 11. Unloaded and far vessels

* On rails: always correct, loaded or not.
* Landed / sleeping: frozen while its chunks are unloaded (like entities).
* In the air when the player leaves: simulate as a point mass with drag until it lands at the terrain height (Terrain() gives the ground
  without loading chunks) and freeze it there (KSP deletes them instead).

## 12. Later vehicles on the same core

* **Planes**: wing / control-surface blocks with an airfoil lift model (CL = 2 pi alpha up to stall, then drop), propellers / jets as
  engines that take air (oxygen from the atmosphere: none on a vacuum planet).
* **Ships / submarines**: buoyancy: for each block below the water surface (world water cells / sea level), rho_water g V at its centre:
  righting torque for free; ballast tanks change mass; hull flooding = the cabin fill with water.
* **Trains**: wheel blocks constrained to rail blocks (kinematic along the track), couplers = docking ports.

## 13. Order of work (each phase ends with self-tests and a demo world)

0. Block keys: `airtight`, `drag_cd`, `crash_speed`, `engine{}`, `fuel_tank{}`, `decoupler`, `docking_port`, `command`, `reaction_wheel`;
   first part blocks (pod, H2/O2 tanks, engine, decoupler, nose cone, fin, launch clamp) with real masses. Each key is set on every
   existing block by a content script (e.g. airtight: stone, planks, glass, metal true; chest, fence, leaves, plants, machines with vents
   false), gets a field in the AssetEditor block form, a line in README's definition key list, and a self-test that every block has it.
   **Done (2026-12-04)**: Vessels/VesselPart.cs reads the keys; 12 part blocks (pod, hydrogen and oxygen tanks, sea-level and vacuum
   H2/O2 engines, decoupler, nose cone, fin, launch pad, launch clamp, docking port, reaction wheel) with items and assembler recipes;
   the table is in README (Rocket parts).
   **Phase 1 done (2026-12-04)**: Vessels/ (Vessel, VesselAssembly, VesselMesh, VesselSave, CommandPodBehavior). Assembly is two passes:
   the first finds the pad cells the rocket stands on (reached by a step down), the second takes everything above their top. Drawing is a
   per-vessel quad list in local coordinates, moved to the vessel's frame each frame in the moving-parts batch (one batch origin per vessel);
   collision goes through Collision.SolidAt like elevator cars. Blocks with behaviours that keep planet-cell registries (machines, pipes,
   cables, tanks' rooms) are refused for now. A vessel that has not moved can be put back into the ground.
   **Phase 2 done (2026-12-04)**: Vessels/VesselPhysics.cs (rigid body: semi-implicit Euler in 0.02 s steps, gravity, engines draining
   the tanks of their own segment with Isp falling with pressure, flat-plate drag per face direction at its centre of pressure plus a
   damping term from the drag spread along the vessel, reaction wheel / gimbal steering with SAS, ground contacts at the shell corners
   with friction, crash breaks, sleeping), VesselSplit.cs (flood fill split, momentum and angular momentum kept, decoupler impulse at
   its face; staging), Pilot.cs (seat, keys, chase camera, HUD). Tanks are placed full until fueling exists.
   **Phase 5 docking done early (2026-12-04)**, without rails or cabins: Vessels/VesselDocking.cs (section 8 as written; B's momentum
   is counted at its snapped place, else a few cm of snap at orbital speed reads as a fast spin), RCS thruster block (engine key
   "rcs"), docking autopilot (Y), Diagnostics/DemoOrbit.cs. Orbits are integrated by the 50 Hz physics (semi-implicit Euler keeps them
   closed well enough for now); rails (phase 3) are still to do. Walking on moving vessels / vessel-vessel collision: not yet.
   **Leaving the seat in flight (2026-12-04)**: the player keeps the seat spot's velocity and flies freely (PlayerPhysics.SpaceTick:
   VesselPhysics.GravityAt / DensityAt, the same steps, run after the vessels), a small suit push, bumping into a vessel matches its
   velocity there; hitting the ground ends it. A first step of section 10's EVA (no walking in a moving vessel's frame yet).
   **Phase 3 rails, first part (2026-12-04)**: Vessels/Kepler.cs (universal variables, Stumpff functions). Unlike section 6 as written,
   a vessel does not leave rails to burn: every step above R + HMAX + 64 (+ its size) its centre of mass is propagated from the orbit's
   epoch, and all forces but gravity are a velocity change that starts a new epoch (so docking with RCS in orbit works on rails too).
   Any other change of state (contacts, docking, editing, loading) is noticed as a state other than the last one handed out, and also
   starts a new epoch; nothing needs saving. Coasting vessels take one step per frame (time warp). Player free flight likewise.
   Still to do: path display, waking up at the atmosphere / the ground in advance, far / unloaded vessels (section 11).
1. Vessel grid + assembly + save / load + drawing; it just stands where it was built. Tests: round trip, mass / CoM / inertia vs hand sums.
2. Rigid-body flight: gravity, thrust, fuel, drag, ground contact, seated player, staging / splitting. Tests: Tsiolkovsky, terminal
   velocity, ballistic range, split conserves momentum.
3. Rails: Kepler orbits, path display, time warp, rails <-> physics. Tests: period closure, no jump on switch.
4. Cabins and air (airtightness, leaks).
5. Docking.
6. Walking / building on moving vessels, vessel-vessel collision, crash damage.
7. Planes, ships / submarines, trains.

Own physics code rather than a library (BepuPhysics2): our hard parts are voxel contacts against the curved planet grid and double
precision at planet scale, which a library would not give us anyway; the rigid body itself is small.

---

## Decisions (2026-12-03)

1. **Real engines**, real physics: real thrust and Isp. Small planets make orbits cheap; big planets are the hard mode.
2. **Air from the planet** (done, Worlds/PlanetBody.cs + Energy/Atmosphere.cs): Earth's density x the factor for 9.81 m/s^2, 1 atm at the
   surface, the real barometric formula with 1 / r^2 gravity, and a top: where the real air falls to 0.00001 of the surface (Earth's
   radius: 100 km), or on small planets, which never get that thin, a game height (0.22 R or above the clouds) with the air brought
   smoothly down to the same 0.00001 above 40% of it. Above the top: nothing. The sky is drawn from the same air.

   | radius | air top | at 70% of the top | orbit speed just above the top |
   |---|---|---|---|
   | 1,200 | 352 m (game) | 0.056 bar | 95 m/s |
   | 30,000 | 6.6 km (game) | 0.042 bar | 491 m/s |
   | 600,000 (Kerbin's size and gravity) | 118 km (real) | 0.0002 bar | 2.2 km/s |
   | 6,371,000 (Earth) | 100 km (real) | 0.0003 bar | 7.8 km/s |

   **Default world: radius 300,000** (2026-12-04): 1,885 km around, real air up to 26 km, the air top at 66 km, 1.55 km/s orbits
   (about 2.2 km/s to orbit with losses). Smaller worlds are the easy mode, 600,000 (Kerbin-like) the hard one. Surface gravity stays
   9.81 m/s^2 (a gravity world setting would be the other way to faster orbits on smaller planets).
3. **1 x 1 x 1 cubes**: at assembly every block becomes an exact 1 m cube (the rocket jumps to that shape).
4. **Time warp** (done, Worlds/TimeWarp.cs): one world clock for everything; vessels will warp with it (on rails at any warp).

---

## 14. The space station (decided 2026-12-04)

A big station in orbit, in a new radius-300,000 world (orbit ~90 km up, 20 km above the air, 1.5 km/s, 27 min a lap), where people
can live: panels, water, air, rooms, farms. The user chose to make every system work on a vessel first and build the station after.

**Size** (ISS-like, ~5,000 blocks, ~2,000 m^3 under pressure, crew of ~6):

```
  [solar wing]             [solar wing]
  ============ TRUSS 120 m ============
  [solar wing]      |      [solar wing]
                    |
  HAB --- NODE --- LIFE SUPPORT --- LAB
           |          FARM 1  FARM 2        (docking ports on the node)
```

* Modules 7 x 7 x 20 m (5 x 5 inside): habitat (6 beds, galley, chests), two farms (~360 m^2 of crops under grow lights: ~6 people),
  life support (a water tank room ~20 m^3, oxygen and nitrogen tanks, electrolyzer), lab / workshop. 1 bar of air.
* Power: 4 wings of 6 large solar panels (~14.7 MW in sun: x1.36 without air), batteries for the half of each orbit in shadow.

**Order of work** (each ends with self-tests):

1. Vessel cells are block positions: BlockPos gets a vessel kind (vessel id + local x, y, z), so Id, State, Set, TryOffset, Key, Center
   and Axes work in a vessel; its block entities sit in the same table as the planet's and tick the same way. Machines, cables, pipes and
   tanks are allowed on vessels one kind at a time, each with a self-test (a solar panel is lit by the sun as the vessel faces it).
   **Done for electric machines (2026-12-04)**: BlockPos.V (vessel cells have Core set too, so band-only code skips them); a listed
   vessel's block entities are in BlockStates.entities under their vessel cell keys (Vessels.Add / Remove keep that; Vessel.Set, Attach
   and SetKeep move them with their cells); cables, batteries, solar panels (planet shadow, own blocks, no sky light), lamps (no world
   light yet), electric furnaces and chargers may be on vessels. Pipes, tanks, gas and water machines next.
2. Walking / floating inside a vessel (section 10): the player kept in the vessel's frame; in orbit everything floats (push off walls,
   a suit push), under thrust or on the ground you stand on its floor. **Done (2026-12-04)**: Physics/Riding.cs. P.ride / lp / lv:
   feet and velocity in the vessel's grid; felt gravity = gravity at the player - gravity at the centre of mass - the vessel's other
   acceleration (its velocity change less the gravity it fell in, trapezoid, so time warp on rails gives no false weight); the player
   stands on the local axis face it presses them toward, floats below 0.3 m/s^2; box collisions against its cells (and the ground when
   low); the camera turned by the vessel's turn each frame. Leaving the seat boards; free flight within 1 m and under 3 m/s boards; 3 m
   out of the bounds unboards. Not yet: spin (centrifugal / Coriolis: the player turns with the vessel as if held), other vessels
   bumping a rider, items and animals aboard.
3. Rooms in vessels: GasRooms' flood fill over vessel cells; air for the player and the machines inside; holes leak into vacuum.
   **Done (2026-12-04)**: the Valve may be on a vessel; the flood fill walks vessel cells (a cell beyond the vessel's bounds is open
   space: the room is open at once), vessel edits go into the edit ring as band -id; a room closes with the outside's air (in orbit: a
   vacuum). A valve that changes cells (assembled on the ground, docked, split off, put back) takes its room's gas along
   (GasRooms.ValveMoved) into the room it forms next; two rooms that become one mix. Saved with the vessel's id. No liquid pool on a
   vessel yet. The HUD aboard shows the air around the player's head (cabin or vacuum); breathing is still to do (step 4).
4. Life support: electrolyzer fed from water tanks, the Valve regulator (FLUIDS.md step 3) holding oxygen and total pressure; water only
   in tanks and rooms (no loose water in free fall); farms: crops growing on a vessel, watered from pipes.
   Split into 4a gas machines, 4b water (liquid pipes, water tanks in the vessel's frame), 4c Valve regulator and breathing, 4d farms.
   **4a done (2026-12-04)**: no new machine code: the gas machines' code already works through block positions, so they only had to be
   allowed on vessels (VesselAssembly.Allowed: gas_tank, hydrogen_tank, compressor, electrolyzer, fuel_cell, air_separator) and a
   vessel edit bumps BlockAccess.EditVer like a world edit (the gas pipe network cache keys on it). Self-test: a fuel cell powers a
   compressor that moves 1000 mol of oxygen from a tank through gas pipes into a cabin in orbit. Still planet-only: the fuel cell's
   water goes into the planet's water cycle; the electrolyzer's water needs liquid pipes on vessels (4b).
   **4b done (2026-12-04)**: Vessel.Accel (thrust + drag / mass, set each physics step) and VesselPhysics.FeltAt (resting: the
   planet's gravity; flying: gravity less the centre's, less Accel). WaterMachines.G on a vessel = the felt gravity along its -y (the
   way its pools layer), so in orbit liquids have no head and only pressure moves them. Rooms on vessels take a pool; pools are drawn
   in the vessel's grid (MovingParts.World). Allowed: pump, pipe_valve. Self-test: two tanks in free fall, 2 bar and 1 bar, level out
   their pressures through a pipe valve; an electrolyzer on the pipes splits the water. Not yet: a pool's mass in the vessel's mass,
   pools pressed sideways (thrust along x or z still layers them along y), fuel cell water kept aboard (4c).
   **4c done (2026-12-04)**: Energy/Regulator.cs (the Valve's REGULATED mode: 1.013 bar total, 0.21 oxygen, from oxygen then nitrogen
   then air tanks on its pipes, 20 mol/s, a latch per gas so it fills right up to the target; saved with the room), Physics/Breathing.cs
   (the room at the player's head, aboard or on the planet: oxygen out, carbon dioxide in at real rates; HUD warnings), the fuel cell's
   water into a tank on its liquid pipes on a vessel (WaterMachines.PoolAround). Not yet: anything taking carbon dioxide out (farms,
   4d; scrubbers), health and suits, typed targets (a screen) for the regulator.
   **4d done (2026-12-04)**: farmland, crop and sprinkler allowed on vessels; VesselEditing.Place asks the behaviour's CanPlaceAt (seeds
   need farmland); the hoe tills vessel blocks; GrowLights compare the vessel id; sprays are drawn in the vessel's grid. Farming.Photosynthesis:
   a crop stage in a sealed room turns up to 5 mol of CO2 into O2 (planet rooms too). Farming.Transpire: aboard, a stage's water goes
   into GasRoom.Vapour (saved; mixed when rooms join), which the Regulator condenses into a tank on its liquid pipes (PoolAround). Self-test:
   9 wheat in a cabin in orbit, a sprinkler from a tank, a grow light. Not yet: crops needing light (they grow in the dark, as on the
   planet), exhaled water, food.
5. The station: `--demostation NAME` builds the world and the station in orbit, with the player in it. **Done (2026-12-04)**:
   Diagnostics/DemoStation.cs (layout in its summary; one vessel of 4,307 blocks, 1.43 kt; one room of 1,930 m^3 through open
   hatches, since a door between two rooms would count as a wall against the vacuum). Found on the way: a valve in the wall of another
   room (a tank inside the station) was taken for that room's wall; GasRooms now indexes every valve to its own room first. A run of
   30 minutes: the orbit holds to the millimetre, the air at 1.013 bar, the batteries carry the eclipse, the crops ripen without
   wilting and the water goes round tank -> sprinklers -> soil -> crops -> air -> regulator -> tank. Built for the user as "Space Station".
   After the user played it: free camera aboard left the ship behind, dropped items were left behind (frozen in space), cables did not
   join on vessels, the demo's beds were one cell, the HUD showed nothing aboard, the limb glow showed through the hull. All fixed
   (Entities/EntityRiding.cs, Riding free camera, VesselEditing.Neighbours/Reconnect, Hud, render order); "Space Station 2" rebuilt.
   Placing blocks any way up (beds and farmland on walls): section 15.

## 15. Blocks any way up (decided 2026-12-04)

The user: in zero gravity a bed or farmland should go on a wall, and since a ship that lands joins the planet's grid, every block should
be placeable any way up, on the planet too. One rule for both grids:

- Every block has an orientation: which of its cell's six directions its own top points to (up, down, north, south, east, west). It is the
  top 3 bits of the 16-bit state word (bits 13..15; 0 = up, so every saved state stays as it was); a block's own state fields use at most
  13 bits. Blocks that join or work by up stay upright (BlockOrient.Upright): connecting blocks (cables, pipes, fences: they join all
  round anyway), stairs, conveyors, elevators, turbines and wind turbines, shafts, gearboxes, generators, motors, mechanical pumps,
  pumps, drains, springs, solar panels. So do liquids, vines / pods (attached), blocks with rotation "all" (they already face all six
  ways), vessel parts and blocks whose own state needs more than 13 bits.
- Its look, collision, selection, airtight faces and multiblock part offsets are turned with it (BlockVariant after the facing turn;
  Blocks/BlockOrient.cs). Its facing is chosen in its own frame (the look direction turned back by the orientation).
- Placing (R cycles the mode, the HUD shows it): AUTO = onto the face you click when floating (aboard in free fall, free flight), upright
  otherwise; UPRIGHT = up the way gravity pulls (the planet's up; aboard: the felt gravity, or the way the player stands); ONTO THE FACE =
  the block's top points out of the face clicked (its bottom against the block clicked). Seeds always grow out of their farmland's top.
- Things that hang on up/down follow the block's own up: a crop grows out of its farmland's top, farmland waters the crop on its top, a
  hoe tills a block's top. Natural things (grass spreading, falling, water) keep the planet's up.
- A ship put back into the planet grid keeps its blocks' orientations (it can only be put back where it was built, so the grids agree).

## 16. Hatches, docking hatches and airlocks (decided 2026-12-05)

The user: a pressurised way into a docked ship's compartment, a new docking port in 2 x 2 and 3 x 3 with an animated hatch, and an
airlock to go out on a space walk: a small room that is depressurised and pressurised while you wait in it. Decided: the air is pumped
back into the station (only the rest is vented), hatches do not open against a pressure difference and an Airlock Panel runs the
cycle, docking hatches come in 2 x 2 and 3 x 3 (the 1 x 1 Docking Port stays as it is, without a passage).

- **Pressure Hatch** (2 x 2, 3 x 3): a square multiblock in one plane, any of the six ways (rotation "all"), on the planet and on
  vessels. Closed, its leaf seals the face of each cell on its back side (a room's wall, rated 100 bar); open, the cells
  are free to pass and air goes through. Right click opens / closes it: the leaf swings 180 degrees about its hinge edge (about 2 s,
  drawn as a moving part) and comes to lie flat against the wall beside the opening; it is open (passable, not sealing) from the moment
  it starts to move until it is shut again.
- **Safety**: a closed hatch opens only when the pressures on its two sides differ by less than 0.05 bar. Otherwise the HUD says the
  difference. A second click within 3 s opens its small equalisation valve (as on the ISS): gas flows through it (toward equal
  pressure, time constant 2 s + 0.1 s per m^3 of the rooms' reduced volume) until both sides are equal; then the hatch opens. It only
  equalises between two rooms, never toward the open (that is an airlock's job). A small closed space behind it (at most 64 cells: the
  space between two docked hatches) counts as the same pressure.
- **Rooms joined by an open hatch**: a room whose flood fill reaches another room's cells takes that room in (their gases mix: one
  room, one pressure). When the hatch closes and they part again, each takes the share of the gas of the cells it gets back (by volume),
  so closing a hatch keeps the pressure on both sides.
- **Docking Hatch** (2 x 2, 3 x 3): a Docking Port with a hatch in it. Only the same size docks; it docks on its centre (the face's
  middle, 0.2 m sideways at most, as now), any quarter-turn of roll. Docked, both hatches face each other and each opens into its own
  side; an undocked hatch faces space, so the safety keeps it shut while the cabin holds air. Undocking is refused while either hatch is
  open ("close the hatches first").
  Built (2026-12-05): a Docking Hatch is a Pressure Hatch with "docking_port": {"size": n} and a square collar (full-depth side walls on
  the docking side, so its sides seal and it can stand out of a hull). Its main part is the port; the port's face middle is the middle of
  its square. The second vessel's hatch, turned with its grid, is relabelled so its parts match its new facing (rotation "all" holds no
  roll). Undocking cuts the hatch faces and every face where the two hulls touch in the docking plane around them (a hatch flush in a
  wall: the walls touch); if they still hold together the HUD says so. Right click on a Docking Hatch opens / closes it (the 1 m port
  still undocks on right click).
- **Airlock Panel**: a block in an airlock chamber's wall. It is the chamber's valve (its room: the side that is not already another
  room), and it runs the cycle. Its hatches are the hatches in the chamber's walls: the inner one has a room behind it, the outer one
  space (or the planet's air). Right click on the panel, or on a hatch of its chamber that the safety keeps shut, cycles toward that
  hatch:
  - out: close the inner hatch; pump the chamber's gas back into the room behind the inner hatch (a compressor's physics: a fixed
    volume a second, the isothermal work, 70 % efficient, on the panel's power, cables or the vessel's batteries) down to 0.1 bar, which
    takes about a minute for a 3 x 3 x 3 chamber; vent the rest (about 10 % of its air); open the outer hatch.
  - in: close the outer hatch; let gas in from behind the inner hatch through its equalisation valve (the room's regulator refills it
    from the tanks); open the inner hatch.
  - Without power it waits (the HUD says so). The HUD on the panel shows the chamber's pressure, which hatch is open, and the step.
  - Built (2026-12-05): the panel faces into the chamber (placed from inside it); the chamber is the closed space in front of it, at
    most 125 cells, its hatches counted as walls open or shut. Clicking the panel cycles toward the side that is shut (both shut: away
    from where the chamber's pressure is). Numbers (self-test): a 27 m^3 chamber against a 44 m^3 room: 22 s of pumping (3 m^3/s,
    up to 368 kW; first built at 1 m^3/s: 67 s, the user found it slow), 90 % of its air back, 1.2 kWh, 27 s in all; in: 9 s (its
    own repressurisation valve, time constant 1.5 s). In the station demo: out 30 s, in 10 s. Hatch frames and docking collars are
    1/16 m thick so an open 2 x 2 leaves 1.875 m for the 1.8 m player (at 1/8 m it was 1.75 m: the player did not fit). The panel is also a wall of the room
    behind it when a cable is at its back: rooms now form for a valve that is another room's wall too.
  - Changed (2026-12-05, the user: the compressors should do the pumping, and the air should come back fast from the 200 bar tanks):
    the panel has no pump and no power of its own. It joins gas pipes, its chamber being the store there (while it is a room of its
    own). Gas Compressors whose intake is the panel, or a pipe that reaches it, pump only while the panel is at "pumping" (otherwise
    status 12, WAITING FOR ITS AIRLOCK), from the chamber alone, down to the panel's pump_to; each tick they report to the panel that they
    ran, or that they wait (off, no power). The panel waits for waiting ones and, after 1 s with none running, vents. Filling, it
    takes gas from the tanks at those compressors' outlets (and on its own pipe): choked flow through its valve, fill_rate 10 mol/s per
    bar in the fullest tank (a 4 cm line; choked all the way, since a 1 bar chamber is far below half the tank's pressure), each tank
    giving only what it holds above the chamber's pressure; without tanks, from the room behind the inner hatch as before. Self-test:
    one compressor and one bottle at 150 bar: 134 s pumping, 90 % of the chamber's air into the bottle (176 bar), 1,900 E; in: 0.9 s
    filling from the bottle, 3.8 s in all. Station demo ("Space Station 5"): 6 compressors and 6 air bottles at 150 bar in the lab
    behind the panel, 4 batteries; out 25-30 s, in 4 s. Its ceiling main is now gold (3.14 MW): through copper (785 kW) the network's
    balance kept the airlock's own batteries idle while the cable starved the compressors.
- There is no space suit or health yet: outside the player only gets the HUD's NO AIR warning, as now.
- Order of work: 1) Pressure Hatch blocks (definitions, textures, swing, sealing, safety, equalising) with rooms joining and parting;
  2) Docking Hatches; 3) the Airlock Panel; 4) the station demo gets an airlock module and a docking hatch, and a ship to dock with it.
  Each step: self-tests, an in-game look, commit. All four done 2026-12-05 (commits 1227c36, bc1bed7, 0844a4d, 00dca65).

## 17. Ground station, big rocket and the launch autopilot (2026-12-05)

The user asked for a ground station with a big rocket that is "remote controlled" up to the station until it docks. Taken as: an
uncrewed rocket flown by a launch autopilot (Vessels/LaunchAutopilot.cs) that only uses what a pilot has: throttle, staging
(VesselSplit.Stage), steering torque (Pitch / Yaw / Roll: wheels and engine gimbal) and RCS translation; the docking autopilot
(section 8) flies the last 115 m. Demo `--demolaunch` (Diagnostics/DemoLaunch.cs), worlds "Launch Demo" and "Launch Demo 2" (the stage 2 fix).

- Phases: Pad (launch window), Ascent, coast to apoapsis, Circularise, Phasing, Transfer, Rendezvous, Stop, Docking, Done / Failed.
  The HUD line shows the phase and its numbers; the mission (both vessels' ids, phase, clocks, the pod's cell) is saved in
  vessels.json as `launch_autopilot` and flies on after loading.
- Window (where the planet turns: section 67): the pad lies in the station's orbit plane, so it is only a phase angle. Liftoff when the
  station leads by HohmannLead(parking, station) - AscentDrift + Margin: AscentDrift (0.637 rad) is how much the lead grows from
  liftoff to the parking orbit, measured with the demo rocket; Margin (0.075 rad) leaves about 4 minutes of phasing empty and
  still covers a rocket slowed by cargo up to the payload limit (it reaches the orbit with the target about 0.05 rad less far ahead).
- Ascent: vertical to 600 m, then a turn to 40 degrees from vertical by 40 km (tilt ~ ((alt - 600) / 39,400)^0.7; TurnFrom, TurnTo,
  TurnTilt) with the throttle held to 30 kPa of dynamic pressure and 2.5 g; above 40 km (rarely reached: the engines stop first) a closed loop: the vertical speed wanted falls toward the
  parking height ((72 km - alt) / 25, at most 500 m/s: out of the air fast, then a long circularisation burn), the tilt is what gives that vertical acceleration (gravity minus the
  centrifugal part included), the rest of the thrust goes along the orbit. Engines off once the apoapsis reaches 72.3 km. (A 45
  degree tilt floor made the TWR-1 upper stage fall back; cutting on the periapsis never triggered.)
- Burns: the nose turned onto the velocity change (a spin that brakes in time from the torque there is), the throttle only when
  within 0.05 rad and for about 0.4 s of the change at a time (at most 2.5 g); under 1.5 m/s RCS translation does it.
- Rendezvous: from 8 km (or 120 s before the transfer's apoapsis) Clohessy-Wiltshire targeting in the station's turning frame: the
  velocity that reaches the standoff point (150 m out along the port's normal) in T = clamp(d / (2 + d / 150), 40, 900) s, burnt
  as above and planned again when under 12 s remain; within 40 m of the point the relative velocity is nulled and the docking
  autopilot starts.
- Time warp: VesselPhysics.Tick splits a frame into steps of LaunchAutopilot.MaxDt (0.1 s while it flies, up to 1 s while it only
  waits or coasts). The same mission docks with 1 s frames and with 20 s frames (1000x warp).
- Stage 2 first had a vacuum engine: thrust to weight 1.47 at 21 km (the autopilot made it), 0.6 lit at sea level. The user's try
  fell back after staging, so stage 2 got a sea-level engine instead (2.0 at sea level, 2.73 at staging, 3 % less vacuum Isp).
- Numbers with the first climb (60 degrees by 22 km; the tuned climb below): liftoff at 130 s, staging at 21.0 km and 559 m/s, engines off at 48.1 km and 995 m/s (lofted), parking
  orbit 71.5 x 71.7 km at 414 s with 1,097 m/s left in stage 2, transfer burn 18.6 m/s, rendezvous from 8 km at 1,005 s, standoff
  point at 1,241 s, docked at 1,486 s. Stage 1 falls back to the ground.
- Payload (the user asked how much one rocket can take up, 2026-12-05): `--payload KG` adds aluminium plates (168.75 kg) in 3 x 3
  layers under the nose, in opposite pairs so the centre of mass stays on the axis. Headless missions, delta-v left in the parking orbit:
  0 t 1,097 m/s (docked), 0.51 t 719 (docked), 1.01 t 457 (docked), 1.52 t 172 (docked), 1.69 t 113 (docked), 1.86 t 62 (reached orbit,
  dry 0.5 km from the station still 34 m/s off its speed), 2.03 t (dry 61 m/s short of the parking orbit, fell back), 3.04 t (same).
  So about 1.7 t to the station (8 % of the rocket); the transfer, rendezvous and docking take about 70-110 m/s. The ascent spends about
  4.9 km/s where about 2.5 would do (throttled to 30 kPa low down, then a lofted climb), the obvious lever for more payload.
- Ascent tuned for payload (the user's go, 2026-12-05): headless missions with the climb's numbers varied, delta-v left in the parking
  orbit (empty). Flatter and earlier is worse (60 degrees by 22 km with a slower climb above: out of propellant at 45 km): the rocket is
  short and wide (3 x 3 m for 21 t), so drag, not gravity, is the big loss. Steeper and later is better: 45 degrees by 22 km 1,707 m/s,
  30 by 30 km 1,940, 30 by 40 km 1,995, 40 by 40 km 2,005, 35 by 40 km 2,003, 20 by 45 km 1,951. Peak acceleration: 15 m/s^2 1,221
  (gravity), 21 1,940, 25 2,005, 28 1,919, 35 1,783, 50 1,629 (drag); the 30 kPa limit never binds on these climbs. Chosen 40 degrees by
  40 km at 2.5 g. Now: liftoff 138 s, staging at 27.1 km and 614 m/s, engines off at 39.0 km and 813 m/s, parking orbit 71.0 x 71.2 km
  at 380 s with 2,003 m/s left (was 1,097), docked at 1,541 s. Payload, full missions: 3.04 t docked (410 m/s left in the parking orbit),
  3.38 t docked (299), 3.88 t docked (149), 4.22 t dry 0.5 km from the station, 4.56 t dry 27 m/s short of orbit. So about 3.9 t
  (23 plates, 18 % of the rocket), 2.3 times the 1.7 t of the first climb. With 3 t the target was only 6.5 degrees ahead in the
  parking orbit (the transfer needs 6.7): Margin raised from 0.05 to 0.075 rad.
  Both overloaded cases used to hang (circularising on the ground, stopping for ever): the autopilot now fails with "out of propellant
  ...: too heavy for this rocket" when the main engines are dry in the circularisation, or in the rendezvous with over 3 m/s to cancel.
- M (on foot or in the free camera) watches: the camera behind the rocket (after docking, the station), the player waiting where they
  stand; M again goes back.
- Played as a player (2026-12-05, `--playlaunch`: M, time warp keys through OnKeyDown) on a fresh world: docked; M back to the
  control building. The user's own try of "Launch Demo 2" was saved with stage 2 on the ground beside the pad and no mission (the
  autopilot had given up, then said nothing): the HUD now shows LAUNCH AUTOPILOT FAILED and the cause. "Launch Demo 3" is a fresh copy.
  The pod is boxed in by tanks, wheels and the docking port, so a player cannot get into it to ride along.
- After docking (the user, 2026-12-05): the pod's up and the camera were the station's, not the pod's, and wires were not connected.
  Fixed: vessel parts that are not "rotation all" (pod, tanks, reaction wheels, nose cones, fins) can now be any way up (ORIENT), so
  docking turns them with their ship (TurnState); docking and splitting call VesselEditing.Reconnect, so cables join across the join and
  let go of parts that left; seated, Pilot.PodFrame turns the keys and the view's up into the pod's frame. In free flight the view turns freely
  (Camera.Weightless, like the core); floating aboard it stays level to the floor (a free look there rolled with every diagonal mouse
  move and the user saw the picture tilted) and B picks the floor (the user did not want it to switch by itself): the face you
  look at, i.e. the vessel direction nearest the view, where the body fits (Riding.SetFloor); leaving a pod you float with its floor. Self-test DockTurnTest; in a window `--dockview` with `--playlaunch` (put
  `--dockview` first) sits in the docked pod, floats out, turns the view and looks at the lab's cables.

## 18. The ring station (decided 2026-12-06)

The user's design (from an earlier conversation): a ring of radius 200 (1 g at 2.1 rpm, rim 44 m/s) whose cells are a curved band like
the planet's (around, inward, along the axis), only where they stay within +-10 % of 1 m wide (radius 180..200), so no thin wedges near
the axis; spokes and hub of ordinary straight cubes; a bearing to a part that does not spin (the spine, where ships dock); a ring frame
block that sets radius, thickness and width, shows the bill of materials and builds the shell from supplied blocks (aluminium plates).
Order: 0 spin physics, 1 the curved band (its own range of cell coordinates in the vessel's grid, wrapping around), 2 the seam between
straight and curved cells (split, rooms, connectors), 3 walking in the band (down = band -y), 4 ring frame and assembler, 5 bearing,
6 spin-up autopilot and balance readout, 7 demo world.

**Step 0 done (2026-12-06): spinning vessels.**
- Felt gravity has the spin's part (VesselPhysics.Spin): outward -w x (w x r), Coriolis -2 w x v_rel, and -a x r while the spin
  changes (Vessel.AngAcc, set each physics step). FeltAt takes the velocity relative to the vessel; the player (Riding.Tick: Felt at
  rest decides the floor and floating, FeltMove with Coriolis every substep), items and animals aboard (EntityRiding) and liquids
  (WaterMachines.G, through FeltAt) all feel it. Near the axis it fades to nothing: you float at the hub.
- Floors grip (Riding.Grip, static friction 0.6): a felt gravity a little off the floor's normal (a flat floor away from the middle of
  a spinning cabin is a slope of a few degrees) holds still; a steep one slides. Items resting aboard likewise.
- SAS modes (T): hold the attitude (brakes turning, as before) -> hold the spin (Vessel.HoldSpin, SpinL in the vessel's own axes;
  steering changes it, let go it holds the new one; a dock joining a spinning station takes the joined spin) -> off. Saved. The HUD
  shows the SAS mode and the spin: rpm and the gravity at the outermost corner.
- RCS turns too (Vessel.RcsTurn, set by the pilot's steering keys): thrusters whose push is mostly a turn the commanded way fire, so
  thrusters at a ring's rim spin it up. Autopilots steering with Pitch / Roll / Yaw leave it alone (docking and launch are unchanged).
- Coasting on rails while spinning: a spin about a principal axis (w along I w) with nothing for the SAS to do coasts in one step
  however long (time warp keeps the spin exactly); a wobbling one is stepped. Coasting clears Accel and AngAcc.
- Self-test SpinTest (Diagnostics/SelfTestSpin.cs): a dumbbell in orbit, two cabins on a 100 m truss at 4.2 rpm (1 g at the floors):
  9.810 m/s^2 at 50 m, 0.196 at 1 m; standing on the floor 6 m from the cabin's middle the player stays put; walking along the spin
  13.4 m/s^2, against it 5.8 (2 w (v1 + v2) = 7.62, measured 7.62); an item let go 3 m up lands 0.73 m antispinward after 0.82 s (a
  straight line in the non-turning frame: 0.74 m, 0.82 s); SAS braking, holding and coasting an hour of time warp exactly; RCS at the
  ends spin it up by exactly torque / inertia. RidingTest's 90 degree turn of a small cabin is now slow (1.5 rpm): at 7.5 rpm its spin
  rightly pressed the player against the wall.
- Not yet: down is still one of the six grid directions aboard (fine in a dumbbell's cabins; the ring's band gives down = -y in
  step 3); no demo world for a spinning ship yet; reaction wheels never saturate (they could spin up a station on their own).

**Step 1 done (2026-12-06): the curved band.**
- Vessels/RingBand.cs: N cells around (2 pi R: ~1 m at the rim), T layers inward (at most 10 % of the radius by default, 25 % at most:
  cells 0.9 m wide at the band's inner face at 10 %), W along the axis; a radius of at least 30 m. Its axis runs along the vessel's local
  z through (Cx, Cy). Vessel.Ring; its cells are x = Vessel.RX + i (2^19: straight cells never get near), y = layer (0 = the outer
  face, block-local up points at the axis), z = along the axis, in the vessel's own grid, so storage, saving, block entities, machines,
  rooms and cables work unchanged. Cell (i, j, k)'s block-local axes are around, inward and along the axis (right-handed).
- Wrapping: Get / Set / StateAt / Entity / At / BlockPos.TryOffset wrap x around the ring (the cell after N - 1 is 0); the flood fills
  keyed on coordinates (VesselPhysics segments, VesselSplit) wrap their neighbours. Split parts keep the ring.
- Geometry: Vessel.Point bends cell coordinates onto the ring, and Vessel.ToWorld does it for every caller (cell centres, outlines,
  machines' moving parts, ground contact corners); RingCoords / RingCellAt the other way. SolidLocal / SelectsAt test a ring cell's
  boxes in its own block-local frame (bent with it); Riding, EntityRiding and solar panels' shadow rays use them. The mesh sends every
  box corner through Point and turns normals with the cell (VesselMesh). Mass sums use the cells' bent centres; a ring cell holds a whole
  block's mass however narrow (what is placed and broken stays the same kg: up to 10 % denser at the band's inner face). Ring cells take
  no air drag (rings live in vacuum). Bounds: a ring cell takes in the whole ring's box; Vessel.Beyond (GasRooms: open space) is outside
  the band's layers or width.
- Placing: VesselEditing.Target finds the cell before the one hit in the hit cell's grid (the ring's, across its start too); Place
  refuses ring cells outside the band ("Too close to the axis for the ring's curved blocks ...: this needs a straight section";
  "Outside the ring's band"); facing and upright are worked out in the cell's own axes. Docking: a ring never moves into another grid
  (the other vessel comes into the ring's); two rings can't dock yet.
- Saved with the vessel (vessels.json "ring"), set before its cells are placed.
- Self-test RingTest (Diagnostics/SelfTestRing.cs), radius 200, 3 wide, its axis off the origin: 1257 cells, 1.000 m at the rim and
  0.900 m 20 layers in; onto the ring and back to 4e-14 m; it closes (the corner after the last cell is the first's to 5e-14 m,
  lookups and block positions wrap); mass, centre of mass and inertia exactly the ring's (5e-15); the mesh closed (2 N (W + 1) faces,
  none between cells, every corner on the radii); collision all round; a ray down hits the last cell, a block placed on it goes one
  layer in, one placed against its side from cell 0 goes into cell 0; the band's limits; spun about its axis it coasts (clean spin) and
  its floor feels w^2 r; saved and loaded the same.
- `--demoring NAME` (Diagnostics/DemoRing.cs): a ring hall in orbit, radius 60, 6 layers, 11 wide, aluminium plates (each turned with
  its facing to lie on its cell's outer side: a plate is a 1/16 m panel on the side it faces) and a glass strip in the ceiling; the
  player floats in the hall three quarters round (where the vessel's +y, the floor aboard until step 3, points at the ring's axis).
  Not spinning. Looked at in a window (`--world NAME --benchplayer --bench 4 --shot FILE`): round, closed, sealed.
- Not yet: a straight section joined to the band (step 2: the seam); down aboard is still one of the vessel's six axes (step 3);
  engines, docking ports and decouplers in ring cells keep index-space directions (they belong on the straight hub); the mesh is
  rebuilt whole on every change (a 171,000-block ring will need it in chunks); placing by hand doesn't yet take the narrower cells'
  share of a block (the assembler's scrap, step 4).

**After the user played the ring demo (2026-12-06):** 37 FPS, placing on the floor failed, the view's down was one of the vessel's axes.
- Frame rate: drawing the vessel took 25 ms a frame (every face rebuilt on the CPU each frame, both sides, as floats then packed).
  Now (VesselMesh.Sections, MovingParts.AddVessels) the mesh is cut into 16 m sections, each a batch around its own origin (the
  packed vertex format reaches 128 m from it: a ring of radius 200 would not have fitted one batch), sections out of view are left out,
  faces are written one sided straight into the GPU format (wound to face along their normal), and a face against the same block the
  same way round next to it is left out when the box reaches across the cell that way (the edges between plates). The demo ring: 25 ms
  to 0.8 ms, 37 to 583 FPS. A 171,000-block ring will still want the turning on the GPU (a model matrix in the push constants).
- Placing: VesselEditing.Target now places into the cell beyond the face the ray went in through (found by stepping out of the
  block's selection boxes from the hit point), not the cell the ray came from: a plate lying on its cell's far side, clicked at a
  flat angle, left the ray in its own cell for up to a metre and nothing was placed. The demo's plates now lie on the hall's side.
- Ring up: aboard a vessel with a ring, more than 3 m from its axis, the body's up (Riding.InRing, UpLocal) points at the ring's axis
  wherever the player is: the view levels to it (turning left and right stays level along the ring), the body box turns with it,
  the floor is the ring's outer side (B says so), placing upright and breathing use it. On a spinning ring the player stands on the
  curved floor and walks along it (the collision's small tolerance lets a straight step follow the curve).
- RingTest: a block placed on a plate lying on the floor at a flat 26 degrees goes into the cell over it; aboard the ring spinning at
  1 g, up points at the axis, the player lands on the floor and walks 8.1 m in 2 s, staying on it.
- Full size measured (`--demoring NAME --ringsize 200,50`: radius 200, 20 layers, 50 wide, the hull only: 170,952 blocks, 37.6 kt):
  it builds, draws right and runs at 100 FPS inside (drawing 8.6 ms a frame); but one block placed or broken rebuilds the whole mesh
  (359 ms) and the whole physics analysis (191 ms): a half-second stall per edit; saving 0.56 s. Next: rebuild only the mesh sections
  an edit touches and the analysis' parts it changes; later the turning on the GPU. Not measured yet: a gas room of the hall's size.
- Edits on a big station (2026-12-06): every edit used to redo whole-vessel work. Now:
  - the mesh: one section per 16^3 chunk of the vessel's grid (a ring's: 16 cells around x 16 layers x 16 along), a change marks its
    own chunk and its neighbours' (Vessel.MarkMesh: their faces against it) and only those sections are made again;
  - the physics' analysis (VesselPhysics.Info): the parts pass at once; the drag silhouettes and the outer corners when first asked for
    (in air, near the ground, the spin HUD); segments only with decouplers;
  - breaking (VesselSplit.SplitAround): a flood fill from one neighbour of the hole until it reaches the others; the whole split only
    when it can't; the bounds recounted only when a straight cell on them went.
  Full-size ring: placing a block 550 ms -> 6.6 ms, breaking one 4.5 ms (mesh and analysis included; the first ones after start a
  little more while the code compiles); inside it 106 FPS, worst frame 12.7 ms. RingTest: the sections rebuilt piecemeal match the
  whole mesh; broken across once the ring stays one vessel, twice it falls in two, each keeping the band.
- Clipped into the demo's floor (2026-12-06): the demo put the eyes 1.5 m over the floor, so with eyes 1.62 m up the feet were 6 cm
  under its plates. The body is tested at four heights 0.6 m apart, so a 1/16 m plate between them went unnoticed, and a fast float
  (10 cm a step) could step a test point over one. Now:
  - the demo stands the player with the feet 2 cm over the floor plates;
  - moves aboard (the player's and riding items') go in steps under 5 cm, less than a plate's thickness;
  - boarding tests the body every 5 cm and lifts a stuck body out the shortest way up (within 2.5 m, else down), which also repairs
    a world saved with the player through the floor; the free camera's return uses the same fine test.
- The demo's band (2026-12-06): a plate fills its cell, so the floor and the ceiling each take a layer. The demo ring now has the band's
  10 % free between them plus those two (radius 60: 8 layers, 6 free; inner cells 0.87 m, inside the 25 % limit).
- The GPU turns vessels (2026-12-06): each mesh section is uploaded once, in the vessel's frame around its own corner
  (MovingParts.PrepareVessels, before the render passes: in-view sections first, at most 12 MB a frame; a rebuilt section uploads
  again, copies of sections gone are freed). Each frame a section in view is one draw: the origin in Push, the vessel's rotation as
  a quaternion in PushK (uK), which terrain.vert applies to positions and normals. Gpu.Push clears uK, so everything else is unturned.
  The 100-wide ring at radius 200 (618,000 faces): 65 -> 533 FPS (Vulkan), 604 FPS on Direct3D 11; vessel drawing 13.5 -> 0.13 ms of
  CPU a frame; 40 MB of GPU memory for its mesh. Engine flames still go the old way (built each frame).
- Holes at the screen's edges and a slow start (2026-12-06):
  - Camera.Vis padded a sphere by 2 radii past each side of the view, enough only for a narrow view. At 110 degrees a sphere beside
    the camera needs 2.7 (rad / cos of the half-angle), so nearby vessel sections at the edges were left out and the planet or space
    showed through. It now uses the exact padding, never less than 2 radii as before (terrain chunks use the same test).
  - Loading the 300,000-block ring took 19 s: VesselSave read each 16-bit cell value with its own read from the decompressor. Now it
    reads through a 64 KB buffer and each chunk's arrays in one read (0.15 s); the writer writes them whole the same way. The file
    format is unchanged.

### Step 2: the seam (2026-12-06)
Straight cells (hub, spokes) and the ring's curved cells in one vessel, joined where they meet:
- Vessel.Next(x, y, z, face): the cell across a face, and which face of it meets this one. Within a grid: the neighbour and the opposite
  face. Out of the band (a ring cell's face toward the axis, its outer face, its sides): the straight cell one cell beyond the face's
  middle. From a straight cell into the band: the ring cell there. Ring cells are 0.9-1 m wide and straight ones 1 m, so this is not one
  to one; Vessel.Around also returns the cells whose step lands here, so holding together works the same from both sides.
- Used by: splitting (SplitAround, Split; a part with no ring cells is no ring), placing (touching across the seam; Target: a click on
  the ring's inner face puts a straight block in the cell there), block updates, BlockPos.TryOffset for one-cell steps (cables, pipes,
  the energy net), BlockPos.TryStep (rooms: the far cell's face against this one, so a room's seal check uses the right face).
- The band is for curved cells only: a straight block reaching more than 10 cm into it is refused (Vessel.InBand). A flat cube end
  against the curved inner face pokes in a little, at most w^2 / 8 Rin for a spoke w wide: 17 mm for 5 m at radius 180.
- Rooms: a straight cell is open space outside the box of the straight cells alone (Vessel.SMin/SMax), not the whole ring's disc.
- Spokes line up with the band where its inner face crosses the grid at a whole number: along the vessel's x or y axis through the
  ring's axis, with Rin a whole number of metres (as in the demo). A spoke at another angle ends with a partial gap to the band.
- Target's face search: a full cube's selection test is "inside" anywhere, so the face a ray went in through was never found for
  whole blocks (only plates) and the older step back was used; now a point out of the cell is out of the block.
- Demo: --demoring builds a glass hub on the axis and a glass spoke from it to the ceiling's glass strip, opening into the hall; the
  player starts a few cells back along the ring, the spoke's opening ahead.
- SeamTest: the neighbours across the seam and their faces; a straight block against the inner face holds on, the band refuses one,
  clicking the inner face places one; a spoke holds the hub to the ring and, cut across, its pieces go with each; the hall and a hollow
  spoke opened into it are one closed room (4538 cells); a cable in the ring and one in the spoke join. Edits on the full-size ring
  are as before (placing 10 ms, breaking 8 ms).
- Not yet: walking through the seam is plain collision (it works: both grids are solid where their blocks are), but up turns to the
  ring's axis only more than 3 m from it, and a spoke has no gravity of its own yet (it is the spin's: weaker toward the hub).

### Step 3, the rest (2026-12-07)
- Items and animals aboard a ring stand like the player: more than 3 m from its axis their up points at the axis wherever they are
  (EntityRiding.LocalUp, from where they are: nothing new is saved), their box's sides go along the ring and its axis
  (EntityRiding.LocalSides; also the frame a lying item is drawn in), and the six-axis Orient is left out there.
- Decouplers: the cell they let go of is the one across their north face by Vessel.Next (across the seam too: a decoupler at a spoke's
  end facing the ring cuts the spoke from it); their push goes along their north face in the cell's own axes, at that face's middle.
- Docking ports are refused on the curved band (and left out of a ring cell's analysis): a docked ship's square cells would have to bend
  with it. They go on straight sections (the spine, step 5). Engines (thrust along the cell's own axes) were already right.
- The pilot's pod in a ring cell: its frame (the keys, the view's up) in the cell's own axes.
- SeamTest: a decoupler at the spoke's end cuts the seam (fired: hub and spoke let go of the ring, no longer a ring); a docking port is
  refused on the band; an item let go 45 degrees round in the spinning ring lands on the curved floor with its up at the axis.
- The demo's spoke opening (2026-12-07): it opened only the ceiling cells whose middle lands in the shaft, two cells (1.73 m at radius
  52) for a 2 m shaft, so a strip of glass hung across it; and the plate cells beside the opening let air past their plates (a plate
  fills only its hall side) and out along the whole ceiling. Now every ceiling cell overlapping the shaft opens (the opening is a little
  wider than the shaft, under its walls' ends) and the ceiling cells round the opening are glass. SeamTest builds the demo's hall at
  30 m: no ceiling across the shaft, and hall, spoke and hub are one closed room (3050 cells; without the glass it leaks).
- Limit found: one air room holds at most GasRoom.MaxCells = 20,000 cells. The 60 m demo hall is 20,358, the 200 m x 100 hall about
  2.5 million: a ring's hall can't hold air as one room yet.

### Air rooms the size of a station (2026-12-07)
- A room's cells, walls and inner blocks are CellSets: bits by 16^3 chunk (512 bytes a chunk), not hash sets of keys and lists. The
  rooms' index is by chunk too (the rooms with cells or walls there; a room's sets answer for the cell): 0.16 us a lookup.
- Limits: a planet room still at most GasRoom.MaxCells (20,000: a valve in the open floods that much landscape, generating it, before it
  gives up); a vessel's room up to MaxVesselCells (100 million): air past a vessel's blocks is open space, so its own size bounds it.
- GasRooms.Work(2 ms) every frame (Game) goes on with the flood fills under way besides the ticks' slices; the rooms' layers (for the
  pool's surface) are counted while filling, not over all cells when it is done; a vessel room takes no liquid cells.
- A vessel's room fills again only after an edit in its cells, its walls, the blocks inside it, or next to a wall (GasRooms.Touched),
  not after any edit in its box: a ring's box is the whole station.
- The 200 m x 100 ring's hall (--benchroom 200,100): 2,464,865 cells, 298,499 walls. Filled at once 0.55 s (was 1.0 s), 21 MB (was
  203 MB, before the index's ~100 MB). Formed from a valve a piece a frame: 282 frames (4.7 s at 60 FPS), worst frame 12.6 ms; a block
  put in it: filled again in 289 frames, worst 5 ms, the room as it was meanwhile.
- The demo's glass (ceiling strip, hub and spoke) holds 0.3 bar of difference: at 1 bar against space it blows out. Stronger windows
  would be a new block.
- SeamTest: a valve in the 60 m demo hall's floor forms one room of 20,747 cells holding air; an edit away from it fills nothing again, a
  block put in it does, a ceiling plate broken makes it leak.
- Editing in the 200 m hall (--benchroom 200,100, 60 FPS, 2 ms of filling a frame): rooms look for edits once a second, then fill the
  whole room again: a block put in it shows in the room 287 frames later (~5 s), one broken 354 frames (~6 s), a ceiling plate broken
  starts the leak 287 frames later (~5 s), worst frames 5 ms (17 ms the frame a room starts leaking: its holes counted over all its
  walls). Meanwhile the room is as it was. Next: local updates (a hole leaks at once, a block in or out changes one cell), the whole
  fill only when a change can split the room.
- Local updates (2026-12-07): every frame (GasRooms.Work, and each tick) the edits since the last frame are settled in the vessel rooms
  they touch (a cell, wall or inner block of the room, or next to a wall), where they are (GasRooms.LocalEdit):
  - a cell of the room changed: it stays if air still gets in from the room, else it leaves and is a wall; the room's cells round it must
    still reach each other (a search through the room, up to 20,000 cells: next to a block in an open hall a few dozen);
  - air let in (a wall broken, a door opened): a fill from there through what is not the room's yet: open space, and the room leaks at
    once; a closed space, and it joins;
  - a wall changed: what it carries (or inside now), and the walls next to it.
  The whole fill only when that can't settle it: the room may have come apart, it reaches another room's cells, more than 20,000 cells,
  a pool in it, rooms joined into it, or it is leaking (a hole plugged). Planet rooms as before (filled again after an edit in their box,
  once a second: at most 20,000 cells). Walls that carry are kept by cell (Fill.Barriers), cells with a block air passes in Fill.Half;
  the weakest wall is looked for again only when a wall changed what it carries.
  In the 200 m hall: a block put in it, broken, or a ceiling plate broken (leaking) all show the next frame; 0.6 ms, 1.3 ms, 0.8 ms
  (7 ms the first time, compiling). SeamTest: in the 60 m hall the next frame a block is one cell less, broken one more, a broken
  plate leaks, nothing falls back to the whole fill; a block cutting a one-cell corridor in two does.
- Holes plugged at once (2026-12-07): a leaking room remembers its holes (GasRoom.HoleCells: the cell a local update found air going
  out of, or the walls air gets into when a whole fill found it open). After every frame's edits on its vessel each hole is looked at
  again (GasRooms.Recheck): plugged where it is, it is a wall again; shut off further out, the pocket behind it joins the room (a Grow
  from it that stays closed); still out to space, it stays. None left: closed again that frame with the gas it kept. Two holes count
  as two (the leak's rate). Fixed with it: a whole fill that found a room open counted as holes every wall cell air can be in, so a
  room walled with plates (a plate fills only its face's side) had a hole for every plate: now only walls air gets into from the room.
  In the 200 m hall: a ceiling plate broken leaks the next frame, put back it is closed the next frame (0.6 ms).
  SeamTest: a broken plate put back closes the hall's room the next frame with its air; two broken leak through 2 holes, one back
  through 1, both back closed; nothing filled the whole room again; a corridor's broken end shut off one cell further out joins it.
- Reinforced glass (2026-12-07): block 251 / item 343 "reinforced_glass", glass with a steel wire mesh (its own texture), 3000 kg,
  hardness 3, pressure_rating 3 bar (plain glass 0.3: it blows out at 1 bar against space). The assembler makes it from 2 glass and a
  steel rod. The ring demo's ceiling strip, hub and spoke are reinforced glass: its hall holds 1 bar against space (the weakest walls
  then its aluminium plates, 1.5 bar). World "Ring Station" made with it.
- How many spokes: four that meet the band cleanly, along the vessel's +x, -x, +y and -y through the ring's axis (a vessel has one
  straight grid; along an axis a spoke's square end meets the band's inner face evenly). Straight cells can touch the band anywhere and
  hold on across the seam, but a spoke at another angle is a staircase of cubes with gaps against the curved face. More clean spokes
  would need straight sections with their own turned grids.

**Step 4 done (2026-12-07): the Ring Frame.**
- Block 252 / item 344 "ring_frame" (behaviour ring_frame, Vessels/RingFrame.cs; screen "ring_frame"; turned any way, its face shows a
  ring). The assembler makes it: 16 aluminium plates, 8 steel rods, a circuit board. Allowed on vessels.
- On a vessel's straight cell, its face north or south (a vessel's ring turns about its z): the ring's axis through its middle, the
  band centred 2 cells in front of its face; outer face at radius + 0.5 m, so the band's inner face meets the grid's cell faces and the
  spokes' square ends meet it evenly.
- Screen: radius (30-2000), width (3-400), layers (0: 10 % + floor and ceiling), 1 / 2 / 4 spokes, windows, FREE (the game's creative
  rules, the default) or USE MATERIALS; the plan (cells round, height inside, rpm for 1 g, spoke length, cell widths), the bill of
  materials (plates, reinforced glass, mass), what it has (its 18 slots and every chest on the vessel), status, BUILD / STOP and a
  progress bar. Settings lock once it has started.
- What it builds: inside = the hub's (3 x 3 x 3 in front of its face) and the spokes' (3 x 3 across, along +x, -x, +y, -y out to the
  band). Its walls are every straight cell touching the inside (edges and corners too, so walls share faces: one piece), short of the
  band: one face on the inside = an aluminium plate on that face, two or more (where spokes meet the hub) = reinforced glass; the spokes'
  last ring against the band is glass too (the opening is a little wider than the spoke: narrower cells). The band as the demo's (plate
  walls, floor and ceiling, a reinforced glass window strip), the ceiling open over each spoke's inside and glass round the opening.
- Order: from the frame out through the hub's and spokes' walls (a search through them: each block touches one before it), then the
  band round from the first spoke: the vessel stays one piece. 400 blocks a tick. A cell already taken is left as it is.
- Refuses: not on a vessel, on a ring's band, its face not north or south, spokes in a ring under 7 wide, a vessel with another ring,
  the ground nearer than the radius + 100 m (it is built in orbit).
- Decided: no scrap for hand placing. A ring cell holds a whole block's mass however narrow (step 1), so it takes a whole block too.
- RingFrameTest: a 40 m ring 9 wide, 4 spokes: 8,659 blocks in 22 ticks, one piece; a valve in the hall closes one room of hall, spokes
  and hub (8,381 cells); facing north with 1 spoke, and 2 spokes without windows, likewise; the refusals; with materials it waits
  halfway when the chests run out and with more finishes, using exactly its bill (7,839 plates, 820 glass); its screen's labels,
  number box and buttons.
- `--demoframe NAME [--built]`: a station core in orbit (a 5 x 5 deck) with a Ring Frame facing south, the player floating in front of
  it; --built: built already (60 m, 11 wide, 4 spokes: 16,159 blocks, 6.1 kt), the player in the hall.

**Step 5, first part (2026-12-07): the bearing joint.**
- Block 253 / item 345 "ring_bearing" (behaviour ring_bearing, Vessels/Bearing.cs), 2.4 t; the assembler makes it from 8 bearings,
  4 steel plates and a circuit board. Right click engages it: it must be on a ring vessel's hub within 1 m of the ring's axis, its face
  along the axis (north or south), with the spine built on its face. A dry run first: from the cell past its face everything reached
  without crossing it must not reach the ring's side (else "only the bearing may join them"). Then the station is cut in two at that
  face (VesselSplit with the cut a decoupler makes, no push): the ring (with the band, the hub and the bearing) and the spine.
  Right click again: BRAKED / FREE. HUD: the ring's rpm against the spine, the spine's own.
- The joint (Bearing, Bearings.Step in place of the spine's own steps; the ring has none of its own):
  - one body for the motion: the pair's centre of mass, all the mass, both vessels' engines and thrusters (VesselPhysics.Burn, now its
    own function); on rails as one; no air drag or ground contacts (stations live in orbit);
  - turning: L = I' w + a Hr about the pair's centre of mass, I' the pair's inertia without the ring's about the axis, w the spine's
    spin, a the axis, Hr the ring's angular momentum about it; d/dt L = T gives I' w' = T - a Hr' - w x (I' w + a Hr): the spinning ring
    is a gyroscope; Hr' is the ring's own thrusters' torque about the axis plus the brake's;
  - FREE passes no torque about the axis: the spine's SAS (reaction wheels of both) stops the spine and the ring spins on; BRAKED eases
    the rate between them out over 20 s (on it they count as mu = Is Ia / (Is + Ia): mostly the spine taken up to the ring's spin);
  - the ring is put where the spine and the angle between them say every step (Bearing.Place): its axes, place, velocity, spin and
    spin-up, so felt gravity, riding and drawing see an ordinary turning vessel;
  - coasting: nothing burning or steering, the spine not turning, the brake idle: one step however long, the ring turning on.
- Docking: a bearing's ring or spine keeps its grid (the other vessel comes into it); docking ring to spine refused; the joined
  vessel's spin is left as the pair's. A joint lets go when either vessel or the block is gone. Saved in vessels.json ("bearings").
- BearingTest: a 40 m ring built by a Ring Frame, a spine (column, reaction wheel) past a bearing in the hub's front wall. Spinning
  at 1 g as one and engaged: two vessels, angular momentum the same (2e-16). FREE: the spine stopped, the ring on at 4.76 rpm, 9.81 m/s^2
  at its floor. An hour of time warp: on rails (the orbit's energy to 4e-14), the ring turned on at its rate (6e-14 rad). BRAKED:
  turning together in 2 minutes, angular momentum to 4e-15. A ship docks at the spine's end: the spine takes it and keeps the bearing.
  Saved and loaded the same. Refused with nothing past it and off the axis.
- `--demoframe NAME --spin`: the 60 m ring built by its frame, a spine (column, reaction wheel, docking port) past an engaged bearing,
  the ring at 1 g (3.88 rpm), the spine still; the player standing in the hall (9.66 m/s^2 at the feet). World "Ring Spinning".
- Next (step 5, second part): walking and air through the bearing between spine and ring (a passage that turns; the player and items
  riding the spine or the ring as they cross; rooms that meet at a turning seal).

**Step 5 done (2026-12-07): walking and air through the bearing.**
- The bearing's seal plane: across the axis at the block's far face. Engaging cuts every face crossing it within Bearing.Seal (3.5 m)
  of the axis (a dry run first: the spine is what is reached from its side of the plane without crossing it there; it must not reach
  the ring's side). The block may be anywhere within 3 m of the axis in that plane (in the hub's wall, off the passage).
- Air (BlockPos.TryStep -> Bearings.Across): a straight cell's face on the plane, facing the other side, within Bearing.Pass (1.5 m) of
  the axis is the passage: the step goes to the other vessel's cell at that spot (its face against this one worked out from both's
  axes); from there to 3.5 m the seal: the step gives BlockPos.Sealed (a core cell far from anything: a wall of nothing). Within 1.5 m
  the inside of a 3 x 3 passage meets the other side's inside at any angle, so a room through it stays the same room as the ring
  turns (no edits, no fills again). A room through a bearing holds two vessels' cells; GasRooms.Touched looks at every vessel's edits.
  Engaging fills the rooms of all vessels again (GasRooms.BearingChanged).
- Walking (Riding) and items (EntityRiding): near the plane the other half's blocks count in the collisions; past the plane near the
  axis the player (their middle) and items ride the other half (the player's floor kept: the nearest axis to the up they had).
- Ring Frame: BEARING + SPINE (on its screen): the hub's front opens into the spine's vestibule (3 x 3 inside, RingFrame.Vestibule = 6
  long, its walls from the inside as the hub's), the Ring Bearing in the hub's side wall at the plane, a docking port on the vestibule's
  end (outside, facing out) and a reaction wheel on its side (outside); built, the bearing engages and the spine's SAS goes on.
- BearingTest (more): refused 4.2 m from the axis; a frame with its bearing builds and engages (ring 7,676 blocks, spine 123); a valve
  in the hall closes one room of hall, hub and vestibule through the passage (7,820 cells), and turned 0.65 rad round it fills to the
  same closed room; riding the ring, the spine's wall past the plane is solid; floating along the axis the player goes from the hub into
  the vestibule riding the spine, stops at its end wall, and comes back to the ring.
- `--demoframe NAME --spin [--inhub]`: built with its bearing, the ring at 1 g (3.88 rpm), the spine still; --inhub: floating in the
  hub looking through the passage (the vestibule seen turning against the hub). World "Ring Bearing".
- Not yet: one bearing a station; a pair gets no air drag or ground contacts; the docking port leads nowhere inside (a docking hatch on
  the vestibule's end would let crews in).

**The gravity climbing to 100 m/s^2 (2026-12-07), fixed.** The bearing pair's velocity was made again every step from the two vessels'
(mass-weighted): a ring whose centre of mass is a little off its axis carries a velocity turning round with it (w x its offset), so
every step added that to the pair's, and the orbit (on rails, started again from it) took a kick turning round once a spin: summed
over hundreds of frames a second it shook the station out of orbit (one save climbed to 239 km, another fell 62 km into the planet),
and the gravity felt aboard with it. Now the pair's centre of mass's velocity is the joint's own (Bearing.Vcom): kept, advanced on its
orbit, saved; made from the vessels only when it forms (or a save from before it was kept), and a ship docking adds its momentum.
`--benchspin [min] [hz] [--lopsided]`: 20 t on one side of a 60 m ring, 600 steps a second: the orbit's energy 27 % off after a minute
before, 2e-16 after. BearingTest: a lopsided ring 10 s at 600 steps a second keeps its orbit to 3e-16. Saves made with the bug keep
their wrecked orbits.
- Loading aboard: the world saves which vessel the player rides, where in its grid and which way up, and loads them back there; before,
  loading started them in free flight, whose push out of blocks (with the planet's up) shoved them out of cramped rooms (out of a ring
  station's hub through the bearing's seal plane).

**Step 6 done (2026-12-07): spin-up autopilot and balance readout.**
- Ring Frame RCS + FUEL: two RCS thrusters by each spoke's outer end outside its walls, nozzles either way round (spin up and down);
  liquid hydrogen and oxygen tanks along the spokes' sides from the hub out, the same on every spoke turned with it (the ring
  balanced), as many as 1 g takes with a fifth more: Ia w / (arm Isp g0), the thrusters' number doesn't matter; or as many as fit.
  The frame now gives the blocks it puts their block entities (a tank's propellant), and puts a second bearing block opposite the
  first (2.4 t each: the ring balanced).
- The Ring Bearing's screen (right click once engaged): its state (the ring's rpm and gravity at the floor, the spine's rpm), the
  gravity wanted (g), SPIN UP / STOP SPIN-UP, FREE / BRAKED, the autopilot's progress (torque, time left) and the balance.
- The autopilot (Bearings.AutoStep, each step): the ring's RcsTurn along its axis toward the target spin (its absolute spin: what the
  floor feels), easing off over the last 2 %, stopping within 0.02 %; the spine's SAS holds the spine. No push about the axis: says so.
- Balance (Bearing.Balance): the ring's centre of mass off its axis (kg m: what a counterweight must make up), which way (the ring cell),
  how much the hub shakes (that over the pair's mass), the counterweight to put on the floor opposite (t), and how far the axis is from
  a principal axis of the ring's inertia (it wobbles).
- BearingTest: built with RCS and fuel, a 40 m ring 9 wide with 4 spokes has 8 thrusters and 92 tanks (30.6 t; 1 g takes 27.3 t with a
  fifth more), balanced; the autopilot spins it to 0.100 g in 3.5 h of game time with 7.3 t of propellant, the spine still, and
  stops; 10 t on one side reads "Off balance: 421 t m ... toward cell 12", the counterweight "10.7 t on the floor by cell 139", and
  that much there balances it (0.00 t m). The 60 m ring to 1 g: about 23 t of propellant, about 10 hours of game time.
- Worlds: "Ring Spin-up" (60 m, bearing and RCS, still: the player in the hub facing the bearing: right click it, SPIN UP);
  "Ring Bearing 2" (already at 1 g, the player in the hall).

**Step 7 done (2026-12-07): the ring station whole.**
- Ring Frame with BEARING + SPINE: the vestibule's end wall now has a 3 x 3 opening with a Docking Hatch (docking_hatch_3, put in once
  all is built, as a player inside looking out would; closed it seals) in place of the 1 m docking port outside: a ship docks there and
  its crew comes in through both hatches, the vestibule and the bearing's passage.
- `--demoringstation NAME` (Diagnostics/DemoRing.cs, RunRingStation): the 60 m ring 11 wide built by its frame with 4 spokes, windows,
  its bearing and spine, RCS and fuel; 4 beds and 4 chests in the hall by the spawn; the Ferry (DemoStation.BuildFerry) docked at the
  spine's hatch, both hatches open; air at sea level behind a valve in the hall's floor: one room of 22,538 cells (hall, spokes, hub,
  vestibule, the Ferry's cabin) at 1.013 bar; the ring at 1 g (3.88 rpm), the spine still. 16,338 + 229 blocks, 6.27 kt. Two minutes in
  the game: 9.66 m/s^2 walking, AIR 1.01 BAR (SEALED ROOM), the orbit steady. World "Ring Station Full".
- BearingTest: a ship docks at the frame-built station's Docking Hatch (the spine takes it, keeping its bearing); both hatches opened,
  its cabin is one room with the hall through the bearing's passage (7,864 cells, 1.0 bar).
- The ring station's plan (steps 0-7) is done. Left for later: more than 4 clean spokes (spokes with their own turned grids); more than
  one bearing a station; air drag and ground contacts for a bearing pair; an airlock module on the ring (the station demo's Airlock
  Panel works on any vessel); animals walking aboard.

**The joint closed at every angle (2026-12-07).** The hub and the vestibule each have a square 3 x 3 passage. When the ring had turned
45 degrees against the spine, the two squares no longer lined up. Each square's corners then faced the other side's wall plates, and a
plate covers only part of its cell. Through the rest of those cells you could see out into space. Now the Ring Frame builds the
hub's last ring of wall (o = 4) and the vestibule's first (o = 5) from whole tank_wall blocks, a collar out to 2.5 m, with the two
bearings still in it. Wherever the ring stands, each point of the seal plane is passage on both sides or a whole block on one.
BearingTest checks that at 0-75 degrees from 1.5 m to 2.45 m out: 0 of 41,040 points are open to space. With plates there, as before, 18,446 were.
The demo worlds Ring Station Full, Ring Spin-up and Ring Bearing 2 were built again with the collar. A ring built earlier keeps
its plates: replace the 5 x 5 rings of plates on each side of the bearing with tank walls.

**Walking round a ring (2026-12-07).** Aboard, the player moved one of the vessel's axes at a time (x, y, z), each blocked on its own.
Across a ring (along z) the floor runs along an axis, but round it the floor slants against x and y (45 degrees an eighth of the
way round). There a move along x or y went partly into the floor and was stopped, so the player stuck or crept. In a ring the
player now moves along its own directions: up, round it and along its axis. A step round it may lift the body up to
`Riding.RingRise` (3 cm, under a plate's thickness) to go on over the floor, which curves up ahead and rises at each cell's edge.
RingTest walks 2 s each way from 8 places round the spun demo hall. It now goes 8.3 m from every one (before: 0.0-5.8 m).

**Crossing the bearing while the ring turns (2026-12-07).** Crossing the seal plane put the player on the other half with up snapped
to that half's nearest axis. The halves are turned against each other, so that could be 45-90 degrees off, and the body swung
about its feet into the passage's wall. Board's Unstick then moved it up to 2.5 m up or down, sometimes through the floor to
outside. The crossing also worked out the new velocity from where the body was last frame (the station had moved on hundreds of
metres since), so it flung the player at up to ~27 m/s. Now:
- `Riding.Cross` turns the body about its middle to the other half's way up nearest the old one, or the next nearest that fits
  (checked every 5 cm up the body). It never calls Unstick. Where nothing fits yet it stays on this half and tries again next frame.
- `PushOut`: the other half's walls turning into a body standing across the plane push it out the shortest way (back to its own
  side, in toward the axis, or up), never through its own half's walls.
- `Funnel`: a step blocked only by the other half's lip (where the two square passages don't line up) slides in toward the axis.
- Leaving a ring's "up toward its axis" mode (within 3 m of it, where the hub meets the spokes) turns the body only where it fits.
BearingTest floats back and forth through the passage 16 times from all over it with the ring turning at 0.4 rad/s. All 32
crossings go through: no step inside a wall, the body's middle never more than 1.78 m from the axis at the joint, 3.1 m/s at
most. Before: 783 steps in walls, out to 4.29 m.

**Cables and pipes across the seam (2026-12-07).** The ring's cells are narrower than the spoke's (0.87 m against 1 m), so steps
across the seam are not one to one. Down the middle of a spoke, a spoke cell and the ring cell under it step onto each other. At
the spoke's edges they don't: a ring cell's step toward the axis lands on a spoke cell whose own step lands on the next ring cell.
Cables (their arms and the power network's search), gas pipes and water pipes found neighbours by stepping only, so through such a
pair they joined from one side only: an arm on one cable and not the other, and a network that depended on where its search began.
Neighbour updates on vessels already used the two-sided `Vessel.Around`. `BlockPos.Touching` now gives a cell's neighbours with the
face each touches: the six steps, plus by the seam the other grid's cells whose step lands here. ConnectingBehavior, EnergyNet's
network search, the gas pipe network and the water pipe ends all go by it. SeamTest cables a battery to a battery across the seam
in each of the demo spoke's 6 columns and through each of the 22 lopsided pairs at its edges: all one network, both arms out.
Before: 0 of the 22 pairs had both arms. Hanging wires between anchors still cross anywhere.

**Power across the bearing, ladders, the frame's fittings (2026-12-07).**
- *Slip ring.* The Ring Bearing blocks and the new Slip Ring block (a whole copper-ringed block) carry power: tags energy_cable and
  energy, rated 12.6 MW (65,536 at HV). Every contact (bearing or slip ring) on one half by the seal plane is joined to every
  contact on the other half (`Bearings.Contacts`, used by EnergyNet's network search). The network doesn't change as the ring turns.
  Engage marks the networks changed.
- *Ladder* (new block). Real rails and rungs (boxes, no collision), with four facings round its own up and any way up. Its top
  follows the way the player stands (ladders always use upright, floating too), so up a spoke its rails run toward the hub. The
  vessel mesher lays textures out along a cell's axes, so a picture of a ladder on a turned panel would show sideways; real boxes
  turn. Riding: at a ladder (within 15 cm of the body) forward or jump climbs at 2.5 m/s, sneak goes down, and nothing held stays
  put. Climbing moves along the ladder itself, not straight at the ring's axis: up a spoke off its middle those lines meet at the
  axis and the body drifted off the ladder. The hands hold against Coriolis.
- *Collision aboard.* The body is tested every 0.2 m up its height (was 0.6 m: a 25 cm cable could slip between). In a ring, a move
  blocked along its own ways slides along the vessel's axes first, so a body falling down a spoke off its middle slides down the
  wall instead of hanging on it.
- *Ring Frame.* A POWER setting (off / copper / gold / diamond, default gold): the trunk runs round the back of the hub, down each
  spoke's back wall and down through the ceiling's opening to the hall floor. With a bearing, a cable from each bearing to the trunk,
  and two Slip Rings in the spine's collar across from them. Ladders up every spoke (in its corner round the ring, the same on every
  spoke so the ring stays balanced) and from the hall floor through the opening, placed 0.55 m off the spoke's middle so the head
  clears the opening's edge. The bill of materials lists ladders, cables and slip rings, and USE MATERIALS takes them from chests.
- Tests: a battery on the spine's slip ring and one on the trunk in the hall form one network, still with the ring turning;
  spun to 1 g the player climbs from the hall floor to the hub (36 m in 13.8 s) and back down; the frame's 66 spoke ladders and one
  placed by hand point at the hub, on the right wall. 472 checks.

**No wobble; a frame put back; the power setting (2026-12-07).**
- A ring vessel's centre of mass is held on its ring's axis (Vessel.CoM: the ring's Cx, Cy; only z is its own), and its inertia
  is made even about that axis (the two moments across it averaged, no products). However its load lies, the ring neither
  shakes nor wobbles, and a ship with a ring on it handles as if balanced. The bearing's balance readout now just says so.
  BearingTest: 10 t on one side of the hall, spun a minute: the hub keeps its place to 0.01 cm and the spine stays still.
- A Ring Frame broken and put back on a built station (on its ring, where the bearing has split the spine off, or on the spine)
  planned the station that was already there in the other vessel. It built it again, two blocks in every cell (the test without
  the fix: the spine grew from 122 to 7,960 blocks, 6,771 cells shared). Now BUILD checks what is left of the plan against every
  other vessel near (`RingFrameBehavior.Overlap`) and refuses, and while building each block is checked before it goes in (a
  vessel come near since: it stops). The vessel takes the ring's band only once that check passes.
- The plan is in two parts: the ring's shape (cached by its settings) and its fittings (ladders, the power trunk, slip rings). The
  power setting puts only the fittings in again: 2 ms on a 200 m ring 100 wide, down from about half a second. The other settings
  (radius, width, ...) still work the whole plan out again, which takes about half a second at that size.

**Spin engines (2026-12-07).** The frame's RCS + FUEL button is now SPIN: OFF / RCS (SLOW) / ENGINES. ENGINES puts vacuum engines
(110 kN, Isp 465) by each spoke's outer end, in rows of three along the axis each side, as many rows as a spin-up to 1 g in about
30 minutes takes (`SpinUpTarget`, at most 8 rows). A ring of 200 m, 200 wide, 40 layers (115 kt): 72 engines, 21 min, 1.34 kt of
propellant (with RCS: 32 days, 2.06 kt). Fuel depends only on the angular momentum, the arm and Isp, not on thrust.
- The bearing's autopilot has its own command, `Vessel.SpinTurn`: every engine on the ring whose push turns it the commanded way
  fires, RCS or main. The pilot's turn keys (RcsTurn) still light RCS only.
- The autopilot eases in from the torque its thrusters really give (`Bearings.SpinTorque`): flat out, then over the last
  `EaseTime` (10 s) in proportion to what is left, decided again every physics step (time warp too). Before, a least push of 2%
  of big engines overshot the target every step, and it rocked round it until the fuel was gone.
- Tanks: four spokes' tank columns met at the hub's corners (3 m out), so one cell was two spokes' tank. Those were counted but not
  put, and the RCS plans held less than they said. Columns now start clear of each other and stack up to 4 deep beside a spoke
  (light hydrogen takes thousands of tanks on a big ring). Propellant held is counted from the tanks put: what burns before
  either runs out.
- The frame's screen has two spin lines: the spin-up thrusters (how many, what kind, 1 g in about how long) and their fuel (how many
  liquid hydrogen and how many liquid oxygen tanks, what they hold against what 1 g takes). Engines are sized per spoke, each way:
  as many as the 30-minute target takes, at least one, in rows of up to three (the middle first). So a small ring gets 8, not a full
  row's 24. The demos `--demoframe NAME --spinup` / `--spin` build with SPIN: ENGINES. Engine Station (60 m ring, 4 spokes):
  8 engines, 84 H2 + 28 O2 tanks (35.9 t, 1 g takes 29.2 t), 1 g in about 5 min.

**Fuel lines (2026-12-07), always.** An engine or RCS thruster burns only what reaches it (`VesselPhysics.FuelGroups`): propellant
passes from tank to touching tank and along liquid pipes (single, dual, large; a run carries hydrogen and oxygen both), and an engine
takes from the tanks and pipes touching it. Each connected set of tanks and pipes is a fuel group; an engine burns from the groups
it touches. Decouplers are neither, so stages stay apart. Tanks and engines carry the tag "fuel", and liquid pipes connect to it, so
their arms turn to them (the water network still goes by "liquid_pipe" only). Stacked rockets (tanks on engines) work as before.
Plumbed: the launch rocket (8 pipes to the RCS by the pod and nose), the orbit shuttle (8, round the reaction wheel to the upper
RCS), the ferry (its two tanks joined behind it, runs outside to all 8 RCS), the spin test's dumbbell (a tank pair against each end
thruster), and the Ring Frame (on each side of each spoke a pipe along the tank column out to the spin thrusters, beside them and
across the gap row, and a bridge behind the spoke joining its two sides: one fuel group per spoke). The frame reconnects its
cables' and pipes' arms when built. Tests: an engine two cells from its tanks burns nothing, piped it burns, the pipe broken it
stops; every engine of the demo rocket (18) and ferry (8) reaches both propellants. Craft built before need pipes added by hand.
- Drag counts every block as a whole 1 m^2 face, so the launch rocket's 8 new pipes dragged like solid blocks: 2,003 m/s left in
  the parking orbit fell to 1,111 (the feed rule itself changed nothing: the same with the old one). The liquid pipes' drag_cd is
  now about their size (0.15; dual 0.2, large 0.4): 1,717 m/s left (the pipes' 300 kg on the upper stage). The cargo demo now
  takes 3.3 t (169 m/s left; 3.9 t is 483 m/s short).
- Worlds remade with fuel lines: Engine Station, Spinning Station, Ring Station Full (their Ferry piped), Launch Demo, Launch Demo
  Cargo (3.3 t). The old ones are in old_worlds_backup/before fuel lines (the eleven Launch Demo versions too).

## 19. Big rockets (decided 2026-12-07)

A Starship-sized rocket (about 5,000 t, mostly propellant) can't be thousands of 1 m tank blocks: too many to build, and each is a block
entity stepped every frame. And a rocket should be round. The plan, in order:
1. **Tanks as sealed spaces.** Any sealed space with a Tank Port in its wall is one tank of liquid hydrogen or liquid oxygen (later
   methane): its room's pool. One port, one fill level, any shape and size. Pipes from the port feed engines.
2. **Methane** (and a methane-oxygen engine): about a sixth of the volume of liquid hydrogen for the same mass, so big tanks fit.
3. **A thin hull skin.** A curved band like the ring's, but a few centimetres thick (not a 1 m layer), round the rocket's long axis: a
   smooth cylinder of any diameter from about 2 m up, with the cube grid inside right up to it (the cells it cuts through stay open).
4. **The Hull Frame.** Builds the skin (diameter, length), and round decks and bulkheads at chosen heights: disks cut exactly to the
   skin, so a bulkhead seals two tanks apart and a deck is a floor without gaps at its edge.
5. **Nose cones.** Multiblocks sized to the hull, a smooth shape drawn in code, hollow inside (a cockpit can go up there).
Needs along the way: several curved bands on one vessel (a round rocket docking to a ring station).

### Step 1: tanks as sealed spaces (2026-12-07)
- **Tank Port** (block 257, behaviour tank_port): a valve-like block (GasRooms.IsValve) whose room is a tank. Its screen: the
  propellant (liquid hydrogen or oxygen), the tank's volume and what it holds, FILL (creative: to the brim, no gas left) and EMPTY.
  It holds one liquid; changing the propellant of a tank with something in it is refused.
- **Liquid hydrogen** is a liquid block now (256, 70.85 kg/m3, like liquid oxygen), so a room's pool can hold it.
- **Engines** (VesselPhysics.FuelGroups): a port is a fuel-line end like a tank; an engine draws from block tanks and from the rooms
  of ports its fuel lines reach (PortTanks), in proportion to what each holds.
- **Mass:** a port's liquid is a lump of the vessel's mass (Vessel.SetLump), spread over its room's cells (middle and second moments
  worked out once per shape): the centre of mass and the inertia follow it. Updated at the start of each burn step (Burn); a lump of a
  port that left the vessel goes.
- **Breached:** a tank port's room keeps its pool when it opens (GasRooms.Spill skips it) and vents 5 % a second per hole.
- Test (TankRoomTest): a 3 x 3 box split by a bulkhead, 54 m3 of hydrogen and 27 m3 of oxygen behind two ports, an engine piped to
  both. Filled, 3.83 t + 30.81 t, the vessel's mass with them; burnt in empty space, 1,090 m/s for Tsiolkovsky's 1,090, oxygen to
  hydrogen 6.00 (the engine's mix); a hole in the oxygen tank's top vents it (30.8 t to 18.7 t in 10 s).
- Note: tank walls are heavy (the test's 3 x 3 x 10 box weighs 88 t): fine for small tanks; the thin skin (step 3) is for big ones.

### Step 2: methane (2026-12-07)
- **Liquid methane** (liquid block 258, 422.6 kg/m3 at 111 K; Propellants.Rho): a sixth of liquid hydrogen's volume for its mass.
  The Tank Port takes it (its third propellant), and there is a 1 m **Liquid Methane Tank** block (259) like the other two.
- **Methane Engine** (block 260, like Raptor): 2,000 kN in vacuum, Isp 327 s at sea level and 350 s in vacuum, 3.6 kg of oxygen a kg
  of methane, gimbal 15 degrees, 1.6 t. One block, though the real one is 1.3 x 3 m: a Starship-sized stage takes about 30.
- Test: the tanker with methane below: 54 m3 is 22.8 t (hydrogen 3.8 t); burnt with oxygen at 3.60, 1,105 m/s for Tsiolkovsky's 1,105.

### Step 3: the thin hull skin (2026-12-08)
- **RingBand.HullSkin(r, length, ax, az, y0)**: the ring's curved band made a hull's skin. One layer, 1/16 m thick (RingBand.Th; a
  ring's layers are 1 m), round the vessel's **y** axis (RingBand.Axis: the band's plane and along coordinates are a cyclic turn of the
  vessel's, so every ring formula works unchanged), from 2 m across (MinHullRadius 1 m: no narrowing limit, the skin is thin). Its
  cells are ring cells (x = RX + i around, y = 0, z = along the axis), so storage, saving, meshing, collision, picking, splitting work
  as for a ring. Saved with "hull": true.
- None of a ring's ways: the centre of mass is where the mass is (not held on the axis), the inertia is the real one, no ring up aboard
  (the six-axis floors as in any ship), no bearing or Ring Frame on it, and it takes **air drag** (each panel as the straight cell its
  middle is in: from the side a 9 x 12 m hull is about 117 m2 of Cd x area).
- **Hull Skin** (block 261, steel, 40 kg a panel: about 5 mm of stainless with its stiffeners) and **Hull Window** (262, 45 kg): the
  only blocks a skin cell takes; they go nowhere else. A cube drawn squeezed into the skin's thickness.
- **Inside**: the cube grid up to the skin. A whole block may not poke more than 2 cm into it (Vessel.CutBySkin), so the cells it
  cuts stay open (a 9 m hull: 44 whole cells a layer and 16 cut round them); outside it (fins) and past its ends blocks are free.
- **Sealing** (Vessel.Next): a step from a straight cell whose middle is inside the skin's circle to one outside (or back) goes through
  the skin cell there. So the space inside is closed by the skin: a room is the cells whose middle is inside (60 a layer at 9 m:
  about the circle's area). A panel out is a hole.
- Test (HullTest): 9 m x 12 m: 28 panels 1.008 m wide, 4.5 to 4.4375 m out, back and forth exact, solid only in its thickness; its mass
  the panels' (13.45 t; whole blocks would be 907 t), its middle where the mass is; placing rules; with square caps of tank walls and a
  Tank Port it is one 720 m3 tank (304 t of methane); a panel out leaks, back in seals; drag; saved and loaded; cut all the way round it
  comes apart in two.
- `--demohull NAME`: a 9 m stage (20 m methane tank, 12 Methane Engines) and a 3.7 m one (12 m, 4 engines) in orbit, windows in their
  skins. Their ends are stepped disks of tank walls: round bulkheads and decks are step 4.
- Not yet: one curved band a vessel (a hull docking at a ring station needs several); decks and bulkheads to the skin (step 4: the
  cells the skin cuts need blocks cut to it); the Hull Frame to build a skin in game (step 4: until then only the demo makes one).

### Step 4: the Hull Frame, round decks and bulkheads (2026-12-08)
- **Blocks cut to the skin** (Vessel.CutsToSkin: plain blocks, no machine or multiblock): in a cell the skin cuts they are trimmed to its
  inner face. Drawn (VesselMesh.CutBox: faces across the axis in 1/8 m strips, each a trapezoid to the circle; faces along it cut
  straight; the curved cut is against the skin, not drawn), collided with and picked (Vessel.PastSkin: not past the inner face). Their
  mass is a whole block's (a plate: 169 kg). Machines there are still refused.
- **Hull Frame** (block 263, behaviour hull_frame, screen 25): under the middle of a rocket's bottom, on a vessel (assembled on its pad,
  or in orbit). Its screen: diameter (2-18 m), length (3-150 m), a level with DECK / BULKHEAD / CLEAR, TOP: CAPPED / OPEN, BEST SPLIT,
  materials. It builds, bottom up: the skin (its axis up through the frame, from the frame's top), round caps, bulkheads and decks of
  aluminium plates on their cells' floors (the cut ones trimmed), so they meet the skin all round.
  - Tanks: the spaces between sealed levels (caps, bulkheads) with no deck. Each gets a Tank Port in its floor on the axis (liquid
    oxygen, then methane, alternately from the bottom); liquid pipes join them up the axis through the tanks below, to the frame, which
    is the hull's **fuel manifold** (VesselPhysics.FuelGroups: it conducts): engines against it or piped from it draw from every tank.
  - Crew spaces: those with decks; a ladder up through a hole in each deck (on the axis, or beside the fuel line).
  - BEST SPLIT: one bulkhead between oxygen below and methane above, their rooms' volumes as 3.6 kg of oxygen to 1 of methane (1.33:1),
    in the tanks' part (below a crew space's bulkhead, which stays).
  - Its plan text: the panels round, the cells a layer inside, each tank's volume and what it holds full, the bill of materials.
- **Rooms**: a flood fill stepping out of a vessel's box left a room open even through a face the cell's own block sealed (a plate on
  its outer side): now only through an open face (GasRooms.FloodSteps). The crew space under the top cap was "leaking" by that.
- **Liquid surfaces** in cells the skin cuts are trimmed to it too (MovingParts.AddTanks): a full tank's surface poked through the skin.
- **Tank Port and Hull Frame on vessels by hand**: the Tank Port's behaviour was missing from the blocks a vessel may hold (step 1: it
  could only be put on by code); both are allowed now.
- Test (HullFrameTest): a 9 m hull 26 m long, bulkheads at 8 and 19, a deck at 22: the plan (oxygen 456 m3, methane 640 m3, a crew
  space; 728 panels, 382 plates, 2 ports, 7 pipes, 3 ladders); built (1,123 blocks, 96 t); nothing drawn between the skin's faces but
  the skin, the deck covering the circle less its ladder hole (60.7 of 60.9 m2); the two tanks sealed apart and the crew space sealed;
  an engine against the frame drawing oxygen and methane from both at 3.6; BEST SPLIT below the crew space. HullTest: a plain block in a
  cut cell is trimmed (solid inside the skin, not past it), a machine refused.
- `--demohullframe NAME`: on a pad, a 9 m stage built by its frame: 30 m, oxygen to 13 m and methane to 22 m (1,088 t, full), a crew
  space with decks at 25 and 28 m and the pod, 8 Methane Engines on pipes from the frame (1,210 t, thrust to weight 1.26). Beside it a
  5 m frame not built yet (14 m, a bulkhead at 8 m): BUILD on its screen. Built there (headless) it settles on its pad.
- Not yet: nose cones (step 5: until then the top is a flat cap); one curved band a vessel; cut blocks weigh a whole block.

### Step 5: the nose (2026-12-08)
Not a multiblock after all: the hull's own skin goes on up into a pointed nose, so it is one smooth skin with the hull, any diameter, its
panels break one at a time, and it is hollow (a deck, a cockpit up there) and sealed with the hull.
- **RingBand.HullSkin(..., nose)**: the last `nose` cells along are a tangent ogive (RoutAt: the hull's radius at its foot, level with the
  cylinder, curving in to a point at its end; at least the radius long). Point, RingCoords, Inside, CellAxes (around, and inward and along
  tilted with the side: lit right), CutBySkin / CutFits / PastSkin (the radii over the cell's height), NearSeam all follow it. The panels
  at the top meet at the tip. Saved ("nose").
- **Sealing**: a step up (or down) from a cell inside the narrowing side to one outside it goes through the panel over it (Vessel.Next);
  nothing is inside past the tip (Inside). A straight cell inside a hull's skin is the vessel's inside however few blocks are there
  (Vessel.InHull, in Beyond): the empty top of a nose is not open space.
- **Trimmed blocks** up the nose: faces across the axis cut to the circle at their height, faces along it in 1/8 m strips narrowing up
  (VesselMesh.CutBox); a liquid's surface likewise.
- **Drag**: from along the axis a nose panel meets the air at a slant: its drag coefficient times sin^2 of the angle (Newton's), at least
  a tenth. A 2 x diameter nose: 20 % of a flat top's (15 against 76 m2 of Cd x area at 9 m).
- **Hull Frame**: NOSE: NONE / 1 / 1.5 / 2 x the diameter; levels go up into the nose (decks there are trimmed to it); with a nose the top
  needs no cap (TOP: THE NOSE), and the space under it is a tank or (with decks) a crew space.
- Test (HullNoseTest): a 9 m hull 20 m long with a 2 x nose (18 m): the profile (4.5 m at its foot level with the cylinder, to 0 at the
  tip, never widening), the 28 panels meeting at the tip, nothing drawn outside the skin, a deck 4 m up the nose trimmed to its 8.46 m
  circle (54.8 of 55.2 m2), the crew space up to 37 m sealed, its skin solid, and the drag from the front.
- `--demohullframe`: the 9 m stage now 22 m and an 18 m nose with the crew space and its two decks up in it (1,160 t, thrust to weight
  1.31); the 5 m frame to build has a 10 m nose.

### After the user tried the nose demo (2026-12-08)
- **Things aboard a landed rocket floated as in free fall.** The gravity felt aboard is gravity less the vessel's own acceleration, and
  that acceleration left out the ground's push: asleep on the ground it was right (asleep: plain gravity), but woken (a block broken)
  everything aboard was in free fall. Now the contacts' push is part of Vessel.Accel (Vessel.ContactAcc, smoothed over 0.15 s, at once
  when it wakes resting). Test LandedFeltTest: woken on the ground, 9.10 m/s^2 felt at once (gravity there 9.01).
- **It never went back to sleep and rocked on its corners** (9 m stage: 0.1 m/s, 0.01 rad/s for good), which slid the player about:
  each step moved it into the ground before the contacts stopped it, and the lift out of the ground fed the rocking. Now the contacts
  take out the speed into the ground before it moves (VesselPhysics.StepOnce), the lift is gentler, resting contacts don't bounce
  (only past 0.5 m/s), and a vessel that stays put (3 cm, a quarter of a degree) for a second sleeps. The 9 m stage settles in 2 s.
  Walking into the hull's side every way round, on a deck in the nose and on a tank floor, the player never gets through it.
- **The nose is one piece**: a seamless Hull Nose block (264, drops a skin panel) over all of it; breaking any of it takes the whole nose
  off (its panels back), a Hull Skin panel put on a nose cell becomes nose. The Hull Frame's BUILD, once built, becomes REPAIR: it puts
  back what is missing.
- **Trimmed edges are welded to the skin** (Vessel.AroundHold, for splitting): a block whose side crosses the skin's circle holds on to
  the block across it and the panels there, above and below; without it a deck's outer plates (held only through the skin) and a
  bulkhead at a nose's foot fell off when panels went.

## 20. The big ring station and the hull rocket that flies to it (2026-12-08)

The user asked for a world with a ring "200 radius, tall 20 %, 150 wide" on a still part with rooms and a hatch to go out, and a world on
the planet with the hull rocket finished and filled, that station in orbit, and an autopilot that flies the rocket there and docks; both
worlds on GitHub (demo_worlds/).

- **The station** (`--demobigstation NAME`, DemoBigStation.cs BuildBigStation): built by its Ring Frame: radius 200, 150 wide, 42 layers
  (40 m free inside: 20 % of the radius, with floor and ceiling; cells 0.79 m wide at the ceiling), 4 spokes, windows, bearing and spine,
  RCS and fuel: 496,000 blocks, 95.7 kt, built in 4 s. The ring's axis is across the orbit's plane (the docking axis along it: a ship
  holding still off the hatch feels the least tide there). The frame's docking hatch at the vestibule's end comes out and the still
  part goes on: a node (9 x 9 x 9 inside, tank walls, windows, chests, reaction wheels outside), an airlock on its side (two Pressure
  Hatches and an Airlock Panel: without compressors it vents the chamber and fills it again from the node), a habitat (7 x 7 x 11: four
  beds, chests, windows) and a 3 x 3 Docking Hatch in its end. Air: one room of 7,466,276 cells at 1.013 bar through the hall, spokes,
  hub, bearing passage, node and habitat. The ring at 1 g (2.12 rpm). World "Big Ring Station" (the player in the hall).
- **The rocket** (`--demoearthlaunch NAME [--demosecs S]`, BuildHullRocket): a Hull Frame 9 m across, 22 m of hull, a 9 m nose cut flat
  on top for a Docking Hatch (TOP: DOCK HATCH, below); oxygen and methane tanks up to a bulkhead at 11 (BEST SPLIT), the crew space above
  with decks at 14, 18, 22, 26, a ladder up to the hatch, a valve and air at sea level, the pod and two chests on the lowest deck; under
  it 8 Methane Engines and 16 reaction wheels; 8 RCS pods outside the skin (a hydrogen and an oxygen tank, 6 thrusters each). 654 t, 504 t
  of it propellant (methane runs out first: 54 t of oxygen left), thrust to weight 2.33, 4,870 m/s. On a pad under the station's orbit
  (the pad in its plane, the window 5 minutes after the world starts). The player sits in the pod. World "Earth to Ring Station".
- **A hull's propellant after loading**: a loaded room knows its cells again only when it is filled again, a slice a frame, and the
  station's 7.5 million cell hall shares those frames; till then a tank's liquid weighed nothing. The rocket took off weighing 159 t, not
  654 (and the launch autopilot took it for a light rocket). Now a tank port's room not filled yet is filled at once when its mass is
  asked for (GasRooms.FillNow from TankPortBehavior.Lumps), and the climb is chosen again each step on the pad with the tanks' mass
  brought up to date.
- **Seated, the player breathes the pod's cabin** (Breathing.Head: the pod's cell, not the chase camera's place, which was in vacuum).
- **G in the pod**: the launch autopilot (LaunchAutopilot.StartFromPod) to the nearest vessel in orbit with a free docking port like the
  rocket's; it waits on the pad for the window (time warp: . and ,), flies up, docks; G again gives the controls back. While it flies the
  pilot's keys don't steer (Pilot.Controls).
- **The autopilot and a heavy rocket** (headless, the whole mission docks at 3,080 s: liftoff 270 s, engines off at 71.9 km in a 66.5
  x 76.7 km orbit at 463 s, parking orbit 76.4 x 76.7 km with 1,176 m/s left at 841 s, transfer burn 13 m/s at 1,216 s, rendezvous from
  16 km at 1,996 s, standoff 2,766 s):
  - the climb by mass over drag area along the axis (ClimbFor): under 6,000 kg/m^2 the old climb; the hull rocket (11,100) turns to
    55 degrees by 30 km, at most 40 kPa, then straight into orbit (Direct): its engines burn on, steered by their gimbals, toward the
    climb wanted and the orbit's speed (no more: at full throttle the rest went along the orbit to escape speed) until the orbit's
    lowest point is out of the air. The old coast up from 40 km worked headless but in the game window left the rocket pointing up when
    the circularising burn was due (its wheels turn it round in about 90 s): it fell back. The launch window's drift with it 0.22 rad
    (measured). Saved with the mission.
  - its RCS helps turning (Aim sets RcsTurn, not while it translates: the two fought and held 0.5 m/s of noise); a ship whose RCS
    pushes under 0.02 m/s^2 uses the engine for changes over 0.5 m/s (its RCS stalled the last metre a second for minutes);
  - a slow turner (FlipTime over 30 s: the hull rocket's wheels take about 90 s to turn it round) plans its approach gently (d / (1 + d /
    300) s), plans again with half a turn's time left, keeps its engines toward where it goes between burns (ready to brake: it overshot
    by 2 km turning round), and goes back to the standoff point if it stopped more than 300 m off;
  - the docking autopilot comes in no faster than its RCS can stop it in half the gap (at 0.5 m/s the 250 t rocket sailed 10 m past the
    port: vessels don't collide), and backs out when past the port's face;
  - done when the target came into the rocket's grid (below).
- **Docking a hull ship at a ring station's spine**: both keep their grids for a reason (a curved band can't be turned, the spine holds
  the joint), so the spine comes into the ship's grid and the joint goes with it (VesselDocking.MoveSpine: the axis, the point and the
  ring's axes at angle 0 turned into the ship's grid; the ship is the spine from then on). The bearing now keeps the axis in the ring's
  frame too (Bearing.AxisR, saved as axis_r): the ring's side used the spine's axis, the same only while both shared a grid, and the
  passage check missed (the station's air went out through it). Undocking: the part at the joint keeps the spine's vessel and the bearing
  (VesselSplit.AtJoint), the pilot goes with their seat. Above a nose's top a hull's panels hold nothing (AroundHold, Welds): a ship docked
  on the hatch sat on the panels' ends and could not undock.
- **TOP: DOCK HATCH** (the Hull Frame's TOP button cycles CAPPED / OPEN / DOCK HATCH; with a nose POINTED / DOCK HATCH): the nose is cut
  flat 2.5 m out from the axis (RingBand Tip: the ogive through the top's edge, tangent at its foot; saved as tip), a cap of plates there
  with a 3 x 3 Docking Hatch put in once built, the crew space's ladder up to it. Needs a nose, a hull at least 6 m across and a crew
  space on top. REPAIR puts a broken-out hatch back.
- Test HullDockTest: a 7 m Hull Frame rocket with a hatch on its nose docks at a 40 m ring's spine, turned against its grid: the joint's
  point 0 mm and its axis 0 rad from where they were, the ring on at its spin; the station's air closes again (8,444 cells); both hatches
  opened, the cabin and the hall are one room; undocked, the station's part keeps the bearing and the rocket its hull.
  `--selftestone NAME` runs one self-test.

### Leaving the pod, plates while floating, a test world made fresh (2026-12-08)

The user: leaving the pod put them in the wall; floating, they slipped through plates (they are so thin); and a world with the demo
rocket and a command to make it again for testing.

- **Leaving a seat** (Pilot.Leave, Riding.SpotNear): the body goes aboard (in flight and on a pad alike) in the nearest place it fits
  that the seat reaches along a straight line through no block (every 2 cm), so never in a wall, through a deck or outside the hull.
  Looked for round the seat at its floor first (lifted up to 30 cm onto what is there: a deck's plate), then 0.5 to 2 m higher and lower,
  out to 4 m; the body stands as the pod does. Before, a few spots round the pod were tried against the planet's up with 4 heights 0.6 m
  apart (a plate between them was missed, and in orbit the planet's up is not the ship's), and boarding then pushed the body up to 2.5 m
  along the ship's up: through a deck. Where nothing fits, the old way. In the demo rocket: on the deck beside the pod, inside the hull.
- **Plates against a floating (or walking) body aboard**: Col tests points 12 cm apart across the body and 20 cm up it; a plate is
  6.25 cm. Moves go in steps under a plate's thickness, so a plate face on was stopped, but one edge on (the end of a wall, a deck's edge
  beside its ladder hole) could pass between the points and stand through the body. Now each step also tests the faces the body moves
  toward every 4 cm (Riding.ColMove: under 6.25 cm over the square root of 2, so a plate crossing a face at any angle, a curved skin too,
  covers one), and a body put somewhere or turned (ColFine: boarding, leaving a seat, B, the felt gravity turning it, the free camera's
  return) tests its whole surface so. Any plate through the body crosses its surface (a plate is wider than the body). Boarding inside a
  wall's plate now also moves the body sideways (up to 0.6 m) when up and down don't free it.
- **`--demorocket [NAME] [--play]`**: the Earth launch world ("Rocket Test" by default) made fresh: a world of that name --demorocket
  made before (it leaves made_by_demorocket.txt in the folder) is deleted and made again, any other is left alone. --play opens the game
  in it.
- Test SeatLeaveTest: a wall of plates lined up between Col's points (Col misses it, ColFine sees it): floating at its end the body stops
  at it (its front at 4.000); leaving the demo rocket's pod in orbit on deck 14 and from a pod next to the hull on deck 18: aboard, clear
  of every block, on the deck, inside the skin.
- **Walking onto a landed vessel** (in at a hatch, up a ladder): aboard it (Riding) once the feet stand on its blocks (Riding.StandsOn:
  any of the feet's points over a block within 6 cm), as leaving a seat is (PlayerPhysics.PlayerUpdate); the planet's walking tested a
  body against a vessel's plates only 0.6 m apart up it. Standing on the ground in a landed vessel's bounds the player leaves it
  (Riding.Tick). The user, by the top half of the rocket they had broken off (it lay toppled beside the pad), stood stuck: boarded on
  the ground in its bounds (first by being in them at all), they walked in its tilted frame, where the flat ground is a slope, and aboard
  there is no stepping up. A floor that is not level in a vessel's frame is also where a body slides (the user's sliding now and then;
  headless it never showed on the rocket's own decks: 864 spots, walking and letting go, awake on the pad, the ring's hall).
- Test LandedWalkTest: two stone walls leaning 25 degrees (asleep), the player on the ground between them: they leave it and walk 2.5 m
  in 0.67 s, not boarded again; standing on a landed slab's floor, walking boards it.
- **A hull's nose broken off** (Vessel.TrimHull, after any of its skin is broken: VesselSplit.SplitAround, Split): the curved band ends
  at the highest skin cell left (RingBand.Trimmed: what is left of a nose keeps its curve, its top flat at the radius there; no nose
  left, a plain cylinder; no skin, no band), so the blocks up there are plain cubes again, not cut to a skin that is gone, and machines
  go there again. The Hull Frame takes its own hull cut lower (RingBand.Holds): BUILD / REPAIR puts the band back whole and the skin on
  it. Saved as it is, loaded unchecked (a short nose's top can be wider than a nose may be built with). Only the top trims (the bottom
  would renumber every skin cell).
- Test HullTrimTest: the demo rocket's nose broken (252 cells): the band ends at 22 of 31, nothing above is cut, it loads back; REPAIR
  puts the nose back (all 1,548 blocks, the blocks inside it cut again); a nose cut halfway keeps its curve.

## 21. Vessels against each other (2026-12-08)

The user: "why don't two vessels have physics with one another, they just clip through each other". Never built (phase 6 of section
13: "vessel-vessel collision: not yet"); the ground contacts only ever tested a vessel's corners against the planet's blocks.

- **Which pairs** (VesselContacts.Find, each tick): bounding spheres within what they close in the tick plus 0.5 m; not two asleep, not
  the two halves of one bearing. Vessels in such a pair step together a step at a time (Tick splits a long tick: each vessel used to take
  all its steps before the next moved) and don't coast on rails (CanCoast).
- **Where they touch** (in each one's step, after its velocity is integrated and before it moves, beside the ground contacts; in orbit
  too): the outer corners of each (Info.Shell, 5 mm into their own cell, so faces flush against each other don't touch) inside the
  other's blocks (SolidLocal: straight cells, a ring's band, a hull's skin), both ways; a big vessel's corners only near the other
  (Info.ShellNear: its shell in 8 m boxes). The way out: along the other's six directions, the nearest free space among the ways back
  out of the corner's own open faces (the nearest of all at an edge pushed the two apart sideways; on through a thin plate's far side
  would let it through), measured to 2 mm.
- **The push** (projected Gauss-Seidel, 16 rounds): each point's total impulse never pulls; it aims at parting at 0.1 of how fast the
  point hit when that was over 0.5 m/s (a bounce), else at stopping; friction up to 0.8 of its push. Applying the bounce at each point
  in turn gave 28 % back, not 10. Both get it by their masses and inertias (momentum and angular momentum kept); the overlap pushed out
  by 30 % of the deepest point's depth over 5 mm a step, shared likewise. A vessel asleep or half of a ring station (95 kt) doesn't give
  (a wall; its spin's velocity counts); a hit over 1 m/s (WakeFrom) wakes a sleeping one. Resting on one asleep counts as resting (it can
  sleep there); against a station in orbit never (it would stop dead). A hit faster than a block's crash_speed breaks it, either side.
  Felt aboard like the ground's push (ContactAcc).
- Docking is unchanged: two ports touch and hold still, the contacts only stop them going into each other (the launch mission still
  docks). Not yet: corners only (two edges crossing like an X, no corner of either in the other, pass); a straight cell's 8 corners count
  for a plate in it (it collides like a full cube, as with the ground); a vessel faster than about 1 m per step through a thin part.
- Test VesselContactTest: a 3 m stone cube at 2 m/s into one twice its mass: momentum kept to 0.000 %, they part at 0.07 m/s; one into
  the other's corner off its middle turns it, angular momentum kept to 1 %; at 25 m/s blocks break; set down on a sleeping vessel it
  rests 5 mm into it and sleeps in 0.6 s; dropped from 4 m it wakes the one below.

## 22. A ring to live in: its systems (2026-12-08)

The user asked for the big station's ring to be made "not boring inside" (farms, fields, houses, apartment blocks, elevators, lakes, an
Earth-like feel; outside a hub with storage, a fuel depot, docking for ships and landers, solar panels powering the ring down its spokes),
signs, nuclear and ion engines, and a ship whose "entire" delta-v is about 2,000 m/s. The plan, agreed in chat: (1) the systems that
content needs, (2) new blocks, (3) the ring's four districts built by a command, (4) the hub, (5) the ship. The ring is now 200 m wide
(the user's number; it was 150): 623,000 blocks, 117 kt, one room of 9,986,276 cells, built in 6 s. This section is step 1.

- **A room's temperature** (GasRoom.Temp, saved as temp): the air's and its walls' together. Its heat capacity is its air (1,206 J/K a
  m^3) and 250 kJ/K a wall or block inside it: the station's hall is about 10^11 J/K, so it cools over days, not minutes. Heat in:
  everything electric used inside a vessel's room (EnergyNet.SettleStep: what a machine got, a battery's charge apart) and water
  freezing. Heat out: 0.02 W/m^2 K (HullU: insulated hull) through every wall that holds its air against the outside, to the outside
  air's temperature or space's 150 K (an average of sunlight and shadow). Open to space its air is gone and it takes the outside's
  temperature over minutes. A room on the planet is the outside air's temperature. Not yet: sunlight through windows, and the gas law
  still counts a room's gas at 293 K (the temperature decides what water does and what a heater's thermostat sees).
- **Heater** (new block; 24.5 kW): warms the room it stands in; right click sets its thermostat (10, 15, 20, 25 C, off).
- **Loose water on vessels** (VesselWater; the planet's water simulation never reached vessel cells): whole cells of water (1 m^3, 8
  units, 1 t: the vessel's mass like any block) that fall the way the gravity felt there pulls (a ring's band: outward, its cells' -y;
  straight cells: the vessel's felt gravity at its centre of mass, the nearest axis), run off edges, and go to the nearest place within
  16 cells where they can fall (a pile's top spreads, a puddle runs into a basin), so a lake fills its basin level to a cell. Under 0.5
  m/s^2 (free fall, a ring stopped) water stays put and falls again when there is gravity. Water blocked by water still moving is tried
  again each second until nothing moves. Moving into an empty cell is kept from the rooms' updates (nothing changes for them).
- **Ice, water, vapour** (VesselWater.Phase, once a second, a few thousand cells): by its room's temperature and pressure (outside any
  room, the outside's): under 0 C it freezes, giving its heat to the room (334 MJ a cell), so a lake freezes only as fast as its room
  loses heat and the room stays at 0 C meanwhile; ice over 0 C melts, taking that heat back. Below water's triple point (0.006 bar: a
  vacuum, a hall open to space) it freezes, all of it (really an eighth would boil off;
  since 2026-12-23 none does: the user's wish); ice in a vacuum stays ice (the user prefers it). Over its boiling point at the
  room's pressure it boils off into the room's air. A lake under ice finds its room through the ice above it.
- **Elevators aboard**: Guide Rails, Elevator Motor, Car and Stops work on vessels (a ring's band: up its layers toward the axis). The
  car's place and floor are in the motor cell's grid (Elevator.OverLocal); its floor is solid aboard (Vessel.SolidLocal while any vessel
  has a car); a rider aboard is carried along the motor cell's up in the vessel's frame (P.lp: the world point is a frame old and the
  vessel has moved since: 75 m a step in orbit); the cars move while the player rides a vessel too (Riding.Tick). Found on the way: a
  vessel cell has Core set (Elevator.Add skipped every vessel motor: InCore is the core); BlockPos.Center and the moving parts' boxes of a
  ring cell were not bent onto the ring; felt gravity for a ring cell's machines (WaterMachines.G) was along the vessel's y, not the
  cell's. Not yet: an elevator up a spoke (its rails can't cross the seam between the band and the spoke's straight cells, and a spoke is
  over the 96 rails a motor takes).
- **Propellant Pump** (new block; 2 t/s for 147 kW, first 500 kg/s for 4): moves one propellant (right click: hydrogen, oxygen, methane, off) from the tanks
  whose fuel lines reach its back into those whose lines reach its front and whose ports are set to it, to their brim. Docking ports and
  hatches now pass fuel lines on (VesselPhysics.ConductsFuel): docked ships are one grid, so a depot's line runs through the two hatches
  into the ship's tanks.
- **Burning under time warp** already works: a frame's game time is split into steps of at most 0.1 s (250 a frame), so 1000x burns in
  steps of 0.067 s; the warp backs off on its own when the steps take too long.
- Tests VesselLakeTest (a ring of radius 40 at 1 g with a sealed tube and a pit: 60 cells poured settle in its bottom layer; cooled to
  -5 C 27 cells freeze, as the heat says, and the room ends at 0 C; warmed they melt; weightless water stays and falls when spun again;
  a heater's 245 kJ warm the room by exactly that; in a vacuum the lake freezes whole), VesselElevatorTest (a
  car on a ring carries the player up 5 layers, aboard), FuelPumpTest (5 t of oxygen in 10 s through a docked pair; undocked it stops;
  it empties the depot's tank, nothing lost), and a burn in one 10 s frame in RailsTest (289.38 m/s, the rocket equation 289.48).

### Step 2: blocks (2026-12-09)

- **Building and street blocks**: white, grey and dark concrete (slab, stairs), plaster walls in five colours and a station wall panel
  (400 kg a cell: a wall cell is mostly air and board), red and yellow bricks (900: hollow), white, checkered and dark tiles, parquet,
  red and grey roof tiles (stairs for pitched roofs), Road Deck (plain, lane line, crossing) and Pavement Deck (600 kg: a road surface
  on a hollow deck), carpets, Lawn (light growing soil, 400 kg/m^3), Turf (half a block), Window (a glazed cell, 250 kg).
- **Light and sky**: Sky Panel and Sun Strip (500 kg: they are the ring's ceiling and side walls now; the sun strip glows), Ceiling
  Light, Lamp Post and Street Light (glowing; no power needed).
- **Furniture**: table, chair, sofas (four colours), kitchen counter, kitchen sink, stove, fridge, wardrobe, bookshelf, desk, TV,
  toilet, bathtub, bathroom sink, potted plant, park bench, trash bin, shop shelf, shop counter, vending machine, railing. Boxes
  models with a facing; their textures drawn by the build script (scratchpad tools/blocks_city.py), 16 x 16 with a little noise.
- **Signs** (Sign on a wall, Sign Post standing; SignBehavior): right click to write up to 4 lines of 24 capitals (Enter a new line,
  Backspace, Esc done). The text is drawn on the board's front, as large as fits, in the HUD's 5x7 letters made block textures
  (glyph_N); number "size" lets a builder's lettering run several blocks wide. The text is kept as the name of one of the block
  entity's numbers ("#txt:" + text: BlockEntity.Text), so every save format keeps it as it is.
- **Nuclear Engine** (333 kN, Isp 900 s in vacuum, 380 at sea level; liquid hydrogen alone; 10 t): its reactor makes 98.1 kW for its
  network between burns. **Ion Engine** (20 N, Isp 3,000 s, liquid argon; an electric engine: engine key "power", 417 kW at full
  throttle, about 420 kW, what 20 N at 29 km/s takes at 70 %): it pushes only as far as its network powers it (IonEngineBehavior,
  number "powered"). **Liquid Argon** a propellant (1,395 kg/m^3; a Tank Port can hold it). **Shadow Shield** (4 t; it shields
  nothing yet).
- Found on the way: a state change that doesn't change a block's sealed faces (a crop growing, farmland drying) no longer goes to the
  rooms (a ring's fields had its hall of millions of cells filled again and again), nor makes physics read the vessel again (Vessel.Ver3:
  only a change of collision or of a vessel part bumps Ver); a vessel weighs again only the block entities that can change mass (an
  inventory, a tank), not its tens of thousands of crops, every step (22 ms a frame); the moving-parts pass picks the signs, sprinklers,
  belts and blocks with moving parts out of all block entities when their number changes, not three times a frame (5 ms); vessels' loose
  water is drawn (vessel meshes left liquids out); an energy network takes up to 16,384 blocks (it ended at 4,096: the station's grid is
  more). Tests SignTest, EnginesTest.

### Step 3: the ring (2026-12-09)

`--demobigstation NAME` builds the station with all of it (DemoRingCity.cs, before its air goes in; 0.6 s for 700,000 cells). Ring cells
i round the ring (0 at the first spoke), k across, y up; the ground layer y = 1, people walk on y = 2. 1,090,000 blocks, 469 kt.

- **Ground and sky**: lawn everywhere, the main avenue round the whole ring (16 wide, lane lines, pavements, street lights every 12 m,
  benches, bins, trees), two outer ring roads, cross streets; the ceiling's plates are sky panels with a sun strip either side of the
  window strip, the side walls sky panels.
- **At every spoke** a plaza: a fountain, benches, lamps, trees, signs (SPOKE n, the districts either way), and a lift tower from the
  ground to a landing under the ceiling by the spoke's ladder (rails 37 high, a 3 x 3 car, stops at the ground and the landing), its
  motor cabled to the power trunk coming down the spoke.
- **The City** (after spoke 4, where the player starts): apartment towers either side of the avenue (9 floors of 4 m, a corridor, a lift
  and a ladder, four furnished flats a floor: living room, kitchen, bedroom, bathroom; doors left open; FLAT n signs; a roof garden),
  rows of shops (grocer, bakery, cafe... with shelves, counters, vending machines), a park with a pond.
- **The Farms**: fields of wheat, carrots, potatoes and beetroot round irrigation channels, grown, an orchard, a barn with hay, a
  farmhouse, two greenhouses, pumpkins and melons; orchards and meadows beyond the ring roads.
- **The Village**: streets of two-storey houses (pitched roofs, furnished, gardens with fences and a tree, a name sign), the water
  plant, the heating (heaters on thermostats), the batteries, a workshop, a warehouse of chests, a school.
- **The Lake park**: a lake 110 x 52 m, 2 m deep in the middle, a sandy beach, a pier; woods, meadows of flowers, a playing field.
- **Power**: a diamond cable trunk down every spoke (the Ring Frame's power 3), a main round the whole ring under the avenue's north
  pavement joined to every trunk, spurs to the halls, a cable up every tower's lift shaft to its motor.
- Every door is left open: a flat shut behind a door is a pocket with no air, and the hall's 1 bar blew its door and windows out one
  by one (each blow-out filled the hall's room again: the build took 5 minutes).

### Steps 4 and 5: the still part a ship (2026-12-09)

The user: 2,000 m/s for the whole ship: the still part, the ring and everything in it. Everything behind the hub turns with the ring,
so the drive is round the still part's spine (DemoStationDrive.cs):

- **The tank**: an annulus of Hull Skin 20 to 140 m from the axis (clear of the ring's band at 158 m, behind the spokes), from o = 8
  along the axis, as long as the rocket equation asks for the station's dry mass: 32 m, 1.88 million m^3, 133 kt of liquid hydrogen.
  Ships still dock at the axial hatch, down the clear tube through its middle.
- **16 Nuclear Engines** on its front face, on a ring of fuel line from its port 76 m out; an argon tank and four Ion Engines; a
  solar deck on top (50 large panels, 25 batteries) cabled to the spine's slip rings, so the ring's grid is powered from it; two 2 x 2
  Docking Hatches on the habitat for landers; a Command Pod in the node to fly it from.
- **The numbers**: 612 kt full, 479 kt dry: 2,169 m/s at Isp 900 s. 5.3 MN: 0.0087 m/s^2, the whole tank in 61 hours (3.7 minutes at
  1000x). Lit, the engines push the ring and the still part as one (the bearing carries the ring): 20 s give 175.3 mm/s, the rocket
  equation's.
- **Contacts between vessels in orbit** (VesselContacts, section 21): vessels step one after another (a ring station's halves in one go),
  so a rocket testing its corners against the station found it a step ahead: 30 m along its orbit at 1.5 km/s. Before the tank there
  was nothing 30 m off the docking axis; with it, the hull rocket stopped 8 m short of the hatch against a wall that wasn't there. Both
  are now taken where they were at the step's start.
  The launch mission docks at 3,079 s as before; the rocket's cabin and the ring's hall are one room.
- Test StationTest builds the whole station: the city (1,090,000 blocks, 473 signs, lifts at every spoke and tower, one sealed room of
  9.6 million cells), the drive (over 2,000 m/s), its power (the deck, the ring's heaters and every lift one network) and a 20 s burn.
- Not yet: the depot's oxygen and methane for docked rockets (the Propellant Pump and docking hatches carry it, but the hull rocket has
  no fuel line to its hatch); spoke lifts to the hub (the spokes keep their ladders); lamps lighting vessel blocks and a day and night
  of the sky panels; swimming in vessel water.

### Frame rate in the town (2026-12-09)

The user: why is the frame rate so low; compare with an empty ring of the same size. Measured headless at the spawn (Radeon RX 5700 XT):
the empty ring 236 FPS, the ring with its town 115, with the drive too 93 and 80 ms hitches. Per frame (ms), what the town added:

- **Weighing block entities every physics step** (Vessel.RefreshContents, 1.6 ms even in the empty ring: the Ring Frame's 6,700
  propellant tanks, then the town's chests): burning already takes its propellant's mass off as it goes, so a step weighs 256 of them in
  turn (VesselPhysics.MassSlice; an item moved by hand counts within a few steps). 2.7 -> 0.17.
- **The lake froze after loading**: a loaded vessel's rooms know their cells only once filled again (the hall takes 10-15 s), and its
  water, finding no room, took itself for in a vacuum: 6,600 cells froze or boiled, and each change started the hall's refill over.
  Water leaves freezing and melting alone while its vessel has rooms not filled yet (VesselWater.Phase).
- **A 20 ms hitch a second**: the rooms' once-a-second look found the weakest of the hall's 600,000 walls again; now only for a room
  with a pool (its level moves); for the others the fills and local updates look again when their walls change.
- **Machine steps** (10 a second, 6 ms each): the block entities that tick are kept in a list (EntityLists: made again when their
  number changes, one in it is gone, or every 2 s), only behaviours with an OnTick in it; farmland and crops tick once a second
  (TickEvery 10), a tenth of them each step, with a second's time; the rotation networks keep their parts' list the same way. 2.8 ms
  at worst.
- **The power network's flow** (Dinic over every block, 20 ms a step with the solar deck): a run of cables with two neighbours each is
  one node (the same flow goes through all of it, up to its weakest; CableFlow.Solver); the halls' machines stand in rows touching each
  other (one node a row) with a cable at the row's end, not a cable under every machine; the warehouse and school have none; the solar
  deck has 50 panels (22.1 MW in full sun; the ring takes a few hundred). 0.9 -> 0.07 ms a frame, 3.7 at worst.
- **Walking aboard** tested every lift car for every collision point: a car far from the point is skipped first (its motor's place in
  the vessel kept). 0.36 -> 0.17.
- **Signs on a vessel** are in its mesh (made again when their text changes: SignBehavior.Changed), not built every frame.
- Now: the empty ring 543 FPS, the whole station 364. Left: the hall's air room is filled again over the first 10-15 s after loading (2 ms
  a frame), and the hydrogen tank's room (1.9 million cells) at once on the first step (a 0.24 s frame while loading).

## 23. Animals aboard, only brought by the player (2026-12-09)

The user: animals should not appear aboard on their own, only when players take them there.

- **None appears by itself.** Natural spawning only finds the planet's ground; a vessel's grass, farmland and lakes never get animals.
  One aboard is always tame: on boarding its "natural" mark is cleared, so the thinning of wild animals never takes it.
- **Two ways aboard.** A spawner (sheep spawner, goat spawner...) used on a vessel's block puts the animal on that block, riding the
  vessel (Entities.SpawnOnVessel). An animal that walks onto a landed vessel's deck boards it (EntityRiding.BoardIfOn, after each move
  on the planet), so herding animals into a lander works; it leaves the same way the player does when it steps off.
- **The brain in the vessel's frame.** Everything the animal keeps (its goal, the water and grazing it remembers, a spot it could not
  reach) is stored in the vessel's frame: the vessel moves 1.5 km a second in orbit. The blocks it looks at are the vessel's
  (a ring's bent band too). Its facing is kept in the vessel's grid (Entity.LLook), so it turns with a spinning ring. Before it thinks,
  it is placed where the vessel is now: in orbit the vessel moves ~70 m between its ticks. Its weight is the felt gravity aboard.
- **Eating and drinking.** Grass, crops and other food blocks aboard are eaten like the planet's (grass -> dirt). Vessel water is
  whole cells (VesselWater): one is drunk away every 8 units it drinks.
- **Walking on a ring's floor.** A rider's move goes along the ring's own directions (round, along the axis, up), not the vessel's x
  and y, which both run into the curved floor. Standing on a floor, it steps over the floor's curve (a step's sag, step^2 / 2r) and
  seams a few mm high, like the player's walk.
- **On the planet, near a vessel**, an animal's collision uses the exact test (with vessels' blocks), not the planet-only fast path:
  it stands on a landed rocket's deck instead of falling through it.
- AnimalsAboardTest: a sheep's spawner on a spinning ring's grass (1 g) puts a sheep aboard that stands on the grass, walks 4.6 m in
  8 s and, hungry, eats 10 grass blocks in 40 s (food 0.65 -> 3.5 kg); on the planet a sheep put on a landed deck boards it and rises
  10 m with it.

## 24. Water, plants and items aboard (2026-12-09)

The user: flowers and grass aboard were upside down, the water didn't look like the planet's and didn't flow, and items wouldn't stay
on the floor.

- **Plants** (crossed sprites) in a vessel's mesh had their texture's top and bottom swapped (v ran 16 -> 0 up the quad where the
  boxes' sides run 0 -> 16): every flower, grass tuft and crop aboard was drawn upside down.
- **Water drawn as water.** A vessel's water was a block in its mesh: an opaque blue box. Its faces are now kept apart in each section
  (VesselMesh.Section.W, uploaded beside the blocks) and drawn in the water pass with the planet's water shading (ripples, the sky and
  sun reflected, see-through to its bed, foam), MovingParts.DrawVesselWater. The terrain shader's vessel water (uWt 1.25) is given two
  more push constants (uVO, uVA; the push constants are 64 bytes now, both backends): the section's corner in the vessel's frame, so
  each point's place in the vessel is known: its up (in a ring's band toward the axis, else the vessel's y) shapes the surface, and its
  ripples are found there, fixed to the vessel (at the world's point they raced across a ring's lake at its 44 m/s). It is lit with the
  planet's up like everything else aboard.
- **Water in levels.** A vessel's water cell holds 1 to 8 levels (eighths; its state, 0 = full; its mass with it, 125 kg a level). It
  falls into an empty cell whole and into a part full one as much as fits; where it can't fall it runs over an edge (half a step) and
  evens out with what is beside it: half the difference with water or an empty cell two levels or more lower; one level lower (a slope
  of a level a cell, which halving can't even out) a level goes to the nearest place two or more lower across that step (VesselWater.
  Lower: at most 64 searches of 4,096 cells a step). A column of water 4 m high runs out along a 40 m channel and is level to one level
  (1/8 m) in under 30 s; a bucket poured on a floor spreads to a sheet 1/8 m deep. Its surface is drawn at its level's height, a side
  only where it is higher than what is beside it. Water swapping with air no longer makes the vessel's physics be worked out again.
- **Buckets aboard**: break scoops from the first water cell aimed through, place pours into the cell in front of the face (up over it
  as it fills). Animals drink a vessel's water a level at a time.
- **No block entities anywhere** (a world with only a ship): the machines' step returned before the vessels' water moved.
- **The demo station's lake**: its 2 m deep middle stood a metre above the ground with nothing round it where it met the avenue (the
  bright wall of water in the shots): moved 10 m off the avenue and 4 m narrower, its sand bank round it all the way. The water on the
  fountains' columns is gone (it would run off).
- **Items off the ring**: items popped out of a block broken in a ring's band were put at the cell's numbers (x ~ 524,000), not its place
  on the ring: far off it, they fell away from the station, some "up". Now at the cell's middle on the ring. ItemsAboardTest: 21 popped
  and 16 thrown (with the spin, against it, across, up) all come to rest on a 1 g ring's floor and stay.
- **Flickering water** (the user): the water's reflections are searched for in the last frame's picture, from where the camera was then.
  Riding a ship in orbit the camera moves ~130 m a frame (with everything round it), so a vessel's water looked in the wrong places and
  its reflections flashed between the sky and whatever was there. A vessel's water searches from the camera now (gVW in the shaders):
  riding it, what is round the camera hardly moves between frames.
- **The lake's bottom flickered**: the water drew its bottom face over the ring's floor plates, whose tops (a 1/16 m plate at the top of
  its cell) are the same surface, and the water pass draws both sides: two faces in one place. Water draws no bottom over a block now
  (its bed hides it), and a side against a block that isn't an opaque cube (a plate, glass) a centimetre in.
- **Blocks placed into water** aboard push it out, as on the planet (the water isn't aimed at: the cell in front of the bed is the
  water's); "needs free cells" only for other blocks. In the player's way, the water is put back.
- **Ice as high as the water**: water freezes into ice of its levels (3 levels of water: ice 3/8 m high, solid that high only, drawn so),
  melts into as many levels, and freezes in a vacuum just so. Ice aboard weighs what its water did (125 kg a
  level; the block's own 917 kg made a freezing lake lighter).
- VesselWaterLevelsTest: the bucket, the collapsing column, the mass going with the water, scooping; held at -20 C the channel's water
  (2 and 3 levels) freezes into ice of the same levels, solid to their tops; warmed it melts back; a block placed into it.

## 25. Every machine aboard; walking up steps (2026-12-09)

The user: blocks like the coal generator couldn't be placed on a vessel; they should go on and work. And the player should walk up
stairs and slabs aboard.

- **Nothing is refused for being a machine now.** Vessels took only behaviours on a list (VesselAssembly.Allowed), each added once it
  worked aboard; the rest are on it now: shafts, gearboxes, motors, generators, millstones and sawmills, the mechanical pump, wind
  turbines, coal generators and the coal furnace, the industry machines, transformers, belts and extractors, miners, drains, springs
  and liquid turbines. Most needed nothing: they reach their neighbours through BlockPos (the rotation lines, belts and extractors,
  industry, power). What was the planet's only:
  - **Wind turbines**: their height factor read the planet's bands (on a vessel: its height over the planet), and a vessel's cell
    counted as the planet's core (no wind): BlockPos.InCore now. Indoors (a sealed room) still no wind.
  - **Water machines**: a water end can be a vessel's cell now (WaterEnd.V: its water in levels, VesselWater), beside a planet cell and
    a tank's pool: pumps, the mechanical pump and turbines move a vessel's water, through pipes too. A vessel has no water cycle, so a
    drain aboard empties into the vessel's water store (Vessel.WaterStore: its mass a lump, saved with it) and a spring aboard pours out
    of it: water is never made or lost aboard.
  - **Miners** aboard dig the planet's ground under the vessel (a landed vessel's drill rig, through a hole in its floor), from the planet's cell where the miner is;
    never the vessel itself. In flight: "nothing to dig".
  - **Power lines** to anchors on a vessel: the attach point bent onto a ring, saved with the vessel's id; a wire joins two anchors on one
    vessel or two on the ground (a wire to a moving vessel would stretch).
  - **Belts** carry a player standing on them aboard too.
- **Stairs and slabs aboard**: walking into a ledge up to 0.6 m high while standing (Riding.StepUp, the planet's PlayerPhysics.STEP),
  the body goes up onto it: the lowest lift with room over the head and the move free there; in a ring along its own ways too. Only
  while walking (a spin's sideways push into a ladder's wall had the body stepping up it). Animals aboard climb as high as they do on
  the planet.
- MachinesAboardTest: all 26 kinds placed aboard; coal generators, a motor, a shaft and a gearbox into a millstone (32 crushed iron ore)
  and a sawmill; a coal furnace (6 iron ingots) and a jaw crusher (16) in a sealed hall's air; an extractor and three belts (10 of 10
  ore arrived); a drain into the store and a spring out of it (no water made or lost); a miner in flight digs nothing; on the planet a
  miner on a landed deck digs 75 blocks under it into its chest, the deck untouched; a wind turbine on the landed deck makes 184 kW
  in a 12 m/s wind; the player walks up onto a slab (feet at 1.5) and up a stair (2.0) aboard a 1 g ring.

**The frozen lake (2026-12-09).** In the user's save the station's hall was at -1.3 C and its lake froze. Its air was 0.09 % less than
the demo's, nitrogen and oxygen alike: it was leaking, and still was when saved (--roomreport: a 1x1 shaft dug through the road deck
and the aluminium plate under it at ring cell i 390, z 160 let it out to space). A leaking room was
cooled to the outside's temperature (space: 150 K) with a 5 minute time constant whatever its size: the hall, 225 GJ/K of air and
walls, lost 21 C in that minute. Now the air that goes out takes the work that pushed it out (n R T) from the room's heat (GasRooms.Heat,
GasRoom.HeatMol): a minute's hole in the hall is a few thousandths of a degree, a small room emptied to space cools a lot. Its heaters
(5 MW when cold, the hall losing 1.5 MW through its walls) warm it back by 1.6e-5 K a second: a frozen hall takes about a day of game
time to thaw.
- **Water placed as a block** aboard goes on (a full cell, then it flows); other liquids are still refused.
- **Ice weighs what water does**: the ice block is 1,000 kg (its definition was 917), so a lake freezing or thawing changes no mass,
  aboard or on the planet.
- VesselWaterLevelsTest: water placed as a block (8 levels, runs out); a hole in the tube for 10 s lets 16 % of its air out and cools it
  0.064 K, its air's work exactly.
- **The HUD** under the compass gives the air's temperature, and in a room a second line: SEALED, NO LEAK or LEAKING (its holes, the
  nearest one's distance), the heat put in, what its outer walls radiate away, and what air going out takes. It had said 20 C over the
  frozen lake: Atmosphere.At gave the gas law's temperature (always 293 K), not the room's own (GasRoom.Temp).
  The first line's tag follows the room too: (SEALED ROOM) only with no hole, (LEAKING ROOM) while it leaks, (ROOM) while it is
  still being measured. It had said SEALED ROOM over a dug-out floor. Aboard, that line reads the vessel cell around the head
  (Riding.HeadCell): it had read the planet's sky at that point, so it said VACUUM in the ring's hall and never showed the room's line. The
  ABOARD line on the left no longer gives the air (its Air.Text knew only "in a room", never a leak): the compass line has it.
- **--roomreport NAME** (no window, nothing saved): a saved world's vessels and rooms, each filled again: closed, or where its air gets out.
  The big ring station is two vessels (the spinning ring and the still part on its bearing) with four rooms: the hall (with the spokes,
  hub, the bearing's passage, node and habitat: one room of 9.6 million m3), the airlock chamber (29 m3), the liquid hydrogen tank
  (1.88 million m3) and the ion engines' argon tank (27 m3). "Big Ring Station" rebuilt fresh for the user (their save in world_backups).

**The freeze digging a ring's floor (2026-12-09).** Breaking floor plates round one left it cut loose. The split after a break then
split the whole ring (VesselSplit.Split): besides the plate, 442 of the town's bits that touch nothing by a whole face (pitched roofs'
stairs touching at their edges, ladder columns, ceiling lights) became vessels, and every piece with a ring cell had the whole ring's
bounds (Vessel.Grow), so each piece's contacts went through the ring's whole shell, up to 400 steps a frame: the game hung (Windows
closed it). Now:
- **SplitAround** fills from each neighbour of the cut: the first stops once it reaches the others (the usual case); a fill that runs out
  is a piece that came loose and goes off alone (SplitOff); one past VesselSplit.Big (50,000 cells) is the main body. A hull's welds hold
  one way, so a hull keeps the old single fill.
- **A ring cell grows the bounds by its own place** (a cell's margin round it), not the whole ring: a whole ring still has the ring's box.
- **Debris by a big vessel** (VesselContacts.Debris, 64 blocks or fewer) is tested by its own corners only unless the big one's shell is
  already made (it was made again after each edit: half a second).
- --benchleak NAME I,Z (LEAK_ISLAND=1) digs a ring's floor headless and times each system a frame: the loose plate now splits off in
  70 ms and no frame after it takes over 33 ms. BreakOffTest: a deck's dug-round stone goes off alone, the deck's loose block stays; a
  ring plate's piece is 3 m round. "Big Ring Station" rebuilt again (the dug save in world_backups). 571 self-tests.

**Sliding back and slow frames walking on the ring (2026-12-10).** Standing on a ring's floor, each substep's fall into it was blocked
and then "slid" (the slide meant for a spoke's slanted wall): the part of the fall along the vessel's x (the floor's slant, about 1 % a
couple of metres off the bottom) was free, so the body crept along the floor and the fall speed into it was never stopped: it built
up to 55 m/s, so each substep took 20 blocked steps (up to 5 ms a frame headless) and the player slid back. Now:
- **A slide goes only where its free parts are at least half the move** (a spoke's wall at a slant); pressed into a floor it stops.
- **Riding.Tall**: a blocked move with a block in the body above a step's height (a wall) skips the 15 RingRise lifts and the 30
  StepUp heights (no such lift could free it): pressing into a wall went from 1-2 ms a frame to 0.4.
- **Halving stops at 1 mm** (Riding.Snug): standing, the 3 mm fall a substep takes 2 halvings, not 7.
- --benchleak NAME walk (WALK_TURN=deg) holds W from the save's player and times Riding.Tick: 0.2-0.6 ms a frame now, walking or
  pushing a wall. RingTest: standing 1 s at 8 places round a spun ring and pushing into its side wall, the body stays put. 572 self-tests.

**Light aboard: a ring's day and night, vessel shadows, lamps (2026-12-10).** The user: a day and night for the ring, real shadows like on
Earth, blocks that give off light; and the solar panels looked wrong.
- **Solar panels (and every moving part) on vessels** were not drawn: a vessel cell has Core set and MovingParts skipped core cells, so
  only a panel's posts showed. Now only the planet's core grid is skipped.
- **VesselLight** bakes each face's light into the vessel mesh from the cell it faces (a face inside its cell: from the cell beyond it
  that way when light passes there): outside (shade 108, the old 0.9) it is lit by the real sun, its shadows and the planet's (the shader's
  eclSE: the planet's shadow cylinder, not night by the planet's up); inside (under a ring's sky, i.e. below a block with "ring_sky" in its
  column, or in a sealed room) it is lit by the ring's sky instead: 120 + 54 x how open its column is to the sky (round a roof's edge a
  quarter less a column, out to 3); the sky's own faces (sky panels, sun strips) glow with the day (177). Block light 0..15 in the top 4
  bits: blocks with "light_level" (Sea Lantern 15, Ceiling Light 14, Street Light 15, lava 15, magma 3) and lit lamps aboard (BlockLights
  hands vessel cells to VesselLight.SetLamp), one less a block through cells light passes (not opaque, not airtight). Edits relight
  within 15 blocks; a room filling or going relights the sections its cells are in; light-only rebuilds run 4 ms a frame nearest first and
  keep the old GPU copy when nothing changed.
- **RingDay**: the ring's clock is the world's (Sky.SUNA: 12:00 at angle 0, paused with the day, faster with warp); daylight from 6 to 19
  with an hour's dawn and dusk; the HUD's aboard line shows RING TIME. Lamps on AUTO aboard follow it.
- **Vessel shadows**: vessel sections (their outside faces only: ExtN, the first of each section) are drawn into the sun's cascades
  (terrain_shadow.vert turns them by uK); by a vessel the shadows work in orbit too (only vessels drawn there), none in the planet's shadow;
  a moving or spinning vessel redraws cascade 0 every frame, cascade 1 every other. Measured in the town: ~1 ms CPU + 1 ms GPU.
- The big station's solar deck is inside the ring's hoop: the ring shades it from most sun directions (the panels' own power model only
  looks at their own vessel and still says 80 %).
- Benches: CP_LOOKAT=block,dx,dy,dz (a camera held by a vessel's block), CP_HOUR=h (the ring's hour); --benchleak NAME light counts the
  faces by their light. VesselLightTest: 5 checks. 580 self-tests.
- **On the planet too** (user asked 2026-12-10): the chunk mesher seeds block light from "light_level" blocks in the chunk and its 26
  neighbours (Chunk.HasLight, cached per chunk version) as well as lit lamps, with its own 15-block margin (the sky light's stays 8);
  placing or breaking a light block relights the 27 chunks round it. Generated lava and magma now light their caves: --meshhash is
  6F0E497BCCF509C2 (TRIHASH 425344069222650A; with light blocks off it is the old F17B2C1B711B47EA exactly), meshing ~9 % slower. 581 self-tests.

## 26. The Starship to the ring station (2026-12-10)

The user: the rocket that takes you to the ring station made like Starship, its size and mass; 5,000 t at liftoff with the cargo
counted in it, as much cargo as it can take to orbit and dock, and the autopilot's manoeuvres made as efficient as they can be.

- **The rocket** (Diagnostics/DemoStarship.cs, BuildStarship; the Earth launch world `--demoearthlaunch` / `--demorocket` now has it,
  the hull rocket stays for the self-tests): one 9 m Hull Frame, 102 m of hull and an 18 m nose (2 x the diameter) with the docking
  hatch on its flat top: 123 m tall. Booster: 33 Methane Engines (Raptor-like; the cells nearest the axis and a pinwheel of 4 that keeps
  the push on it) under a layer of pipes round the frame, its oxygen (2.66 kt room) and methane (729 t) tanks, 68 m: 3.39 kt like Super
  Heavy's. The hot-staging ring: two layers, a Decoupler on the axis in the booster's top bulkhead. Ship: 3 Methane Engines and 3 new
  **Methane Vacuum Engines** (Raptor Vacuum-like: 2,530 kN, Isp 380 s, 2 t, no gimbal; each three placed so its push is on the axis)
  hanging in that ring with 26 reaction wheels, its tanks (1.18 kt, like Starship's), the payload bay (decks at 95, 99, 103, 107, 111; the
  pod and 24 chests on the lowest two), 8 groups of 5 Methane Thrusters outside the skin, on its main tanks (since 2026-12-29). Dry: booster about 170 t, ship about 200 t. A taller tower by the pad.
- **A decoupler on a hull's axis cuts the whole hull** (VesselPhysics.HullCut): with its north face along the hull's axis it cuts every
  hold across the plane of that face (skin panels, plates, pipes), for the stages (segments) and for the split; any other decoupler cuts
  only at its own face as before. The booster's fuel line ends at it, so each stage burns only its own tanks.
- **A tank's liquid now goes with its port when the vessel splits** (GasRooms.ValveMoved carried only a room's gas: a stage split off as a
  new vessel, its tanks full and no gas in them, came away empty) and its room forms again in the same step its engines first ask for it
  (TankPortBehavior.Lumps), not some frames later. Docked rooms joining keep their liquid too (Mix).
- **The guided climb** (LaunchAutopilot.Guided, for a rocket with stages whose mass over drag area is over 40,000 kg/m^2; the Starship's
  is 67,000): searched first with a point-mass model of the game's planet, air, drag and engines (kick, propellant split, insertion
  height), then tuned in the game with `--starshipclimb` (a small target in the station's orbit instead of the station: 6 s a try).
  - First stage: up to 600 m, tipped 3 degrees, then along its velocity (a gravity turn), full throttle under 2.5 g, eased off past 90 %
    of 35 kPa. A plain gravity turn was touchy: kicks of 2.0, 2.25 and 2.5 degrees staged climbing 470, 360 and 30 m/s, and the ship makes
    orbit only from about 450 to 650. So above 1.5 km it steers back onto the best run's profile (velocity tilt by height), at most 3
    degrees off its velocity: every kick from 2 to 3.5 degrees and 450 to 800 m now stages at 26.8 km, 910 m/s, climbing 517.
  - Second stage: closed-loop guidance straight into a 67 x 90 km orbit (its lowest point out of the air, its highest at the station):
    each step the net radial acceleration is planned linear in time so the height and a zero climb rate arrive with the speed; the thrust's
    radial part is that plus gravity less the centrifugal part. With thrust under weight (0.6 at staging) a plan it couldn't fly asked for
    more climb as the climb rate fell and pointed it straight up for 40 s, gaining no speed along the orbit: such a plan is now planned
    longer, and it points at most 53 degrees up (100 m/s better there).
  - No parking orbit, no phasing, no transfer burn: in the model inserting straight into the transfer orbit leaves 47 m/s more than the
    72 km parking orbit and a transfer, 15 more than a 67 km one. The window puts the station 1.5 km ahead of the first apoapsis (the lead
    changes 0.316 rad from liftoff to there, measured).
- **Rendezvous at the cheapest time** (PlanTime): of the Clohessy-Wiltshire transfers to the standoff point (40 s, or 1.2 turns for a
  slow turner, up to one orbit), the one whose burn now plus stop there costs least (2 m/s a 1,000 s on time). It was d / (2 + d / 150) s:
  16 km in 300 s took about 110 m/s. For every rocket.
- **Docking a heavy ship** (VesselDocking.AssistStep): its turn rate no more than its wheels can stop in the angle left, its sideways speed
  no more than its RCS can stop in the offset left, and it closes in no faster than the offset can be taken out on the way. The 2 kt
  ship's RCS pushes about 4 mm/s^2: before, it swung 20 to 40 degrees past and back and came in 15 m off the axis, pressed on the station.
- **Cargo**: propellant split 74 / 26 between booster and ship was best at every load tried (each 50 t of propellant traded for cargo is
  about 77 m/s at orbit). Rendezvous and stop take about 26 m/s from the 67 x 90 km orbit. Loaded with 2,109 t + 741 t the rest of the
  5,000 t is 1.78 kt of cargo (steel ingots in the 24 chests), keeping about 50 m/s spare for the docking.

**Placing and breaking blocks on the ring; plants from every side (2026-12-10).** The user: the frame rate drops placing and breaking
blocks on the ring, far more than on the planet; grass, flowers and crops aboard vanish from some angles.
- `--benchleak NAME edit` (headless): a block placed in front of the saved player and broken again every 6 frames for 10 s, each system of
  the frame timed (EDIT_OFF=1: no edits, for the baseline; EDIT_ID=block; EDIT_PROF=1: the power grid by kind). On the big station a block
  cost about 55 ms over 2 to 3 frames: physics analysing the 1.09 million block ring again (23 ms), the light round it lit again (10 ms),
  the room's weakest wall looked for again among the hall's hundreds of thousands (5 ms), the mesh (3 ms). Now about 4 ms (1 ms the edit,
  3 ms the mesh), as on the planet (`--benchedit`: 4.15 ms).
- **Vessel.PartVer**: only a cell physics reads as a part (engine, tank, decoupler, pod, docking port, wheel, fuel line, tank port, hull
  frame: VesselPhysics.IsPart) makes the vessel be analysed again; a plain block keeps the analysis and only the drag and the shell (both
  made when next asked for) are dropped (Info.Reshaped). With decouplers it is analysed again as before (segments).
- **Light round an edit** (VesselLight.Relight): the usual two passes, dark outward as far as the light came through or from the cell,
  then spread back in from what is still lit and the cell's own: the same light as lighting it all again (VesselLightTest: 300 random
  edits, compared every 25), for a few hundred cells instead of clearing 31 x 31 x 31 and flooding every emitter within 30 blocks.
- **The weakest wall** (GasRooms.UpdateWeak): a room without a pool only looks at the walls that changed (WeakChanged), unless the weakest
  itself went or got stronger.
- **Plants aboard** (VesselMesh, "cross" models): each of the two crossed quads both ways round (the pipeline culls back faces: one way
  only, a quarter of the directions round a plant saw nothing; the planet's mesher draws them both ways). VesselFarmTest checks a poppy.
- **The station's power grid** (the user's go): its routing (a maximum flow over 766 merged groups, 1,158 machines, one consumer held back
  by a cable at its limit) took 44 rounds, 5 ms every 0.1 s. CableFlow.Solver now starts from the last step's flows when the cables'
  capacities are the same: each source's and consumer's amount set to this step's (flow taken back along its paths where one fell:
  Dinic.ChangeCap, TakeBack; a flow is read from its pair's room, exact where 1e18 minus a room is not), then only what is missing is
  searched for; from nothing when the capacities change and every 200 steps. The same maximum (CableFlowTest: 300 steps of a random
  grid compared with a fresh solver). About 0.6 ms a step now (505 to 142 ms in 10 s). Also: the multimeter's list of cables at their limit
  writes each kind once (the 1,257-cable main at its limit wrote 1,257 alike), and each solar panel looks for its shade on its own
  interval of 1 to 3 s (the station's 50 all did it in one step, 3 to 7 ms every 2 s). Left: rare 7-15 ms steps in the headless bench that
  land in different trivial code each time (the main thread pre-empted).

## 27. Leaks remembered, a thermostat and radiators (2026-12-10)

- **A room saved leaking** (the user's go: "it should remember that"): it was dropped on loading (its first fill found it open), so a
  station's hall with a hole in its floor was a vacuum at once after a reload. Its holes are saved now ("hole_cells" in gas_rooms); loaded,
  it is filled with them plugged (FloodSteps' plug set), keeps the gas it had and opens them again as after an edit (Recheck: plugged
  since, or still out to space). A save from before has no hole list: its fill takes open space as a wall and a cell open to space as a
  hole it does not go into (a floor plate's cells under a lawn are open to space below: going in took a whole layer, 254,000 cells); the
  user's Big Ring Station save came back with exactly the 36 cells dug. While a loaded room fills, a point in it breathes its air (leaking
  rooms were left out). A room starting to leak says so on the screen (and how long till half its air is gone).
- **Thermostat** (new block, a panel; screen: keep the room at a typed temperature, presets, on/off): measures the sealed room it is in (or
  a wall of) and runs every heater and radiator on its cable network. Each energy step: the heat the room needs = what its hull loses
  (GasRoom.HeatOutW) - what other machines put in (HeatInW - HeaterInW) + heat capacity x (target - now) / 600 s; that share of their
  power to the heaters, or of their capacity to the radiators. Too warm with no radiators it turns the heaters off and says how fast the
  hull alone cools it (the Big Ring Station's hall: about 0.7 C a day). Two on one network: an "on" one runs it, the lowest placed. A
  heater it does not run (no thermostat, one without power) keeps its own simple thermostat.
- **Radiator** (new block, airtight: can be part of a hull): a pumped coolant loop (61.3 W; its pump's heat goes out with the rest)
  taking the thermostat's room's heat out through its faces open to space (an empty cell outside any sealed room): 0.9 x sigma x area x
  (T_loop^4 - T_sink^4), the loop 5 K under the room, the sink space's 150 K (in air the air's, plus convection). About 360 W a face at
  27 C: a hall's megawatts need thousands of faces, like a real station's radiator wings (the ISS rejects about 70 kW).
- Not every block has its own temperature: a room's temperature already counts its walls' and contents' heat (250 kJ/K a block), and
  the ring alone is 1.1 million blocks. Machines that need their own (engines, a furnace's charge, radiator panels' loop) carry it.
- ThermostatTest: closes in on 25 C (to 0.02 C in 10 min) giving what the hull loses plus a trim, heaters off when too warm, nine wall radiators take 3.3 kW, holds against
  2 kW of machines with the radiators at a share, a radiator inside the room has no face to space, off = idle, taken away = the heaters'
  own thermostats. VesselRoomsTest: saved while leaking and loaded again (the same hole, its air), plugged after loading, an old save.

## 28. Couplings: propellant and gas through docking, and back to the pad (2026-12-11)

The user: a way to bring propellant (hydrogen, oxygen, methane as liquids, or air and oxygen as gas) up to the station, dock, hand it over
and go back to Earth. First the coupling and the pumps, then landing a rocket from orbit back on its pad.

- **Docking ports and hatches are couplings** for both kinds of line. Fuel lines already went on through them (VesselPhysics.ConductsFuel,
  section 22); now gas pipes do too (GasNet.Conducts: a gas pipe, or any docking port or hatch cell). Docked ships are one grid, so a line
  run up to one ship's hatch goes on through the other's; undocked it ends there. Like the fluid connectors in a real docking ring: the
  hatches don't have to be open. Pipes' arms join them (tags "fuel" and "gas_pipe").
- **Pipe Feedthrough** (new block, 180 kg): an airtight wall block (a tank wall, 100 bar) that fuel lines and gas pipes go through, so a
  line can leave a sealed room or cross a bulkhead without opening it (a pipe there is a hole).
- **Propellant Pump screen**: the propellant (hydrogen, oxygen, methane, argon, OFF), REVERSED (its outlet is its back, so one pump
  unloads and loads), the tonnes to move (0: all it can; it stops at that and says DONE), what its intake's tanks hold and its outlet's
  have room for. 500 kg/s for 49 kW as before. Gas goes with a Gas Compressor, the same way (intake at the ship's tanks, outlet a gas
  pipe to its hatch).
- Test CouplingTest: two ships with a 2 x 2 Docking Hatch, a liquid oxygen tank each and a fuel line to the hatch; the tanker a pump, a
  gas tank of oxygen and a compressor piped to its hatch, the other a gas tank; a feedthrough on each line. Undocked nothing goes;
  docked the pump moves 4.85 t in 10 s, the compressor 816 mol of oxygen (19.9 bar); 2 t asked for: 2 t and DONE; reversed it takes
  it all back; undocked again nothing moves.
- **Fitted to the Starship and the big station.** The Starship's ship has a Pipe Feedthrough in its top bulkhead on a pipe up the axis from
  its methane tank's port (its line runs on through that port to the oxygen tank's), a Propellant Pump on it in the payload bay with a
  battery, a fuel line from there up to the docking hatch; four 200 bar oxygen bottles (1 t of gas), a Gas Compressor and five batteries
  (10,000 E: squeezing a tonne of oxygen into 200 bar bottles takes about that), a gas line to the hatch. The station has a depot beside
  the habitat: a liquid oxygen tank (439 t) and a liquid methane tank (163 t), empty, eleven empty 200 bar bottles, their lines out of the
  habitat's end wall through feedthroughs beside the axial docking hatch. Docked, the ship's pump fills the depot (REVERSED: takes from it).
- **A tanker**: the Earth launch world's Starship now launches with its ship's tanks to the brim and no steel (3.7 kt; a full booster too
  would nearly escape this small planet). The guided climb was tuned for 5,000 t: lighter, it climbed near vertically (staging at 62 to
  82 km climbing 1.3 to 1.5 km/s) and its ship left orbit. Now the guided climb also drops its first stage past where the 5,000 t one's
  burns out (27.5 km or 950 m/s), propellant left or not (LaunchAutopilot.StageBy, StageSpeed; the 5,000 t one stages at 26.8 km as
  before). Headless mission: staged at 27.5 km, 838 m/s; orbit 66.8 x 90 km with 4,142 m/s left; docked at 2,240 s with 708 t aboard;
  the pump moved 237 t of oxygen into the depot before its one battery (2,000 E) ran out (now four: 8,000 E), the compressor all the
  ship's oxygen gas into the station's bottles (69 bar). The mission harness then lands it (keeping 160 t): not flown to the end yet.
- Pumping 500 kg/s takes 49 kW: a tonne 8 E. Squeezing a tonne of oxygen from 190 bar bottles into 200 bar ones about 9,000 E.

### Back to the pad: the landing autopilot (2026-12-11)

**P** seated in a pod flies the vessel down onto its home pad (the pad the last launch left from, saved with the world): Vessels/
LandingAutopilot.cs. It works against the ground, so the pad is a fixed point and the air stands still (a turning planet: section 67). Only a pilot's controls.

- **Separate**: just undocked, RCS straight out the way it came for 250 m (no engines by the station).
- **Deorbit**: tail first (engines along its velocity), it waits until a 180 m/s retrograde burn would bring it down on the pad, then
  burns what does, solved by Newton's method on its along-track and cross-track parts and solved again each second while it burns (a
  slow turner: the burn takes a while and gravity bends its path meanwhile; a fixed goal velocity once burnt 1,350 m/s and climbed to
  235 km). The burn aims 1 km long: the corrections in the air can only brake.
- **The touchdown predicted** (Impact): a point mass from where it is with the planet's gravity, the air's drag on its tail-first drag area
  (CdA[3]) times a factor, and the engines' hold push below.
- **The drag it really meets**, learnt as it falls: the velocity's change less gravity and its engines' push, over the model's, while it
  is within 10 degrees of its tail; two levels by dynamic pressure (under 25 kPa, over 40 kPa) blended between, the Starship's 1.1 to start.
  Found on the way: below about 30 kPa its 26 reaction wheels (130 kN m) hold it within a degree of its tail; above, the air turns it 4 to
  7 degrees off and its long sides add their drag (factor 1.5): the touchdown moved 2 to 18 km and every prediction made before was wrong.
- **Held on its engines through the thick air**: past 12 kPa its sea-level engines at 8 % (their gimbals turn it twenty times harder than
  its wheels; like a real booster's grid fins): within 0.1 to 0.3 degrees of its tail all the way, drag factor 1.02, predictions to about a
  kilometre. The predictions count that push (its Isp from sea level to vacuum).
- **Corrections**: above the air (67 km) and at 40, 25 and 15 km, each a burn to what puts the touchdown a little past the pad (600, 400,
  250 m); in the air only braking ones (a forward one would turn it round in the air: one did, and burnt the whole tank), each ending
  once its planned direction is used up (in thick air drag alone took one past it: then it pointed forward).
- **Landing burn**: on its sea-level engines alone when they give at least 2 g (a vacuum engine's Isp at sea level is 220 s against 327),
  otherwise all; lit when braking at 85 % of its thrust, the air helping (simulated), would stop it just over the pad, earlier by the
  extra time the sideways flight to the pad needs when it would come down far off and has propellant to spare. Steered by zero-effort-miss
  guidance: each step the push that brings its bottom onto the pad's top at 1.5 m/s in the time left; tipped at most 40 degrees high up,
  25 under 600 m, 10 under 60 m; the pad the goal while it can still reach it, else it stops its drift and comes down upright where it is;
  never quite off while it falls (only lit engines can turn a big ship).
- **Touched down**: engines off; LANDED on the pad (within 100 m, upright, under 6 m/s), else FAILED and why.
- `--landtest` (headless, a minute): the Starship's ship alone in the station's orbit CP_LAND_BEHIND degrees before the pad with
  CP_LAND_PROP t of propellant. With 160, 180, 200 and 250 t from 100 to 320 degrees before the pad it set down 0.1 to 1.0 m from the pad's
  middle, upright, at 1 to 4.5 m/s; with 120 t two of three made it (one ran dry 200 m up); with 100 t it ran dry. Keep at least 150 t.
- Test LandingTest: the ship falling 2.5 km 150 m off a pad (steady gravity and sea-level air: the self-test's planet is 1.2 km across):
  down 1.8 m from the middle, upright.
- Also: the autopilots read the air as the physics does (VesselPhysics.DensityOverride / BarOverride, for tests).
- **Starship Landing** (demo world, `--demolanding NAME`): the Starship's ship alone 90 km up, 200 degrees before its pad, 200 t of
  propellant, the player in its pod; P lands it. `--landsaved NAME` loads a saved world as the game does and flies P headless: down
  0.9 m from the pad's middle at 1.1 m/s, 1,082 m/s left. Found on the way: just loaded, a hull's tanks' liquid isn't weighed until its
  first burn (223 t instead of 424 t): the autopilot planned its hold on three engines, held on six, and came down 3 km short. It weighs
  them on P now.
- Not modelled then: reentry heating (section 72 since), legs (it stands on its engines).

## 29. When a vessel carries the player; landing legs (2026-12-11)

The user: after the Starship landed it kept rocking; out on the ground beside it (through two broken hull panels) the player rocked with
it as if still inside. Near the ring station from outside its spin pulled them toward the band's inner side. A vessel should carry the
player only inside it or touching it. And landing legs.

- **Riding.Attached**: a vessel carries the player (its frame, its spin, its acceleration) only inside it (within its hull's skin, within a
  ring's band, in one of its rooms, or closed in by its blocks four of the six ways from the body's middle within 40 m: a cabin without
  air, a spoke, the bearing's passage; at a bearing the other half's blocks count) or touching it (its blocks within 8 cm of the body).
  Before, anywhere within 3 m of its bounding box did: for a landed rocket the ground beside it, for the ring its whole 400 m disc.
  Applied where it matters: a vessel landed or near the ground, a ring, anything spinning (over 0.02 rad/s). Near anything else in free
  fall being in its frame or not changes nothing felt, and floating up to a wall stays as it was. Boarding from free flight needs it too,
  and stepping onto the ground beside a landed vessel leaves it whether it has settled or not.
- **Why the landed Starship rocked**: on its engines alone (a base 7 m across under a 50 m ship) it stood on one or two points of the
  cluster; each contact step lifted it out by its deepest corner, which fed the rock (3 to 8 degrees for good), and the ground's friction
  was clamped by each solver pass's own push, not the point's whole push (it slid at 1 m/s and turned on its pad for half a minute).
  Now: friction up to 0.8 x all a point has pushed (Coulomb), on every pressing point, not only those still moving in; and a vessel
  resting on the ground rocking slower than 0.12 rad/s loses the rock at 3/s (the ground and its gear soak it up; a topple speeds up
  past that and is left alone). On its engines it then stood within 0.1 degree but still teetered at 0.01 rad/s.
- **Landing Leg** (new block, 2.4 t, right click: out / in): folded against the hull, it comes out 3 m along its facing as two struts and
  a foot pad (blocks put into the empty cells there; their mass is in the leg's). The Starship has four on its bottom edge 5 m out, folded
  (above the hot-staging cut), each held by a block trimmed to the skin; the landing autopilot puts them out for its landing burn and
  lands on the feet. On them it settles and sleeps 7 to 13 s after touching down (tilt 0.04 degrees).
- Tests: BearingTest (3 m outside the spinning ring's outer hull not carried, in its hall carried), LandingTest (4 legs out, 12 parts,
  asleep after 7 s; on the pad 8 m from its axis not carried, in its payload bay carried). The Starship Landing demo world remade with
  legs: loaded from disk and flown, down 0.7 m from the pad's middle.

## 30. Water on vessels against the planet's: a spilt lake on the ring (2026-12-11)

The user: the frame rate dropped when they spilt the ring's lake. `--benchleak NAME spill` (headless): a saved ring station with a lake,
its rooms filled and its light made (the load's own first), a channel 3 cells wide cut through the bank of the Lake park's lake (16,175
water cells), 10 s at 60 fps, each system timed with the vessel's meshes and light as the renderer asks for them (SPILL_OFF=1: no cut).
- **Before**: flowing water took 668 ms of the 10 s, steps up to 93 ms once a second. 492 ms of it the level search (water a level above
  its neighbour looks across the flat water for somewhere lower: 3,000 searches of up to 4,096 cells, most of them across the same flat
  water finding nothing), and every water cell that could not move was tried again each second while any water moved anywhere: the
  whole lake, 16,000 cells at once.
- **Now**: a search that finds nothing marks the flat water it crossed, the rest of it skips the same search that step, and a step's
  searches share 2 ms; water with nothing it could flow into (no room under it, beside it only blocks and water as high) is settled and
  waits for a change beside it (VesselWater.Settled), not the next second. Flowing 149 ms in all, its worst step 3.1 ms.
- **Meshes**: every changed 16 m section of a vessel was made again in the same frame (VesselMesh.MeshBudgetMs: now 4 ms a frame while
  drawing, nearest the camera first, at least one; the rest keep their old meshes till their turn; tests make them all at once).
- **Light**: a room measured again about its old size after an edit made its sections again for their light only round the recent
  edits (VesselLight.NoteEdit / MarkEdits; before, all of a 9.6 million cell hall: its whole town, 6,800 sections at 4 ms a frame); a
  ring column's sky changes mark only the layers where its open part's bottom moved, and nothing when it didn't.
- Result: with the spill no frame over 16.7 ms in 10 s (worst 14.1 ms, 5.7 of it the hall's room checked again after the bank's 18
  blocks went, as after any edits); without it worst 3.3 ms.
- **The planet's water** (`--benchwater`): a 1,024-cell pool spreading, 0.16 ms a frame, worst 1.96 ms: it runs within 1.5 ms a frame
  and its chunks are meshed on worker threads; about 5 us a cell changed against vessel water's 55 us (most of that its level search,
  which the planet's water doesn't do: it smooths slopes a cell at a time and evens out bodies by a bounded flood fill).
- Seen on the way: after loading the big station the rooms filling make its whole town again for its light, about 6 s at 4 ms a frame.
- **The town lit again after loading, fixed**: the rooms filling after a load marked every section they touch for its light. Now a room
  change leaves out a ring's sections whose room cells are all under its sky (inside whatever the rooms are: the light comes out the
  same), marks a section's neighbours only across an edge where such a cell is, and a propellant tank (a Tank Port's room) is no room
  for the light at all (its inside lit as outside: no one is in it; the station's hydrogen tank was about 600 sections). After loading
  the big station: 585 sections in 171 ms (worst 1.8 ms), done in the first second; before about 6,700 over 6 s at 4 ms a frame.
- **A slot in the water along a block over it** (the user: the pier over the ring's lake; fixed on the planet long ago): the vessel
  mesher drew water under a block only to its surface, an eighth below the block, and left its top out (an opaque block over it), so
  you saw the lake's bed through the slot beside the pier. Now a full water cell under a block or ice fills up to it, as the planet's
  mesher does (VesselMesh.WaterTop), and the side face it draws toward the lower open water beside it is the step down.
  VesselWaterLevelsTest checks it.
- **Still a gap under the pier** (the user, after that fix): the lake had drained a little since its bank was broken (its top layer 2 or
  3 eighths deep: `--benchleak NAME pier` maps the cells round a pier from a saved world), so the water under the pier was 0.8 m below
  the planks, and its surface was still left out under an opaque block: through the gap under the pier's edge the bed showed. Now
  only water that fills up to the block over it leaves its surface out (VesselMesh.WaterQuads).
- **The ring's lake went light and dark once a turn** (about 29 s): its water was lit by the sun through its own surface, which turns
  with the ring, while the ground round it is lit by the ring's day (lightRing). Now a water quad carries its cell's VesselLight shade:
  inside a ring's hall or a sealed room (MovingParts.WaterSh keeps it, else the old fixed depth shade 40) the shader lights it as the
  blocks there, with the ring's day (uVA.z, now pushed for the water too), its fallback reflection the sky panels' glow and no sun
  glint. Outside (a pool open to space) it is lit by the sun as before. In Big Ring Station 2, 26,922 of the 27,593 water faces are
  inside. VesselWaterLevelsTest checks both.

## 31. One set of rules for the planet and vessels (2026-12-11)

The user asked why vessels had their own copies of the planet's systems (the pier's water gap had been fixed on the planet long before).
The copies are being replaced by shared rules, one system at a time, each checked against the planet's references (`--meshhash`,
`--fingerprint`) and the self-tests: the planet must not change unless meant to.

- **Water drawing** (Rendering/WaterSurface.cs): which faces of a liquid cell show, its surface height (a tenth a level, 0.8 full), each
  surface corner the mean of the cells round it (smooth from cell to cell: the vessel lake's "outlined rectangles" between levels are
  gone), the step down beside an open surface, a ledge water falls over, its surface under a cover it doesn't reach, faces against a
  block that isn't opaque a centimetre in. Mesher and VesselMesh only read their cells and place the corners (a ring's bent onto it).
  The planet's mesh hash is unchanged (6F0E497BCCF509C2). Vessel water now has the planet's 0.8 surface (it was 0.875) and its bottom
  faces over blocks that aren't opaque (the ring lake's bed on floor plates: 3,230 more faces, 0.14% of the ring's): hiding those changed
  2,172 of the planet's (water over leaves, seen through them), so the planet's rule stays.
- **Water flow** (Worlds/LiquidStep.cs): one step of a liquid cell, the same on both. It falls (whole, or as much as fits; heavier under
  lighter); a full cell walled in on its sides feels only pressure (U-tubes and joined pools level: now on vessels too); else it runs
  toward the nearest drop within 4 cells (a last level up to 16 over empty floor), evens out with each side two or more lower, smooths a
  one-level step that goes on down, and gives a level across a flat one-level step to the nearest place two lower (lakes level to an
  eighth: now on the planet too). WaterSim keeps its schedule (5 ticks a second, its frame budget, the sea, lava, boiling) and VesselWater
  its own (woken cells, settled lakes left alone, freezing and boiling with the rooms, any way down), and each gives its cells
  (ILiquidCells). Planet water bench: the same cost a frame (0.15 ms, worst 1.97 ms); its test pool takes 65 s instead of 40 s to go still
  (it now levels flat water to an eighth). Vessels: a step is held to 3 ms (VesselWater.FlowMs), as the planet's to its frame budget;
  spilling the ring's lake (10 s), the water drains about twice as fast as before (the planet's rate), the worst flow step 5.8 ms (4.1
  before), 8 frames of 600 over 16.7 ms (4 before), from more sections made again as it moves.
- **Lamp light** (Worlds/BlockLight.cs): what block light passes (air, glass, a block neither opaque nor airtight: not a floor plate or a
  wall) and its flood (one level less a block). The planet's passed plates and walls; a vessel's stopped at glass (and a ring's sky light
  at a glass roof: its greenhouses were dark). Mesher keeps its window round each chunk, VesselLight its field kept edit by edit. The
  planet's mesh hash is unchanged. Sky light stays two models (the real sky over the planet; a ring's own sky panels and day).

## 32. The tanker's whole trip, and undocking only what docked (2026-12-11)

`--demoearthlaunch NAME --demosecs 4000` flies the whole mission without a window: launch, dock, deliver (the harness now gives the
pump 2,000 s: at 0.5 t/s, 437 t of oxygen and 105 t of methane went over, keeping 125 t and 35 t to land), undock, land.
CP_SAVE_UNDOCKED=NAME saves the world just undocked, to land it again on its own (`--landsaved NAME`).

- **Undocking cut the station in two.** Docked, the two are one vessel, and the station sits in the Starship's grid: the ship has a
  hull skin, and a cut on a hull's axis cuts the whole hull across (VesselPhysics.HullCuts: staging a hull rocket). The docking hatch
  is on that axis, so undocking cut every link across its plane, the station's own body round its tube too: 72,282 of its still part's
  174,973 blocks came off with the ship, and that piece (stepped beside the ship, 118 ms a step) left the landing at 6 s a 0.1 s tick.
  Undocking now doesn't make hull cuts (VesselSplit.Split hullCuts: false). And the hull pressed against hull round the hatch it parts
  is only where the two came from different vessels: docking keeps a seam (Vessel.Seams: the smaller side's cells and both names,
  saved with the vessel), and undocking cuts across it only (VesselDocking.Contact; a docking saved before seams were kept cuts as
  before) and gives each piece its name back (the ship had come off as "Vessel 4", the station kept "Starship"). The same went for U in
  the pod. `--benchleak NAME dock` docks a saved world's Starship at its station and undocks it, in a minute; HullDockTest checks it.
- **Docking sped the station up by 28 %.** The tanker then flew home on an orbit out to 1,400 km and never came down: the station had
  gone from 1,505 to 1,922 m/s in the step it docked (its orbit e 0.633, from 90 km up to 1,433). A tank's liquid is a lump of mass
  (Vessel.SetLump), not blocks; docking moved the station's blocks into the ship's grid but not its lumps (weighed again only when its
  tank rooms formed again there), so the ring station pair's momentum (612 kt) was shared over the mass without its 133 kt of hydrogen.
  Now docking brings the lumps along at once (their keys, middles and second moments turned and moved like the cells). And the RCS the
  docking approach left on (0.93) goes off when it docks: it had gone on pushing the whole station. HullDockTest checks the momentum.
  `--benchleak NAME dock` (DOCK_APPROACH=1: the game docks it; DOCK_OPEN, DOCK_PUMP, DOCK_SECS) weighs the tanks first, as a world
  built in memory has them: loaded, they are weighed only when the tank rooms form, which is why it hid this at first.
- **Undocked, it docked again at once.** Just undocked, a pair may not dock again till its ports are a metre apart; that was asked of
  each pair of ports alone, and the station's two lander hatches were more than a metre from the ship's port from the start, so the
  guard let go at once and the pair just undocked docked again the next moment. The ship then "separated" with the whole station on
  it (stuck 42 m from where it began), and its 180 m/s deorbit burn moved 142 kt: it went round at 90 km for the rest of the run. Now
  the guard lets go when the nearest two ports are a metre apart (VesselDocking.Tick). HullDockTest checks it with a second port on
  the station far from the hatch. (The world saved just undocked then loaded with the pilot "in the station": it was the ship,
  docked again before the save.)
- **The ship flew off with the ring.** Undocking a ring station's joined vessel, the part nearest the bearing's joint kept the bearing
  (VesselSplit.AtJoint); the Starship docks at the axial hatch, on the bearing's axis, and it was that part: the ring (471 kt) turned on
  the ship's grid, its deorbit burn moved nothing, and its speed swung 30 m/s as the ring turned. Now the docking's seam keeps which side
  had the bearing (DockSeam.HadBearing, saved), and undocking gives it back to that side (Split's bearingPart). The mission harness pumps
  in 1 s steps (the pump moves its rate a second) and CP_SAVE_DOCKED=NAME saves the world just docked.
- **Phantom hits from a hull's skin.** The outer corners (VesselPhysics Info.Shell) of band cells were their raw cell coordinates,
  524 km out along x: a hull ship's skin never touched the ground, and once a ring turn those raw corners lined up with the ring's own
  band and "hit" it at 515 m/s (the contact point 524 km from both: its speed from the ring's spin there), breaking 58 ring blocks and
  28 of the ship's, and holding a ship just undocked to the station (its deorbit burn moved nothing; its speed swung 30 m/s a turn).
  The corners are now bent onto their band (Inward: a corner moved into its cell, bent too).
- **Contacts 7.6 times cheaper.** Each step tested every outer corner within reach: a Starship resting against the still part, 22,000
  corners for 110 touching, 14.5 ms a step, five steps every 0.1 s (74 ms of physics a 0.1 s step). Now a full pass per pair keeps the
  corners with a block of the other within half a metre (any block in the cells round them), and the steps after test only those until
  the two may have moved half a metre against each other (turning measured about the middle of those corners); 2,000 corners a step,
  9.7 ms of physics a 0.1 s step, the same 110 touching.
- **Separating and the deorbit burn.** Separating went through LaunchAutopilot.Burn, which turns the ship to fire its main engines
  and pushes nothing while it turns: the ship only drifted on the undocking's push (0.2 m/s), partly sideways into the ring's turning band
  (caught at 42 m/s and carried round). And when the deorbit point came while it was still turning, it burned late, past the point,
  the solution said "less", and it stayed in orbit, coasting for ever. Now it backs off with its RCS alone (1 m/s, its attitude held):
  along a ring station's turning axis away from the ring's plane (elsewhere away from the other's middle), till clear of every
  vessel's reach (a ring's by its cylinder); the deorbit burn starts only once it is turned to it (within 0.1 rad: later in the pass or
  the next time round); a burn that left it in orbit goes back to waiting for the deorbit point. Waiting, it coasts on rails (no
  steering till 2 minutes before the burn, steps up to 60 s). Flown from the world saved just docked (CP_FROM_DOCKED=NAME
  --demoearthlaunch X): cargo over, undocked, 250 m clear in 291 s, landed 0.7 m from the pad's middle, 35 s of real time (it was
  28 minutes, and didn't land).
- **Near a ring, by its cylinder.** Two vessels count as near (stepped in 0.02 s steps for contacts) when their bounding spheres come
  within reach; a ring's is 300 m. Now a vessel outside the cylinder a ring sweeps turning (its band's outer radius, its width) is not
  near it.
- **Saved just undocked.** The pairs just undocked are saved (undocked_pairs): a world saved that moment docked again on loading.
- **A loaded ring station without its hydrogen.** A tank's liquid was weighed only as a vessel's engines burned (VesselPhysics.Burn);
  a ring station's halves step through their bearing, so once loaded it weighed 478 kt, not 612 (the pod said 7.85 kt for the still
  part: its blocks alone; its engines pushed it 28 % too hard). Every vessel's tanks are weighed each step now (WeighTanks; cached, a
  room unchanged costs nothing), and the pod shows a ring station's whole mass and the part you are in.
- **A plugged hole still leaking.** After an edit, only leaking rooms whose valve was on the vessel edited were looked at again; a ring
  station's hall is one room over both halves with its valve on the ring, so a hole plugged on its still part (the user's 9 m2, by the
  docking hatch) left it "leaking" till the game was loaded again. Now one with a hole on a vessel edited is looked at too. HullDockTest
  breaks a wall of the hall on the still part and plugs it.
- CP_TICK_PROF=1 prints each part of a physics tick (autopilots, contacts, each vessel's step) for the benches.

## 33. A booster left on its pad, and the way in to a ring station (2026-12-12)

The user's Starship did not lift off ("thrust to weight under 1"): the save showed its booster full on the pad, 33 engines lit, and the
ship come down alone 11 km away.

- **Liftoff lights, it doesn't stage.** Liftoff was VesselSplit.Stage: with the booster's engines lit already and the throttle shut (P on
  the pad, or Space then X) it let the booster go and lit the ship's six engines on top of it, which can't lift it full. Now
  VesselSplit.Light lights the bottom stage and never lets one go; the throttle is held shut till liftoff; under a thrust to weight of
  1.02 the autopilot says so and stops. P refuses a vessel standing on the ground; G ends a landing autopilot; Space does nothing while
  either autopilot flies (it says so).
- **The way in to a ring station: corner, gate, axis.** Flown in the window the ship came in at 24 m/s, was still turning to brake when it
  passed the standoff point (a turn takes it up to 200 s, it planned its braking half of that ahead), and hit the station. Headless it
  had docked, by luck: from the side, the way to a point 150 m out on the axis leads through the ring, whose rim (44 m/s) threw it off in 3
  flights of 6 once its approach was changed a little. Now three points (LaunchAutopilot.leg): a corner 1,500 m ahead of or behind the
  station and 350 m from the port along the axis already (nothing drifts far along the orbit; an overshoot passes over the ring); straight
  across to the gate on the axis (in under a third of an orbit: the cheapest way was 25 minutes and looped back through the ring's
  height); from there the docking autopilot in along the axis (up to 1.5 m/s far out). Paths through the ring's room (its cylinder
  with the ship's size round it) are refused, a fast slow turner plans its braking a whole turn ahead, and the plan counts the tide at a
  point off the station's orbit. A target without a ring is flown to as before. 12 flights of 12 docked without a block lost, at steps of
  1/60 to 1 s and knocked up to 11 m/s off on the transfer.
- **A tumbling wreck gains no spin.** The gyroscopic torque, added by plain Euler steps, fed a tumbling body energy: the ship hit by the
  ring went from 31 rpm to 221 and on until its position was no number and the game stopped. StepOnce now keeps the angular momentum
  as the body turns, with a midpoint step above half a turn a minute. SpinTest tumbles a slab at 40 rpm for 300 s.
- `--launchsaved NAME` (no window) loads a saved world with its pilot in the pod and flies G: mass, thrust to weight, the mission, its
  top spin and blocks lost. LAUNCH_SECS; LAUNCH_TICK (s a tick: the game's frames at 5x are 0.083, this found what 1 s steps hid);
  LAUNCH_KICK=along,up,side (m/s, at the transfer); LAUNCH_KEYS=P@1,G@8 presses keys in the pod instead, in the game's frame order.
  `--launchcheck` presses P then G itself in a world saved on the pad.

## 34. A booster burnt to the last drop, and twice the cargo (2026-12-12)

The user landed the tanker with propellant to spare and asked for the first stage to be used up. It was let go at 27.5 km or 950 m/s
whatever it had left (a tuned stop for the 5,000 t cargo Starship): the tanker's with 685 t of 2,109, climbing 756 of its 839 m/s straight
up, and the ship burnt 470 t to make up for it.

- **Too strong for this planet.** A model of the climb (the rocket's and the air's own numbers, CP_CLIMBMODEL=1 --starshipclimb prints
  them) showed the booster alone nearly orbits. Loaded with 1,800 t (TankerBoosterProp) it burns out at 35 km, 1,565 m/s, climbing 251,
  about 160 m/s short of orbit, falls back, and the ship arrives with full tanks less 85 t.
- **The climb by thrust to weight** (ClimbFor, Light 0..1): the cargo Starship (1.26) keeps its climb; from 1.7 up a flatter one
  (RefTiltLight, an earlier and larger kick, up to 5 degrees off the velocity). The booster burns till it is dry; it is let go before only
  when it would come within 60 m/s of orbit itself or throw the ship over 76 km (a booster loaded with more: the older worlds').
- **The ship, let go nearly in orbit** (wayUp 1): along its velocity while the air still pushes (turned out of the wind at 35 km it
  tumbled at 80 degrees a second), on 8 % thrust so its engines can steer, more when it is off; then engines off, coasting up; one burn
  along the orbit at the top. A second stage with far to go (the cargo Starship's) is steered all the way as before.
- **Delivered: 954 t** (759 oxygen, 195 methane) with 130 t kept to land, from 3,390 t at liftoff; it was 542 t from 3,700. The depot's
  tanks are 9 m wide inside, not 5 (791 t and 293 t). The Propellant Pump moves 2 t/s for 147 kW (was 0.5 for 4).
- **HUD in the pod**: thrust to weight now and at full throttle, what the burning stage's tanks hold and how full they are, the m/s left.
  The launch autopilot's "DOCKED" goes when the ship undocks.
- 6 flights of 6 docked without a block lost, at steps of 1/12 to 1 s, knocked up to 11 m/s off on the transfer.
- **Leaving a station for good.** Backing off along a ring station's axis is a push out of the orbit's plane, which swings back through the
  station half a turn round the planet later: waiting 20 minutes for the deorbit point, the ship came down on it. Clear of it (250 m) it
  now also pushes 1.5 m/s back along the orbit and drifts kilometres off.
- **Long ticks lost time.** A vessel that can't coast moves at most 250 steps of 0.1 s a tick; the landing autopilot waits in ticks of up to
  60 s, and a ring station with a trace of steering left on it from the docking fell 52 km behind in each (which hid the collision
  above). Ticks are cut at 20 s, and undocking leaves nobody's hand on either part.
- **The launch tower** stood 10 m from the pad's middle, 130 m tall; a ship coming down 5 m off hit its top (19.6 m/s onto the ground, 154 m
  off; the user's lost a thruster). It stands 22 m off now. Whole missions with 115, 130 and 145 t kept: 0.3 to 0.4 m off the middle, 0.6 to
  3.5 m/s; 105 t runs dry 127 m up.
- CP_LAND_DBG=1 prints the landing burn twice a second, LAUNCH_HUD=1 the pod's HUD in --launchsaved.

## 35. The flight computer, step 1: overview, stages, rooms, power (2026-12-12)

**Tab** in a pod's seat opens it (Tab, Esc or its button close it; Esc from the seat still opens the menu). The game runs on behind it
and the flight keys still fly. Numbers: Vessels/FlightData.cs (no drawing, tested); pages: UI/FlightComputer.cs, boxes of rows in as many
columns as fit, the wheel scrolls, 4 times a second.

- **The strip** on every page: how the ship flies (landed, in the air, suborbital, in orbit, docked), height, speed, climb, thrust to weight
  now and full, delta-v, propellant, the cabin's air, power, and alarms: a leaking room, low oxygen or pressure, power short, batteries
  empty within 10 minutes, the ground within 2 minutes (no autopilot landing), the burning stage under 5 %.
- **Overview**: a side view (stages by colour, the tanks filled as they are), masses, propellant by kind (thrusters' own apart), stages, engines.
- **Stages**: what holds together when the decouplers fire (VesselPhysics' segments joined across a hull's skin: its frames and thruster
  pods are not stages). Mass, propellant by kind, engines, thrust, what it lifts, thrust to weight, burn time, delta-v (each propellant's
  engines in turn), what it can't burn for want of the other. LIGHT ENGINES leaves the throttle alone; DROP THIS STAGE fires its decouplers;
  both ask twice and do nothing while an autopilot flies.
- **Rooms**: pressure, temperature, volume, gas mass and make-up, oxygen's share of the pressure, liquid, heat, walls, leaks (SHOW THE LEAK
  marks the hole's cells red for a minute). RENAME keeps the name in the valve's or port's block entity.
- **Power**, by network: made, used, wanted, lost, batteries and how long they last, machines by kind; a click switches every machine of a kind
  off or on (a number in its block entity, EnergyNet.OffKey: it plans nothing). A station's idle networks are one box.
- **Docked**, a ship is part of the station's vessel: it is shown alone (the docking seam's side the pod is on), or with the station.
- The HUD's m/s left counts every lit engine, not the first kind alone (5,593 m/s for the tanker's ship, it said 5,346).
- `--fccheck PREFIX` (with --bench, --world, --benchplayer) takes a picture of every page and clicks its buttons.

To come: orbits (drawn, and flown to ones typed in) and landing anywhere; docking from any orbit.

## 36. The flight computer, step 2: engine groups, decouplers, docking (2026-12-12)

- **Engine groups** (Vessels/EngineGroups.cs): the engines of a stage drawn from behind, picked by clicking or dragging over them (or by kind;
  thrusters by the way they push), made into a group with a name. A group is switched on and off (its button, or **1 to 9** in the seat)
  and limited (5 to 100 % of the throttle; an engine in several groups: the lowest). Switching on leaves the throttle where it is; a group
  that would fire into the stage under it asks first. READY-MADE GROUPS makes one for each kind in each stage, a kind of more than six
  as its centre and its outer ones. Thrust to weight, the ion engines' power and the propellant used follow the limits.
- **While an autopilot flies, limits and switched off thrusters don't count**: it plans with all the vessel has.
- **Groups go with their engines**: staging and breaking up (EngineGroups.Part) share them out, docking turns them into the other grid
  (Join), undocking takes them out again, and vessels.json keeps them ("engine_groups").
- **Space** in flight with only some of the bottom stage's engines lit drops that stage (it lit the rest before); standing on the pad it
  still lights the rest.
- **Decouplers** are listed one by one (blocks side by side that let go the same way are one): how high, between which stages, how hard they
  push; FIRE IT asks first, SHOW marks them on the ship. **Docking ports and hatches**: free or docked to what, undocked one at a time,
  the hatch opened and closed with its own rules (it won't open onto a vacuum). **Landing legs** out and in together.
- `--fccheck` makes groups, clicks engines on the map and names one; --selftest covers limits, thrusters, saving, staging and a shuttle's group
  through docking turned over and undocking.

## 37. The flight computer, step 3: any orbit, a landing anywhere, and a globe (2026-12-13)

- **The Orbit page**: every number of the orbit flown, and the orbit wanted typed in (lowest and highest point in km, tilt, where it crosses
  the equator; the last two may stay as they are). It says YES with the burns, their cost and time, or NO with the reason (in the air, too
  little propellant, engines too weak, docked). FLY IT does it; on the pad LAUNCH INTO IT launches first.
- **The plan** (Vessels/OrbitPlan.cs, only mathematics): heights are changed at the orbit's lowest or highest point, the plane where the two
  planes cross. Every order is tried and the cheapest kept that stays 1.5 km over the air. A turn of more than 20 degrees is split, one step at each
  crossing: 60 degrees in one burn left the ship falling into the planet.
- **The autopilot** (Vessels/OrbitAutopilot.cs): leaves the vessel it undocked from (Vessels/Separation.cs, shared with the landing), then one
  burn after another, each planned again from where the last left it. It coasts on rails in between. A ship already falling is brought into a
  round orbit first, if it can turn and burn before the air. A turning burn steers by the velocity the new orbit has over the place the ship
  is at now: steering by the one at the burn's middle, it fell from a 90 x 200 km orbit, where the climb changes all the while.
- **The Landing page**: a latitude and longitude typed, a click on the globe, the home pad, or the place under the ship. LandingSite reads the
  ground from the terrain itself (no chunk loaded) and looks within 400 m for a dry, flat spot without trees. It says whether the ship can
  get there: turning the orbit over the place, the way down, thrust to weight at the touchdown. A full tanker is refused as too heavy.
- **The globe** (UI/FlightComputerGlobe.cs): dragged to turn it, the wheel to zoom. Blue is the orbit now, yellow the one wanted, red rings
  the burns, green the way down and other vessels. Its colours are the terrain's: the whole planet once on worker threads, and again, finer, for
  what is seen close up and held still.
- **A booster lying on the ground** burnt dry with its throttle open was woken every step for ever, and its 2,300 blocks were stepped each time: coming to rest
  shuts the throttle now (a flight to 3,000 km went from over ten minutes of computing to seconds).
- **The landing autopilot never turns round to push forward**: for 0.9 m/s too little at 67 km it did, met the air nose first and came down 9.7 km
  off without propellant. The landing burn flies such small shortfalls over; a correction ends after a minute whatever happens. Its countdown to
  the deorbit burn was a quarter short (metres on the ground over the speed in orbit) and showed negative numbers.
- **Measured** (tanker's ship, from the station): 120 x 120 km within 0.2 km; 150 x 300 km with the tilt turned 10 degrees for 327 m/s (said 322);
  a 60 degree turn for 1,575 (said 1,567); 3,000 km and back; launches from the pad into 120 km at 36.5 degrees and 150 km at 50. Landings on
  beaches at 40 N 50 W and 30 N 100 E, from the station's orbit, 200 km round, 90 x 600 km and 120 x 300 km: within 1.1 m of the place, the cost
  said within 40 m/s.
- **Tests**: OrbitPlanTest in --selftest; `--orbittest NAME` flies a saved world's ship into ORBIT_GOALS="low,high,tilt;..." and lands it at
  ORBIT_LAND="lat,lon;..."; FC_SCRIPT="press:ORBIT;type:peri=200;map:40,-50;pic:name" with --fccheck clicks through the pages in the window.

## 38. The flight computer, step 4: docking from any orbit (2026-12-13)

- **The Docking page**: the vessels with docking ports, nearest first; the one picked with its orbit, its ports (one can be chosen) and how it moves
  past; whether the autopilot can dock there: the burns, their cost and time, or why not (undock first, no free port, ports of different sizes,
  it stands on the ground, falls or tumbles, too little propellant, thrusters too empty). FLY THERE AND DOCK, or LAUNCH AND DOCK from the pad. The globe
  shows both orbits, the waiting orbit, where it leaves and where it meets the target.
- **The plan** (Vessels/MeetPlan.cs): the path between two places in a given time (Lambert's problem) is searched for the cheapest moment to leave and time to
  fly, arriving 3 km behind the target, from the orbit now and from about twenty waiting orbits in the target's plane; 1,000 s of waiting count as
  1.5 m/s. At most about 0.1 s of computing, on a worker thread while the page is open.
- **The autopilot** (Vessels/DockAutopilot.cs) leads the others: the launch autopilot up from a pad (a pad under a low round orbit: its own
  timed mission, as key G), the orbit autopilot to the waiting orbit, then itself the burn toward the target, up to two corrections and the target's speed
  matched, then the launch autopilot's approach and docking. Saved worlds fly on.
- **Thrusters' propellant decides it for a heavy ship**: turning on them between burns took up to 1 m/s a burn (now the wheels turn it, with time enough
  before each burn); darting 64 m aside while still turning to line up took 3.4 (now it turns first). Creeping in is dearer than
  coming in at 1.5 m/s: 350 m beside a station the orbit's tide pulls at 5 mm/s^2 all the while. A ring station takes 6 to 8 m/s of it; with under 10
  it isn't started, and with under 9.5 left it stops 3 km off rather than run dry beside the ring.
- **An oval target orbit**: the approach's formulas are for round ones (a station in 80 x 1,200 km was passed at 636 m/s); it aims by the exact
  path there. Ring stations in clearly oval orbits are refused.
- **Flown** (no block lost but the dropped first stages'): the tanker's ship to its ring station from 200 km and 5 degrees off its plane (278 m/s, said
  321), 15 degrees off (393, said 441), 90 x 300 km; the small rocket from 90 km to 120 x 300 and 80 x 1,200 km, from 90 x 900 to 500, from 2,000
  km and 55 degrees off (1,328, said 1,374), half an orbit behind in the same orbit (28), and from its pad to a station 200 km up in another plane.
- **Tests**: MeetPlanTest (500 paths, 40 whole ways flown as planned); `--orbittest NAME` with ORBIT_DOCK="vessel", ORBIT_PUT="vessel:low,high,tilt,node,where"
  and ORBIT_SEAT="vessel".

## 39. Saved the moment after undocking (2026-12-13)

- **The ship loaded with empty tanks and no air.** When vessels split (undocking, staging) the contents of every room whose valve moved wait until
  the valve has found its room again, a second or so; a world saved in that second left them out (the tanker's ship lost 1,083.7 t and its
  cabin's air). They are saved now ("waits" in gas_rooms) and taken up again on loading. Contents still waiting when the vessel splits again go on with their valve.
- **Undocked the instant a hatch had shut**, the ship's cabin was still one room with the station's and it left without its air: undocking settles the
  vessel's rooms first (GasRooms.Settle, at most 1.5 s). The air between the two hatches still goes to space.
- **A cabin shut off behind a hatch got an eighth too little air**: gas was shared out by cells, but an open hatch's cells hold half of one. By volume now.
- DockingHatchTest covers all three; `--orbittest NAME` with ORBIT_SAVEUNDOCK=NEW saves in the moment of undocking, ORBIT_ROOMS=1 lists what every
  vessel's rooms hold.

## 40. Undocking with a broken hatch (2026-12-13)

- **A ship whose nose was mined away could not undock.** Undocking only cut pairs of whole docking ports; with the hatch broken off there was no
  pair left, but the hull plates pressed against the station's still held the two together (the user's tanker ship: 504 nose blocks and the hatch
  gone, 28 plates still touching). Undocking now also parts every docking seam that no port pair used, along the plane where the most blocks of
  the two sides touch (VesselDocking.SeamCuts), and once more along the seam when a port pair's own cut leaves the hulls joined. A seam whose
  hatch is open is still refused.
- **The ENGINES page** shows "DOCKED, BUT THE HATCH IS BROKEN" with an UNDOCK button (asked twice) when a vessel has a seam but no whole pair of
  ports (VesselDocking.Broken). The ship can't dock again until it has a new hatch.
- **Tests**: DockingHatchTest docks a ship, breaks its hatch and some wall off, and undocks it along the seam (635 self-tests). `--orbittest NAME`
  with ORBIT_JOINT=1 lists ports, seams and the blocks that touch across them, then undocks. `--repairship WORLD TEMPLATE` lists what a damaged
  ship is missing against an undamaged docked copy; REPAIR_BREAK=NEW (REPAIR_KEEP=kinds to leave) saves that copy with the same blocks taken
  off, still docked. On the user's ship made so, the button undocked it in the window with the 1,782 blocks it has in their save, the 28 plates
  staying with the station. `--fccheck` waits up to 40 s for a big station's world to seat its pilot.
- **The user's ship mended** (`--repairship WORLD TEMPLATE NEW`, Diagnostics/DemoRepair.cs): the blocks the docked template ship has and the damaged
  one lacks are put back (the ones stuck on the station taken off it), the hull's skin set back to its whole length (a broken nose had
  trimmed it, and panels put back outside it held nothing: undocking shed 504 single blocks), the station's seam from the docking the nose broke out of
  dropped, the ship moved into the station's grid and docked, methane from the depot for all its oxygen at 3.6 to 1, air in its cabin, its
  engines shut and the throttle closed, and pumps moving oxygen or methane switched OFF; saved as NEW (refused if that world is there). The
  damaged save had its engines lit at 52 % and its Propellant Pump still unloading methane (293 t asked, 223.1 t moved): given methane, docked,
  the engines burnt it in seconds and the pump sent the rest back to the depot. "Earth to Ring Station 4 (repaired)" made so: undocked, 2,323
  blocks, 95.3 t oxygen and 26.5 t methane (1,463 m/s), cabin 1.01 bar.
- **Only docking ports let go** (user's rule, later the same day; it replaces the seam cut and the UNDOCK button above). A docking now keeps
  what touched across it as it was made (Vessel.DockSeam.Touch: a cell of the smaller side and its face toward the other, saved as "touch"):
  the hatches' faces and, for a ship docked into a wall or onto a nose like the tanker, the hull pressed against hull round them (25 faces
  for the test boxes' 5 x 5 walls). Undocking cuts only the docked hatches and these. A block built across the docking afterwards holds the two
  together ("Can't undock: blocks built across the docking hold the two together"); a broken hatch leaves no port pair, so the ship can't
  undock: build a new hatch where it was (its faces are among the kept ones) or mine the blocks that hold the two. The ENGINES page's box
  says so, with no button. A docking saved before this has no "touch": it cuts what touches in the docking plane now, as before.
- **Mined free**, a docking's two sides gone apart in any split (VesselDocking.Parted, from VesselSplit.Split and SplitOff): its seam goes and
  the pieces get the two names back. The user's station had kept the seam of the docking their ship was cut out of.
- **Tests**: DockingHatchTest: two blocks built across a docking hold it, taken off it undocks; a broken hatch can't undock, the ship's wall
  mined away it comes off with no seam left, "Station" and "Ship" again.

## 41. A Starship fleet and landing pads round the world (2026-12-13)

- **`--demofleet NAME`** (Diagnostics/DemoFleet.cs, the user's request): the Earth launch world (radius 300 km, the big ring station in orbit
  over it as in --demoearthlaunch) with a levelled concrete field of 225 x 145 m at 36.3 N 126.1 E, ten 15 x 15 launch pads in two rows of five
  40 m apart, and a Starship (booster and ship, no cargo) on each, named Starship 1 to 10; the player is seated in Starship 1, whose pad is
  the home pad (each launch makes the pad it leaves from its home pad). Built for the user as "Starship Fleet".
- **Eight landing pads** round the planet (Alpha to Hotel, 112 to 695 km from the field): at each named place the nearest dry, flat spot
  (LandingSite.Find, moved on a little where there is none), a 33 x 33 concrete apron, a 15 x 15 pad raised one block and four corner posts.
  They are LandingAutopilot.Pads, saved as "landing_pads" with the world.
- **The LANDING page** lists them (where, how far) with a button for each; a pad picked is landed on as built (LandingSite.AtPad), like the
  home pad. The globe marks them. `--orbittest NAME` takes a pad's name in ORBIT_LAND.
- **The loads** (FleetBoosterProp 1,200 t, FleetShipProp 330 t; CP_FLEETBOOST / CP_FLEETSHIP to try others): the booster stages at about 69 km
  and 1,560 m/s and falls back; the ship has about 2,800 m/s in a 120 km orbit. Tried first: 1,800 / 500 t took the whole stack into orbit
  on the booster (dropped later, in orbit); with 450 t or more left in its tanks the ship came down too fast to stop (its landing burn began
  17 km off at 865 m/s and ran dry). Ships that land have to be light: 1,100 / 360 and 1,200 / 330 landed within 1.3 m.
- **Flown** (headless, LAUNCH INTO IT then LAND THERE as the pages do): into 120 km at 36.3 deg, then Alpha (16 deg turn, 1,084 m/s left);
  into 45 deg, Foxtrot (987 left); into 50 deg, Delta (a 54 deg turn: said 2,554 m/s, used 2,496, 209 left); 36.3 deg, Golf (41 deg turn,
  576 left). All within 1.2 m of the pad's middle, nothing else in the world touched.

## 42. Time warp for vessels only, and the machine stutter (2026-12-13)

- **Time warp speeds up vessels only** (the user's choice; it replaces "one world clock for warp" of the plan): their orbits, flights and
  autopilots, and the player riding or floating with them. The sun and the day, machines and energy, rooms, water, animals, items and crops
  keep normal time (Game.OnRenderFrame passes the warped step to VesselPhysics, Riding and SpaceTick only). The warp backs off when the vessels'
  own steps take over 4 ms a frame (TimeWarp.BudgetMs; it was 12 ms for the whole simulation). Measured on the Starship Fleet world, seated on
  the pad: 1000x took the frame rate from 341 to 74 FPS (machines 7.3 ms, animals and items 3.6, rooms 1.3 a frame); now 340 at any warp.
- **Only the player speeds time up** (2026-12-27, the user's choice): an autopilot takes it back to 1x when its work begins or its flight is over (`TimeWarp.AutoStep`, `Come`, WarpTest), and never raises it.
- **The machine step every 0.1 s** ran all its block entity ticks in one frame: on a world with the big ring station's 28,000 crops and
  machines that frame took 9 to 11 ms against 3 (a stutter ten times a second). In the game (BlockActions.Spread) each step's ticks are now spread
  over the frames until the next step, in the same order (the rooms, rotation and energy networks still step at once, then the ticks).
  Tests, benches without a window and a future server keep them all in the step.
- **Gas compressors switched off** no longer search their pipes for every gas each step (the fleet's ten idle ones took 0.33 ms a step; 0.06 now);
  one an airlock panel waits on still reports.
- **What is left** (steady state, both worlds): no frame over 8 ms after the first 10 s on the fleet world but one; the first 10 s after loading
  fill the big rooms (about 3.8 s of flood fill at 2 ms a frame) and build the energy networks once (37 ms). Machine lists made again every 2 s
  cost about 1.2 ms. The ring station world runs at 160 to 190 FPS, the cost now mostly drawing it.
- **Benches**: CP_WARP=level runs a bench warped; CP_SLOWMS=ms lists every frame longer than that (SLOW lines); the bench prints ROOMS (edits,
  flood fills, fills started) and REBUILDS (machine lists, energy networks, with their time). `--benchleak NAME machines` profiles the machine step headless.

## 43. Drawing big vessels faster (2026-12-13)

Measured on the user's ring station world (RX 5700 XT, their settings): seen from outside it ran at 153 FPS, inside the ring's hall at about
220. Three changes, each with a switch to compare (Rendering/MovingParts.cs):

- **Inside out of sight** (CP_VESLOD=0 to turn off): a vessel the camera is not inside draws, of its sections more than 150 m off, only their
  outside faces (VesselMesh puts them first, ExtN). The camera is inside a vessel when it is in one of its rooms or anywhere in its ring's band;
  the two halves of a ring station's bearing count as one (the hub sees the hall up the spokes), and a vessel is drawn whole while the camera is in
  any vessel's sealed space within its reach. Outside the station: 2.62 M quads drawn became 1.04 M, 153 FPS 200; inside, nothing changes
  (pictures the same: the first try counted the foot of a spoke as outside and left a far building out; anywhere in the band is inside now).
- **Batches** (CP_VESBATCH=0): the sections of 2 x 2 x 2 chunks (about 32 m) share one GPU copy and one push; 2,700 draws became about 800 and
  the CPU recording them 1.7 ms a frame 1.1 (outside 1.07 to 0.37). A batch is made again when one of its sections is; the sections keep their water.
  On its own this left the GPU the limit (a quarter of the pixels gave 225 to 250 FPS: the vertices, not the pixels).
- **Facing away** (CP_VESFACING=0): a batch's faces are grouped by the way they face (outside and inside, six ways each); a group that cannot
  face the camera is not drawn. Bent faces round a ring are a few degrees apart in a batch: the test allows for that (GroupFaces), so it only
  ever leaves out what faces away. Crossed plants are two faces back to back, as before. Inside the hall 2.47 M quads became 1.40 M (GPU 4.2 to
  3.2 ms), 210 to 263 FPS; outside 1.03 M to 0.53 M, 214 to 236.
- **Together**: the ring station world from outside 153 to 236 FPS, inside the hall about 220 to 263. The Starship Fleet world is unchanged (345).
- The bench prints the quads drawn for vessels a frame, and VesselMesh rebuilds (all at loading: 3,661 on the ring world, 2.2 s spread over frames).

## 44. Flying and the first half-minute after loading (2026-12-13)

Measured flying the camera from the user's beach in Starship Fleet (render distance 12, their settings, 1920 x 1080): terrain never falls
behind, even at 250 blocks/s (at least 124 blocks of it ready ahead, 1,700 chunks generated a second on the workers). The frame rate fell while
flying, for two reasons fixed here (Rendering/Effects/Shadows.cs, Energy/GasRooms.cs):

- **Shadows drawn again while moving.** The cascades follow the camera in snapped steps: cascade 1 (the whole chunk range, the costly one) every
  6.75 blocks at render distance 12, cascade 0 every 1.75. They now move in bigger steps where they have room: cascade 0 in 32 texels (3.5 blocks;
  past its edge the shader uses the next cascade), cascade 1 in steps up to 40 blocks within its 48-block margin past the farthest chunk, cascade
  2 in 64 texels; along the light 128 texels (its depth range is hundreds of blocks). Pictures the same. At 60 blocks/s: cascade 1 drawn 15 times
  a second became 7.6, cascade 0 41 became 24; shadows 2.5 ms of the GPU a frame became 1.2.
- **The rooms filled again after loading.** A station's hall (9.6 million cells) took 3.8 s of flood fill on the main thread, 2 ms a frame for
  the first half-minute or more. In the game a vessel room's fill now runs on a background thread (GasRooms.BackgroundFills): it only reads the
  vessel's blocks and writes its own fill, taken up on the main thread when done (an edit meanwhile makes it fill again, as before; a fill that
  fails because the vessel changed under it is done again on the main thread). Planet rooms and undocking (Settle) fill on the main thread as
  before, and so do tests. The main thread's part: 3.8 s became 16 ms; all rooms filled, the hall with the same 9,627,516 cells.
- **Together**, flying: 30 blocks/s 87 to 96 FPS (frames over 25 ms 26 to 8), 60 blocks/s 79 to 93 (43 to 15), 150 blocks/s 51 to 68.
- **Benches**: FLYREADY (how far ahead terrain is ready), SHADOWS (each cascade's redraws a second, moved or for changed chunks), ROOMS (with
  rooms not filled yet and the largest), CP_SIZE=WxH for the window. What is left while flying is mostly the terrain in view (coarse terrain
  beyond 160 blocks halves it) and the vessels' own physics.

## 45. The planet from orbit: cheaper, more detailed, and its clouds (2026-12-13)

(The clouds are others since 2026-12-27: README, "Clouds in layers".)

Measured looking down from 90 km (the user's settings, 1920 x 1080; CP_ORBITCAM="km,lat,lon" puts the bench camera there): 170 FPS, the planet's
far terrain 2.75 ms and its sea 2.1 ms of the GPU, though only ~150,000 triangles. Without clouds it was 0.5 ms each: the cost was their shadows.

- **Cloud shadows far off.** Every pixel of the planet looked up the cloud noise where the sun's ray crosses the layer, the sea twice. The 128^3
  noise had no mips: from orbit its 850 m shapes were read 10 to 15 texels a pixel apart, speckle that missed the cache. It has a mip chain now
  (CloudNoise.Mips) and far lookups take the copy that fits the pixel (cMip, cDensL, cWeatherL); the clouds up close read the full one as
  before (textureLod 0). Up close nothing changes.
- **The sea far off** no longer works out its waves, ripples and foam where they fade to nothing (past 520 / 220 m): the same picture.
- **Twice the detail**: a far terrain patch is a 16 x 16 grid (LodTerrain.Grid; it was 8 x 8): the triangles cost little.
- **Clouds from orbit** (the user's request). The cloud pass gave up 70 layer-thicknesses away (16 km here), so none were drawn from orbit,
  only their shadows. More than 8 km over the layer it now looks once where the view crosses the layer's middle (the mip that fits), lit as the
  marched clouds are; 8 to 12 km up the two blend. The distance targets are half floats (65,504 m at most): from 90 km the ground's and the
  clouds' distances both overflowed and the composite dropped the clouds; a cloud's is kept under 60 km, and a scene distance past that is far.
- **Weather systems.** The 4.3 and 11 km noise covered the planet evenly (a grid of specks from orbit). A large weather of 37 and 53 km
  (cLarge, periods that don't divide each other) now makes whole regions overcast and others clear, everywhere (the clouds over the ground are
  the ones seen from orbit); a marched ray looks it up once where it enters the layer (gCL).
- **Measured**: 90 km 170 to 283 FPS (GPU 5.7 to 3.3 ms) with clouds now drawn; 500 km 492 to 660; the beach unchanged (146). Flying through
  thick cloud is still the costly case (the marched clouds: 8.6 ms at 3 km under a cloudy region). `--dxshaders` compiles them all for DirectX 11.

## 46. The LOD's flash, and weather on the planet's scale (2026-12-13)

- **The far terrain flashed** when moving or turning (since the LOD was added): patches unused for 240 frames (under a second at 300 FPS) were
  thrown away, and so was every patch drawn as its four children (only drawn patches were marked used). Turned back toward them, or with one
  child not made yet, there was nothing one level coarser to fall back to and whole regions dropped to the coarsest patches for a few frames.
  Patches are kept 30 s now (by time, not frames; at most 6,000, about 100 MB, the oldest go first), and a patch drawn as its children is kept
  (made if missing) so it covers for a missing child. Spinning the camera (bench CP_SPIN=deg/s; CP_LODOLD=1 the old keeping; the bench's
  LODFALLBACK line): 20 km up, a region fell back far in 3,121 of 6,797 frames before, 47 now (loading); at the user's beach 2,756 of 4,887,
  19 now.
- **Clouds too even.** The large weather (section 45) was 37 and 53 km: still a few dozen round a planet 1,885 km round. It is 420, 160 and
  53 km now, plus the climate's bands as on Earth (cloudy at the equator, a clear belt round 27 degrees, stormy round 55) and clear sky more
  often (cLarge). From 1,500 km a few great systems and open oceans; from 90 km the equator's band and the clear belts either side.
- **Is the far terrain flat?** No: each vertex sits at the terrain's real height (BuildLodData: R + the height there), lit by normals from its
  neighbours; mountains are relief. But the highest ground is about 250 m on a 300 km planet (0.08 %; Everest is 0.14 % of Earth), so from orbit
  it is almost flat, as it would be.

## 47. Every vessel in water and air: buoyancy, flooding, water drag (2026-12-13)

The user asked for planes, boats, cars, trains, submarines and helicopters built from blocks, with no vessel knowing what it is: every
vessel follows the same rules, and buoyancy is there for a rocket or a car as much as for a ship. The order agreed: (1) water and air as
mediums, (2) motors and propellers, keel and rudder as wings in water, (3) wings and control surfaces, controls picked by each part's place
as the RCS picks thrusters, (4) wheels, (5) rotors, (6) joints and rails, (7) submarines. Later: aircraft carriers, and the landing
autopilot landing a rocket on one. This is step 1 (Vessels/Buoyancy.cs).

- **The planet's water stays where it is**: a ship does not push the sea aside. Each vessel works out which of its own cells are dry. Its
  cells (its box, a hull's inside and skin) are a graph joined across every face neither cell seals (Blocks.SealedFaces: where air goes,
  water goes) and to the outside across faces onto open space. Built when the vessel is first near a liquid, again at most twice a second
  while it changes; a vessel on dry land never builds one (the liquid is looked for first, in the column under its middle: sea, lake or
  lava, any liquid by its density). Over 1.5 million cells (a ring station) it has no water rules.
- **Where water goes**: a cell whose bottom is under the surface, joined to the outside by such cells. An open boat's hold stays dry until
  its rim goes under; a sealed hull stays dry; a hole under the waterline lets water in. Cells with the open sky above them in a straight
  line are wet at once (the sea round the hull, a hold swamped). Behind an opening each compartment fills from the bottom up at 0.6
  sqrt(2 g d) m^3/s through each 1 m^2 face (d: the water outside over the water inside), and drains at once when the surface outside drops.
  A vessel filling never sleeps; one afloat in balance (held up within 0.5 % of its weight, not filling) sleeps like one on the ground, and
  a vessel asleep has its cells worked out once (a world opens with every vessel asleep).
- **Buoyancy**: the liquid's weight for each dry cell's share under the surface, at their centre (cells more than 2 m under summed at each
  look, ten a second and when the surface moved a metre on it; those near the surface each step). A ship floats as deep as its weight
  needs and rights itself when its weight is low. The liquid soaks up bobbing (heave damped at about a seventh of critical) and rocking.
- **Water drag**: each side's silhouette faces split between the air and the liquid by how far under they are; the liquid's drag on its
  share at its own centre (1/2 rho v (v + 1 m/s) Cd A: the extra metre a second is the waves it makes), at most half the speed there in a
  step (a light boat hitting the water fast bounced back out).
- **Air**: the air's weight for its blocks' own volume (their collision boxes: a full block 1 m^3, a plate a sixteenth) and for each sealed
  room, less the gas in it (rho_air x room - its gas's kg). A room of air at the outside's pressure nets nothing; a room of hydrogen lifts.
  New block: Envelope Fabric, a plate of 0.5 kg that seals the face it lies on. A 12 m cube of it with a valve and 1 bar of hydrogen (882 kg,
  1,728 m^3, 143 kg of gas) rises; filled with air it falls.
- **Dry inside**: the player and animals are not in water in a dry cell (Buoyancy.DryAt: swimming, the underwater view), and the planet's
  water is not drawn there: the vessels afloat nearest the camera (up to 4) give the shaders their dry cells near the surface as bits in the
  frame's uniforms (uDryM, uDryN, uDryB: 65,536 cells), and terrain.frag drops planet water in them. CP_DRYMASK=0 draws it as before.
- **Ground contact, faster**: each planet chunk keeps a bit for each of its 32 layers with anything a corner can hit (liquids never; a chunk
  wholly over the highest ground that nobody built in holds nothing), and a vessel's corners are tested by 8 m boxes, a box in clear layers
  passed at once. A Starship afloat tested its 5,000 corners against the blocks every step (140 ms a second); a balloon or a rocket just off
  its pad, in chunks never made, took the slow way too.
- **Checks** (FloatTest, 11): on a flat sea under 9.81 m/s^2 a sealed box of planks floats 2.48 m deep (its weight needs 2.48), an open one
  2.07 m (2.06) with its hold dry; with a glass floor 4.23 m (4.23); holed in the floor it fills over seconds, its deck under 13 s later, and
  sinks; tipped 15 degrees it rights itself to 0.2; pushed at 3 m/s on the water it slows to 1.1 m/s in 5 s; the balloon as above.
- **Demo** (--demofloat NAME): on open sea near land a barge of planks (9 x 4 x 24, a glass cabin on deck: it trims 4 degrees by the stern),
  an open boat, a leaky barge (glass floor, a hole cut as the world is saved: it fills and sinks once open), an empty Starship set upright on
  the water (top-heavy, it falls over in about 20 s and floats on its side, 403 m^3 under for its 414 t) and the hydrogen balloon (it rises
  about 8.5 m/s, turned so its heavy valve hangs down, until the thinner air holds up just its weight). Settling, the world's physics took
  23 ms a second of game time with the Starship awake (the water's part about 6 ms).

## 48. Propellers, fins and rudders, and the helm (2026-12-13)

Step 2 of the plan in section 47: parts that push on whatever they are in, so boats can be driven (Vessels/Propulsion.cs).

- **Propeller** (new block, 150 kg): electric, 184 kW at full throttle from its network (touching a battery or on a cable), a
  0.9 m disk. It pushes away from its north face like an engine's nozzle, and its thrust is what that power gives its disk in what it is in
  (momentum theory: P = T (V/2 + sqrt(V^2/4 + T / 2 rho A)), 75 % of the power ahead, 50 % astern): 28.9 kN standing still in water,
  3.1 kN in air (the ratio (1000 / 1.2)^(1/3) = 9.4), nothing in a vacuum. The throttle runs -1..1 on a vessel with propellers (astern);
  crossing zero it stops there until the key is pressed again. Its blades turn as drawn. A battery (2,000 E) runs one for 133 s at full.
- **Fin** (the rocket's fin block, now with lift): a flat plate that pushes along its normal by 1/2 rho v^2 S CN(a) in the flow it meets,
  CN = 2 pi A / (A + 2) a (A its aspect ratio, 1: 2.09 a radian) up to the stall at 17 degrees, then toward a flat plate's 1.2 sin a, and
  skin friction. A keel in water, a tail on a rocket. Its old flat-plate drag (1.05) is 0.05 now: the fin's own force is that drag. The
  small rocket of --demolaunch still flies its whole mission and docks (1,699 s).
- **Rudder** (new block): a fin hinged about its up, turning up to 30 degrees at 69 degrees a second. With a key held it turns, to the stall
  at most, whichever way gives the torque asked for (worked out from where it is, as the RCS picks thrusters: a rudder at the bow turns the
  other way); with nothing held, the SAS turns it to brake the turning. A fin behind a propeller is in its wash (1.5 x the induced speed
  through the disk faster), so a boat steers at any speed, as real ones do.
- **Helm** (new block, a seat with a wheel): a command seat whose front is where the vessel goes (a pod's top is where a rocket goes).
  W / S pitch about its right, A / D turn about its up, Q / E roll about its front; the chase camera keeps the horizon level (the boat
  heels, the view doesn't) and stays over the water.
- **Assembling without a launch pad**: a vessel touching no ground at all is assembled where it is (a boat built in the water floats off,
  a craft built on nothing falls); touching the ground it is refused as before.
- **Fixed on the way**: the water's rocking damping (section 47) damped turning about the vertical too (a boat with full rudder turned
  at 0.13 rpm); it damps only rocking now. The water's extra drag at low speed (the waves it makes) is 0.3 m/s, not 1.
- **Checks** (BoatTest, 9): a 5 x 3 x 12 planks boat with a battery, a propeller under its stern, a rudder in the wash and a keel: 28.7
  kN at the start (momentum theory 28.7); it settles at 2.0 m/s (its blunt bow is a 5 x 2 m plate pushing water); the rudder turns it left
  61 degrees in 15 s and right 133 in 30, and the SAS stops the turn; astern 1.7 m/s; no push with the battery flat; the same propeller in
  the air 9.4 times weaker; a keel slows sideways drift (0.94 m/s against 1.10 after 3 s); a helm's frame faces where it points; a fin's
  lift curve.
- **Demo** (--demoboats NAME): a motorboat 3 x 3 x 16 (108.9 t) with eight batteries and three propellers, a rudder in each one's wash, the
  player at its helm. Full throttle: 3.6 m/s (13 km/h) at 65.6 kN; A held at full: 0.8 rpm, a circle about 22 m across, heeling 14
  degrees, 1.8 m/s. Bench switch CP_HELM=throttle,turn holds the keys.
- **Not yet**: drag sees only each cell's face, not the slope a stepped bow makes, so block hulls are slow; propellers have no torque
  reaction (helicopters, step 5); a burning engine to turn a propeller (only electric ones now).

## 49. Wings, control surfaces and jets: planes (2026-12-14)

Step 3 of the plan in section 47: the fin of section 48 becomes a wing, control fins learn to fly a plane, and an engine that breathes air.
Nothing knows it is a plane: the same parts on a boat or a rocket do the same things (Vessels/Propulsion.cs).

- **A fin is a wing**: the flow meeting it at an angle a lifts it across the flow (1/2 rho v^2 S CL) and holds it back along it (CD):
  CL = 2 pi A / (A + 2) a up to the stall (17 degrees), CD = 0.02 + CL^2 / (pi A 0.8), the longer the wing the less its lift costs; past
  the stall over the next 20 degrees toward a flat plate's (1.2 sin a along its normal). Before, it was pushed along its normal only (the
  plate's drag even at small angles).
- **Fins side by side are one wing** (Propulsion.Panels): neighbours in one plane with their normals the same way. Its aspect A is its span
  squared over its blocks, the span taken across the flow (the plate's two axes weighted by the flow's way in it), and twice that for each
  end against another block of the vessel (a wing root on a fuselage: the air can't spill round it). A 5 x 2 half wing on a fuselage:
  aspect 5; a lone block: 1. A keel under a hull, a rudder under a stern: the same rule.
- **Wing** (new block, 30 kg): a flat plate lying flat (normal up), 1 m^2. **Control Surface** (new block, 25 kg): a plate lying flat
  hinged across (its x), turning 25 degrees: elevators and ailerons are the same block, the physics picks what each does. A fin's normal and
  hinge are any of its block's axes now ("normal", "hinge": x, y or z).
- **Control fins, the pilot's**: each tries nine angles and turns to the one that turns the vessel most the way asked, in the flow it meets
  (so past the stall only when that still turns it more), in proportion to how much of its turn is that way. Ailerons turn opposite ways by
  themselves; a tailplane's elevators also help roll.
- **Control fins, the SAS's**: with nothing pressed it holds the tilt (pitch and bank) the vessel had when the keys were let go (the way up
  as seen in its own frame, so its course is free), taking a second and a half, and turns about the vertical as fast as its course turns
  (the nose follows where it goes: a banked plane turns, a boat stops turning). On top of what each fin does undeflected (a plane's tail
  keeps it pointing into the wind), and each fin's trim builds up from it over a fraction of a second (a nose-heavy plane's elevators sit
  2 degrees up). HoldSpin mode holds the spin as before.
- **Jet Engine (Methane, Air)** (new block, 250 kg): an engine whose oxidizer is the air (air_breathing: thrust 15 kN at sea level, Isp
  3,000 s on its fuel alone, 0.51 kg/s of methane). Its thrust and its fuel go as the oxygen in the air there (at most 1.2 times), none in a
  vacuum, in air without oxygen or under water. Staged and throttled like any engine; it takes fuel from the tanks it touches.
- **Stepped hulls**: a silhouette face in a staircase (the lines either side of it one or two blocks further out on one side and in on the
  other) meets the flow at a slant and gets Newton's cos^2 of it, 1 / (1 + g^2) for g steps per block (at least 0.1): a 7 m bow stepped one
  block a row has 12.0 m^2 of drag instead of 16.8. A lone step, a peak or a cliff is not a slope.
- **The HUD** shows the fuel of each propellant a vessel carries (CH4 too), and on a vessel with wings: their angle of attack, what they
  lift as a share of its weight, and STALL when any is past its stall.
- **Fixed on the way**: a vessel's fins together can take at most half the speed across them in a step (each fin could; 41 of them threw a
  plane hitting the sea out at millions of m/s).
- **Checks** (PlaneTest, 10; run last, on a planet of the game's own size, 300 km, with its own gravity and air: the self-test's world
  is put back after): a wing's aspect from its span and root; two jets' 26.7 kN 1 km up (0.90 bar), none in a vacuum or under water; a
  2.5 t jet (SelfTest.BuildJet) hands off at full throttle held level by the SAS at 144 m/s, wings 97 % of its weight; a second's pitch up
  and the SAS holds the new pitch (climbing 41 m/s); ailerons opposite, rolling at 140 deg/s both ways; banked 43 degrees and let go it
  holds the bank and turns 73 degrees in 20 s (g tan(bank) / speed: 78); stick back at idle the wings stall and the nose drops; it glides
  3.0 to 1 with no fuel; a stepped bow's drag. BoatTest's fin check is now on CL and CD.
- **Demo** (--demoplanes NAME): the jet flying 600 m over the sea near land, its engines lit at 70 %, the player at its helm. Hands off
  for 30 s: 114 m/s (411 km/h), 23 m lower; banked 46 degrees and let go: 4.1 deg/s.
- **Not yet**: wheels (step 4: it can't take off from the ground yet, only start in the air); drag counts a face the flow meets at a slant
  by its projected area (a long fuselage at 10 degrees has a lot of drag, so block planes glide about 3 to 1; slender rockets would change
  with it); no downwash on the tail; the SAS doesn't pull back in a turn (it loses height unless the pilot does).

## 50. Wheels: cars, and planes that take off from the ground (2026-12-14)

Step 4 of the plan in section 47. A wheel is a part like any other: nothing knows it is a car or a plane's undercarriage
(Vessels/WheelPhysics.cs).

- **Wheel** (new block, 60 kg) and **Drive Wheel** (new block, 90 kg): a tyre 0.45 m in radius in a block, rolling along its north (placed
  facing away from you: its front is where you look). Key "wheel": radius, travel, load, grip, steer, brake, torque, power. The Wheel
  steers 35 degrees and brakes; the Drive Wheel brakes and has an electric motor (900 N m, 61.3 kW at full throttle, from its
  network like a propeller: a battery or cable touching it) and doesn't steer. Without power a Drive Wheel just rolls (a plane's main gear).
- **Its spring**: the tyre reaches from the hub (the block's middle) along the block's down; what it finds there (the planet's blocks or
  another vessel's) presses its spring in, which pushes back by load x g / (travel / 3) per metre (its load rating, 1,000 kg, presses it a
  third of its 25 cm in), damped at half of critical for the mass it carries, solved as a soft constraint (stable at any step or mass).
  Past its travel it bottoms out hard. The tyre's own bottom corners are not ground contacts while it stands on its wheel (they would
  scrape); its other corners are, so a wheel on its side touches like a block.
- **Its grip**: across the tyre it doesn't slide, along it it rolls, held back by its rolling resistance (1.5 % of its load) and its brake
  (its torque over its radius), pushed by its motor (its torque over its radius, at most 90 % of its power over its speed). All of it
  together at most its grip (1) times its load: past that it skids (SKIDDING on the HUD).
- **Brakes**: B (held). With the throttle at zero and under 0.3 m/s a vessel's wheels hold by themselves (it doesn't roll away parked,
  and it can sleep). The throttle goes past zero (astern) on a vessel with driven wheels, as with propellers.
- **Steering**: a wheel that steers turns, as the pilot asks (A / D), the way that turns the vessel that way, worked out from where it is
  against the centre of mass and the way it rolls (front wheels one way, rear wheels the other, a plane's nose wheel; backing, the other
  way). No sharper than its grip holds at its speed, nor than would tip the vessel over: g times its wheels' spread each side of its
  centre of mass over the height of its centre of mass above them (a tall narrow cart slows its steering before it rolls over).
- **On another vessel**: a wheel stands on a vessel's blocks too; the push goes back into that vessel (unless it is asleep or half of a
  ring station: then it is a wall). Carriers come later.
- **Drawn**: the wheel's moving part steers ("angle") and rolls at the speed the ground passes under it ("angle2").
- **The HUD**: WHEELS: how many of them are on the ground, BRAKES or HOLDING, SKIDDING.
- **Checks** (WheelTest, 9; run last, like PlaneTest, on a planet of the game's own size with its gravity and air, on a strip of asphalt
  1.5 km long laid over the open sea): a 3.15 t car (SelfTest.BuildCar: a 5 x 5 floor on four wheels, two of them driven from a battery)
  set down on its wheels carries 99 % of its weight on its springs (6.3 to 6.9 cm in: weight over four over the spring, 6.6), its floor
  0.88 m up, nothing else touching, and sleeps; full throttle 10.8 m/s in 10 s (12.7 the most its motors' torque allows), dead straight,
  its wheels' turning matching the distance; A held: front wheels 15 degrees, it turns 126 degrees in 4 s at up to 0.80 g sideways,
  sliding at most 6 degrees, upright; braking from 16 m/s in 23 m (0.60 g: its brakes give 0.57), then it holds and sleeps; astern 4.4 m/s
  after 4 s; standing on a parked vessel's deck the same way; the jet (BuildJetOnWheels: a nose wheel and two main wheels on struts)
  at full throttle, stick back at 60 m/s: lifts off after 509 m at 73 m/s, 117 m up 20 s later, no tail strike.
- **Demo** (--demowheels NAME): the runway over the sea (25 m wide, a 160 m square at its start), the car parked on the square with the
  player at its helm, the jet at the runway's start facing down it. Jet: Z for full throttle, from about 60 m/s hold S to lift its nose.
- **Not yet**: a wheel is a ray from its hub, so a 1 m step taller than its hub is met by its block's corners (the ground pushes the
  vessel up onto it: it climbs blocky steps with a jolt); no wheel spin or locking (a braked wheel slows the vessel to what its tyre
  holds, it never spins up); heavy vessels need more wheels (one carries 1,000 kg well, about 3 t bottomed out); no retracting gear.

## 51. Rotors: helicopters (2026-12-14)

Step 5 of the plan in section 47. A rotor is a part like any other: one rotor and a small one at a tail, two in tandem or four in a
square fly by the same code, and nothing knows it is a helicopter (Vessels/Rotors.cs).

- **Main Rotor** (new block, 300 kg): a disk of blades 10 m across (tips at 200 m/s), up to 736 kW from its network, pushing away
  from its north face (placed on top of a craft, its face down on what holds it: it pushes up). Its cyclic tilts its push up to 8
  degrees. **Tail Rotor** (new block, 60 kg): 2.4 m, 123 kW, no cyclic, and it pushes both ways (half as hard backwards). Key "rotor":
  diameter, power, tip, cyclic, reverse, hand. Right click a rotor: it turns the other way.
- **Its push**: momentum theory for a disk the air also crosses (Glauert): standing still a main rotor gives 38.8 kN at full power;
  going edgewise through the air the same power gives more (translational lift: half power, 24.5 kN standing, 40.4 at 30 m/s); climbing
  through its own wash, less. At most what its blades hold before they stall (a thrust coefficient of 0.012: 46 kN at sea level), less
  as it goes edgewise faster (its retreating blades: none at 45 % of its tip speed), none in a vacuum.
- **Its torque**: the power it takes over its blades' speed turns the vessel the other way (a main rotor hovering a 2.2 t helicopter:
  7.5 kN m). Something has to hold it: a tail rotor pushing sideways at the end of a boom, or a second rotor turning the other way.
- **Collective and cyclic, for all of them together**: the throttle is how hard they lift (its share of what they give at full power);
  each rotor's push and its cyclic's tilt are set so that together they lift as asked, push nothing sideways, and turn the vessel as
  the pilot or the SAS asks, their torques included. When they can't do all of it, staying upright comes first, then lifting and turning,
  and least the push sideways. No more turning is asked of them than they can give (a quick turn asked of a tandem otherwise tipped it
  over). The tilt of each push turns the vessel by where it is (r x F) and by its hub's moment (as if 1 m further out for a 10 m rotor).
- **Power**: a rotor asks its network for the power it used last step and 8 % of its rating more: it spools up in about a second. The
  share it gets limits what it can push next step.
- **Gas Turbine (Methane, Air)** (new block, 220 kg): up to 736 kW for its network when it is used, burning methane from the tanks
  touching it or on its fuel lines (as an engine's) with the oxygen of the air: 30 % of the fuel's heat, 1,223 E a kg (a hovering
  helicopter burns about 90 kg an hour). As much as the air's oxygen allows (none in a vacuum or under water). A battery (2 t, 613 kW)
  can't lift itself on rotors; this is the "burning engine to turn a propeller" section 48 had not yet: boats and cars can use it too.
- **The SAS on rotors**: holding a tilt as with fins (tipped forward, it flies on); held level, it hovers: it leans to stop the vessel
  going along the ground and, built up over seconds, against a steady push (a tail rotor's push sideways: a helicopter hovers leaning 3
  degrees, as real ones do). Turning about the vertical (A / D) it keeps doing that. Its nose follows its course only as far as it goes
  where its nose points (cos^2 of the angle): a craft drifting sideways or backing holds its heading (planes and boats as before).
- **Throttle at zero**: the rotors idle (no lift, no torque): a craft set down settles and sleeps.
- **The HUD**: ROTORS: their lift and its share of the vessel's weight, the power they take, HOVERING.
- **Checks** (RotorTest, 9; run last, on the 300 km planet over the open sea on a 60 m pad of asphalt): a main rotor's push against
  momentum theory, more edgewise, none in a vacuum; a 2.2 t helicopter (SelfTest.BuildHeli: a 3 x 5 floor, a turbine between two methane
  tanks, the main rotor on the turbine over its centre of mass, a cable boom 7 m back to a tail rotor) on the pad at zero throttle burns
  nothing; at 75 % it lifts off in 1.7 s and climbs at 9 m/s, its turbine burning 1 kg for every 1,223 E it makes; hands off it hovers
  20 s tilted at most 3 degrees, not turning, drifting 0.3 m, its tail rotor pushing 944 N x 8 m against 7.5 kN m; D held 3 s turns it
  120 degrees on the spot, let go it stops; the collective lowered it sets down on the pad and sleeps; up again, W for a moment and the
  SAS holds it tipped 13 degrees: 22 m/s after 15 s at its height, S back to level and it hovers again; without its tail rotor it spins
  at 265 deg/s; two main rotors in tandem turning opposite ways (3.4 t, SelfTest.BuildTandem, no tail rotor) hover level and turn
  77 degrees in 3 s by tilting their pushes opposite ways.
- **Demo** (--demorotors NAME): the pad over the sea, the helicopter on it with the player at its helm and the tandem beside it. Shift
  raises the collective (about 55 % hovers the helicopter); let go of the other keys held level and it hovers; W / S tip it forward and
  back, A / D turn it, Q / E bank it; X idles the rotors.
- **Not yet**: the blades are drawn 10 m across but only the hub's block collides (no blade strikes); no ground effect, vortex ring state
  or autorotation (a craft with its rotors stopped falls); no rotor wash on fins; a rotor's spin direction is set by hand, not by its
  neighbours.

## 52. Joints and rails: trains (2026-12-14)

Step 6 of the plan in section 47. Two new rules, for every vessel: vessels can be joined (the ring station's bearing made general), and a
wheel with a flange follows a rail. A train is a locomotive, wagons and carriages coupled on a track; nothing knows it is a train
(Vessels/Joints.cs, Vessels/WheelPhysics.cs).

- **Joints**: two vessels stay rigid bodies of their own, joined at a point. A ball joint holds a point of one on a point of the other (a
  coupling); a hinge also holds their axes in line, so all they can do is turn about it (a pivot). Joined vessels step together, a step
  at a time: their forces and contacts first (the ground, wheels, other vessels), then the joints' impulses, then they move (the vessel
  step is in two halves for this: VesselPhysics.StepParts). So a joint holds exactly what the contacts leave: a carriage's whole weight
  goes through its pivots onto its bogies' wheels. Twelve rounds through a group's joints in turn; each impulse equal and opposite on the
  two sides (momentum and angular momentum kept); a gap closed a fifth a step, at most 1 m/s. Joined vessels don't collide with each
  other, never coast on rails (orbits), and sleep all together. One asleep is a wall that doesn't give until the other side moves at the
  joint, or one of them wants to move (then all wake: a train starting). Held up by a joint on something standing, a vessel stands
  too; the joint's push is felt aboard as the ground's is (1 g on a carriage carried only by its pivots).
- **The control line**: the vessel with the pilot's seat (else the first with a seat) gives the vessels joined to it its throttle and
  its brakes, as a train's control line does: B in a locomotive brakes every wagon. Wheels hold at a standstill with the throttle at
  zero only when all of a train is still (not a wagon being pushed).
- **Coupler** (new block, 80 kg, key "coupler": strength in kN, 400): two couplers of two vessels that meet face to face (touching,
  within 0.5 m of each other's line: the knuckle gathers) couple on their own, a ball joint pulling their faces together. Past its
  strength it breaks. Right click: open (uncoupling it; an open coupler doesn't couple), again: closed.
- **Pivot** (new block, 120 kg, key "pivot"): what is built on its face turns about it. As soon as there is something on its face, held
  to the rest by the pivot alone, the vessel is cut there into two vessels joined by a hinge through the middle of its face along its
  facing (a bogie under a carriage: facing up). Saved with the world, both kinds (JSON "joints").
- **Rail** (new block, 1.5 t, tag "rail"): a full block of ballast with a sleeper and a rail on top, on the planet or on a vessel. A rail
  is a line of rail blocks joined face to face (or a block up or down: slopes); a track is two of them, three blocks apart (two blocks
  between them: two rails 2 m apart meet corner to corner in a bend laid in steps, and a wheel there would be pulled between them).
  Bends are laid in steps; the wheels follow them smoothly: a wheel's rail line is fitted through the middles of up to 8 rail blocks
  each way along its rail from the one under it, the near ones counting most (within 0.17 m of the true curve).
- **Rail Wheel and Rail Drive Wheel** (new blocks, 150 and 220 kg): steel wheels (radius 0.45 m, a stiff spring: 0.1 m of travel, 3 t
  a third in), grip 0.3, rolling resistance 0.002 of their load (a tyre's 0.015: key "roll"), brake 3 kN m; the drive wheel a motor of
  3 kN m and 245 kW. Their flange (key "flange": 1) pulls each onto its rail's line by a spring, as a coned tread does, up to its
  flange times its load: past that it climbs off (too fast round a bend; a wagon at 35 m/s into a 117 m bend tips off). Two side by
  side on two rails are a wheelset: the pair centres between the rails, each wheel keeping its place on its axle. On a rail its tyre's
  own grip across is not used (a vehicle's fixed axles would have to slide sideways round a bend); where its own point is over the gap
  between two rail blocks of a bend laid in steps, it rides on its rail's top.
- **The planet's grid is not 1 m**: its blocks are 1.15 by 1.18 m where the test runs, and skewed 3 degrees. Rails three blocks apart are
  3.45 m apart there (up to 3.6 across a bend), a vehicle's wheels 3 m: each wheel runs that much off its rail's line, the vehicle in the
  middle. (Tests measure along the grid's own cells for this.)
- **Also**: Wheel, Drive Wheel, Main Rotor, Tail Rotor and Gas Turbine can now be built into a vessel from blocks (VesselAssembly refused
  them: "can't be on a vessel yet"), as can couplers and pivots.
- **The HUD**: WHEELS: how many on rails; JOINED: how many vessels, their mass, the couplings (the most force through one) and pivots.
- **Checks** (TrainTest, 11; run last, on the 300 km planet over the open sea: a track 460 m straight, a quarter bend of 100.5 blocks,
  200 m straight): a 7.1 t wagon set down carries its weight on its four rail wheels, in the middle of the track, and sleeps; a carriage
  on two bogies (SelfTest.BuildBogieCar) is cut by its pivots into the carriage and two bogies, their wheels carrying 101.6 % of its
  weight, and sleeps; the 14 t locomotive (SelfTest.BuildLoco: four drive wheels, two gas turbines between two methane tanks) backs onto
  the wagon at 1 m/s and couples, its momentum kept to 1.5 %; pushed on, the wagon couples to the carriage: a train of 5 vessels,
  31.3 t; full throttle to 12 m/s, 67 s along the straight and round the bend (93 degrees, the track's own), every wheel on its rail all
  the way, the couplings and pivots at most 0.5 mm apart, 45 kN through them at most; in the bend its bogies turn 3.1 degrees against
  each other (the track: 2.9); aboard the carriage its weight is felt (0.99 g); B in the locomotive stops the train at 0.26 g (all its
  wheels' brakes or grip: 0.25; the locomotive's alone 0.09), and it sleeps; uncoupled by a right click, the locomotive and wagon pull
  away and the carriage stays; saved and loaded, the joints as they were; a wagon at 35 m/s into the bend comes off.
- **Demo** (--demotrains NAME): the test's track over the sea, the train on it coupled (locomotive, wagon, carriage), the player at the
  locomotive's helm. Shift / Ctrl the throttle (past zero: astern), B the brakes, right click a coupler to uncouple.
- **Not yet**: no switches (points: a rail block with two ways on), no buffers (couplings push and pull alike), no slack; joined vessels
  don't collide with each other (two carriages on a tight bend can pass into each other); a locomotive turned round in a train drives
  against the others (its throttle is given as it is, not by which way it faces); the ring station's bearing is still its own (a pivot is
  the general one); a hinge turns freely (no motor, no lock).

## 53. Submarines: ballast and crush depth (2026-12-14)

Step 7, the last of the plan in section 47. Two new rules for every vessel in water: ballast tanks make it heavier or lighter than the
water it displaces, and the water's pressure crushes walls that can't take it. Nothing knows it is a submarine (Vessels/Ballast.cs,
Buoyancy.Crush).

- **Ballast Tank** (new block, 300 kg, key "ballast": volume 0.9 m^3, rate 0.1 m^3/s, power 49 kW): a sealed block (it displaces its 1 m^3
  whatever it holds) that holds sea water, weighed with the vessel (its block entity "water", kg: the vessel's mass and centre of mass move
  with it). It floods through its own sea valve when it is under the surface (0.6 sqrt(2 g d) through 0.02 m^2, at most its rate; out of
  the water nothing comes in). Its pump empties it from its network against the water's pressure at its depth: 90 % of its power over that
  pressure (44 m down, 4.3 bar: 1 cubic metre for 0.48 MJ), at most its rate; near the surface it costs next to nothing.
- **The pilot**: N floods the tanks (down), H blows them (up). Let go under water with the SAS on: they hold that depth, their water changed
  as fast as needed to stop the vessel rising or sinking (a mass rate from its vertical speed and acceleration, then back to the depth at
  most 1 m/s), and moved between tanks fore and aft or either side to hold it level (by its tilt, less what its rocking already takes it back
  by in 4 s). They never start holding on their own at the surface. A vessel whose ballast is at work never sleeps however near its balance.
- **Crush depth**: a dry room under the surface with water outside a wall: the wall's blocks, up to 4 thick from the room out to the water
  along each axis, take the water's pressure at the room's depth over the 1 bar inside (rho g d), together as much as their crush pressures
  added up (key "crush", bar; without it half the block's crash_speed: glass 3, wood 6, stone 7.5, metal 10). Past that they all give in:
  broken, and the water comes in through the hole (section 47's flooding). Looked at with the water, ten times a second, and only for rooms
  deeper than the weakest block's pressure.
- **Pressure Hull** (new block, 1 t, crush 60 bar: about 600 m of water); **Hull Skin** takes 4 bar (40 m: a thin skin).
- **The HUD**: BALLAST: how full, FLOODING / BLOWING / HOLDING its depth, the depth.
- **This planet's seas** are at most about 90 m deep where the tests looked (20,000 places).
- **Checks** (SubTest, 8; run last, on the 300 km planet over its deep sea, 89 m to the bed): a 240.7 t submarine of Pressure Hull
  (SelfTest.BuildSub: 5 x 4 x 12 round a room 3 x 2 x 10, a tower 1 x 2 x 2, eight ballast tanks, its battery in its stern wall driving a
  propeller, stone and planks trimmed to 3.3 t lighter than its 244 m^3 of water) floats level, its tower out; N floods 7.2 t in 29 s and it
  dives, let go at 18 m it comes back there and holds 18.0 to 18.1 m, level within 0.1 degrees; down to 44 m (4.3 bar) and held, its hull
  whole; its propeller takes it 34 m ahead in 40 s holding its depth; H from 44 m pumps out 3.6 t and it surfaces in 61 s, its battery
  giving 1.81 MJ (the pressure times what was pumped over 90 %: 1.71); a tank on a raft's deck floods nothing; a box of Hull Skin round a
  room of air sinking is crushed 40.9 m down (4 bar: 40.8 m) and floods; one of window glass two blocks thick at 61.3 m (2 x 3 bar: 61.2).
- **Demo** (--demosubs NAME): the submarine afloat over the deep sea, the player at its helm. N dives, H rises, let go under water and it
  holds its depth; Shift / Ctrl its propeller, A / D its rudder.
- **Not yet**: no compressed air to blow tanks (electric pumps only); the room's own pressure is taken as 1 bar (a room pumped up would hold
  more); no dive planes on the helm's pitch at speed beyond the fins of section 48; the water's pressure does not squeeze a hull's volume;
  a broken wall's blocks are simply gone (no debris).

## 54. Jumping on and off moving vessels (2026-12-14)

The user: jumping aboard, the view went strange (as in space) and the player fell through the water; they slid off vessels; a jump aboard
did not feel like one on the ground; and jumping off a vehicle they should keep its velocity, as in real life.

- **Why**: aboard, the player was taken out of the vessel's frame as soon as their feet were 8 cm off its blocks; out of it faster than
  2 m/s they flew freely (the mode for orbits: the view turns freely, no water, the real 9.81 m/s^2 rather than the game's gravity), and
  slower they walked as on the ground, where nothing carried them on a vessel that was awake (a boat afloat, a moving train): it slid away
  under them.
- **Now**: standing on any vessel's blocks boards it (not only one at rest), so it carries the player. In the air over its blocks (within
  3 m: a jump) the player stays in its frame, with the same gravity and jump as walking, and lands back where they jumped. Off it (over
  its side, out of its bounds) they fly freely only out of the air (under 0.02 kg/m^3, about 30 km up) or on an orbit; in the air they fall,
  land and swim as anywhere on the planet, keeping the vessel's velocity: faster than walking in the air it is kept, slowed only by the
  air's drag (g / 55^2 v^2: a body falls at most 55 m/s; thinner air, less), the keys steering it at 2 m/s^2.
- **Checks** (in TrainTest and SubTest): on a wagon rolling at 9.9 m/s the player is carried (0.0 cm off after a second); a jump on it
  stays in its frame (1.42 m up: 1.35 on the ground) and lands 0.6 cm from where it left; off its side they are not flying freely, go on at
  9.7 m/s (9.5 after 0.48 s in the air) and land 2 m below (on sea ice there); off a submarine's deck moving at 5 m/s into the sea the
  water holds them (sinking at most 3.3 m/s, their 5.9 m/s slowed to 2.4).

## 55. Trains that stay on their rails (2026-12-14)

The user's train in the Trains world left the rails at the bend and fell into the sea. Watched in the game loop (CP_VESSELLOG = seconds:
each vessel, its wheels and flanges; CP_VESSELLOG_WHEELS: each wheel) it was three faults, none of them the train being too fast:

- **A wheel over a rail block's edge found nothing**: a wheel looks straight down for its rail. Where a rail steps sideways a block (a
  bend laid in blocks), the smooth line the wheels follow runs along the edge between two blocks, and a wheel just past one's edge, over
  the gap beside the next, dropped. A flanged wheel that finds nothing under it now looks across its tread, along its axle up to half a
  block either way, for its rail's top.
- **The planet's grid is skewed**: near the game's start its cells' two directions are 119 degrees apart (1.13 and 1.12 m). A bend laid
  out in cells was an ellipse in the world, under half its radius where it was tightest. The test and demo track is now designed in true
  metres and laid into the grid there (SelfTest.GridShape, TrackCells, TrackSite): a loop of two 460 m straights and two half turns of
  transition curves (46 m) round 207 m arcs, so a train at full throttle goes round for ever (on a line it ran off the end).
- **The rail follower stopped at a skewed step**: on that grid a step along one of its axes goes 0.55 m back along the rail; the follower
  refused any step back, stopped at every one, and fitted its line through one side's blocks only: half a metre off. It now takes any block
  not already taken except one right back.
- **Also**: the tread spring is stiffer (its whole flange at 0.1 m off, a wheelset's middle against the track's) with a stop at 0.25 m
  (the flange against the rail: hard), as wheelsets now cancel the grid's uneven rail spacing (CP_RAILSPRING / CP_RAILSTOP for benches);
  standing on a deck's edge, riding and walking now ask the same points of the feet (Riding.StandsOn along the planet's grid); leaving a
  vessel the walking ground flag is no longer the one from before boarding. The test vehicles keep their weight low (stone in the
  locomotive's and wagon's floors, hung under the carriage), as real ones do.
- **Checks** (TrainTest, now 14, at full throttle as a player holds it, also passing at the demo's skewed site: TRAIN_SITE): round the
  half turn at up to 28 m/s, every wheel on its rails, the joints within 2 mm; a wagon at 55 m/s into the bend still comes off.
- **In the game loop** the train laps the loop at full throttle; past 30 m/s (110 km/h) on the 207 m bends it rocks onto its outer wheels,
  and at 46 m/s it tips over, as a real train would (nothing limits a locomotive's speed but its power and the air).

## 56. Aircraft carriers: catapults, arresting wires, and landing on a moving pad (2026-12-14)

A carrier is only a ship that is big enough: the carrier in the test and the Carrier world is built from the blocks there already (Hull
Skin, gas turbines on methane, batteries, eight propellers, 24 rudders, a helm) with three new blocks on its deck. Nothing in it knows it
is a carrier; the blocks work wherever they are, on a ship, a station or the ground.

- **Catapult** (block 362): a deck block with a slot, laid in a line, each facing the way it launches (the way you look placing it). A wheeled vessel over it at full
  throttle (Z) with its brakes off is pushed along the line at 150 kN, not through its tyres: the first of its wheels over a catapult block
  (within 2 m of the block's top, the first block under it: a launch bar on its nose wheel) is held on the line's middle (the shuttle) and
  pulled. The bar also pulls the nose down onto the deck, as hard as stops the push (low, under its centre of mass) from lifting the
  nose: without it the jet sat back on its tail and dragged its tail hook. Whatever the catapult is built on takes the push back. Each block
  keeps up to 40 E of charge, refilled at 245 kW from its network, and spends the push's energy across it (force times speed): an
  unpowered catapult pushes nothing.
- **Arresting wire** (block 363) and **tail hook** (block 364): a vessel's lowered hook (R at the helm, shown on the HUD) passing over a
  wire within 1.2 m catches it if it is going faster than 5 m/s against it. Caught, it is braked against what holds the wire, at the hook,
  to a stop over the hook's 60 m run-out (its speed squared over twice the run-out left, at most 4 g), and that vessel takes the pull. A
  raised hook catches nothing, so a launch rolls over the wires.
- **Landing on a moving pad**: the landing autopilot can follow a vessel's pad (the launch pad blocks on its top nearest its middle).
  While it falls it aims where the pad will be when it gets there (the vessel's velocity over the time left); in the landing burn it flies
  in the pad's frame (its velocity against the pad's, the pad's top where it is each step) and touches down against the deck. A launch
  from a vessel's deck makes that vessel the home pad, so P after a launch from the carrier lands back on the carrier, wherever it has
  sailed (saved with the world). The flight computer's LANDING page lists the pads on vessels ("PADS ON VESSELS"), and its LAND THERE
  passes the vessel on through the orbit autopilot. Also, for any landing, the burn never brakes the fall less than stops it at the
  touchdown speed a metre over the pad (a lander closing a late drift reached the deck at 5 m/s); the Starship's ship in the Earth launch
  demo now touches down 1.5 m from the pad's middle at 0.6 m/s (1.0 and 0.5 before).
- **Fixes found on the way**: a vessel asleep on another (a car on the deck) woke and went with it when that one moved (it was left
  behind on the sea); a parked wheeled vessel's hold compares its speed with what it stands on (it held nothing on a moving deck); a gas
  turbine is not drowned by sea outside a dry hull.
- **Checks** (CarrierTest, 6, on the game's 300 km planet in open sea): the 5 kt carrier floats level 2.48 m deep (its weight over its
  water: 2.47); at full throttle it makes 2.6 m/s on its turbines with the car parked on deck staying within 3 cm; its rudders turn it 48
  degrees in 40 s; a 3.3 t jet on the catapult goes off the bow 1.9 s later at 79 m/s (it needs 73) and climbs, the carrier taking the
  push back (228 kN s, past its own speeding up); a jet rolling onto the stern at 45 m/s with its hook down is stopped by a wire in 63 m
  at 2 g, still on the deck; a 13 t lander falling 1.5 km onto the sailing carrier from 150 m astern touches down 1.1 m from the pad's
  middle at 2.4 m/s against the deck and rides on with it.
- **The Carrier world** (--democarrier NAME): the carrier in open sea, the jet on its catapult with the player in its seat, the lander on
  its pad (its home pad). In the jet Z launches it (pull up as it leaves the bow); R lowers the hook to land on the wires. In the lander,
  Z lifts it, and P lands it back on the carrier. The carrier's helm is on deck at the bow.

## 57. Flying aboard moving vessels, and the world played by a script (2026-12-14)

- **Flying aboard** (double Space, or F): it was refused on any vessel that was awake (a sailing carrier, a moving train), as if the
  player floated there as in orbit. It is now refused only where they really float (aboard in free fall: Riding.Floating). Elsewhere they
  fly in the vessel's frame, as over the planet (the same speeds and keys), carried along as it moves: up over a train at 15 m/s they stay
  over the same spot of it. More than 60 m out of its bounds (Riding.FlyReach) they fly on over the planet. Flying off again they fall
  back in its frame and land on it. The HUD says FLYING IN ITS FRAME.
- **A vessel asleep on a moving one wakes**: a sleeping vessel counted as a wall (a landed one) in contacts, so the carrier in the Carrier
  world, at full throttle, stood still against the jet and the lander asleep on its deck (in the test the car on deck was still awake).
  A vessel that moves under one asleep on top of it (against gravity) now wakes it, and it goes with it. One asleep underneath (a vessel
  set down onto it) is still a wall, as a landed vessel should be.
- **The landing autopilot on a deck**: P while standing on a ship's deck (awake, carried) tried to fly away from the ship unlit for ever.
  It now says it stands on that ship already, as it does on the ground.
- **CP_PLAY** (benches, with --benchplayer): a world played by a script in the game loop, "time:action=arg;...": key presses (key=F),
  held keys (hold=W / free=W), the seat's stick (stick=1,0,0), turning the view, a vessel's throttle as if someone were at its helm
  (set=Carrier,1), into a seat (sit=Lander), pictures (pic=name: CP_PLAYSHOT_name.png), a block's state (dump=Vessel,block), quit. Each
  second a PLAY line says where the player is (aboard what, flying or standing) and how the vessels go (Diagnostics/PlayScript.cs).
- **Checks**: TrainTest (15): flying aboard the wagon rolling at 9.6 m/s, 20 m up in a second, held in its frame within 1.1 cm, down again
  9 cm from where they took off. CarrierTest's car on deck starts asleep (as after loading a world) and is carried. Played in the game loop
  (CP_PLAY): on the Carrier world under way at 1.3 to 1.9 m/s, out of the jet, flying 21 m over the deck, 45 m ahead and back down onto
  it; the jet off the catapult at 79 m/s from 1 m/s in 2 s, 161 m up climbing 16 s later; the lander up to 808 m and back on the carrier's
  pad with P (the burn's miss 25.7 m to 0.4 m, 2.6 m/s down at touchdown) riding on with it; on a fresh train world, flying 15 m over the
  locomotive at 15 to 18 m/s and landing back on it 0.7 m from where they took off.

## 58. One world with every vehicle, made anew on demand (2026-12-16)

- **--demovehicles [NAME]** (NAME: Vehicles; no window, about 20 s): a base in the open sea, each vehicle parked, fuelled and at rest,
  with a board beside it that says its keys: the car, the helicopter and the tandem on the apron, the jet at the start of a 1 km runway, a
  Starship (no cargo) on its launch pad, the train on its loop beside the apron, and at the dock the motorboat, the submarine and the
  carrier (steps up to its deck) with a jet on its catapult and a lander on its pad, which P brings back to it. The player starts on the
  apron before the car. All are the vessels the self-tests build, under the same rules.
- **--rebuild** makes it anew: the new world is built first, then the old one is moved to world_backups with the time in its name (nothing is
  deleted) and the new one takes its place. Only a world this command made (demovehicles.txt in its folder), and not while the game runs.
  **rebuild-vehicles.bat** in the project's folder does it with a double click (it builds the game first).
- The site: SelfTest.TrackSite looks for the train's loop and now also takes what else the sea must be (under the runway and the base more
  than 3 m deep, off the dock 15 m, 40 m for the submarine).
- CP_PLAY's held keys now go through the seat's own key handling (Pilot.Controls), so a script flies with the keys a player uses.
- **Played in the game loop** with those keys: the car to 8.8 m/s, steered, braked to a stop in 2 s; the helicopter up and off at 20 m/s; the
  tandem to 126 m; the train to 27.8 m/s through the bends; the jet off the runway after 12 s, 295 m up 15 s later; the motorboat 3.6 m/s;
  the submarine down to 19 m and up again; the carrier's jet off the catapult and climbing; the lander to 666 m and back on the sailing
  carrier's pad; the Starship past 14 km.
- **Found** (changed since: section 59): a vessel's contact with the planet's blocks only ever pushed it up, as if the ground had no sides: a
  boat that hit a quay at 3.5 m/s climbed 4 m over it and fell back.

## 59. Walls stop vessels (2026-12-16)

- **Why**: each corner of a vessel inside one of the planet's blocks (VesselPhysics.Contacts) was pushed out upward, whatever face it had
  come in by. A boat climbed a quay, a car drove up and over a wall three blocks high, a helicopter rose through a ceiling.
- **Now** (SideOut) it goes out by the face it came in by: the top, one of its column's four sides, or its underside: the one its velocity
  crossed last (how deep over how fast into it), or hardly moving the nearest. A side counts only where the next cell is open, so in the
  middle of flat ground there is none; the faces follow the planet's grid where it is at a slant. The push, the friction and the crash
  (a block that hits faster than it can take breaks) act along that face.
- **As before**: a corner less than 5 cm under a top goes up (standing, landing); a wheel goes up a step one block high, and what hangs on
  wheels over its edge (35 cm), or a car could cross no natural ground. Only corners held up count as resting: a vessel leaning on a
  wall alone does not fall asleep there.
- **Checks** (WallTest, 6, on the 300 km planet; the code before fails five of them): a 109 t motorboat into a quay head on at 3.6 m/s and at
  45 degrees, its propellers running on, stops at its face (3 cm into it, 0.16 m up); a car into a wall at 8 m/s likewise; a car still
  climbs a step one block high; a jet at 60 m/s stops at a wall 12 blocks high; a helicopter stays under a ceiling one block thick.
- **Gaps**: only a vessel's corners are looked at (a thin post can pass between them); a jet that hits a wall at 60 m/s loses one block (the
  first corner to hit takes up the whole vessel's speed; changed since: section 61).

## 60. Frame rate with many vehicles, and helicopters anyone can fly (2026-12-16)

- **The drop**: the user's Vehicles world, after playing in it, ran at 143 FPS; parked vehicles at 399. All of it was vessel physics (5.6 ms a
  frame). Two causes. Vessels that could not move but had their throttle open, or only leaned on something, were stepped for ever (a
  helicopter on its back, a ship against a quay, a submarine on the sea's bed, a spent booster); and the ground contacts of a big hull
  looked up thousands of its corners' blocks every step (the carrier: 3.5 ms a step), as its shortcut passed a box of corners only where
  whole layers of a chunk were empty.
- **Now**: a vessel held by the ground, a wall or the water that has not moved 5 cm or turned a quarter of a degree in 3 s, flown by nobody
  and no autopilot, is at rest (its throttle closed). Contacts test each box of corners (as tight as its corners) against its chunks' solid
  cells, a bit a cell, kept per chunk version; also for chunks not loaded (a ship sailing on with nobody near: saved or generated once).
- **Measured** (the user's settings, RX 5700 XT): their world 143 to 698 FPS; a carrier under way 180 to 306; a carrier, a boat, a submarine, the
  train and a helicopter all running about 200. --vesselprof WORLD [Vessel=throttle ...] prints what each vessel costs a step, part by part.
- **Helicopters** (Rotors.Assist), with the SAS on, from the seat: Shift / Ctrl go up and down (7 and 5 m/s, slower near the ground), let go
  and it holds its height; W / S ahead and back (25 m/s), Q / E sideways (12 m/s), let go and it stops and hovers; A / D turn it; set down, its
  rotors idle. Z: up 20 m and hold. T (SAS off): by hand, as before. It leans at most 24 degrees, and its push makes up for the lean. The
  throttle was the collective and the keys a turning speed: no height held itself, and W held four seconds flew it into the ground.
  A tail rotor may now give all of its push (taking off it was held back, and the helicopter turned 30 degrees a second).
- **Checks** (RotorTest, 13): the helicopter and the tandem flown so: up at 7 m/s without turning, height held within 0.1 m hovering and 1 m
  at 24 m/s, stopped from that in 7 s, flown back over the pad and set down at 1.1 m/s.

## 61. Explosions, explosives, and crashes that wreck (2026-12-16)

- **One rule** (Physics/Explosions.cs), on the ground, a vessel, in the air, under water and in space. An explosion is so many kg of TNT
  (4.184 MJ each). Its energy goes out along rays spread evenly (up to 7,238, traced on all cores), thins with the square of the distance,
  and the air soaks up the rest over 8 x kg^1/3 m (water twice that). A block takes what the rays through it carry: under its toughness it
  stands and shields what is behind it; over, it breaks and the surplus goes on. The planet's blocks and every vessel's, in one pass.
- **Toughness**: a block's "blast" (kJ) in its definition, else 320 x mass x crash_speed J. Dirt and stone are set so craters are as big as
  real ones (1.6 t: some 620 blocks of dirt, 170 of stone). Glass 4, planks 400, bricks 600, stone bricks 4,000, reinforced glass 900.
- **Pushed**: what stands takes the blast's impulse on each face it meets, so vessels are thrown and turned by where they were hit; in a
  vacuum only the explosive's own gas pushes. Animals are hurt by its pressure, the player is thrown (and told if it would have killed).
- **Charges** ("charge": kg, fuse, impact, sensitive): dynamite (5 kg, 4 s), demolition charge (100 kg, 8 s), TNT by the size of its block at
  real TNT's density: 25 kg (6 s), 250 kg (10 s), 800 kg (12 s), 1,600 kg (12 s), and stacks of 2x2x2 (13 t, 30 s) and 3x3x3 (44 t, 60 s),
  each one charge however it is set off. Right
  click lights the fuse, again puts it out, and says how far is safe. Goes off too: by a blast that reaches it, or by a hit (12 to 15 m/s):
  a bomb is a charge dropped from a decoupler. **Detonator**: right click links a charge (ground or vessel), right click elsewhere fires all
  linked within 5 km.
- **Fuel**: tanks opened by a blast or a crash let out what they hold. Of fuel and the oxygen it needs a tenth has mixed when it lights (less
  in big tanks), the rest burns as a fireball; fuel alone burns in air, not in space; what spilled lingers 12 s for a tank opened later.
- **Crashes**: a corner over its block's crash speed is crushed and the vessel comes on, row after row, each taking its toughness out of the
  speed (a jet into a wall at 60 m/s lost one block of 64 before, some 45 now). Water over 30 m/s is hard: part of the speed its drag takes
  breaks the foremost blocks (a jet dived into the sea at 78 m/s floated up whole). Opened tanks go off, so a crash can explode.
- **Looks**: flash, fireball (drawn at most 45 m), smoke, flying bits, and a shake that comes with the sound's delay.
- **Kept smooth**: at most 14 loose pieces of three blocks or fewer stay as vessels; craters open over a few frames; for 12 s after a blast
  vessels' time may run slower than the clock rather than the game stand still. The worst case, the fuelled Starship (73 t of TNT at once,
  8 explosions): 151 FPS on average over the run, frames of 60 to 210 ms for about 1.5 s. 1.6 t on the ground: about 70 ms once.
- **Moving water was slow** for another reason: each water face a chunk's mesher drew asked the flow record for its Count, which takes all the
  dictionary's locks, and the main thread stood in line about a millisecond for every move. Now a flag (WaterFlow.Any): after a jet's crash
  into the sea the worst frame went from 305 to 54 ms.
- **A vessel whose place is no number** (a splinter spun up without end crashed the game once) is now lost with a line in the log, and
  nothing turns faster than 50 rad/s.
- **Blast range** in the Vehicles world: beside the runway, a hut, a wall to stand behind and one of each charge, a chest with more and the
  detonator (what the player carries has its weight: with 64 TNT, 100 t, no helicopter lifts; the helm now says so). CP_PLAY: goto=block,m, slot=n, use, blast, blow, report.
- **Checks**: BlastTest (8) and WallTest's jet into a wall and into the sea.
- **Gaps**: the player has no health, fires don't spread, water shows no shock wave, and a 5 km/s impact is still worked out as a
  slow crash (changed since: section 62).

## 62. Fast collisions (2026-12-18)

- **Why**: vessels' contacts test corners where a step ends. At 3 km/s a step is 60 m: ships on crossing orbits went through each other.
- **Now** (Vessels/FastImpacts.cs): from 100 m/s against each other, or into the ground, all of the way a vessel goes in the tick is looked along,
  on lines half a metre apart, whatever the tick (time warp too). On each line the bits of both meet in the order they come. Two blocks: what
  the meeting sets free breaks either, or the weaker gives way to what is behind the other. Broken bits fly on as rubble with the momentum both
  had; it breaks what it meets or is stopped by it, and spreads over open gaps, so a thin plate well before a hull shields it.
- **Momentum** is kept: what one loses and does not fly on as rubble, the other gets (a 40 kg plate at 3,009 m/s slows a 4,860 t ship by
  2.5 cm/s). Rubble that came through goes on as a few loose blocks, no heavier than it was: they hit what they meet next.
- **What it sets free** goes off there as an explosion (section 61): nothing to speak of under 300 m/s, half of it from 2 km/s up. Opened tanks
  and struck charges go off as in any crash. Skimming the ground is no crash: only the speed into it counts.
- **Cost**: pairs that pass each other are dropped by their spheres' ways (and stay on rails); a meeting's lines take about 0.6 ms, the
  explosion after it the rest.
- **Checks** (ImpactTest, 8, on orbits 90 km up with the planet's own gravity): two hollow ships on one orbit the opposite ways round at 3,009 m/s,
  met at eight points of a step, none goes through; 2 m beside each other nothing happens; a plate into a solid hull; a shield; no mass out of
  nothing; a tick of 1 s; 200 m/s; a block of steel on the ground at 1,500 m/s. Both launch demos are as before. CP_PLAY: shoot, look, impact.
- **Gaps**: a vessel's turning during the tick is not followed; rubble's dust is gone (no clouds of it to fly through); wings and antennas count
  as whole blocks; the player outside a vessel is not hit.

## 63. To the moons and back (2026-12-19)

`Vessels/Travel.cs` (from one world to another), `Vessels/MoonPilot.cs` (the flight), `Vessels/AirlessPilot.cs` (landing and launching without air), `Worlds/Orrery.cs` (where everything is).

* **Frames.** `Orrery.Frame`: a world's middle, speed and axes among the stars. A planet's world turns with it (section 67; in older worlds it doesn't); a moon's turns once a month with the moon. Going over is an exact
  change of frame (patched conics: a moon's pull counts within its reach, the planet's outside it), both ways by the same orbit, so nothing jumps.
* **The clock** goes on with every step of the vessels (`VesselPhysics.TickOnce`), not once a frame: at 10,000x a frame is 160 s, in which the Moon goes 35 km.
* **Order of a change**: the world left is saved whole; the ship is written into the other world's folder; that opens as any save does; only then the first is saved without the ship. If
  anything fails, it goes back to what was saved. Vessels keep their numbers: each body hands out its own million.
* **Out**: every fortieth of every orbit for half a month ahead, six times of flight each, by Lambert's problem, the braking counted in; aimed beside the moon by flying it. The burn
  follows the planned path, not the aim (nearly half round from it, the aim's plane flips). Corrected after 400 s and twice later.
* **Back**: out against the moon's own way, so fast that what is left falls past the planet at the height wanted.
* **Braking**: against its way at first, level at the end. Only level: a tenth more fuel; only against: after four minutes an orbit that came down.
* **Weak engines**: a burn over a turn of x radians costs 1 + 0.18 x^2 as much; the verdict counts that in.
* **Down without air**: half round before the place the orbit is lowered to just over the mountains; braking by Apollo's law, whose push fades so that the ship is upright when it stops; a
  hover 60 m up, steered no faster than the ship can lean (its wheels, gimbals and inertia), till it stands still within 8 m; then straight down on its legs. A ship that falls over is a failure.
* **Measured**: 748 m/s said to the Moon, 757 spent; 753 back, 755 spent; a station left in orbit 73 hours was found to the metre. Starship: landing about 720, launch 480.
* `MoonTripTest`, `MoonLandingTest`; CP_PLAY `moon=Name`, `warp=level`, `fc=page`, `press=BUTTON`, `face=Name`.

## 64. To other planets (2026-12-20)

* **Worlds without ground** (`World.Void`): the space round a star (`PlanetDef.OfStar`, its mass and radius) and a giant. No chunks, no distant land, no air; only gravity, the sky and
  ships. The star's world lies still among the stars, y over the plane the planets go round in; 7 million km from the Sun a double still holds a thousandth of a millimetre. What falls
  into one is lost, the player begins again where the world began.
* **Going over** works as with moons, one step further out: moon, planet, star and back in. `Orrery.HereInStar` and `PlanetInStar` give a planet's world as seen from its star.
* **Which way** (`MoonPilot.ToOther`): 400 days of leaving till the planets stand to each other as now again, 26 times of flight each, by Lambert's problem, and for each the cheapest place of
  the orbit to leave from as the orbit lies. Then the burn is set so that at the edge of the sphere, not at the planet's middle, the ship is on its way. 40 ms.
* **Nearly opposite** (most cheap flights) the plane through ship and goal is any, and the exact one stands steep: Saturn could not be reached at all. Till three fifths of the way round only
  the way in the planets' plane is made right, the rest later for a few m/s (`Level`).
* **On the way** the time of arrival is chosen anew once it is out, and the course set right three times; then the lowest point, then the braking. It turns to a burn in good time
  (`Lead`): turned late it braked 16 km too high for a twelfth more fuel.
* **Long orbits**: where a round orbit costs more than the ship has, or by choice, it brakes only into a long one. Round giants that is the usual one (180 m/s at Jupiter against 3,600).
* **High warp** (`VesselPhysics.LongTick`): tick after tick, each as long as the next burn or edge of a sphere allows; ships that coast clear of air and ground go any time in one. At
  100,000x a frame is 1,666 s and takes about 0.3 ms. `Kepler.Propagate` is now kept within bounds (falling in fast from far off it ran away).
* **Thin air** (under a twentieth of Earth's: Mars) is landed in as if there were none (`AirlessPilot`). It also looks at the ground right under the ship before it goes down: 7 m beside the flat
  place a leg hung over a hole and the ship fell over.
* **What it can't land on it says**: no thrust under Venus's 92 bar; with nearly all its fuel aboard a Starship falls too fast for its engines.
* **Measured** (Starship, 5,063 m/s at the start): Mars 1,594 said, 1,597 spent; home 1,158 and 1,146, landed 0.9 m from the place. Mercury 2,708, Venus 1,347, Jupiter 1,724 (long
  orbit), then Ganymede 2,334, Saturn 3,890, Uranus 3,367, Neptune 3,783. Down on Mars about 1,690, up again 1,020. In universe 414 to planet 4 and home: landed on the spot.
* `SphereTest`, `PlanetTripTest`.

## 65. Loose moons, and moons too small to orbit (2026-12-20)

* **A vessel that never moves** (`Vessel.Rock`, `Worlds/LooseMoon.cs`), in the middle of a world without ground (`World.Rock`, also `World.Void`), so blocks, machines, rooms, power, light,
  riding and ships' contacts are the vessels'. Its shape is the ground its picture in the sky is drawn from, taken once as a map of how far out it goes in every direction.
* **Size**: a chunk nobody changed is `Natural`: its blocks are worked out from the map when something first looks into them, never saved, and passed over by what looks for machines, lamps or
  water (`Vessel.Made`). 191 m, 29.7 million blocks: 0.7 s and 36 MB. Chunks dug empty are kept, or their ground would be there again after loading.
* **Coming to a stop** (`MoonPilot.Come`): as fast as it can still brake from, and slower the longer the ship takes to turn; a miss is worked out along both ways round the planet and put
  right by the engines while there is time to turn back for the braking. The nose stays within a few degrees of the braking, turns no faster than its wheels alone can stop, and the engines stay
  lit while it comes back: steered hard by them and then shut off, a ship turned on by itself into the rock at 120 m/s.
* **The last few hundred metres** (`Drift`) are the thrusters', except what holds the ship up: 900 t have thrusters that push 0.008 m/s^2 and Phobos pulls with 0.006, so the engines do that,
  throttled far down. Where it would fall on the moon faster than 1.5 m/s it is held beside it till told otherwise.
* **Touching down**: the flattest of the places near, on a rock on one of the six sides its cubes lie level to, on a lumpy moon anywhere on it. Over it first, higher than its highest
  ground; then down at 0.2 to 2 m/s, and pressed on for 5 s, or the least bounce would carry the ship off.
* **Measured** (Starship, 5,063 m/s at the start): to 414-0-3-1 754 m/s said, 752 spent; Phobos 259 and 260; Deimos 162 and 156; 414-0-2-1 3,787 and 3,823. Down leaning half a degree,
  nothing broken, and out again into the planet's orbit.
* **Found on the way**: a world without ground still had the planets' core of 96 m in its middle, unseen; nothing could be built on a rock's ground where it was inside it (`CoreCell`).
* `LooseMoonTest`.

## 66. Teleport (2026-12-20)

* `Travel.Teleport` (`Vessels/Teleport.cs`), asked for by the map's buttons and done after the frame's movement (`Travel.Want`), like going over an edge of a sphere: save the world left, open
  the other one, write the ship into it, and only then take it out of the first. So a ship is never lost, whatever goes wrong in between.
* **The same moment** there (`Orrery.Hours`); ships left in orbits have gone on in them. Only where one never was, on foot, it is nine in the morning: how that world lies is still open.
* **With the ship** comes all that is joined to it, the other half of its bearing, and vessels whose middle is inside its box. One standing on the ground is let go from it. Autopilots are stopped.
* Half a second to 1.5 s with the sky's pictures. (Into a world the save does not have yet: as a new one.) `TeleportTest`; CP_PLAY `map=414-0-4`, `press=TELEPORT ME`.

## 67. Planets and moons that turn (2026-12-22)

`Worlds/Turning.cs`.

* **How long a day is.** A body turns once in its real time over sqrt(s), like everything else in this small universe (`PlanetDef.TurnHours`, `GameDay`): Earth 5.19 hours, 5.21 from noon to noon, Mars
  5.4, Venus 608, the Moon 155. A moon turns once a month and always shows its planet the same side. The map says the day, the year and how many of its days that is.
* **One frame, two views.** The world's axes stay in the ground, so blocks, chunks and what stands on it never move. What flies feels the turning (`Turning.Pull`: -2 W x v - W x (W x p)) and on rails goes
  exactly by Kepler's law, the ground turned under it after. A speed in the world is against the ground; `Turning.Seen` is the speed among the stars. Orbits are planned in the stars' view
  (`Turning.Stars`: the axes stand still, speeds are among the stars), landings in the ground's (`Turning.Ground`); a vessel nothing touched comes out of a view with the very same numbers.
* **Speed shown**: against the ground in the air, among the stars over it.
* **The sun** goes with the vessels' clock, time warp included, on the ground too: warp makes the day pass. Animals' hunger and thirst and the light in ring stations keep the day of the options (GAME: AN ANIMAL'S DAY).
* **The time of year** can be set in the menu (Esc): `Sky.SetYearDay` moves the clock by whole days of the world one is on, so the hour stays; the moons and planets go to where they are then. Not while an autopilot flies a ship to another
  body. Where a year has under four days (Venus) by its part, in percent, and the hour comes out as it may.
* **Launches** wait till the ground has turned the pad under the orbit wanted and are aimed that much ahead; launching east takes the ground's speed along (100 m/s at Earth's equator).
* **Landings.** Each time round, the ground has gone on by 30 degrees. Turning an orbit 36 degrees after it costs 940 m/s, but the ground turns every place the orbit's tilt reaches under it twice a day for
  nothing: `LandingSite.Aim` compares every pass within two days, an hour of waiting counted as 5 m/s, and the ship waits in its orbit (`OrbitAutopilot.Holding`) for the cheapest. The page says how long.
* **The landing burn** is lit while the pad is still in reach: what it can still fly sideways shrinks with the square of the time left. Lit 200 m lower than usual (a lighter ship), one gave up a pad 990 m
  away and came down beside it.
* **Ring stations with a bearing**: the ring is a gyroscope, and a spine that turns at all swings back and forth against it. Stepped from where each step began, every swing came out a little wider, and a
  station left turning once in five hours was thrown apart after half an hour. Half of that turn is now taken from the step's end.
* **Without air** the last metres take the turning off too and the ship comes nearer the flat spot's middle before it goes down: it had drifted 2 m off it and stood leaning.
* **Measured** (Starship, all with the ground turning): orbits kept to a centimetre over 20,000 s; up from the pad to 100 x 100 km 2,961 m/s (2,947 said); into a 120 km orbit tilted 50 degrees 377 (377); landed on
  four places of Earth within 2 m; from the pad to a station and docked. The way to Mars, Moon and Phobos as before.
* **Aboard** one feels a ship's push, its velocity's change less what it falls with, and that has to count the turning (`FallAt`, not `GravityAt`): without it a ship in orbit pulled the player
  1 m/s^2 sideways instead of letting them float.
* **On the ground and afloat** the outward pull (0.03 m/s^2 at Earth's equator) is left out: the sea and the ground lie level to it and gravity together. Counted, ships drifted and never came to rest.
* `TurningTest`. A test that measures an orbit, a burn or a spin starts its ship with `Go` and reads it with `StarPos`, `StarVel`, `StarSpin`
  (`Diagnostics/SelfTestStars.cs`): among the stars, not against the ground. A demo that puts a ship in orbit gives it its speed by
  `Turning.Against` and the spin `Turning.W * -1`: several demo stations stood still over the ground instead, so they tumbled once a day.
* **The last metres of a landing:** the ship stops its sideways drift before the touchdown rather than reach the exact middle, and its legs are made for the ground where it will stand (`Settles`), not
  for the middle: on stepped ground it leaned 8 degrees. Of 12 landings from orbit (45, 31 and 35 N) 10 stand level within 2.3 m; two with hardly any propellant to spare still fail.

## 68. Parachutes (2026-12-22)

`Vessels/Parachute.cs`. Two blocks, placed with their front the way the lines should run (on top of a ship: up), their numbers in the block's definition ("parachute"):

| | across | drag coefficient | bears | pull that tears it | cloth melts | mass |
|---|---|---|---|---|---|---|
| Drogue Parachute | 12 m | 0.8 | 110 kPa (427 m/s at Earth's sea level) | 3,000 kN | 750 K | 120 kg |
| Parachute | 31 m | 1.5 | 24 kPa (200 m/s) | 4,000 kN | 530 K | 400 kg |

* **The pull** is 1/2 rho v^2 Cd A at the block, against the way that block goes through the air (its ship's turning too). So a ship hangs upright under parachutes on top of it, and one on its side hangs crooked.
  How fast it comes down is sqrt(2 m g / (rho Cd A)) from its mass and the planet's gravity and air: a capsule of 8.6 t under three big ones 6.4 m/s on Earth, 35 on Mars, 1.1 on Titan; nothing on the Moon.
* **Opening** takes a fall of 8 widths, and goes only as far as its pull stays under the hardest pull set (4 g for the whole ship, shared by those still filling) and nine tenths of what tears it.
* **Torn**: the air pressing harder than it bears, a pull over its strength, or air so hot from the speed that its cloth melts (the heat the stopped air gives it against what it radiates). A new block then.
* **Only where it works** can it be opened (section 101). Standing on something or afloat it collapses; with the ship at rest it can be packed again.
* **Flying**: O opens the packed ones that bear the most speed (the drogues), O again the next kind. Where it would not work it says why and stays packed (section 101). The HUD says how far they are open, their pull and the speed
  the ship lands at. The flight computer's ENGINES page has a PARACHUTES box; right click a block for its panel: open by itself at a height over the ground (once slow enough), hardest pull, open, pack, cut loose.
* **The landing autopilot** opens them itself, where they save more than 60 m/s of the fall (not on Titan: a Starship falls at 47 there without). When it opens them is what steers: a ship under parachutes hardly flies
  on, so it aims 2.5 km long and opens them when doing so puts the touchdown on the place. Measured, the Starship's ship from 80 km with one of each on its nose: the big one opens at 200 m/s, the landing burn begins at
  65 m/s and takes 195 m/s (without them from 300 m/s, 526), and it stands within 1.3 m of the place (4 landings). The autopilot for bodies with hardly any air (Mars, the Moon) does not use them.
* **Demo**: `--demochutes NAME [BODY] [drop]`: a small rocket with a capsule on open ground (drop: the capsule alone, falling from 3 km).
* `ParachuteTest`, `ParachuteLandingTest`.

## 69. Landings that hit the place (2026-12-22)

One of the six test starts landed 837 m from its place without parachutes, and three of twelve places round the planet were missed or landed on badly. What was wrong, and what it does now (`Vessels/LandingAutopilot.cs`):

- **Two drags, not one.** Falling free and falling held up on its engines the ship meets the air differently. One number was learnt for both, so the fall ahead was worked out wrongly whenever it changed from one to the other. Now there is one for each, and the propellant the holding burns (about 25 t) is counted too.
- **It does not give up low down.** Under 2 km it dropped a place it still had the fuel for. Now it holds itself up longer and flies there.
- **It notices that it stands.** On ground a few metres higher than the place it kept its engines on until the tanks were empty. `Vessel.Standing` says that something holds it up; then the engines go off.
- **A foot down is down.** One foot on the ground, nearly upright and slow: engines off, and the legs still in the air come out to the ground. Left on, the engines pushed it over.
- **Burns in thick air go nearly straight back** (3 degrees to the side at most) and only the engines' push counts as theirs, not the air's braking.
- **It comes down no slower than it needs to**: it used to creep the last hundred metres until it was dry.

Flown after it: six starts from 80 km land 0.8 to 11.6 m from the place with parachutes and 0.4 to 2.7 m without; twelve places from orbit 0.7 to 12 m; Titan 3 to 5 m, leaning 0.2 degrees (it was 7 to 12). Aimed 1.3 km wrong on purpose it still lands within 3 m. `ParachuteLandingTest` flies one start with and one without.

## 70. The Command Pod one sits in (2026-12-22)

The old one-block pod is now called **Vessel Control** (block 233, still `command_pod` inside: old ships and worlds open as they were). It goes on steering whatever needs no cabin: probes, cars, stages. The **Command Pod**
(`crew_capsule`) is a real one, a cone 5 m wide and 4 m high, for three; the **Lander Cabin** (`lander_cabin`) a drum 4.2 m wide for two.

* **One goes in**: by the hatch in its side, or by the round one in its top. Inside are seats, a console, windows one looks out of. Right click a seat to sit down and fly (F gets up again), a hatch to open or shut it
  (with a vacuum outside it asks a second time), the console or a wall for its panel.
* **The panel** says what is in it: the power in its battery and what it uses, the air (pressure, oxygen, carbon dioxide, warmth), the oxygen and nitrogen left in its bottles and how long they last, who is in it, and the ship's
  mass and speed left.

| | Command Pod | Lander Cabin |
|---|---|---|
| mass | 5.8 t | 1.9 t |
| crew | 3 | 2 |
| battery | 80 kWh | 40 kWh |
| oxygen, nitrogen | 80 kg, 60 kg | 50 kg, 70 kg |

* **Air and warmth**: it is a sealed room of its own (section 11's gas). While it has power it keeps 0.21 bar of oxygen and nitrogen up to one atmosphere, takes the carbon dioxide out and holds 21 C. Without power nothing of
  that works and the crew uses up what is in the room. The bottles fill again from the ship's liquid oxygen, the battery from the ship's network.
* **Docking**: the 1 x 1 Docking Hatch goes on the nose. Docked, with both cabins' top hatches and both docking hatches open, the two are one room, and one floats through from one to the other.
* **Its shape comes from its definition** (key `"cabin"`: outline, wall, floor, hatches, windows, seats, what it carries): `Blocks/Cabin.cs` works out its cells, what is solid, what holds air and how it looks. Another cabin
  is another entry, no code.
* `--demopod NAME`: both on open ground, to walk into. `CabinTest`.

## 71. Rockets for crews, and to the Moon as Apollo went (2026-12-22)

`Diagnostics/DemoMoonRocket.cs` builds two rockets of hull frames and ordinary blocks.

* **Moon Rocket**: 34 m, 316 t. First stage four methane engines (2,811 m/s), second four hydrogen engines (1,310), above it a tube with the **lander** in it (9.1 t: 1,077 m/s in its lower half, 1,639 in the upper), on the rim the
  **command ship** (21.6 t, 2,345 m/s) with the Command Pod, its hatch and four parachutes.
* **Crew Rocket**: 25 m, 207 t, the same without a lander: into orbit and home.

**The flight, as `--moonmission` flies it**, every step with the autopilots a player has:

1. Launch into a 100 km orbit (flight computer, ORBIT page). The first stage goes by itself.
2. Space: the command ship lets go. Dock it with the lander's hatch (DOCKING page, FLY THERE AND DOCK): it backs off, turns round and comes back nose first.
3. Let the lander go: ENGINES page, the decoupler "ON THE DOCKED SHIP" between THE REST OF IT and THE PART WITH 1 VACUUM ENGINE, FIRE IT. **Not Space**: that would let go the command ship's own service module. The second stage stays behind.
4. To the Moon (TRAVEL page, or the map on M: FLY THERE). About 40 to 58 hours, so with time warp.
5. Through the hatches into the lander, its seat, U to undock; LANDING page. It stands 3 to 4 m from the place chosen.
6. Space: the lower half stays. DOCKING page, LAUNCH AND DOCK: up and back to the command ship.
7. Back into the pod, U; home to Earth (TRAVEL page or map again).
8. LANDING page, **BRING US HOME**: only the pod comes down.

**What the game got for it**

* **Staging by what is above** (`VesselSplit.NextStage`): Space lets go the lowest stage between the engines and the pilot, not just the lowest decouplers. So a lander packed in a stage stays put. A part with a cabin in it is
  named after it, and turns its own way up when it comes free (`VesselDocking.Upright`), so the autopilots find its engines at the bottom.
* **The docked ship's decouplers** are on the ENGINES page too, and decouplers that hold the same two parts together are one entry: fired one by one they parted nothing.
* **A hull cut only where it is held**: a decoupler on the end of a hull, or with only one side on its skin, no longer cuts the hull.
* **Home under parachutes** (`Vessels/CapsuleReturn.cs`): for a pod that has parachutes and no engines of its own. It looks over the next four orbits for the first way down that ends on dry, fairly level land, burns until the pod
  would fall there, points straight back, lets everything else go, and has the parachutes open by height. The pod is not steered on the way and comes down 0.3 to 3 km from the place, at about 6 m/s. It says no without packed
  parachutes, without air, when they are too small (over 14 m/s), or while docked.
* **Light Landing Leg** (120 kg): folds out 2 m to the side, then down 2 to 6 m. With legs straight under it the lander, tall for its width, came down well and then fell over. How far a leg goes is in its definition (`"landing_leg"`).
* **Lifts run on batteries**: an elevator's motor took only surplus power, so on batteries alone it never moved.
* **Docking from the ground of a turning moon** works: the docking autopilot took the lander for being in orbit already while it was still lifting off, and shut its engines.

**What such a mission still lacks**: rockets with side boosters are not staged right by Space (their decouplers have to be fired from the ENGINES page);
the landing autopilot for Mars does not use parachutes. The lander's margin is small: 70 to 200 m/s are left when both are docked again.

* `--demorockets NAME`: a field with four rockets on their pads: Starship, Moon Rocket, Crew Rocket, Capsule Rocket; the two with a Command Pod have a tower with a lift up to the hatch.
* `--moonmission`, `--crewmission`: both flights with no window, nothing saved, half a minute each (`MISSION_LOG=1`: what each autopilot says). `--demorocketcheck`: what each stage weighs and can do. `RocketsTest`.

## 72. The heat of re-entry, and heat shields (2026-12-22)

`Vessels/Reentry.cs`. Air that a ship stops is as hot as its speed makes it: T + v^2 / 2cp (1,500 m/s in the Earth's air: about 1,100 C; from the Moon, 2,150 m/s: 2,400 C). What it gives the outermost block of every line of
cells facing it follows Sutton and Graves' law, for any mix of gases: K sqrt(p / rn) (h0 - hw), p the stopped air's pressure, rn the radius of the side. No planet is named anywhere: its own air and gravity decide.

* **Every block has a skin with a temperature** and a limit (`"heat": {"limit", "skin"}` in its definition: wood 570 K, aluminium 750, steel 1,100, hull skin 1,150, stone 1,500, graphite 1,900; none written: steel). It radiates;
  over its limit it burns through and is gone, and the block behind it faces the air then. Worked out ten times a second, only for ships fast enough in air to be heated.
* **The multiplier** (`"heat"` in world.json, like the energy's, section "energy" in README). The game's universe is 21.2 times smaller than life-size, so ships have 21.2 times less energy a kilogram to lose, and with the heat as it
  really is at that size (**REAL**) even an aluminium tank comes back from the Moon at 240 C and nobody needs a shield. **LIFE-SIZE** (new worlds) lets the heat come 21.2 times faster. The air's temperature is never multiplied, so
  planes and rockets on their way up meet nothing unreal. **OFF**: none. Chosen with a new world; changed at any time on the flight computer's ENGINES page, HEAT OF RE-ENTRY.

| | mass | stands | |
|---|---|---|---|
| Heat Shield | 37.5 kg | chars from 1,227 C on | the charring takes the heat (25 MJ/kg) and wears it; look at it: how much is left. Dished: keeps a capsule shield first |
| Heat Shield Tiles | 25 kg | 1,427 C | do not wear; for the way down from an orbit. Flat: hold the ship tiles first yourself |
| Tiled Hull Skin | 65 kg | 1,427 C | the same on a hull's curved skin (not its nose) |
| Command Pod | | its underside is a heat shield | |

What `HeatTest` finds, falling in on Earth: from orbit bare hull skin just stands it (97% of its limit), aluminium burns; from the Moon hull skin burns too, a Heat Shield or the pod's own does not. Venus is harder, Mars mild (aluminium
stands it), Titan nothing at all. The Starship and the pods flown by the autopilots lose no block.

* **A dished shield steadies**: the air presses square onto a round shield, so all of its push goes through the middle of the ball it is a piece of, far behind it (`"round"`: that radius in widths of the shield). With the push at the
  shield itself, as before, the Command Pod turned over and came down on its parachutes. It leans a degree or two now, and `CapsuleReturn` counts on its real drag instead of a tumbling pod's.
* **To see**: hot faces glow dull red, orange, then yellow-white, and hot air streams off the edges. The HUD says how hot the air and the block nearest its limit are; the alarm on the flight computer comes at 85%.
* **Not in it**: heat along the sides (only faces the air hits), heat going from block to block or into the cabin, tanks bursting from heat. Temperatures are not saved (how worn a shield is, is).

`--demoreentry NAME`: in a Command Pod at the top of the air at the speed of a return from the Moon, a nearly empty aluminium tank (it burns up) and a steel plate (it glows) beside it. `--heat N`: the multiplier for a new world or a bench.

## 73. Boosters at a rocket's sides (2026-12-23)

`Vessels/SideBoosters.cs`. **A booster** is a part held only by decouplers that face sideways, with an engine that blows past the rest of the rocket. Nothing has to be set: build it, hold it with a decoupler or two, done. A lander packed
in a stage is none (its engine blows on a floor), and a rocket without boosters stages as before.

* **Side Decoupler** (80 kg): a block for it, with strong pistons (10,000 N s each, a plain Decoupler 2,500). They share the push so that what goes doesn't tumble: a booster's engines make its foot heavy, so the piston near the foot
  pushes harder. Hold a booster near its foot and near its top; heavier ones by four. A plain Decoupler works too, more weakly and without the sharing. Which way its arrow points only decides which side keeps the block.
* **Space**: first the boosters and the stage between them light together (a middle stage with something under its engines stays off). Then the boosters go, their engines shut, and the middle stage burns on; one not lit yet lights now.
  Only the burnt out ones go when others still burn. After that the stages as ever.
* **The numbers** (flight computer, STAGES): the boosters are a line of their own; its delta-v is what all burning together give until they go, the stage's own what is left for it alone. Thrust to weight there counts both.
* **Autopilots** let them go the moment they are dry (one within a second of it goes with its pair). The launch autopilot also goes on with the next stage now when one runs dry while it rounds its orbit: it gave up there before.
* **Not in it**: propellant pumped from the boosters into the middle stage, boosters that land.

`--demoboosters NAME`: the same rocket with two and with four boosters, a Command Pod on top. Without boosters it has 4,850 m/s, with two 6,150, with four 6,850; those two flown into a 100 km orbit by the autopilot with 2,100 and
2,900 m/s left. `BoosterTest`.

## 74. A space port: works, stations, a base on the Moon (2026-12-24)

`--demospaceport NAME [--demosecs S]` (no window, some 6 minutes with the works' 30 minutes of running first). `Diagnostics/DemoWorks.cs`, `DemoMoonWorks.cs`, `DemoSpaceport.cs`.

**On Earth**, a level site of 224 x 256 m near the equator:
* **The rockets** of `--demorockets` and a booster rocket on their pads, towers with lifts.
* **Mines**: twelve drill rigs with 9 m bits. The bodies of ore under them (60 m deep) are put there, not found.
* **Metal works**: a line for iron, copper, gold, tin, aluminium, lead and silver, zinc, nickel and titanium. How many machines each stage has is worked out from the recipes' own times and energy (`Sized`), so every stage
  keeps up with the one before it. Coal and limestone come to the furnaces by belts under the walkway.
* **Parts hall**: 15 mills, furnaces and assemblers for what the parts need and 29 assemblers for the parts: engines, hull skin and frames, tanks, parachutes, docking hatches, landing legs, pods. What each makes stands on a
  sign. A chest passes on no more than 4 of a kind and every machine stops at a small stock, else the first to use a metal eats all of it.
* **Fuel plant**: six large electrolyzers, two large air separation units, four large liquefiers, a coal mine and an oven for methane: 2.4 t of liquid hydrogen, 105 t of oxygen and 60 t of methane an hour, into three tanks (half full
  to begin with).
* **Power**: fourteen reactors of one block of fuel, four turbines and four cooling towers each, 465 MW, in two grids: the fuel plant's and the works'. Together they were unfair to each other whenever power ran short.

**In orbit** the station of `--demostation`, 86 km up. **Round the Moon** a small one (3 x 3 m inside, 24 m long, two docking hatches, beds of vegetables, 16 large solar panels), 17 km up.

**On the Moon** near its north pole, where the ground holds ice (`IceSite` looks for a flat place with ice under the rig and the sun up): a landing pad, the habitat of `--demomoonbase` with sprinklers on its own water, and
* **ice** -> drill rig -> oven -> water -> three electrolyzers -> hydrogen and oxygen -> two liquefiers -> tanks; the oxygen also goes to the habitat's air;
* **rock** -> drill rig -> two regolith cells -> oxygen (1.1 kg a second each), aluminium, silicon, iron -> tanks, nose cones, fins, solar panels, heat tiles;
* fourteen small reactors with sixty radiator panels each: 14 MW.

`--checkport NAME`: a saved one opened again: do its machines go on? It found that every reactor shut itself down when its world was loaded (its pumps had no power yet in the first tenth of a second); now the pumps coast on for three seconds.
`--demoworks`, `--demomoonworks`: each half alone, nothing saved, with a report of every machine.

**Not in it**: the fuel plant's tanks are not piped to the rockets on the pads (they stand there full).

## 75. The flight display, the Travel page, the map (2026-12-24)

**The ball** (`UI/FlightHud.cs`), in every seat and in free flight: the middle is where the nose points (at a helm the front, flying free the eyes), blue is over the horizon, brown under it. Marks: PRO and RETRO (the way
one flies and back along it), NORMAL and ANTI (across the orbit), OUT and IN (from the planet and to it, square to the way), BURN (the way an autopilot's burn pushes, its size and when over the ball). What lies behind
stands at the rim as an arrow: turn that way. A plane or a boat low down has only PRO and RETRO. The speed over the ball is against the ground in the air, among the stars over it (`Turning.Shown`). Round it: throttle left,
the stage's propellant right. Vessels with neither engines, rotors nor wings have a speedometer instead.

**Right of it** the orbit; nearer to the ground than a tenth of the planet's radius **the landing**: the height of the lowest part over the ground (what is built there counts), climbing or sinking with an arrow, and the slide
over the ground on a disc seen from above: its two parts along the ship's axes (X right and left, Z ahead and back), both together, north, and which thruster keys push against it.

**TRAVEL** (`UI/FlightComputerTravel.cs`, a page of its own; it was the lower end of the ORBIT page). Sometimes a click on a body seemed to do nothing. Why, and what is different:
* the answer was put on top of the page while one had scrolled down to the list: the page now goes up to it;
* while another autopilot flew, or on the ground, nothing happened at all: now it says so on top, with a button for what has to be done first, and works the way out as soon as it can;
* a flight that could not set off, or failed on the way, vanished with a note of some seconds, or without one: now it stays there and says why;
* near the body it flies to, its burns were gone from the list though the braking was still to come: they stand there till they are made. Both the globe and the map draw the way with its burns before one says yes.

While an autopilot flies, the page shows only that. The overview no longer repeats the stages and engines, the orbit page not the numbers of the strip above it.

**The map** opens as it was left: the body picked, what is in the middle, how near (`MapAsLeft`; per save). What it knows of a body is in pages: FACTS, ORBIT, GROUND, MADE OF, MOONS (`UI/MapInfo.cs`), each number once.

Tests: MoonTripTest (clicks, burn list, the braking's direction), SphereTest (the map). `CP_PLAY` has `eva=m` (floating beside the ship).

## 76. Held to a direction, the target, the camera (2026-12-24)

**Buttons beside the ball** (`UI/FlightButtons.cs`; in a rocket's seat, not at a helm). Alt brings the mouse pointer out (Alt again: back to looking round; with it out the right button held looks round, the flight keys go on
working). PRO, RETRO, NORMAL, ANTI, OUT, IN, TARGET, AWAY, PORT: the ship turns its nose there and holds it (`Vessels/Pointing.cs`); the same button again, HOLD or T: it holds the attitude it has. A steering key goes first,
let go the ship turns back. An autopilot that starts ends it. Its wheels turn it, with the direction's own turning added (else it hangs behind on its orbit), the gimbals while the engines burn, and its thrusters where the
wheels alone would take more than 40 s to turn it round. In time warp it is turned on with its orbit without the wheels (`Pointing.After`), so that it can still coast in long ticks.

**The target**: with the pointer out the other ships are marked on the screen, nearer than 1.5 km their free ports too: a click makes one the target. NEAREST takes the nearest port that fits, CLEAR lets go. It has brackets
and its distance on the screen and marks on the ball. PORT turns the ship so that its own port faces the target's: then only the sideways way is left to do. Both over the air, nearer than 5 km and slower than 150 m/s against
it, PRO and RETRO are the ways against the target (the speed over the ball says TARGET; a click on it changes that): burn along RETRO to stop beside it. The panel on the right then shows the distance, how fast it comes nearer
and slides past, how far off the port's axis and how crooked the ship is, and a disc with the port as seen from one's own: bring the square into the middle; PUSH says with which thruster keys.

**The camera outside** keeps the planet down, however the ship turns (it used to turn with the ship). CAM DOWN / CAM SHIP beside the ball, or the settings, change that. From inside the pod it goes with the ship as before.

Test: PointingTest (all nine directions reached within seconds and kept, half an orbit in time warp, steered by hand, the target gone, the camera). Not in it: a target saved with the world; directions for planes and boats.

## 77. Burns planned on the map (2026-12-24)

**On the map** (M, sitting in a ship that flies; `UI/MapBurns.cs`): its way is drawn over the planet, hidden where it goes behind. The mouse on it says when the ship is there and how high; a click plans a burn there (or PLAN A
BURN over the map; the flight computer's orbit page has a button too). The burn has six grips, the directions of the ball: pulled, a grip adds speed that way, the farther the faster; pushed in, it takes it away; the wheel over
one is 1 m/s a notch. The burn itself is pulled along the way to another moment. The way after it is blue, with its lowest and highest point, and a click on that plans the next one (up to 8). The panel has the numbers, to step
or type, MAKE IT ROUND HERE, and for the moment LOWEST, HIGHEST, EQUATOR, a round later or sooner; with a target also where the two ways cross and INTO ITS PLANE.

**What it passes** (`Vessels/WayAhead.cs`): moons (round a star: planets) whose pull it reaches or nearly does, when, and how low it passes over them or that it hits; the target, how near, when and how fast past it. From a moon:
when it is out of its pull and the orbit it then has round the planet.

**The plan** (`Vessels/BurnPlan.cs`): `Vessel.Burns`, each so many seconds from now (its middle) and three speeds against the way the ship flies there, saved with the ship. From the moment it burns the orbit after it is held
(as it was just before the engines lit, or the first tick's push came on top): what is left is the velocity that orbit has over the place the ship is at now, less the ship's own. The ship is a little higher or lower there than
that orbit by the time a long burn ends: the speed is made up for it by energy (else 0.7 m/s off after 592 m/s: 600 km at the Moon).

**Flown by hand**: BURN beside the ball points the ship, the ball marks it, over it stand its speed, how long it takes and when to begin. Time warp ends by itself in time to turn; WARP TO IT goes there. In the last ticks the
throttle is taken back and the engines stop when it is done. Missed, it waits for the next time round; left off, what is missing is planned again. **By the autopilot**: `OrbitAutopilot.StartOwn`, the orbit autopilot with the
planned burns in place of a goal; it stages, warps and is saved like any other. Another autopilot, a landing or another body's pull drops them.

Test: BurnPlanTest (two burns up and round 75 m off, all three ways at once 22 m, by hand 50 m, warp of 10,000 times, missed, left off, saved, to the Moon 17 km planned and 32 to 36 km flown, the map's mouse). `CP_PLAY` has
`mouse`, `grip`, `way`, `type`, `plan=Moon` and `target`. Not in it: the way inside the pull of a moon drawn before one is there; burns planned beyond it; plane, boat and helicopter.

## 78. Ready-made vessels in the creative window (2026-12-24)

E opens the window; beside BLOCKS stands **VESSELS** (`UI/VesselsTab.cs`): 19 vessels of the demo worlds, each a card with its picture, size, mass and where it goes; the search box looks through them too. A click builds one
from its blocks, by the same code as the demo worlds (`Vessels/Hangar.cs`), its tanks and batteries full: car, two helicopters, jet, a jet that starts in the air with its pilot in it, capsule, booster, crew and Moon rocket,
Starship and its tanker, lander, motorboat, submarine, carrier (with a jet and a lander on its deck), shuttle with a small station, space station, lunar station, ring station.

**Where it goes**: on land the nearest place within 160 m, first where the player looks, that is level under all of it, dry, free above and clear of other vessels (what has wheels takes one step in the ground, a rocket none);
a boat within 600 m on water deep enough for its draught (from its mass and the liquid's density); in space a rocket or a station beside the player, as fast as they are (right of the ship when they sit in one); from the ground
a station goes into an orbit overhead. The world is never changed to make room: where there is none it says what it needs. Two of a kind get numbers. SIT IN IT takes the player into its seat wherever it is, TAKE IT AWAY takes
the last one out again with its rooms and tanks (`GasRooms.Drop`).

**The catalogue** (`Assets/vessel_catalogue.txt`, `vessel_pictures.png`) is made by `CubePlanet --hangar <Assets folder>` from the blocks themselves; to run again when one of them changes: HangarTest fails and says so. The
pictures are cut into tiles after the item textures. All but the ring station (1.3 million blocks, 8 s) are built in a tenth of a second or less.

Test: HangarTest (the catalogue; 11 stand on open ground, 11 beside a player in orbit, 3 afloat, the jet holds its height for half a minute with nobody at the stick, no water, no ground, taken away). Not in it: the train (it needs
its track) and the balloon (nobody can steer it).

## 79. Two screens, one question each (2026-12-25)

The map and the flight computer had grown into each other: nine pages, four of them with a globe of their own that showed the same orbit as the map, a flight to the Moon begun in one and flown in the other. This replaces what
sections 35, 37, 38, 75 and 77 say about pages.

**M, the map: where to, and how do I get there?** (`UI/UniverseMap.cs`, `MapMission.cs`, `MapInfo.cs`, `MapBurns.cs`, `MapGround.cs`). At the right the panel, with two pages.

* **MISSION** (for whoever sits in a ship with engines): on top the ship, how it flies and its delta-v; then five things to do: ANOTHER WORLD, DOCK WITH A SHIP, LAND, ANOTHER ORBIT (on the ground LAUNCH INTO AN ORBIT),
  MY OWN BURNS. Each goes the same way: a **target**, from a list or clicked on the map; one **answer**, green with what it costs and takes or red with the reason; one wide **button** that flies it. What is behind the
  answer (burns, ports, tilt, a place typed) folds out. BACK stands at the end of a title. While an autopilot flies the panel is its steps and the button that stops it.
* **ABOUT** the world or star picked: what it is, a glance, its moons or planets to click, the rest folded. FLY THERE leads to the mission's answer. On foot and on the start screen there is only this page.
* **Clicks on the map** do what one sees: a world (its answer), a ship (docking with it), the green way (a burn there), on the landing page the ground. **Colours**: green is where one goes now, blue what is planned, pink the target.
* **Over it** the way down from the universe to what is in view (UNIVERSE > NEAR STARS > THE SUN > EARTH), each step a button; MY SHIP; SEARCH (a world, a ship, a star by number, stars by kind and size). **Under it** how fast
  time runs. The view goes by itself to what a page is about, never at an orbit's edge. The wheel goes down to a kilometre over the ground of the body one is at, whose colours come from the terrain, finer the nearer
  (`GroundColours`), and the view goes on with the ground as it turns.

**Tab, the ship: is it all right?** (`FlightComputer.cs`, `FlightComputerEngines.cs`): SHIP (its picture with the tanks, its stages), ENGINES, CABIN (good air or not, and why; the hull's tanks), POWER; over them mass, propellant, delta-v,
cabin, power, alarms. M and Tab go from one to the other.

Test: MapPanelTest (all five from the first click to the autopilot and back, the ground clicked, the way up to the universe and home, a name typed, on foot).

## 80. The Fuelling Arm; pipes and pictures of ready-made vessels (2026-12-25)

**Fuelling Arm** (block 525, `Energy/FuellingArm.cs`): at the end of a liquid pipe beside a pad. What lies in the tank the pipe comes from (liquid hydrogen, oxygen, methane, argon) goes by a hose into the vessel that stands within 14 m
and has room for it, its tank blocks and the tanks in its hull, 2 t a second for 147 kW, till they are full or it leaves. Right click: off and on. The space port (`--demospaceport`) has three buried lines from its fuel plant
to all five pads (`LayFuelLines`); `--addfuelpipes WORLD NAME` copies a saved one and lays them in the copy. Test: FuelArmTest.

**Ready-made vessels**: pipes and cables built in after a hull went up were not joined to their neighbours (63 of the Starship's, thousands of the ring station's): `Hangar.Joined`. In their pictures the near side of a hull was missing
(6 cm thick and bent, its outside was taken for its inside).

## 81. Back into an orbit; vessels gone from one moment to the next (2026-12-25)

**GET BACK INTO AN ORBIT** (`Vessels/OrbitRescue.cs`): the autopilots plan from an orbit. A ship that flies away, whose orbit goes out of the body's pull, or whose path comes down through the air got only "it is not in an orbit". The
MISSION panel now says what is the matter (NOT IN AN ORBIT on its first page, and on the pages that need one) and has a button: one burn that makes the orbit round where that costs least on the way ahead, over the air, a second of
waiting counted like 0.05 m/s, early enough to turn and burn. It is flown as a planned burn. What was asked for (the Moon, say) is answered by itself once the orbit is there. It says no when the speed left is too little (and how much
it takes), or the air too near.

**Rooms of a vessel that is gone** (broken up, tidied away as a crumb, lost) go before anything is reckoned for them (`GasRooms.DropGone`): the weather of no place at all brought the game down.

Tests: OrbitRescueTest (flying away 783 m/s, dipping into the air, coming down 198 m/s, an orbit too wide; too little left; too late; the Moon asked for and answered after), GoneRoomsTest.

## 82. Side boosters that fly home (2026-12-25)

A side booster (section 73) with **three landing legs or more** and something to turn itself with (a reaction wheel or thrusters) flies home when it is let go and lands beside the launch pad (`Vessels/BoosterReturn.cs`).

- **When it is let go.** What the way home takes is worked out while the rocket climbs, from where it is and how fast it goes, on whatever world it is: the burn back, holding itself tail first through the thick air, the landing burn,
  and 12 % over. The launch autopilot lets the boosters go when that is what they have left. By hand the flight display counts down ("BOOSTERS CAN FLY HOME IF LET GO WITHIN 34 S (SPACE)"). The delta-v shown leaves out what they keep.
- **The way home.** Clear of the others it turns round and burns until its fall ends at its place (solved again each second: along the ground, across, and of a few climbs the cheapest), and goes on burning while it corrects its
  heading (its engines are its strongest steering). Then the landing autopilot brings it down as it does any ship, on its middle engine alone if that is enough. Each vessel's landing is a `LandingAutopilot.Flight` now, so many fly at once.
- **Where.** The world's own landing pads within 3 km (`LandingAutopilot.Pads`), else quite flat, dry, empty ground 200 to 900 m from the pad, one direction for each booster. The search is spread over the climb (300 looks a second, a quarter of a millisecond each).
- **Let go too late**, but with enough to land: it comes down on the nearest flat place under its path. With less, or on a world without air, it falls as before.
- **SHIP page:** whether they fly home, what they keep for it, what they lack if they can't, and a button to let them fall instead (saved with the ship).
- **C** goes round: outside, the pod, each booster on its way; some seconds after it has landed the view goes back to the ship. Boosters on their way are saved with the world.

Measured on the demo rocket (two boosters, 100 km orbit): 0.1 to 4 m from the middle, 50 to 250 m/s left in them; it costs the rocket about 350 m/s of what it has left in orbit. The vessels tab has it as Returning Booster Rocket;
`--demoboosters` builds its two rockets with such boosters. Tests: BoosterHomeTest (two and four, by the autopilot into orbit), BoosterHandTest (by hand, late, dry, told to fall, saved on the way, pads, Mars, no tick over 60 ms).

## 83. No freezing, and the light inside a hull (2026-12-25)

**Freezing** (SmoothTest; measured in a copy of a world with 15 vessels, 1.3 million blocks):

- Once a second each ship's rooms ask for the outside temperature (`Climate.At`). In flight that worked out the lakes of ever new land on the game's own thread: 20 ms a second and far more with the other threads busy. It no longer
  asks for lakes, nor for the blocks at a place well over the land that nobody has loaded or changed: 0.0 ms.
- The block at a place in the sky was worked out from the whole ground under it (`Strata.Gen`): 8 ms for each new column, 15 ms for each new tile of lakes. A ship in orbit crosses one a second, and what is hot near one's head
  and what one looks at ask for the blocks round one all the time: a stutter once or twice a second, as soon as one stood in a ship in orbit. Over the highest ground a column can have it is sky without making the column
  (`Columns.Sky`, the rule by which such chunks are not made either): in a copy of that world the slowest frame in a thousand went from 20 to 4 ms.
- The energy step's routing ran on a shared thread and the game waited for it, behind hundreds of far terrain jobs. `Side` (Energy/Side.cs): work nobody has begun yet the game does itself.
- A vessel over 100 m/s is looked along for crashes with the ground (section 62): a Starship on 60,000 lines a tick, 35 ms, till it was over the highest mountain there might be (2 km). Now only while the land round it, or a chunk
  somebody changed, comes within its reach (`FastImpacts.GroundBy`): 0.2 ms.
- An autosave wrote every ship's blocks anew: they are kept as written (`Vessel.SavedAs`) till one changes, and made ready while the world opens.

**Light inside a hull** (CabinLightTest: every face that looks into a Starship's bay). The hull's skin is made of the ring's cells; its inner side looked for the light among those, found no room and shone in the daylight outside. It
takes the light of the room it closes now, also behind a deck's edge, and its sections are made again when that room fills. A closed room without a lamp is dim, not black; a Command Pod gives light (level 12); new Starships have
four Ceiling Lights on each deck.

## 84. Tanks in thick air, and propellant that runs out (2026-12-25)

**Why rockets leaked on Venus** (ThickAirTest). A tank that was filled had nothing over its liquid: a vacuum. The air outside pressed on its walls with all of its pressure, and hull plates hold 1.5 bar: wherever the air is thicker than
that (Venus, 92 bar; big planets) a wall was pushed in within a second, and the tank leaked. Crew cabins, filled with air at 1 bar, went the same way.

- A Tank Port is its tank's relief valve, both ways (`GasRooms.Relief`): air comes in when the pressure in the tank is under the outside's, gas goes out when it is over what the walls hold. So tanks hold in any air, while engines
  empty them, and on the way up and down.
- Air closed into a room was counted as if it had 20 C. Venus's, at 464 C, turned liquid by that and 92 bar became 60. It is counted as warm as it came in now (`GasRoom.AsWarm`).
- `SetAir` (the cabins of ready-made vessels): where 1 bar would not hold the walls up, as much more as they need, the oxygen in it no more than at home, the rest nitrogen.
- A ship going up through thick air lets its rooms' air out by their valves as the outside gets thinner. Going down into it, a cabin with thin walls is still pushed in, unless its valve is open (VENTED).

**Broken open** (BrokenTankTest). A broken tank used to lose a twentieth of what it held each second, to nowhere. Now what is in it is liquid:

- It runs out through each hole under its surface by Torricelli's law (`GasRooms.RunOut`: v^2 = 2 (g h + p / rho), 0.6 of a square metre a hole), and no further down than the hole. A vacuum outside lets its own vapour push it, so in
  space it comes out too. On a round hull a hole's height is counted up the hull (`HoleOut`).
- What is out falls in lumps of whole units (`Pouring`), is slowed by the air, and where one lands it is a liquid block: it runs downhill and lies in pools. Without ground under it, it flies off.
- It boils, in the opened tank, in the air and on the ground, where the place is too warm for it at the pressure there (`Frost.Boils`), with white mist: gone in minutes on Earth, on Venus and on the Moon. On Titan methane stays.
- A tank block broken by hand lets out what was in it. A crash that lights nothing leaves the tank its liquid, and it runs out. Two tanks run together: the bigger pool stays, the other runs out.
- The vessel gets lighter as it runs out; a tank left open is saved as it is. The liquid is drawn in an opened tank and in its holes, up to the round skin, and whoever gets into it swims.

## 85. Crew cabins for thick air (2026-12-26)

A Starship put down on Venus had 90 bar of nitrogen in its crew space (section 84: as much as its thin walls needed), and its flight computer said BAD CABIN AIR. Now one breathes ordinary air in it (ThickAirTest):

- **Thick crew walls** hold 100 bar either way: Thick Hull Skin (a panel of skin with a titanium plate, 320 kg for 40; made in the assembler) and titanium plates for the sealed floors under and over the crew spaces. Sixty millimetres
  of titanium round a hull 9 m across stand that; light skin is 5 mm of steel. The Hull Frame's button CREW WALLS puts them round the spaces with decks one can stand in, not round tanks (their ports keep the pressure in them at the
  outside's). On a hull that stands it changes the blocks one by one, with no hole on the way; with USE MATERIALS it takes them from the chests and gives the light ones back.
- **A Starship from the vessels tab** gets them where the air outside is more than light walls hold, and only there: 216 t more, some 400 m/s less delta-v. Flown to Venus from somewhere else it needs them put in first.
- **Command pods, lander cabins, hatches, valves, airlock panels, tank ports, feedthroughs and titanium plates** hold 100 bar (small and round, or solid). A room of titanium plates with a hatch holds air on Venus's ground.
- **A new command pod is full of air** wherever it is put, once. It took the outside's: 92 bar of carbon dioxide on Venus, which it could never get out again; on the Moon it took a minute to fill.
- **Decks carry nothing**: a plate with the same room over and under it was counted as one of its outer walls (`GasRooms.Within`), so thin decks were the weakest wall behind thick ones. A plate changed for another in place holds what the
  new one does at once (`GasRooms.Plate`).
- The alarm says what is wrong: CABIN PRESSURE TOO HIGH (90 BAR), TOO MUCH OXYGEN.

A cabin's walls hold a lot of heat: at 464 C outside a Starship's crew space gets some 7 C warmer an hour. Opening a hatch there lets 92 bar in, and nothing pumps it out again: go through an airlock.

## 86. Plates, and thrusters that let a ship be (2026-12-26)

**Plates** are drawn, and stood on, 1/8 of a block thick (they were 1/16); they weigh what they did, 1/16 of a block of their metal. One is placed where one points, shown by an outline (`Sheets`, README; PlateTest).

Decks 6 cm higher moved the Moon Rocket's test flight by a hair, and it failed: two old faults of the autopilots, that had cost every such flight most of its fuel.

- **Thrusters helping the wheels.** `LaunchAutopilot.Aim` let them fire whenever a ship turned faster than 0.01 rad/s, however light it was. Each puff also pushes, moves the orbit and with it the way the nose has to point, and they
  fire again: a Moon lander waiting ten hours to meet its ship burnt 1,000 of its 1,080 m/s and came to it with dry tanks. Now only where the wheels alone would be slow (a ship of thousands of tonnes). Docked again in the test
  mission with some 200 m/s left, where it had 0 to 60.
- **Let go while turning.** The orbit autopilot was done the moment its last burn was, the nose still swinging after it at up to 17 degrees a second; a stage dropped then tumbled on, and nothing could dock with it. It stops the turn
  first (`Steady`, one to three seconds).

## 87. Balloons and airships (2026-12-26)

The air's lift was there for every vessel (section 47): the weight of the air it takes the place of, less the gas in it. Now it can be used (`Balloons`, BalloonTest).

- **Envelope blocks** (five colours, 0.25 kg): cloth, drawn as whole blocks so that any shape can be built; they hold 0.3 bar and take the place of next to no air themselves (`displaces` in a block's definition). **Light Panel** (20 kg)
  and **Wicker** (12 kg) for what hangs under them: other blocks are far too heavy.
- **Balloon Regulator**, in the envelope's wall. *Hydrogen*: from liquid hydrogen tanks aboard (a block of it is 860 m3 of gas on Earth); the rest of the envelope is a bag of outside air, pumped in to sink and let out to rise, so no
  hydrogen is lost; it keeps the envelope full at any height. *Hot air*: up to 100 K over the outside's, by a burner (methane from tanks aboard, where the air has oxygen) or electricity.
- **H up, N down**; let go, it holds the height it is at, with nobody aboard too, and sleeps there when it is still. What it carries over the weight wanted is steered, only as fast as its pump or burner can change it; what lands on it
  shows in how it speeds up. Several envelopes hold it level. SPARE LIFT fills it with more hydrogen, held down by air pressed into the bag, for something heavy to land on it.
- **Any world with air**: the airship of the vessels tab carries, over its own 7.6 t, 1.9 t on Earth, 36 t on Titan, 522 t on Venus's ground; on Mars it is 7.6 t too heavy, on the Moon there is no air.
- Torn, an envelope lets its gas go, and it falls. A pilot's pockets weigh what is in them (section on vessels): the HUD says so.
- **In the vessels tab**: Hot Air Balloon, Airship, Cloud Base.

**The Cloud Base over Venus**: four balloons of 36 m, a deck of 25 m, a cabin with air. It floats 44.1 km up, where the air is 1 bar. A rocket engine that pushes nothing on the ground pushes 81% of what it does in space there: the
Lander stands on its deck (the base sinks 280 m under it and comes back by itself) and flies from it into orbit with 2,200 m/s left.

Two things had to be put right for that:
- **Air is colder higher up** (`Atmosphere.Cooler`): T ~ p^0.19 up to where some 0.2 bar is left, as on every world with a thick atmosphere. Venus's clouds were as hot as three quarters of its ground, 279 C; they have 38 C now (really
  some 75). The heat of flight is counted from the air's own temperature there: it was the ground's 464 C, and a rocket out of the clouds had its hydrogen tanks burnt off at 400 m/s.
- **A light, wide rocket climbed too fast**: up to 30 kPa whatever it weighs, and spent most of its fuel on the air. No faster now than where the air holds it back 1.3 times as hard as its weight.

## 88. Parachutes on Mars (2026-12-26)

The landing autopilot for worlds with hardly any air (`AirlessPilot`, section 63) left parachutes packed. Where there is some air it uses them now (`Under`): it works out every moment how far they and then its engines would carry the
ship if they opened now, opens them when that is the way to the place, falls under them tail first, and cuts them loose when its engines have just room enough for the rest. A lander of 14.5 t with three parachutes needs 309 m/s from an orbit
to the ground, 1,564 without (MarsLandingTest). A ship too heavy for those it has (they would leave it over half its speed in orbit) keeps them packed and says so.

## 89. Through Europa's ice (2026-12-26)

The sea under Europa's ice could not be reached: 110 to 370 m of ice near its geysers, some 900 elsewhere. A Heavy Drill Rig does it now, and leaves a way down (IceShaftTest):

- **It digs far below what is loaded** (blocks there are read and changed without loading their chunks), and set to no depth it stops where three metres of water are under the bit: THROUGH.
- **PARTS: FREE** on its screen (creative rules): bit, pipes and rails out of nothing, what it cuts goes nowhere. Else a shaft of 600 m takes 600 pipes and gives 13,000 blocks of ice.
- **MAKE IT A LIFT**: the string comes up for good and leaves a guide rail on the wall at each metre; then the rig is gone, and over the shaft stand the rails' end, a motor with a charged battery and a car level with the ground, a
  floor round it, a stop beside it. What stood against the rig (chests, batteries) is put down beside the shaft. 3 m, 5 m and 9 m shafts get cars of 1, 3 and 5 m.
- **Lifts** reach 1,200 m (96 before), go faster in long shafts (3 m/s in a house, 4 in 114 m, 10 in 630) and keep energy for a ride there and back.
- **Submarine** from the vessels tab: beside somebody at the foot of the shaft it is put into that sea, clear of the ice. The camera outside stays under the ice.
- **To try it**: the demo world Under the Ice (`--demoice`, start menu): a finished shaft with its lift, a rig that has just begun, a submarine under it.

## 90. Go to a place, by whatever moves it (2026-12-26)

An autopilot to a place on the body one is on, for any vessel (`Vessels/PlacePilot.cs`, `Vessels/SurfaceRoute.cs`, PlaceTest). It knows no helicopters or cars: it looks at what holds a vessel up and what pushes it, takes every way it has
the parts for, and of those that get there the quickest.

| What it has | How it goes |
| --- | --- |
| rotors that lift it | up, 60 m over the highest ground on its way at 24 m/s, down on the nearest flat place (within 400 m) or a ship's deck |
| an envelope, and something that pushes | the same way, afloat; it is flown by the speed it has to gain or lose, as the air hardly holds it to the sides |
| wings, control fins, something that pushes | takes off if there is level ground enough straight ahead, cruises 220 m over the ground at 1.7 times its stalling speed, lands on level ground within 1.5 km (natural or built); if there is none it circles over the place |
| propellers in water | round the land, where the water is deep enough for it, up to 150 km |
| driven wheels | over level ground and roads, up to 12 km. **Not over steps of a block**: a wheel is 0.9 m high, and a car lies down on the edge |
| engines under it | up into an orbit and down there: its launch and landing autopilots one after the other, on worlds with air or without |

- **The map (M), GO TO A PLACE**, in any seat: click the ground or pick a pad; the answer says how it goes, how long it takes, what share of what it runs on it takes and where it ends, or why it can't. The way is drawn on the map.
  **P**: down right here, for whatever is no rocket; again: off.
- Speed time up as you like on the way, up to what the ground can be made for; it goes back to 1x by itself for landing. It is saved with the world.
- **It watches as it goes**: what is left against what it uses; on rotors it lands before it runs out. A boat or a car that is stuck backs off and looks for another way.
- **Ground and ways** (`Surface`, `Route`, `Strip`) are read from the terrain wherever they are, and block by block where something is built, on a thread of their own.

**With it:**
- **Hatches and airlocks look at the gas, not only at the pressure**: with 1 bar of carbon dioxide outside (Venus's clouds) a hatch says what is on each side and opens only when clicked again; an airlock pumps the outside's gas out of its
  chamber before it lets the cabin's air in. The Cloud Base has an airlock now.
- **What drives a vessel uses its fuel by the vessel's time** (`TimeWarp.Since`, WarpFuelTest): time warp runs vessels only, and the turbines and batteries of helicopters, propellers, wheels and ion engines, and a balloon's burner, went
  on at 1x. Ten times the flight for the same fuel. Jets and rockets were right.
- **Masses** (MassTest): 22 of 439 blocks changed. Machines of one cubic metre that weighed 10 to 30 t (heavier than solid steel, 7.85) weigh 5 to 7.5 t; brick, tiles, roofs, glass and launch pads weigh what a cubic metre of them does;
  motor and gearbox are mostly metal. No block weighs more than its size in steel, and slabs and stairs weigh their share. Plates stay at 1/16 of a cubic metre.

## 91. Built by a player (2026-12-26)

The ready-made vessels are put together by code that sets each block and the way it is turned. Whether a player gets the same with clicks was never tried. `PlayerBuild` does it: it stands where a body fits, looks at a block, right clicks
with the next one in hand (`BlockEditing.Edit`, the game's own click), puts a plank up where there is nothing to click on, and right clicks the seat twice. A seat that would end up shut in is assembled first and the last blocks go onto the
finished vessel; a wagon, which has no seat, gets a helm that is broken off again. 15 vessels, up to the carrier of 7,258 blocks, come out block for block, and do the same as the ready-made ones when tried (ByHandTest; `--byhand [NAME ...]`).
Not among them: the Starship (its hull is built by a Hull Frame) and the carriage on bogies.

What a player could not do before, or got wrong:

- **Parts pointed into what they were clicked onto**: a propeller on a stern pushed astern, a thruster on a wall fired into it, a decoupler stayed with the stage above. A part that stands on something (`mount` in a block's definition)
  points away from the block it is clicked onto; "side": on top of a block as before (an engine set on the stage under it: its bell down).
- **Propellers and driven wheels** push the way the helm looks with the throttle up, whichever way round they were put on.
- **A Crew Capsule and a Lander Cabin** put down by a player kept nothing: no power, no air, no bottles (they had no entry for it in their definition).
- **Batteries** come charged when a player places them, as tanks come full; a **methane tank** came 17% full.
- **Hull skin** can be put onto a finished vessel; **launch pad blocks** in a carrier's deck stay part of her; a vessel built on **rails** does not take the track with it.
- **Assembled along a helm's way**: the planet's grid is not square everywhere; a plane built looking down its runway north or south was up to some degrees off it.
- The ready-made **jet's main wheels** hung on nothing; they are joined to its wing now.

Demo world **Built by Hand** (`--demobyhand`): fourteen of them on a base in the sea, every block a click.

**The map in a plane** (section 90): anything in the air counted as a spaceship and was offered orbits. What flies low and slow with wings, rotors, propellers or an envelope is asked GO TO A PLACE, and no orbit is drawn for it.

## 92. Why it does not go

`Vessels/WhyNot.cs`: with somebody at the controls and the throttle open, a vessel that stands still for two seconds says what is missing, the first thing found: brakes, engines off, no oxygen for jets, out of a propellant, too heavy
(what its engines push against what it weighs), batteries empty or no cable from them, nothing for the propellers to push on, driven wheels off the ground, a step of one block before a wheel, wheels broken off.
A vessel that comes to rest still falls asleep, but one with a pilot keeps its throttle where it was put (it went back to 0 half a second after an empty tank stopped it). Space, on one without decouplers, opens the throttle.
The SHIP page has FILL TANKS AND BATTERIES. `Hangar`: a vessel that has to roll to take off (`Run`, the jet: 600 m) is turned the way with the most level ground of sixteen, and what is missing is said.
Gas turbines work on the ground too and fill batteries, aboard as well. `WhyNotTest`.

## 93. One pipe, one propellant tank, one hatch

Fuel lines, gas lines and steam lines are one item, the Pipe, and tanks of hydrogen, oxygen, methane and argon are one, the Propellant Tank; in the world they are still blocks of their own (`liquid_pipe`, `liquid_oxygen_tank` ...), so a line of fuel beside a line of gas stays apart, and
a stage's tanks feed what they fed. `BlockKinds`: which kind a new one is, and how it is turned. The 1 m Docking Port is gone: sections before this that name one mean the 1 x 1 Docking Hatch, which docks with the same ring and lets one through.

## 94. By hand: no thrust says why, thrusters with arrows (2026-12-29)

* **No thrust, and why** (`WhyNot.InFlight`): throttle open and nothing burning, in flight, is said within half a second on the display and as a note: engines not lit, out of which propellant, a tank broken open, no
  oxygen or power. Under 20 s of propellant at the throttle one has, the display counts it.
* **An autopilot at the controls** answers Z, X, Shift, Ctrl and Space with which one it is and the key that switches it off (`Pilot.Held`). Switched off, the vacuum engines it had put out are lit again.
* **The landing autopilot begun half way down** (P while falling) leaves out the corrections made higher up. It began with the first of them and burnt on at an eighth of its thrust into the ground. A correction in the air also
  ends once stopping needs the height that is left.
* **Thrusters** (`Vessels/Thrusters.cs`, `UI/FlightThrusters.cs`): R. Right, up and away on the screen are each given the ship's axis nearest to them, kept while a key is held.
* `HandFlightTest` flies a Starship with a pilot's keys through all of it.
* **Methane Thruster** (block `methane_thruster`, 30 kN, 320 s): methane and oxygen from a rocket's main tanks. The Starship has 40: four sides round its methane tank and four round its oxygen tank, five a side at the end of a
  fuel line from the pipe up its axis; through the skin the line goes by a Pipe Feedthrough in place of a plate (the skin is a band of its own: `Vessel.Next`). 0.6 m/s^2 sideways empty; its old pods had 1 % of that.
* **Strong thrusters are rationed** (`Thrusters.Rest`): where they turn a ship more than twice as hard as its wheels, a turn takes only what is missing, none for the last two degrees, none while its engines swing hard enough.
  Full on for every little turn they burnt 12 t waiting for a deorbit burn. Weak ones help along full on, as before. Let go of the keys, they stop the turn they gave (`Thrusters.Steady`).
* **Moving with them does not turn the ship**: thrusters uneven about its middle are throttled (`VesselPhysics.Burn`), where its wheels could not hold it.
* **Landing**: over the last 150 m strong thrusters push it sideways over its place while it stays upright. Six descents from orbit (`--landtest`, CP_LAND_BEHIND 60 to 300): within 2 m; before, 2 to 5 m and one fallen over.
* A stage let go with nobody aboard: the part with the controls stays the ship, whichever is bigger.

## 95. Landing by hand: where it comes down, when to brake (2026-12-29)

`LandingGuide` (Vessels), `LandingGuideHud.cs` (UI). Four times a second, for a falling ship somebody flies (0.3 to 0.7 ms):

* **Where**: its fall is followed as it is turned now, through the air and the wind to come, with the parachutes that are open. A ring lies on the ground there; out of sight, a line says how far off and which way. "STEEP GROUND"
  and "WATER" are said under 5 km. What flies on its wings gets none.
* **When to brake**: the last moment at which 90 % of its engines' push, straight against its way, still stops it 3 m over the ground. "BRAKE IN 8 S", "BRAKE NOW"; then the throttle that stops it there, in words and as a mark on
  the throttle's arc; "DOWN: ENGINES OFF" at the end.
* **What can't be done** is said at once: engines too weak for its weight there, too little propellant, too late.
* Time warp goes back to 1x 12 s before the brake.
* RETRO low over the ground: under 12 m/s the ship stands up more and more (`Pointing.Upright`); its way turns over as it stops, and it turned over with it.
* `LandingGuideTest`, `LandingGuideFarTest`: a Starship let fall comes down where and when it was said; flown by nothing but these words it lands at 0.7 to 4 m/s on Earth, the Moon and Mars.

## 96. The galaxy behind the stars, nebulae (2026-12-29)

`Worlds/Galaxy.cs`, `sky.frag` (`galaxy`, `thing`, `points`), uniforms `uGx`.

* Every universe is one spiral galaxy (arms, pitch, dust and middle by its number). A star's sky is worked out from where the star stands in it (`Universe.Where`): starlight added up along each way, less what the dust takes. From
  inside a band with dark lanes; from far outside the whole spiral. One map a world, 512 x 256, the layer after the planets' maps in `uSkyM`; the shader adds what is finer.
* The faint stars stand thicker where the map says there are more; stars have the colours stars have, and twinkle through air alone.
* Nebulae (glowing red gas, blue dust, shells of dead stars, rings), clusters: in places of their own in the disc (cubes of 600 light years), so neighbours see the same ones from two sides. The twelve most to see are drawn. Other
  galaxies are the same from every star of a universe.
* The Sun's sky is the real one: the band's pole and middle, and twelve things from star books. Small ones are shown up to twice as wide as they are (`Shown`).
* Day, cloud, haze and a bright moon hide it like the stars. `GalaxyTest`.

## 97. Open fire (2026-12-29)

`Worlds/Flames.cs`, block `fire` (540), item `lighter` (545), "burns" in block_definitions.txt: how many seconds a block feeds a fire and how easily it catches (leaves 10 s, planks 40, logs 80; liquid methane from any spark).

* A flame stands in a free cell beside something that burns, eats it and goes on into its place. It needs oxygen (`Atmosphere.CanBurn`): none on the Moon; a closed room is burnt empty of it and the fire goes out.
* It spreads up more than down, with the wind, embers ahead of it in a strong one, by how dry it is: what rained in the last hours counts (`Dry`). In dry woods a lightning strike eats some 100 blocks in the first 80 s, in wet ones a
  handful. Rain and water put it out; under a roof it burns on. At most 450 flames at once.
* What lights it: lightning (it takes the highest thing within 12 m; in the heart of a storm once in four minutes in each 400 m), a rocket's flame, a blast, flowing lava, the lighter. Beside a charge it lights the fuse.
* Spilt methane burns off its surface; a flame that methane runs over rides up on it. Aboard a vessel loose methane does not feed a fire yet.
* The menu (Esc) has FIRE SPREADS, on or off, saved with the world; then nothing but methane is eaten and lightning lights nothing. `FlamesTest`.

## 98. Particles (2026-12-29)

`Particles/`, `Assets/particle_definitions.txt`, `Rendering/Shaders/particle.vert/.frag`, `UI/EffectsTab.cs`. Fire, smoke, blasts, sparks, spray, mist, geysers, sprinklers, engines' jets: one system. (Before: turning cubes with a block's
texture, each kind stepped and drawn in code of its own.)

* The file has two lists. **particles**: what one of them looks like (puff, flame, spark, glow, shell, drop, plume, cube) and how it moves (drag, rise, fall, wind, stir). **effects**: which of them, how many, which way, only in air, space,
  water or over ground. Every key is explained at its top. Saved while the game runs it is read again within a second (under `dotnet run` the project's own file too); a mistake is told on the screen and the last good version stays.
* In the code: `Particles.Summon("explosion", at, size: 6)`. One that lasts gives an `Emitter` back: move it (`At`, `Way`), `Stop()` it. With `ship:` it stays aboard. `Particles.One` makes a single one. In the game: E, EFFECTS (those with an
  "about"), in four sizes; what lasts goes on till STOP ALL, and is not saved with the world.
* An effect is written for a size of 1 m and grows with the size it is summoned at; sparks and bits grow far less. What is round it (gravity, air, wind, open sky) is looked up once for all of its particles.
* Drawn in the last pass, over the clouds, in one instanced draw, far ones first: soft where they touch things, behind what is nearer. Light and haze are worked out per particle. Smoke and fire are the same puff: "heat" makes it glow.
  Cubes (bits of blocks) go with the moving parts. What follows from the clock (geysers, sprinklers, jets) is put in each frame with `ParticleDraw.Put`.
* At most 6,000; past half of that effects are made of fewer. Measured (1920 x 1080, RX 5700 XT): 80 burning blocks as before (157 FPS both), a fuel blast 40 m off 160 to 143 FPS, inside it 105.
* **Fire on all sides**: the block model "flames" (`Flames.Sides`, `Flames.Sheets`): sheets on every side of the cell where something burns, under a ceiling too, and standing on the floor where it is firm; eight pictures one after the other
  (`fire_0` to `fire_7`, terrain.vert). The same aboard vessels. `ParticlesTest`.

## 99. Holes where snow melted, an inventory emptied, what one weighs (2026-12-29)

* **Holes in the ground along one height**: the top of a block under snow is left out of its chunk's mesh. On a chunk's upper border that snow belongs to the chunk over it, and when it melted only that one was drawn again: the tops
  stayed away. Now a top on the border is always drawn, a chunk is drawn again when snow comes or goes on the lowest row of the one over it, and the coarse far mesh takes snow beside it for open. `SnowTest` plays a thaw, draws the
  chunks in the game's order and compares each with a fresh one.
* **A rule for the mesher**: what a chunk leaves out because of a block in the chunk beside it has to be drawn again when that block goes. If that is not sure, draw it.
* **CLEAR INVENTORY** under the inventory (E): asks once more, then everything carried is gone.
* **YOU + ITEMS** beside the hotbar: the kg that a ship carries with one in its seat, and that one pushes off with (`Pilot.Mass`); in the inventory the body and the items apart.
* The asset editor reads the game's behaviours, biomes and propellants from its source (`block3d.from_game`); its own copies had fallen behind. `AssetEditor/test_editor.py` and `test_gui.py` belong to the checks before a commit that adds one.

## 100. The map's ground, the flat map, ships on it, steering (2026-12-29)

* **The ground on the map** is drawn from tiles of latitude and longitude, 256 x 256 pixels, each level twice as fine, down to about a block a pixel. `Worlds/GroundPaint.cs` paints them from the terrain itself (colours by kind of land
  and top block, light from the north west, the sea by its depth) in another run of the game (`--groundtiles`), since the generator makes one planet at a time: so any planet or moon can be looked at, not only the one one is on.
  `Worlds/GroundTiles.cs` asks for them (the middle and the coarse ones first), keeps 512 on the graphics card (`Rendering/Vulkan/Tiles.cs`, `Dx.MakeTiles`) and knows height and land under the pointer. To look at some:
  `CubePlanet --groundtile Earth level x y file.png [across down]`.
  Near a pole a tile is 2, 4, 8... steps of longitude wide (`GroundPaint.Wide`), or thousands would go round it; the light comes from one side of the pole there.
* **One look at every size**: every body on the map has this ground, not only the biggest; small balls (`MapBall`) have the first two tiles made small. Those two are kept on disk for each body (`skymaps/*.ground`; `GroundPaint.Drawn` one higher
  when tiles are painted another way). The planet in the menus and on the loading screen is drawn by the same code (`BallGround`); while a world is being made nothing finer is asked for. The one looked at is painted first, then the others. Reading them has a thread of its own (`GroundTiles.Aside`): in the thread pool it waited 18 s behind the ground being made round the player.
* **The weather on it** is a picture (two tiles, `WeatherLook.MapPictures`, made anew when the weather changes) the graphics card lays over the ground: worked out for each corner of each tile it took 42 ms a frame, 16 to 28 FPS on a world with
  weather. Now 240 to 520 there. Measure the map on Earth, not on an airless moon.
* **The scale** (`FlatScale`): a round number of metres as a bar in the lower left; where the whole body is seen the map is stretched towards the poles, so it says for which latitude it holds.
* **The globe** (`GlobeGround`) takes a tile apart till its pixels are no bigger than the screen's. **FLAT MAP** (`DrawFlat`) lays the same tiles out; the button goes over and back at the same place. Places in the stars' km go through
  `MapAt`, which knows both, so what is drawn with it works on both; an orbit is no line on the flat map, `FlatTrack` is the way over the ground, the planet turning under it.
* **The frame rate**: the whole 3D world was drawn behind the map (`Renderer.Render` stops before it now), and the ways round of all planets were worked out each frame (3 ms; `MapOrbit` keeps them). 1920 x 1080, RX 5700 XT: 126 to 158 FPS before,
  400 on the globe and 490 to 600 on the flat map after. While nobody caps it the map is drawn 250 times a second at most.
* **Ships** (`UI/MapShips.cs`): all of the world one is in are marked and can be clicked, there or in the list of their body; each name is written once (`ShipNames`); the panel tells place, orbit, weight, propellant. TELEPORT TO IT / INTO ITS SEAT (`Vessels/Visit.cs`): aboard beside its seat,
  moving with it from the first moment. Ships left on other bodies stand in the list there: over to that world, then to the ship.
* **Wheels**: all that steer turn round one point beside the axles that don't (each by its own speed, the outer front wheel was turned half as far as the inner and pushed the car straight on). Lock 55 degrees (35), grip 1.6 (1.0), over in a
  quarter of a second. The car: 58 degrees a second at 11 m/s (32), 48 at 4 m/s. A and D steer a car built round a Command Pod too. `WheelTest`, `MapGroundTest`.

## 101. Boosters that feed the main rocket, parachutes only where they work, the sky's planets (2026-12-30)

* **Feeding** (`SideBoosters.Feed`): Side Decouplers have a pump line, 400 kg a second each (`"decoupler": {"feed"}`). With "LET THEM FEED IT" (TAB, SHIP; `Vessel.BoostersFeed`, saved) the boosters keep the tanks of the stage between them full while
  both burn, each as much as its share of what it can spare; what a booster needs to fly home it keeps. Dry the sooner, they leave a full stage. `SideBoosters.Burn` counts with it, so the delta-v shown and the autopilots do too. The two booster
  rocket: 6,148 -> 6,338 m/s, in a 100 km orbit 2,444 m/s left instead of 2,204. Needs both propellants of that stage's engines in the boosters. `BoosterTest`, `BoosterHomeTest`.
* **Parachutes** (`Parachutes.Why`) can't be opened where they would only be lost: standing still, under water, without air, with a block of the ship over them, too fast (from a little under where they tear), in air too hot, in too little flow to
  fill them, or climbing under power, into the flames. Said when asked, on the flight display and on the ENGINES page. Pressing twice does not help any more. The autopilots open them by their own, stricter speeds.
* **The Command Pod's side hatch** hangs along the slanted wall (`Cabin.Draw`): on an upright hinge the open leaf stood off the wall above and cut into it below.
* **The planets in the sky** are painted from the map's ground (`Orrery.Paint`, four tiles by two, their clouds over it), 1024 x 512 (`Orrery.SkyW`); the weather and the galaxy are still worked out at half that and drawn up (`Orrery.Twice`).
* **A boat** whose last leg began with a sharp turn sailed straight on for minutes (a timer for "wrong way too long" ran from before): it arrives now, in 18 m/s of wind too. **Afloat** (`OrbitAutopilot.Afloat`) is told from on the ground. The
  elevator lifts 70 kg, what the player weighs. What does not move because of the tonnes of blocks in its driver's pockets says so (`WhyNot.Pockets`).

## 102. Burning leaks (2027-01-02)

`Worlds/FuelFire.cs`. Methane and hydrogen that run out of a broken tank burn, where the air has the oxygen for it (not on the Moon, Mars or Titan).
- What lights it: a fire, lava, a torch, a lit furnace, an engine's jet, what burns beside it. In the air lumps light each other (3 m), on the ground the pool burns off (section 97), and a flame that gets back to the hole stays there
  like a torch as long as anything runs out.
- The walls round a burning hole, and a tank with fuel in it that stands in burning fuel, hold for (what their material stands - 290 K) / 45 seconds: aluminium 10, steel 18. Then the tank bursts (`Explosions.Wreck`: what is in it goes up). A
  note says how long is left. Out of the fire they cool down. Oxygen tanks do not mind.
- Where fire does not spread (a world's setting) leaks burn, but no tank bursts of it.
- Not in it: leaks inside a cabin, gas out of gas tanks, methane on a ship's deck. Test: FuelFireTest. Bench: CP_PLAY `structure=leak,Starship,2`, `structure=light,10,14,2`.

## 103. Vessels saved and built again (2027-01-02)

README, "Saved structures and the builder". `VesselSave.Shape` is what a vessel is besides its blocks (ring or hull, engine groups, docked parts); `Vessel.Build` the builder still at work on it: it sleeps, nobody sits in it, and what does
not hold together yet stays together.
