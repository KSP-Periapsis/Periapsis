# 1641: modhost slice 27, planet packs (the outer planets pack's bodies in the catalogue; flight integrator, bundle and layout stand-ins)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1641-modhost-planets`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1641-modhost-planets-task.md`. **Builds on:** plan 1638 (layer design, per-DLL table).
Runs beside plans 1639 (career supply, IVA screens) and 1640 (every scene, absent models, persistence); this slice touches neither area.

## Goal
1. Census of the newly added DLLs (the body-config mod `Kopernicus`, the flight-integrator mod `ModularFlightIntegrator`, the texture loader
   `KSPTextureLoader`, the facility-level mod `CustomBarnKit`) before and after; close the gaps that stop them loading and binding.
2. Choose how a planet pack's bodies reach Periapsis (run the body-config DLL and harvest its bodies, or read its config nodes natively) on evidence.
3. The outer planets pack (`GameData/OPM`): its bodies exist with orbits, physical data and atmosphere, are in the tracking station and map, and are
   checked against the pack's config values; a map picture of the outer planets.
4. The facility-level mod and the tech-tree mod: do they load, and does our career read them.

## Provenance
The mods' own config files (the system node and the pack's body configs, read as text), the census of the mods' DLL metadata (member references, as
plan 1620), the engine vendor's public script reference for the stand-in members. No original or engine-vendor assembly was opened; no decompiled
source was read; the body-config DLL was not run.

## Decision: read the system node natively (option b) [C: measured]
- **Running the DLL (a) needs most of the original's terrain and body classes.** The census before this slice: `Kopernicus.dll` loads 476 of 615
  types, compiles 6,805 of 7,943 methods and finds **1,339 of 3,005** of its references into the game's assemblies; the 1,666 missing are, by count,
  the terrain sphere and its ~60 modifier classes, the scaled-space and atmosphere-from-ground classes, the body's own fields and the map-object
  machinery. `Kopernicus.BurstPQS.dll` loads 9 of 43 types. Harvesting what it builds also needs our stand-in `CelestialBody`/`Orbit` to be the
  objects our catalogue is made from, which they are not (the stand-in world mirrors our bodies, plan 1612).
- **Reading the nodes (b) needs nothing from the DLL.** The base system file (`Kopernicus/Config/System.cfg`) is a `Kopernicus` node with one
  `Body` per stock body (each its own `Template`), and a pack's files are patch statements on it (`@Kopernicus:FOR[OPM] { Body {...} }`,
  `%Body[Eeloo] {...}`). Our config database already applies them (plan 660): the patched node holds 32 bodies, 15 new, with 0 warnings
  (`PlanetPackTests`). Every number the catalogue needs is a key there: `Properties` (radius, `geeASL`/`gravParameter`/`mass`, `rotationPeriod`,
  `tidallyLocked`, `sphereOfInfluence`, `timewarpAltitudeLimits`), `Orbit` (`referenceBody` and the six elements with `epoch`), `Atmosphere`
  (`altitude`, `staticPressureASL`, the pressure and temperature curves, molar mass, adiabatic index), and the `Template`'s stock body for what a
  config leaves out.
- (b) is chosen. The reader is a mod support project, `mods/Kopernicus/Sim` (`KopernicusBodies`, ADR-019), behind one core hook,
  `IBodySystemSource`/`BodySystemSources` (`data/Scene`, found in the mod assemblies like `FeedModels`); the core never names the mod.
  `BootstrapData.ReadBodies` runs the installed sources over the stock `BODY` text after the config database is read.

