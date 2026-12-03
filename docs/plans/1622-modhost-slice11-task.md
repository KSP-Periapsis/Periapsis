# 1622 task: modhost slice 11

Plan: `1622-modhost-slice11.md`. Branch `1622-modhost-slice11` from `origin/experimental-native-modssupport`.

## Steps
- [x] Bundle reader: `modhost/Runtime/BundleFile.cs` (UnityFS, LZ4, type trees, generic decode, shared strings checked); `BundlePrefabs.cs` (asset objects,
      components, hierarchy, serialized fields); `AssetBundle.PeriapsisReader`.
- [x] Core module: asset objects, wake after a complete copy, sleep on inactive objects, `OnEnable`, `FindObjectOfType(s)`, `ProfilerMarker`, `Screen.PeriapsisSize`.
- [x] Game stand-ins (`GameUi.cs`, `XKCDColors.cs`, events, world members) until Dynamic Battery Storage and SystemHeat open with 0 exceptions; `GameEvents`
      cleared per world.
- [x] Popup dialogs as canvas UI; `CanvasUiRecorder` host canvases and anchor/layout-group layout; windows kept on the head's screen (`ExternalScreen.Size`).
- [x] Flight: `ExternalVesselState.StaticPressureKpa`/`IgnitedParts`; stand-in engines lit with ours; companion stand-ins.
- [x] Tests: `ModBundleTests` (3), `NearFuturePropulsionFlightTests`, `CanvasUiTests` (+2); harness `editor-part-mods -mods-scene-toolbar` presses the
      button and checks the window (`editor-mod-window.png`).
- [x] Census before/after; plan Outcome; `modhost/README.md`; `docs/00-project-plan.md`.

## Runs
| Run | Result |
|---|---|
| Census, 27 corpus DLLs | game refs 6,716 to **7,192 of 10,397**; types 3,212 to 3,220 of 3,348; methods 16,634 of 19,819 to 17,357 of 19,988; missing 2,720 to 2,444 |
| Modhost tests with the corpus (`PERIAPSIS_MOD_CORPUS`) | **42 of 42** (36 before + 6 new) |
| Quick tier (`Tier!=Install&Tier!=Slow`) | three `Passed!` lines: ModHost 10 of 10, Data 1,325 of 1,329 (4 skipped), Sim 6,064 of 6,068 (4 skipped), 0 failed. The screen-size hook and window clamp came after it; rerun of the affected modhost classes with the corpus: 14 of 14 |
| Harness `editor-part-mods -mods-scene-toolbar` (Dynamic Battery Storage) | 0 failures; window `DBSToolbar` (48 elements) drawn at 1280,636 of 1600 x 900 (`editor-mod-window.png`) |
| Harness `science -science-script dmagic` (DMagic + Near Future Electrical) | **24 of 24** checks |
| Build `Periapsis.sln` and `godot/Periapsis.Godot.csproj`, `--no-incremental` | 0 warnings, 0 errors |

All harness runs background, `--audio-driver Dummy --max-fps 30 --resolution 1600x900`, `PERIAPSIS_QUALITY=0`, temporary saves and settings under `C:/tmp/w1622h*`
(removed afterwards); no owner game was touched.
