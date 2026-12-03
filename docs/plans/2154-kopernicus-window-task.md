# Task 2154: Kopernicus window, PQS wrapper exceptions, ShadowMan double Awake

Plan: `2154-kopernicus-window.md`.

1. Add `PQS.relativeTargetPosition` and `PQS.target` to the native host's `PQS` stand-in (`KopernicusBodyMembers.cs`).
2. End the scene before when the staged load's menu addons are alive (`NativeModuleProvider.EnterScene`).
3. Tests: `KopernicusStandInTests` (PQS fields), `ModScenesTests` (first scene ends the menu's every-scene addon; `TestEverySceneAddon` fixture).
4. Harness: pad-idle and hub on the modded install with the standard list; count `relativeTargetPosition`, `ShadowMan instance`, `Templates`/`TypeInitialization` lines before and after.
5. Quick tier, the Kopernicus and planet-pack tests with `PERIAPSIS_MOD_CORPUS`, godot build with 0 new warnings.
6. Delete the two fixed known-bugs entries; update the Kopernicus row in `sim/Docs/ModCompatibilityNotes.cs` and regenerate `docs/43-mod-compatibility.md`.