## Design
- **Rules [P: the keys and their meaning are the pack configs' and the body-config mod's documented conventions; not checked against the mod's code].**
  A body starts from its stock `BODY` node, or its `Template`'s for a new body (next free id, 18 to 32 here), and takes the config's values.
  Gravity: `gravParameter`, else `mass` x G, else `geeASL` x 9.80665 x radius squared; a new radius with no gravity key keeps the template's surface
  gravity. A tidally locked body turns once per orbit. A sphere of influence the config does not give is `a (mu / mu_parent)^0.4` (the rule the
  stock values follow) when the body, its orbit, its mass or its parent's mass changed. `referenceBody` takes a name or an `identifier`
  (`Squad/Sun`). Normalised pressure or temperature curves are scaled by the sea-level value and the top; `Atmosphere { enabled = false }` and
  `Template { removeAtmosphere = true }` remove the template's air. A stock body the system node leaves out is kept, with a warning [H: the mod
  would drop it; kept so a patch our engine got wrong cannot remove the home body].
- **Map colour.** A body with no colour map of its own is drawn in the pack's orbit colour (`Orbit.color`: `r,g,b,a`, 0 to 255 values,
  `RGBA(...)` or `#rrggbb`), carried as `BODY mapColour` to `BodyRecord.MapColour`, `RenderBodySnapshot.MapColour` and the Godot globe's material;
  the stock bodies have none and are unchanged.
