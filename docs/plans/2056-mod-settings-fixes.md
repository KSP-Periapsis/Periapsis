# Plan 2056: three owner reports on mods (readouts, Kerbal Engineer's window, Kopernicus's popup)

**Status:** A done (no code change; the box is another mod's), B partly done (generic persistence fixed; the Kerbal Engineer window's close-then-relaunch
not reproduced end to end), C done in code (the popup not reproduced in the harness, before or after). Branch `2056-mod-settings-fixes` from
`origin/experimental-native-modssupport` (9b3bbebf). Not pushed.

Harness setup: `<modded install>` (read only; a run's writes go to the run's `<saves>-mod-overlay`, never to the install), the standard
mod list from `modhost/README.md`, `PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30`, `--audio-driver Dummy`, `--log-file` per run, `-harness-stall 900`, a fresh
`-saves` folder per run. Runs in `C:/tmp/p2056-runs/`.

## A. A top-left altitude readout with the bundled Flight readouts switched off

**Finding: not the bundled mod, not core HUD's altitude box. It is Kerbal Engineer's own readouts.**

- `pad-idle` with `-bundled-disable Readouts` (`C:/tmp/p2056-runs/A-before/out/harness-pad-idle.png`): a box at the top left with **Altitude (Terrain)
  12.7 m, Vertical Speed, Horizontal Speed, Biome, Situation**, and a box with **Apoapsis Height, Time to Apoapsis, Periapsis Height, DeltaV (Current/Total)**.
  The core altitude box (**Radar altitude / Sea level**) is also there, as the readouts README says it stays.
- The same run with `KerbalEngineer` left out of `PERIAPSIS_MODHOST_NATIVE_MODS` (`C:/tmp/p2056-runs/A-noker/out/harness-pad-idle.png`): both
  boxes are gone; the core altitude box stays.
- The strings **Altitude (Terrain)**, **Horizontal Speed**, **Vertical Speed**, **Biome**, **Situation** and **Apoapsis Height** are in
  `KerbalEngineer.dll` (metadata strings, `docs/analysis-tools/modsigs`).

Change: none to code. `mods/Readouts/README.md` says which boxes are Kerbal Engineer's. Kerbal Engineer's visibility of its own readouts is its settings
(item B), not the bundled switch.

## B. Kerbal Engineer's options window opens on every launch

**Findings (from the mod's metadata and the overlay files):**

- Kerbal Engineer keeps its window state in its own XML files under `GameData/KerbalEngineer/Settings/` (`SettingHandler.Save`/`Load`, `SettingHandler.Set`).
  It does not use `KSP.IO.PluginConfiguration` and does not reference `IOUtils`. So the mod's own settings path is its folder, which the run's overlay
  holds for a protected install (`ModWriteOverlay`), and the install otherwise (the rule in plan 2024).
- Its windows write their state in `OnDestroy`/`OnDisable` (the mod's log shows `BuildAdvanced->OnDestroy`). The host's quit path sent only `OnDisable`
  (plan 2024), so a window's state written in `OnDestroy` was lost when the game quit from a flight. The Settings folder after a quit from a
  flight had no `DisplayStack.xml` (the flight's display stack) and no change to the windows' files.

**Changes:**

1. `modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs` (`DisableAll`): after `OnDisable`, each started, awake behaviour also gets `OnDestroy` at quit,
   as Unity destroys the same objects. Measured: the quit of `pad-idle` (run B-after1, fresh saves) now writes `Settings/DisplayStack.xml` (638 bytes, `hidden`
   false) and rewrites `SectionLibrary.xml`; before the change neither was written at quit.
2. `modhost/Stubs/Assembly-CSharp/Aerodynamics.cs` (`KSP.IO.PluginConfiguration`): `save()` and `load()` were no-ops (plan 1648 recorded them as [H]). A mod
   that keeps its settings in a `PluginConfiguration` now gets them back on the next launch. The file is `<TypeName>.cfg` in the mod's file area
   (`IOUtils.GetFilePathFor`: the run's overlay for a protected install, the mod's folder otherwise). Values are typed by a prefix (`bool|`, `int|`, `long|`,
   `float|`, `double|`, `string|`). Covered by `modhost/Tests/PluginConfigurationTests.cs` (2 tests).

**Not verified:** the owner's case itself (close the Flight Engineer window, quit, relaunch, the window stays closed). The harness has no scenario that
closes a Kerbal Engineer window (its windows are Unity UI through the canvas recorder, and no helper presses a canvas button by name). The file that holds
the options window's visibility is not identified: `GeneralSettings.xml` is written empty at quit, `FlightEngineerCore.xml` is never written. Next step for
B: a harness step that presses the window's close control, then a second launch on the same `-saves` folder, and read which `Settings/*.xml` changed.

## C. Kopernicus's "Terrain Detail" popup

**Cause (plan 2027, measured in Kopernicus's IL, `docs/plans/2027-gamesettings-values.md`):** the popup is not about `GameSettings`. Kopernicus's update
compares `PQSCache.PresetList.preset` (the install's `settings.cfg` `TERRAIN.preset`, `Default` in the reference install) with its own selected quality
(`High`, from its shipped config). When they differ it shows the popup. So the stand-in value that makes the popup go is the preset name, not a
`GameSettings` field.

**Change:** `modhost/Stubs/Assembly-CSharp/CommunityFixes.cs` (`ReadPresetList`): the reported selected quality is the highest preset the install defines
(the last `PRESET` node, `High` in the reference install), because Periapsis draws its own terrain. The install's own selection stays in
`PQSGlobalPresetList.InstallPreset`. A generic rule with no mod-specific code. `modhost/Tests/TerrainStandInTests.cs` updated.

**Side effect to watch:** a mod that picks its planet detail from `PresetList.preset` by name now gets the High preset's values, not Default's. Nothing in the
sim reads it.

**Not verified:** the popup itself. The harness `modwindow` scenario (held at the main menu for its full length, 420 s limit) logged no
`popup dialog shown` line before the change, and `[Kopernicus] No main menu object!` shows Kopernicus's main menu fixer finds no menu in our host, so
its update may not run there. The owner's "on launch" scene was not reproduced. Check: a launch of the owner's mod list, the popup not shown.

## Tests and builds

- `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter "PluginConfigurationTests|TerrainStandInTests|KopernicusStandInTests"`: 82 passed.
- Builds: see the final report.
