# 2027: GameSettings stand-in values from the install's settings.cfg

**Status:** partly done (branch `2027-gamesettings-values`, from `origin/experimental-native-modssupport`, not pushed). The GameSettings part is done and tested. The terrain warning is not fixed: its cause is outside GameSettings and needs a decision (below).

## Problem

Owner report, native mod host with the full mod list: Kopernicus shows the popup "You have changed the Terrain Detail setting. Do note that can slightly change terrain altitudes, potentially affecting landed vessels! Revert this setting back if unsure." The owner never changed it. The popup's dialog is named `Kopernicus` and is shown with the `MainMenuSkin`.

## Cause of the popup (measured in the IL, not in the game's code)

Kopernicus's `RuntimeUtility.Update` (IL from `docs/analysis-tools/modil`, `Kopernicus.dll`) does this:

1. Each Update, while `HighLogic.LoadedScene` is 2 or 3, it counts `setPQSTimer`; past 120 it resets the count and runs the check.
2. The check compares `PQSCache.PresetList.preset` with `ConfigReader.SelectedPQSQuality` (string equality). When they differ, it sets `SelectedPQSQuality` to the preset and shows the popup above.

The two inputs:

- `PQSCache.PresetList.preset` is the install's `settings.cfg` `TERRAIN.preset`, which is `Default` in the reference install. The stand-in reads it in `modhost/Stubs/Assembly-CSharp/CommunityFixes.cs`.
- `ConfigReader.SelectedPQSQuality` is set first from that preset (the constructor), then overwritten by Kopernicus's own config: `GameData/Kopernicus/Config/01_DefaultConfig.cfg` has `SelectedPQSQuality = High` and `02_ConfigCompat.cfg` copies it with `%SelectedPQSQuality`.

