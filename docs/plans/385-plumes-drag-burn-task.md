# 385 task - Plume widths and gimbal, smooth node drag, per-stage burn bands, map End focus

Read `docs/plans/385-plumes-drag-burn.md` first. Branch `385-plumes-drag-burn`. Done in one pass, no delegation (owner's brief: one agent, worktree). Godot head and shared `sim/`; Unity is frozen.

- [x] `ExhaustRules.TryMeasureBellExit`: the rim, not the widest vertex; `BellProfile`; `widestAnywhere` for the before pictures
- [x] `PlumeNodes`: gimbal pose node and rest orientation, exhaust direction from the nozzle's turn, bell profile; `PERIAPSIS_PLUME_FIXED_AXIS`, `PERIAPSIS_BELL_WIDEST`
- [x] `OrbitLines`: `DragBudgetMs`, `DragSamplesPerSegment`, `MinRebuildIntervalSeconds`, full rebuild on release, node marker from the pre-burn path; `GraphicsQualityRules.NodeDragBudgetMs`; `MapView` wiring
- [x] `FlightStageAnalysis.BurnStageShares`, snapshot fields, `BurnBand`, `BurnBarModel.Bands`; burn strip and split timer arc in stage colours
- [x] End in the map (`MapView`, checked in `manoeuvre`) and the tracking station (`RefocusVessel`)
- [x] Harness: bell and gimbal census (`PERIAPSIS_PLUME_CENSUS_ONLY=1`, `bells` and `gimbal` galleries), drag sweep in `manoeuvre` (`PERIAPSIS_NODE_DRAG_ONLY`, `PERIAPSIS_NODE_DRAG_OLD`)
- [x] `Plan385Tests`
- [x] Before and after numbers and pictures for items 1 to 4 (plan Verification)
- [x] `docs/plans/known-bugs.md` (twin-nozzle gimbal), `docs/00-project-plan.md`, `godot/README.md`
- [x] `dotnet test Periapsis.sln` once at the end with `PERIAPSIS_KSP_INSTALL` set; `sim` (all targets), `data` and `godot` build
