# Plan 1494: the physics tick follows what the flight needs (high and low rate)

**Branch:** `1494-dynamic-physics-rate`. **Status:** implemented (owner approved the decisions below on 2026-11-05).

## Goal

Plan 1485 put physics on a fixed tick (50 Hz). The owner reported that 50 Hz kills performance on this laptop. The cost of the simulation is per tick, so the tick runs fast only where accuracy matters and slow in empty space.

## Owner decisions (2026-11-05)

- Two settings, Settings > General: **high** rate (default 30 Hz) and **low** rate (default 10 Hz). Steps offered: 5, 10, 15, 20, 30, 50, 60, 100, 120 Hz; the file range is 5 to 120 Hz. Low never exceeds high: raising low past high moves high up, lowering high below low moves low down. Equal values are a fixed rate. No guard against extremes (for experiments); what happens at the ends is recorded below. Seven languages. `-physics-hz` sets both, `-physics-hz-high` and `-physics-hz-low` one each. The single `PhysicsSettings.TickHz` is gone (no settings compatibility).
- **High** rate when: any ground or surface contact (wheels, legs, landed, pad, splashed), another craft within about 200 m (docking, decoupling, EVA near a craft), in an atmosphere, and for short events (RCS firing, a stage press or decoupling, player attitude or translation input, an engine spool change). **Low** in vacuum with no contact and nothing near.
- Up at once when a reason appears; down only after about 3 s without one; the tick length changes only between ticks. The current rate is exposed on the session. 1485's stretched and slowed state, and plan 1486's `PhysicsTicksStretched`, `PhysicsTimeSlowed`, `PhysicsTargetRate`, `PhysicsActualRate`, keep their names and meanings.
- Stability assist stays stable at the low rate; so does any other feedback loop tuned to a fixed step.
- Owner observation (labelled): at 30 Hz the Aeris 4A ran Mach 1 along the runway without problems.

## Design

- `PhysicsSettings` (`data/`): `TickHighHz`, `TickLowHz`, `SetTickHighHz`/`SetTickLowHz` (the crossing rule), `Of(high, low)`, options list, 5 to 120 Hz. The store writes each only when it differs from its default; a hand-edited file with low above high reads with low lowered to high.
- `PhysicsTick` (`sim/Time`): default high 30, low 10, range 5 to 120; `DefaultHz` (a session given no rates runs fixed at it) is the high default.
- `PhysicsRate.cs` (`sim/Presentation`, pure): `PhysicsRateInputs`, `PhysicsRateReason` (flags: Surface, NearCraft, Atmosphere, Rcs, Staging, Input, EngineSpool, Hover), `PhysicsRateSelector.Reasons` and `IsNearSurface`, `PhysicsRateGovernor` (hysteresis, hold 3 s of real time, fixed when the rates are equal, a log of the last 64 changes).
- `DemoFreePlaySession.PhysicsRate.cs` reads the inputs at the head of `StepFrame` (cheap: flags, one distance loop over the already unpacked vessels, the height above the ground four times a second at most) and `PhysicsClock.SetTickSeconds` sets the tick for that frame's ticks. Added to the owner's list because a fixed low rate would otherwise miss it: **near surface** (a descent that reaches the ground within 5 s, 100 m floor) and **hover** (a feedback loop on the climb rate). Surface contact is `IsLanded`, splashed, loaded wheel or hull contact.
- `PhysicsClock`: the tick is settable between frames; the per-frame tick cap is counted in high-rate ticks (so a long low-rate tick under physics warp is not reported as stretched while the frame fits), at least 2; the real-time catch-up cap is `max(0.1 s, 2 ticks)` (a 5 Hz tick is 0.2 s).
- **Feedback loops at the low rate.** No gain scaling was needed: `FlightSession.AdvancePowered` already integrates in substeps of at most `PhysicsMaxStep` (0.05 s) and the attitude controller (reaction wheels, RCS, gimbal, control surfaces) runs inside those substeps, so a 5 Hz tick (0.2 s) is four substeps of the same stability as a 20 Hz tick; only the hold target and the controls are constant over a tick. The ground contact solver has its own internal substep and always runs at the high rate. The hover controller is a per-step loop, so it is a reason for the high rate.
- Harness: a harness frame is 1/high-rate seconds (`Harness.FixedStepSeconds`); the clock gives one tick per frame while the rate is high. `-harness physics-rate` (new, `PhysicsRateCheck`) runs the player's loop with a driver and writes cost, ticks per second, the profile and every rate change; scripts `launch`, `idle`, `orbit` (checks the 3 s drop, the rise in the frame the key is read, the second drop) and `runway` (plane to Mach 1 or lift-off).

## Measurement (this laptop, shared with other agents, so single runs are noisy; PERIAPSIS_QUALITY=0, PERIAPSIS_FRAME_PROF=1, no frame cap, the window renders at about 60 fps)

`-harness physics-rate -rate-script idle` on the pad, 20 s, mean ms per frame (scope `session-step` = all ticks of the frame). Baseline = commit 7feecbdb (before 1485), one `Step` per frame, a trimmed copy of the driver.

| Craft | Run | session-step | process frame | wall frame |
|---|---|---|---|---|
| Kerbal 1 | baseline 7feecbdb | 1.36 | 2.99 | 16.7 |
| Kerbal 1 | 30 Hz | 0.54 | 2.38 | 16.7 |
| Kerbal 1 | 50 Hz | 1.23 | 3.41 | 16.7 |
| 600 parts | baseline 7feecbdb | 2.50, 2.45 | 6.82, 6.81 | 18.0, 17.7 |
| 600 parts | 30 Hz | 3.00, 1.68 | 9.24, 6.42 | 25.3, 18.6 |
| 600 parts | 50 Hz | 5.68 | 12.23 | 29.1 |

