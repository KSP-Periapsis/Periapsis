# 463-rotor-followups.md - Rotor follow-ups: steering blades, rotor engines on rails, link velocity on hinges and pistons

**Status:** DONE (2026-10-21). Shared `sim/` rules (Unity frozen, ADR-017) and a harness check of the Godot head. **Branch:** `463-rotor-followups`. Closes four of the "not done" lines of [`458-robotics-06-rotors-propellers.md`](458-robotics-06-rotors-propellers.md). The rules are in [`docs/39`](../39-robotic-parts.md) section 5c.

## Goal

The three heli blades steer the craft as the original's control surfaces do, a rotor engine keeps its spin and its fuel burn in time warp, a hinge or piston link's own speed counts in the air its parts meet, and the drawn rotor spin is confirmed visible.

## Solution

- **Steering blades** (`sim/Aero/RotorAero.cs`, `ControlSurfaces.cs`, `Physics/FlightSession.cs`). The install's heli blades are `ModuleControlSurface` with `ignorePitch`, `ignoreYaw` and `ignoreRoll` absent (false) and a 15 to 25 degree range; the propeller and fan blades set all three true. `RotorBladeAero.Steers` says which blades steer. At each azimuth of the averaged revolution the blade's response on each control axis it does not ignore is measured at that pose, as `ControlSurfaces.Measure` measures a wing's, and the signs follow the blade round (a cyclic); the command times the range, on top of the rotor's pitch, is the deflection. `RotorBladeAero.SteeringAuthority` (the mean over a revolution of the |response| on the axes the blades take part in) joins the wings' authority in the control law's capacity, so a stick or the assist is turned into a command by the existing law; `FlightSession` gives that command (`RotorAeroSet.WithSteering`) to the aero sample of each sub-step. No low-airspeed fade while a rotor spins. The rotor blades were left out of the wings' control-surface list (plan 458) and still are.
- **Rotor engines on rails** (`DemoFreePlaySession.Rotors.cs`, `RotorDynamics.HoldOnRails`). A running engine with a spin keeps it on rails and burns fuel and intake air at the output of its last physics step; short of either part way through a step, the spin holds for that part and falls to rest at the spool rate for the rest (the asked-for output stays on record, so the next step still wants its fuel).
- **Link velocity on hinges and pistons** (`DragOcclusion.PartLinks`, `VesselAeroSampler`, `DemoFreePlaySession.BuildPartLinks`, `LinkMotion.Outer`). Every joint with a rate (the articulated dynamics of plan 447) gives the parts it carries its motion; a part on two links gets both. The lifting-surface path and the drag cube flow add the link's velocity at the part's point; no rate, no map, the same bits as before. The stub `backlog/robotics-aero-on-links.md` lists what is left.
- **Visual check**: see the Outcome.

## Decisions (all `[H]`)

- The sign of a blade's response is measured per azimuth, not assumed from geometry (a signs-from-geometry rule would repeat the plan 024 and 176 frame mistakes).
- The command is the control law's surface command, unfaded while a rotor spins.
- A rotor engine on rails burns at its last output: no air is sampled there to say how much the blades would ask for.

## Verification

`Rotor458Tests` (cyclic moment antisymmetric in the command, the mean thrust within 20 %, the two cyclic axes 90 degrees apart, authority on both across-axis axes, a blade that ignores all three axes unchanged to the bit, `PartLinks` equal to a vessel flying at the link's speed, no map the same sample, `LinkMotion.Outer` adds); `RotorFlight458Tests` (a stick pushed on a spinning rotor in a session tilts the craft across the axis, centred it does not; a rotor engine on rails holds its rpm and burns the configured rate times its last output; a tank that cannot last the warp ends starved and at rest).

## Outcome

`dotnet test Periapsis.sln` with the install set: Data 1395 and Sim 4524 passed (both `Passed!` lines). Visual check (`-harness launch -site runway`, `PERIAPSIS_CAM_CLOSE=14,20`, the stock `Arrow-E` propeller plane, normal quality): the two propellers are drawn as blades at different angles on a craft flying at 134 m/s, so the drawn spin angle reaches the screen; the 460 rpm blades are a still frame (no blur). The `Val-Thopter` heli did not lift off in 30 s on the runway (its rotor engines are saved with the motor off, a stock-craft setup this plan does not change). No owner readings exist for any of the `[H]` numbers.
