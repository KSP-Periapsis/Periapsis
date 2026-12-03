# 1610 task: modhost native DLL layer, slice 1

Plan: `1610-modhost-native-dll-slice1.md`. Done by the planning agent itself (owner pre-approved, no stop).

## Steps
- [x] `docs/analysis-tools/modsigs`: binding surface of one DLL (metadata only).
- [x] `modhost/Stubs/*`: four stand-in assemblies, unsigned, 0.0.0.0.
- [x] `modhost/Runtime`: load context, loader + registry + flag, world mirror, part host.
- [x] `modhost/Tests`: fast tests with a fixture mod; DMagic corpus comparison.
- [x] ADR-020 accepted (branch scope); `modhost/README.md`; project plan line.

## Implemented (with behaviour)
- Engine: `Object` (name, null-equality after destroy, `Destroy` deferred to end of tick, `DestroyImmediate`), `GameObject` (components,
  `AddComponent` with `Awake`, `GetComponent(s)`, `...InChildren`, `...InParent`, `SetActive`, `activeInHierarchy`, `Find`), `Component`,
  `Behaviour.enabled`, `MonoBehaviour` (`StartCoroutine` by enumerator or by name with 0/1 argument, `StopCoroutine`, `StopAllCoroutines`,
  `Invoke`, `CancelInvoke`, `print`), `Transform` (hierarchy, local/world position and rotation, `Find`, `GetChild`, `TransformPoint` and
  inverse, `Rotate`, `Translate`), `Coroutine`, `WaitForSeconds`, `WaitForFixedUpdate`, `WaitForEndOfFrame`, `Time`, `Debug`, `Vector3`,
  `Vector2`, `Quaternion`, `Color`, `Mathf`, `WrapMode`; `Animation`/`AnimationState`/`AnimationClip` (times, speed, wrap, `IsPlaying`,
  `Blend`, `Play`, `Stop`).
- Game API: `KSPField`, `KSPEvent`, `KSPAction`, `KSPActionParam`, `KSPAddon`, `KSPScenario`, `KSPAssembly`; `ConfigNode` (values, nodes,
  typed `AddValue`/`SetValue`/`TryGetValue`, copies, text); `PartModule` (lifecycle, `Load`/`Save`, `Events`/`Actions`/`Fields`, `resHandler`);
  `BaseEvent(List)`, `BaseAction(List)`, `BaseField(List)`; `ModuleResourceHandler` (RESOURCE nodes; draw via hook); `PartModuleList`; `Part`
  (modules, `FindModuleImplementing`, `FindModulesImplementing`, `FindModelAnimators`, `FindModelTransform(s)`, `FindModelComponent`);
  `Vessel` (situation, landedAt, altitude, lat/lon, parts, `FindPartModulesImplementing`); `CelestialBody` + `CelestialBodyScienceParams` +
  `CBAttributeMapSO.GetAtt` (from the mirror); `FlightGlobals` (`ActiveVessel`, `Bodies`, `Vessels`, `VesselsLoaded`, `fetch`, `ready`);
  `HighLogic`; `GameEvents` + `EventVoid`/`EventData<1..4>`; `ResearchAndDevelopment.GetExperiment`/`GetExperimentSubject`/`GetSubjectByID`/
  `GetSubjects`; `ScienceExperiment`, `ScienceSubject`, `ScienceData` (ctor, node ctor, `Save`); `ScreenMessages` (recorded);
  `ExperimentsResultDialog.DisplayResult` (recorded); `GameDatabase.GetConfigNode` (our config database); `Localizer.Format`; `RUIutils`.

## Stubbed (exists so types load or a branch compiles; no real behaviour)
`ModuleScienceExperiment`'s own methods (record the call only: its subclasses hide them), `ModuleScienceContainer.StoreData` (refuses),
`ModuleScienceLab`, `ScienceLabSearch` (finds none), `ScienceUtil.GetBestTransmitter` (none), `ScienceUtil.RequiredUsageExternalAvailable`
(simplified), `ModuleAsteroid`, `ModuleEnviroSensor`, `CommNetScenario` (off), `Rigidbody`/`Collider`/`RaycastHit`/`Physics` (nothing
moves; every ray misses), `Orbit`, `PQS`, `PQSSurfaceObject`, `DragCubeList`, `ProtoVessel`, `ProtoPartSnapshot`,
`ProtoPartModuleSnapshot`, `ProtoCrewMember.HasEffect` (false), `Game`, `GameParameters`, `ScenarioModule` (not created or saved),
`IScalarModule`, `IAnimatedModule` (interfaces only), `Object.DontDestroyOnLoad`.
**Not provided at all** (a mod path reaching them throws, logged): contracts (`Contracts.*`, 13 DMagic types fail to load), waypoints
(`FinePrint.*`), dialogs (`PopupDialog`, `MultiOptionDialog`, `DialogGUI*`, `UISkinManager`), `ExperimentTransfer`, `PartItemTransfer`,
`ScienceResetSkill`, `KSPUtil`, `Planetarium`, `TimeWarp`, `LineRenderer`, `Material`, `Shader`, renderers, lights, GUI. Of DMagic.dll's
874 member references, the magnetometer run touched only what is listed under "Implemented".

## Guesses `[H]` (with their source)
- One engine frame per physics tick; unknown yield objects resume next frame; `WaitForEndOfFrame` = next tick. (Script reference gives the
  order, not our rate.)
- `WrapMode` numbers; `Default` played as `Once` (stop and rewind). (Script reference names, no values.)
- `KSPEvent.externalToEVAOnly` default true, `unfocusedRange` default 2 m. (Reference names the fields, not the defaults.)
- A base `[KSPEvent]` method hidden by a derived `new` method with no attribute binds to the derived method (DMagic's design needs it).
- `PartModule.Save` order: name, isEnabled, persistent fields, then `OnSave` (`[P]` from save files' MODULE nodes); EVENTS node read-back.
- Field parsing: booleans any case, numbers invariant, enums by name any case, `Vector3` as `x,y,z`; a bad value keeps the default.
- `ScienceData` save keys (`data`, `subjectID`, `xmit`, `xmitBonus`, `labBoost`, `title`, `triggered`, `container`): no stock save carries
  a result (docs/33).
- `ConfigNode` number text: invariant round-trip form.
- Enum numbers: `KSPActionGroup`, `KSPActionType`, `ScreenMessageStyle`, `Game.Modes`, `PartStates`, `TransactionReasons`,
  `ModuleEnviroSensor.SensorType`; `KSPAddon.Startup` other than MainMenu 2 and Flight 7 (set equal to the scene numbers, since those two
  match); `GameScenes` other than 5/6/7/8; `ScenarioCreationOptions` other than AddToAllGames 126.
- `Vessel.GetLandedAtString` is identity (our mirror already gives the short facility name); `CelestialBody.displayName` has no gender suffix.
- `ModuleResourceHandler` with no resource hook meets every request.
- Values `[P]`/`[C]`: `Vessel.Situations` and `PartModule.StartState` (archived reference tables), `ExperimentSituations` and
  `ExperimentUsageReqs` (config masks, docs/33), MainMenu/Flight/scenes/AddToAllGames (DMagic.dll's attribute constants + its source).

## Tests run
- `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj`: 5 fast passed, corpus test skipped without `PERIAPSIS_MOD_CORPUS`;
  with it (owner's mod test copy): 6 passed.
- Quick tier of the solution (see hand-back for the result lines).
