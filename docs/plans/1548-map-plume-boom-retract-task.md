# Task 1548

- [x] `-harness map-plume` (`MapPlumeCheck`): cut behind the open map, close two frames later; count plume tubes and running engines per frame.
- [x] Measured: 10 of 16 frames behind the map still show a flame; 0 of 68 after the close. The plume-node hypothesis is refuted; no change to the pose path.
- [x] Remaining candidate (the upscaler switch when the map closes) recorded in `known-bugs.md` as blocked.
- [x] Mod's published rule read (`DMModuleScienceAnimate` defaults and retract conditions).
- [x] `periapsisManualToggle` / `actionGUIName` written by `DMagicScienceModuleDefinition`; `AnimateGenericDeploy.IsToggleable` reads the key.
- [x] Tests: key rule (no install) and the boom on the modded copy (install tier, `PERIAPSIS_MOD_CORPUS`).
- [x] Quick tier (two `Passed!` lines), targeted tests, `godot/` build with 0 warnings.
