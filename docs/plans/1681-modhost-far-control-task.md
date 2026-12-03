# 1681 task: modhost, the stick and assist reach the aerodynamics mod's control surfaces

Plan: `1681-modhost-far-control.md`. Branch `1681-modhost-far-control` from `origin/experimental-native-modssupport`, squashed onto it.

- [x] `ExternalVesselState.SurfaceCommand` (sim/World/ExternalModules.cs), filled from the session's last surface command
  (`DemoFreePlaySession.ExternalModules.cs`).
- [x] The provider writes it into the stand-in vessel's `ctrlState.pitch/yaw/roll` through `NativeModuleProvider.SurfaceSigns` (measured: -1, -1, +1).
- [x] Test `The_stick_deflects_the_mods_control_surfaces_the_way_ours_turn` (sign and axis of the mod's torque for full stick each way).
- [x] Test `With_the_hook_on_a_pilot_holds_the_plane_level_on_the_mods_forces` (20 s at 1,000 m, 200 m/s, assist on).
- [x] Harness `editor-part-mods -mods-aero-fly`: a scripted pilot (`Boot.ScriptedControls`) holds level flight 20 s on the mod's forces.
- [x] Lift check against the mod's wing configs and its published lift formula (plan Outcome).
- [x] Quick tier, the FAR tests one at a time, the harness, 0 warnings.