- The cost is the ticks: per tick the 600-part craft costs 2.5 to 3.2 ms (baseline 2.45 ms per step), so 50 Hz costs 1.65 times what 30 Hz does and 10 Hz a third. A 600-part craft at 50 Hz spends 5.7 ms of every frame in the simulation, against 1.7 ms at 30 Hz.
- **1485 added no cost beyond the extra ticks.** The first 30 Hz run (3.0 ms, 25 ms wall) was the machine being busy (every unrelated scope, `effects`, `hud-update` and `sound`, was 25 to 40 % slower in that run too); repeated back to back the 30 Hz branch and the baseline agree: process frame 6.42 against 6.81 ms, `pose-nodes` 3.95 against 3.59 ms (about 10 %, inside the run-to-run spread seen here; the blend moves no node that a step per frame did not). `PoseBlend.Capture` is a loop over the vessels and bodies (a few vessels): not measurable. Nothing to fix.
- Conclusion: 30 Hz as the high default and 10 Hz low is right for this laptop; at 10 Hz the simulation of that craft costs about 0.6 ms a frame.

## Checks

| Check | Result |
|---|---|
| Aeris 4A, `-site runway`, full throttle and one stage press, to 340 m/s (`runway` script), 30 / 50 / dynamic 30-10 Hz, 5 Hz and 120 Hz for the ends | Mach 1 at 27.4 s in each; time to 100 m/s 12.45 / 12.43 / 12.51 s (5 Hz 12.21, 120 Hz 12.39); heading drift 8.1 / 8.4 / 8.1 degrees (the plane's own yaw with no input), no bounce (rise of the centre of mass over the wheels 0 / 0.02 / 0.03 m). The dynamic run never left 30 Hz (surface, then atmosphere): 0 rate changes. |
| Same, nose up from 150 m/s (lift-off) | lift-off speed 153.5 / 153.7 / 153.5 m/s at 30 / 50 / dynamic (5 Hz 155.5, 120 Hz 153.5): within 1.5 %, bound 10 % |
| Docking approach (`DynamicPhysicsRateFlightTests`, an orbital pair) | separation 40 m and 150 m: high with NearCraft; 250 m and 1000 m: low |
| Rate goes up and down (`-harness physics-rate -rate-script orbit -site orbit`, Kerbal 1) | passed: drop to low after the 3 s hold, rise in the frame the pitch key is read (reason Input), drop again 3 s after release; 3 changes in 16 s. Unit test of the same with the transition log (`Coasting_in_empty_space...`) |
| SAS (`HoldFlight`: 40 degrees off prograde, hold on, 120 s) with the strongest stock wheel (40 kN.m, a 4 kg tank) and with a weak wheel on a heavy craft | settles under 1 degree after 2.8 s at 50 Hz, 2.9 s at 10 Hz and 30/10, 3.2 s at 5 Hz; never swings out again (largest later error 0.97 degrees); no gain change needed |
| Long vacuum burn, 25 s full throttle in orbit, 30/10 Hz (ran at 10 Hz from 3 s) against fixed 50 Hz | speed 3645.84 m/s, difference 0.44 m/s (0.012 %), position 4.3 m of 91 km, same mass and sim time (bound 10 %) |
| At the ends | 5 Hz: SAS settles 0.4 s later (two ticks of latency), the plane's runway run is within 1.5 %, nothing broke. 120 Hz: nothing to report except cost (a tick is 8.3 ms of budget). The 5 Hz tick is 0.2 s, longer than the 0.05 s substep cap: the integrators split it in four; the catch-up cap becomes 0.4 s. |
| `tick-smooth` at the new defaults | passed (p95 step 0.0002, 0.0004, 0.0006; UT over real 0.997, 0.984, 0.999) |
| `pad-idle`, `launch` (Kerbal X) | exit 0, 30 Hz, 0 rate changes |

## Not done / known limits

- Servos, rotors and gimbal visuals move in tick steps (no interpolation of parts, as in 1485): a servo moving in vacuum at 10 Hz looks choppy. Not made a reason for the high rate (not in the owner's list); say so if it is wanted.
- A piece of debris within 200 m keeps the high rate (it counts as a craft); it ends when it leaves or after pack range.
- Under physics warp the tick is multiplied by the clock as in 1485; the high rate is chosen from the same reasons.

## Files

`data/Settings/PhysicsSettings.cs`, `GameSettingsStore.cs`; `sim/Time/PhysicsTick.cs`; `sim/Presentation/PhysicsRate.cs`, `PhysicsClock.cs`, `DemoFreePlaySession.PhysicsRate.cs`, `DemoFreePlaySession.PhysicsClock.cs`, `FlightSessionBootstrap.cs`; `godot/Scripts/Boot.cs`, `Settings/SettingsService.cs`, `Ui/SettingsGeneralPage.cs`, `Harness/Harness.cs`, `Harness/Flight/PhysicsRateCheck.cs`; `data/Strings/*.cfg` (7); tests `DynamicPhysicsRateTests`, `DynamicPhysicsRateFlightTests`, `PhysicsSettingsTests`, `PhysicsClockTests`; docs `AGENTS.md`, `docs/09`, `godot/README.md`, `docs/00-project-plan.md`.

## Outcome (2026-11-05)

Built as above. Quick tier: Data 1256 passed, Sim 5625 passed (before the last additions; the new tests: `DynamicPhysicsRateTests` 33, `DynamicPhysicsRateFlightTests` 17, `PhysicsSettingsTests` rewritten). 0 build warnings. Numbers in the tables above.
