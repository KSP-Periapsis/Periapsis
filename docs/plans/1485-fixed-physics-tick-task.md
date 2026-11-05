# 1485 task (waits for approval; the plan's section 4 decisions may change it)

Slice 1
1. `sim/Time/PhysicsTick.cs`: default 50 Hz, range 20 to 200, `Sanitise(hz)` (NaN, 0, negative, out of range gives default or clamp), `Seconds(hz)`.
2. `sim/Presentation/PhysicsClock.cs`: `Advance(real)` returns ticks and sets `Alpha`; `MaxCatchUpSeconds` 0.1; delta clamp; `DroppedSeconds`; `Reset()`; no engine references; licence header.
3. `data/Settings/PhysicsSettings.cs` plus `GameSettingsFile.Physics` / `WithPhysics` and store round trip, unknown keys carried.
4. Tests: `PhysicsClockTests` (30/60/144/300 fps and jitter, cap and drop, reset, zero delta), `PhysicsSettingsTests`, `PhysicsMaxStep >= tick` over the range.

Slice 2
5. Session owns the clock and tick seconds (partial `DemoFreePlaySession.PhysicsClock.cs`); `FlightSessionBootstrap` takes tick seconds.
6. `Boot.cs` flight `_Process`: `_input.Apply(delta)` per frame as now; ticks from the clock, `Step(tick * warp, warp)` per tick; rails warp bypass with Alpha 1; `Reset` at site wait, loading hold, pause close, scene change, quickload, warp regime change; `TakeWarpKillRequest` and `HandleFiredAlarms` after a frame with ticks; `-physics-hz`.
7. Harness frames route through the clock with delta equal to its own step; `physicsTicksPerFrame` and `physicsDroppedSeconds` in the JSON (`HarnessJson.Serialize`).
8. Check latched one-shot inputs (stage, abort, gear, action groups) with 0 and 2 ticks in a frame; read the effect classes for per-step assumptions (plan 2.6) and fix what fires twice.
9. `FixedTickFlightTests` (powered ascent and landed rest, five frame rates, exact equality).

Slice 3
10. Pose samples per vessel (seeded from `CapturePreStep`), cleared on vessel switch, stage with a new primary, EVA, docking, SOI change, rebase; `CaptureFrame(alpha)`: root lerp/slerp, UT, bodies and rails vessels at the interpolated UT; parts from the current tick.
11. `tick-smooth` harness scenario; teleport-clearing tests.

Slice 4: split `CaptureFrame` into per-tick and per-frame parts, bit-for-bit test at Alpha 0, measure; drop if no gain.
Slice 5: settings row (7 languages), harness switch (decision 5), scenario review, docs 09, README, AGENTS rule, project plan.

Acceptance: quick tier green plus the new and targeted tests; same final state at 30/60/144/300 fps; `tick-smooth` passes; frame time and ticks-per-frame table against `origin/main`; solution and `godot/` build at 0 warnings; no `Step` call in a flight frame takes the frame time. Stop before commit of each slice for review.
