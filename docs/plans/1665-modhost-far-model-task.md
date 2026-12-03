# 1665 task: the aerodynamics mod's flight model hosted

Plan: `1665-modhost-far-model.md`. Branch `1665-modhost-far` from `origin/experimental-native-modssupport`, squashed onto it.

## Blocks
- [x] Flight camera's camera (`NativeWorld`); `Part.CreateRendererLists` (stand-in, private, empty).
- [x] Model meshes and colliders (`NativeWorld.BuildModelObject`, `MeshOf`, `ColliderOf`); `SphereCollider`, `CapsuleCollider` stand-ins.
- [x] `VesselModule.OnLoadVessel`/`OnUnloadVessel` on a load change; `onVesselStandardModification` on a part count change (`NativeWorld.RefreshVesselModuleActivation`).
- [x] Airflow: `ExternalVesselState.SurfaceVelocity`, `Mach`, `AirDensity` (`sim/World/ExternalModules.cs`, `DemoFreePlaySession.ExternalModules.cs`);
  the stand-in vessel's `srf_velocity`, `srfSpeed`, `mach`, `atmDensity`; `Krakensbane.PeriapsisFrameVelocity`.
- [x] `FerramAerospaceFromDllTests.The_mod_voxelises_a_plane_and_computes_its_lift_and_drag`.
- [x] `CustomBarnKitAgreementTests` per building and level after plan 1666 (coordinator's request).
- [ ] The mod's body section forces (see the plan's Not done).

## Runs
- Quick tier (install set, corpus unset): ModHost **36/36**, Data **1,332/1,332**, Sim **6,081/6,082** (1 skipped).
- Whole ModHost project with `PERIAPSIS_MOD_CORPUS`: **118/119**; the one failure was the new FAR model test after the census had loaded other mod
  contexts (the limit plan 1648 recorded; it now returns early then, as the window test does). Alone: 1/1, and `FerramAerospaceFromDllTests` 4/4,
  `CustomBarnKit*` 2/2 (agreement **69/69**: 23 limits x their building's levels, the tracking station four).
- Kerbal X flight with the mod (`A_flight_with_the_mod_in_the_layer_gets_through_its_first_frames`): 60/60 frames, 0 exceptions (2 before: the exposure's
  `Awake` and `ResetParts`).
- Harness `editor-part-mods -mods-aero-windows` on a fresh corpus copy without `CKAN` (`C:/tmp/mc1665`, temp saves and settings, `--max-fps 30`,
  `--audio-driver Dummy`, `PERIAPSIS_QUALITY=0`): passed, exit 0, `flightDataRows` 34; one logged null reference in the mod's editor analysis
  `EditorGUI.FixedUpdate` [not investigated: the editor now has part meshes, so its editor voxel path may run further than before], and its GPU exposure
  shader asset not loaded (`CountPixels`, expected: no GPU path).
- `--no-incremental`: `Periapsis.sln`, Godot head, ModHost tests: 0 warnings each.
- Not run: the full solution suite (the orchestrator's); census (no stand-in member counts were the target).
