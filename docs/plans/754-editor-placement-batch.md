# 754-editor-placement-batch.md — five editor placement bugs the owner reported on 2026-10-29

**Status:** done, not merged (owner approved the plan stage; the owner tests first).
**Branch:** `754-editor-placement-batch`
**Fixes:** the five `docs/plans/known-bugs.md` entries (deleted there) "Editor: attach nodes behind parts are shown and win over the surface under the cursor", "Editor: a held part moves on a fixed plane that can run through the camera", "Editor: free placement (angle snap off) on a tank's side will not give a good angle", "Editor: the LT-1 landing strut surface-mounts with its plate tilted outward", "Editor: surface mounts on a tank's end still follow the drawn curve (FL-TX900 and possibly others)".

## Goal

Placing a part in the vessel editor behaves as in the original: nodes you cannot see are not offered, the held part moves across the screen at the craft's depth whatever way the camera turns, a part on a tank lies flat on the tank's collision mesh and faces straight out of its side with the angle snap on or off, and the LT-1 lies on a tank with its plate flush. All five share the placement code (`EditorPlacementController`, `EditorSurfaceAttach`, `EditorPlacement`), so they are one branch. Defaults follow the original's behaviour; where the original's own numbers could be read (a stock craft) the result is compared with them.

## 1. Nodes behind parts (`EditorPlacementController`, `EditorPlacement.FindStackCandidate`)

**Cause.** The stack snap judged every free node of every connected part on screen only (plan 353), and the markers listed every free node. A node hidden behind another part was shown and won over the surface the cursor was on.

**Fix.** `NodeVisible`: the view ray from the camera to a free node is cast against the placed, connected parts' drawn meshes except the node's own part (its end-face nodes are on the far side of its own body from some views); a hit more than 5 cm in front of the node hides it. Kept per camera pose and scene state (`RayEpoch`). `FindStackCandidate` takes an optional visibility function and skips a hidden node; the markers are only drawn for visible nodes; and `SurfaceNearerThanNode`: when the cursor is over another part whose surface is nearer the camera than the node's, the surface mount beats the node (only if the held part can surface-mount).

## 2. The held part's plane (`EditorPlacementController.FreeHoverPosition`)

**Cause.** A part held free slid on a fixed plane (the build axis and the hangar's vertical, `EditorFrames.PlaneNormal`) through the centre of the placed parts. Turned along the plane, the camera sat in it: the part ended at the camera or jumped.

**Fix.** The plane faces the camera and passes through the root part's centre (the centre of the placed parts when there is no root), so the part follows the pointer at the craft's depth. One code path, both buildings.

## 3. Free placement on a tank's side (`EditorSurfaceAttach.Resolve`)

**Cause.** Plan 655 squared a hit normal to the radial direction with no angle limit in the snap branch only. Free, the mesh's facet normal (up to half a facet off the radial direction: 15 degrees on a 12-sided tank) was only corrected within 12 degrees, so beyond it the part leaned by the facet error ("with angle snap on it sits right").

**Fix.** On a round hull (the same `IsOnRoundHull` gate) the normal is squared to the radial direction with no limit in the free branch too, keeping the slope along the axis; the point stays where the cursor is. Wings and other flat faces are not round hulls and are untouched.

## 4. The LT-1 (and LT-2) plate (`data/Parts/PartInitRotation`, `AttachmentNode.ParseAll`)

**Cause (measured).** The LT-1's drawn mounting plate has its normal at (0, -0.3757, 0.9268) in the part's frame; its `node_attach` direction is (0, +0.3757, 0.9268), Y the other way. The ghost aligns the node direction with the surface normal, so the plate lay 44.1 degrees off the surface ("tilted outward"). Only two stock parts carry an `initRotation` (the LT-1 and the LT-2, `landingLeg1-2`); the LT-05 has none and its node direction is its plate normal.

**Evidence for the fix.** The stock Munsplorer craft (`PT Series Munsplorer`, a `landingLeg1` on a tank 45 degrees round it) holds the rotation the original gave the leg. That rotation takes the drawn plate normal onto the tank's outward normal to 1e-5, and the plate normal equals the inverse of `initRotation` applied to -X exactly (the LT-1: (0, -0.3757, 0.9268); the LT-2: (0, -0.5736, 0.8192), also checked against the Two-Stage Lander's LT-2). So the original's orientation lays the plate flat.

**Fix.** For a part with an `initRotation`, the surface node's direction is that plate normal (`PartInitRotation.TryPlateDirection`); every consumer of the node list (the ghost, the symmetry copies) gets it. Other parts keep `node_attach`.

## 5. Mounts on a tank's end (`EditorPlacementController.EvaluateSurface`, `EditorPartModels.IsTank`)

**Cause.** Plan 593 took the collision-mesh hit only when it lay at or beyond the drawn hit along the ray, within 0.12 m, facing within 53 degrees. A tank's drawn dome stands over its flat collider at the middle of the end and falls under it toward the rim, so near the rim the collider is the first thing the ray meets: the rule threw it away and the part followed the drawn curve (FL-TX900: the rim). Plan 628 restricted colliders to propellant tanks by resource name, which left out the ore tanks (`LargeTank`, `SmallTank`, `RadialOreTank`): their dome was followed everywhere.

