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

Fixed step 50 Hz (substeps under high thrust or near contact), double precision, planet-centred non-rotating frame (the planet does not spin;
the sun moves). Forces each step:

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
* Power: 4 wings of 6 large solar panels (~1,200 E/s in sun: x1.36 without air), batteries for the half of each orbit in shadow.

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
  vessels. Closed, its leaf seals the face of each cell on its back side (a room's wall, rated 20 bar like tank walls); open, the cells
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
    up to 30 E/s; first built at 1 m^3/s: 67 s, the user found it slow), 90 % of its air back, 1.2 kWh, 27 s in all; in: 9 s (its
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
    behind the panel, 4 batteries; out 25-30 s, in 4 s. Its ceiling main is now gold (256 E/s): through copper (64 E/s) the network's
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
- Window: the planet does not turn and the pad lies in the station's orbit plane, so it is only a phase angle. Liftoff when the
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
