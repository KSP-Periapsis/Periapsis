# 1627 task: modhost slice 15

Plan: `1627-modhost-slice15.md`. Branch `1627-modhost-slice15` from `origin/experimental-native-modssupport`.

## Steps
- [x] SCANsat start-up: `ConfigNode.LoadObjectFromConfig`/`CreateConfigFromObject` and `Persistent` (`Stubs/Assembly-CSharp/ConfigObjects.cs`), `UIRadioButton.stateTrue/stateFalse` +
      `ButtonState`, a real `ApplicationLauncher.listItemPrefab`, the toolbar absent in the main menu, the start-up menu addons started with the scene reading as the menu
      (`NativeModuleProvider.EnsureWorld`), the home body set outside a flight (`NativeWorld.MirrorBodies`), FinePrint survey/satellite types and members, resource
      survey types (`Stubs/Assembly-CSharp/Survey.cs`), `UnityEvent`/`UnityAction` with three arguments, editor attributes (`Stubs/UnityEngine.CoreModule/EditorAttributes.cs`),
      `DrivenRectTransformTracker`, `UIBehaviour.IsDestroyed` (virtual) and its other virtuals, `UISkinManager.TMPFont`, `GameVariables.GetOrbitDisplayMode`, small value members.
- [x] SCANsat's space-centre button opens its window (`ModBundleTests.Scansat_window_opens_from_its_toolbar_button`); harness hub check and `hub-scansat-window.png`.
- [x] Census items: `GameDatabase.root`/`ExistsTexture`/`GetTextureInfo`/`ExistsAudioClip`/`GetAudioClip`/`Recompile`, `UrlDir` tree (`UrlFile`, kinds), new stand-in
      assembly `UnityEngine.AudioModule` (`AudioClip`, `AudioSource`, `AudioRolloffMode`), `FXGroup.audio`, `DragCube`/`DragCubeList`/`DragCubeSystem`, `BasePAWGroup` and
      `BaseField.group`/`BaseEvent.group`, getter methods beside fields (`ProtoCrewMember.get_name/get_type`, `Versioning.get_version_major/minor`, `PartResourceDefinition.get_name`).
- [x] Editor tank fills reach `EditorLogic.ship` (`ExternalEditorCraftPart.ResourceFills`).
- [x] Harness: the editor-ship check loads the Kerbal X first.
- [ ] SystemHeat window height (not measured this slice). Main-menu return harness run (not feasible this slice: needs a menu-mode harness).

## Runs
| Run | Result |
|---|---|
| Census, 27 corpus DLLs | game refs 8,211 to **8,533 of 10,397**; types **3,287 of 3,348**; methods **18,975 of 20,893**; missing 1,937 to **1,702** |
| Modhost tests with the corpus (`PERIAPSIS_MOD_CORPUS=KSP-modtest`) | **70 of 70 passed**, 0 failed |
| Quick tier (`Tier!=Install&Tier!=Slow`, install set) | ModHost **27 of 27**, Data **1,329 of 1,329**, Sim **6,067 of 6,068** (1 skipped), 0 failed |
| Harness `editor-part-mods -mods-scene-toolbar` (DBS + SCANsat, Kerbal X loaded) | passed, 0 failures; ship 73 of 73 parts; DBS window lowest control 396 in 401; SCANsat `SCAN_BigMap` 27 elements; station and back |
| Build `Periapsis.sln` and `godot/Periapsis.Godot.csproj`, `--no-incremental` | 0 warnings, 0 errors |

Harness: background, `--audio-driver Dummy --max-fps 30 --resolution 1600x900`, `PERIAPSIS_QUALITY=0`, install `KSP-modtest`, temporary saves and settings under
`C:/tmp/w1627h` (removed afterwards); no owner game touched. Not verified: the main-menu layer in the head; SCANsat's map picture.
