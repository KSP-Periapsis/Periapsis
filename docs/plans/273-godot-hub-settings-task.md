# 273 task — Space-centre hub, craft picker and settings in the Godot head

Read `docs/plans/273-godot-hub-settings.md` first, then plan 272's Outcome, the step-4 **Look** section of
`docs/plans/godot/README.md` (style only; the local AI-generated references contain errors — do not copy them), `AGENTS.md`
(note the hard rule on real saves), `godot/README.md`. Branch `273-godot-hub-settings` is checked out. Stay inside this repo except for the tool paths below.

## Read for context

- `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterUI.cs`, `CraftPickerUI.cs`, `InteractiveMarker.cs`, `SpaceCenterController.cs`
  (actions), `SettingsUI.cs`, `SettingsPaneUI.cs`, `DemoFreePlayHost.cs` (`EnterSpaceCenterMode`, `LeaveSpaceCenterForFlight`,
  `AutosaveFlight`), `SolarSystemCamera.cs` (hub origin)
- `data/Settings/*`, `data/Scene/FacilitySelection.cs`, `sim/Collision/*`, `sim/Presentation/DemoFreePlaySession.Site.cs`, `sim/Save/*`
- `godot/Scripts/Boot/*`, `SpaceCentreNodes.cs`, `FlightInput.cs`, `OrbitCamera.cs`, `Ui/*`, `Harness.cs`

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --path godot -- [args] -saves <temp> -content-settings <temp> -harness <scenario> -out <temp dir>`; install at `C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program`.
- Unity offline compile: `AGENTS.md` recipe; Unity `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`; csproj in temp.
- Unity MCP via ToolSearch ("unity"). **Before any Unity play-mode run call `PeriapsisHarness.UseSavesRoot(<temp>)`, and use a
  temp settings path (`PERIAPSIS_GAME_SETTINGS`) if you change settings.** Never `UseGame` an existing game.

## Blocks

0. **Baseline:** Godot `launch`, `boot`, `quicksave`.
1. **Shared rules** (craft list, settings mappings, rebinding conflicts, shared vs head-specific keys) + tests; Unity repointed; offline compile.
2. **Godot hub** mode, camera, facility hover/click → actions.
3. **Craft picker** and launch at the clicked site; return to hub from flight (autosave into the active game only).
4. **Settings window** (tabs as the plan); flight input reads bindings.
5. **Harness** `hub`, `settings` per the plan; shared-settings check with Unity; screenshots viewed.
6. **Finish:** `dotnet test Periapsis.sln`; `powershell -File unity/sync-plugins.ps1`; Unity offline compile (+ MCP smoke on temp
   roots); Godot build no new warnings; README; roadmap step 6 marked done (link 272, 273); plan Outcome with numbers.

## Acceptance criteria

- [x] Shared rules tested by hand (22 Data + 7 Sim tests); Unity behaviour unchanged except the conflict note; Unity play-mode not run
- [x] `hub`: pad click → picker → Kerbal X landed on pad; return to hub; Aeris on runway heading 090° ± 1° (090.10)
- [x] `settings`: rebound key works after restart; UI scale applies
- [x] Godot-rebound key visible to Unity's settings (or not-run stated)
- [x] Owner's real saves/settings untouched (state how ensured)
- [x] `dotnet test` green (952 / 2596); plugins synced; Unity offline compile OK; Godot build clean; baselines unchanged (`boot` changed on purpose: New Game = hub)
- [x] Docs updated

## Notes

- Unity C# 9; `sim/`/`data/` no engine types; SPDX headers; one Godot class per file; style values only in `UiTheme`.
- Do not tick an unmet criterion; write the number instead.
- Do not commit. Report files, tests, numbers, screenshot paths, and every check not run.
