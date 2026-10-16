# 299-editor-plane-pose.md — A plane loaded into the hangar stands level

**Status:** DONE (2026-10-16). Done in the Godot head and the shared rule (2026-10-16); the Unity head takes the fix through the shared loader and writer and was not run (the Unity MCP bridge was down). The second half of the report, the nose gear vanishing after a rotation, was not reproduced.
**Branch:** `299-editor-plane-pose`
**Fixes:** known-bugs "Vessel editor: a loaded plane sits nose-down" (the load orientation; the vanishing gear is narrowed there).

## Goal

A craft file loaded into the spaceplane hangar is drawn the way it stands in the file: the stock `Aeris 4A` level, nose forward, gear down. A plane built in the hangar is
saved in the same frame, so launching it on the runway does not stand it on its tail.

## Problem

Measured in the Godot head (`editor-plane`, new): the stock `Aeris 4A` loaded into the hangar has its nose 5.47 m up from the floor and its tail 13.63 m, a pitch of
**-90.0 degrees** along the fuselage (root pod to the aft end of its bottom-node chain). Rotating it, or orbiting the camera, left all three gear drawn and in view in the Godot
head (13 of 13 meshes of each gear part visible, bounds inside the frustum after a 20 degree roll, a 20 degree pitch and a 70 degree orbit), so that symptom is not the gear
being culled here.

Cause, in the numbers a file stores. The `Aeris 4A` root pod stores `rot = (0.7071, 0, 0, 0.7071)` (+90 degrees about X): the pod's +Y is the file's +Z, so the nose is +Z, the gear
sits at lower Y than the pod, and the file is level in its own frame. Both heads draw a hangar craft through a presentation root that is **+90 degrees about X** (`EditorFrames.Root`,
the Unity `PresentationRoot`), which exists so a stack built along +Y lies along the floor. The loader put the file's poses straight into the draft, so the plane was drawn
through the root a second time: file +Z (nose) carried by +90 about X lands on -Y. The same missing conversion sat on the write side: a stack built in the hangar was written in the
pre-root frame (standing along Y), which launches on the runway as a rocket on its tail.

The interior anchor rule (`EditorInteriorLayout`, build volume centre as the origin height) only sets the height; it is not part of the pitch.

## Solution

One shared rule, `sim/Craft/EditorFacilityFrame`: the hangar's root rotation (`SphRoot`) and `FileToDraft` / `DraftToFile` (identity in the assembly building; in the hangar
`draft = root^-1 * file` and back). `EditorAssemblyDraftCraftLoader` converts every pose it reads, `EditorAssemblyDraftCraftWriter` every pose it writes (part `pos`/`rot`, the
header `rot`, the `size` box). Both heads draw `root * draft`, so the picture is the file. The Godot `EditorFrames` takes its root from the shared constant; the Unity root
(`Quaternion.Euler(90, 0, 0)`) is the same rotation and needs no change. Part-local data (linked-mesh anchors, node positions) is untouched.

## Outcome

- `editor-plane` (Godot, install `Kerbal Space Program`, temp saves): load pitch **-90.0 -> 0.0 degrees** (nose and tail both 11.01 m up after the fix; 5.47 / 13.63 m before).
  After a 20 degree roll about the plane's Z and a 20 degree pitch about X the three gear parts stay drawn (13 of 13 meshes, inside the frustum), as they did before.
- Tests (`EditorFacilityFrame299Tests`, 3): frame conversion round trip and the assembly building untouched; a stack built in the hangar writes lying forward (pod rot = the root,
  tank 1+ m aft at the same height) and loads back equal; the stock `Aeris 4A` loads with `root * draft` equal to the file's own positions, pitch under 10 degrees, the cockpit
  rotation the file's, and the written file's positions within 1e-4 m. All three fail with the loader conversion removed.
- One existing test changed on purpose: `EditorAssemblyDraftCraftLoaderTests.Same_layout_in_either_facility_produces_identical_geometry` (plan 038c) required the hangar's
  file to equal the assembly building's, which is the defect; it now requires the hangar's `pos`/`rot` to be the assembly building's turned by the root and everything else equal.
- Godot scenarios, install `Kerbal Space Program`, temp saves: `editor` pass, `editor-staging` pass, `launch` (Aeris 4A from the SPH, `-site runway`, 30 s) exit 0, `editor-plane` pass.
  `editor-gizmo` (needs `--resolution 1600x900`) fails one check: `Sph: the floor height must be the Unity editor's 0.08, got 0.100`, the interior's floor from the install's
  object tree. It fails the same with this plan's changes stashed in the same worktree and passes in a second worktree of `origin/main` (0.081), so it is not from this change; unexplained.
- Not reproduced, so not fixed: the nose gear vanishing after a rotation in the **Unity** SPH (the owner's report). Unity was not run. Candidates left in known-bugs.
- Seen, not changed: the loaded plane hangs at the build volume's centre height (the Aeris gear 9.3 m over the floor), the plan 276 anchor rule shared with Unity.

- A second existing test changed on purpose, found by the merged-tree run: `EditorComOffset303Tests.Editor_centre_of_mass_equals_flight_centre_of_mass` compared the hangar draft's centre of mass with the flight's (file frame) directly; it now turns the draft's by the hangar root first (5.30 m apart before, within 1e-3 after).
- Compatibility: SPH `.craft` files saved by either head before this plan were written in the old frame (a stack standing along Y); they now load rotated 90 degrees. VAB files (the assembly building's frame is the identity) and stock files (the stock `Aeris 4A` is read by `The_stock_Aeris_4A_loads_level_in_the_hangar`) are unaffected. Re-save or rebuild such planes.

See `299-editor-plane-pose-task.md` for the checks run.
