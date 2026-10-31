# 809: the Subassemblies category button reads the library when it is shown

**Status:** done (small fix, owner pre-approved, 2026-10-31).

## Problem

The owner had a subassembly stored, yet the editor's left category row showed the Subassemblies button dimmed. Plan 751's button had no state of its own (no glyph, so a letter on an idle look), and the
editor's `SubassembliesDirectory` took the game slug when the editor was first built (editors are kept across visits), so after a game change it kept reading the first game's folder.

## Fix

- `CataloguePanel.UpdateSubassembliesButton` reads the library (`SubassemblySource`) on every select, availability refresh and `RefreshSubassemblies`: `SubassembliesEnabled` is true when the game's folder holds at least
  one file; the button is never `Disabled`, drawn at full strength with files and at half strength without. `RefreshSubassemblies` now updates the button also when another category is shown (entering the editor,
  after a save and after a delete already call it).
- `Boot.Hub` gives the editor a `SubassembliesDirectory` that reads `ActiveGameSlug` at use.

## Check

`-harness editor-subassembly` writes a file into the game's Subassemblies folder before the editor opens: the category must be enabled, its button at full strength and the file listed (`seededListed` = 1);
after the file is deleted and the list refreshed the category reads as empty. Run: passed, 0 failures.
