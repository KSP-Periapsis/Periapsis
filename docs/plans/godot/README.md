# Godot head — porting roadmap

Plans and stubs for moving functionality from the Unity head (`unity/`) into the Godot head (`godot/`),
which plan 258 started (ADR-016). Unity is frozen as of 2026-10-16 (ADR-017) and Godot is the only head developed; the Unity head is now a historical reference, not a parity target. Read `godot/README.md`
for how to build and run the Godot head, and plan 258 for the architecture and the axis rules.

## Parity audit

After step 10, [`parity-audit.md`](parity-audit.md) ranks the gaps between the Unity and Godot heads, lists game rules still duplicated in Unity scripts, and feeds the top 10 into [`../backlog/`](../backlog/README.md). [Plan 308](../308-godot-flight-gaps.md) closed gaps 1, 2 and 5 (view-mode cycle, flight camera keys, the Ap/Pe, TWR, attitude and total delta-v readouts).

## How this folder works

- Each step below is a **stub**: goal, what to port, what "done" means. When one is picked up it gets the
  next plan number and moves to `docs/plans/NNN-godot-<slug>.md` with a task doc, per
  `../how-to-implement-a-plan.md`. Delete its section here and link the plan instead.
- Detailed stubs that already exist live next to this file: [plan 288](../288-godot-moddability-spike.md),
  [`300-godot-double-positions.md`](../300-godot-double-positions.md) (plan 300, done: float64 positions are the default, `-precision float` goes back).
- **Shared logic first.** A step that would copy game logic from a Unity script moves that logic into
  `sim/`/`data/` first, so both heads use one copy. Godot gets presentation code only. Plan 258's seam audit
  (end of `258-godot-presentation-head-task.md`) lists what is already known to need moving.
- **Every step proves itself with the Godot harness** (`-harness <scenario>`, JSON plus PNG), with at least one
  check whose right answer is known without the code. Where both heads can measure the same thing, compare them
  (`PeriapsisHarness.Plan258LaunchParity` is the pattern).
- Unity is not changed for Godot's sake, except to call shared code that moved out of it.

## Priority

The order is **gameplay first, then looks and performance.** Step 1 makes every later step cheaper; steps 2–6 make
it a playable flight game; 7–9 complete the loop and the look. The moddability spike is last: it tests the engine
choice rather than adding anything to the game, so it waits until we need it.

**Moddable by construction, spike later.** Ported code is still written the way `docs/12` wants it to end up, so
the spike never forces a rewrite: behaviour is bound by data (`MODULE { name = … }` → a registered type, not a
hard-coded switch), content goes through the same catalogues mods will use, and the Godot head reads assets from
paths at runtime instead of baking them into the project. If a step cannot be written that way without knowing how
plugins load, pull the spike forward for that step.

