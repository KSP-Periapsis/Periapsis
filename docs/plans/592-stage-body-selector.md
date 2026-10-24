# 592 - Body and altitude choice for the editor's stage readout

Owner request 2026-10-24: a dropdown in the vessel editor's staging panel for the body the thrust-to-weight is for (a Mun lander), as the original's delta-v panel has.

## Design

- `EditorBodyChoice` (sim): name, mu, radius and atmosphere of every body that orbits another (home body first), read from the generated body config text. Names are the install's own. Surface gravity is mu / r^2; `PressureAtm(altitude)` is the atmosphere's static pressure (0 for an airless body or above the atmosphere).
- `EditorCondition`: Sea level, 1, 5, 10, 20 km, Vacuum.
- `EditorStageAnalysis.Analyse` and `StageWalk.Walk` / `StageBurn.Run` take an optional `ambientPressureAtm`: the stage Isp (delta-v) and the thrust (TWR) are read at that pressure. Null keeps the old behaviour (vacuum Isp, TWR at 1 atm) so every other caller is unchanged. `VacuumThrustToWeightRatio` stays vacuum.
- `EditorStaging.Choose(body, condition)` holds the choice for the editor session (global to the editor, not saved in the craft; the original keeps it in the app, not the craft). `Sync` reports a change so the cards rebuild. Default: the home body at sea level, so the home-body cards now read the sea-level Isp delta-v (a little under the vacuum figure) like the original's default.
- Godot: two `OptionButton`s under the staging column's caption (`EditorStagingColumn.BodyChoice`, `ConditionChoice`); the bodies come from `VesselEditor.BodyConfigText` (the bootstrap's `StockBodiesConfigText`).

## Outcome

- Tests (`EditorBodyChoice592Tests`, Kerbal X from the install): lander TWR on the Mun in vacuum 13.317 against 2.211 on the home body (gravity ratio 6.024, exact within 0.1 %); Mun delta-v 6662.4 m/s at sea level and in vacuum (airless), the home body 4384.3 m/s at sea level against 6662.4 in vacuum.
- Harness `editor-staging`: default Kerbin / Sea level reads "dV 667  TWR 2.4"; Mun / Vacuum reads "dV 781  TWR 16.7"; the existing checks pass (the card dV check now compares with the sea-level analysis). Screenshot: `editor-staging-mun.png`.
