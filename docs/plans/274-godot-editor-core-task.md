# 274 task — Vessel editor core: shared placement rules and a Godot editor

Read `docs/plans/274-godot-editor-core.md` first, then `AGENTS.md` (hard rule: never touch the owner's real saves/settings),
`docs/23-axes-and-handedness.md` (assembly frame), `godot/README.md`, the step-4 **Look** section of `docs/plans/godot/README.md`
(style only). Branch `274-godot-editor-core` is checked out. Stay inside this repo except for the tool paths below.

## Read for context

- `unity/Assets/Periapsis/Scripts/VesselEditor/PlacementController.cs` (all), `PartCatalogueUI.cs`, `SymmetryToolbar.cs`,
  `VesselEditorController.cs`, `EditorOrbitCamera.cs`, `EditorSaveLoadUI.cs`, `EditorLaunchUI.cs`
- `sim/Craft/EditorAssemblyDraft*.cs`, `EditorSymmetry.cs`, `CraftAssembly.cs`; `data/Parts/AttachCompatibility.cs`, `AttachmentNode.cs`, `PartCatalogue.cs`
- `godot/Scripts/Hub/*`, `ModelBuilder.cs`, `MeshRayCast.cs`, `GodotFrames.cs`, `Ui/*`, `Harness.cs`

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --resolution 1600x900 --path godot -- [args] -saves <temp> -content-settings <temp> -harness <scenario> -out <temp dir>`; install `C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program`.
- Unity offline compile: `AGENTS.md` recipe; Unity `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`; csproj in temp.
- Unity MCP via ToolSearch ("unity"). **`PeriapsisHarness.UseSavesRoot(<temp>)` before any play-mode run; never `UseGame` an existing game.**

## Blocks

0. **Unity baseline:** add a harness method that builds a test craft by script in the Unity editor (state the parts: a pod, tank,
   engine stack; 3x radial symmetry boosters with decouplers; a mirror pair of fins; one surface-attached part) and saves it to the temp
   Ships folder. Run it via MCP before any refactor; keep the file. Godot baselines: `launch`, `hub`.
1. **`EditorPlacement`** (+ surface attach, symmetry copies) in `sim/Craft` with the plan's hand-value tests; Unity `PlacementController`
   repointed; offline compile; rerun the Unity script → diff the `.craft` against the baseline (report: identical, or each difference and why).
2. **Catalogue rules** in `data/Parts`; Unity `PartCatalogueUI` repointed; tests.
3. **Godot editor:** scene from the hub's VAB/SPH; camera; catalogue panel; ghost + node snap + surface attach; symmetry bar;
   rotate; pick-off/duplicate; save/load; launch. Kit style only.
4. **Harness** `editor`: the same build by synthetic input → save → compare with Unity's baseline `.craft`; load back; launch and compare
   part count/mass. Cross-head: open the Godot `.craft` in Unity (MCP, temp roots) and Unity's in Godot. Screenshots viewed.
5. **Finish:** `dotnet test Periapsis.sln`; `powershell -File unity/sync-plugins.ps1`; Unity offline compile; Godot build no new warnings;
   README; roadmap step 7 progress (link 274; 275/276 as stubs); plan Outcome with numbers.

## Acceptance criteria

- [x] Placement, surface-attach, symmetry and catalogue rules in `sim`/`data`; hand-value tests pass (+21 placement, +8 file, +5 catalogue tests)
- [x] Unity scripted build `.craft` identical before/after (or every difference explained): identical apart from random ids; largest delta 1.4e-7
- [x] Godot `editor` build saves a `.craft` matching Unity's (1e-4 tolerance); reload equal; launch matches part count and mass: 1.9e-5; 0; 12 parts, 7827.5 kg against Unity's 7828 kg
- [x] Cross-head open both ways (numbers), or not-run stated: both ways, 12 parts each (Outcome)
- [x] Owner's real saves/settings untouched (state how): temp roots on every run (Outcome)
- [x] `dotnet test` green; plugins synced; Unity offline compile OK; Godot build clean; baselines unchanged: 957 + 2625 passed; 0 errors; 24 warnings as before; `launch` identical, `hub` passed (other Godot scenarios not run)
- [x] Docs updated

## Notes

- Unity C# 9; `sim/`/`data/` no engine types; SPDX headers; one Godot class per file; style values only in `UiTheme`.
- Run every Godot scenario at `--resolution 1600x900` (placed before `--path`).
- Do not tick an unmet criterion; write the number instead.
- Do not commit. Report files, tests, numbers, screenshot paths, and every check not run.
