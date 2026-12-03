# Plan 1730: planet packs and visual overlays through the native host

**Status:** implemented on branch `1730-planet-packs-native`, squash-merge pending. **Follows:** plan 1728 (the hand-written ports under `mods/` were deleted; their lost behaviour is listed in its "Native host coverage" table), plan 1641 (the Kopernicus body reader), plans 1645 to 1646 (its surfaces, science and asteroid fields), plan 1650 (the EVE overlays), and the native layer of plans 1610 to 1696 (ADR-020). **Owner request, 2026-11-16:** restore the planet packs and the EVE overlays through the native host only, with no per-mod code back in the core.

## Problem

Plan 1728 deleted the hand-written readers. In the default build and on the native branch alike, the outer planets pack (OPM), the other Kopernicus body configs, the asteroid fields, the terrain terms and EVE's clouds, city lights and night maps are gone. The core still has the two hooks they plugged into, `IBodySystemSource` and `IBodyOverlaySource`, but nothing implements them, and the native host never read the system node.

## Options considered

1. **Run Kopernicus.dll's own loaders in the native host.** Its PQS body builders drive the original's terrain and body classes. Plan 1641 measured 1,665 member references the stand-ins lack, and terrain generation needs the engine's mesh and texture surface. Rejected: far larger than this plan, and it would need stand-ins that no other mod uses.
2. **Run Kopernicus.Parser.dll** (the reflection-based config parser) **to read the Body nodes into the original's config classes.** Those classes live in Kopernicus.dll with the same Unity dependencies, so this is option 1 again. Rejected.
3. **The native host implements `IBodySystemSource` and `IBodyOverlaySource` by reading the config nodes the mods' loaders consume**, and registers them with the core when the native layer is on. Chosen. Each reader follows the schema the DLL's loader binds (the `Kopernicus { Body { name, Template, Properties, Orbit, Atmosphere } }` system node; `EVE_CLOUDS`, `EVE_CITY_LIGHTS`, `EVE_TEXTURE_CONFIG` nodes). It runs no mod code, needs no stand-in, and its input is the patched config database that the core already builds (`data/Patch`), so the patch statements of every pack are already applied.

## Decision

- **The readers are back, in the native layer, in their own engine-free project:** `modhost/Bodies/` (`Periapsis.ModHost.Native.Bodies`, references `data/` only). It holds the restored readers unchanged apart from their namespace: `KopernicusBodies` (bodies, orbits, atmospheres, display names, science values), `KopernicusSurfaces` and `KopernicusTerrainTerms` (terrain maps, biomes, rings, the procedural terms), `KopernicusAsteroids` (asteroid spawn groups), `EveOverlays` (cloud layers, city lights, the cube bake and the two-half map) and `PngImage` (the PNG reader EVE's textures need). They are restored from the commit that deleted them (`48752cdd^`), so the logic is the plan 1641 to 1653 logic, unchanged.
- **Why a separate project:** the native runtime references the game's stand-in assemblies, and one of them declares the game's `ConfigNode` in the global namespace. Inside that project the data layer's `ConfigNode` is shadowed (a using alias cannot fix it: CS0576). The readers compile against `data/` alone, as the hand-written ports did.
- **Registration, native only:** `NativeBodySources` (`modhost/Runtime/NativeBodySources.cs`) registers `KopernicusBodies` and `EveOverlays` once, and only when `PERIAPSIS_MODHOST_NATIVE=1` (`NativeModules.Enabled`). It is called from `NativeModuleProvider.InstallIfEnabled` and from the head's boot flow (`godot/Scripts/Boot/BootFlow.cs`) before the menu's body preload, because the body catalogue is read once per install and must see the sources.
- **The one core change is a generic seam, not a mod:** `BodySystemSources.Register` and `BodyOverlays.Register` (`data/Scene/`). `Installed` is the discovered sources (from `Periapsis.Mod.*` assemblies, as before) followed by the registered ones. With nothing registered, `Installed` is what it was, so the default build reads the stock system unchanged. No core file names a mod.
- **Readers keep their own gates:** `KopernicusBodies.Extend` returns null when the database has no `Kopernicus` system node, and the EVE reader does nothing without its nodes. A stock install therefore gets the same catalogue with the layer on.

## Numbers

Measured on the modded copy of the install (`PERIAPSIS_MOD_CORPUS`, the owner's `KSP-modtest`, read only) with the reference install's data (`PERIAPSIS_KSP_INSTALL`). The planet and EVE tests are the restored `PlanetPackTests` and `EveOverlayTests` (the deleted plan 1641 to 1650 tests, run in `modhost/Tests`):

| Run | Result |
|---|---|
| `PlanetPackTests` + `EveOverlayTests` (corpus set) | 22 passed, 0 skipped, 0 failed |
| `dotnet build Periapsis.sln --no-incremental` | 0 warnings, 0 errors |
| `dotnet build godot/Periapsis.Godot.csproj --no-incremental` | 0 warnings, 0 errors |
| quick tier `Periapsis.Data.Tests` | 1301 passed, 0 failed |

Harness: `-harness bodylook` on the pack's moon Thatmo (id 19) with the native layer on: 15 new bodies, 12 with terrain, 15 biome maps, 9 EVE cloud layers on 5 bodies and night lights on Kerbin. The table is in the task doc, "Harness".

## Outcome

Restored through the native host: the planet pack bodies, their surfaces, science and asteroid fields, and EVE's cloud and night-light overlays, with the layer on. The default build is unchanged. Details and numbers: `1730-planet-packs-native-task.md`, "Outcome".

## Not done

- **Kopernicus's terrain generator is not run.** The pack's bodies get the terrain maps and terms the configs name (plan 1645's reader), not the PQS builder's output; a body whose terrain the original builds at run time is drawn as its configs describe it.
- **EVE's volumetric clouds, detail textures, cloud shadows and its config window** are not built (as in plan 1650).
- **Default build:** the planets and overlays are on only with `PERIAPSIS_MODHOST_NATIVE=1`, the same switch as every other native mod support. A default-build player sees the stock system.
- **Mod corpus is read-only, copies are temporary:** the harness ran from a temporary install copy (`C:\tmp\p1730-install`, deleted before the report). No file of the corpus was written.
