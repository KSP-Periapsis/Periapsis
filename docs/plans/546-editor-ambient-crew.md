# Plan 546: the ambient crew and the vehicles of the two vessel-editor buildings

Owner request, 2026-10-23: the original's hangar and assembly building have small figures walking about and working, and (at the top level) trucks driving past the doors and an elevator carrying one up. The research is `docs/observations/OBS-2026-10-23-editor-ambient-crew-and-vehicles.md` with its two CSVs and the `assetprobe ambientcrew` and `clipkeys` modes. This plan builds what the data holds and designs what it does not. The owner pre-approved the plan and its implementation (the plan and task docs were written alongside the work, not before it: the data layer, the walker and the head were small enough that the plan followed the first measurements).

## What the data says (OBS-2026-10-23)

- The interiors are six scenes (`level12`-`14` the hangar, `level15`-`17` the assembly building, one per facility level), the figures objects under `SPHCrew`/`VABCrew`: 41 in a hangar, 40 in an assembly building, in three groups (8 ground crew, 28 or 27 mechanics, 5 scientists), nine kinds with a fixed clip list each, the full-size crew skeleton at scale 1.
- Each figure has a script: a float (0.7 on every mechanic and scientist, 0 on the ground crew), a count and that many waypoint pointers; 35 waypoints a scene in four families. Walk and run clips play in place, so the travel, the clip choice and the pauses are runtime behaviour that is not in the data.
- Vehicles exist only at the top level: trucks on baked 30 s loops, and in the assembly building a 62 s loop with a truck riding two elevator platforms to 64 m. No sound anywhere.

## Diagnosis of what already existed

The room was built from the scene with the crew subtrees left out (`EditorInteriorCatalogue.ExcludedNames`), and the extraction did not read the scene's `Animation` components, so no truck or elevator moved. The editor always built the first level's room. `FacilityAnimator` (plan 398, the flag poles) already plays a legacy clip on a built subtree; `CrewFigureActor` (plan 348) already builds a crew skeleton with CPU-skinned meshes and plays its clips through `FigureAnimator`.

## Change

**Data (`data/Scene/EditorAmbientCrew.cs`).** `EditorAmbientCrewReader.Read(dataDirectory, facility, tier)` reads the six scenes' crew: the crew root's chain of transforms up to the interior's root, the waypoints, and per figure its placement (the group's transform composed in), heading and script (size checked exactly: 12 + 12 n bytes, every pointer a waypoint). One prototype per kind is extracted whole (meshes, skin, materials, clips) through the facility extractor; every figure of the kind is a copy, and its object tree (names and active flags, the tool nodes) is compared with the prototype's. `EditorInteriorCatalogue.ExtractInterior` now reads the scene's `Animation` components, so the truck loops and the elevator play; the extractor parses a clip once per extractor.

**Sim (`sim/Presentation/AmbientWalker.cs`).** The behaviour, pure and deterministic (`[H]`, below): `AmbientClipSet` sorts a kind's clips by name, `AmbientWalker` is the wander over the route.

**Godot head.** `EditorAmbientFigures` (a node under the interior's root object, so it takes the room's transform, the mirror and the shift) reads on a worker thread from the moment the room starts (the scene, the textures decoded), builds the figures a few a frame after the room is ready, and drives them: `CrewFigureActor` with its clip table off and its own process off, `ForceClip` for the walker's request, one pose-and-skin `Tick` per figure that is due. `CrewFigureLibrary.PrepareTextures` and `BuildFromModel` serve a model that is not a player-file prefab. `EditorInterior` takes a tier; `VesselEditor` builds the building's own level in a leveled (career) game and the first level elsewhere (the room this head has always built), `PERIAPSIS_EDITOR_TIER=1..3` overrides both; `PERIAPSIS_EDITOR_AMBIENT=off` leaves the figures out (the baseline of the cost measurement).

## `[H]` behaviour choices (the data stops at the script's two fields)

Documented in `AmbientWalker`. A figure first stands where the scene puts it (an activity for a time that differs per figure), takes that to be the listed waypoint nearest to it, then goes to the next waypoint of its list and so on round and round (the list is read as a route, not a set). At a waypoint it does one activity: a job (half the time, when the kind has one: start clip once, middle clip looping 6 to 14 s, end clip once; or a single working clip looping) or an idle (the idle, read or wave clips looping 3 to 8 s). It turns on the spot to face the next waypoint (the rest clip, 2.5 rad/s) and walks the straight line at the script's first value read as a speed in m/s (0.7). A waypoint's own height is ignored. A figure with no route (two scientists, the eight ground crew) never leaves its place and goes from activity to activity. The run clips are not used. Clip roles are read off the stored names (`wkC_forward01`, `wkC_casual` and `wkC_lugDrill_right_forward01` walk; `idle*`, `anim*`, `notes*`, `reading*` idle; `_start`/`_mid`/`_end` triples and any other clip are jobs).

## Performance

