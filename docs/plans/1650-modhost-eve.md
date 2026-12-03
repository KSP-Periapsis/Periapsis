# 1650: modhost slice 35, the visual enhancements mod (cloud layers and night lights read natively, drawn by the Godot head)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1650-modhost-eve`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1650-modhost-eve-task.md`. **Builds on:** plans 1641 and 1645 (a mod's configs read natively, drawn by our
renderer). Runs beside plan 1648 (the aerodynamics mod); no shared area except the compatibility notes, where 1648's two placeholder rows for these
folders were replaced by this plan's.

## Goal
1. Census of the visual enhancements mod's DLLs (Environmental Visual Enhancements Redux 1.11.7.2, folder `EnvironmentalVisualEnhancements`) and the choice
   of approach, recorded.
2. Clouds on the home body in flight and in the map, from orbit and from below, and night lights on its night side.
3. The other stock bodies its stock config pack (`BoulderCo`, EVE-1.2.2-1) covers.
4. A reader that stays generic (a planet pack's bodies get clouds when a config names them).

## Provenance
The mod's and the config pack's own files (config nodes read as text, textures read as DDS/PNG), the census of the mod's DLL metadata (member references, as
plan 1620). No DLL was run or decompiled; no original or engine-vendor assembly was opened.

## Decision: read the configs natively (option b) [C: measured]
- **Running the DLLs (a) does not draw anything we can show.** The census of its 11 DLLs: every type loads (124 of 124), 426 of 519 methods compile,
  1,175 of 1,357 game references are present. The drawing itself is the mod's shaders from its own bundle (`eveshaders.bundle`, compiled for the
  original engine's renderer) on command buffers and projectors (`CommandBuffer` 13 missing members, `Projector` 10, `Material` 10, the terrain sphere
  `PQS` 14); a stand-in cannot run those shaders in Godot, so a loaded DLL would compute materials no one draws.
- **Reading the nodes (b) needs nothing from the DLLs.** `EVE_CLOUDS { OBJECT { name, body, altitude, speed, settings { _Color, _MainTex } } }`,
  `EVE_CITY_LIGHTS { OBJECT { body, cityLightsMaterial { _CityOverlayTex } } }` and `EVE_TEXTURE_CONFIG { OBJECT { name, type, tex.. } }` hold every number
  a 2D layer needs. Our config database applies the patch statements (none in this pack).
- (b) is chosen. The reader is a mod support project, `mods/EVE/Sim` (`EveOverlays`, ADR-019), behind one core hook, `IBodyOverlaySource`/`BodyOverlays`
  (`data/Scene`, found in the mod assemblies like `IBodySystemSource`); the core never names the mod. `BodyElevationCatalog.Load` starts the read on a
  worker (`BodyOverlays.StartForInstall`); the heads ask `BodyOverlays.TryGet` until it is ready.
- The config window and the mod's own addons are not run [H: cheap to try later through the native loader; nothing in it would change what is drawn].

