# Task 2161: no toolbar-button fallback in the main menu

Plan: `2161-kopernicus-toolbar-destroy.md`.

1. `NativeModuleProvider.GiveLauncherFallback`: return when `ApplicationLauncher.Instance` is null.
2. Tests: `LauncherFallbackTests` (menu stays null; space centre gets the unlisted button).
3. Harness: `pad-idle` and `hub` on the modded install, count the `ToolbarButton` exception before and after.
4. Quick tier, targeted tests with `PERIAPSIS_MOD_CORPUS`, godot build `--no-incremental` with 0 warnings.
5. Delete the known-bugs entry.
