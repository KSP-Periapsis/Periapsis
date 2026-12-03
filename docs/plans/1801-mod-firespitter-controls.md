# Plan 1801: the Firespitter biplane's controls (brake, wheel torques, boot report; propeller and alternator open)

**Branch:** `mod-firespitter-7` (from `experimental-native-modssupport` at `5a023038`). **Follows:** plans 1484, 1794, 1799 (the biplane rolls; its brake, steering, propeller and alternator were open).
**Provenance:** the mod's behaviour is run from its own DLL (`FSwheel`, `FSplanePropellerSpinner`, `FSalternator`, `FSengine`); none is re-implemented. The mod's published source was read as text (snjo/Firespitter, `wheel/FSwheel.cs`, `engine/FSplanePropellerSpinner.cs`, `engine/FSalternator.cs`) to learn which controls each module reads. No decompiled code was read. Numbers are measured on the modded copy (`C:\tmp\fs7-modtest`, reference `PartDatabase.cfg`).

## 1. Goal

From 1799's open list, five items, all generic (no mod names in core):

1. The brake key reaches the DLL wheels the way the original does, and the 1.1 g stop at zero throttle is explained.
2. Steering of DLL wheels.
3. The propeller spinner's current RPM (0) and its spin.
4. The alternator (inert; the EC does not rise with the engine running).
5. The data-layer boot report counts a module a loaded DLL supplies as supported.

## 2. Change

- **Brake** (`modhost/Runtime/NativeModuleProvider.cs`, `SetWheelBrakes`): when the sim's brake state (`ExternalVesselState.WheelBrake`, the brake key or the latch) changes, the host invokes the Brake On or Brake Off event of every module of a DLL wheel part (FSwheel's `brakesOnEvent`, `brakesOffEvent`). Only changes are sent. Called from the per-vessel update next to the wheel throttle.
- **Torque units** (`NativeModuleProvider.TakeWheelDrives`): the collider's motor and brake torques are kN m (plan 1484's unit); they are now passed to the sim as N m (x 1000). Before, a 15 kN m brake was a 27 N brake force.
- **Boot report** (`data/Parts/ModuleSupport.cs`, `BootLines`; `sim/World/ExternalModules.cs`, the `Provider` setter): a static `ExternallySupplied` predicate, set with the provider the way `ExternallyKept` is; `BootLines` skips a module the predicate says a DLL supplies.
- **Reverted, not kept:** an attempt to brake through the `BrakesAction` (the group action), which the host invoked without the flag changing (Section 3).

## 3. Measurements

Harness: `-harness physics-rate -rate-script runway-brake|runway-coast -rate-seconds 45 -site runway -craft tools/bench/firespitter-biplane.craft -physics-hz 30 -mods Firespitter -install C:\tmp\fs7-modtest`, `--max-fps 30 --audio-driver Dummy`, background.

| Run | maxSpeed | brake at | stopped at |
|---|---|---|---|
| Before (5a023038), runway-brake | 30.7 m/s | 15.11 s | 17.91 s |
| Before, runway-coast (control) | 30.7 m/s | 15.06 s | 17.86 s |
| After (brake events, kN m), runway-brake | 30.7 m/s | 15.10 s | 17.90 s |
| After, runway-coast | 30.7 m/s | 15.08 s | 17.88 s |

- **The brake now reaches the mod.** `brakesEngaged` reads True in 416 samples of the trace after the events are sent (before: 0 True samples). The mod's `brakeTorque` rises from 0 toward its target 15 (the trace reads 1.2 and 1.4 kN m during the first seconds of the hold; the mod's ramp is `brakeSpeed` 0.5 times `TimeWarp.deltaTime` per update).
- **The brake still changes nothing measurable.** Stop time equals the control to 0.02 s. The wheels stay grounded through the stop (`ground=True` in every sample), so the sim's wheel brake is not what limits the stop.
- **The Brakes action does not work through the host.** Its `BrakesAction` was invoked (its group is `Brakes`, no exception), and `brakesEngaged` stayed False. The events set it.
- **The 1.1 g stop is not explained.** The throttle cut alone stops 30 m/s in 2.8 s (10.7 m/s^2, about 1.1 g). A friction limit of 0.8 would allow about 7.9 m/s^2 on the wheels; the hull contact's static friction (1.2, plan 1799) would allow 11.8 m/s^2, which is the closest match. Not confirmed: the per-element contact forces are not exposed to the harness. Open.
- **Steering: not implemented.** FSwheel reads `vessel.ctrlState.wheelThrottle` and `mainThrottle` only (from its source); it does not read `wheelSteer` and sets no steer angle. The gear has no steering input from the mod, so nothing is passed. Not changed.
- **Propeller (item 3): not fixed.** Per the mod's source, a spinner bound to an FSengine takes `currentRPM = engine.RPM / maxRPM`. Measured: the spinner's engine wrapper is the live FSengine (the same object, RPM 560 of 600); the part is ACTIVE and the module enabled; yet `targetRPM` and `currentRPM` read 0 for the whole run. The spinner's per-step code runs (the part is active), so the cause is inside the mod's update path or in a field the stand-in does not hold. Open.
- **Alternator (item 4): not fixed.** The alternator charges with `part.RequestResource(ElectricCharge, -chargeRate x RPM)` in `OnFixedUpdate`, and the host honours negative requests (`RequestPartResource`). Its engine wrapper field was not found under the name the mod's source suggests, and the EC was not sampled. Open.
- **Boot report (item 5): done.** The harness logs of the runs above print no `is not supported` line for `FSwheel` (before: `Module FSwheel is not supported and stays inert on 8 part(s)`).
- **Stock checks:** see Section 5.

## 4. Open

- The 1.1 g stop at zero throttle (Section 3): the source is not identified (hull contact friction is the candidate).
- Steering of the biplane gear: the mod does not steer it; the original's steering for this gear is not known from the source.
- Propeller current RPM 0 with the engine running (item 3).
- Alternator inert (item 4).
- Screenshots of the biplane turning on the runway (no steering) and of the spinning propeller (current RPM 0): not taken.

## 5. Checks

| Check | Result |
|---|---|
| Biplane, runway, full throttle (`runway`, 16 s) | maxSpeed 36.4 m/s (plan 1799: 36), no bounce, height above wheels 0.07 m; 23 m/s at 14 s with the sun at 80 degrees (`C:\tmp\fs7-shots\biplane-runway-roll-sun80.png`) |
| Stock Aeris 4A, runway, reference install (`runway`, 20 s) | maxSpeed 139.6 m/s, 14.49 s to 100 m/s (expected 131 to 141 m/s) |
| Kerbal X, pad-idle, reference install | altitude 13.7071 m before and after |
| Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`) | Data 1,324 passed, ModHost 111 passed, Sim 6,187 passed (1 skipped), three `Passed!` lines |
| Warnings | 0 errors and 0 warnings for `Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental` |
| Pictures (`C:\tmp\fs7-shots`) | `biplane-runway-roll-sun80.png` (the biplane on the centre line), `biplane-runway-brake-end.png` (after the brake run), `kerbalx-pad-idle.png` |

Not taken: a picture of the biplane turning (no steering) and a two-frame picture of a spinning propeller (current RPM 0).

## 6. Outcome

Partly done. The brake key now reaches the mod's wheels (through the mod's own Brake On and Brake Off events, which set `brakesEngaged`), the collider's torques are in N m, and the data-layer boot report no longer lists a module a loaded DLL runs. The brake's effect on the stop is still zero, so the stop's cause is open. Steering, the propeller and the alternator are not fixed: their causes were narrowed (Section 3) but not found.
