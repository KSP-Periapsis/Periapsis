# 1663 task: modhost breadth 2

Plan: `1663-modhost-breadth-2.md`. Branch `1663-modhost-breadth` from `origin/experimental-native-modssupport`, squashed onto it.

## Blocks
- [x] `CustomBarnKitAgreementTests`: the DLL's `CustomGameVariables` against the port on the patched corpus database, 22 limits x 3 levels.
- [x] Port: a building with another level count is read at the mod's level for the same fraction of the range (values: rounded half to even;
  unlocks: by the fraction). `FacilityLevelSourceTests` fixture updated (four-level runway: career levels 1, 2, 3 = its 1, 3, 4).
- [x] `RetractableLadder` (config fields, states, its machine); `KFSMState.OnEnter`/`OnLeave`, `KFSMEvent`, `KFSMCallback`, `KFSMStateChange`,
  `KerbalFSM.currentState` field and `RunEvent(KFSMEvent)`; the docking port's four states; the editor's three state-machine events.
- [x] Small shared items: `Texture.mipmapCount`, `Texture2D.Compress`, `UnityEngine.Profiling.Profiler`, `TMPro.TextOverflowModes`,
  `TMP_Text.overflowMode`, `TMP_InputField.SubmitEvent`/`onEndEdit`/`onSubmit`.
- [x] Harness `-mods-flight-computers` on a fresh corpus copy (autopilot menu at start; pointer fix on its menu entry).
- [x] Harness `-mods-aero-windows` on a fresh corpus copy (the community fixes in flight).

- [x] `ModuleLight.moduleID`, `LightsOn`/`LightsOff` (the ladder-light controller's next missing member, found by the aero harness run).

## Runs
- Quick tier (install set, corpus unset): ModHost **36/36**, Data **1,332/1,332**, Sim **6,078/6,079** (1 skipped).
- Whole ModHost project with `PERIAPSIS_MOD_CORPUS`: **118/118** (26 min 49 s; before the `ModuleLight` members, which only add stand-in members).
- `CustomBarnKitAgreementTests`: 66/66 equal; `FacilityLevelSourceTests` 3/3.
- Census (before = plan 1660): stand-in references 24,205/27,901 -> 24,229/27,905; methods 66,037 -> 66,043/67,964; types 7,695/7,900;
  distinct missing 3,442 -> 3,422 (measured before the `ModuleLight` and small shared items, so the final figure is lower).
- Harness `-mods-flight-computers` (fresh copy): passed, exit 0; `autopilotMenuWasUp` false (the menu starts hidden on a fresh copy);
  "Orbit Info" opened from the menu; the engineer's readouts drawn.
- Harness `-mods-aero-windows` (two fresh copies, the second after the `ModuleLight` fix): passed, exit 0, `flightDataRows` 34; the second run
  logs 0 exceptions from the community fixes (the first: `ModuleLight.moduleID` missing in `RetractableLadderLightController.LoadRefs`).
- `--no-incremental`: `Periapsis.sln`, Godot, ModHost tests: 0 warnings.
- Not run: SCANsat's windows with the pointer fix (no harness mode drives its drop-downs); the census after the last stand-in additions.