**Fix.** Colliders are only looked at for tanks (plan 628), so the guards against a wing's inset hull, a closed hull over an open bay and a pod's cone cannot apply: a tank's collider hit is what the part lies on wherever it stands along the ray; one guard stays, the collider hit must lie within 0.5 m of the drawn hit (a malformed mesh). Ore joins the resource names and the jettison valve the module names of `IsTank`.

## Outcome

Harness: `-harness editor-fixes -p754 nodes|plane|free|leg|ends|plates` (`Editor/EditorCheck.Placement754.cs`; `-p754-parts a,b`, `-p754-skip/-take` for the ends and plates sweeps), install `<install>`, `PERIAPSIS_QUALITY=0`.

| Item | Before | After |
|---|---|---|
| 1 nodes: a tall tank on the root's side hides the root's top and bottom nodes; the cursor on the tall tank over each | the part snaps to the hidden node (both cases); 4 of 4 free nodes marked | the part lies on the tall tank's surface; 2 of 4 marked; the tall tank's own visible top node still snaps |
| 2 plane: depth of the held part minus the root's depth, camera az 0/45/80/90/100/180 degrees, both buildings | -9.0 (at the camera), +5.04, +0.45, -0.17, -0.71, -9.0 m; the screen position NaN where the plane was behind the camera | 0.0000 at all 12; under the cursor to 3e-14 px |
| 3 free normal: faceted hull, facet 15 degrees off, five azimuths (`FreeNormal754Tests`) | 15 degrees off the radial direction (5 of 5 fail) | 0 (1e-9); harness `free` (14 tanks, angle snap on and off, three azimuths, a battery): 54 cylinder-side hits, worst normal 0.000 degrees off radial |
| 4 LT-1 plate against the surface normal, snap on and off, three azimuths | 44.1 degrees (LT-05: 0.2) | 0.0 (LT-05: 0.2); LT-2 0.0; the LT-1's default rotation on a tank 45 degrees round it equals the stock Munsplorer's leg to 0.0 degrees |
| 5 end mounts (14 tanks, both ends, 3 radii up to 0.92 of the rim, angle snap off) on the collision mesh (< 5 mm, normals dot > 0.999) | 50 of 66 on tanks the rule calls a tank; 0 of 17 on the ore tanks | 82 of 83; 17 of 17 on the ore tanks |

Item 5's one miss is `fuelTank_long`'s cap at 0.7 of the radius from one camera angle (the drawn hit is 1.2 m from the collider's: the ray meets the cap's lip). Not done: the foil tanks (`externalTankRound`, `externalTankCapsule`) have only primitive colliders (sphere, capsule), which the editor does not build, so they keep the drawn (round) mesh; the Size3 tanks' recessed top is mounted at the collider's flat top, as the original does. Regression runs (branch against `origin/main`, same install): `editor-fixes` fails the same 9 checks on both (the wing face sweep's worst normal dot 0.481, the mirror height flips of plan 585, the twin's sensor on a wing); `editor-stack` the same 3 fairing heights; `editor`, `editor-attach`, `editor-symmetry`, `editor-tools`, `editor-variants` pass; `editor-gizmo` fails only its room and 1600 x 900 view checks (the harness window is 1152 x 648). `editor-nodes` needed its marker count to leave out nodes hidden behind another part (it counted every free node; `NodeHidden754`, an independent ray), and passes. Screenshots: `<scratchpad>/p754/a-nodes/editor-nodes-754.png`, `a-plane/editor-plane-754-*.png`, `a-leg2/editor-leg-754-landingLeg1.png`.

## File changes

| File | Change |
|---|---|
| `sim/Craft/EditorSurfaceAttach.cs` | free round-hull normal squared to radial (3) |
| `sim/Craft/EditorPlacement.cs` | `FindStackCandidate` visibility function (1) |
| `data/Parts/PartInitRotation.cs` (new), `data/Parts/AttachmentNode.cs` | plate direction of a part with an `initRotation` (4) |
| `godot/Scripts/Editor/EditorPlacementController.cs` | node visibility, surface-beats-farther-node, camera-facing plane, collider rule (1, 2, 5) |
| `godot/Scripts/Editor/EditorPartModels.cs` | `IsTank` takes ore tanks (5) |
| `godot/Scripts/Editor/EditorCheck.Placement754.cs` (new), `EditorCheck.cs`, `EditorCheck.Fixes.cs`, `EditorCheck.Nodes.cs`, `EditorFrames.cs` (a comment) | the measurements above; the older marker count leaves out hidden nodes |
| `tests/Periapsis.Sim.Tests/FreeNormal754Tests.cs`, `NodeVisibility754Tests.cs`, `tests/Periapsis.Data.Tests/PartInitRotation754Tests.cs` (new) | unit checks |
| `godot/README.md`, `docs/00-project-plan.md`, `docs/plans/known-bugs.md` | notes; the five entries deleted |
