# 1815: mods' Info lines reach the head log; error census of all mods

**Status:** done (branch `1815-mod-log-census`, not pushed).

## Problem

A mod's `Debug.Log` line (kind Info) never reached the head log: the head's sink printed only exceptions and errors. A setup exception in one mod (SCANsat, as the owner reported it) was hidden for that reason. This plan adds a generic option to show those lines, runs every mod in the install copy through a full scene sequence with it on, and lists the exceptions and errors the mods raise.

## The option

- `PERIAPSIS_MOD_LOG=info` (environment) or `-mod-log info` (head command line; the flag wins). Any other value, or none, leaves it off.
- On: a mod's `Debug.Log` / `Debug.LogFormat` lines reach the head's log as `[modhost-native] [<assembly>] <text>`. The assembly is the first stack frame whose assembly is not an engine stand-in (`UnityEngine*`, `Unity.*`, `Assembly-CSharp*`, `System*`, `mscorlib`, `netstandard`, `0Harmony`, `FrameworkShims`, `Periapsis.ModHost.Native`), so a mod that logs through `print` or a stand-in helper is still named by its own assembly.
- Off: unchanged. Info lines are kept in the runtime's log list only, as before.
- Warnings, errors and exceptions are not changed by the option. The head's sink still prints exceptions and errors as before; warning lines (`LogWarning`) are still not printed by the head, as before.
- Code: `modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs` (`ModInfoLines`, `ModLogVariable`, `IsInfoSetting`), `modhost/Stubs/UnityEngine.CoreModule/Objects.cs` (`Debug.Log`, `LogFormat`, the context overload), `modhost/Runtime/NativeModuleProvider.cs` (`ModInfoLines` property), `godot/Scripts/Boot.cs` (flag and sink).
- Tests: `modhost/Tests/ModInfoLogTests.cs` (9 cases: prefix on, text unchanged off, formatted line, warnings and errors not prefixed, the setting in any case, an unset variable reads as off).

## Runs

Install: a copy of the install (`KSP-modtest`) with all 57 non-stock GameData folders enabled (`-mods`). Build: the branch head, `PERIAPSIS_MOD_LOG=info`, `--max-fps 30`, `--audio-driver Dummy`, logs in the run folders.

| Run | Scenario | What it covers | Exit |
|---|---|---|---|
| tour | `-harness tour` | main menu, space centre, Kerbal X on the pad, landings on other bodies, tracking station, hub | 0 |
| editor | `-harness editor-part-mods -mods-part-sweep` | editor with a part of each part mod placed, launched, every window's buttons pressed | 0 |
| launch | `-harness launch` | flight of the Kerbal X | 0 |

The three runs are the scene sequence split across scenarios: no single existing scenario runs menu, editor, launch, 60 s flight and tracking station in one go.

## Census

Counts are the lines in each run's head log. The head logs only the first 20 of each identical group and then says "N identical exceptions logged; the rest are counted"; the launch run's harness JSON has the full counts (total 540). Where the log count is capped, the JSON count is the better number, given in the note. The "scene" column names the runs where the signature occurs.