- **Terrain [C: not read].** A new body has no height map (its PQS modifiers and the pack's textures are in a bundle the texture loader serves), so
  its surface is the sphere at the config radius. A stock body the pack moves keeps its own maps.
- **Stand-ins (goal 1).** `FlightIntegrator`, `VesselPrecalculate`, `VesselModuleManager` (+ `VesselModuleWrapper`) and
  `GameEvents.onVesselPrecalcAssign` (`Stubs/Assembly-CSharp/FlightIntegrator.cs`): every step a no-op [H: our sim integrates aero and heat itself;
  whether to drive a mod's hooked steps is open]. `AsyncOperation` (core module), the asset bundle's asynchronous and in-memory loads
  (`LoadFromFileAsync`, `LoadFromMemory(Async)`, `LoadFromStreamAsync`, `LoadAssetAsync` x3, `Contains`, `AssetBundleCreateRequest`,
  `AssetBundleRequest`; every load finishes before it returns [H]), and the canvas names (`ILayoutElement`, `AspectRatioFitter`,
  `CanvasUpdateRegistry`, `GraphicRaycaster`, `ScrollRect` movement/visibility/spacing and its horizontal bar, `Scrollbar.Direction`).

## Outcome (2026-11-13)
- **Planet pack, corpus (`PlanetPackTests`) [C].** 32 bodies (17 stock + 15 new), 0 warnings; every new body has a map colour (15 of 15).
  Sarnus against `OPM/KopernicusConfigs/OuterPlanets/Sarnus.cfg`: a 125,798,522,368 m, e 0.0534, i 2.02 deg, LAN 184 deg, M0 2.88114666938782 rad,
  radius 5,300,000 m, surface gravity 0.298 g, all equal within 1e-9 relative. The stock outermost dwarf planet orbits Sarnus at 19,105,978 m (the
  pack's `%Orbit`). Tekto: parent Sarnus, atmosphere top 95,000 m; air at 0 m 124,629.75 Pa (config 124.62975 kPa) and 93.7 K (config curve key
  93.7), at 20 km 9,970.89 Pa (config key 9.97089 kPa). Tekto's surface is the 280,000 m sphere (no terrain, above).
- **Tracking station and map, harness `tracking` on a copy with the pack** (`C:/tmp/modcorpus-copy-1641`: the install, plus `Kopernicus`, `OPM`,
  `ModularFlightIntegrator`, `KSPTextureLoader`, `CustomBarnKit`, `CommunityTechTree`, `CTTP`): **32 of 32 bodies have a body button**, every body
  button pressed and focused by the scenario's body walk; the new `wholeSystem` step frames the system from above the star
  (`tracking-system-1600x900.png`: the outer orbits drawn, Plock's inclined and eccentric orbit labelled). One check failed, "timed out waiting for
  the flight from the pad click", **and it fails the same way on the stock install** on this branch (run h4), so it is not the pack's (backlog note
  `tracking-pad-click-timeout.md`).
- **Census, 47 DLLs (the corpus now holds 47; the owner added more mods since plan 1638) [C].** Before to after: types 6,829 to **6,832** of 7,060;
  methods 61,070 of 62,992 to **61,232 of 63,134**; game refs 18,204 of 21,005 to **18,325 of 21,017**; distinct missing 2,603 to **2,504**.
  Per DLL (types, methods, game refs):

| DLL | before | after | runs |
|---|---|---|---|
| ModularFlightIntegrator | 10/12, 2/5, 53/119 | **12/12, 136/136, 120/120** | loads whole; its subclasses bind, steps are no-ops |
| Kopernicus | 476/615, 6,805/7,943, 1,339/3,005 | 476/615, 6,811/7,943, 1,350/3,007 | not run (option b); its system node is read natively |
| Kopernicus.BurstPQS | 9/43, 11/17, 59/72 | unchanged | not run |
| Kopernicus.Parser | 49/49, 115/117, 68/72 | unchanged | not run |
| KSPTextureLoader | 458/506, 1,303/1,495, 408/632 | 459/506, 1,324/1,506, 442/639 | not run (the pack's textures are not read) |
| KSPTextureLoader.Burst | 186/188, 12,927/12,938, 28/57 | unchanged | not run |
| CustomBarnKit | 5/5, 35/60, 122/202 | unchanged | not run (below) |
| ClickThroughBlocker | 25/25, 139/152, 221/245 | 25/25, 139/152, 222/245 | not this slice's |

  The stand-in assemblies `UnityEngine.UI` 563 of 580 to **584 of 584** and `UnityEngine.AssetBundleModule` 37 of 58 to **63 of 63** (both whole
  again, which `ModLoadCensusTests` holds); `Assembly-CSharp` 11,297 of 13,489 to 11,366 of 13,491.
- **Facility levels and tech tree (goal 4).** `CommunityTechTree` is config only (patch statements on `TechTree`) and already reaches our career's
  tree (plan 1392: 145 nodes, 0 unresolved; `ModTechTreeTests`). **`CTTP` is not a tech tree**: it is the community terrain texture pack (textures
  for body-config terrains), unused while terrain is not read. **CustomBarnKit is not read [C].** Its `default.cfg` (`CUSTOMBARNKIT`, per building:
  `levels`, `upgrades`, `upgradesVisual`, and per-level limits such as `partCountLimit`, `craftMassLimit`, `craftSizeLimit`) feeds its DLL, which
  replaces the game's `GameVariables`; our career has 3 fixed levels (`FacilityBuildings.MaxLevel`), the install's prices and plan 423's limits table
  (`FacilityLimitsTable`). What is missing for it to work: a level count per building, prices and limits from the `CUSTOMBARNKIT` node into
  `FacilityLevels`/`FacilityLimitsTable`. Not done here because `GameVariables` and the career are plan 1639's area; its DLL's 25 uncompiled methods
  are all `GameVariables` overloads, `DoubleCurve`, `AdvancedParams`, `ProtoUpgradeable`, `UpgradeableFacility` and `CommNetNetwork`.
- **Tests.** `PlanetPackTests` 4 of 4 (3 fixture, 1 corpus); modhost census 2 of 2 with the corpus. Quick tier: ModHost **35 of 35**, Data **1,329 of 1,329**, Sim **6,070 of 6,071**
  (1 skipped). Builds `--no-incremental`: sln and Godot **0 warnings, 0 errors**.

## Not done (next slice)
- Terrain of the new bodies (the PQS modifier list, `VertexHeightMap` maps from the pack's bundle `opm_textures.unity3d` through the texture loader's
  config), scaled-space textures, rings, biomes and science values of the new bodies (`ScienceValues` per body; a new body has none in our science
  definitions), the pack's localised display names (`#LOC_OPM_*`, the body name is shown).
- A flight to an outer body (SOI change, landing on a sphere) is not exercised.
- CustomBarnKit into the career (above), after plan 1639.
- Asteroid and comet spawning on the pack's bodies (`OPM_KopernicusAsteroids.cfg` is the mod's own generator config) is not read.
