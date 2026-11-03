# Plan 1452: mod support leftovers

**Branch:** `1452-mod-support-leftovers`. **Task doc:** `1452-mod-support-leftovers-task.md`. **Builds on:** plans 1387, 1440 to 1450 (the mod support queue).
**Provenance:** **[P]**. `ModuleAdvancedColorChanger` rule from the mod's published source read as text in plan 1447 (`ModuleAdvancedColorChanger.cs`); `ModuleSCANresourceScanner` keys from the SCANsat patch file of the modded test copy (same keys as the `SCANsat` module, plan 1402). No DLL was opened.

## 1. Glow and colour

- **`ModuleAdvancedColorChanger`** (`AdvancedColorChangerBehaviour`): a module on `_EmissiveColor` in the `Light` group is written as the stock `ModuleColorChanger` beside it (same keys, same curves), so the cabin light switch, its action and its colour work as for stock cabins. **[H]**: `includedTransformList` is not read (the stock changer colours every emissive surface of the part). Another property or group has no stock equivalent and stays inert.
- **Per-nozzle RCS glow**: `RcsEmissiveDefinition` now gives one driver per nozzle (`ModuleScalarIds.RcsNozzle(n)`, cap `RcsNozzleCap` 8; the shipped blocks have 1 to 4). The session writes each nozzle's duty (`RcsThruster.NozzleIndex`, the index in the model's nozzle order, the order of `RcsEntry.Directions`); the head colours only the meshes under the n-th leaf below the objects named by `thrusterTransformName` (`ColourDriver.NodeIndex`). Channels with no such leaf stay unmatched. The part-wide scalar is still written.

## 2. The remaining unsupported modules (modded copy `ksp-nf`, 928 parts)

| Module | Parts | Decision |
|---|---|---|
| `ModuleSCANresourceScanner` | 2 (`OrbitalScanner`, `SurveyScanner`) | **Done**: registered as a scanner (same rule and keys as `SCANsat`). |
| `ModuleAdvancedColorChanger` | 1 | **Done** (section 1). |
| `FissionReactor`, `FissionGenerator`, `ModuleCoreHeatNoCatchup`, `ModuleUpdateOverride`, `RadioactiveStorageContainer` (10 parts: `reactor-*` 6, `nuclearfuel-*` 3, `nuclear-recycler-25`) | 10 | Not done: all are NF Electrical **legacy** parts (`Legacy/`, `category = none`, tech `experimentalElectrics`), hidden in the original too; the SystemHeat reactors of plan 1440 replace them. |
| `ModuleMultiJettison` | 8 (`nfe-reactor-*`) | Not done: cosmetic (20 kg of aeroshell panels thrown off on staging); needs a fairing-debris spawn the engine has no generic form of. |
| `AnimatedIntake` | 1 (`nfa-intake-largeshock`) | Not done: a close animation of the intake door; the intake itself works. |
| `WBIPropSpinner` | 5 | Not done: spins rotor transforms with the throttle and swaps a blurred rotor; cosmetic, needs a node-spin driver the heads do not have. |
| `WBIHoverController` | 5 (lift fans, VTOL) | Not done: a vertical-speed hold assist with its own key bindings and window; a whole control feature. The fans themselves thrust. |
| `WBILightController`, `WBIMagnetController`, `WBIRotationController`, `WBIServoManager`, `WBITranslationController` | 1 to 2 each (`wbiSampleArm`, `wbiSampleCrane`) | Not done: the mod's two sample parts (a robot arm and a crane) with their own servo plugin; plan 469's servos cover a different module family. |
| `SCANresourceDisplay` | 5 | Not done: switches a resource overlay on the part's own display window; the resource layers are already on the scan maps and the Overlays tool (plans 1404, 1414). |

## 3. Per-game hidden parts

`<game>/hidden-parts.txt` (`HiddenPartList`, `GameFolder.ReadHiddenParts/WriteHiddenParts`), beside `mods.txt`. The editor's grid (`CataloguePanel.HiddenParts`) leaves those parts out; a right click on a tile hides it or shows it again (`HideRequested`, the editor writes through the hub); "Show hidden parts" lists them dimmed. A craft that has the part still loads. Another game is not touched. docs/42 section 2.1.

## 4. A real restart

`GameRelauncher.Start` found a gap a recorded line could not: Godot's command line holds only the user arguments, so a run from the editor binary lost its project (`--path`) and came up as the project manager. It now adds `--path` (and a silent audio driver) when the process is the editor binary; an exported game is unchanged. The `modlist` harness with `PERIAPSIS_REAL_RESTART=1` really starts the process at the "Restart with this game's mods" step; the new process (marked by `PERIAPSIS_RESTART_CHILD`) writes `harness-modlist-child.json` (loaded mods, part count in its database, the game named by `-open-game` and whether the start menu was asked to open it, the background-window report) and the parent checks it.

## 5. Outcome

- **Census** (modded copy, `ModuleStateVisualsTests` install-tier test): **33 of 928 parts** still carry an unsupported module, **15 module names** (plan 1447 measured 64 of 928 and 20 names before this plan and the mod-list work of 1449; the table in section 2 lists what remains, the count was not re-derived module by module).
- **Per-nozzle glow** (`rcs` harness, quad block `rcsblock-mpdt-quad-01`, orbit): 4 nozzle channels matched a model nozzle, at most 2 lit at once, position up to 0.92; 78 firing frames, set mismatch 0, direction mismatch 0.
- **Hidden parts** (`editor-catalogue` harness, passed): hiding `adapterSize2-Mk2` took the FuelTank grid from 71 to 70 tiles, a real right-click event wrote `hidden-parts.txt`, unhiding restored 71 and removed the file.
- **Real restart** (`modlist` harness, `PERIAPSIS_REAL_RESTART=1`, `--max-fps 30 --audio-driver Dummy`, temp saves and settings; passed): the restarted process loaded exactly `ModAlpha` (5 parts in its database: 2 stock + 3), was told to open `wants-a-gone-mod` and asked the start menu to, ran in background mode `hidden` (window at -20000,-20000, no-focus flag, 0 foreground samples, 0 topmost samples) and both processes exited. The first two attempts, before the relauncher carried the whole command line, started the Godot project manager (a visible window) because `OS.GetCmdlineArgs` holds only the user arguments; `GameRelauncher.CurrentArguments` now uses the process's full command line and `ModSetTests` checks that a scripted run's engine and user arguments survive. The child reports before the game is entered (a hollow test install cannot start a game).
- Tests: quick tier 1178 (Data) + 5422 (Sim) passed, 0 failed; targeted `ModSetTests` 10, `GameFolderTests`, `ModuleStateVisualsTests`, `ModdingSurfaceDocTests` 27 passed; build 0 warnings (solution and `godot/`).
