# 1873: the NFE reactor "Reactor has no fuel!" (cause measured: the harness's manual-control press, not the stand-in)

**Status:** on branch `1873-nfe-reactor-fuel` (from `1869-nf-ion-reactor`, worktree `C:/tmp/p1873-nf`). Committed locally, not pushed, not merged.
Fixed in the harness. The stand-in is unchanged. One open item (the automatic-control test, below).

## Diagnosis (measured)

The known-bugs entry (plan 1869) said the first fuel request had demand 0 with throttle 100, and that the time step or throttle was 0 on that call.
Both halves were wrong for this run:

- **The time step is not the cause.** Run 1 (`-harness editor-part-mods -mods-part-flight nfe-reactor-0625-1`, the brief's 60-mod list, `-mod-log info`)
  logged, at the first request: `[1873-DIAG] request part='nfe-reactor-0625-1' demand=0.000000E+000 flow=NO_FLOW own=10 tick=0.033333335 frame=1748 |
  enabled=True manual=True thr=0 burn=0 inputs=[EnrichedUranium r=4.35E-08]`. The tick (the mod's `TimeWarp.fixedDeltaTime`) is the physics tick, not 0.
- **The throttle is 0 and manual control is on.** The harness's 5 s press, in the JSON (`partFlight.rows`): `press Enable Reactor: ok`, then
  `press Enable Manual Control: ok`. SystemHeat's flight `Start` (public source, `ModuleSystemHeatFissionReactor.Start`) sets `CurrentReactorThrottle = 0`
  when `FirstLoad` is set, and `SetManualControl(true)` leaves the throttle alone. So the fuel request is `fuelThrottle * Ratio * timeStep = 0 * 4.35e-8 * 0.0333 = 0`.
- **The stand-in answers the request as the game does.** A zero request returns 0. The mod then reads `amount < 1e-13`, logs
  `Reactor has no fuel!` and calls `ReactorDeactivated()`. The `burn=0` in the dump is the same throttle.
- The original behaves the same: the shutdown is the mod's own code, and the game's `RequestResource` also returns 0 for a zero request. No stand-in
  change is needed. The "stand-in value that is 0" in the brief was the manual throttle, not a host value.

## Change

`godot/Scripts/Harness/Editor/EditorCheck.ModPartFlight.cs`: the harness's 5 s press of every enabled button skips `Enable Manual Control`, with a row
`press Enable Manual Control: skipped (manual control at throttle 0 shuts the reactor off, plan 1873)`. A player who wants manual control sets the
throttle first (the slider's minimum is `MinimumThrottle`, 10); the harness leaves the reactor on its automatic throttle, as a player who does not touch it does.
The skip is documented, not a stand-in change.

## Verification (harness, run 2)

`-harness editor-part-mods -mods-part-flight nfe-reactor-0625-1`, `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`, `--max-fps 30 --audio-driver Dummy`,
`--log-file` in the run folder, KSP-modtest install (read only), the brief's mod list (plus `Mk2Expansion`, which the brief lists).

| Time | EC pool (of 12070) | Reactor |
|---|---|---|
| 10 s | 9.73 | automatic, on |
| 20 s | 184.29 | on |
| 60 s | 1857.00 | on |

- `Reactor has no fuel!` appears 0 times in the log (run 1: once, then the reactor stayed off).
- The first request in run 2 (diagnostic line from run 2, before the diagnostic was removed): `demand=1.450000E-009`, `thr=100`, `enabled=True`,
  `manual=False`, the reactor's own fuel check passes every step; EnrichedUranium 10 falls at the rate the ratio and throttle give.
- **Not verified: SystemHeat loop temperatures.** The rows show `Loop ID=0, System Flux=-, System Temperature=-, Loop Temperature=-` at every sample.
  This craft carries no radiator or sink (plan 1863's `systemheat-sink-1` is not in this craft), so the loop has nothing to show. A run with the sink is
  still needed.

## Open

1. **Automatic-control unit test failed (unexplained, dropped).** A test that flew the reactor on automatic control and checked it stays on for 50 steps
   failed at step 0: `Enabled` was false while `fuelCheckPassed` was True, throttle 100, core 2.87 K, safety 1300, no `Reactor has no fuel!` line
   (the mod logs that through `Utils.Log`, which the test does not capture). Candidates not checked: the waste-storage `CheckFull` early return (which
   leaves `fuelCheckPassed` True), a module state reload after `ReplaceInventory`, and the emergency shutdown. The test and its helpers were removed; the
   existing `Reactor_modules_run_from_the_dll` test is unchanged. Re-add with the cause found.
2. **Unit tests cannot run against the KSP-modtest install.** Every `ModCorpusFact` test that flies a mod part copies only the mod folders, but
   `FlightSessionRequest.InstallRoot` is the corpus root, so the flight writes the mods' settings into the install (KerbalEngineer, MechJeb2, SCANsat,
   TriggerTech KerbalAlarmClock, ModuleManager ConfigCache/ConfigSHA; the guard reports them). A private copy with `KSP_x64_Data` is needed to run them
   (the copy without it fails at `BootstrapData` with `sharedassets9.assets not found`). Run-time writes into the owner's install were made by this plan's
   runs; the files are listed in the report.
3. **Heat readouts** (see Verification): run with `systemheat-sink-1` on the craft.

## Tests

- Quick tier: see the commit message and the report for the `Passed!` counts.
- Build: `dotnet build godot/Periapsis.Godot.csproj` 0 warnings, 0 errors.
- No new unit tests: the two added tests failed (Open 1) and were removed.
