# 051 task — known-bugs sweep

Plan: `051-known-bugs-sweep.md` (read it first: the triage table says what is **not** in scope).
Branch: `051-known-bugs-sweep`. Stop before committing. C# 9 in `unity/Assets/**`. No float `==`.
Report numbers with denominators. Never loosen an assert to make a test pass.

Read before starting: `AGENTS.md`; `docs/plans/known-bugs.md` (the entries named below);
`docs/plans/how-to-implement-a-plan.md` → "Review the seams, not the style".

## Block 1 — docs hygiene
- [ ] Move to Resolved with evidence: lifting-surface frame (049 Editor flight, `00-project-plan.md`),
      untextured buildings (036e/f), and the `PlaceholderRenderer.TryAttachLanded` item inside the
      render-jitter entry (risk 2; see `PlaceholderRenderer.cs:85-94`). Trim ascent drag to its residual.
- [ ] Fix every line under "Documentation status lines that contradict the code"; delete the entry.
- [ ] `SolarSystemCamera.cs` class doc: V cycles the view mode.
- [ ] Add a known-bugs entry for the failing facility texture test (removed again by Block 9).

## Block 2 — instrumentation
- [ ] Remove everything in the "Debug instrumentation" table, the `FacilityModelBuilder.BuildHierarchy`
      per-node log, and the `SpaceCenterController` 60-frame wait log. Keep warnings/errors.
- [ ] `FlightSession`: no `static` mutable state, no `Console` writes.
- [ ] RCS resolve: no `Console` writes; a failure surfaces once through a session report property
      (pattern: `DragCubeLabelReport`), logged by the host.
- [ ] `grep` shows no `Console.Write`/`Debug.Write` in `sim/` or `data/` (Headless excepted). Report the grep.

## Block 3 — persistence
- [ ] `ActivatedPartIds` saved on the `VESSEL` node and restored.
- [ ] Chute state moved to the world vessel record beside `ActivatedPartIds`; split on staging by part
      ownership; the session reads/writes it there; saved and restored (phase + fraction per part).
- [ ] Manoeuvre plan nodes (UT, prograde/normal/radial Δv, selected index) saved and restored.
- [ ] All keys optional on load; a save written without them loads unchanged.
- [ ] Tests: the three round trips in the plan's Verification table, plus old-save compatibility and
      the split test. The engine test must assert **thrust on the first step after load**, not just
      the id set.

## Block 4 — stage stack HUD
- [ ] Per-stage snapshot of stageable parts (engines, decouplers, chutes), classified via
      `PartStagingEligibility`; counts per kind; engine fuel/burning detail kept.
- [ ] Next-stage marker = the `CurrentStage` value the firing code uses (`DemoFreePlaySession.Step`).
- [ ] `FlightHud` rows per stage in firing order; replace the engine-only panel.
- [ ] Test: a craft with engine / decoupler / chute stages gives 3 rows; pressing stage fires exactly
      the marked row's parts (assert against `ActivatedPartIds` / the split, not the snapshot).

## Block 5 — hub camera clamp
- [ ] `SpaceCenterController.ClampCameraDistance`: camera stays ≥ margin (serialized, default 2 m)
      above the site anchor's ground plane; shortens distance only when needed; uses the existing
      camera controller for pitch when the look direction would come from below.

## Block 6 — craft writer and editor
- [ ] `size` from part bounds (drag-cube extents at the part poses) instead of `1,1,1`.
- [ ] `attN` in the stock convention on both parts of a stack contact. First list every `attN` reader
      (`grep`) and confirm each handles it.
- [ ] Tests: loader round trip identical; `DragOcclusion` reductions identical for `launch.craft` under
      both conventions.
- [ ] Hide the inert Re-Root button.

## Block 7 — jettison
- [ ] `PartVesselRenderer` (~line 905): toggle all jettison names of all `ModuleJettison` blocks.

## Block 8 — ghost line
- [ ] Preview stops at the first sample below the surface radius (terrain contact radius if known).
- [ ] After SOI exit, stop at the next predicted encounter when there is one.
- [ ] Re-check the periapsis polygon density; fix or record as fixed.
- [ ] Test: low-periapsis transfer, no preview sample below the surface.

## Block 9 — facility texture test
- [ ] Diagnose the 10 out-of-range indices (which materials/slots, and why); fix the decoder or state
      the unbound slots explicitly in the test. Report the denominator.

## Block 10 — Editor follow-ups (with the user / over Unity MCP)
- [ ] Run `Periapsis/Build Scenes`; StartMenu has `SettingsPaneUI`.
- [ ] Check dropdown clipping in Settings; fix if real.
- [ ] Loading bar weights from the previous run's measured phase durations (fallback: static weights).

## Wrap up
- [ ] `dotnet test Periapsis.sln` fully green (report pass/total per suite).
- [ ] `powershell -File unity/sync-plugins.ps1`; Unity compile check (AGENTS.md recipe).
- [ ] Headless regressions: 048 ascent and 050 recovery flight numbers unchanged.
- [ ] `known-bugs.md` final pass; `00-project-plan.md`. Stop — do not commit.
