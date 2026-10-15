# 267-godot-staging-warp-resources.md — Staging stack, time warp, resources and tool rail (Godot step 4, part B)

**Status:** DONE (2026-10-15). Shared atlas cells, fuel-bar row, warp label, stage dV text and resource rows; Godot stage stack, warp bar, resources panel and tool rail. Unity text before/after not captured; stage-icon tint stays per head (theme colours).

## Goal

In the Godot head the player sees and uses the stage stack (one card per stage with its Δv and part icons, the active stage
highlighted, Space stages), the time-warp bar (clickable rates, highlighted current rate, rails/physics state), the
resources panel (one row per resource with value and bar), and the tool rail that opens tools. All in plan 266's kit and the
step-4 "Look" brief. Part C (plan 268): part action windows, messages, heat indicator.

## Problem

- Unity: `FlightHud.UpdateStageStack`/`UpdateIconRow`/`PositionStageFuelBar`, `StageTileBuilder.cs`, `StageIconAtlas.cs`
  (icon cells from the install's stage icon texture), warp label in `FlightHud` (`TimeWarp.AllowsPhysics`), `Tools/ResourcesTool.cs`
  + `FlightToolFormat.cs`, `Ui/UiToolRail.cs` (618 lines).
- Rows already come from `sim/Craft/StageStack.BuildStageStack` and resources from `sim/Presentation/ResourceSummary`. Rules
  that still sit in Unity: the stage-icon cell table and icon-kind choice, resource row formatting and ordering
  (`FlightToolFormat`), the warp label text, and anything the stack derives itself (fuel bar position).
- The reference image puts **Δv per stage** on each card. Check whether the sim provides it per stage; if not, it is a sim
  addition (shared), never computed in the head.

## Solution

- **Shared:** stage icon kind per part (if decided in Unity) and the atlas cell table → `data/` (the table is a fact about the
  install's texture); resource row order/format → `sim/Presentation` (`HudText` or a `ResourceRows` helper); warp label →
  `HudText`; per-stage Δv → `sim/Craft` if missing (vacuum and current-pressure, rocket equation over the stage's engines and
  the propellant they can reach; state the rule and test it). Unity calls the shared code; its UI unchanged.
- **Godot views** (kit only, no inline style): `StageStackView` — cards "Stage N" + "Δv 1,400 m/s", icon tiles wrapping, active card
  with accent outline/glow; Space stages (already in `FlightInput`), card updates when staging. `TimeWarpBar` — slim pill:
  menu glyph, step-back/forward and rate buttons from `TimeWarp.Steps`, current highlighted, clamp shown when the session
  refuses a rate, "TIMEWARP" caption. `ResourcesPanel` — per-resource icon, caption, value, thin tinted bar (tint per resource
  from the theme). `ToolRail` — vertical pill of icon-over-label buttons; Resources opens the panel; other tools (Manoeuvre,
  Transfer, Docking, Crew, Vessels) show disabled with a tooltip naming the roadmap step that brings them.
- Icons: the install's stage icon atlas via `TextureCache` (as Unity), tool icons from a small set of project-authored SVGs
  or Godot built-ins — nothing new from the install.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/…/StageIconCells.cs` | New | Atlas cell table |
| `sim/Craft/StageStack.cs` (Δv if missing), `sim/Presentation/HudText.cs`, `ResourceRows.cs` | Modify/New | Shared rules |
| `unity/.../StageIconAtlas.cs`, `FlightHud.cs`, `Tools/ResourcesTool.cs`, `FlightToolFormat.cs` | Modify | Call shared code |
| `godot/Scripts/Ui/StageStackView.cs`, `TimeWarpBar.cs`, `ResourcesPanel.cs`, `ToolRail.cs`, `UiTheme.cs` | New/Modify | Views |
| `godot/Scripts/Hud.cs`, `Harness.cs` | Modify | Wire; scenarios |
| `tests/…` | New | Δv, rows, cells |

## Implementation Order

1. Shared rules + tests (Δv first if missing); Unity repointed; offline compile.
2. Godot stage stack; staging by Space and by clicking (if Unity supports clicking).
3. Warp bar.
4. Resources panel and tool rail.
5. Harness, screenshots, docs.

## Verification

- **Unit:** Δv of a single-stage test craft by hand (Isp, wet/dry mass); Kerbal X stage Δv sum against a hand calculation from its
  part configs for one stage; resource rows order and formatting by hand; cell table covers every icon kind.
- **Godot harness:** `staging` — Kerbal X: card count equals `BuildStageStack` rows; after one Space the active card moves and
  part icons of the dropped stage vanish; Δv text equals the sim's numbers. `warp` — in orbit click the 10× button: session warp
  becomes 10; on the pad a rails rate is clamped and the bar shows the clamped rate. `resources` — panel values equal
  `ResourceSummary` and change during a burn. Screenshots viewed and described.
- **Regression:** `dotnet test`; Unity offline compile; Unity stage stack and resources tool unchanged (MCP: their text before/
  after); Godot `launch` unchanged.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Δv rule disagreement with Unity's displayed values | Medium | One shared rule, Unity shows it too |
| Click-through to the 3D view | Low | Kit marks panels as input-stopping |
| Icon atlas licensing | Low | Loaded from the install at runtime, never copied |

## Future Enhancements

1. Plan 268: part action windows, messages, heat indicator.
2. Tool rail entries enabled as steps 5 and 9 land.

## Outcome

Built and measured 2026-10-15. `dotnet test Periapsis.sln`: Data 925 passed, Sim 2531 passed (9 new, `StageUiRulesTests`; plan 266 gave 2522). Plugins synced; Unity offline compile (C# 9, real Unity DLLs, csproj in temp) 0 errors. Godot build `--no-incremental`: 24 warnings, the same as before, none in a godot file.

**Δv per stage already existed** (`FlightStageAnalysis`, merged into `StageStackRow.DeltaVMetresPerSecond` by the session since plan 061; tests in `EditorStageAnalysisTests`), so no new Δv rule was added and no new Δv test was written. The cards show that number through the shared text rule.

**Shared rules moved.** `data/Texture/StageIconCells` (atlas cell table, keyed by the `StageIconKind` value), `StageStack.FuelBarRowIndex`, `HudText.WarpLabel` and `HudText.FormatStageDeltaV`, `sim/Presentation/ResourceRows` (caption, amount, mass, rate text, `RateTracker`). Unity `FlightHud`, `StageIconAtlas` and `Tools/ResourcesTool` call them (`FlightToolFormat` had nothing to move). Hand-value tests cover each, plus "the cell table has a cell for every `StageIconKind`".
Godot: `Scripts/Ui/{StageStackView,TimeWarpBar,ResourcesPanel,ToolRail,StageIconAtlas,ToolIcons}.cs`, kit additions in `UiKit`/`UiTheme`, `CatalogImages` (the catalogue decode moved out of `BodyNodes`; it now also decodes uncompressed RGBA32, which the stage atlas is and which returned null before), `StagingCheck`, `WarpCheck`, `ResourcesCheck`, changes to `Hud`, `Boot`, `Harness`, `FlightInput` (`RequestWarp`, a refused rate shown for 3 s). `UiKit.Bar` got a step of 0.0005 (the default 0.01 rounded the fraction). Tool icons are project-authored SVG strings drawn by the engine at run time; stage icons come from the install atlas at run time.

**Unity unchanged?** Not compared live: the Editor is reachable over MCP but stopped, and `RunCommand` cannot call the sim types, so the stage rows text and resources tool text of Kerbal X on the pad were not captured before or after. What was done: the moved strings are the same expressions (warp label, Δv text, mass, amount, rate rule) and are covered by hand-value tests; offline compile OK. The Unity stack's tile tint rule is still its own copy (`StageTileBuilder.TintFor`), mirrored in `StageStackView.TintFor`; not moved.

**Godot harness** (outputs in `<scratchpad>/after`; screenshots viewed).
- `launch`: sim numbers identical to the baseline (altitude 3895.4942 m, vertical 264.8431 m/s, stage 6, 70 parts). Frame mean 8.712 ms before, 8.786 ms after (the first try, before the warp bar skipped unchanged looks, gave 10.965). `navball` orbit: both holds pass, offsets 0.225 and 0.309 px before and after, tabs 090 and 000.
- `staging` (Kerbal X): 361 frames compared, 0 mismatches; 8 cards = 8 rows. First request: active card moves from stage 7 to 6, stage 7's tiles 2 to 1. Second: stage 6 fires, its card is gone (8 to 7 cards), active becomes stage 5. Stage 7 shows 3264 m/s on the pad and falls as it burns (3154 later); `staging-before.png`, `staging-after-1.png`, `staging-after-2.png`, `harness-staging.png`.
- `warp` orbit: 10x, forward 20x, back 10x, 5x; UT per simulated second 10, 20, 10, 5; bar text "warp 10x rails" and so on, current button lit (`warp-10x.png`). Pad: 100x refused (warp 1, refused 100, bar "warp 1x   100x refused here", `warp-refused.png`), then 5x accepted and the refusal cleared.
- `resources`: 587 frames compared, 0 mismatches against `ResourceSummary`; liquid fuel 8280.0 at 0.5 s, 7547.4 at 10 s, shown rates -81.4/s (liquid fuel) and -99.5/s (oxidizer); rail: Resources enabled, five disabled, each tooltip names a roadmap step (`resources-open.png`).
Seen in the screenshots: cards with Δv and the atlas icons (engine, decouplers, chute) upright, the next-to-fire card outlined with a glow, burning engines tinted orange, the fuel bar under the active card's Δv, the pill bar with the lit rate, the tool rail with the disabled entries dimmed, the resources panel below the altitude readout with tinted bars.

**Not done / not checked.** Unity before/after text (above). A hand calculation of one Kerbal X stage's Δv from its part configs (the sim's number is displayed, and compared to itself). Clicking a card to stage (Unity does not support it either). A run at another UI scale or accent. Windows only. The warp bar's menu glyph is decoration. Whole-vessel/this-stage toggle of the resources panel is drawn but its "this stage" mode was not exercised by the harness.
