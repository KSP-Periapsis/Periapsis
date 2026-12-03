# 1898: Custom Barn Kit facility prices and level counts reach the career

Branch `1898-barnkit-facilities`, from `1892-barnkit-tracker` (106d807e). Committed on the branch, not pushed, not merged.

## Goal

Give the native host's stand-in buildings to Custom Barn Kit (CBK), so its `default.cfg` prices and level counts reach the career,
and check it in the career harness JSON (`facilityPrices`).

## What was built

- `modhost/Runtime/NativeModuleProvider.Facilities.cs` (new): one `Upgradeables.UpgradeableFacility` stand-in per upgradable
  building (`id` = `SpaceCenter/<building>`, GameObject named after the building, three levels, current level from the head's
  `PeriapsisLevels`). Each is registered in `ScenarioUpgradeableFacilities.protoUpgradeables` (stock registration). `FacilityCosts()`
  reads the level costs back (index = level - 1); a building with no level above the first priced is left out.
- `NativeModuleProvider.cs` `StartScene`: the buildings are made before the space centre's addons start. The level event
  `GameEvents.onLevelWasLoaded` now fires after the scene ticks (its addons' `Start`), not before, when the scene ticks.
- `modhost/Stubs/Assembly-CSharp/Facilities.cs`: `UpgradeLevel` gets a `levelText`, a `levelStats` and a `facilityPrefab` (the
  game gives each level all three; CBK reads them when it rebuilds the levels).
- `modhost/Stubs/Assembly-CSharp/World.cs`: `SpaceCenterFacility` values: `TrackingStation` 6, `SpaceplaneHangar` 7 (were the other way).
- `sim/World/ExternalModules.cs`: optional `IExternalFacilityLevels` (a provider's face that re-prices buildings).
- `sim/Career/FacilityLimitsTable.cs`: `FacilityPrices.WithCosts(...)`. `sim/Career/FacilityLevels.cs`: `Prices`, `ReplacePrices(...)`.
- `godot/Scripts/Hub/Boot.ModScenes.cs`: after the space centre starts in the host, `RefreshFacilityPricesFromHost()` takes the host's figures.
- `godot/Scripts/Harness/Boot/FacilitiesCheck.cs`: reports `facilityPrices` and `facilityPriceSource`; the hover check reads the building's
  own level count (`Level 1 of 4` for the tracking station, OPM's patch) instead of a fixed three.
- `modhost/Tests/CustomBarnKitFromDllTests.cs`: `The_space_centre_buildings_take_the_mods_prices` (nine buildings, CBK config figures).

## How the mod's reprice was found

Reflection over `CustomBarnKit.dll`'s IL (names only, not decompiled source; a small probe in a temporary folder):

- `CustomBarnKit.Start` subscribes to `GameEvents.onLevelWasLoaded`. `LoadUpgradesPricesSceneChange` runs `LoadUpgradesPrices`,
  which reads `HighLogic.CurrentGame`, `Game.Mode`, `ScenarioUpgradeableFacilities.protoUpgradeables`, and matches each
  `UpgradeableFacility` by GameObject name through `Enum.Parse<SpaceCenterFacility>`.
- Before the fix the host fired `onLevelWasLoaded` before the addons' `Start`, so the subscription came too late (the log shows
  "Loading new upgrades prices" only after the fix).
- The next failure was a `NullReferenceException` inside `LoadUpgradesPrices` (IL offset 371 from the host's stack trace):
  CBK copies the old level's `levelStats` into the new one, and the stand-in's levels had none.
- After that, the prices arrived but two buildings had the other's figures: CBK's switch is compiled against stock enum values, and
  the stand-in's values had `TrackingStation` and `SpaceplaneHangar` swapped.

## Numbers

Test `The_space_centre_buildings_take_the_mods_prices` (`PERIAPSIS_MOD_CORPUS` = KSP-modtest), passes. Per building, level 2 and up:

| Building | CBK `default.cfg` | Read back by the test |
|---|---|---|
| VAB, SPH | 56000, 225000, 845000 | 56000, 225000, 845000 |
| Launch pad, Runway | 19000, 75000, 282000 | same |
| Astronauts, Mission control | 19000, 75000, 282000 | same |
| Tracking station | 38000, 150000, 563000 (3 levels) | 38000, 150000, 563000, 2185000 (OPM's patch makes 4 levels) |
| Administration | 38000, 150000, 563000 | same |
| Research | 113000, 451000, 1690000 | same |

Harness `facilities` with the brief's mods (`C:/tmp/p1898-out2/harness-facilities.json`, `facilityPrices`):
`facilityPriceSource` = "install with a host's re-pricing"; upgrade to level 2 / 3:

| Building | Before (install only, `C:/tmp/p1898-out1`) | After |
|---|---|---|
| VAB, SPH | 225000, 845000 | 225000, 845000 |
| Launch pad | 50000, 282000 | **75000, 282000** |
| Runway | 75000, 282000 | 75000, 282000 |
| Tracking station | 150000, 563000 (3 levels) | 150000, 563000, 2185000 (4 levels) |
| Research | 451000, 1690000 | 451000, 1690000 |
| Mission control, astronauts | 75000, 282000 | same |
| Administration | 150000, 563000 | same |

The launch pad's level-2 price (the check in the brief) is 75000 now, as CBK's config says. The first CBK figure of each building is
level 1's base value (never charged), as the install stores it.

Quick tier (`PERIAPSIS_KSP_INSTALL` set, `Tier!=Install&Tier!=Slow`): Data 1335 of 1335, ModHost.Native 292 of 292,
Sim 6192 of 6193 (1 skipped). Build: no warnings.

## Harness exit

The `facilities` run still exits 1 on its own fixture checks (launch pad mass 32.7 t over the fixture's 32.6 t, and the part count
and launch refusal checks), recorded in plan 1892. The hover check changed only for the four-level tracking station.

## Side effect

Test and harness runs against `KSP-modtest` wrote mod runtime files into the install (about 100 files newer than 10:10:
`GameData/001_ToolbarControl/PluginData/ToolbarControl.cfg`, `GameData/ContractConfigurator/log/ScanSatOfficial/*.log`,
`GameData/KerbalEngineer/KerbalEngineer.log`). The original `ToolbarControl.cfg` content was not kept.

## Outcome

Met for the prices and level counts that CBK sets: the career reads the mod's figures. The launch pad's level-2 price is 75000.
