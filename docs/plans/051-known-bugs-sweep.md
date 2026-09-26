# 051-known-bugs-sweep.md — Clear the fixable half of `known-bugs.md`

## Goal

Fix every entry in `known-bugs.md` that needs only code or documentation work: no reference-install
observation, no new reverse-engineering, no new major system. Then leave the file so that what
remains is honest, meaning the remaining entries are either blocked on a measurement, knowingly
accepted, or large enough to get their own plan. The player-visible results:
- a flight HUD that shows every stage, not just engine stages;
- saves that keep lit engines, chute state and manoeuvre plans;
- a hub camera that stays above ground;
- consoles that stop filling with investigation logging;
- craft files that match the stock layout more closely;
- a manoeuvre ghost line that no longer runs through the planet.

---

## Problem

`known-bugs.md` has 31 open entries (checked 2026-09-26 on `main` at `186022f`). Triage against the
current code:

| Group | Entries | This plan |
|---|---|---|
| Fixable now | debug instrumentation; engine-only stage HUD; chute state not saved; manoeuvre plans session-only; hub camera ground clamp; non-stock `attN`; "smaller code-level wrongness" (jettison, V-key doc, `size` stub, Re-Root, loading-bar weights, SettingsPaneUI, dropdown clip); manoeuvre ghost faults; facility-prewarm log noise; stale doc status lines | **Fix** |
| Already fixed, entry stale | lifting-surface frame (049 Editor flight done); untextured buildings (036e/f); `PlaceholderRenderer.TryAttachLanded` (the renderer now uses the double path, see `PlaceholderRenderer.cs:85-94`) | **Move to Resolved** |
| Blocked on a measurement | ascent altitude residual, lift scale, stall angle, chute landing speed, atmosphere density, terrain scale, observation queue | Keep as they are |
| Accepted / deprioritised by the user | stability drift under load, surface-mode slope grip | Keep as they are |
| Own plan (large, or visual-ID loop) | body-fixed display frame (render jitter), body lift, rotor blades, deployment labels for non-chute parts, chute canopy visuals, chute heating, site colliders, bind-pose skinning, launchpad mask, part-geometry vessel collision, `.mu` permuted-axis scale (a format question, Activity A) | Keep; each already says so |

Verified details that shape the blocks:

- **Saves drop more than chutes.** `World.BuildVesselNode` (`sim/World/World.cs:~860-918`) writes the
  name, orbit, inventory, attitude, `stagingIndex`, mode and parts. It does **not** write
  `ActivatedPartIds`, so after a load no engine is lit even though `stagingIndex` has advanced.
  Chute states live only in `DemoFreePlaySession._parachuteStates`, and the manoeuvre plan lives only
  in `DemoFreePlaySession.ManoeuvrePlan`.
- **Chute state is session-scoped** for the primary vessel. A staging split or a vessel switch loses
  it. `ActivatedPartIds` already lives on the world's vessel record and is split between the pieces
  (`World.cs:~775-826`), so chute state belongs beside it.
- **The stage panel is engine-only by construction.** `ActiveEngines.StageStatuses` skips non-engine
  parts, and `FlightHud.UpdateStageEngines` draws what it returns.
- **The hub clamp is a stub**: `SpaceCenterController.ClampCameraDistance` returns its input under a
  `TODO`. The site has no colliders (a separate entry), so a raycast has nothing to hit.
- **One data test fails on a clean `main`**:
  `FacilityTextureDecoderTests.MaterialTextureProperties_IndexIntoEntryTexturePptrs` expects 0
  out-of-range texture indices and finds 10. It is not in `known-bugs.md`. The last commit touching
  it is `f792d2b` (036e+036f).

---

## Solution

Ten independent blocks. Each block is small, so the plan groups them by the file area they touch. That
way parallel implementers don't collide.

### Block 1 — Triage and documentation hygiene (docs only)

- Move the three stale entries to **Resolved**, each with its evidence. Trim the ascent-drag entry to
  its open residual; the fixed history moves with it to Resolved.
- Fix every stale status line listed under "Documentation status lines that contradict the code",
  then delete that entry. Each fix is a status-line edit with a pointer to the landing commit or
  plan. Do not rewrite the plans themselves.
- `SolarSystemCamera` class doc: V is the view-mode cycle (the code is correct, the doc is stale).
- Add the failing facility test to `known-bugs.md` until Block 9 resolves it.

### Block 2 — Remove investigation instrumentation

Everything in the "Debug instrumentation" table, plus the facility per-node log and the
`SpaceCenterController` 60-frame wait log:
- Keep warnings and errors.
- Delete per-mesh, per-body and per-frame info logs.
- Remove the RCS-resolve `Console.WriteLine`s. A resolution failure is still reported once, through
  the session's existing report pattern (`DragCubeLabelReport` is the precedent).
- Remove the `static` throttle field from `FlightSession`, which deletes the latent shared-throttle
  bug with it.

