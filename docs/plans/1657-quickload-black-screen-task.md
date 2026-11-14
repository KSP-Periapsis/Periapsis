# Plan 1657 task: quickload fail-safe

- [x] `-harness quickload` (`godot/Scripts/Harness/Boot/QuickloadCheck.cs`): load a game's save point, F9, Escape; `-load-point`, `-before-f9 map`; registered in `BootFlow`.
- [x] Reproduce against a temp copy of the owner's game: three runs, no exception (plan, Reproduction).
- [x] `LoadingScreen.Drive` failure handler; `Boot._Ready` catch; `Boot.FailLoad`, `LoadError`, `LoadFailed`.
- [x] `BootFlow.RecoverFromFailedLoad`: the game's persistent save at the space centre, else the start menu; `BootRequest.Fallback`, `LoadError`; toast with `#PERI_boot_load_failed_title` (seven languages).
- [x] `PERIAPSIS_LOAD_FAULT=1` run: space centre, `loadFailures` 1, Escape opens the pause menu.
- [x] Quick tier, builds with 0 warnings.
