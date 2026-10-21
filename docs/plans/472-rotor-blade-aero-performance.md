# 472-rotor-blade-aero-performance.md - Rotor blade aero costs what the blades need

**Status:** DONE (2026-10-21). Shared `sim/` (Unity frozen, ADR-017). **Branch:** `472-rotor-perf` (numbered 472: 471 was taken by the upscaler plan while this ran). **Fixes:** the known-bugs entry "Rotor blade aero is over its budget: 192 blades cost 13 to 24 ms a step against 1 ms" (plan 469), reduced to what remains. Builds on plans 458, 463, 465, 470.

## Problem

Plan 469 measured 8 rotors of 24 blades (192 blades, 8 azimuth samples) at 13 to 24 ms a step against a 1 ms budget: 1,536 lifting-surface evaluations in each aero sample (the integrator takes several a step), in `StepRotors`' torque sample and, for steering blades, in the steering authority.

## Solution

- `RotorBladeAero.AzimuthsPerRotor` (`sim/Aero/RotorAero.cs`): a rotor with at least as many blades as azimuth samples whose largest gap between neighbouring blades about the spin axis is no wider than one azimuth step (2 pi / 8) is sampled where its blades stand (one azimuth each). The ring is the sweep; sweeping 24 blades through 8 azimuths met the same poses 8 times over. Blades on the axis, rings with a gap and rotors with fewer blades than azimuths keep the full sweep, so every stock craft (2 to 4 blades a rotor) is bit for bit what it was. Used by `Sample` and `SteeringAuthority`.
- The azimuth rotations are made once per rotor per call, a blade turned about the axis is a `Pose` (no copy of the part record: `VesselAeroSampler.SampleLiftingSurface(Pose, ...)`), a link motion is built once per blade.

## Verification

| Check | Result |
|---|---|
| 192 blades (`RoboticsPerf469Tests`, `Eight_rotors_with_24_blades_each_cost_per_step_spinning`) | blade aero over the craft at rest 14.1 ms before, 1.23 ms after a step; whole step 18.8 ms to 3.4 ms (the craft at rest: 3.7 and 3.8); `rob.rotors` 2.5 to 0.34 ms, `fs.surface-authority` 1.7 to 0.21 ms, `aero.sample` 13.4 to 2.1 ms |
| Same result | `A_ring_with_as_many_blades_as_azimuths...plan_472` (12 blades in a crosswind and a climb): force within 1 %, torque within 2 % of the 16-azimuth full sweep |
| Robotics and rotor tests | `Rotor`, `Helicopter`, `Robotic`, `Servo`, `Val` filters: 256 of 256 pass (`Helicopter470Tests` and the stock helicopter hover included) |

## Not done

A rotor with fewer blades than azimuths, and a steering blade's response samples, are unchanged (`known-bugs.md`).
