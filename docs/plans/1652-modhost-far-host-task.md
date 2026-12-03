# Plan 1652 task: the replacement-aerodynamics mod in flight, its windows, hosting its model

- [x] Harness flight of the Kerbal X on the mod copy with the mod and the guard, against the same copy without it (`ascent`, `-mods 000_Harmony` for the run without).
- [x] Why its windows were not recorded: the menu's "once" addons started twice (`NativeModuleProvider.EnsureWorld` now uses the menu scene's "once" set and
      lists them as the scene's addons).
- [x] Toolbar buttons survive a scene change when the next scene is in their scene flags and their callbacks outlive the scene (`ApplicationLauncher.EndScene`,
      `AddModApplication` returns the kept button when the mod adds it again).
- [x] Mod localisation keys without `#` (`NativeWorld`'s `GameHooks.Localize`).
- [x] Stand-in members: `Part.modules`, `Part.cachedModules`, `Part.cachedModuleLists`, `PartModuleList.modules` (the community fixes' fast module search).
- [x] Diagnostic: `PERIAPSIS_MODHOST_WATCHDOG=<s>` (`EngineRuntime.Watchdog`).
- [x] Harness `editor-part-mods -mods-aero-windows` (`EditorCheck.AeroWindows.cs`): `editor-aero.png`, `flight-aero.png` (the flight half does not finish, see the plan).
- [x] `FerramAerospaceFromDllTests`: plugin-root copy (the test no longer writes into the corpus); `The_settings_and_editor_windows_open_from_their_buttons`.
- [x] `PatchOracle669Tests`: a cache that patched no node is not an oracle. `ModPatchGuardTests`: what the guarded patches still change on stock parts.
- [ ] Hosting the model (mesh vertices, a driven integrator, a per-part aero hook, comparison, stress): not built; see the plan's Goal 3.

## Verification
See the plan's Outcome.
