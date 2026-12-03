# 1682 task: modhost, the assist flies by the aerodynamics mod's authority; same-tick command; input state; a turn

Plan: `1682-modhost-far-fly.md`. Branch `1682-modhost-far-fly` from `origin/experimental-native-modssupport`, squashed onto it.

- [x] Provider: stand-in vessel `dynamicPressurekPa` and `CoM` (`ExternalVesselState.CentreOfMassAssembly`); `ExternalAeroForces.SurfaceAuthority` and
  `SurfaceTimeConstantSeconds` from the mod modules' `ITorqueProvider.GetPotentialTorque`; `NativeModuleProvider.ReportSurfaceAuthority` seam.
- [x] Sim: `ExternalAeroLoad.SurfaceAuthority`; `FlightSession` flies the law by it (scaled by dynamic pressure); same-tick lead torque
  (`ControlSurfaceState.AdvanceExternalLead`).
- [x] Plan 1680's `ExternalVesselState.PlayerControls` into `FlightInputHandler.state` (pitch, yaw, roll, X, Y, Z).
- [x] Tests: `The_assist_flies_by_the_mods_surface_authority_and_the_stick_reaches_the_input_state`,
  `With_the_mods_authority_the_assist_holds_the_attitude_hands_off_sooner`,
  `With_the_hook_on_a_pilot_turns_the_plane_90_degrees_and_back_to_level_on_the_mods_forces` (`TurnPilot.cs`).
- [x] Harness `editor-part-mods -mods-aero-fly`: the turn (`AeroTurnPilot`).
- [x] `modhost/README.md`: plans 1673, 1681, 1682 and how to fly on the hosted aerodynamics.
- [x] Quick tier (three lines), the FAR tests one at a time, the harness, 0 warnings.
