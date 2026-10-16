# 321 - Godot HUD layout: clear centre, burn-timer arc, compact warp bar

**Status:** DONE (2026-10-17). Godot only (Unity is frozen, ADR-017); measured by the harness.

## Goal

Owner requests for the Godot flight HUD:

1. Keep the screen centre clear, it is the focus of the spacecraft: the navball a little left of centre, and the two top boxes (altitude / situation, and Ap / Pe / TWR / attitude / delta-v) split to the left and right of centre.
2. The navball bezel's left side is the throttle arc; the right side becomes a curved burn timer, driven by the shared `BurnInfo`, filling as the burn approaches and starting, draining as it completes, hidden with no manoeuvre node.
3. The time-warp element reduced to the current rate label between step-back and step-forward.

## Decisions

1. **Clear centre.** `UiTheme.CentreClearRegion`: the central 30 % of the width by 40 % of the height. No always-visible panel may intersect it. The navball is the one instrument allowed in it: a bottom-anchored 282 px instrument is 43 % of a 648 px screen, so no position keeps it out; it is instead moved `NavballShiftLeft` (150 px) left of the screen centre and its disc must leave the centre point clear. The board prompt follows it.
2. **Split boxes.** The altitude box ends one gap left of the region, the data box starts one gap right of it. The flight menu (it sat top left, where the altitude box now is) goes under the altitude box, right-aligned to it, and the heat line under the menu. On a narrow screen the altitude box drops under the status panel (still left of the region). The tool panels (resources, crew, docking, vessels, transfer) and the manoeuvre panel start under the boxes above them.
3. **Stage stack.** It sits right of the clear region. On a screen too narrow for its full width its cards narrow to `StageCardMinWidth` (150 px), and one that would reach up into the data box starts under it with its gaps closed (`Squeeze`).
4. **Burn-timer arc** (`BurnInfo.TimerArcFraction`, in `sim/Presentation`, so a head that draws it has the rule): while the burn has not started, `1 - countdown / 60 s` (0 a minute out, 1 at the burn start and until the engines have burned any delta-v); while it is under way, the delta-v still to fly over the burn's original delta-v (1 falling to 0). Null, and nothing drawn, with no node (`BurnBarModel.TimerArcFraction`). It is drawn from the bottom of the right bezel up, the mirror of the throttle arc, in the warning colour.
5. **Burn readout.** The vertical three-band bar of plan 270 is removed (the owner allowed it: the arc replaces it). The model still computes the bands. Its text lines (the short and staging cues, the countdown and burn time, or the burn's progress) stay, now right of the navball under the vertical-velocity readout, next to the arc.
6. **Warp bar.** Step-back, a fixed-width `WARP 10x` label, step-forward: no rate ladder, menu glyph or caption. A refused rate replaces the label (`10x refused`, warning colour) until the session's refusal memory ends (3 s). The width is fixed so the buttons never move. 170 px wide at scale 1 (limit `WarpBarMaxWidth` 190).

## Not done / differences

- The on-demand tool panels still open to the left of the stage stack, and the resources panel (270 px wide) then reaches into the clear region (1600 x 900: 998 to 1268 against a region ending at 1040). It is opened on purpose and was placed there before this plan; reported by `hud-layout` as informational.
- 1152 x 648 at UI scale 1.5 is a 768 x 432 logical screen, below any size the HUD fits (`HudMinLogicalWidth/Height` 960 x 540): the navball has to be clamped to the screen edge, and panels overlap each other (hold buttons, rail, warp bar). The centre rule still holds there and passes; the overlap rule and the navball's centre-point rule apply only on a supported size.
- The stage stack of an 8-stage craft is taller than the room on a very short screen; its cards close up but it can still run over the warp bar (as a too-tall stack always did).
- The vertical burn band bar (delta-v split by stage) is gone from the Godot HUD; the Unity head, frozen, keeps its own.

## Outcome (2026-10-17)

Harness runs, Kerbal X, `-saves`/settings in temp folders (no real save touched), all exit 0.

| Run | Result |
|---|---|
| `hud-layout` 1600 x 900, scale 1 | pass: 9 panels against the region x 560..1040, y 270..630, none intersect; altitude x 304..554, data x 1046..1296; navball centre (650, 748) = 800 - 150; warp bar 170 px (limit 190); no panel overlaps |
| `hud-layout` 1600 x 900, scale 1.5 | pass: region 560..1040 x 270..630, navball centre (575, 672) = 800 - 225; data box 1049..1424, stack 1111..1447 (cards narrowed, gaps closed), warp bar 254 px (limit 285); no overlaps |
| `hud-layout` 1152 x 648, scale 1 | pass: region 403..749 x 194..454; altitude drops under the status panel (still left of 403); data box 755..1005, stack 826..1050 under it; navball centre (426, 496); warp bar 170 px; no overlaps |
| `hud-layout` 1152 x 648, scale 1.5 | pass on the centre rule (stack 757..999 right of 749, data 758..); unsupported size (logical 768 x 432): navball clamped to the edge, 5 panel overlaps reported, not held |
| `manoeuvre` (`-site orbit`) | pass: 676 arc samples, 148 filling, 144 burning, largest difference from `BurnInfo.TimerArcFraction` 0 (limit 1e-6); the arc fell from 0.9986 at the burn start (499 m/s to fly) to 0.0076 (3.8 m/s); hidden once the node was flown; the countdown line `T-15:17.2` against node time less half the burn 917.2 / 917.16 s; final apoapsis within 0.23 %, periapsis 7e-7 of the plan |
| `warp` orbit | pass: step forward 1 to 2, 3, 4, 5, 10x, back to 5x: warp in force and label (`WARP 10x`) as clicked, UT per simulated second equal to the rate (within 5 %), bar 170 px, 2 buttons, buttons did not move |
| `warp` pad | pass: 2 to 5x, then 10x refused (session drops to 1x, label `10x refused`, refusal shown), then 2x accepted and the label back to `WARP 2x` |
| `navball` pad and orbit, `staging`, `input`, `launch` | exit 0 |

Shots looked at: `hud-layout-1600x900-s1.0.png`, `-s1.5.png`, `hud-layout-1152x648-s1.0.png`, `manoeuvre-arc-filling.png`, `manoeuvre-arc-burning.png`, `warp-10x.png`, `warp-refused.png` (crop), `harness-navball.png` (orbit).

Tests: `BurnTimerArc321Tests` (10 cases, values by hand). `dotnet test Periapsis.sln` once, install-backed: Periapsis.Data.Tests 1049 passed, Periapsis.Sim.Tests 767 passed, 0 failed.
