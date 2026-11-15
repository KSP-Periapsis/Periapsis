# Plan 1703: solar shade rays start from where a deployed panel is

**Fixes:** owner bug, in orbit: four OX-4L 1x6 panels round a stack, an RA-2 relay dish under and beside them on the side away from the sun. The marked panel is fully lit
(no shadow visible) but its window reads "Sun: 22% (shaded by RA-2 Relay Antenna), 0.36 EC/s": 2 of 9 rays clear. Plan 1695 (`397fc2a2`) was still wrong in the owner's game.

## Problem

The shade of a deployable panel is cast from its sun-catching surface (plan 1695, `SunCatcherSurface`). That surface was read from the model file's **stored** pose. For the stock
1x6 (`solarPanels4`) the stored pose is the folded panel: its nine samples sit against the tank (model x -0.09 m, the surface's centre). A deployed panel is drawn from its deploy
clip at the clip's end (`ClipTargets.ClipTime`, the head's `DeployNodes`), and the sun-catching surface is then out from the mount, at model x -1.03 m (the centre moved 0.94 m).
The rays therefore started where the folded panel is, beside the tank and the dish, and a part standing there took most of them.

Measured on the install (`SolarPanelShadeInstallTests`), the owner-like layout (tank, four panels turned like the mirror placement, the dish at (1.0, 0.5, 0) beside the folded
surface and under deployed panel 0, sun (1, 1, 0) in the craft's frame): panel 0 reads **0.67, blocked by the dish** from the stored pose and **1.00** from the deployed pose.

Ruled out first (each measured, not assumed): the sun vector's sign (rays go toward the sun; the body-frame sun matches the tracking that turns the panels), the tracking angle's sign
(the samples turn with the same quaternion as the panel normal), the hull and box frames (at rest the samples lie inside the 1x6's hull), the box-only fallback (no dish block), the
mirror flip of a copy (no change for the panel beside it), and aligned tracking over the sphere (one ray in 400 directions from the dish).

## Design

- **Deployed node poses** (`sim/Presentation/DeployedSurfacePose.cs`). The part's deploy clip is sampled at its duration (`ClipPose.SampleAll`, the stored TRS of every node as the
  rest, so components the clip does not drive keep the stored value), keyed by node path from the model root, with the clip owner's path as the prefix.
- **Surface** (`data/Parts/SunCatcherSurface.cs`). `Resolve` and `WithSurfaces` take an optional `Func<PartDefinition, ModelExtract, NodePose>` (data cannot reference sim). The gather
  and the transform are path-aware: a node's pose is the deployed one when it has one, else the stored one. The session passes `DeployedSurfacePose.Of` at load.
- **Tracking** is unchanged: the turn about the pivot is applied to the deployed samples, as the head applies the sun tracking on top of the clip pose (`DeployNodes`, only when extended).
- **Harness** (`godot/Scripts/Harness/Flight/ShadeRayCheck.cs`, scenario `solar-shade`, `-site orbit`, `-craft tools/shade/four-1x6-ra2.craft` or `four-1x6-ra2-cover.craft`).
  The craft is turned so the sun lies in three directions of the craft's frame, one after another; the panels are extended at the start and track for 12 s before each reading.
  Each reading compares the session's share (the one the power uses) with the share its own rays give (`SolarPanelShade.DebugRays`, the same origins and slab test); the
  overlay draws each ray green when clear, red when a part stops it, with a yellow cross on the part. Nothing draws it outside this scenario. The JSON is `harness-solar-shade.json`,
  the pictures `shade-<case>.png`.

## Outcome

- The deployed 1x6 surface moves 0.94 m from its stored pose (`Plan1703_the_deployed_1x6_surface_lies_out_from_its_stored_pose`).
- The owner-like layout: stored pose 0.67 (by the dish), deployed 1.00; a panel turned toward the sun reads 1.00 for the three sun directions
  (`Plan1703_four_deployed_1x6_panels_round_a_tank_are_all_lit_past_an_RA2_dish_on_the_side_away_from_the_sun`; a panel facing away from the sun is not asked, its inner face may look at the tank).
- A single panel with the sun from twelve directions: a part behind it never shades it, a part between it and the sun always does (`Plan1703_a_part_behind_a_panel_never_shades_it_...`).
- Harness, `-site orbit`, normal quality, sun set by turning the craft: base craft, twelve readings (3 directions x 4 panels) all 1.00, no failures (`/tmp` pictures:
  `shade-upper-right.png`, `shade-overhead.png`, `shade-far-side.png`, written to the run's `-out` folder). Cover craft (a tank set between panel 0 and the upper-right sun): panel 0 reads
  0.78 and 0.44, blocked by `fuelTank_7`; the rays drawn red over the tank, the other panels green.
- Plan 1695's nine-ray unit tests still pass (19 shade tests in all).

Not verified: the owner's exact craft (the RA-2's place and the stack are not known, so the 7 of 9 was not reproduced in a craft; the mechanism was, in the install test); the
panel's own drawn shape in its deployed pose, which still blocks other parts from the folded pose (`docs/plans/known-bugs.md`, open); the frame cost of sampling the clip once per
part at load (not timed in a flight).
