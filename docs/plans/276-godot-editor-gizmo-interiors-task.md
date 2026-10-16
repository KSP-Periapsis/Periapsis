# 276 task — Editor gizmo, part windows and interiors

Read `docs/plans/276-godot-editor-gizmo-interiors.md` first, then plans 274 and 275 (their Outcomes), `AGENTS.md` (hard rule: never
touch the owner's real saves/settings), `godot/README.md`, the step-4 **Look** section of `docs/plans/godot/README.md` (style only).
Branch `276-godot-editor-gizmo-interiors` is checked out (a staged backlog-stub deletion belongs to this plan). Stay inside this repo except for the tool paths below.

## Read for context

- `unity/Assets/Periapsis/Scripts/VesselEditor/EditorOffsetGizmo.cs`, `EditorPartWindow.cs`, `EditorInteriorLoader.cs`, `EditorToolStrip.cs`, `EditorOrbitCamera.cs`
- `sim/Craft/EditorAssemblyDraft*.cs`, `EditorPlacement.cs`; `sim/Presentation/PartWindowModel.cs`; `data/Scene/EditorInteriorCatalogue.cs`
- `godot/Scripts/Editor/*`, `FacilityTreeBuild.cs`, `SpaceCentreNodes.cs`, `Ui/PartWindow*.cs`, `Ui/DeltaVHandle.cs`, `Harness.cs`

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --resolution 1600x900 --path godot -- [args] -saves <temp> -content-settings <temp> -harness <scenario> -out <temp dir>`; install `C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program`.
- Unity offline compile: `AGENTS.md` recipe; Unity `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`; csproj in temp.
- Unity MCP via ToolSearch ("unity"). `PeriapsisHarness.UseSavesRoot(<temp>)` before any play-mode run; never `UseGame` an existing game.

## Blocks

0. **Baseline:** Unity scripted build `.craft` (plan 274 method); Unity gizmo drag of a known amount on the booster via a harness method (add
   one) → stored offset; Godot `editor`, `editor-staging`, `hub`, `launch`.
1. **Shared** `EditorGizmoRules`, editor rows in `PartWindowModel`, `EditorInteriorLayout` + hand-value tests; Unity repointed; offline
   compile; Unity baselines unchanged.
2. **Godot gizmo** (Move/Rotate tools, handles, drags, symmetry follow).
3. **Godot editor part windows.**
4. **Godot interiors** (VAB, SPH) with anchoring, lights, camera limits.
5. **Harness** `editor-gizmo` per the plan; screenshots viewed.
6. **Finish:** `dotnet test Periapsis.sln`; `powershell -File unity/sync-plugins.ps1`; Unity offline compile; Godot build no new warnings;
   README; roadmap step 7 marked done (link 274–276); plan Outcome with numbers.

## Acceptance criteria

- [x] Gizmo, editor-window and interior-layout rules shared with hand tests (+8 Data, +21 Sim); Unity scripted build identical, gizmo drags identical to six decimals; interiors identical but the VAB light brightening, x2.62 against x2.64 before (0.8 %)
- [x] Gizmo offset Godot vs Unity within 1 mm for the same drag (largest 3.9e-6 m over seven drags); ring snap (47 degrees stored as 45); symmetry follow (difference 0)
- [x] Editor thrust limit 50 % honoured in flight (0.5)
- [ ] VAB and SPH interiors drawn (done), craft on the floor (not as written: the craft is anchored at the build volume's centre height as in Unity, 32.0 m and 8.0 m above the floor, its lowest point 27.9 m and 7.4 m); floor height = shared value (done: the drawn floor is at 1.9e-8 m and -8.4e-6 m after the layout's shift)
- [x] Owner's real saves/settings untouched (temp roots for every run in both heads, `UseGame` only on the temp root; nothing under `%LOCALAPPDATA%\Periapsis` newer than 15 Oct 21:51)
- [x] `dotnet test` green (965, 2659); plugins synced; Unity offline compile 0 errors, 0 warnings; Godot build 24 warnings as before, none in `godot/`; Godot baselines identical (`launch` 3895.4942 m, 264.8431 m/s)
- [x] Docs updated (godot/README, docs/TESTING.md, the roadmap, the plan Outcome)

## Notes

- Unity C# 9; `sim/`/`data/` no engine types; SPDX headers; one Godot class per file; style values only in `UiTheme`.
- Do not tick an unmet criterion; write the number instead.
- Do not commit. Report files, tests, numbers, screenshot paths, and every check not run.
