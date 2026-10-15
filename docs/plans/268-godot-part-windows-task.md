# 268 task — Part action windows, messages and heat; fly to orbit

Read `docs/plans/268-godot-part-windows.md` first, then the step-4 **Look** section of `docs/plans/godot/README.md` (style only;
the local reference images are AI-generated — do not copy their errors), plans 266/267 Outcomes, `AGENTS.md`, `godot/README.md`.
Branch `268-godot-part-windows` is checked out. Stay inside this repo except for the tool paths below.

## Read for context

- `unity/Assets/Periapsis/Scripts/Parts/PartActionWindows.cs`, `Parts/PartPickMarker.cs`, `Ui/PartWindowView.cs`, `Ui/UiWindow.cs`,
  `Ui/UiWindows.cs`, `FlightMessage.cs`, `HeatIndicator.cs`
- `sim/Presentation/PartActions.cs`, `PartInfoSnapshot.cs`, `DemoFreePlaySession.PartInfo.cs`, `HudText.cs`
- `godot/Scripts/Ui/*`, `VesselNodes.cs`, `FlightInput.cs`, `Hud.cs`, `Harness.cs`

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --path godot -- -install "C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program" -craft <craft> -harness <scenario> -out <temp dir>`.
- Unity offline compile: `AGENTS.md` recipe; Unity `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`; csproj in temp.
- Unity MCP via ToolSearch ("unity") for before/after window text (play mode). If unreachable or play mode cannot be driven, say so.

## Blocks

0. **Baseline:** Godot `launch`, `staging`, `navball`. Unity via MCP if possible: part window text for a Kerbal X engine, chute, decoupler.
1. **Shared:** `PartWindowModel`, heat warning levels, message texts; hand-value tests; Unity repointed (same rows/text); offline compile.
2. **Godot:** `PartPicker` (mouse ray vs part meshes, hover highlight, UI panels block it), `PartWindow` (kit window, drag, close,
   sections, buttons, slider) executing actions through the session.
3. **Godot:** `FlightMessages` toasts and `HeatIndicatorView`.
4. **Harness:** `partwindow`, `messages`, `heat`, `ascent` per the plan, numbers + viewed screenshots. Rerun baselines.
5. **Finish:** `dotnet test Periapsis.sln`; `powershell -File unity/sync-plugins.ps1`; Unity offline compile (+ MCP after);
   Godot build no new warnings; README; roadmap step 4 marked done (link 266–268); plan Outcome with numbers.

## Acceptance criteria

- [x] Window model, heat levels, message texts shared; tests by hand; Unity unchanged: not compared live (stated in the plan Outcome)
- [x] `partwindow`: right window opens; Activate ignites; thrust limit 0.5 reaches the session
- [x] `messages` and `heat` show as specified
- [x] `ascent`: periapsis above the atmosphere using only player inputs (73,050 m over 70,000 m)
- [x] No style values outside `UiTheme`
- [x] `dotnet test` green; plugins synced; Unity offline compile OK; Godot build clean; baselines unchanged
- [x] Docs updated

## Notes

- Unity C# 9; `sim/` no engine types; SPDX headers; one Godot class per file.
- Do not tick an unmet criterion; write the number instead.
- Do not commit. Report files, tests, numbers, screenshot paths, and every check not run.
