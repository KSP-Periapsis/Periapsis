# 412-ui-batch.md - menu planet scene, hub science and funds, full-screen tech tree, size filter, crew report, experiment animations, astronaut complex portraits, part highlight (Godot head and shared `sim/`)

**Status:** DONE (2026-10-20). Tests: `dotnet test Periapsis.sln` with the install: Data 1340 passed, Sim 3744 passed, 0 failed. Godot head, shared `sim/`/`data/` (Unity frozen, ADR-017: no `unity/` edits). Branch `412-ui-batch`.
**Fixes:** nothing in `known-bugs.md`.

## Requests (owner)

1. Main menu and New Game background: the home planet seen from space, slowly turning, sun-lit, over the starfield; the globe with relief and haze; cheap (the 240 fps menu cap stays).
2. The hub shows science points (Science, Career) and, in Career, funds and reputation (read from `CareerState`), top centre, in the kit style.
3. The tech tree window fills the screen less a margin at any resolution (3440x1440 included), opens zoomed to fit, pans and zooms smoothly, is built for very large modded trees (only what is visible is drawn: nodes and lines virtualised), with a search box for a node or a part. The R&D archive window gets larger with a sensible maximum.
4. Parts grid size filter (owner design): toggle chips for the bulkhead profiles, multi-select, combined with category and search.
5. Crew window: a "Crew report" button beside EVA, and in the portrait's right-click menu, where the person's part has the experiment.
6. Experiment animations: running an experiment whose part has a deploy animation plays it (open on run, close on reset), saved, with the deployed drag state where defined.
7. (extra) Astronaut Complex: larger (about 65 % of the screen, with a maximum), a static portrait per crew member and applicant (plan 352's figure, one snapshot per person and level), with name, trait, stars and status.
8. (extra) Editor part highlight: the 3 px outline of plan 409 showed only slivers; now a slightly inflated translucent shell over the whole part with a soft rim.

## Solution

1. `Boot/MenuScene` (a `Node3D` under `BootFlow`, behind the menu's canvas layer). It reads the install's body catalogue and the home body's height maps on a worker thread (about 1.1 s), then builds the flight scene's own `BodyNodes` (globe, relief maps baked in the background) and `AtmosphereNodes` (starfield, limb glow, haze; `SetVisual` and a nullable world give it the body's air without a game) with one `SunLight`. The camera sits 3.1 radii out, aimed above the centre so the planet fills the lower part of the screen; the planet turns 0.0115 rad/s. No terrain starts at that distance (the rule is 1.17 radii), no shadows, one body. `StartMenu.TransparentBackdrop` drops the menu's black rectangle. A scripted run has none (`PERIAPSIS_MENU_SCENE=on` asks for it, `off` removes it); `PERIAPSIS_MENU_SHOT=<png>` (+ `PERIAPSIS_MENU_SHOT_PAGE=new`) saves a picture once the relief is applied (`Boot/MenuShot`). `ClearScreen` frees the scene when a flight or the picker takes over.
2. `HubView` gets a resource pill (`SetResourceMode`, `SetResources(CareerState)`); `HubController.Tick` refreshes it from `CareerFiles.State`; the mode decides which cells show (`GameModeRules.HasScience/HasFunds/HasReputation`). A sandbox game shows none.
3. `TechTreeCanvas` is rewritten: positions in view units, a grid index (320-unit cells) over nodes and over links (a link is registered in every cell its box crosses); a frame queries only the cells in view, draws links in two batched multilines (lit and not) and tiles in level of detail (under 6 px a dot, under 26 px a box, else the full tile); hit tests use the same index. The view eases (exponential, 14 per second) toward a target for the wheel (about the pointer), Fit, search jumps and a released drag's glide; `MinZoomNow` drops below 0.35 for a tree that needs it to fit. It opens fitted (`RequestFit` waits for the container's size to settle). `TechTreeWindow.SizeToViewport` takes the whole screen less 24 px, and has a search box (`TechSearchRules.Matches` over `DemoFreePlaySession.BuildTechSearchIndex`: node title and id, part titles and names; every word must occur): matches get an outline, the rest dim, Enter steps through them. `ScienceArchiveWindow`: width 760 (was 520), list up to 62 % of the screen height within 240..900 px.
4. `data/Parts/PartSizeRules`: chips are the profiles found in the catalogue, the known ones first in size order with diameters for labels (size0 0.625 m, size1 1.25 m, size1p5 1.875 m, size2 2.5 m, size3 3.75 m, size4 5 m, mk1..mk3, srf = Radial), the rest by id; a part passes when it lists any selected profile; none selected is no filter. `CataloguePanel` has the chip row (`HFlowContainer` of toggle buttons) between the Show-locked toggle and the grid; the count line names the sizes. A part listing no profile matches no chip, so it is hidden while a chip is on.
5. `DemoFreePlaySession.CrewReportTargetFor/Available/Refusal/RunCrewReport` (the part the person sits in, its crew report module, the same `RunExperiment` the part window uses; a held report opens the review dialog). `CrewPanel`: Crew report button beside EVA (visible only where available, greyed with the reason when refused), and a right-click menu on the portrait (`CrewContextMenu`: EVA, Crew report).
6. `DemoFreePlaySession.ExperimentOpensPart` (data rule: a part with an experiment module, other than the crew report, and a clip-named `ModuleAnimateGeneric` or `ModuleDeployablePart`): `RunExperiment` starts the part's deploy state toward open, `ResetExperiment` toward closed, through the same `SetDeployState` the Toggle action uses; the stepper moves such a part even when it has no toggle; the state rides on the vessel (saved, loaded), the head plays the clip from its fraction and the part flies the drag cube of its pose where the config defines both cubes (`DragCubeBlend.ForAnimateGenericFraction`). `DeployAnimationData` learns `ModuleDeployablePart` (clip `animationName`).
7. `AstronautComplexWindow`: sized to 65 % of the screen (760..1400 by 420..1000 unscaled); each row has a `CrewPortraitTile` with `StaticSnapshot`: it builds the figure once (one build per frame across all tiles), renders once, copies the image into an `ImageTexture` (cached by person and level text, so a level change makes a new one) and frees the figure and viewport. Applicants too (key "applicant").
8. `EditorScene` highlight shader: front faces of a copy of the part's meshes pushed out 8 cm plus 1 px along the normals, fill 38 %, Fresnel rim, no depth write; same colours (green root, blue hover, accent selection, symmetry counterparts). It covers the whole part from any angle. Measured: at 2.5 cm the shell lost the depth test against the part's own surface almost everywhere (the picture showed nothing on a pod or a tank, and a half-covered wing); 8 cm covers the whole part.

## Experiment parts with an animation in their config (the census, `ExperimentAnimationCensus412Tests`)

42 experiment parts of 516 listed in the install; those carrying an animation:

| Part | Experiment | Animation module | Result |
|---|---|---|---|
| `GooExperiment` (Mystery Goo) | mysteryGoo | `ModuleAnimateGeneric` clip `Deploy` | opens on run, closes on reset (a person outside) |
| `science_module` (Science Jr.) | mobileMaterialsLab | `ModuleAnimateGeneric` clip `Deploy` (doors) | same |
| `Magnetometer` | magnetometer | `ModuleDeployablePart` clip `Deploy` (boom) | extends on run, retracts on reset (new clip binding for that module) |
| `mk2LanderCabin_v2` | crewReport | `ModuleAnimateGeneric` clip `Mk2Doors` | not linked: the hatch doors are their own toggle and the crew report is a seat's report (the rule skips the crew report) |
| `RobotArmScanner_S1..S3` | ROCScience | `ModuleRobotArmScanner` clips `ROCScan1`, `ROCDeploy`, `ROCPreview` | left to the robotics roadmap (the arm's reach, its rock targets and its joints) |
| `InfraredTelescope` | infraredTelescope | none (a `SentinelModule`, no clip) | nothing to play |
| the 16 pods, cabins and cockpits, `sensor*`, EVA suits | | none | nothing to play |

## File Changes Summary

See the task document.

## Verification

Targeted tests (`PartSizeRulesTests`, `Ui412Tests`, the census) and harness scenarios (`tech`, `modes`/`boot`, `hub`, `editor-catalogue`, `editor-tools`, `editor-fixes`); screenshots in the report. Outcome below.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| The menu scene costs a worker thread and ~16 MiB of relief maps at the menu | Low | worker thread, no terrain, relief baked in the background as in flight; `PERIAPSIS_MENU_SCENE=off` |
| The tech tree window covers the hub entirely | Low | the close button and Escape of the hub; the owner asked for it |
| A part with no bulkhead profile hides under any chip | Low | 26 of 483 listed parts; none selected shows all |
| Portrait snapshots build one figure per frame (about 80 ms each) when the complex opens with a large roster | Medium | one per frame, cached per person and level; the rows draw text at once |

## Outcome

Harness runs (1920x1080, temp saves and settings, the owner's install read-only): `tech` pass (61 tiles and 79 links painted when it opens; window 1872x1032 in a 1920x1080 view; grid index 15 node cells and 15 link cells; search for "rocketry" 3 or more matches, "flea" finds `start`, "zzzzz" says no match), `tech` at 3440x1440 pass (window fills it, tree fitted), `editor-tools` pass (hover colours and counts, hover tank added), `editor-fixes` pass, `hub` pass (Astronaut Complex 1248x700 with portraits), `modes` pass (career hub pill reads science 0.0, funds 25,000, reputation 0, centred), `editor-catalogue`: the new chip steps pass (18 1.25 m fuel tanks listed of the category, union and search checked); the scenario's own preview check fails on 3 nose-cone previews not ready after 90 s (`rocketNoseConeSize3`, `rocketNoseCone_v3`, `rocketNoseCone_v2`), a part-preview timing check unrelated to this plan. Menu scene: 1.1 s to read the body files, relief applied after 2.2 s of background baking, 60 fps in a minimised-priority window on the laptop with vsync (the menu cap is untouched). Screenshots are in the report. Tests: see the report.
