# 700 Harness exit code and teardown

## Problem
A harness scenario that passed still ended with a non-zero process code: `-harness tracking` exited 5 (an access violation, 0xC0000005) after "passed", and
every scenario printed the engine's "RIDs leaked" / "shaders never freed" lines. The intended code was already in place (0 passed, 1 failed, 2 and 3 setup errors).

## Cause
- The crash: `MusicPlayer` loads a clip on a worker that makes an `AudioStreamWav`; the scenario quit while one was loading, and the engine object was made during teardown.
- The leaks: engine objects held outside the tree that nothing freed at exit: part templates (`VesselNodes`, `EditorPartModels`), the terrain chunk scheduler's nodes,
  empty crew-panel slots removed from the grid but never freed, and statics holding shaders, materials, meshes and textures. The rendering server is destroyed right after the tree, before any managed shutdown.

## Change
`MusicPlayer._ExitTree` stops and joins its loads; `VesselNodes.FreeTemplates` and `EditorPartModels.FreeTemplates` (from `Boot` and `VesselEditor` `_ExitTree`); `BodyNodes.Shutdown` frees the terrains;
`CrewPanel.ShowPage` frees the slots it removes; `ShutdownRelease` (from `BootFlow._ExitTree`) releases the statics, frees the root's children and collects.

## Outcome
`tracking` exit 5 to 0 with no leak lines; `launch` exit 0 with 1045 leaked objects to none; `map` and `editor-fixes` exit 1 on their own failing checks, `editor-fixes` leaks 1461 meshes to 1.