| Mod | Error | Count (tour / editor / launch) | Scene | Probable cause |
|---|---|---|---|---|
| FerramAerospaceResearch | `GeometryPartModule` rebuild coroutines: `MissingMethodException` at `IgnoredPredicate` (`Part.FindHeirarchyTransform` not in the stand-in) | 1 / 1 / 1 (JSON 110 on launch) | tour, editor, launch | stand-in `Part` lacks `FindHeirarchyTransform` |
| FerramAerospaceResearch | `FARAeroPartModule.Start`: `ArgumentOutOfRangeException` in `List.get_Item` | 2 / 3 / 2 (JSON 70) | all | an index into a part's list that the stand-in fills differently; not yet traced |
| FerramAerospaceResearch | `FARFlightGUI.FlightGUI.FixedUpdate` / `LateUpdate` / `Start`: null reference, null argument | 3 / 2 / 3 (JSON 20 each) | all | the flight GUI reads a part or a stock object the stand-in leaves null |
| FerramAerospaceResearch | `VehicleExposure.Awake/OnDestroy`, `ferram4.ExactCurve..ctor` (`MissingMethodException`) | 2 / 2 / 2 | all | `AnimationCurve` member the stand-in lacks (`keyframe.weightedMode`, 38 in the logs) |
| TweakScale | `TweakScale.Update` / `UpdateFirst`: null reference | 4 / 4 / 4 (JSON 75) | all | a part's prefab or config node is null; muted after 3 frames per instance |
| TweakScale | `Awake`: `SetupFromConfig` null reference; `ThrowNoElementsException` | 2 / 2 / 0 | tour, editor | a part without a scale type (`Scaletype==null`) |
| TweakScale | `Scaletype==null! part=BN_Body_MkN_Fuselage_Nm`, `probeCoreOcto_v2`, `BN_Engine_VSN` | 0 / 37 / 0 | editor | part config without a scale type; the message is `Debug.LogError` (not an exception) |
| Restock | `ModuleRestockLaunchClamp.LateUpdate` / `OnStart`: null reference | 5 / 0 / 5 (JSON 30) | tour, launch | the clamp's model or linked mesh is null |
| Restock | `No files found matching url Squad/...dds` | 11 / 11 / 11 | all | stock textures the install copy lacks or the texture catalogue does not index |
| Kopernicus | `AtmosphereFixer.Update`: `MissingFieldException` `AtmosphereFromGround.planet` | 4 / 4 / 4 (JSON 22) | all | stand-in lacks the field |
| Kopernicus | `RuntimeUtility` type initializer: `PQSCache.PresetList`; `PlanetariumCamera.minDistance`; `GameSettings.TERRAIN_SHADER_QUALITY` | 17 / 17 / 17 (+ 11 + 30 in the JSON) | all | stand-in lacks the members of the terrain system |
| Kopernicus | `ShadowMan.Awake`, `ToolbarButton.Start`, `SinkingBugFix`, `StarLightSwitcher`: type initializer and missing-member exceptions | 4 / 4 / 4 | all | the same stand-in gaps |
| Kopernicus | `MainMenuFixer`, `LogAggregatorWorker` (`Could not load type 'MainMenu'`, `ExcludeFromDocsAttribute`) | 2 / 2 / 2 | all | types of the game the stand-in does not have |
| KSPTextureLoader | `TextureLoader.Update/Awake`: type initializer (`get_Context`, `get_Instance`) | 23 / 23 / 18 | all | its static context fails to build on the stand-in |
| KerbalEngineer | `KerbalEngineer -> Exception`: `NullReferenceException`, logged as Info | 755 / 265 / 0 | tour, editor | the mod's own catch logs it as Info; cause not identified (a null the stand-in returns) |
| KerbalAlarmClock | `Failed to Load ConfigNode from file(... PluginData/settings)` | 5 / 4 / 1 | all | the settings file is absent from the install copy (first run) |
| EVEManager | `GlobalEVEManager.Awake`: `ArgumentNullException` | 3 / 0 / 0 | tour | a null the stand-in leaves in place (not traced) |
| TweakScalerFSBuoyancy | `Startup.Awake`: `AlreadyLoadedException` (assembly already loaded) | 1 / 1 / 0 | tour, editor | the same DLL is loaded by two folders |
| SCANsat | none | 0 (103 / 105 / 64 Info lines) | all | the setup exception of plan 1818 did not reproduce in these runs |

## Ranked top fixable issues

1. **Stand-in `Part` lacks `FindHeirarchyTransform`** (FAR rebuild coroutines, 20 / 57 / 20 logged). A stand-in member: fixable in `modhost/Stubs`.
2. **Kopernicus terrain stand-ins lack `PQSCache.PresetList`, `AtmosphereFromGround.planet`, `PlanetariumCamera.minDistance`, `GameSettings.TERRAIN_SHADER_QUALITY`** (about 80 logged, 17 + 22 + 30 + 11 in the JSON). Stand-in members; fixable.
3. **FAR `FARAeroPartModule.Start` index out of range** (70 in the JSON). Needs tracing of the list it indexes; fixable once the stand-in fill is found.
4. **TweakScale `UpdateFirst` / `Update` null references** (75 in the JSON). Its prefab or config is null for some part; the muted loop makes it a one-off per instance, but the counts are large.
5. **KerbalEngineer's NullReferenceException logged as Info** (755 / 265). Largest single count in the runs; cause unknown; it only shows with this option on.
6. **TweakScale `Scaletype==null` for `BN_*` and `probeCoreOcto_v2` parts** (37 in the editor). A part config without a scale type; a data issue, not a stand-in gap.
7. **Restock launch clamp `LateUpdate` null reference** (30 in the JSON) and **missing stock textures** `Squad/...dds` (11 per run). The texture catalogue does not index those stock files.
8. **KSPTextureLoader static context fails** (23 / 23 / 18). A stand-in initialiser gap.
9. **FAR flight GUI null reference / null argument** (20 each in the JSON). The GUI reads something the stand-in leaves null.
10. **`AnimationCurve` keyframe `weightedMode` missing** (`ferram4.ExactCurve`, 38 in the logs). A stand-in member.

Not counted above: `Sequence contains no elements` (20, editor, TweakScale Awake), `KerbalAlarmClock` config (5), `TweakScalerFSBuoyancy` already loaded.

## Tests

- `ModInfoLogTests` 9 of 9 passed.
- The quick tier and the no-incremental builds: see the commit message and the hand-back.
