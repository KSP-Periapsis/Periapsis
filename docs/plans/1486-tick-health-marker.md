# Plan 1486: the warp and date marker shows physics tick health

**Branch:** `1486-tick-health-marker`. **Status:** implemented.

## Goal

Owner (2026-11-04, plan 1485 section 4): the marker at the top left that holds the warp rate and the date turns **yellow while physics ticks are stretched** (physics warp holds its rate with doubled ticks) and **red when sim time runs slower than the chosen rate** (time is dropped). Otherwise it keeps its normal colour. Its tooltip gives the rate actually run against the chosen one.

## 1. Design

- **State** (`sim/Presentation/TickHealth.cs`, pure, no engine): `TickHealthState` (Normal, Stretched, Slowed, ordered by severity) and `TickHealthFilter`. `Raw(stretched, slowed)` is slowed over stretched over normal (from `PhysicsTicksStretched` and `PhysicsTimeSlowed`, plan 1485). `Update(nowSeconds, raw)` shows a worse state at once and an equal or better one only after the raw state has stayed better for `HoldSeconds` = 0.5 s (a relapse restarts the hold; slowed steps down through stretched). The caller gives the clock, so the logic is testable without time.
- **Head.** `Hud` owns the filter and a clock that `Hud.Tick(delta)` advances (the frame's real time; the harness passes its step). Each `Hud.Refresh` feeds the filter and calls `FlightReadouts.SetTickHealth(state, actualRate, targetRate)`.
- **Marker.** The "marker" is the status panel (stage, date, warp). The date and warp values take `UiTheme.Warning` (yellow) or `UiTheme.Danger` (red), else `UiTheme.Text`; both tones already exist, nothing is hard-coded. The panel's tooltip reads the rates (`PhysicsActualRate`, `PhysicsTargetRate`, one decimal) through three keys per language: `#PERI_hud_tick_ok`, `#PERI_hud_tick_stretched`, `#PERI_hud_tick_slowed` (all 7 shipped languages). The panel's mouse filter is `Pass` so the tooltip shows.
- **Per-frame cost.** `SetTickHealth` returns before touching a node unless the state changed or a one-decimal rate changed: colour overrides are written only on a state change, the tooltip string only when its text would change. In the normal state a frame costs two integer roundings and compares.
- The 1485 smoothed actual rate lags about a second, so after a slow spell the tooltip's actual rate briefly reads above the chosen one while the marker has already recovered.

## 2. Files

| File | Change |
|---|---|
| `sim/Presentation/TickHealth.cs` | new: state enum and hysteresis filter |
| `godot/Scripts/Ui/FlightReadouts.cs` | `SetTickHealth`, `TickState`, `MarkerColour`, `MarkerTooltip`, tooltip-capable status panel |
| `godot/Scripts/Hud.cs` | filter and clock, call in `Refresh` |
| `data/Strings/*.cfg` (7) | three tooltip keys each |
| `godot/Scripts/Harness/Flight/WarpCheck.TickHealth.cs`, `WarpCheck.cs`, `Boot.cs` | `-harness warp -site orbit -tick-health` phases; the harness step takes the check's frame time |
| `tests/Periapsis.Sim.Tests/TickHealthFilterTests.cs` | new, 11 tests |

## 3. Verification

Quick tier; `-harness warp -site orbit -tick-health --max-fps 30` (temp saves and settings, low quality): phase 1 at 1x with one tick a frame (normal), phase 2 at 5x with 30 ms frames (stretched, yellow), phase 3 at 5x with 60 ms frames (slowed, red, actual rate under 0.9 of the chosen one), phase 4 back at 1x (still red 0.3 s later, normal after 0.9 s). Each of the first three phases saves a photo of the HUD.

## 4. Outcome (2026-11-05)

Built as designed. Quick tier: Data 1250 passed, Sim 5578 passed (1 skipped, existing), including 11 new `TickHealthFilterTests`. Harness `tick-health` phases all pass (see the JSON `tickHealth` list): normal, stretched (tooltip "4.4x of the chosen 5x"), slowed ("3.4x of the chosen 5x"), recovery (red at 0.3 s, normal at 0.9 s). `dotnet build godot/Periapsis.Godot.csproj` 0 warnings. Photos: `tick-health-normal.png`, `tick-health-stretched.png`, `tick-health-slowed.png`.