The sim layer must end with no `Console`/`Debug` writes outside the Headless tool.

### Block 3 — Flight persistence: lit engines, chute state, manoeuvre plan

- **Activated parts:** a vessel's activated part ids are saved as a key on the `VESSEL` node and
  restored on load.
- **Chute state:** moves from the session to the world's vessel record, next to `ActivatedPartIds`.
  It is split by part ownership on staging (the same rule as activated ids), survives vessel
  switches, and round-trips through the save as phase + fraction per part.
- **Manoeuvre plan:** its nodes (UT and three Δv components, plus the selected index) are saved and
  restored.

These are Periapsis-owned keys in a Periapsis-owned save format. Choose names that do not collide
with anything the stock-format reader expects. A loader must ignore the keys when absent, so older
saves still load.

**Out of Block 3:** stepping chutes on non-primary vessels. That needs aero on unpacked neighbours,
which they do not get today. The known-bugs entry narrows to exactly that.

### Block 4 — Stage stack in the flight HUD

- A new per-stage snapshot lists every stageable part per stage: engines, decouplers, chutes.
  Classification comes from the part catalogue, reusing `PartStagingEligibility` from the editor.
- Each stage carries counts by kind.
- Engine stages keep the existing fuel bar and burning state.
- The stage that fires on the next Space press is marked. **Seam:** it must be the same stage number
  the firing code uses (`firedStage = CurrentStage` in `DemoFreePlaySession.Step`), not a
  re-derivation. Otherwise the HUD will point at one stage while Space fires another.
- `FlightHud` draws one row per stage in firing order, with a short label per kind (for example
  "S1 CHUTE ×1", "S2 DECOUPLE ×1", "S3 ENGINE 1/1 73 %").
- The engine-only snapshot is replaced, not kept alongside.

### Block 5 — Hub camera ground clamp

`ClampCameraDistance` keeps the camera at least a small margin (a serialized field, default ~2 m)
above the site's ground plane. The plane is defined by the site anchor's up vector and origin, and
the anchor is already positioned in double precision every frame. This is geometry, not a raycast,
because the site has no colliders. The clamp must not fight the orbit controller:
- it only shortens the distance when the requested distance would put the camera below the plane;
- when the look direction points upward from below the plane, it clamps pitch through the existing
  controller API rather than distance.

### Block 6 — Craft writer fidelity and editor chrome

- **`size`:** computed from the parts' bounds (each part's drag-cube extent at its pose), replacing
  the `1,1,1` stub.
- **`attN`:** written in the stock convention, `<own node id>,<other part>` on **both** parts of a
  stack contact.
- Both changes are pinned by round-trip tests:
  - the editor loader reads the new files back to identical assemblies;
  - `DragOcclusion` gives the same face reductions for `launch.craft` written either way. It already
    handles both conventions (048), so equality is the test.
- **Re-Root:** the inert button is hidden until it is implemented.

### Block 7 — Multi-jettison shrouds

`PartVesselRenderer` toggles every jettison transform named by every `ModuleJettison` block, not
just the first name of the first block. Engines with several shrouds or multi-name fairings then
hide and show all of them.

### Block 8 — Manoeuvre ghost line

- **Surface impact:** the ghost/chained preview stops at the first sample whose radius falls below
  the body's surface radius (the terrain contact radius where known, else the equatorial radius). A
  low-periapsis transfer then ends at the ground instead of passing through it.
- **After SOI exit:** the heliocentric segment stops at the next predicted encounter when the chain
  has one. With no encounter, one full orbit is still the honest picture and stays.
- **Periapsis polygon density:** re-check whether the adaptive sampling already fixed it. Fix it or
  record that it is fixed, whichever is true.

### Block 9 — Failing facility texture test

Diagnose the 10 out-of-range indices: which materials and which property slots they belong to, and
whether the test's expectation or the decoder's indexing is wrong. The acceptance bar is the one
this project uses everywhere: a count with a denominator and a reason, never a loosened assert. If
the decoder is right and the data genuinely has unbound slots, the test says so explicitly.

### Block 10 — Editor-only follow-ups

- Rebuild scenes (`Periapsis/Build Scenes`) so StartMenu gets `SettingsPaneUI`.
- Check the settings dropdown clipping in the Editor, and fix it if it is real (reparent the popup
  out of the `RectMask2D` viewport).
- Loading-bar phase weights come from the previous run's measured phase durations (per-machine
  player preference), falling back to today's static weights on the first run.