So `Default` (install) differs from `High` (Kopernicus's shipped default) and the first check on a menu scene shows the popup.

**The GameSettings fields are not in this comparison.** Changing them does not change the popup. The Kopernicus fields that read `GameSettings` are `TERRAIN_SHADER_QUALITY` (materials, and `TerrainQualitySetter`, which warns only when `WarnShaders` is on), `MAP_MAX_ORBIT_BEFORE_FORCE2D`, `UI_SCALE`, `SaveSettings`. None of them is the terrain preset.

## Evidence on the popup (harness)

| Run | Scenario | Popup lines (before the fix) | Popup lines (after the GameSettings change) |
|---|---|---|---|
| `before2` | `hub`, full list | 0 | - |
| `before3` | `launch`, full list | 0 | - |
| `before4` | `loading`, full list, menu scene on | 0 | - |
| `after` | `hub`, full list | - | 0 (the run ends with the same hub check failure as `before2`, the haze pass; no `MissingFieldException` or `MissingMemberException` in either log) |

Every run above had the popup log line (below) in place, so a shown popup would have been counted. The popup is not logged by Kopernicus and the stand-in did not log stock popups before this plan. This plan adds one line in `SpawnPopupDialog` (`[modhost-native] popup dialog shown: <name>: <message>`). The owner's report is not reproduced in these three scenarios: none of them held the scene at main menu or settings for 120 Update ticks. A count of 1 before and 0 after therefore has not been measured in the harness; see "Not done".

## GameSettings: what changed

The stand-in fields now take their value from the install's `settings.cfg` when it has the name (`modhost/Stubs/Assembly-CSharp/GameSettingsValues.cs`, read once from `GameHooks.InstallRoot`, as `PQSCache.PresetList` already is), else the stock default written in the declaration. The stock defaults are the reference install's values, read as data.

Fields whose value was wrong (declared value -> install value):

| Field | Was | Now | Mod readers (corpus) |
|---|---|---|---|
| `FRAMERATE_LIMIT` | 60 | 120 | ModuleManager (sets it around its load) |
| `MAP_MAX_ORBIT_BEFORE_FORCE2D` | 10 | 150 | Kopernicus |
| `SHIP_VOLUME` | 1 | 0.5 | Firespitter, RasterPropMonitor (JSI), KAS, KIS |
| `UI_VOLUME` | 1 | 0.5 | KAS, KIS, TriggerTech |
| `WARP_TO_MANNODE_MARGIN` | 15 | 60 | RasterPropMonitor (JSI) |

Fields read from the file, value unchanged: `UI_SCALE`, `UI_SCALE_APPS`, `KERBIN_TIME`, `SYNC_VBL`, `TERRAIN_SHADER_QUALITY` (0), `SIMULATE_IN_BACKGROUND`, `VERBOSE_DEBUG_LOG`, `SHOW_TRANSLATION_KEYS_ON_SCREEN`, `LOG_MISSING_KEYS_TO_FILE`.

Fields the corpus reads that no stand-in declared (a read was a `MissingFieldException` in that method), now declared with the install's value: `EXTENDED_BURNTIME`, `DELTAV_CALCULATIONS_ENABLED`, `DELTAV_APP_ENABLED`, `AUTOSTRUT_SYMMETRY`, `FI_LOG_TEMP_ERROR`, `PAW_NUMERIC_SLIDERS`, `SURFACE_FX`, `TEMPERATURE_GAUGES_MODE`, `MASTER_VOLUME` (0), `PHYSICS_FRAME_DT_LIMIT` (0.04), `SOUND_NORMALIZER_ENABLED`, `SOUND_NORMALIZER_THRESHOLD`, `SOUND_NORMALIZER_RESPONSIVENESS`, `SOUND_NORMALIZER_SKIPSAMPLES`.

No value source (keybindings: the install keeps them in its layout file, not in `settings.cfg`; the stock default binding stays): `MODIFIER_KEY`, `BRAKES`, `THROTTLE_UP`, `THROTTLE_DOWN`, `THROTTLE_CUTOFF`, `TRANSLATE_UP`, `TRANSLATE_DOWN`, `CAMERA_NEXT`, `HEADLIGHT_TOGGLE`, `TAKE_SCREENSHOT`, `Editor_pitchDown`, `Editor_pitchUp`, `Editor_resetRotation`, `Editor_rollLeft`, `Editor_rollRight`, `Editor_toggleSymMethod`, `Editor_yawLeft`, `Editor_yawRight`.

Field types were taken from the mods' own member references (`docs/analysis-tools/modsigs`), not guessed.

### Terrain quality mapping: not done

The owner asked to map Periapsis's terrain quality onto the field. Not done: Periapsis's terrain setting is `GraphicsQualityRules.DetailQuality` (0 to 2, a shader lookup count), not the stock 0 to 3 `TERRAIN_SHADER_QUALITY`. Mapping would make the field differ from the install's `settings.cfg`, which the new test requires. The field keeps the install's value.

## Tests

- `modhost/Tests/GameSettingsValuesTests.cs`: parsing (values, missing name, wrong shape, no install root); the corpus-read names declared with their types; every bool/int/float field whose name the install file holds equals that file value (25+ fields, asserted non-vacuous). A module initializer sets `GameHooks.InstallRoot` from `PERIAPSIS_KSP_INSTALL` when it is unset, so the fields read the install whatever order the tests run in.
- Ran: `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter "GameSettingsValuesTests|TerrainStandInTests|KopernicusStandInTests"` with `PERIAPSIS_KSP_INSTALL` set: 85 passed, 0 failed, 0 skipped.
- Build: `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors. The modhost test build: 0 warnings.

## Not done (needs a decision)

The popup. Two ways to remove it, both change behaviour the owner should choose:

1. Keep the install's `TERRAIN.preset = Default` and make Kopernicus's `SelectedPQSQuality` take it after Kopernicus's config is parsed (the host sets it, as the install's preset is the stock game's selection). The popup then shows only when the player changes the setting. Needs a hook after Kopernicus's config load.
2. Map Periapsis's graphics preset onto `PresetList.preset` (Low, Medium, High to Low, Default, High). This makes the popup depend on the machine's default quality (Medium gives `Default`, which still differs from `High`), so it does not remove the popup on every machine.

Recommendation: 1. Not implemented here because it overrides Kopernicus's state from the host.

## Worklog

Not written: subagents do not log.
