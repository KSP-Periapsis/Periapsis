# 270 task — Manoeuvre nodes in the Godot head

Read `docs/plans/270-godot-manoeuvres.md` first, then plan 269's Outcome, the step-4 **Look** section of `docs/plans/godot/README.md`
(style only; the local AI-generated reference images contain errors — do not copy them), `AGENTS.md`, `godot/README.md`.
Branch `270-godot-manoeuvres` is checked out. Stay inside this repo except for the tool paths below.

## Read for context

- `unity/Assets/Periapsis/Scripts/ManoeuvreNodeInteraction.cs`, `ManoeuvreDeltaVPanel.cs`, `Tools/ManoeuvreTool.cs`,
  `OrbitLineRenderer.cs` (ghost lines, node markers, burn arrows), `FlightHud.cs` (burn bar)
- `sim/Vessel/ManoeuvreNode.cs`, `ManoeuvrePlan.cs`, `sim/Orbit/ForwardOrbitPath.cs`, `sim/Presentation/OrbitLines.cs`,
  `MapCameraRules.cs`, `NavReference.cs`, `HudText.cs`, session manoeuvre API
- `godot/Scripts/Map/*`, `godot/Scripts/Ui/*`, `FlightInput.cs`, `Hud.cs`, `Harness.cs`

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --path godot -- -install "C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program" -craft <craft> -harness <scenario> -out <temp dir>` (`-site orbit` available).
- Unity offline compile: `AGENTS.md` recipe; Unity `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`; csproj in temp.
- Unity MCP via ToolSearch ("unity"): `Unity_ManageEditor` Play/Stop, `Unity_RunCommand` calling `PeriapsisHarness` for the parity burn. If impossible, say so.

## Blocks

0. **Baseline:** Godot `map`, `navball`, `launch`.
1. **Shared rules** (`ManoeuvreEditing`, `BurnInfo`, ghost lines/markers in `OrbitLines`, burn text) + hand-value tests; Unity repointed; offline compile.
2. **Godot** placement, retime drag, node markers, burn arrow, ghost lines.
3. **Godot** `ManoeuvrePanel`, context menu, burn bar, Manoeuvre tool rail entry, manoeuvre hold.
4. **Harness** `manoeuvre` per the plan; Unity parity burn; screenshots viewed.
5. **Finish:** `dotnet test Periapsis.sln`; `powershell -File unity/sync-plugins.ps1`; Unity offline compile; Godot build no new
   warnings; README; roadmap step 5 marked done (link 269, 270); plan Outcome with numbers.

## Acceptance criteria

- [ ] Editing, burn and ghost-line rules in `sim/Presentation`; tests by hand; Unity unchanged (or not-run stated)
- [ ] `manoeuvre`: node placed by click at the expected UT; ghost Ap within 0.1 % of the sim's plan; burn executed with player inputs
- [ ] Parity: final Ap/Pe Godot vs Unity within 1 % (numbers), or not-run stated
- [ ] No style values outside `UiTheme`
- [ ] `dotnet test` green; plugins synced; Unity offline compile OK; Godot build clean; baselines unchanged
- [ ] Docs updated

## Notes

- Unity C# 9; `sim/` no engine types; SPDX headers; one Godot class per file.
- Do not tick an unmet criterion; write the number instead.
- Do not commit. Report files, tests, numbers, screenshot paths, and every check not run.
