# Plan 1485: physics on its own fixed tick, not on the frame time

**Branch:** `1485-fixed-physics-tick`. **Status:** implemented (slices 1 to 3 and 5; slice 4 dropped, see section 8).

## Goal

Owner: "Physics should never be tied to framerate. Physics should be on its own tick. Make it a global config, 50 Hz is a good start." A craft flown with the same inputs gives the same trajectory at 30, 60, 144 or 300 fps, the picture stays smooth at any frame rate, and a faster machine does less physics work per second than today, not more.

## 1. Problem (verified in the source)

- `godot/Scripts/Boot.cs` `_Process(delta)` calls `_session.Step(delta * warp, warp)` once per rendered frame (about line 1297). The step length is the frame time: at 300 fps 3 ms, at 30 fps 33 ms, and every hitch is a long step.
- `DemoFreePlaySession.Step` (`sim/Presentation/DemoFreePlaySession.cs` ~3575) runs the whole simulation per call: StepCore (robotics, ground contact, aero, engines), then science, crew, contracts, strategies, CommNet, space objects, alarms, flight record, facility probe. All of that runs once per frame today. Inside, the flight advance already substeps at `PhysicsMaxStep` = 0.05 s, so a 33 ms frame is one substep of 33 ms and a 300 fps frame one of 3 ms: different integration error, different contact behaviour, different results.
- Only the harness is fixed-step: `Harness.FixedStepSeconds` = 1/60 (`godot/Scripts/Harness/Harness.cs:117`), called at `Boot.cs` 1441 and 2047. So no test or harness number says what the game does at the owner's frame rate.
- Other callers of `Step`: the Space Centre hub (`godot/Scripts/Hub/Boot.Hub.cs` ~1206, `Frozen` flipped around the call, rails-style big steps) and `DeployDebugCheck`. Those do not need a fixed tick (section 2.5).
- Subsystems that substep on their own (not touched): EvaMotion 0.02 s, water 0.01 s, debris and EVA hit 0.05 (`PhysicsMaxStep`), Rolling 0.1, LeftCraft 0.05/0.25, EC catch-up 60 s, rails 60 s (`RailsMaxStep`).
- The install's `Physics.cfg` has no step key (a grep for step, delta and warp found only thermal and occlusion "minimum elapsed time before a pass" keys, which keep working on a tick clock). The original's behaviour is from public knowledge, not from the install, so it is `[P]`: physics runs at a fixed 0.02 s; physical time warp 2x to 4x scales that step (0.04, 0.06, 0.08 s) instead of running more steps; a "maximum physics delta time per frame" setting (default about 0.04 s, adjustable up to about 0.12 s) limits how much real time one frame may owe to physics, and past it the game slows down instead of catching up. Rails warp is analytic and not stepped by the physics tick.

## 2. Solution (design)

### 2.1 One tick length, one source

