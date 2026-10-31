# 810: the kept editor reads the active game's folders when it uses them

**Status:** done (small fix, owner pre-approved, 2026-10-31).

## Problem

`Boot.Hub.OpenEditor` built the vessel editor once per building and kept it, but its Ships, editor-autosave and persistent-save lambdas closed over the game slug read at build time (plan 809 had fixed only the
subassemblies one). Whenever the active game changed under a kept editor, craft save/load and the autosave would use the first game's folders.

## Fix

Every per-game lambda handed to the editor (`ShipsVab/ShipsSph`, `EditorPath`, `ReadSavePointSfs`, `SubassembliesPath`) reads `ActiveGameSlug` and `GameFolderOrOpen()` when it is called. The other slug uses in
`Boot*.cs` and `Boot.Hub.cs` are locals read at the call (not captured by a kept object), so nothing else changed. `VesselEditor.GamePathsNow` exposes the three folders for checks.

Also the real cause of the dimmed button: `CataloguePanel.Rebuild` dimmed every icon whose category had no unlocked parts in a game that gates parts, and the Subassemblies category never has parts, so it was
dimmed (0.4) in every career game whatever the library held. `Rebuild` now ends that loop with `UpdateSubassembliesButton`.

## Check

`-harness editor-subassembly` also starts with an empty folder (button at half strength, another category open), saves one through the window, and checks the button is at full strength and the file listed with no re-entry.

`-harness editor-subassembly` checks that the editor's ships, autosave and subassembly folders equal the active game's. Limit: the harness has one game, so a real A-to-B switch is not driven; the
at-use read is by construction.
