# 2157: Custom Barn Kit facility prices and level counts reach the career (check and pin)

Branch `2157-barn-kit-prices`, from `origin/main` (2a6f54c6). Not pushed, not merged.

## Problem

`docs/43-mod-compatibility.md` and `sim/Docs/ModCompatibilityNotes.cs` rated Custom Barn Kit "Works with gaps" and said the career does not read its facility
upgrade prices or level counts "because the stand-in has no facility objects for the DLL to re-price". The brief was to make them come from the mod.

## Diagnosis

That is already done: plan 1898 gave the native host stand-in building objects (`NativeModuleProvider.Facilities.cs`), the mod's own DLL sets their level costs
and counts from its config, `IExternalFacilityLevels.FacilityCosts()` reads them back, and `Boot.ModScenes.RefreshFacilityPricesFromHost` replaces the career's
prices (`FacilityLevels.ReplacePrices(Prices.WithCosts(...))`) when the space centre starts. The compatibility row was never updated, and the career half had
no test of its own (only the host half, `The_space_centre_buildings_take_the_mods_prices`). No code change is needed; nothing fails before this plan.

## What this plan does

- Re-checks it end to end on current `origin/main`: modhost tests (`CustomBarnKitFromDllTests`, `PERIAPSIS_MOD_CORPUS`) and the `facilities` harness with
  `-mods ModuleManager.4.2.3.dll,CustomBarnKit` against a stock run.
- Adds two career-side tests (`FacilityLevelSourceTests`): a host's costs set an upgrade's charge and a building's level count and leave other buildings
  alone; an empty set leaves the install figures and counts unchanged.
- Corrects the CustomBarnKit row and regenerates doc 43.

## Open (not done here)

The mod's limits (VAB part count, pad mass and size, crew, contracts), answered by its career-variables subclass, are not read by the career.
