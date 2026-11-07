# Internal spaces — the rooms the crew sit in

**Status:** draft 1 (2026-10-20, plan 403).
**Derived from:** the text and model files of the reference install: every `INTERNAL` node under `GameData/*/Spaces` and every `PROP` node under `GameData/*/Props` (and the expansion's, one level further down), the `INTERNAL` block of each part, the `.mu` models they name, and the in-cockpit figure of `30` section 7. Counted by `tests/Periapsis.Data.Tests/InternalSpace403Tests.cs` and `InternalFrame403Tests.cs` and by the harness scenario `iva-spaces` (denominators below). The config container is `01`, the model container `02`, the figure `30`.
**Deliberately not consulted:** the game's code and its assemblies. Every key below is a key of the shipped files; the module names (`InternalSeat`, `InternalCameraSwitch`) are data literals the loader matches. What the original does with a key that no file explains is not claimed here.

## 1. Where a part's room comes from

A crewed part has an `INTERNAL` block with one key, `name`, naming a space:

```
INTERNAL { name = mk1pod_IVA }
```

**24 parts have `CrewCapacity` above 0 in the part trees read (`Squad/Parts`, `SquadExpansion/MakingHistory/Parts`, the deprecated `Squad/zDeprecated/Parts`); 23 of them have an `INTERNAL` block** (the one without is the external command seat, which has no cabin). 24 parts carry the block: the 23 and the inflatable airlock (capacity 0, one seat). Every block names a space that exists. The block carries **only** the name: no offset, no rotation, no scale in any of the 24 (so how the room sits in its part is a measured rule, section 4).

## 2. The space

An `INTERNAL` node under a `Spaces` folder (`internal.cfg`, or another file name: the deprecated first pod's is `mk1pod_Internal.cfg`). **27 spaces** in the install, 23 of them used by the parts above. Children of the node, over the 27:

| Child | Count | Meaning |
|---|---|---|
| `MODEL` | 49 | `model = <GameData-rooted path, no extension>`; optional `texture = <name>, <GameData-rooted path>` replacements (as the part's `MODEL`, plan 353); optional `position = x, y, z` and `rotation = x, y, z` (Euler degrees: 17 blocks carry a rotation, all 17 overlay models; 5 a position, 4 of them overlay models and one a shell offset by 0.182) |
| `MODULE` `InternalSeat` | 83 | `seatTransformName` (the node a person sits at), `portraitCameraName` (67), `allowCrewHelmet` (83, always `false`; 3 spaces also carry it on the node), `kerbalEyeOffset` (11; x, y, z), `displayseatName` (66), `displayseatIndex` (48) |
| `MODULE` `InternalCameraSwitch` | 96 | `colliderTransformName`, `cameraTransformName`: a window trigger and the camera node it switches to |
| `PROP` | 824 | `name`, `position`, `rotation` (a quaternion x, y, z, w), `scale`: all four on every one |

A space with **no `MODEL` block** (the deprecated first pod's) uses the `model.mu` beside its config. The `MODEL`s under `Spaces/OverlayMasks` (`...Mask`, `...Border`) are the original's picture-in-picture frame, not part of the room; they are not built.

**The seats are in file order**, one per `InternalSeat`; the people of a part sit in them in the order the part's crew list has them (`sim/Presentation/IvaRules.cs`, `IvaSeating`). **62 `InternalSeat`s in the 23 spaces; 62 of 62 `seatTransformName`s are the name of a node of the space's own models** (`InternalSpace403Tests`).

## 3. Props

A prop is a `PROP` node under a `Props` folder: `name` and a model, either a `MODEL` block or the `model.mu` beside the config (the `PropsGeneric` folder holds a `.cfg` and a `.mu` per prop). **55 props**, 48 of them placed; **824 of 824** placements resolve to a model file. A prop's `MODULE` (`InternalNavBall`, `InternalVSI`, ...) says what it does in the original; **none is read here**: a prop is drawn at rest (the gauge needles at zero, the navball at its pole). The `proxy` line after a prop's node (nine numbers) is not read.

## 4. How the room sits in its part **[P]**

No file says. The room's axes have the long axis along z (the person looks along -z in the cockpit; the shell is shallow in z in a pod) and up along +y (the seat below the eye). A part's axes have the long axis along y, the nose at +y. The 24 axis-aligned turns were each scored, per crewed part, by the share of the room's shell (its opaque meshes, in the space's own axes, not the seat or the props) that lies inside the bounding box of the part's own model; **the turn that scores best is the same one on 22 of the 23 parts** and has the highest mean share by a margin:

| Turn | Mean share inside the hull, 23 parts | Within 0.02 of a part's best |
|---|---|---|
| **(x, y, z) to (-x, -z, -y)** (this project's `InteriorFrame.InteriorToPart`) | **0.979** | **22** |
| the next best | 0.958 | 19 |
| the third | 0.933 | 14 |
| the identity | 0.779 | 4 |

(`InternalFrame403Tests.The_interior_rotation_fits_every_crewed_hull_best`; shares are of axis-aligned boxes, so the 22 includes parts whose box is symmetric under the neighbouring turn.) In words: the room's -z is the part's +y (the nose), the room's up (+y) is the part's -z. It is **`[P]`**, because every number is a fit of boxes and none comes from the original: the room's own origin is taken at the part's, and the lateral turn (about the nose axis) is the plane convention (a plane's top is -z) and the better fit of the two candidates.

**What the person's own frame is, which the data does settle.** The seat transforms put the in-cockpit figure at the seat, facing the seat's +z with its +y up. Composed with the turn above, **in every one of the three parts it was measured in** (the Mk1 Command Pod, the Mk1 Cockpit, the Mk1-3 Pod) the person faces the part's nose with the part's -z as their up (`iva` harness, `eyeUp` and `eyeForward`: `nose 0.00, +x 0.00, +z -1.00` and `nose 1.00`). On the pad a pod's person is therefore on their back looking up the rocket, with a sideways horizon through the windows until the craft pitches over: a consequence of the seat transforms, not a choice.

**Seats are inside their rooms.** 58 of 58 seat transforms (the 62 less the deprecated pods' four) lie inside the bounding box of their room's shell with 0.1 m of margin. This was 49 of 58 before the camera correction of `02` section 8.9.1 (a camera object's close marker had been swallowed, so what hung after it hung from it); with it, the second and third seat of the three-person pod are where a triangle of seats is, and a two-seat cockpit's are in the cockpit, not 2,400 m away.

## 5. The person in the seat

The in-cockpit prefab (`kerbalMale`, `kerbalFemale`, `30` section 7) has a node called `IVA EyeTransform` at (0, 0.602, 0.154) of the figure's root, beside `kerbalCam` (the portrait camera): **the eye**. The first-person camera sits there, shifted by the seat's `kerbalEyeOffset`, looking along the figure's +z with +y up. The figure's head is not drawn for its own viewer (the head's meshes and the rigid ones hung from the head bones, `model01/head02`); the helmet is not drawn in a room (`allowCrewHelmet` is `false` on all 83 seats; the head is shown for every other person).

## 6. What the product draws, and the choices in it

`data/Interior` reads the config (`InternalSpaceCatalogue.Load(gameData)`: the `Spaces` and `Props` folders only, when a person first goes to first person, about 40 ms), `godot/Scripts/Iva/InteriorNodes` builds the room with the model builder the parts use, `IvaView` is the camera. Choices, `[H]`:
- **One world.** The room is a node under the part's holder, so its windows look out on the real craft, ground and sky; the part's own model is hidden while it is looked out of. The original draws the room in a layer of its own with masks; the overlay and depth-mask models are not built here.
- **Lighting.** The room's own lamps (the lights in the `.mu`) are switched on; the sun still lights it through the windows. The original's internal lighting is not reproduced.
- **Props.** Plan 787 moves the gauges from the vessel's state (a prop's `MODULE` names the node: `InternalNavBall` `navBallName`, `InternalVSI`/`InternalRadarAltitude` `indicatorName` with their `increments` angle/reading table, `InternalAltimeterThreeHands` `hand100Name`/`hand1000Name`/`hand10000Name`, `InternalCompass`, `InternalAtmosphereDepth` `min`/`max`, `InternalLeverThrottle` (node `throttleLever`), `InternalIndicatorPanel` `indicators` with `name`, `value`, `colorOn`, `colorOff`); the mappings and smoothing are our own design. A prop's face is its model's +y. No switch throws, no screen shows: the switch props (`switch`, `pullSwitch`, `standingSwitch`, `switchGuard`, `switchWithGuards`, `directionalKnob`) and the monitor (`MonitorDockingMode`) carry `MODULE { name = internalGeneric }` with no keys, the switch models have no animation clip, and the monitor's picture is its own texture, so the original gives them nothing to do `[P]` (plan 1536). **The navball prop** (`NavBall`, `NavBallNoBase`, `IVANavBall`) names its ball (`navBallName = NavSphere`) and twelve marker nodes; each is a quad 0.0487 from the ball's centre along its own +y and all twelve share one node rotation, so at rest they stack on the ball (one of them, `NavWaypointVector`, has a material with no texture and drew a white square). Plan 1536 hides them and draws the flight ball's nine symbols where the flight navball puts them (`IvaNavballRules`), and draws the ball with the flight ball's own shader (plan 1527) when that is the player's setting.
- **Camera:** the C key steps external, first person in each occupied seat, external; the right button (or the left) turns the head within 150 degrees to the sides and 80 degrees up and down at 0.12 degrees a pixel; the wheel zooms between a 25 and an 80 degree field of view (default 60). The original's limits are not in any data file read here.
- **Window cameras** (`InternalCameraSwitch`, plan 683): the collider node's shape is a collision mesh or a primitive collider chunk (tags 26 to 28, `02` section 8.9), picked with a ray from the mouse. A double-click on it moves the camera to the camera node (at the node, looking along its +z with +y up, as a person's eye node does; field of view 60); a double-click elsewhere or the camera key returns to the seat's eye. That the original behaves this way is owner-level knowledge, `[P]`; the hover highlight and the 0.35 s eased move are additions. Measured (`-harness iva-windows`): Mk1 pod 1 window, Mk1-3 pod 5, Mk1 cockpit 9, all usable, every collider hit by a ray at its centre, the camera on the node's pose to under 1e-5 m.

## 7. Coverage over every crewed part (harness `iva-spaces`, install-backed)

Built on their own with a figure in each seat (the first only in a 16-seat cabin) and a picture from the first seat's eye (`eyeInsideRoom` is true in all 23):

**24 crewed parts; 23 have a room, 23 of 23 built; 62 of 62 seats found; 824 of 824 props placed; 23 of 23 eyes inside their room.**

| Space | Part | Seats | Props | Meshes | Lights |
|---|---|---|---|---|---|
| `KV1_IVA` | `kv1Pod` | 1 of 1 | 27 of 27 | 82 | 3 |
| `KV2_IVA` | `kv2Pod` | 2 of 2 | 37 of 37 | 100 | 4 |
| `KV3_IVA` | `kv3Pod` | 3 of 3 | 24 of 24 | 95 | 3 |
| `MEM_IVA` | `MEMLander` | 2 of 2 | 113 of 113 | 207 | 5 |
| `MK2POD_IVA` | `Mk2Pod` | 2 of 2 | 97 of 97 | 189 | 4 |
| `MK2_CrewCab_Int` | `mk2CrewCabin` | 4 of 4 | 0 of 0 | 10 | 2 |
| `MK3_Cockpit_Int` | `mk3Cockpit_Shuttle` | 4 of 4 | 94 of 94 | 247 | 2 |
| `MK3_CrewCab_Int` | `mk3CrewCabin` | 16 of 16 | 0 of 0 | 26 | 4 |
| `Mk1-3` | `mk1-3pod` | 3 of 3 | 51 of 51 | 127 | 4 |
| `Mobile_Processing_Lab_Int` | `Large_Crewed_Lab` | 2 of 2 | 4 of 4 | 30 | 2 |
| `PodCockpit` | `Mark1-2Pod` | 3 of 3 | 41 of 41 | 230 | 3 |
| `crewCabinInternals` | `crewCabin` | 4 of 4 | 0 of 0 | 43 | 1 |
| `cupolaInternal` | `cupola` | 1 of 1 | 23 of 23 | 79 | 5 |
| `landerCabinInternals` | `mk2LanderCabin` | 2 of 2 | 11 of 11 | 76 | 2 |
| `landerCabinSmallInternal` | `landerCabinSmall` | 1 of 1 | 19 of 19 | 73 | 2 |
| `mk1CabinInternal` | `MK1CrewCabin` | 2 of 2 | 4 of 4 | 5 | 3 |
| `mk1CockpitInternal` | `Mark1Cockpit` | 1 of 1 | 40 of 40 | 142 | 2 |
| `mk1InlineInternal` | `Mark2Cockpit` | 1 of 1 | 23 of 23 | 69 | 2 |
| `mk1PodCockpit` | `mk1pod` | 1 of 1 | 18 of 18 | 90 | 3 |
| `mk1pod_IVA` | `mk1pod_v2` | 1 of 1 | 100 of 100 | 183 | 4 |
| `mk2CockpitStandardInternals` | `mk2Cockpit_Standard` | 2 of 2 | 46 of 46 | 133 | 2 |
| `mk2InlineInternal` | `mk2Cockpit_Inline` | 2 of 2 | 23 of 23 | 119 | 2 |
| `mk2LanderCanInternal` | `mk2LanderCabin_v2` | 2 of 2 | 29 of 29 | 89 | 4 |

## 8. Cost (harness `iva`, normal quality, a machine shared with other runs)

Nothing of a room exists until the camera key is pressed, and everything built is freed when the view steps back out (the vessel's node count is 371, 568 and 822 before and after for the three crafts). Entering a part's room builds its interior (66 to 117 ms the first time, the textures included; 18 ms for the same room again) and the viewer's figure (about 15 ms); the other figures of the part are built one a frame. In the seat the update (the figures' clips at 20 Hz, the pose, the camera) is **0.3 ms with one person and 0.9 to 1.2 ms with three**; the frame went from 16.8 ms to 18.2 ms (one person, Mk1 Command Pod), 16.7 to 18.4 (Mk1 Cockpit) and 17.0 to 18.8 (three, Mk1-3 Pod) on a machine that was running other work.

## 9. Not done

- The original's lighting and its overlay frame (the instruments, the window cameras and the navball's markers are done; the switches and the monitor have nothing to do in the original, section 6).
- Other parts' rooms seen from a room, and the room of a craft that is not the controlled one.
- Plan 1454: the room's materials now carry their normal map (`ModelBuilder.UseNormalMaps`, DXT5nm unpacked; 30 materials over the 23 rooms), and a person whose save says `suit = Slim` `[H]` sits as the slim in-cockpit rig (`slimSuitIVAMale`, `slimSuitIVAFemale`). Plan 1469: the same suit now picks the walking figure (`kerbalEVA_SlimSuitMale/Female`) and the crew tiles' portrait rig; there is no suit choice in the UI. The overlay frame is left out by decision (section 6).