---

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `docs/plans/known-bugs.md` | Modify | Resolved moves, narrowed entries, new test entry (B1, all blocks) |
| `docs/plans/0xx-*.md`, `docs/00-project-plan.md`, `docs/10-presentation-layer.md`, `docs/plans/QUESTION.md` | Modify | Stale status lines (B1) |
| `unity/…/SolarSystemCamera.cs` | Modify | Class doc (B1) |
| `unity/…/PartRegistry.cs`, `PartLoader.cs`, `SpaceCenter/SpaceCenterController.cs`, `FacilityModelBuilder.cs` | Modify | Logging (B2); clamp (B5) |
| `sim/Physics/FlightSession.cs`, `sim/Presentation/DemoFreePlaySession.cs`, `data/Scene/OrbitReader.cs`, `data/Scene/CelestialBodyReader.cs` | Modify | Logging (B2) |
| `sim/World/World.cs`, `sim/Save/FlightSave.cs`, `sim/Save/FlightVesselSnapshot.cs` | Modify | Save keys, chute state on the vessel record (B3) |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Chute state source (B3); stage snapshot (B4) |
| `sim/Craft/ActiveEngines.cs` (or a new `sim/Craft/StageStack.cs`) | Modify/New | Stage snapshot (B4) |
| `unity/…/FlightHud.cs` | Modify | Stage rows (B4) |
| `sim/Craft/EditorAssemblyDraftCraftWriter.cs`, editor strip script | Modify | `size`, `attN`, Re-Root (B6) |
| `unity/…/PartVesselRenderer.cs` | Modify | Jettison (B7) |
| `unity/…/OrbitLineRenderer.cs` and the chained-preview sampler in `sim/` | Modify | Ghost line (B8) |
| `data/…` facility texture decoder and/or `tests/…/FacilityTextureDecoderTests.cs` | Modify | B9 |
| `unity/…/LoadingSceneManager.cs`, settings UI script, scenes | Modify | B10 |
| `tests/…` | New | Round trips (B3, B6), stage snapshot (B4), ghost clipping (B8) |

---

## Implementation Order

1. B1 and B2 first. They touch only docs and logging, B2 makes every later test run readable, and
   both are safe to parallelise.
2. B3, B4, B6 and B9 in parallel (sim/data, disjoint files except `DemoFreePlaySession.cs`: B3 and
   B4 touch different regions of it; merge B3 first if they collide).
3. B5, B7, B8: Unity-side. B8 also has a sim part.
4. `dotnet test`, `unity/sync-plugins.ps1`, compile-check the Unity scripts (AGENTS.md recipe).
5. B10 and the in-Editor verification table, with the user.
6. `known-bugs.md` final pass and `00-project-plan.md`.

---

## Verification

**Unit / integration (automated):**

| Test | Independent expectation |
|---|---|
| Save round trip: stage an engine and a chute, save, load | The same activated ids; the chute in the same phase and fraction; the engine produces thrust on the first step after load |
| Staging split with a chute on each side | Each piece keeps its own chute state |
| Manoeuvre plan round trip | The same node count, UTs and Δv to 1e-9 |
| Stage snapshot for `recovery`-style craft (engine / decoupler / chute stages) | 3 rows; the next-stage marker equals `CurrentStage`; pressing stage fires exactly the marked row's parts |
| Craft writer round trip | Loader gives identical assemblies; `DragOcclusion` face reductions identical between the old and new `attN` conventions for `launch.craft` |
| Ghost line on a transfer with periapsis below the surface | No sample below the surface radius |
| Facility texture test | Passes with a stated denominator, or restated with the reason for each unbound slot |
| Whole suite | Sim and data suites fully green |

**In Editor (the user):** the HUD shows chute and decoupler stages and marks the right one; save and
load mid-flight (engine still lit, chute still open, nodes still there); the hub camera can't go
under the ground; an engine with two shrouds loses both on jettison; the ghost line stops at the
ground; the console is quiet during load and flight; StartMenu has the settings pane.

**Regression:** the 048 ascent, 049 fins and 050 recovery flights are unchanged (Headless
reproductions from 048/050).

---

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Stock `attN` writer breaks a reader that assumed the old convention | Medium | Round-trip tests on the loader and occlusion; grep every `attN` reader before switching |
| New save keys break loading of older saves | Medium | Keys are optional on load; a test loads a save written before the change |
| HUD's next-stage marker disagrees with firing | Medium | Derived from the same `CurrentStage`; a test fires the marked stage |
| Removing logs hides a real failure | Low | Warnings and errors stay; RCS failure reported once via the session report |
| Block 9 turns out to be a real decoder defect with visible effect | Low/Med | Scope stops at a correct diagnosis and fix of the index; any visual consequence goes to the user |
| One branch, ten blocks — a large diff | Medium | Blocks touch disjoint areas; review block by block; the user can ask to split the merge |

## Future Enhancements

1. Body-fixed display frame for surface mode (the render-jitter entry's proposed solution) — own plan.
2. Chute canopy visuals, via the dump-and-ask loop for the canopy transform (memory:
   dump assets for visual ID) — own plan, together with deployment labels for panels/antennas/gear.
3. Body lift from drag cubes (spaceplanes) — own plan.
4. Aero on unpacked neighbour vessels, so separated chutes open.