| # | Step | Why here | Size |
|---|---|---|---|
| 1 | Finish the seam: shared logic out of Unity — **done with deferrals (plans 259, 260)**: crew input to step 9, autosave/quicksave to step 6, pad contact height to step 2 | Every later step would otherwise copy Unity code | M |
| 2 | Terrain and the real space centre — **done (plans 261, 262, 263)** | Nothing near the ground is meaningful on a flat plane | L |
| 3 | Part state on screen — **done (plans 264, 265)**: gimbals, wheels, launch clamps (264); deploy animations and sun tracking, chute canopies, linked meshes, shroud and variant objects, part lights, heat tint (265) | Gimbals, wheels, chutes, deploys, variants: what the player reads the craft by | M |
| 4 | Flight UI kit and core flight UI — **done (plans 266, 267, 268)**: UI kit, navball, flight readouts and hold buttons (266); staging stack, time warp bar, resources panel and tool rail (267); part windows, flight messages, heat indicator and a launch to orbit flown by the `ascent` harness scenario from player inputs only (268) | Navball, staging stack, part windows; flying blind without them | L |
| 5 | Map view and manoeuvres — **done (plans 269, 270)**: map camera, orbit lines with patched conics, Ap/Pe markers, focus cycling (269); manoeuvre nodes placed and retimed by mouse, planned-orbit lines, burn arrows, the delta-v panel, burn bar and a burn flown to the node by the `manoeuvre` harness scenario, with Unity parity (270) | Orbits are the game | L |
| 6 | Boot flow, saves and settings (plan 310 closed the autosave interval, facility tier and start-menu delete gaps) | Start menu to flight and back without command-line arguments | M |
| 7 | Vessel editor — **done (plans 274, 275, 276)**: placement, symmetry, save, load and launch (274); staging and crew (275); the offset gizmo, the editor part windows and the building interiors (276); autosave craft, Clear and the CoM/CoT markers (309) | Building craft closes the gameplay loop | XL |
| 8 | Effects and atmosphere — **part A done (plan 277)**: engine plumes per nozzle with their regimes, smoke, RCS puffs; **part B done (plans 280, 283)**: shadows (280), atmosphere shell, sky, starfield and the sun level (283) | Plumes, smoke, atmosphere shell, sky, shadows | M |
| 9 | Crew, EVA and the rest of flight — **done (plans 285, 286)**: crew figures, EVA, ladders and flags (285); docking, vessel switching and the Vessels tool, other vessels and debris drawn and focusable, the flight report, the force-vector overlay and the Transfer tool (286) | EVA, ladders, flags, docking, other vessels | L |
| 10 | Moddability spike | Engine consideration, not gameplay; decides ADR-011 when needed | M |

S ≈ a day of agent work, M ≈ 2–4 days, L ≈ a week, XL ≈ several plans.

