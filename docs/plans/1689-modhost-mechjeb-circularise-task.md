# 1689 task: modhost, the autopilot's circularisation

Plan: `1689-modhost-mechjeb-circularise.md`. Branch `1689-modhost-mechjeb-circularise` from `origin/experimental-native-modssupport`.

## Blocks
- [x] Re-run plan 1686's ascent on the head (2655b406) and read the report: apoapsis 80,003 m, periapsis -458 km, 3 stage requests, 204 exceptions.
- [x] Trace circularisation in the samples: the attitude loses torque at about 11,856 to 11,863 s; body rates frozen from 11,873 s; error 157 degrees.
- [ ] Confirm the cause (pod EC pool against the battery packs): per-part EC and vessel ids every 2 s from launch.
- [ ] Circularisation burn to a stable 80 km orbit.
- [ ] `Math.Sign(NaN)` on the pad (`_desired`, `OmegaTarget`, `_distance`, `attitudeError` NaN before lift-off).
- [ ] Mun landing with its landing guidance.
- [ ] Tests, quick tier, 0 new warnings, squash merge: not reached (no code changed on this branch; the docs are the only commit).

## Runs
Harness: `editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent` with `PERIAPSIS_MODHOST_NATIVE=1`,
`PERIAPSIS_MODHOST_NATIVE_MODS=MechJeb2,KerbalEngineer,TriggerTech,001_ToolbarControl,000_ClickThroughBlocker,StockAlarmClockDisabler`,
`PERIAPSIS_QUALITY=0`, `--audio-driver Dummy --max-fps 30`, temp `-saves`/`-content-settings`/`-game-settings`/`-out`, install copy
of the modded corpus with the stock `PartDatabase.cfg` added (the corpus has none; without it the parts lack drag data).

- Without `PERIAPSIS_MODHOST_NATIVE` the scenario stops at its native-layer check (run 1, expected).
- Run 2 (the plan's ascent): timed out at 600 s with no samples (the boot took most of the budget on the loaded machine; see the plan).
- Run 3 (with `PERIAPSIS_MODHOST_WATCHDOG=5`): the ascent ran. Samples from t = 11,694 s (launch at 11,687 s) to 12,087 s.
  Apoapsis 80,043 m at about 11,801 s with throttle cut; stage requests at 11,705 s, 11,721 s, 11,740 s (each one stage, from
  `MechJebModuleStagingController`). Attitude: error 6.6 degrees at 11,801 s; 0.005 rad/s damped rates to 11,850 s; from 11,863 s
  commanded Pitch/Yaw saturated and the rates frozen at (-0.026, 0.025, 0.001). Mod exceptions 204.
- Not sampled and needed for the cause: `ElectricCharge` per part, `PoolElectricCharge` of the controlled vessel, vessel id per part.
