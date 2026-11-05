# 1486 task

1. `sim/Presentation/TickHealth.cs`: `TickHealthState`, `TickHealthFilter` (`Raw`, `Update(now, raw)`, `Reset`, `HoldSeconds` 0.5). Licence header.
2. `FlightReadouts.SetTickHealth(state, actual, target)`: date and warp colours from `UiTheme.Text/Warning/Danger`, panel tooltip from `#PERI_hud_tick_*`; writes only on a state or one-decimal rate change. Status panel mouse filter `Pass`.
3. `Hud`: filter plus clock advanced in `Tick`, fed in `Refresh` from the session's `PhysicsTicksStretched`, `PhysicsTimeSlowed`, `PhysicsActualRate`, `PhysicsTargetRate`.
4. Three keys in all 7 `data/Strings/*.cfg`.
5. Tests `TickHealthFilterTests`: raw ranking, immediate worsening, 0.5 s hold, relapse restart, flicker gives one change, step down through stretched, reset.
6. Harness: `WarpCheck.TickHealth.cs` (`-harness warp -site orbit -tick-health`), `StepDelta` used by the harness step in `Boot.cs`; photos per colour.
7. `docs/00-project-plan.md`, plan Outcome.

Acceptance: quick tier green, harness phases pass, solution and `godot/` at 0 warnings.
