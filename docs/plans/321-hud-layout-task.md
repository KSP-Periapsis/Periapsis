# 321 task - Godot HUD layout: clear centre, burn-timer arc, compact warp bar

Read `docs/plans/321-hud-layout.md`, `AGENTS.md`, `docs/plans/godot/README.md` (step 4 Look), plans 266, 267, 270, 308 Outcomes. Branch `321-hud-layout`. Unity is frozen (ADR-017): no edits under `unity/`.

1. Shared rule. `sim/Presentation/BurnInfo.cs`: `ArcApproachSeconds` (60), `TimerArcFraction(burning, countdown, remainingDv, originalDv)`; `BurnBarModel.TimerArcFraction` (null with no node). Test `tests/Periapsis.Sim.Tests/BurnTimerArc321Tests.cs`.
2. Theme (`Ui/UiTheme.cs`): `CentreClearWidthFraction` / `CentreClearHeightFraction` / `CentreClearRegion`, `NavballShiftLeft`, `BurnArc`, `WarpLabelWidth`, `WarpBarMaxWidth`, `StageCardMinWidth`, `HudMinLogicalWidth/Height`; the burn bar's band-bar constants and `FlightMenuLeft` are gone.
3. Navball: `Ui/NavballView.cs` draws the burn arc on the right bezel (mirror of the throttle arc), `SetBurnArc`, `BurnArcFraction`, `OuterRadiusPixels`. `Hud.Refresh` feeds it from `BurnBar.Model.TimerArcFraction`.
4. Burn readout: `Ui/BurnBar.cs` is now the text lines only (cues, countdown, burn time), right of the navball under the vertical-velocity readout.
5. Warp bar: `Ui/TimeWarpBar.cs` is step-back, a fixed-width `WARP 10x` label, step-forward; a refused rate replaces the label (`10x refused`) until the session forgets it.
6. Layout: `Ui/FlightReadouts.PlacePanels` (altitude ends left of the clear region, data box starts right of it; the altitude box drops under the status panel on a narrow screen), `Hud.Place` (navball shifted left, flight menu under the altitude box, heat line under the menu, stage stack cards narrowed to a floor and its gaps closed to clear the data box, tool panels and manoeuvre panel start under the boxes above them), `Ui/StageStackView.cs` (`SetCardWidth`, `Squeeze`, `NaturalHeight`).
7. Harness: new scenario `hud-layout` (`HudLayoutCheck.cs`, wired in `Boot.cs` and `Harness.cs`); `WarpCheck.cs` rewritten for the two-button bar; `Map/ManoeuvreCheck.cs` compares the arc with the shared rule every 0.25 s through the approach and the burn.
8. Docs: `godot/README.md` (warp, manoeuvre rows, new `hud-layout` row, scenario list), `docs/plans/godot/README.md` (time-warp note).
9. Run `hud-layout` at 1600 x 900 and 1152 x 648, UI scale 1 and 1.5; `warp` (orbit and pad), `navball` (pad and orbit), `staging`, `input`, `launch`, `manoeuvre` (Kerbal X, `-site orbit`); view the screenshots; then `dotnet test Periapsis.sln` once with `PERIAPSIS_KSP_INSTALL` set.
