# 1683: modhost, the autopilot mod's ascent guidance (per-axis inertia, gimbal torque, staging, manoeuvre nodes, targets)

Branch `1683-modhost-mechjeb-guidance` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only), squashed onto it.
Task doc: `1683-modhost-autopilot-guidance-task.md`. Follows plan 1680 ("Not done"); plans 1682 (aerodynamics-mod control) and 1684 (mod windows) ran
in parallel and landed first; this branch is rebased onto both and uses 1682's `CentreOfMassAssembly` instead of a second centre of mass.

## Goal
1. A per-axis inertia for `vessel.MOI` so the autopilot's attitude hold turns at a normal rate; measure the roll sign.
2. Its ascent guidance from a harness mode (`-mods-autopilot ascent`) on the Kerbal X: throttle, staging, steering, to an 80 km orbit.
3. Its landing guidance on the moon if 2 reaches orbit.
4. The base failure `FlightHookTests.Recon_scope_from_its_dll_keeps_its_own_situation_rule`.
5. (Coordinator, from plan 1684) the ~31,600 `EntryPointNotFoundException` from the autopilot's target calls.

## Sources
The modder API reference, the autopilot mod's published source (its node-frame conversion, `SwappedOrbitNormal`), `docs/analysis-tools/modsigs` over its DLLs,
the harness's dump of its controller fields. No decompiled source.

## Design and findings
- **Per-axis inertia [P].** `MomentOfInertia.PerAxis`: the point masses' `Σ m (|d|² − d_a²)` about each assembly axis plus the scalar's shape share on each
  (the shape terms are already an axis average). The dynamics keep the scalar. On the Kerbal X the controller's `_maxAlpha` became (0.0052, 0.045, 0.0052)
  rad/s² (pitch, roll, yaw), was equal on all three: the roll axis (assembly Y, the nose) is about 9 times lighter, as a rocket's is.
- **Why the hold turned slowly [C, from its controller dump].** Not the inertia: its `torque` was the pod's wheel alone (15 kN·m), so its stopping-time limit
  capped the target rate at 0.026 rad/s (1.5 °/s) while our gimbals turned the craft faster and it bang-banged. `ModuleGimbal` is now a companion stand-in
  whose `GetPotentialTorque` is the part's engines' current thrust × sin(range) × the lever from the centre of mass (along the nose for pitch and yaw,
  across it for roll) [P]. It counts only while thrust is up.
- **Roll sign: not measured.** None of the runs commanded roll that mattered (the ascent's roll stays near zero with its default "no roll"); the pattern of
  plan 1680 stands [P].
- **Staging [C for the wiring].** `StageManager.ActivateNextStage` reaches our staging (`IExternalModuleProvider.TakeStageRequest`, a press on the next
  step), the stand-in vessel's `currentStage` follows ours (`ExternalVesselState.CurrentStage`). Its autostage never asked in the runs (see Outcome).
- **Manoeuvre nodes.** Every stand-in vessel has a `PatchedConicSolver` (it was null: the ascent's circularisation threw `NullReferenceException`), a node
  knows its solver and orbit, and `ManeuverNode.GetBurnVector` turns the node's (radial, normal, prograde) components into the world axes, the inverse of
  the mod's published conversion [P] (it returned the stored components unturned).
- **Interfaces the stand-ins did not declare [C].** A mod compiled against the original calls `IShipconstruct.Parts` on a `Vessel` and `ITargetable` members on
  a `PositionTarget` without a cast; a stand-in that lacks the interface gives `EntryPointNotFoundException` at the call. `Vessel` and `ShipConstruct` now
  declare `IShipconstruct` (its fuel-flow simulation threw 1,957 times a run), `PositionTarget` implements `ITargetable` (a surface point, direction-only),
  `DirectionTarget.Update` keeps its direction. This is the mechanism of plan 1684's sweep count; the sweep was not re-run here.
- **The recon test.** It expected the DLL's result to be half the port's (plan 1611: DLL 60, port 120); plan 1613 made the port apply `totalScienceLevel`
  too, so both are 60. The assertion now expects them equal.

## Outcome (2026-11-15)
See the task doc's Runs.

## Not done
- **The ascent after the interface fix.** Before `Vessel : IShipconstruct` the mod's stage simulation threw and its ascent reached an 80.0 km apoapsis
  (three runs: 80,021 to 80,029 m), then could not circularise. With the fix the simulation runs, and in the run after the rebase the same ascent turned
  flat early (apoapsis 16.2 km at 150 s, full throttle, error under 5 degrees) and fell back [H: its ascent path or limits now read the simulation's stage
  figures from our stand-in parts, which are wrong; not checked]. Next: dump its stage statistics (`MechJebModuleStageStats`) against our delta-v and TWR.
- **Circularisation.** In the 80 km runs the node executor threw `NullReferenceException` in the fuel-flow simulation's `BuildModuleRCS` (the RCS
  stand-in's state the simulation reads; not found), so no circularisation burn ran and the craft fell back.
- **Autostage.** No stage request came from the mod in any run (its stage simulation is the same fuel-flow simulation, which threw); the harness launches
  the craft itself after 5 s.
- Landing guidance: not tried (no orbit).
- Roll sign measured.
- The attitude controller's `Math.Sign(NaN)` (about 200 a run, with no target or on the pad before liftoff).
