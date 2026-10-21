# 458-robotics-06-rotors-propellers.md - Robotics step 6: rotors, rotor engines, propellers and blades

**Status:** DONE (2026-10-21). Shared `data/` and `sim/` rules and the Godot head (Unity frozen, ADR-017). **Branch:** `458-robotics-06`. Roadmap: [`robotics/README.md`](robotics/README.md), step doc [`robotics/06-rotors-propellers.md`](robotics/06-rotors-propellers.md). Builds on plans 432 (steps 1 to 4), 449 (step 5, the joint dynamics and the base reaction), 168, 215 and 355 (the lift model, the blades' curves, the flow at a turning part). The data and the rules are in [`docs/39`](../39-robotic-parts.md) section 5c.

## Goal

A rotor plus blades makes thrust from the air, a rotor engine burns fuel and intake air to do it, a motor-driven rotor draws EC, the torque of turning the rotor acts on the craft and the brake works. A helicopter lifts and a propeller plane pulls, within the lift model's accuracy; the numbers are honest about what is `[H]`.

## Problem

After step 4 a rotor was a part with settings and no spin: `ServoCatalogue` left it out, the 9 blades were wings that never moved, nothing drew charge or burnt fuel for it, and no flow rule gave a part its own link's velocity. The backlog stub `robotics-aero-on-links` named the missing piece (a per-part velocity in the aero flow rule); a hovering vessel also had no air at all (`speed == 0` returns nothing from the sampler).

## Solution

- **`sim/Robotics/RotorDynamics.cs`** (pure): `RotorConstants` (every `[H]` number, one place), `RotorDrive` (the config's limits in SI with the player's torque share), `RotorDynamics.Step` (the rate equation `I dw/dt = tau_motor - tau_brake + tau_aero`: a speed servo with a first-order lag and a spool-rate limit, drag feed-forward, the brake as dry friction that never reverses, the blades' drag linearised and taken implicitly so any step size is stable), the kinematic step on rails, the EC rate, the rotor engine's rows, and `RotorReaction` (the vessel's `I w + H` balance; with the gyroscopic switch on, solved through the attitude integrator's rotation, the step 5 method).
- **`sim/Aero/RotorAero.cs`**: `LinkMotion` (the link's velocity at a point, the term the flow rule adds), `RotorBladeSet` / `RotorAeroSet` (the rotors of a vessel for one aero sample), `RotorBladeAero.Sample` (the azimuth-averaged blade force: K = 8 samples of one revolution, each the blade turned rigidly about the axis, through the ordinary `SampleLiftingSurface`).
- **`sim/Aero/VesselAeroSampler.cs`, `DragOcclusion.cs`, `Physics/PhysicsIntegrator.cs`, `PoweredPhysics.cs`, `FlightSession.cs`**: `SampleLiftingSurface` takes an optional `LinkMotion` (the other call sites are untouched: bit for bit the same with none); `VesselDragOcclusion.Rotors` carries the rotors for a step, the sampler leaves their blades to `RotorBladeAero` (lift, cube drag, control-surface authority) and adds the rotor result, the airflow gates take a vessel with a rotor at no airspeed (`TryAirflowBody(allowStill)`).
- **`ServoCatalogue`** gains the rotors (`TryGetRotor`, `HasRotors`; `IsServo` stays false for them), **`ServoRig.BuildRotors`** finds what each rotor carries (blades and anything above the pivot on the moving side).
- **`ServoState`** gains `Omega`, `Angle`, `PitchNow`; `RoboticSettings` gains `Pitch` (module field `bladePitch`); `PERIAPSIS_ROBOTICS` saves them (an older save loads at rest).
- **`DemoFreePlaySession.Rotors.cs`**: `StepRotors` after `StepServos`: per rotor the rate equation at the blades' torque about the axis (sampled in the air the vessel flies in), the rotor engine's fuel and air (a short supply scales the torque limit), the charge, the alternator, the pitch lag, the base's answer (the exchange of momentum, with the precession as one switch of the same equation), the rotor set for the step's aero; a rails step goes to the target or to rest. `GetRotorInfo`, `RotorLineText`, the rotor actions (spin up, brake, motor, rpm steps, direction, pitch up and down) and the action-group catalogue entries; `SpunPartsForRender` and the rotor's hub pose for the heads.
- **Editor**: the rotor window gains a blade pitch slider; the flight window shows the rotor line.
- **Godot**: `ServoNodes` spins a rotor's hub (the same pose path as a hinge); the blades are drawn turned by the angle (the sim hands the head the spun part list; the physics keeps them where they were built).

## Decisions (each `[H]` until an owner observation, `docs/39` 5c)

- `rotorSpoolTime = 150` is the largest rate the commanded speed rises at, in rpm per second (a time of 150 s is not credible); `rotationMatch` is the share of the rpm limit inside which the rotor takes its target; `rotorTorqueCurve` is a flag, the torque stays flat; `maxMotorOutput` and `brakeTorque` are kN m (the unit of step 5).
- **The blade's velocity point.** All 9 blades carry `displaceVelocity` and a `velocityOffset` (2.0 to 5.8 m along the blade's X, against a lift point 0.1 to 1.2 m out): the air a blade meets is read at that displaced point, the force still acts at its `CoLOffset`. This is the step doc's "the original's way to offset the blade's airspeed" made concrete; the stock rotor crafts only lift with it.
- **Blade pitch is the rotor's** (the step doc puts it on each blade): one slider and two actions per rotor, default 0.5 of the blades' range (a blade at zero pitch makes no lift in still air); a positive pitch pushes along the rotor's top whichever way a blade faces. The heli blades' steering response (`ignorePitch = False`) is not modelled.
- **The gyroscopic effect is off.** The step doc asks for a measurement against 10 %: `H T / I` (the rotor's angular momentum times the control law's response time over the craft's inertia) at 460 rpm on the 18 stock rotors is 0.0000 to 0.0014 (the blades are point masses at their mass points, the convention of the vessel's own inertia; moving inertia 0.1 to 14.3 kg m^2), so the term is documented `[H]` and off (`RotorConstants.Gyroscopic`). The equation (the same fixed point as the motor's reaction) is in the code and tested with it on; a session can turn it on (`RotorGyroscopic`). An earlier reading of 0.5 on a hand-built craft was a blade placed wrongly (its normal across the axis), not the part.
- **Averaging.** K = 8 azimuth samples of one revolution; a stopped rotor samples its blades where they stand; the mean over a revolution has no side force for any blade count (the cyclic ripple of one or two blades is not simulated).
- A rotor engine on rails spun down in this plan (plan 463: it now keeps its spin and burns at its last output); a rotor in a loop is braked; a rotor's moving side is what hangs above the pivot (the rotor model has no fixed meshes to measure against).

## Findings from the install (each corrects a roadmap line)

- 6 of the 220 crafts use rotors, rotor engines and blades (18 rotors, 76 blades); every one has the rotor its blades sit on. The roadmap's "0 of 220 use a robotic part" holds for hinges, pistons and rotation servos only.
- The 18 saved rotor modules are the one place the install shows a servo module's saved form: `rpmLimit = 460` (the player's rpm), `servoMotorLimit` (100; 10 on two rotor engines), `rotateCounterClockwise`, `servoIsLocked`, `servoMotorIsEngaged`, `brakePercentage`, `servoMotorSize` and more (`docs/39` 5c). A rotor now reads and writes those names (the guessed `targetRpm`, `torqueLimit`, `servoIsInverted` still read), and the stock crafts' rotors come in spinning at their 460 rpm.
- All 9 blades carry `velocityOffset` (2.0 to 5.8 m), not `smallPropeller` alone; with `displaceVelocity` it is where the blade's air is read.
- The stock blade's normal is its local Z, along the rotor's axis; its origin is on the hub (0.1 to 0.3 m) and its mass point and lift point are 0.1 to 1.2 m out (`CoMOffset`, `CoLOffset`).

## Verification

| Check (step doc) | Result |
|---|---|
| 1. Spool | `Rotor458Tests`: from rest to a target the rotor rises at the spool rate, 90 % of 300 rpm in 1.8 s in a session (analytic 0.9 x 300 / 150, within 0.08 s), a weak motor against a heavy rotor is torque limited (90 % of 460 rpm at `I = 2000`, 20 kN m: 4.33 s, analytic to 0.03 s); the install's 8 rotors read torque, brake, limit and spool from their configs (denominator 8 of 8). Against an owner reading: none exists (observation 5), the reading chosen is `[H]` |
| 2. Torque and reaction | a closed-system rotor: the base's reaction torque equals the motor's to 1e-9 and the momentum `I w + H` stays 0 to 1e-9 over 300 steps; in a session in vacuum, with the base tumbling (0.2, 0.1, 0 rad/s; the gyroscopic switch on) or at rest, the vessel's inertial angular momentum is conserved to 1e-9 relative over 400 steps; the brake stops a 500 kg m^2 rotor at 40 rad/s against 5 kN m in 4.000 s (analytic 4 s, 2 ms), never reverses it, holds it at rest |
| 3. Lift | the ring of N blades at a turning rate in still air equals the closed form (thrust `N sin d cos d q A`, drag torque `-N r (cd + sin^2 d) q A`) to 1e-6 for N = 2, 3, 4, 6, with no side force; a synthetic craft out-lifts its weight at full pitch (thrust over weight, the craft climbs); **the 6 stock crafts at the rpm they saved (460), default pitch, 1 km up, still air (no owner reading to compare with), thrust over weight: the `rotor_02` plus `RotorEngine_03` craft 1.24, the four-`rotor_03s` craft 1.16 (both lift), the four-`rotor_01s` craft 0.84, the two-`rotor_02s` craft 0.41 (a propeller plane: its pull), the two-`RotorEngine_02` craft 0.26, the two-`rotor_01s` rover 0.24**; the lift-scale caveat of plan 168 stands unchanged (the rotor goes through the same `SampleLiftingSurface` as a wing) |
| 4. Averaging | K = 4, 8, 16 within 1 % in forward flight; a one-blade rotor's thrust and axis torque are the ring's per-blade mean to 1e-9 |
| 5. Fuel and intake | a rotor engine's fuel and intake air taken over 300 steps equal the configured rates times its output to 1e-9; no intake air: the rotor does not turn and says so (starved); a little air: it runs then decays |
| 6. Stock invariant | a craft with no rotor part and blades never builds a rotor set and has no rotor info; `VesselAeroSampler.Sample` with `Rotors = null`, and with a set that names no blade, returns exactly what it did (`Assert.Equal` on the result); of the install's 220 crafts, 6 use rotors and blades and **0 use blades without a rotor** (the plain surface path is a case no stock craft covers) |
| 7. Save and resume | a spinning rotor round-trips through `PERIAPSIS_ROBOTICS` bit for bit; a session saved at step 100 of 200 and resumed equals the straight run (state, position) |
| Link velocity in the flow rule | a link at rest changes nothing (1e-9); a link turning at 10 rad/s in still air gives exactly the force of a vessel flying at the blade's speed |
| Gyroscopic term | with the term on, the inertial angular momentum is conserved to 1e-9 over 400 steps with the base turning (precession engaged: `RotorFlight458Tests`, `Rotor458Tests`); on the 18 stock rotors (6 crafts, 460 rpm) `H T / I` runs from 0.0000 to 0.0014 against the step doc's 0.10, so the term is off in the game (moving inertia 0.1 to 14.3 kg m^2, craft inertia 198 to 124,000 kg m^2) |
| Tip Mach | the 9 blades at 460 rpm and their displaced radius: 0.23 or less, inside every `liftMachCurve` |

## Not done

Constant-speed governing; blade flapping, ground resonance and retreating-blade stall; the aero flow of hinges and pistons beyond the wing and cube paths (`robotics-aero-on-links`; the heli blades' steering, rotor engines on rails and the wing and cube flow of hinge and piston links are done in plan 463); the per-blade pitch of the step doc; the owner readings of roadmap section 7, item 5 (thrust of a `mediumHeliBlade` ring at 300 rpm, 100 m/s, sea level; the spin-up time; the torque at brake release), which would replace `RotorConstants`.

## Outcome

See the merge report. Constants to swap when the owner supplies observations (roadmap section 7, items 4 and 5): `RotorConstants`.
