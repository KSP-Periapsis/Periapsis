# 275 task — Editor staging column and crew assignment

Read `docs/plans/275-godot-editor-staging-crew.md` first, then plan 274 (`docs/plans/274-godot-editor-core.md`, its Outcome),
`AGENTS.md` (hard rule: never touch the owner's real saves/settings), `godot/README.md`, the step-4 **Look** section of
`docs/plans/godot/README.md` (style only). Branch `275-godot-editor-staging-crew` is checked out. Stay inside this repo except for the tool paths below.

## Read for context

- `unity/Assets/Periapsis/Scripts/VesselEditor/EditorStagingUI.cs`, `EditorStaging*.cs`, `EditorCrewUI.cs`, `PlacementController.cs`
  (rotation keys, `DiagnoseAttach`), `EditorLaunchHandoff.cs`; `PeriapsisHarness.EditorScriptedBuild`
- `sim/Craft/EditorAssemblyDraft*.cs`, `EditorStageAnalysis.cs`, `EditorPlacement.cs`; `sim/Crew/*`; `data/Parts/PartCrewCapacity.cs`
- `godot/Scripts/Editor/*`, `Ui/StageStackView.cs`, `Ui/*`, `Harness.cs`

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --resolution 1600x900 --path godot -- [args] -saves <temp> -content-settings <temp> -harness <scenario> -out <temp dir>`; install `C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program`.
- Unity offline compile: `AGENTS.md` recipe; Unity `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`; csproj in temp.
- Unity MCP via ToolSearch ("unity"). `PeriapsisHarness.UseSavesRoot(<temp>)` before any play-mode run; never `UseGame` an existing game.

## Blocks

0. **Baseline:** Unity scripted build (plan 274) → stage dump and `.craft`; Godot `editor`, `hub`, `launch`.
1. **Shared** `EditorStaging` + `EditorCrewAssignment` with hand-value tests; Unity staging/crew UIs, rotation keys and `DiagnoseAttach`
   repointed; offline compile; Unity scripted build stage dump and `.craft` unchanged.
2. **Godot** staging column with drag and drop, hover highlight; crew window; manifest to launch.
3. **Harness pick rule** fix so `editor` no longer hides parts (state the rule).
4. **Harness** `editor-staging` per the plan; cross-head both ways; screenshots viewed.
5. **Finish:** `dotnet test Periapsis.sln`; `powershell -File unity/sync-plugins.ps1`; Unity offline compile; Godot build no new warnings;
   README; roadmap step 7 progress; plan Outcome with numbers.

## Acceptance criteria

- [x] Staging/crew rules shared with hand tests (+13 Sim tests); Unity duplicates removed (rotation keys now read angle/axis/sign from the shared helpers; `DiagnoseAttach` is the shared report); Unity scripted build `.craft` identical (difference 0) and stage dump identical
- [x] `editor-staging`: moves/reorders/add/remove/crew as specified (the pod has one seat, so two named crew sit in an added crew cabin and one in the pod); card dV = `EditorStageAnalysis` = flight stage stack (2540.5 m/s, total 2540.4578 both)
- [x] Cross-head stages identical both ways (dumps); crew compared as the manifest the same seat choices make (it is not in the `.craft`); a Unity launch with a manifest not run
- [x] `editor` passes without hiding parts (rule: a part with no mesh collider loses a surface hit to any part with one, as in Unity)
- [x] Owner's real saves/settings untouched (temp roots for both heads; nothing under `%LOCALAPPDATA%\Periapsis` newer than the session start)
- [x] `dotnet test` green (Data 957, Sim 2638); plugins synced; Unity offline compile 0 errors; Godot build 24 warnings as before, none in `godot/`; baselines unchanged (`launch` identical; `hub` passed, persistent save 46740 -> 46818 bytes, see Outcome)
- [x] Docs updated (`godot/README.md`, `docs/plans/godot/README.md`, `docs/TESTING.md`, plan 275 Outcome)

## Notes

- Unity C# 9; `sim/`/`data/` no engine types; SPDX headers; one Godot class per file; style values only in `UiTheme`.
- Do not tick an unmet criterion; write the number instead.
- Do not commit. Report files, tests, numbers, screenshot paths, and every check not run.
