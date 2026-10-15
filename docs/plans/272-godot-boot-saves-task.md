# 272 task — Boot flow and saves in the Godot head

Read `docs/plans/272-godot-boot-saves.md` first, then the step-4 **Look** section of `docs/plans/godot/README.md` (style only;
the local AI-generated reference images contain errors — do not copy them), `AGENTS.md`, `godot/README.md`, ADR-015 in
`docs/07-architecture-decisions.md`. Branch `272-godot-boot-saves` is checked out; it already has one staged doc line in
`godot/README.md` (plan 271 winding note) — keep it. Stay inside this repo except for the tool paths below.

## Read for context

- `unity/Assets/Periapsis/Scripts/StartMenuUI.cs`, `PathPickerUI.cs`, `FolderPicker.cs`, `LoadingSceneManager.cs`, `GameSaveService.cs`,
  `EditorLaunchHandoff.cs`, `DemoFreePlayHost.cs` (`HandleQuicksave`, `HandleQuickload`, resume)
- `sim/Save/*`, `sim/Presentation/FlightResume.cs`, `data/Settings/*`
- `godot/Scripts/Boot.cs`, `Harness.cs`, `FlightInput.cs`, `Ui/*`, `godot/project.godot`

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --path godot -- [args] -harness <scenario> -out <temp dir>`; install at `C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program`.
- Unity offline compile: `AGENTS.md` recipe; Unity `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`; csproj in temp.
- Unity MCP via ToolSearch ("unity"): Play/Stop, `Unity_RunCommand` with `PeriapsisHarness` for the cross-head load. If impossible, say so.

## Hard rule

Never write to the owner's real saves or settings. Every test and harness run uses a temp `SavesLocation` / settings path
(add an override argument or environment variable if none exists, in both heads' harness paths).

## Blocks

0. **Baseline:** Godot `launch`, `staging`.
1. **Shared rules** (install validation, routing, sandbox naming, save-point composition, camera pose record) + tests; Unity repointed; offline compile.
2. **Godot** `BootFlow` + `PathPicker` (`FileDialog` directory mode) + remembered install.
3. **Godot** `StartMenu`: new game, continue, load (games + save points), into flight via `FlightResume`; kit style only.
4. **Godot** F5/F9 quicksave/quickload; main scene switched to the boot flow; arguments still override.
5. **Harness** `boot`, `quicksave`; cross-head round trip both ways (temp saves location); screenshots viewed.
6. **Finish:** `dotnet test Periapsis.sln`; `powershell -File unity/sync-plugins.ps1`; Unity offline compile (+ MCP smoke);
   Godot build no new warnings; README (args, boot); roadmap step 6 progress; plan Outcome with numbers.

## Acceptance criteria

- [ ] Shared rules tested by hand; Unity unchanged (or not-run stated)
- [ ] Godot reaches flight with no arguments (picker → menu → flight), screenshots
- [ ] `quicksave`: F9 restores UT, vessel count, position within 1 cm
- [ ] Godot save loads in Unity and Unity save loads in Godot (numbers), or not-run stated
- [ ] Owner's real saves/settings untouched (state how ensured)
- [ ] `dotnet test` green; plugins synced; Unity offline compile OK; Godot build clean; baselines unchanged
- [ ] Docs updated

## Notes

- Unity C# 9; `sim/`/`data/` no engine types; SPDX headers; one Godot class per file. Paths via `Path.Combine` (ADR-015).
- Do not tick an unmet criterion; write the number instead.
- Do not commit. Report files, tests, numbers, screenshot paths, and every check not run.
