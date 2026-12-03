# Plan 2020: the EVE config editor lists no config (native mod host)

Branch `2020-eve-config-window` (from `origin/experimental-native-modssupport`, bff8f3e4). Owner report: with the native host and the full mod list,
the visual enhancements mod (EVE 1.11.7.2) draws its clouds and city lights, but its own window (toolbar button in the space centre, "EVE 1.11.7.2
Config Editor") says "No config! Please add a config with the content of ... to populate" for every manager.

## Symptom and reproduction

`-harness editor-part-mods -mods-eve-config` with `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` = the standard list (modhost README).
The harness opens the window from its toolbar button, reads the window's texts, and presses the manager selector's arrow through the seven managers.
It fails when a manager's text has no config, or when the window is not open. It writes `hub-eve-open.png` (the first manager) and `hub-eve-after.png`
(the clouds manager, with its config).

## Where the configs come from (install)

The config nodes are in the planet pack `GameData/BoulderCo/`, not in the mod's own folder (`GameData/EnvironmentalVisualEnhancements/` has no `.cfg`):

| File | Top-level node | Manager (`get_configName`) |
|---|---|---|
| `pqs.cfg` | `PQS_MANAGER` | `PQSManagerClass` |
| `Atmosphere/clouds.cfg` | `EVE_CLOUDS` | `CloudsManager` |
| `shadows.cfg` | `EVE_SHADOWS` | `ShadowManager` |
| `CityLights/cityLights.cfg` | `EVE_CITY_LIGHTS` | `CityLightsManager` |
| `textures.cfg`, `Atmosphere/Textures/textures.cfg` | `EVE_TEXTURE_CONFIG` | `TextureConfig` |

No `EVE_ATMOSPHERE` or `EVE_TERRAIN` node exists anywhere in this install, so the atmosphere and terrain managers correctly say "No config!" (as the
original does with no such node).

## Which call the window uses

Read from the DLLs' IL (`docs/analysis-tools/modil`, `--type` and `--refs`; no decompiled source, no `Assembly-CSharp.dll`):

- `GlobalEVEManager.DrawMainWindow` calls `GenericEVEManager.DrawGUI` for the selected manager. `DrawGUI` reads `ConfigFiles` and draws
  "No config!" when that list is empty.
- `ConfigFiles` is filled only by `EVEManagerBase.LoadConfig`, which calls `GameDatabase.Instance.GetConfigs(configName)` (the manager's
  `get_configName`: `PQS_MANAGER`, `EVE_CLOUDS`, ...) and wraps each `UrlConfig` in `Utils.ConfigWrapper`.
- `LoadConfig` runs from `EVEManagerBase.Setup`, which runs only from `GlobalEVEManager.Setup` (in `Awake`, or in `FixedUpdate` after a 5-tick countdown).
  `Awake` runs `Setup` only when `ShaderLoaderClass.loaded` is already true (`ShaderLoader.Start` loads the shader bundle and sets it).

The drawing path does not use the window's list: the clouds and city lights are drawn by the host's own reader (`modhost/Bodies/EveOverlays.cs`) from
the same database nodes, which is why they rendered while the window was empty.

## Cause (four host answers, each found with a probe)

1. **Start order.** `NativeModLoader.StartsIn` started every-scene addons in the instant batch (`StartsIn(EveryScene, Instantly)` was true, asserted by
   plan 1875's test). `GlobalEVEManager` (every scene) was created during LOADING, before `ShaderLoader`'s `Start` had run, so its `Awake` saw
   `loaded == false`: no `Setup`, no countdown, no `LoadConfig`. Measured: `GetConfigs` was never called with an EVE name; the `Awake`/`Start`
   dispatch log showed `Awake` at LOADING and `ShaderLoader.Start` after it. In KSP the every-scene addon's `Awake` runs after the instant addons have
   started (its `GetManagers` runs at LOADING, its late setup at MAINMENU).
2. **Config parent.** `GameDatabase.GetConfigs` returned `UrlConfig`s with `parent == null` (the stub's own comment: "null for a node the host gave by
   type"). `ConfigWrapper..ctor` reads `uc.parent.url`: `NullReferenceException` for each manager ("Issue loading PQSManagerClass!").
3. **Missing stand-ins** that the window calls while drawing (each one muted `OnGUI` after ten frames, so the window closed on the first throw):
   - `PlanetariumCamera.SetTarget(string)` (body selector): "Method not found".
   - `FlightGlobals.currentMainBody` null outside a flight: `DrawBodySelector` took the null branch and dereferenced the body. In the original the
     current body is the home body outside a flight.
   - `ConfigNode.GetNodes(string, string, string)` (object selector filter): "Method not found".
   - `UnityEngine.TooltipAttribute` (field height helper reads it by reflection): `TypeLoadException`.
   - `ConfigNode.WriteEnum(Enum)` (saving enum fields): "Method not found".
   - `Color.op_Multiply(float, Color)` (clouds material constructor): "Method not found".

## Changes

- `modhost/Runtime/NativeModLoader.cs`: `StartsIn` no longer starts every-scene addons in the instant batch.
- `modhost/Runtime/NativeModuleProvider.cs`: every-scene addons are made after the instant batch has started, still under the loading scene (the
  barrier path per mod, after its `StartNow`; the non-barrier path after `StartNow(instantly)`). `SupplySceneBodies` sets
  `FlightGlobals.currentMainBody` to the home body when none is set.
- `modhost/Stubs/Assembly-CSharp/Science.cs` (`GetConfigs`) and `Loader.cs` (`UrlFile(string)`): each config's `parent` is its file, whose url is the
  path without the node's name.
- `modhost/Stubs/Assembly-CSharp/FlightComputers.cs`: `PlanetariumCamera.SetTarget(string)` (returns 0; the caller drops it).
- `modhost/Stubs/Assembly-CSharp/ConfigNode.cs`: `GetNodes(name, valueName, valueContents)`, `WriteEnum(Enum)`.
- `modhost/Stubs/UnityEngine.CoreModule/EditorAttributes.cs`: `TooltipAttribute`. `Values.cs`: `Color operator *(float, Color)`.
- Harness: `godot/Scripts/Harness/Editor/EditorCheck.ModWindows.cs` (`AddEveConfigScript`, `-mods-eve-config`), dispatched in `EditorCheck.PartMods.cs`.
- Tests: `modhost/Tests/EveConfigWindowTests.cs` (new; `GetConfigs` gives each config its file as parent, one parent per file, `SetTarget(string)`),
  `modhost/Tests/KopernicusStarStartupTests.cs` (the `StartsIn` rule: every-scene addons not in the instant batch, in the every-scene pass).

## Before and after

- Before (`-mods-eve-config`, unchanged code): the window opens on PQSManagerClass and reads "No config! Please add a config with the content of
  "PQS_MANAGER{}" to populate." (`hub-eve-before.png`, from the first run).
- After: PQSManagerClass lists `BoulderCo/pqs` with Apply, Save, the body selector (Kerbin) and Add (`hub-eve-open.png`). The clouds manager lists
  `BoulderCo/Atmosphere/clouds` (`hub-eve-after.png`). The harness checks this for clouds, city lights, shadows, PQS and texture config, and checks
  "No config!" for atmosphere and terrain (no node in this install). Harness result: `passed: true`, 0 `muted: EVE` lines.

## Tests run

- `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj`: 468 passed, 170 skipped (install-backed), 0 failed.
- Targeted: `EveConfigWindowTests` and `KopernicusStarStartupTests`: 11 passed.
- Harness: `-harness editor-part-mods -mods-eve-config` with the standard list (passed).

## Not done (noticed, separate)

- `PQSManager.PQSWrapper.Update` is muted in the space centre: `FlightCamera.get_Target()` is missing from the stand-in ("Method not found"). It is not
  part of the config window; it affects the PQS wrapper's per-frame update in the hub.
- The every-scene start order is shared by all mods. The change is covered by the modhost suite and the EVE harness, not by a run of every mod
  scenario; a run of the other every-scene mods' harnesses would show any regression.
