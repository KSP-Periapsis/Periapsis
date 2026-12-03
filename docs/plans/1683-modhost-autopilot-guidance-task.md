# 1683 task: modhost, the autopilot mod's ascent guidance

Plan: `1683-modhost-autopilot-guidance.md`. Branch `1683-modhost-mechjeb-guidance` from `origin/experimental-native-modssupport`, squashed onto it.

## Blocks
- [x] `MomentOfInertia.PerAxis` and `ExternalVesselState.MomentOfInertia` per axis (`DemoFreePlaySession.ExternalAxisInertiaTonnes`); test in `MomentOfInertiaTests`.
- [x] `ModuleGimbal` companion stand-in with `GetPotentialTorque` (thrust × sin(range) × lever from `Vessel.PeriapsisLocalCoM`, from plan 1682's `CentreOfMassAssembly`).
- [x] Staging: `IExternalModuleProvider.TakeStageRequest`, `StageManager.ActivateNextStage` → our stage press (`DemoFreePlaySession.ExternalStageRequests`);
  `ExternalVesselState.CurrentStage` → `vessel.currentStage`.
- [x] Manoeuvre nodes: a `PatchedConicSolver` on every stand-in vessel; nodes know solver and orbit; `ManeuverNode.GetBurnVector` in world axes.
- [x] `Vessel`/`ShipConstruct` declare `IShipconstruct`; `PositionTarget` implements `ITargetable`; `DirectionTarget.Update` keeps its direction (plan 1684's
  `EntryPointNotFoundException`s).
- [x] `FlightHookTests.Recon_scope_from_its_dll_keeps_its_own_situation_rule`: expects port and DLL equal (60 each since plan 1613).
- [x] Harness `-mods-autopilot ascent` (`EditorCheck.AutopilotAscent.cs`): ascent window from the menu (entries are toggles, a lost click retried), 80 km,
  autostage on, engage, launch after 5 s if the mod has not, sampled every 10 s for 9 min.
- [ ] Circularisation, autostage, landing guidance, roll sign: see the plan's Not done.

## Runs
- Attitude hold (`-mods-autopilot 1`) with per-axis inertia only: error 88.5 -> 46.6 degrees in 20 s (plan 1680: 88.3 -> 48.4), commands still bang-bang;
  its dump: `torque=[15, 15, 15]` (the pod's wheel only), `_targetOmega` 0.026 rad/s: the cause, fixed by the gimbal torque.
- Ascent harness (corpus copy with the autopilot, the flight engineer, the alarm clock and their helpers; `--max-fps 30`, `--audio-driver Dummy`, temp saves
  and settings, `PERIAPSIS_QUALITY=0`): before the node solver, apoapsis 80,021 m then the circularisation threw 5,074 times; with the solver, apoapsis 80,022
  and 80,027 m, the node executor's stage simulation threw (`IShipconstruct.get_Parts`, then `BuildModuleRCS`); after the rebase onto 1682/1684 with the
  interface fix: apoapsis 16.2 km, the craft fell back; 193 mod exceptions, all `Math.Sign(NaN)` in the attitude controller. Stage requests from the mod: 0
  in every run. The harness check fails on those two lines (by design: it reports what failed).
- `ModAutopilotTests` 4/4 (stage request, CoM/MOI/stage to the vessel, targetable and ship-construct interfaces); `MomentOfInertiaTests` 7/7.
- Quick tier (before the rebase, install set): ModHost 39/39, Data 1,349/1,349, Sim 6,138/6,139 (1 skipped). After the rebase: in the hand-back.
- `FlightHookTests.Recon_scope...` with `PERIAPSIS_MOD_CORPUS`: before the fix failed (expected 30, got 60; both port and DLL 60).
