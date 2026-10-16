# 310 task — Godot saves and tier gaps

Read `docs/plans/310-saves-tier-gaps.md`, `AGENTS.md` (the harness rule: temp roots for every run), `docs/plans/godot/parity-audit.md` section 4. Branch `310-saves-tier-gaps`.

## Blocks

1. **Shared rules** in `sim/`: `AutosavePolicy`, `FlightSaveService`, `RevertRule`, `GameFolder.ReadFacilityTier` / `FindGameByName` / `DeleteGameByName`. Tests `SavesTierGaps310Tests` (cadence at 300 s and 600 s, quicksave into sandbox and into an active game only, autosave skip rules, revert site table, tier clamp 0 to 1 and 9 to 3, name lookup, delete by name touches one folder).
2. **Unity calls them**, behaviour unchanged. Offline compile (AGENTS.md recipe, plugins built from this worktree into a temp dir, C# 9): no errors. Unity not run.
3. **Godot interval autosave**: `QuickSave.Tick`, `Boot` calls it after each stepped flight frame with the real frame time. Harness `quicksave -quicksave-autosave 1` (`-saves` required; `-autosave-interval N` shortens it for development).
4. **Godot facility tier**: `Boot.FacilityTier` from the active game. Harness `hub -hub-tier N` writes the tier into the temp game before the space centre is built.
5. **Godot start menu**: delete button per game, confirm page, overwrite confirm. Harness `boot` seeds three games.
6. **Finish**: `dotnet test Periapsis.sln` (two `Passed!` lines), Godot build, regression scenarios, docs, backlog stubs removed.

## Report

Filled in the final report of the session (numbers per item).
