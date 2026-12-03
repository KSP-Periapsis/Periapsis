# 1625 task: modhost slice 13

Plan: `1625-modhost-slice13.md`. Branch `1625-modhost-slice13` from `origin/experimental-native-modssupport`.

## Steps
- [x] Texture pixels: `BundleFile.Resources`/`StreamBytes`, `Runtime/BundleTextures.cs`, `BundlePrefabs.TextureOf`; `Texture2D.PeriapsisVersion`/`PeriapsisRgbaTopDown`/
      `PeriapsisLoadRgba`; `GuiElement.TextureObject`; sim `ExternalTextures`; `NativeModuleProvider.PublishedTexture`; Godot `ExternalGuiLayer.ProvidedTexture`.
- [x] LZMA bundle blocks: `Runtime/Lzma.cs`.
- [x] Game state: `IExternalModuleProvider.SupplyGameState`, `Boot.SupplyModGameState` (scene start, leave, map toggle).
- [x] Whole vessels and vessel-module saves: `WantsWholeVessels`, `SaveVesselState`/`LoadVesselState`, `ExternalModules.VesselStateKey`,
      `ExternalUnloadedVessel.SavedVesselState`, session changes, `MirrorBareParts`, `VesselModule.PeriapsisLoad/Save`, `ProtoPartResourceSnapshot`.
- [x] Census items: `UnityEngine.ImageConversionModule` (new stand-in assembly: solution, loader map, runtime and Godot references), `Internal.cs`,
      `TextMeshPro.cs`, `IPeriapsisLabel`, core and game members (plan Design).
- [x] Window on screen: viewport-sized `ExternalScreen.Size`, `ExternalGuiLayer.KeptOnScreen`; harness checks images and placement.
- [x] Tests: `BundleTextureDecodeTests` (3, quick), `BundleTextureCorpusTests` (2), `StandInImageAndTextTests` (3, quick), `VesselModuleTests` (+2).
- [x] Census before/after; plan Outcome; `modhost/README.md`; `docs/00-project-plan.md`.
- [ ] `EditorLogic.ship`, tracking station / main menu hooks (next slice).

## Runs
| Run | Result |
|---|---|
| Census, 27 corpus DLLs | game refs 7,343 to **7,847 of 10,397**; types 3,220 to **3,275 of 3,348**; methods 17,466 of 19,988 to **18,364 of 20,778**; missing 2,383 to 2,146 |
| Mod bundle textures (`Every_mod_bundle_texture_is_counted_by_format`) | bundles read **6 of 6** (2 before LZMA); textures **49 of 49** with data decoded (RGBA32 6/6, DXT1 2/2, DXT5 41/41), 36 empty placeholders apart |
| Modhost tests with the corpus | **61 of 61** before the LZMA/placeholder change; after it the bundle tests (`BundleTexture*`, `ModBundleTests`) rerun and pass |
| Quick tier (`Tier!=Install&Tier!=Slow`, install set) | Data **1,329 of 1,329**, ModHost **23 of 23**, Sim **6,067 of 6,068** (1 skipped), 0 failed |
| Harness `editor-part-mods -mods-scene-toolbar` (Dynamic Battery Storage) | 0 failures; images **14 of 14** with pixels, 2 pictures published; `DBSToolbar` at 1280,636 320x264 inside 1600x900; `editor-mod-window.png` shows the mod's icons |
| Build `Periapsis.sln` and `godot/Periapsis.Godot.csproj`, `--no-incremental` | 0 warnings, 0 errors |

Harness run background, `--audio-driver Dummy --max-fps 30 --resolution 1600x900`, `PERIAPSIS_QUALITY=0`, install `KSP-modtest`, temporary saves and settings
under `C:/tmp/w1625h` (removed afterwards); no owner game was touched. Not verified: the cut-off on the owner's display (a content-scale case the harness at
1600x900 does not reproduce; the window's content still runs below its 264-high rectangle in the picture).
