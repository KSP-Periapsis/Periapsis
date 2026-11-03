# Task 1452: mod support leftovers

- [x] `ModuleAdvancedColorChanger` (stock `ModuleColorChanger` equivalent, `AdvancedColorChangerBehaviour`).
- [x] Per-nozzle RCS glow (`ColourDriver.NodeIndex`, `ModuleScalarIds.RcsNozzle`, `RcsThruster.NozzleIndex`, `PartGlowNodes.CaptureColour` anchor leaf).
- [x] `ModuleSCANresourceScanner` registered as a scanner (`ScanSatModuleDefinition(name)`).
- [x] Remaining unsupported modules listed by module in the plan, rest recorded with reasons.
- [x] Per-game hidden-parts list (`HiddenPartList`, `GameFolder.Read/WriteHiddenParts`, `CataloguePanel` right click and "Show hidden parts", hub wiring).
- [x] Real restart with a mod set (`modlist` harness with `PERIAPSIS_REAL_RESTART=1`, child report `harness-modlist-child.json`).
- [x] `ModuleNotes`, `tools/modding-doc.sh --write`, docs/42 section 2.1.
- [x] Tests: `ModuleStateVisualsTests` (3 new, 1 changed), `GameFolderTests` (1 new); quick tier; godot 0 warnings.

## Outcome

Numbers and the restart finding are in the plan's section 5. Also done: `GameRelauncher` carries the whole command line; `ModListCheck` real-restart mode (`PERIAPSIS_REAL_RESTART=1`) with the child report written through `BootFlow.RestartOpenHook`; `ModRelaunch` test for a scripted run's arguments.