A figure's pose and CPU skin are the cost. Only figures in the camera's view (six frustum planes, a 2 m margin) and within 150 m are drawn and posed, at a rate that falls with distance (30, 20, 10, 5 Hz at 15, 40, 80 m), the poses of one frame stop at 2.5 ms (the most overdue first, at least one), a figure out of view is hidden and not posed while its walker keeps walking, and the figures cast no shadows. Measure with `PERIAPSIS_FRAME_PROF=1` in `-harness editor-ambient` (vsync off, a view framing the busiest cluster, 120 frames), against `PERIAPSIS_EDITOR_AMBIENT=off` in the same view.

A trap found by that measurement and kept in a comment: a node that overrides `_Process` has it switched on when it becomes ready, so `SetProcess(false)` before `AddChild` is undone. Each of the 41 figures (and its skin node) then ran its full pose and skin every frame: 40 ms a frame. Switched off after `AddChild`, the same room costs about 1 to 3 ms more than with no figures.

## Verification

- `EditorAmbientCrewTests` (corpus): all 243 figures and 210 waypoints of the six scenes are found at the room-frame position and heading the observation's CSVs hold (0.01 m, 0.5 degrees), with each figure's script value and waypoint list; zero malformed scripts, zero prototype mismatches, nine kinds, 35 waypoints in 20/8/1/6.
- `AmbientWalkerTests` (7): clip sorting, visits in order at the stated speed, nearest start, no route stands still, determinism, a job's three clips in order.
- `-harness editor-ambient` (new, `EditorCheck.Ambient.cs`): per building and level, the counts against the record; the figures walk (routed ones move, the others stand, all inside the box of their waypoints); a posed figure plays the clip its walker asked for and no clip is missing from its kind; a view up at the ceiling draws and poses none; at the top level the truck loops play (30 s and 62 s, looping; the assembly building's loop drives four nodes with two curves unbound, the truck of the record that is not in the scene; the elevator truck rises 57.6 m, the record's 64 m at the interior's 0.9 scale); the frame cost; a picture of the busiest cluster.

## Outcome

Counts, `-harness editor-ambient`, six scenes: 40 figures in each assembly building (8 ground crew, 27 mechanics, 5 scientists; `MechanicLugWrench` 3), 41 in each hangar (28 mechanics; `MechanicLugWrench` 4), nine kinds, 35 waypoints, 30 and 31 figures with a route, 0 malformed scripts, 0 prototype mismatches. Every routed figure moved more than 2 m in 6.4 s of run time at forty times the clock (30 of 30 and 31 of 31; the most 52.9 m), none of the unrouted ones moved. Figures are built in 1.0 to 2.7 s after the room is ready (a worker reads the scene in about 2 s while the room builds).

Frame cost (laptop, Low, vsync off, 120 frames in the crowd view; `PERIAPSIS_EDITOR_AMBIENT=off` against on, the same camera): wall mean 2.89 / 1.97 / 2.19 / 1.96 / 2.23 / 2.44 ms without the figures and 4.83 / 4.13 / 4.05 / 2.98 / 2.41 / 4.55 ms with them (assembly building levels 1 to 3, hangar levels 1 to 3), the figures' own scope `ed.ambient` 0.3 to 1.7 ms; 9 to 15 figures in view, 0 to 4 posed a frame; 100 to 140 more draw calls. A view up at the ceiling: 0 figures drawn, 0 posed.

Vehicles: the hangar's loop (`model_sph_interior_props_anim`, 30 s) drives its trucks and the spotlight; the assembly building's two (`props2` 30 s, `props1` 62 s) drive three trucks and the elevator truck and two platforms; the records' tier-3-only rule holds (no prop animation at levels 1 and 2). A truck moves 160 to 180 m in 11 s of its loop.

Pictures (normal quality, `editor-ambient-*.png` from `-harness editor-ambient`): `PERIAPSIS_AMBIENT_TIERS=1` for the first level of both buildings (the room this head builds outside a career) and `=3` for the top level (vehicles, the hangar's trucks seen through the door).

**A correction to the observation.** Its `level17` rows left out the rotation of the interior node the crew root hangs from (+90 degrees about the up axis, `VAB_interior_modern`; the other five scenes have none): that is why it found that scene's layout "rotated -90 degrees" from `level15`'s. In the hierarchy the crew turns with the room it stands in, and composed with it the two scenes' figures stand where the first level's do (`EditorAmbientCrewTests` applies that quarter turn to the CSV rows of `level17`). The observation's text is corrected in place.

## Not done

- Which tool node belongs to which figure is still `[P]` (the prototype's active nodes are used; 0 mismatches against its copies says the copies agree, not that the tool is the kind's own).
- The `Rigidbody` of each figure is not read (not needed by this design).
- No sound (none attached in the data).
- The walk is a straight line between waypoints with no obstacle test: the waypoints' authors chose them.
- The tier-3 trucks seen through the doors are drawn where the clip puts them; whether they drive outside the building (OBS section 4.1, `[H]`) is what the pictures show, not asserted.
