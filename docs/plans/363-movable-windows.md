# 363 - Movable windows with positions kept per game, and Recover vessel in the pause menu

**Status:** DONE (2026-10-19). Godot only (Unity is frozen, ADR-017); the layout model is shared in `sim/Save`.

## Goal

Owner request: every tool-rail window (Resources, Manoeuvre, Transfer, Docking, Crew, Vessels), the part windows and the debug window can be moved by dragging the title bar. Positions are kept in the
game's save, one key per window, as relative screen anchors so they survive a change of resolution, and are clamped on screen when loaded. A "Reset window positions" item goes back to the default
places. The FPS overlay is not movable. A small extra from the owner (same plan): a "Recover vessel" item in the flight's pause menu.

## Decisions

1. **One base in the kit.** `Ui/DraggablePanel` (a `PanelContainer`) holds the drag, the clamp, the storing and the restore; `UiKit.MovablePanel` builds one the way `UiKit.Panel` builds a plain panel.
   The title bar is a `Handle` control the window names (the part window's), else the panel's top strip (`HandleHeight`), where a press that lands on no button starts the drag. Every window above derives
   from it and sets only a `WindowKey`; the Crew window changes by one base-class name and one line, so it merges with plan 362.
2. **The layout is a shared model.** `sim/Save/WindowLayout`: key to anchor, text format `key = x, y`, parse tolerant of bad lines, at most 64 entries (oldest dropped: part windows add one per part id).
   `GameFolder.ReadWindowLayout/WriteWindowLayout` keep it in `<game>/windows.cfg`.
3. **Anchor = fraction of the room the window can move in** (screen minus its own size), so 0 is flush left/top and 1 flush right/bottom at any resolution or UI scale, and resolving it always lands wholly
   on screen (`WindowLayout.Resolve`; a window larger than the screen sits at 0). It is re-applied when the window is shown, resized, or the viewport changes size.
4. **Saved when a drag ends**, not with F5: the file is per game, not per save point, so a quit, a crash and a quickload all agree, and a position is never lost. `WindowLayoutStore` (static) holds the layout in
   force; `Boot` calls `Use(folder, slug)` when the flight node starts; a run that belongs to no game keeps the layout in memory.
5. **Owner-placed windows keep working.** A window never moved (`Moved` false) is placed by its owner exactly as before (`Hud.Place`, the part window's open offset, the debug window's corner). A moved one
   is left to `ApplyAnchor`; it also no longer pushes the others along the row. A window anchored to an edge (the editor's crew window) is converted to a plain top-left position on the first move and its original anchors are
   restored by the reset.
6. **Reset window positions** is an item of the pause menu (flight and space centre): it clears the layout and the file and every window goes back to where its owner puts it.
7. **Recover vessel** (the extra): `TrackingStationRules.RecoverInFlight` is plan 334's Recover rule plus a surface speed of at most 0.5 m/s (`RecoverMaxSurfaceSpeedMetresPerSecond`);
   `DemoFreePlaySession.ActiveRecoverRefusal` applies it to the active vessel. The pause menu shows the item in the flight (not in the space centre) and disables it with "Cannot recover: <reason>" as its tooltip. A press opens a
   confirm; Confirm runs the session's `RemoveVessel(Recover)` (crew back to the roster as the tracking station does), closes the menu, autosaves and returns to the space centre. Cancel changes nothing.

## Not done / differences

- The FPS overlay is not movable (owner: "maybe not"), nor is the settings window (modal).
- A part window is keyed by its part id (`part:<id>`): two vessels with the same part id share a place. The oldest keys fall off at 64.
- Recover from the pause menu is refused for a vessel still moving over the ground (a craft sliding on a slope), and for any body but the home body, by the rule above.

## Outcome (2026-10-19)

Harness runs, Kerbal X, `-saves`/settings in temp folders (no real save touched), exit 0 each.

| Run | Result |
|---|---|
| `windows -windows-phase drag` 1600 x 900 | pass: all six rail windows and the debug window dragged by a pushed press, six motions and a release (each moved by its drag within 1.5 px, clamped at an edge where the target left the screen); `windows.cfg` holds the seven keys; after F5 and a new flight loaded from the save each window reopens at its dragged place (within 1 px) |
| `windows -windows-phase verify` 1152 x 648 | pass: the same saved game; every window reopens where its anchor resolves on the smaller screen and wholly inside it (`windows-resolved-1152x648.png`); the pause menu's Reset window positions clears the file and no window counts as moved |
| `pause` 1600 x 900 | pass, with the new section: Recover vessel enabled for the craft at rest on the runway, the confirm cancelled once (vessel and menu stay), confirmed: no vessel left, crew available in the roster, the game autosaved, the space centre shown |
| `partwindow` 1600 x 900 | exit 0: the title-bar drag of the part window now runs through the base class |

Tests (`MovableWindows363Tests`, values by hand): anchors against a 1000 x 600 screen, resolution onto 800 x 400, off-screen clamp, text round trip with bad lines, the 64 cap, the per-game file, the recover rule at 0, 0.5, 0.6 and 40 m/s and for
orbit, other body and debris. `dotnet test Periapsis.sln` once, install-backed (result in the merge report).