## Design
- **Images.** Every texture is baked to the body colour map's layout (`EquirectMap`, row 0 south), 2048 x 1024 RGBA: RGB the cloud colour, A the
  coverage. 2D textures (`_MainTex = path`, DDS DXT1/DXT5 or PNG) keep their colour, coverage = alpha; the original's DDS files are taken as stored bottom
  row first [P]. Cube maps (`AlphaCubeMap`, `TEX_CUBE_6`) are masks: white, coverage = the `alphaMask` channel (`ALPHAMAP_R/G/B`, default A). A plain
  `CubeMap` with no alpha (the home body's) takes the brightest of R, G, B as coverage [H].
- **Cube orientation [C].** Faces in the engine's cube convention (+X, -X, +Y, -Y, +Z, -Z, rows top first), Y the pole; the direction for longitude
  `lon` is at angle `-lon + 270 degrees`. Measured: of 16 candidates (4 quarter turns, 2 senses, rows flipped or not) the night-light mask's lit
  texels (alpha > 32, 742 of 64,800 samples) lie over the home body's land (elevation > 0) for **0.840** with this one; the runner-up gives 0.627 and the
  land share of the whole body is 0.548 (`EveOverlayTests.City_lights_orientation_is_measured`). Lights over the coast and inland in the night PNG agree.
- **Two-half maps (`TEX_CUBE_2`) [H, refuted as side by side].** Laid side by side (N west, P east). The seam step is **57.3** grey levels against 12.2
  between neighbouring columns inside a half, the same for all 32 orders and mirrorings (`Two_half_layout_is_measured`): the halves are not two halves of
  one equirectangular map. Left as read; the home body's clouds show one seam (visible in the tracking-station PNG). Its true layout is open.
- **Speed [H].** `speed`'s Y component is taken as the eastward drift in m/s on the shell's equator; the head turns the shell at speed / shell radius.
- **Drawing (`godot/Scripts/BodyOverlayNodes.cs`).** One sphere shell per cloud layer at datum radius + `altitude`, both faces drawn (seen from below),
  blended by coverage x `_Color` alpha, lit by the scene's sun light through the shell's outward normal with no ambient (dark on the night side, like the
  ground). The night lights are one additive shell at 1.001 x radius, the mask in a warm colour, shown where the scene's sun is below the local horizon
  and faded out within 30 to 75 km of the camera (it floats above the ground). Flight (`BodyNodes`) and map (`MapView`, in body radii, map layer, the
  map's sun) both attach them once the overlays are ready. No detail texture, volumetric particles, cloud shadows or performance work (owner priority).

## Outcome (2026-11-14)
- **Config pack, corpus (`EveOverlayTests`) [C].** 9 of 9 cloud layers on 5 bodies (home 1 at 4,000 m, the purple planet 5 at 4 to 12 km, the large moon-system
  planet 1, its ocean moon 1, the red planet 1), 0 warnings; night lights on 1 body; every layer has coverage (home layer 660,066 of 2,097,152 texels
  above 25 %, red planet 182,810, the purple planet's layers 1,996,581 each). Read in about 5 s on a worker (9 s in the head, the textures are 6 PNGs of 2048 square
  per cube).
- **Harness (copy `C:/tmp/modcorpus-copy-eve`: the install plus `EnvironmentalVisualEnhancements`, `BoulderCo`, ModuleManager).** `atmosphere` at sun
  elevation 70 and -40, `map` and `tracking`. The head logs `body overlays: 9 cloud layers on 5 bodies, lights on 1`. Pictures: the home body from 2.2
  radii by day (clouds lit on the day side, lights on the night half), at night (lights on the night half, clouds dark), from the pad looking up (the
  layer seen from below), the map by day and night, the tracking station (clouds and the seam). `tracking` exits 1 on its pad-click wait, which fails
  the same way without the mod (backlog note of plan 1641).
- **Census, 11 DLLs [C].** Types 124 of 124, methods 426 of 519, game references 1,175 of 1,357 (per DLL in `modhost/README.md`'s note and below);
  unchanged by this slice (no stand-in added).

| DLL | types | methods | game refs |
|---|---|---|---|
| Atmosphere | 26/26 | 120/152 | 258/314 |
| CelestialShadows | 6/6 | 23/29 | 93/111 |
| CityLights | 6/6 | 25/27 | 79/81 |
| EVEManager | 9/9 | 26/28 | 142/147 |
| PartFX | 0/0 | 0/0 | 0/0 |
| PQSManager | 3/3 | 15/18 | 57/61 |
| ShaderLoader | 1/1 | 4/4 | 27/27 |
| Terrain | 7/7 | 19/28 | 87/114 |
| TextureConfig | 3/3 | 11/12 | 27/32 |
| Utils | 60/60 | 173/211 | 391/456 |
| _BuildManager | 3/3 | 10/10 | 14/14 |

- **Docs.** `docs/43` regenerated (47 folders: Works 11, Works with gaps 17, Broken 0, Not loaded 19, after plan 1649); the two folders are "Works with gaps".
- **Tests.** Quick tier: ModHost **36 of 36**, Sim **6,076 of 6,076**, Data **1,326 of 1,329** (the 3 are the patch oracle against the copy's
  rewritten cache, not this plan's: backlog `patch-oracle-corpus-cache.md`). Targeted 11 of 11. Builds `--no-incremental`: 0 warnings, 0 errors.

## Not done (next slice)
- The two-half map's true layout (the home body's seam).
- Detail and noise textures, volumetric layers, cloud shadows, the shadow layer (`shadows.cfg`), the terrain and PQS overlays (`pqs.cfg`), the windowed
  interior config; the mod's config window.
- Pictures of the other four bodies' layers were not taken (their shells attach in the same code; the corpus test reads them).
