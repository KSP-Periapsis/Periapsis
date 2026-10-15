# 267 task — Staging stack, time warp, resources and tool rail

Read `docs/plans/267-godot-staging-warp-resources.md` first, then the step-4 **Look** section of `docs/plans/godot/README.md`
(style only; the local reference images in `docs/plans/godot/ux-reference/` are AI-generated — do not copy their errors),
plan 266's Outcome, `AGENTS.md`, `godot/README.md`. Branch `267-godot-staging-warp-resources` is checked out. Stay inside this repo except for the tool paths below.

## Read for context

- `unity/Assets/Periapsis/Scripts/FlightHud.cs` (stage stack, warp label), `StageTileBuilder.cs`, `StageIconAtlas.cs`,
  `Tools/ResourcesTool.cs`, `Tools/FlightToolFormat.cs`, `Ui/UiToolRail.cs`
- `sim/Craft/StageStack.cs`, `sim/Presentation/ResourceSummary.cs`, `HudText.cs`, `sim/Time/TimeWarp.cs`, session warp clamp
- `godot/Scripts/Ui/*` (plan 266 kit), `Hud.cs`, `FlightInput.cs`, `Harness.cs`

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --path godot -- -install "C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program" -craft <craft> -harness <scenario> -out <temp dir>` (`-site orbit` available).
- Unity offline compile: `AGENTS.md` recipe; Unity `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`; csproj in temp.
- Unity MCP via ToolSearch ("unity") for before/after text. If unreachable, say so.

## Blocks

0. **Baseline:** Godot `launch`, `navball`. Unity via MCP: stage stack rows text and resources tool text for Kerbal X on the pad.
1. **Shared rules:** find whether per-stage Δv exists in `sim/`; if not add it with hand-value tests (state the rule). Cell table to
   `data/`; resource rows and warp label to `sim/Presentation`. Unity repointed; offline compile.
2. **`StageStackView`**, **`TimeWarpBar`**, **`ResourcesPanel`**, **`ToolRail`** in the kit, as the plan describes. All style values in `UiTheme`.
3. **Harness** `staging`, `warp`, `resources` per the plan, numbers + viewed screenshots. Rerun `launch`, `navball`.
4. **Finish:** `dotnet test Periapsis.sln`; `powershell -File unity/sync-plugins.ps1`; Unity offline compile (+ MCP after);
   Godot build no new warnings; README; roadmap step 4 progress; plan Outcome with numbers.

## Acceptance criteria

- [ ] Δv per stage, cell table, resource rows, warp label shared; tests against hand values; Unity unchanged (or MCP unreachable stated)
- [ ] `staging`: cards = rows; Space advances the active card; Δv text = sim numbers
- [ ] `warp`: click sets the rate; clamp shown
- [ ] `resources`: values = `ResourceSummary`, update during burn
- [ ] Tool rail: Resources works; other tools disabled with roadmap-step tooltip
- [ ] No style values outside `UiTheme`; no new install-derived files
- [ ] `dotnet test` green; plugins synced; Unity offline compile OK; Godot build clean; Godot `launch` unchanged
- [ ] Docs updated

## Notes

- Unity C# 9; `sim/`/`data/` no engine types; SPDX headers; one Godot class per file.
- Do not tick an unmet criterion; write the number instead.
- Do not commit. Report files, tests, numbers, screenshot paths, and every check not run.