- New `PhysicsTick` in `sim/Time/` (no engine references): the default rate 50 Hz, the allowed range (20 to 200 Hz), the validation (clamp, never throw: a bad value gives the default) and the conversion to seconds. Nothing else in `sim/`, `data/` or `godot/` writes 0.02 or 1/60 for "the physics step"; the sites that do today are listed in 2.8, each either derived from the tick or documented as its own stability constant.
- The player-facing value is a new shared settings category `Physics` in `data/Settings` (`PhysicsSettings`, `GameSettingsFile.WithPhysics`, carried across saves like `Sound`; `Controls` and `Ui` are the model): the tick rate in Hz, absent = 50. A Settings window row (7 language keys, a drop-down of 30, 50, 60, 100, 120 Hz, not a free field; the range above is only the file's validation). The command-line `-physics-hz <n>` overrides it for one run (harness, tests of behaviour at another rate).
- It is read once, when a flight session is built: `FlightSessionBootstrap` takes the tick seconds and hands it to the session; the head never reads the settings file for it again. **A change applies when the next flight starts** (or a quickload), not mid-flight: mid-flight the dt would change under every integrator for no gain. The row says so.

### 2.2 Accumulator: `PhysicsClock` in `sim/Presentation`

A small pure class, shared by the Godot head and the harness (and any later head), owned by the session so a head cannot forget it:

- `Advance(realDeltaSeconds)` adds the frame's real time and answers how many ticks to run this frame (0 to `MaxTicksPerFrame`) and the leftover fraction `Alpha` in [0, 1) for rendering. The accumulator subtracts whole ticks only and never rounds the delta, so 30, 60 and 300 fps feed the same tick sequence.
- Spiral-of-death guard: a frame never owes more than `MaxCatchUpSeconds` of real time (global constant 0.1 s = 5 ticks at 50 Hz). Over that the excess is **dropped** (the game runs in slow motion at a frame time over 100 ms; sim time falls behind real time, as in the original). The incoming frame delta is clamped first, so a 3 s load stall or a debugger pause never queues a burst. The dropped seconds are counted for the debug line and the harness JSON (`physicsDroppedSeconds`).
- `Reset()` empties the accumulator and sets Alpha to 0. Called when stepping is not allowed or resumes: `WaitingForSite` and `_loadingHold`, the pause menu closing, scene changes (hub, tracking station, flight), a quickload, the first frame after build, and a warp change across the physics/rails boundary. The accumulator never counts time during which no step is allowed.
- A tick is "the next step": one `Step` call per tick, and nothing else in a flight frame calls `Step`.

### 2.3 What a tick is under time warp

Three regimes, decided by the rate the session already clamps (`TimeWarp.AllowsPhysics`, `PhysicsMaxRate` 5):

1. **1x and physics warp 2x to 5x: fixed ticks.** One tick advances sim time by `tick * warp` (the original's way: ticks per real second constant, the step grows). At 50 Hz and 4x the step is 0.08 s; at the current maximum 5x it is 0.10 s, which `Step` already splits into two substeps at `PhysicsMaxStep` 0.05. That cap stays but must never be below the tick (the 20 Hz end of the range gives exactly 0.05); a test fixes that relation. The alternative (N ticks of the base step per frame at Nx) is rejected: N times the CPU, against the owner's priority, and not what the original does. Result: trajectories at 1x are identical across frame rates; at physics warp the step is larger (as in the original) but again independent of frame rate.
2. **Rails warp (10x and above): no accumulator.** Rails propagation is analytic Kepler plus the existing caps (`RailsMaxStep` 60 s, alarms through `AlarmLimitedStep`), so its result does not depend on call cadence beyond event timing. It keeps one step per rendered frame with `delta * warp` as now, `Alpha` is 1 (draw the state as it is), the accumulator is reset on entering and on leaving. Per-frame cost unchanged.
3. **A coasting handoff to rails at 1x** happens inside `Step` and stays on the tick.

A warp change takes effect on the next tick. The leftover is cleared when the change crosses the physics/rails boundary; inside physics warp it is kept (it is real time).

### 2.4 Render interpolation

The state advances in real time at 50 Hz while the screen draws at any rate; drawing the latest tick would show 50 Hz motion at 300 fps (stutter, which camera follow makes obvious). Design:

- The session keeps the pose of every vessel it steps as two samples: before the last tick and after it (body-local position and velocity in doubles, attitude, the sim UT at both). `CapturePreStep` already captures the pre-step pose for contact work: it is the seed, not a second system. A few structs per vessel, nothing per part.
- `CaptureFrame` takes `Alpha`. The vessel root position is the lerp of the two samples, the attitude a slerp, the universal time `UT_prev + Alpha * (UT_now - UT_prev)`. Bodies (position and rotation angle) and rails-propagated vessels are evaluated at that interpolated UT (analytic, cheap, no extra state), so planet rotation and orbits do not stutter either. Everything inside the vessel that is not the root (part poses, wheel compression, steering and spin, servos and rotors, gimbal, control surfaces, chute canopy) is drawn from the current tick without interpolation: 50 Hz steps of those are not visible, and interpolating per part is exactly the per-part per-frame work AGENTS.md forbids.
- Interpolation, not extrapolation: it adds up to one tick (20 ms at 50 Hz) of latency between key and picture, but never overshoots a landing or a collision. Extrapolation (position plus velocity times Alpha) removes the latency and overshoots at impacts and staging; it is open decision 2.
- Camera, navball, scale bar and map markers read the interpolated pose through the frame snapshot, so they follow with no code of their own. HUD numbers (altitude, speed) come per frame from the current tick, not interpolated. A harness frame has `Alpha` 0 (one step per frame, nothing to blend).
- Cost: two lerps/slerps per vessel plus an UT evaluation per body per frame, to be measured with `PERIAPSIS_FRAME_PROF=1`. The saving that follows (slice 4): the heavy part of `CaptureFrame` (part list, force snapshot, wheel/servo/rotor/module lookups, `BuildForceSnapshot`) only changes when a tick ran. Build it once per tick, cache it, and per frame re-base only the root pose, the body poses and the camera-local origin. At 300 fps with 50 Hz ticks that removes 5 of 6 builds. This is the real CPU win of the plan; it depends on `CaptureFrame` being splittable without changing its output at Alpha 0 (a test compares the two paths bit for bit), and it can be dropped without affecting slices 1 to 3.

### 2.5 What runs per tick, what per frame

| Work | Where | Reason |
|---|---|---|
| `DemoFreePlaySession.Step` entire body (physics, ground contact, aero, engines, robotics, thermal, EC, fuel, crew G, science, contracts, strategies, CommNet, space objects, alarms, flight record, facility probe, resource transfers) | per tick (each tick is one `Step`) | all are time-based already; going from 300 to 50 calls a second is a saving |
| Keyboard, mouse, gamepad sampling (`_input.Apply(delta)`), throttle slew from keys, camera control, warp keys | per frame | input is read at frame rate; held-key rates integrate with the real frame time there, the sim consumes the resulting `FlightControls` state |
| One-shot commands (stage, abort, toggles, action groups, gear, SAS mode) | latched when pressed, consumed by the first tick that runs | with 0 ticks in a frame the press must survive to the next; with 2 ticks it must fire once. The latched `_controls.StageRequested` already behaves so; a test per one-shot class checks it |
| `PoseNodes`, camera, `UpdateHud` | per frame, from the interpolated frame | |
| Effects (smoke, plumes, trails, Mach and plasma fx), audio | per frame with the real delta and warp | visual or audio only; they read per-tick state (thrust, throttle) that is stable between ticks |
| `_quick.Tick(delta)` (interval autosave counts real play time), UT print, shot and run timers | per frame, real delta | |
| `TakeWarpKillRequest`, `HandleFiredAlarms` | after each frame that ran at least one tick | nothing new can have fired otherwise |
| Hub, tracking station, map frames | unchanged (the hub steps `Frozen`-flipped rails time) | no physics there; stays per frame |

### 2.6 Things that assumed one step per frame (audit)

- `GroundContactDynamics.HullPlaneCache` (plan 1481) reuses casts for up to 10 steps. In time that was 30 ms at 300 fps and becomes 200 ms at 50 Hz. Both are fine for a craft held within 0.5 mm and 0.02 m/s, but the bound should be written as a time in the doc comment, and the 1481 gain of 1.3 ms per frame falls to about 0.2 ms on average because casts run 50, not 300, times a second. The test `Resting_hull_reuses_its_casts...` runs 400 steps and is unchanged.
- `FacilityContactProbe` (~line 404) uses `max(frameDeltaSeconds, 0.02)` as a lead time: the "frame delta" it is given must become the tick step; the 0.02 floor stays a floor, not the tick.
- Profiler scopes (`FrameProfiler`, `PerfLog`): `session-step` now runs 0 to 5 times a frame. The scope reports the sum per frame (cheap to keep) and gains a ticks-this-frame counter so harness timings stay comparable.
- Caches keyed by steps or frames: only the 1481 cache counts steps. `PartListLineage` is keyed by list identity; `MassOf`, `SupportPointCache`, `DragOcclusion` by part list. Unaffected.
- `_currentStepSeconds`, `_currentWarpRate` and the "last powered step" readouts now describe the last tick; with 0 ticks in a frame they keep their value. HUD and sound read them per frame, which is right.
- `UpdateEffects(delta, warp, paused)` assumes it runs after a step each frame; with zero-tick frames it must not re-fire one-shot events (staging puffs, flashes). Those appear keyed by `StagingSerial` and similar counters already: to be confirmed by reading the effect classes in slice 2, not assumed here.

### 2.7 Determinism and tests

- Same inputs, same tick sequence: a flight with constant controls ends in the identical state (bit for bit, same number of ticks) at every frame rate. With varying inputs results still differ by when a key is sampled (inputs are per frame), by at most one frame's change; documented, expected, not a bug.
- Test 1 (`PhysicsClockTests`): feed 10 s of real time as 30, 60, 144, 300 fps and a jittered sequence; tick counts agree within 1 at any instant and are identical after the same total real time within one tick; Alpha in [0, 1); a 3 s delta yields at most the cap and counts the drop; `Reset` empties; zero or negative delta gives no tick.
- Test 2 (`FixedTickFlightTests`, fixture per AGENTS.md "Writing a flight test": physicsConfig, `spawnOnPad`, real fuel mass): a powered ascent with throttle 1 and fixed pitch, driven through `PhysicsClock` at the five frame rates until each has run exactly N ticks: final position, velocity, attitude and fuel identical (exact comparison, since the tick sequence is the same). Also a landed craft held 20 s (rest height identical).
- Test 3: tick rate setting: 30, 50, 60 and 100 Hz trajectories agree within the physics tolerance at 10 s (a sanity bound that no rate is badly off); validation clamps 0, -5, 1000 and NaN.
- Test 4: `PhysicsMaxStep >= tick` for every rate in the allowed range.
- One-shot latching tests (0 and 2 ticks in a frame) for stage, gear, abort and action groups.
- Existing flight tests call `Step` with their own dt and are untouched. The harness keeps one `Step` per frame with its own fixed dt until slice 5.
- Harness scenario `tick-smooth` (slice 3): flight head for 5 s at `--max-fps` 30, 60 and uncapped, records the displayed vessel position per rendered frame, checks the increments are monotonic and their relative spread is below a bound at each rate, and that the three end within one tick of travel of each other.

### 2.8 Hardcoded step lengths ("nothing else hardcodes 0.02")

| Where | Value | Decision |
|---|---|---|
| `Harness.FixedStepSeconds` | 1/60 | open decision 5 |
| `DemoFreePlaySession.PhysicsMaxStep` | 0.05 | stays, a substep cap; a test requires it to be at least the tick |
| `EvaMotion.MaxSubstepSeconds` | 0.02 | stability constant of its own integrator; stays (one substep at 50 Hz), doc comment says it is not the tick |
| `GroundContactDynamics` `HullStaticSpeedMetresPerSecond` 0.02, `RollingResistanceCoefficient` 0.02, `HullPlaneCache.MaxSpeed` 0.02 | not times | none |
| `ImpactJointLoad.ContactSeconds` | 0.02 | impact duration constant; stays |
| `FacilityContactProbe` `Math.Max(frameDeltaSeconds, 0.02)` | 0.02 | stays as a floor; its input becomes the tick step |
| `Water.WaterSubstepSeconds` | 0.01 | stays |
| `Debris`, `EvaHit` use `PhysicsMaxStep` | | stay |
| Doc text saying "per frame" or "60 fps" for steps | | update in slice 5 |

## 3. Risks

| Concern | Impact | Mitigation |
|---|---|---|
| One more tick (20 ms) of latency between input and picture with interpolation | Low | acceptable at 50 Hz; decision 2; the rate is a setting |
| Behaviour tuned at the owner's variable frame time (contact, gear, landing, SAS gains) may change at a fixed 20 ms | Medium | the harness already runs at 60 Hz; run the scenarios at 50 Hz in slice 5 and reconcile the ones that move; a finding is a physics-tolerance bug, not a reason to loosen the tick |
| Save, autosave, resume | Low | no per-tick state in saves; the accumulator is not saved; `Reset` on load |
| Pause, loading hold or scene change leaving a stale accumulator that bursts ticks | Medium | the 2.2 `Reset` list, the delta clamp, a test: `Reset` after a 5 s hold gives no catch-up |
| Interpolating a vessel that teleports (stage with a new primary, EVA enter or exit, docking, vessel switch, SOI change, floating-origin rebase) | Medium | the pose samples are cleared by each such event (the session knows them: `CommitFlightToWorld`, vessel switch, rebase), so the next frame draws the current pose; a test per event class asserts no blend across it |
| Part-level motion at 50 Hz (fast wheel spin, rotor phase, servos) | Low | wheels and rotors are phase integrators, the render takes the current phase |
| Frame time over 100 ms gives slow-motion physics | Low (as the original) | dropped-seconds counter in the debug line; the constant is global |
| Physics warp feel (long step grows with warp as in the original, previously frame-sized) | Low | test 3 style check at 2x to 4x |
| Slice 4 split of `CaptureFrame` breaks a consumer expecting a fresh full snapshot per frame | Medium | same API, bit-for-bit test at Alpha 0, shipped only after 1 to 3 are verified |

## 4. Open decisions for the owner

**Owner answers (2026-11-04)** — these replace the recommendations below where they differ:
- **1. Cap:** 0.1 s per frame (5 ticks at 50 Hz). The owner does not design for below 15 fps; 0.1 s keeps real time down to 10 fps.
- **4. Physics warp (up to 5x, owner: "we support up to 5x, with better precision"):** hybrid, chosen by the orchestrator at the owner's request, to be tested afterwards. (a) The tick stays the base tick and warp runs N times as many ticks per frame while they fit under the cap — physics identical to 1x. (b) When the cap is reached, each tick may stretch up to 2x the base tick (0.04 s at 50 Hz) to hold the chosen warp. (c) Beyond that, the effective warp/time rate drops. Verify gear, parachutes, wheels, joints at 5x at a fast and a throttled frame rate.
- **Indicator (plan 1486, separate):** the warp/date marker at the top left turns **yellow while ticks are stretched (case b)** and **red when time slows down (case c, or the 1x cap dropping time)**; tooltip gives the actual against the target rate. 1485 must expose the clock's stretch factor and dropped time for it.
- **2. Drawing:** interpolation between the last two ticks (orchestrator's choice at the owner's request).
- **3. Rate change:** applies at the next flight start (orchestrator's choice at the owner's request).
- **5. Harness:** follows the global tick (50 Hz); every scenario's numbers re-checked.
- **6. Rails warp:** stays per frame, un-ticked. Owner: rails are not physics; there is nothing to integrate (analytic propagation).
- **7. Range/options:** 20–200 Hz, drop-down 30, 50, 60, 100, 120 Hz.

1. **Per-frame cap (spiral-of-death):** recommended 0.1 s of real time per frame (5 ticks at 50 Hz), the rest dropped (slow motion), as the original. Alternative: 0.25 s, sim time stays closer to real time after a slow frame at more CPU in the frame that already hitched.
2. **Interpolation vs extrapolation:** recommended interpolation of the vessel root (20 ms latency, no overshoot at impacts). Alternative: extrapolate (no latency, visible overshoot at landing and staging).
3. **When a changed tick rate applies:** recommended the next flight start. Alternative: live (changes dt under a running flight, harder to test).
4. **Physics warp:** recommended the original's behaviour (dt scales with warp, ticks per second constant, 2x to 5x costs the CPU of 1x). Alternative: Nx more ticks of the base step (more accurate, N times the CPU).
5. **Harness step:** recommended it follows the global tick (default 50 Hz) in the last slice so harness and game agree, with every scenario's numbers reviewed. Alternative: keep 1/60 and add `-physics-hz`; cheaper, but the harness then does not measure what the player runs.
6. **Rails warp:** recommended stays per frame and un-ticked (analytic, cheap). Alternative: tick it too (uniform code, but 100000x warp then steps 2000 s per tick, with alarm and event limits needing the same care).
7. **Range and options:** 20 to 200 Hz file range, drop-down of 30, 50, 60, 100, 120. Confirm, or ask for a free number.

## 5. File changes summary (planned)

| File | Change | Rationale |
|---|---|---|
| `sim/Time/PhysicsTick.cs` | New | default, range, validation, seconds |
| `sim/Presentation/PhysicsClock.cs` | New | accumulator, cap, drop count, Alpha, Reset |
| `sim/Presentation/DemoFreePlaySession.cs` and a new `DemoFreePlaySession.PhysicsClock.cs` partial | Modify/New | owns the clock, tick seconds, pose samples, `CaptureFrame` alpha |
| `sim/Presentation/FlightSessionBootstrap.cs` | Modify | takes the tick seconds |
| `data/Settings/PhysicsSettings.cs`, `GameSettingsFile.cs`, store | New/Modify | shared settings category, `WithPhysics` |
| `godot/Scripts/Boot.cs` (flight `_Process`, paused/hold/transition resets), `godot/Scripts/Hub/Boot.Hub.cs` (resets) | Modify | tick loop, Alpha to `CaptureFrame`, warp regimes |
| `godot/Scripts/Harness/Harness.cs` and the harness frame in `Boot.cs` | Modify | route through the clock; `-physics-hz` |
| Settings window code and the 7 language dictionaries | Modify | one row |
| `sim/Physics/GroundContactDynamics.cs`, `sim/Collision/FacilityContactProbe.cs`, `sim/Physics/EvaMotion.cs` | Modify (comments, one input) | 2.8 |
| `tests/Periapsis.Sim.Tests/PhysicsClockTests.cs`, `FixedTickFlightTests.cs`; `tests/Periapsis.Data.Tests/PhysicsSettingsTests.cs` | New | 2.7 |
| a `tick-smooth` harness check under `godot/Scripts/Harness/` | New | 2.7 |
| `docs/09-simulation-core.md`, `README.md`, `AGENTS.md`, `docs/00-project-plan.md` | Modify | rule: a step never comes from the frame time |

## 6. Implementation order (slices, one commit each, reviewed before the next)

1. `PhysicsTick`, `PhysicsClock`, `PhysicsSettings` and their tests (pure, no head change).
2. Head loop: the flight `_Process` runs ticks from the clock, resets per 2.2, rails bypass, `Alpha` still 0, harness through the clock at its own dt; determinism and one-shot tests; frame time at 30 and 300 fps against main.
3. Interpolation: pose samples, `CaptureFrame` alpha, teleport clearing, `tick-smooth`, screenshots.
4. Per-tick snapshot caching (the CPU win), measured against slice 3; dropped if it does not pay.
5. Settings row and translations, harness switch (decision 5), scenario reconciliation, docs and the AGENTS rule.

## 7. Verification

Quick tier plus the new tests; `-harness pad-idle`, `launch`, `tick-smooth`, and the scenarios that exercise landing, gear and staging, at `-physics-hz` 50 and 60; `PERIAPSIS_FRAME_PROF=1` frame mean and the ticks-per-frame counter at uncapped fps against `origin/main`, alternating, three runs each, reported in ms. `dotnet build` of the solution and `godot/Periapsis.Godot.csproj` at 0 warnings; the orchestrator's full run prints two `Passed!` lines.

## 8. Outcome (2026-11-05)

Built as planned with the owner's answers of 2026-11-04 (section 4): 0.1 s cap, hybrid physics warp, interpolation, next-flight rate change, harness on the 50 Hz tick, rails per frame, 20 to 200 Hz with a 30/50/60/100/120 drop-down.

- **Code:** `sim/Time/PhysicsTick`, `data/Settings/PhysicsSettings` (the numbers live in `data/`, `sim/` references it), `sim/Presentation/PhysicsClock`, `DemoFreePlaySession.PhysicsClock.cs` (`StepFrame`, `SetPhysicsTick`, `ResetPhysicsClock`, `PhysicsTicksStretched`, `PhysicsTimeSlowed`, `PhysicsTargetRate`/`PhysicsActualRate`, `RenderBlendAlpha`), `PoseBlend` + `CaptureFrame(blendAlpha)`, `Quat.Slerp`, `SetControls` latches a stage press until a tick consumes it. Boot calls `StepFrame`; a gap in process frames (hold, pause, hub, settings window) resets the clock. The harness runs `StepFrame(Harness.FixedStepSeconds, warp)` with `FixedStepSeconds` = the session tick (it was a 1/60 const).
- **Tests:** `PhysicsClockTests` 15, `FixedTickFlightTests` 11 (identical end state at 30/60/144/300 fps for throttle 1 and 0, 0 and 2 tick frames, stage latch, reset, rails, warp stretch and slow-down, other rates within tolerance), `PoseBlendTests` 7, `PhysicsSettingsTests` 10.
- **Harness:** `tick-smooth` (new): p95 frame-to-frame change of the drawn speed 0.0002 / 0.0002 / 0.0003 at 30 / 60 / uncapped, UT over real time 0.99 / 0.99 / 1.00; with `-no-blend` 0.46 / 0.40 / 0.69 (fails). The machine renders about 60 fps at most in the player's loop, so the uncapped phase is 60 fps, not hundreds.
- **CPU:** harness `pad-idle` (`PERIAPSIS_FRAME_PROF=1`): `session-step` 2.16 ms against 2.14 ms, `pose-nodes` 2.28 against 2.41 ms (one tick per frame in both). Player loop at about 60 fps, frame time 14 s after the load, base 3.28 and 2.71 ms, branch 2.86 and 3.09 ms (noisy; 50 steps a second instead of 60). Neutral within noise.
- **Slice 4 dropped:** `capture-frame` is about 0.1 ms of a frame, nothing to win by caching it per tick.
- **Not done:** the cross-process "three runs end within one tick of travel" comparison of the plan's `tick-smooth` text (replaced by the in-process UT-over-real check and the exact unit-test equality); the 1486 marker UI (only the state is exposed); the per-subsystem doc-comment updates of 2.8 beyond docs/09 and AGENTS.
