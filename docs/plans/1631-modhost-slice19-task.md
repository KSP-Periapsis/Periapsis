# 1631 task: modhost slice 19

Plan: `1631-modhost-slice19.md`. Branch `1631-modhost-slice19` from `origin/experimental-native-modssupport`.

## Steps
- [x] (a) Restricted binary-formatter stand-in: `Stubs/Assembly-CSharp/Serialization.cs` (`RestrictedBinaryFormat`, `System.Runtime.Serialization.Formatters.Binary.BinaryFormatter`),
      `Runtime/ModAssemblyRewriter.cs` (the mod's TypeRef pointed at `Assembly-CSharp`), `NativeModLoadContext.LoadMod`; `GameHooks.AssemblyPaths` for the
      rewritten DLL's file. Tests: `RestrictedBinaryFormatTests` (round trips, published byte layout, refusals), `ScansatFlightTests.Coverage_saved_and_loaded_...`.
- [x] Scenario modules save and load their persistent `[KSPField]`s (`ScenarioModule.Fields`/`Load`/`Save`); the provider calls them.
- [x] (b) ModuleManager ends cleanly: `UrlDir.DirectoryType.GameData = 3`, the database root's empty GameData child named "" (`ModuleManagerLoaderTests`).
- [x] Part effect events: `Part.Effect` reaches effect behaviours built from the EFFECTS node (`Part.PeriapsisDeferEffects`, `EffectTypes`), the stand-in
      `ModuleEnginesFX` raises engage/disengage/flameout/running/power, `GameDatabase.GetModel` gives the .mu tree (emitters with a particle system),
      vessel and part air density mirrored (`SmokeScreenEffectsTests`).
- [x] Census: Dynamic Battery Storage, Near Future Electrical, SCANsat's MechJeb bridge and Kerbal Actuators bind whole (`Stubs/Assembly-CSharp/GameMisc.cs`,
      physics, GUI, rect, render texture, key codes).
- [x] Eighth mod: Kerbal Actuators (`KerbalActuatorsFromDllTests`).
- [x] Godot: a mod window's title shrinks to fit a narrow window (`ExternalGuiLayer`).

## Runs
See the plan's Outcome.

Harness: background, `--audio-driver Dummy --max-fps 30`, `PERIAPSIS_QUALITY=0`, the corpus copied to `C:/tmp/w1631i` (never the corpus itself), temporary
saves and settings under `C:/tmp/w1631h` (both removed afterwards); no owner game touched.
