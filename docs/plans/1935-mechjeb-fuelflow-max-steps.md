# 1935: MechJeb's FuelFlowSimulation "hit max steps" is not a regression of this branch (findings, no code change)

Branch `1935-mechjeb-fuelflow-max-steps`, from `origin/experimental-native-modssupport` (0fe32cb7). Not pushed.

## Question

Plan 1933's ascent logged 16 `FuelFlowSimulation hit max steps of 100 steps` exceptions (MechJebLib, `SimulateStage`). The brief suspected a regression
between `61ef05e3` (plan 1927: 0 mod exceptions) and the head, from plans 1928, 1930/1925 or 1931.

## Runs (one at a time, `C:\tmp\p1935-runs`, deleted at the end)

Same command for both: `editor-part-mods -mods-flight-computers -mods-autopilot ascent -ascent-until 12400`, `Kerbal X.craft`, the 55-entry mod list of
plan 1891, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` the same list, `PERIAPSIS_HARNESS_STALL_S=600`,
`PERIAPSIS_FAULT_SITES=1`, `--max-fps 30 --audio-driver Dummy`, fresh `-saves` and `-content-settings`, `--log-file` in the run's `out`.

| Run | Code | Exit | Harness JSON (`passed`, `modExceptions`) | Apoapsis / periapsis (m) | `hit max steps` lines in `godot.log` | `NullReferenceException` lines |
|---|---|---|---|---|---|---|
| base | `61ef05e3` | 0 | true, **1** | 80,118 / 79,399 | **20** | 1 |
| head | `0fe32cb7` | 0 | true, **0** | 80,122 / 79,495 | **16** | 0 |

## What this shows

1. **The max-steps exceptions are not new.** They are in the base run too, at 61ef05e3, which is before plans 1928, 1925, 1930 and 1931. None of
   those commits introduced them, so there is no bisect target: the bisect would end at the base itself. The counts (20 and 16) are run-to-run noise
   of the same condition, not a fix or a regression.
2. **The 0 in the harness digest does not count these lines.** The digest's count (`modExceptions`) is fed only by the host's own log path
   (`NativeModuleProvider`'s `LogLineIsFirstOfGroup`). MechJeb2 logs its caught exceptions itself
   (`[MechJeb2] Exception in MechJebLib.FuelFlowSimulation...`), and those lines are not counted. So "0 mod exceptions" in the JSON is not "no
   exception in the log". The base's 1 counted exception is the `NullReferenceException` line (1 in the log), which is gone at head.
3. **The brief's premise "ascent passes with 0 mod exceptions" is already met at head by the harness's own count.** It is not met by the log text.
4. The max-steps exceptions mean MechJeb's fuel-flow simulation does not finish a stage inside 100 steps. That is a real modelling gap in the stand-ins
   (a part's resources, mass, engine module or crossfeed read by the simulation), and it exists at 61ef05e3 as well. Finding its cause needs a
   measured read of the simulation's inputs for one stage (not done here), and it is not what plans 1928/1931 changed.

## The missing `out` folder of plan 1933's ascent1

The harness code has no path that deletes a run's `out` folder (`godot/Scripts/Harness`: no `Directory.Delete` or `DeleteDirectory`; the watchdog
only ends the process). Both runs here wrote their report and log to `out` in full. The loss is therefore external to the harness (a cleanup of the
run folder while the run was alive, or of the temp root by another process), not a code fault of ours. Not established beyond that.

## Open

- Count the digest's undercount: the mod's own `Exception in ...` log lines should count (or the harness should report them beside the digest),
  so that "0 mod exceptions" means no exception in the log. A separate plan.
- The max-steps cause: a measured per-stage read of the fuel-flow simulation's inputs (resources, mass, engine modules, crossfeed) on the base run.
