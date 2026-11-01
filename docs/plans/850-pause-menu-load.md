# 850 - Pause menu: Load

**Status:** plan, awaiting approval. **Owner request:** 2026-10-31 (was the backlog stub `pause-menu-load`, now removed). No task doc yet: written when the plan is approved.

## Goal

The Esc menu (flight and space-centre hub) gets a **Load** entry. It lists the active game's save points newest first, with time and scene, and loading one goes to the scene it was saved in (plan 788). It asks first when progress would be lost (the original's load dialog). The listing is the start menu's, not a copy. A load puts back the whole career state of that save point, contracts and message log included (plan 814).

## What exists (investigated)

- `GameFolder.ListSavePoints(slug)` already returns every save point of a game newest first (`SavePointEntry`: name, `Meta.WriteTime`, `Meta.UniversalTime`, `Meta.VesselCount`). The kinds are by name: `GameFolder.PersistentName` (**"persistent" is the autosave**: interval, quit, space-centre and the Save entry all write it; there is no separate "autosave" file), `GameFolder.QuicksaveName`, and any other name a "Save as" wrote. So the owner's four kinds are three files; the list shows `persistent` as "Autosave" and `quicksave` as "Quicksave".
- The scene a save returns to is its sidecar's `mode` (`ReadSavePointWorldMode`, `FlightSavePoint.SpaceCentreMode` or flight), already honoured by `Boot` on a resume.
- `StartMenu.SelectGame` builds the save list (`Describe`, thumbnail, button per point) and fires `ResumeRequested(slug, point)`; `BootFlow` answers with `StartFlight(new BootRequest(.., slug, point, null))`. F9 does the same from a flight through `QuickSave.Load` -> `Boot.RequestEnter` -> `EnterRequested` -> `BootFlow.StartFlight`, which tears the flight down and loads. The pause menu's Load reuses `RequestEnter`.
- `Boot.cs` (resume branch) calls `RestoreSavePointCareer` for every point **except** `persistent`, because Continue from the start menu must not rewind a game whose `career.json` moved on after the last autosave (a part bought in the editor, a contract accepted in the hub).

## Design

1. **One listing.** Move the point row (name, `Describe`, thumbnail, button) out of `StartMenu` into a shared `SavePointList` control (`godot/Scripts/Ui/`), built from `(GameFolder, slug)` with a `Chosen(point)` event and a `Label(point)` rule (persistent -> "Autosave", quicksave -> "Quicksave", others as named) plus the scene ("Space Centre" / "Flight") from `ReadSavePointWorldMode`. `StartMenu.SelectGame` becomes a thin caller; its harness-visible members (`ListedSavePoints`, `ListedSavePointPictures`, `Load`) keep working. No second implementation of listing, ordering or `Describe`.
2. **The Load entry.** `PauseMenuActions` gets `Load` (an `Action<string>` taking the point name, null hides the entry: a run with no game, e.g. started from the command line, has no saves). `PauseMenu` gets a Load button after Save as; it replaces the entries with the `SavePointList` and a Back button (same swap as the save prompt). Disabled with a tooltip when the difficulty forbids quickloads (`AllowQuickload`, plan 402) for the quicksave only; the other points are always loadable (the original gates only F9).
3. **Ask when progress would be lost.** `QuickSave` records the UT of the last save it wrote (`LastSavedUt`; unset until one is written). Progress is lost when the session UT is more than a small epsilon (1 s [H]) past it, or nothing was saved yet. Then the menu shows "Load '<label>'? Progress since your last save is lost." with Load and Cancel (the prompt's discard button hidden); otherwise it loads at once. Loading the point that was just written is never asked (nothing lost, and it is the common "retry" case).
4. **Career state: a load from the menu rewinds, Continue does not.** `BootRequest` gets `RewindCareer` (default false). The pause menu's Load and F9 set it; the start menu's Continue and list do not. `Boot` restores when `RewindCareer` is set or the point is not `persistent`, so loading `persistent` from the Esc menu puts the career back to the last autosave too (the owner's rule: a load restores the whole career state of that save point). `QuickSave.Load` (F9) already loads the quicksave, so behaviour there does not change.
5. **Teardown order.** The flight's stores (`CareerFiles`, `ScienceStore`, `TechStore`, messages) write at every change; the restore copies the snapshot over `career.json` and `messages.cfg` **before** the new `Boot` opens the stores (the existing order in `Boot`), and the old flight's pending writes must have been flushed by then. The check below reads the files to prove no stale write lands after the restore.
6. **Hub and flight both.** The hub's pause menu is the same `PauseMenu`; the entry works there and lands in either scene per the save's mode.

## Out of scope

Deleting or renaming a save from this list; listing other games' saves (Main menu does that); a "Load as new game" copy; backward-compatibility for saves older than plan 814 (they have no snapshot and leave the files alone, as now).

## Check by numbers (no screenshots)

Extend the `pause` scenario (`PauseCheck`, it already plays the pause menu through its buttons and reads save files) with a Load stage on a fresh game with all three kinds written (persistent from an autosave, quicksave via F5, a named save via Save as):

- Listing: `PauseMenu` Load list rows == `GameFolder.ListSavePoints` count (3), same order as the start menu's `ListedSavePoints` for the same game, labels `Autosave`, `Quicksave`, the typed name, each with a non-empty scene and time.
- Per kind, load it from the pause menu and read after the scene is up: the scene (`Flight` vs hub, from a point saved in each: 2 flight, 1 space centre), session UT within 0.5 s of the point's `Meta.UniversalTime`, and the **career numbers** `career.json` funds and active contract count equal the point's `.career.snap` (set funds and a contract between the save and the load so a no-restore load fails), and the message count equals the `.messages.snap` count. The `persistent` load via the menu restores; a Continue from the start menu on the same game does **not** (funds stay at the moved-on value): both numbers printed.
- Prompt: with UT advanced past the last save the prompt shows and Cancel leaves UT, scene and files unchanged (byte-compare `career.json`); with nothing since the save there is no prompt.
- Difficulty: a game with quickload off has the quicksave row disabled and the others enabled.
- Report the denominators (rows listed of rows on disk; points loaded of points present).

Unit tests (Sim): `QuickSave.LastSavedUt` / dirty rule; `SavePointLabel` mapping. Quick tier plus these and `PauseCheck`; build `godot/` and `sim/` (net8.0), 0 new warnings.

## Open questions

1. "Persistent" and "autosave" are one file here; is a separate rolling autosave (e.g. last 3) wanted, or is the single `persistent` enough? (Plan assumes the latter.)
2. The prompt asks only about lost progress and offers no "Save and load" (saving first would overwrite the autosave the player may want to load). OK?
3. F9 and the menu's Load rewind the career for `persistent` too; Continue from the start menu keeps the current career files. OK?
