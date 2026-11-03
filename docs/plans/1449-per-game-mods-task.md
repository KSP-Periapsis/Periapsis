# Task 1449: per-game mod lists

Done in one pass (no delegation).

1. `ModSet.cs`, `ModRelaunch.cs`, `ConfigDatabase`/`PatchApplier` filter, `ModFolderReport.ScanMods`, `GameFolder` list, boot log line.
2. Head files listed in the plan; `-harness modlist`.
3. Tests: `ModSetTests` (Data), `GameFolderTests` (Sim).

## Outcome

- Modded copy (NFP, B9, SCANsat and others, 22 mod folders): `-mods ""` boots 516 parts, 753 cfg files, 0 patch statements; all mods 928 parts, 1881 cfg files, 653 statements (harness `editor-missing-parts`).
- Harness `modlist` (temp install under `-out`, temp saves): mods page rows and part counts, New Game restart question (Cancel creates nothing, Restart creates the game with its list and builds the restart
  line), the warning for a game that wants a missing mod, the restart line of a load, the main menu's restart. Passed; nothing was started.
