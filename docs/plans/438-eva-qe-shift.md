# 438 - EVA jetpack cones for Q/E, Shift runs and lifts, EVA buttons in the crew window

**Status:** DONE (2026-10-20). Godot head and shared `sim/` (Unity frozen). Branch `438-eva-qe-shift`. Builds on plans 358, 362, 395, 412, 417.

## Problem (owner, EVA testing)

1. The jetpack cone for Q and E sat on the side of the motion; a thruster that pushes left fires from the right. Movement was right.
2. Shift should run on the ground and thrust up with the pack, as the original's one key does.
3. The crew window, with a person outside, offers Plant flag, EVA report and Take surface sample (the original's kerbal menu entries), keeping the facility gating (astronaut complex level 1: no flag; research building level 1: no surface samples).

## Findings and solution

1. The free-flight step thrusts along `-Right` in the body frame (+X is the person's left), but `EvaPackThrusters` placed the push-right nozzle at -X pushing +X and the push-left one at +X. Only X was affected. The two nozzle entries are swapped: push right is along -X from a nozzle at +X, push left the reverse. Movement untouched.
2. `StepEva` made Shift a run only with the pack off. It now sets the run ratio whenever Up is held; with the pack on the lift also applies, and the ground rule (lift above gravity leaves the ground) is unchanged.
3. `DemoFreePlaySession.EvaCrewActions.cs`: `PlantFlagRefusal`, `EvaExperimentTarget/Available/Refusal`, `RunEvaExperiment` over the person's own part's `evaReport` and `surfaceSample` modules (the existing experiment code), with `SurfaceSampleFacilityRefusal` and `FlagFacilityRefusal`. `CrewPanel` shows the buttons (disabled with the reason as the tooltip). The EVA science kit button is not offered: the kit item and a kerbal inventory are not modelled.

## Tests

`EvaSuit395Tests`: Shift with the pack on still runs; each sideways nozzle sits opposite its push.
