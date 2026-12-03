# 1634 task: modhost slice 21

Plan: `1634-modhost-slice21.md`. Branch `1634-modhost-slice21` from `origin/experimental-native-modssupport`.

## Steps
- [x] Census blind spots (`Runtime/NativeLoadCensus.cs`): a member's static flag is part of the reference (method signature header; for a field, the IL's
      `ldsfld`/`ldfld` family); a call into a core-library type on a value of a game-side type is a base-type reference (`IlScan`, the receiver found when
      it is plain); a type's kind (class or value type) as signatures name it; attribute named arguments (field or property, by name and type); a field
      reference resolves on the named class only; uncompiled methods and type-load reasons are named (`LastFailedMethods`, `UNCOMPILED` lines); an open
      generic parameter type prints with its parameters. Tests: `ModLoadCensusTests.Census_sees_base_type_uses_and_the_static_flag`.
- [x] Fix what the census found: seven static/instance flips, `FlightEvents` an enum, `KSPEvent.groupStartCollapsed`/`name`, `KSPAction.guiName` a field,
      `CustomParameterUI.title`/`toolTip` properties, `stepCount` an int, `UI_Control.affectSymCounterparts` a `UI_Scene`, `UI_Scene` Editor 1 / Flight 2,
      `GetMessageComplete` protected.
- [x] Firespitter: `Stubs/UnityEngine.VehiclesModule` (new: `WheelCollider`, `WheelHit`), `JointSpring`, `WheelFrictionCurve`, `RaycastAll`, rigid body
      members, `Stubs/Assembly-CSharp/AeroAndWheels.cs` (new), engine value members. Staging activates a DLL module (`OnActive`), the player's throttle is
      the active vessel's, a never-assigned serializable field comes back empty from the prefab copy (two levels). Test: `FirespitterFromDllTests`.
- [x] SystemHeat: `Stubs/Assembly-CSharp-firstpass` (new: the line library's `VectorLine`), `Stubs/UnityEngine.CoreModule/Jobs.cs` (new: native arrays,
      job handles, transform jobs run at once), `RaycastCommand`, drills, thermal record, vessel values, `UI_ChooseOption`. Test: `SystemHeatFromDllTests`.
- [x] RasterPropMonitor: `Stubs/Assembly-CSharp/IvaAndFlightInfo.cs` (new), `Stubs/UnityEngine.UnityWebRequestWWWModule` (new: `WWW` for local files),
      font glyphs, mesh ranges, materials by id, render textures, GL calls.
- [x] Contract Configurator: `Stubs/Assembly-CSharp/CareerContracts.cs` (new): crew enums and roster, contract and parameter state members, launch
      sites, progress nodes, tech states.
- [x] DMagic and MechJebRPM: `Stubs/Assembly-CSharp/FlightUiMisc.cs` (new), `KSPUtil.PrintTimeCompact`/`PrintSI`/`WriteQuaternion`, collider members.
- [x] B9PartSwitch: the title-and-text tooltip prefab (`AssetBase.GetPrefab`), the variant selector prefab (`UIPartActionController.fieldPrefabs`), and
      its subtype selector as an editor slider (`NativeModuleProvider.Choices`). Tests: `B9PartSwitchFromDllTests` (both); harness
      `editor-part-mods -mods-dll-slider` with the `PERIAPSIS_DLL_SLIDER_*` variables.
- [x] Tooling: `analysis-tools/modsigs` prints generic method instantiations (`G`) and the user-string heap (`S`); stand-ins report lookups by name that
      find nothing (`PeriapsisMiss`) and every guarded exception (`EngineRuntime.PeriapsisExceptionListener`); `NativeLoadCensus.MemberBefore`.

## Runs
See the plan's Outcome.

Harness: background, `--audio-driver Dummy --max-fps 30`, `PERIAPSIS_QUALITY=0`, the corpus copied to `C:/tmp/w1634i` (never the corpus itself), temporary
saves and settings under `C:/tmp/w1634h` (both removed afterwards); no owner game touched.
