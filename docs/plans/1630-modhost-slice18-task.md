# 1630 task: modhost slice 18

Plan: `1630-modhost-slice18.md`. Branch `1630-modhost-slice18` from `origin/experimental-native-modssupport`.

## Steps
- [x] Hub and editor give the provider our terrain (`DemoFreePlaySession.SupplyExternalTerrain` public, called from `Boot.SupplyModSceneBodies`).
- [x] Harness `editor-part-mods -mods-scene-toolbar`: SCANsat's home-body altimetry filled through its own `fillMap`, big map measured against our terrain.
- [x] B9 heat animation: response step measured and asserted (`B9AnimationFromDllTests`).
- [x] Placement rule for mod windows (`ExternalGuiLayer.KeptOnScreen`: whole drawn extent, 4 px margin, left of the tool rail).
- [x] Census: `AssetBase`, `Part.FindModelComponents<T>()` as a list, `PartResourceList.dict` (the store) and `Remove`, new stand-in assembly
      `UnityEngine.ParticleSystemModule`, SmokeScreen's effect types (`Stubs/Assembly-CSharp/Effects.cs`) and core members.
- [x] ModuleManager test uses one fixed temp folder (`periapsis-modhost-mm`).
- [x] Seventh mod: Deployable Engines (`DeployableEnginesFromDllTests`).

## Runs
See the plan's Outcome.

Harness: background, `--audio-driver Dummy --max-fps 30 --resolution 1600x900`, `PERIAPSIS_QUALITY=0`, install a temporary copy of the corpus under
`C:/tmp/w1630i` (never the corpus itself), temporary saves and settings under `C:/tmp/w1630h` (both removed afterwards); no owner game touched.
