# 1819: stand-ins for a planet-pack mod's terrain members

**Status:** done (branch `1819-kopernicus-standins`, from `1815-mod-log-census`, not pushed).

## Problem

Plan 1815's census found the planet-pack mod's runtime utility failing on four stand-in members: `PQSCache.PresetList`, `AtmosphereFromGround.planet`, `PlanetariumCamera.minDistance` and `GameSettings.TERRAIN_SHADER_QUALITY`. The first one fails the mod's runtime-utility type initialiser, so every script of that mod failed behind it (37 type-initialiser failures in the tour run). Each fix below unblocked the next gap in the same path, and each gap is listed with the commit that closes it.

## Fixes (one commit each)

| Commit | Member | Value and source |
|---|---|---|
| `bc2498a6` | `PQSCache.PresetList` (+ `PQSPreset`, `PQSSpherePreset`, `PQSGlobalPresetList`) | The install's `settings.cfg` TERRAIN node, read through `GameHooks.InstallRoot`: `preset = Default`, PRESET nodes Low, Default, High, each with its PLANET nodes (name, minDistance, minSubdivision, maxSubdivision) [C: the reference install's file]. Empty without an install root. |
| `9c65e65f` | `AtmosphereFromGround.planet` | Instance field, unassigned (the stand-in world builds no atmosphere components). |
| `54afa1b2` | `PlanetariumCamera.minDistance` | 10 [H]: the value the mod applies to a body without a zoom limit; the stock default is not in the install's data. |
| `587ff137` | `GameSettings.TERRAIN_SHADER_QUALITY` | Static int, 0 [C: the install's `settings.cfg`]. |
| `104c4dd1` | `PlanetariumCamera.targets`, `GetCameraTransform()` | Empty map-target list (the host does not mirror the map's objects) [H]; the camera's own transform. |
| `3533e577` | `GameSettings.SaveSettings()` | Static no-op: the install's settings belong to the head [H]. |
| `a2e829c5`, `c83e55bd` | `MapView.MapIsEnabled` setter | No-op setter; the getter reads the head's state, as before [H]. The follow-up fixes a nullable warning in the test. |
| `5d606b76` | `GetComponentsInChildren<T>(bool, List<T>)` on component and game object | Clears the caller's list, fills it with the children's components of the type. |
| `7f923737` | `ScenarioDiscoverableObjects` type, `Game.RemoveProtoScenarioModule` | Empty scenario module; the removal finds nothing and returns false (the host keeps no proto scenario list) [H]. |
| `62890e54` | `SpaceCenter` type | `Instance` null and `SpaceCenterTransform` null: the host's hub is not the stock space centre object [H]. |
| `5ce73b55` | `SpaceCenter.Instance` as a static field | Fixes a mistake in `62890e54` found by the launch run: the mod reads it as a field (11 `MissingFieldException`). |

Tests: `modhost/Tests/TerrainStandInTests.cs` (12 tests, one or more per member; the preset tests parse a fixture of the same shape as the install's file, with no file written).

## Runs

Install: a copy of `KSP-modtest` (`C:\tmp\kop-1819-install`, 57 non-stock GameData folders). Build: the branch head; `PERIAPSIS_MOD_LOG=info`, `--max-fps 30`, `--audio-driver Dummy`, `-mods` with all 57 folders. Logs in the run folders.

The Kopernicus exception counts are the signatures in each run's head log (`godot.log`).

| Signature | Tour before | Tour after | Launch before | Launch after |
|---|---|---|---|---|
| `PQSCache.PresetList` | 17 | 0 | 17 | 0 |
| `AtmosphereFromGround.planet` | 22 | 0 | 22 | 0 |
| `PlanetariumCamera.minDistance` | 11 | 0 | 11 | 0 |
| `GameSettings.TERRAIN_SHADER_QUALITY` | 11 | 0 | 11 | 0 |
| type initialiser of the mod's runtime utility | 37 | 0 | 17 | 0 |
| `PlanetariumCamera.GetCameraTransform()` | 11 | 0 | 11 | 0 |
| `PSystemManager.systemPrefab` | 2 | 13 | 2 | 13 |
| `KSP.UI.Screens.RDArchivesController` (type) | 0 | 1 | 0 | 1 |
| Kopernicus-muted updates (lines) | 7 | 2 | 7 | 2 |
| Kopernicus stack-frame lines | 41 | 21 | 39 | 19 |

Behind the four named members, these showed up and are now 0 (counts in the tour run, the same order in the launch run): `PlanetariumCamera.targets` 11, `GameSettings.SaveSettings` 11, `Component.GetComponentsInChildren(bool, List)` 11, `MapView.set_MapIsEnabled` 7, `ScenarioDiscoverableObjects` 5, `SpaceCenter` 11 (launch: 11 `SpaceCenter.Instance` as a property, fixed in `5ce73b55`).

Harness: all null references in the tour run total 965 before and 978 after (KerbalEngineer and SCANsat account for almost all of them; the Kopernicus-attributed ones are 3 to 4 in both). The per-frame counts move with timing; the increase is not from the Kopernicus path.

Screenshots: the tour's Space Centre frame and the launch frame are the same as before the change, apart from the build stamp. The "Houston, we have a Problem" dialog (TweakScale's duplicate `Scale.PartDB` load) is in the baseline as well; it is not from this change.

## Census

`ModLoadCensusTests` over the same copy (`census-before.txt` / `census-after.txt`):

- `Kopernicus.dll` uncompiled methods: 2186 to 2168; compiled 7539/9725 to 7557/9725.
- Stand-in references present: 1635/3054 to 1667/3059.
- The four named members, and `GetCameraTransform`, no longer listed missing.

## Not done (reported, not stand-in gaps this plan can close honestly)

- **`PSystemManager.systemPrefab` (13 in the tour).** The planetary system's body tree (`PSystem.rootBody`, `PSystemBody`, also missing from the stand-ins) is the stock system's spawn data. The host does not run that loader (the planet packs are read natively, plan 1641). A null field would only turn the missing-field error into a null reference, so none was added.
- **`KSP.UI.Screens.RDArchivesController` (1).** The mod's R&D fixer reflects over the stock R&D controller's private fields and calls its methods. Without an R&D screen to find, an empty type gives a null reference instead of a type error. Not added.
- **Remaining null references in Kopernicus frames** (`FixZooming`, `ShadowMan.Init`, `ShadowMan.DelayedInit`, `RuntimeUtility.LateUpdate` and `StarLightSwitcher`, 2 to 4 each in a run; muted after 10 frames). Not analysed further; they are on the map camera and the shadow and R&D setup, which the host does not model.
- The census still lists about 2168 uncompiled Kopernicus methods: the planet system, the loaders and the visual shaders, none of which run in this layer.
- Not touched: `GameEvents.onProtoVesselLoad` (2 in both runs, pre-existing).

## Tests

- `TerrainStandInTests`: 12 of 12 passed (after the last commit).
- Quick tier and the 0-warning builds: see the hand-back.
