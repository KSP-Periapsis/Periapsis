# 183 task — reusable facility templates

Read `docs/plans/183-facility-template-reuse.md` and `AGENTS.md` (Unity scripts are C# 9).

Context: `unity/Assets/Periapsis/Scripts/SpaceCenter/FacilityDataLoader.cs` (`StructureTemplate`,
`StoreStructureTemplate`, `HasStructureTemplate`, `TakeStructureTemplate`, and how the store's roots are kept inert
and alive across scenes), `SpaceCenter/SpaceCenterController.cs` (`BuildStructures`, `TryBuildFromTemplate`,
`AttachFacilityTemplate`, `AttachConnectorPiece`, the site-destroy method), `LoadingSceneManager.RunFacilityPrewarmPhase`,
`PeriapsisHarness.cs` (pattern of other `Describe*` methods), `docs/TESTING.md` §2 table.

## M1 — measure (no behaviour change)
- `BuildStructures`: count nodes built from a template vs the cold path, and measure the total build in ms
  (Stopwatch from start to the done log) and in frames. Append them to the existing "BuildStructures done" log line.
  Keep the last result in a small public read-only record or properties on the controller.
- Add `PeriapsisHarness.DescribeSiteBuild()`: the last build's warm/cold/ms/frames, plus the current number of
  stored templates (add a read-only count on `FacilityDataLoader`). Add a row to `docs/TESTING.md`.
- Stop here and report (the parent measures `main` before M2).

## M2 — reuse
- Replace consume-on-take with clone-on-take, as the plan describes. The original stays in the store, inactive and
  hidden; the caller gets an `Instantiate` copy. Rename the method and update its XML doc and every caller. Keep the
  `StructureTemplate` metadata (tint, placement, piece name) the same for the copy.
- Make sure the copy is activated the way the attach path expects, and never the stored original.
- Update XML/remarks that say templates are single-use or consumed (grep "consum", "single-use", "once per session"
  under `unity/Assets/Periapsis/Scripts/SpaceCenter` and `LoadingSceneManager.cs`).

Unity scripts compile as C# 9. Compile-check per `AGENTS.md` ("Compile-checking without the Editor"). No `sim/`
change, so no plugin sync is needed. Do not commit. Report files changed and compile results.