**Plan 278 (between steps 7 and 8, from the owner's hand test of the head):** mirroring fixes. The craft's parts are posed mirrored once in X, facility and PNG textures follow the Unity head's row order, and the sim's yaw-right, wheel steering and translate-right turn and push to the pilot's right (so the Unity head changes too); new harness scenarios `mirror-parity` and `turns`, `wheels` gains a turn-sense check, `docs/23` §1.4. The Unity head was not run for it.

---

## 1. Finish the seam: shared logic out of Unity

**Goal.** Both heads call one copy of every game rule. Today the Godot head duplicates part-model path
resolution, body texture names and the flight-input rules, and Unity still holds spawn, resume, roster and
diagnostics logic.

**Work.** Move the items in plan 258's seam audit into `sim/`/`data/`: `PartLoader.ExtractModelPath` →
`data/Parts`; body colour-map names → `data/Scene`; throttle ramp, attitude rates and warp stepping →
`sim/Presentation` flight-input rules; resume (load vessels, set UT, apply state) and the second runway path →
`FlightSessionBootstrap`; crew manifest/roster → `sim/Crew`. Add a climb rate to `FlightHudSnapshot` so neither
head derives it. Fix the probe-fallback world-clock stall (`known-bugs.md`) while in `StepPowered`.

**Progress.** Plan 259 moved the model-path resolver (`data/Parts/PartModelPathResolver`), the body texture names
(`data/Scene/BodyTextureNames`), the throttle/attitude/translate/warp rules (`sim/Presentation/FlightInputRules`) and
the HUD climb rate (`FlightHudSnapshot.VerticalSpeedMetresPerSecond`), and fixed the probe-fallback clock stall. Plan 260
covers the rest of the audit: resume, the second runway path, crew manifest and roster, spawn and hub decisions,
diagnostics, the pad contact rule, and the asymmetric-craft visual proof.

**Done when.** `godot/Scripts/` holds no rule a headless run would also need; both heads call the moved code;
Unity pad, runway and resume behave as before (harness numbers recorded before and after). Also prove the lateral
side visually, which plan 258 left open: a close-up of an asymmetric craft in both heads from the same viewpoint.

---

## 2. Terrain and the real space centre

**Goal.** The craft stands on the same ground in both heads: height-mapped terrain, and the pad and runway as
the real facility models with their collision.

**Port from.** `TerrainQuadtreeRenderer`, `QuadsphereMeshBuilder`, `BodyHeightMapLoader` (texture upload part),
`SpaceCenter/FacilityModelBuilder`, `FacilityCollisionBuilder`, `FacilityGroundSurface`, `VesselCollisionProbe`
(reporting facility contacts to the session, and setting `FacilityCollisionReady`).

**Progress.** Plan 261 did the terrain half: the shared `TerrainChunkScheduler` in `data/Geometry` (Unity's renderer now
delegates to it) and `godot/Scripts/TerrainNodes.cs`, with the `terrain` harness scenario checking drawn heights against
`BodyElevationSampler`. Plan 262 did the facility models: the shared site pose (`data/Scene/SpaceCentreSiteFrame`) and facility
selection (`FacilitySelection`), and `godot/Scripts/SpaceCentreNodes.cs` drawing all 19 roster nodes from the install, with the
`site` harness scenario (runway threshold within 0.9 m and heading 090.004 deg of the sim; pad deck 0.12 m under the sim's rest
point). Left for plan 263: collision with the facilities, the contact probe, contact radius and wheel-load parity (the Aeris 4A
gear hangs 0.93 m below the runway surface until then).

**Done when.** Harness: Kerbal X on the pad and Aeris 4A on the runway report the same contact radius and wheel
loads in both heads (`Describe`/`DescribeContacts` fields); a screenshot shows the facilities; a terrain height
sampled under a known point matches `BodyElevationSampler`.

---

## 3. Part state on screen

**Goal.** Parts move the way the sim says: engine gimbals, wheel steer/spin/compression, parachutes, deployables,
variants, linked meshes, part lights, heat tint.

**Port from.** `PartVesselRenderer` (gimbal and wheel posing), `DeployAnimationPresenter`, `ChuteCanopyPresenter`,
`LinkedMeshPresenter`, `PartLightPresenter`, `PartHeatTint`, `LaunchClampPresenter`, and the `.mu` animation clips
(`data/Model/ModelAnimation`).

**Done when.** Each state has a harness scenario with a screenshot and a numeric check (for example the gimbal
node's angle equals the snapshot's deflection); Kerbal X shows its launch clamps.

---

## 4. Flight UI kit and core flight UI

**Goal.** Fly by instruments. A Godot `Control`-based kit with the same role as `Ui/UiKit` + `UiTheme` (one place
for the look; part windows are the target style), then the navball, staging stack, flight HUD and part action windows.

**Port from.** `Ui/*`, `Navball`, `NavballAssets`, `NavballSymbols`, `FlightHud`, `StageTileBuilder`,
`StageIconAtlas`, `Parts/PartActionWindows`, `FlightMessage`, `HeatIndicator`. Keep the scroll-speed floor rule.

**Done when.** A launch-to-orbit can be flown from the keyboard and screen alone; navball markers match the
snapshot's prograde and target directions numerically; UI scale and theme change in one place.

**Look (owner's direction, 2026-10-15).** Layout may follow the Unity head; the visual style is new and belongs in the
Godot kit's theme, not in each screen. Reference images are kept locally (git-excluded) in `ux-reference/`; the style in words:

**The references are AI-generated: take the style, not the content.** They contain slop — the navball repeats its pitch
numbers and shows the heading tab twice (top and bottom), labels and values are invented, tick spacing is irregular. Every
instrument shows what the sim gives, once, with correct scales (one heading readout; a pitch ladder with each value once per
side, evenly spaced; real units and formatting). When the image and correctness disagree, correctness wins.

- **Palette and material.** Dark translucent panels (near-black blue-grey, ~80 % opaque) with thin cyan/teal outlines and a
  soft cyan glow on the active or selected element. Text white/light grey; labels small caps-style, values right-aligned.
- **Navball.** Ball inside a circular dark bezel with a cyan ring and tick marks; heading readout in one pill-shaped tab (`090°`). Sky half teal, ground half dark blue; pitch ladder in light lines with numbers both sides; a yellow
  wings/horizon marker and diamond for the vessel. Flanking readouts at the lower corners as caption plus big value
  ("SURFACE VELOCITY / 1,850 m/s", "VERTICAL VELOCITY"). A mode chip ("MANEUVER" with an icon) on the right, joined by a line.
- **Tool rail.** A vertical rounded pill of icon-over-label buttons (Resources, Manoeuvre, Transfer, Docking, Crew, Vessels),
  monochrome light icons, compact spacing.
- **Staging stack.** One rounded card per stage: title "Stage N" and "dV 1400m/s" on the left, part icons in rounded square
  tiles to the right, wrapping to a second row. The active stage card has the cyan outline and glow; others are plain dark.
- **Time-warp bar.** A slim horizontal pill: menu icon, divider, step-back / play / fast-forward / step-forward glyphs (current
  rate highlighted cyan), then "TIMEWARP" and a chevron.
  *Plan 321:* the bar is now step-back, a `WARP 10x` label and step-forward only (no ladder, glyph or caption), and the flight HUD keeps the screen centre clear (navball left of centre, the altitude and data boxes either side of it, the burn-timer arc on the navball's right bezel).
- **Resources.** One row per resource: coloured icon, caption (SOLID FUEL, LIQUID FUEL, OXIDIZER, ELECTRIC CHARGE), value on the
  right, and a thin bar beneath tinted per resource (orange, cyan, grey, green).

---

## 5. Map view and manoeuvres

**Goal.** See and plan orbits: map camera, orbit lines, patched conics across SOI changes, manoeuvre nodes with
editing and the delta-v panel.

**Port from.** `SolarSystemCamera`, `SolarSystemCameraLateRig`, `OrbitLineRenderer`, `ManoeuvreNodeInteraction`,
`ManoeuvreDeltaVPanel`, `Tools/ManoeuvreTool`, `FocusTarget`.

**Done when.** A drawn orbit's apoapsis and periapsis (read from line vertices) match the sim's elements; a node
placed and burned in Godot ends in the same orbit as in Unity within tolerance.

**Progress.** Plan 269 did the view half: the shared `sim/Presentation/OrbitLines` (LOD tier and visibility rules, body-orbit and
vessel-path sampling, the cache validity rules, Ap/Pe markers; Unity's `OrbitLineRenderer` calls it) and `MapCameraRules`
(zoom limits, entry/exit distances, wheel step, focus order; Unity's `SolarSystemCamera` calls it), and the Godot `Map/` classes
(`MapView`, `MapCamera`, `OrbitLineNodes`, `MapMarkers`; harness scenario `map`). The drawn apoapsis/periapsis radii read back from the
uploaded line vertices match the sim's elements to 4e-8 / 2e-7 (limit 1e-3). Left for plan 270: manoeuvre nodes and ghost lines,
their editing, the delta-v panel, burn parity.

Plan 270 did the manoeuvre half: shared `ManoeuvreEditing` (closest time on a sampled path to a ray, retime clamp, the Δv drag law and click steps, selection walk), `BurnInfo`/`BurnBarModel` (burn timing and the burn bar's bands and text), and the planned-orbit lines, node markers, burn directions and pick paths in `OrbitLines`; Unity calls them. Godot: `Map/ManoeuvreEditor` (click a line to place, click or drag a node's dot, right click for the menu), `ManoeuvreOverlay`, `NodeContextMenu`, `Ui/ManoeuvrePanel` + `DeltaVHandle`, `Ui/BurnBar`, the Manoeuvre rail button. Burned the same way in Godot and Unity (+500 m/s at the same node time) the final apoapsis/periapsis are 1,466,264.5 / 99,999.5 m and 1,466,264.4 / 99,999.2 m (plan 270 Outcome).

---

## 6. Boot flow, saves and settings

**Goal.** Start the game normally: install-path picker, start menu, game selection, space-centre hub, craft
picker, quicksave/quickload, settings that persist and are shared with the Unity head where that makes sense.

**Port from.** `StartMenuUI`, `PathPickerUI`, `FolderPicker` (all three platforms, ADR-015), `LoadingSceneManager`,
`SettingsUI`, `SettingsPaneUI`, `GameSaveService`, `SpaceCenter/SpaceCenterUI`, `CraftPickerUI`, `EditorLaunchHandoff`.

**Done when.** No command-line argument is needed to reach flight; a save made in one head loads in the other.

**Progress. Done** ([plan 272](../272-godot-boot-saves.md), [plan 273](../273-godot-hub-settings.md)). Plan 272: shared save rules, picker, start menu, new game / continue / load, F5/F9, cross-head round trip both ways.
Plan 273: the space-centre hub (facility hover and click through the shared `HubFacilityRules`), the craft picker (game's and install's craft, shared `CraftList`), launch at the pad or the runway,
return to the hub from flight (autosave into the active game), the settings window (General, Controls with rebinding, Graphics, Cache) on the shared settings file, flight input read from the shared bindings.
Open edges are in the plan 273 Outcome (vessel editor buttons are step 7; the tracking station is a scene of its own since plan 334; the other buildings show the Unity notices).

---

## 7. Vessel editor

**Goal.** Build craft in Godot: part catalogue, placement with attach nodes and symmetry, offset gizmo, staging
editor, crew assignment, save/load, launch.

**Port from.** `VesselEditor/*` (20 scripts), `AttachNodeVisualizer`, `PartPreviewRenderer`. Expect to move
placement and symmetry rules into `sim/Craft` first, as in step 1.

**Done when.** A craft built in Godot saves to a `.craft` that the Unity editor opens identically, and the reverse.
Likely split into 2–3 plans.

**Progress. Part A done** ([plan 274](../274-godot-editor-core.md)): placement, surface-attach, symmetry-copy and commit rules in `sim/Craft` (`EditorPlacement`, `EditorSurfaceAttach`, `EditorSymmetryCopies`, `EditorCraftFiles`) and the catalogue rules in `data/Parts/PartCatalogueQuery`, with the Unity `PlacementController` and `PartCatalogueUI` repointed (a scripted build before and after saves the same `.craft`); a Godot editor in the hub (catalogue, ghost with node snap and surface attach, symmetry bar, rotate, pick-off and copy, save, load, launch). A craft built in Godot by synthetic input equals the one the Unity editor's pipeline builds (largest pose difference 1.9e-5), and each head opens the other's file (numbers in the plan 274 Outcome). **Part B done** ([plan 275](../275-godot-editor-staging-crew.md)): the staging rules (`sim/Craft/EditorStaging`: auto-staging, which members a row shows, the drops, the analysis) and the crew manifest (`sim/Crew/EditorCrewAssignment`) are shared and tested by hand values, the Unity staging and crew panels call them (and the Unity rotation keys and `DiagnoseAttach` no longer keep copies); the Godot editor has the staging column (cards with delta-v and thrust-to-weight, chips, drag to move a part or reorder a stage, add and remove, the unstaged row, hover highlight on the craft) and the crew window, the manifest goes with the launch. The Godot editor's stage delta-v equals the shared analysis and the flight's stage stack, and a craft staged in one head opens with the same stages in the other (numbers in the plan 275 Outcome; the crew is not in the `.craft`, so it is compared as the manifest the same seat choices make). **Part C done** ([plan 276](../276-godot-editor-gizmo-interiors.md)): the gizmo's rules (`sim/Craft/EditorGizmoRules`, `EditorGizmoDrag`: axis projection, ring angle and snap, pivot, offset clamp, symmetry follow), the editor rows of the part window (`PartWindowModel.BuildEditor` and `ApplyEditor`) and the interior layout (`data/Scene/EditorInteriorLayout`: room bounds, floor, build-volume anchor, key lights, camera frame) are shared and tested by hand values, and the Unity gizmo, editor part window, interior loader and orbit camera call them (the scripted build's `.craft` is identical, seven gizmo drags store the same poses to six decimals, the interior numbers are the same). The Godot editor has the Place, Move and Rotate strip, the arrows and rings beside the selected part, the editor part windows (deploy at launch, fill sliders, thrust limit, steering toggles, symmetry note) and both building rooms around the craft with the layout's anchor, lights and camera limits. The stored offset of a gizmo drag equals the Unity head's to 3.9 micrometres over seven drags, a ring drag of 47 degrees stores 45, symmetry siblings follow, an editor thrust limit of 50 % is 0.5 in flight (numbers in the plan 276 Outcome). Not done: the editor does not draw a deploy pose from the launch setting, and the Unity part window and gizmo handles were not looked at.

---

## 8. Effects and atmosphere

**Goal.** The look of flight: engine plumes per nozzle with their regimes, smoke that respects warp and pause,
the atmosphere shell and sky, starfield, shadows.

**Port from.** `EngineExhaustEffect`, `SmokeEffects`, `RcsThrusterVisualizer`, `AtmosphereShell`,
`StarfieldSkybox`, `MenuBackdrop`, `GraphicsSettingsApplier`, plans 241 and 251–255 for the behaviour rules.
Godot `GPUParticles3D` and its sky shaders instead of Unity's systems.

**Progress.** Plan 277 (part A) moved the plume, smoke and RCS puff rules into `sim/Presentation` (`ExhaustRules`, `SmokeRules`, `RcsPuffRules`,
called by the Unity effects too) and drew the plumes, smoke and puffs in the Godot head; the plume regime switches at the same altitude in both heads (7,271 m,
0.3 atm), smoke stops while paused, frame time recorded. Part B (atmosphere shell, sky, starfield, sun level) is plan 283; shadows were plan 280.

**Done when.** Plume regimes switch at the same altitudes as in Unity; smoke stops at pause; frame time recorded.
After this step, run [`300-godot-double-positions.md`](../300-godot-double-positions.md) (plan 300, done: float64 positions are the default, `-precision float` goes back) if precision issues show up.

---

## 9. Crew, EVA and the rest of flight

**Goal.** Everything else a flight can do: crew figures, EVA walking/jetpack/chute, ladders, boarding, flags,
docking, vessel switching, debris and other vessels, the flight report, force-vector overlay.

**Port from.** `Crew/CrewFigures`, `EvaChuteCanopy`, `Tools/*` (crew, docking, resources, transfer, vessels),
`FlightReportUI`, `ForceVectorOverlay`, `VesselDisplay`.

**Done when.** The plan-era harness scenarios for EVA, ladders and docking have Godot counterparts that pass.

---

## 10. Moddability spike

**Goal.** Show that plugins and runtime assets work on the Godot head. See [plan 288](../288-godot-moddability-spike.md).

**Work.** Start `Periapsis.Api` (the thinnest surface that one custom module needs); load a plugin into a collectible
`AssemblyLoadContext`, run it, unload it and measure that the context is collected; load a part model (glTF or
`.pck`) and a text shader from a mod folder at runtime; unload a failing plugin without breaking the catalogue.

**Done when.** The three demonstrations pass in the harness, and ADR-011 can be accepted with that evidence.

---

## Not on this list (deliberately)

- **Matching Unity's visuals pixel for pixel.** Godot gets its own renderer settings; behaviour must match, looks need not.
- **Retiring the Unity head.** That decision comes after the vessel editor (step 7) at the earliest, with evidence from the moddability spike (step 10).
- **Shipping builds.** Export templates for the double-precision build (`target=template_release`) come when there
  is something to ship.
