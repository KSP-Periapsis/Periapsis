# 328-new-game-save.md — Godot: a new game writes its save on entering the hub

**Status:** DONE (2026-10-17), Godot head; `sim/` gains one query. Unity is frozen.

## Goal

A game made with New Game has a persistent save point the moment the hub opens, so it loads from the Load page and Continue.

## Problem

New Game made the game folder (`game.json`) and entered the hub, but nothing wrote a save until the first Space Centre, quit or 300 s autosave from a flight. The game was listed but had no save points: Load showed "No save points", Continue skipped it.

## Solution

- `Boot` (after `EnterHub` for a boot with no resume point and a game slug): `_quick.Autosave("new game")` writes the `persistent` save point (empty world, clock at start).
- **Game list decision: show, do not hide.** A folder with no save (made by earlier builds, or an interrupted first boot) is listed as "NAME (no save yet)"; hiding it would make a name look free while Overwrite-protection and delete still need it. Selecting it shows "No save yet" and a **Start this game** button (`StartUnsavedRequested`) that boots it as a new game at the hub, which then writes the save.
- `GameFolder.HasSave(slug)`.

## File Changes Summary

| File | Change |
|------|--------|
| `godot/Scripts/Boot.cs` | Autosave on a new game's hub entry |
| `godot/Scripts/Boot/StartMenu.cs`, `BootFlow.cs` | "(no save yet)" label, Start this game |
| `sim/Save/GameFolder.cs` | `HasSave` |
| `tests/Periapsis.Sim.Tests/NewGameSave328Tests.cs` | New |

## Verification

Unit tests (no save, then hub-entry autosave gives one `persistent` point; half-written sidecar is no save); harness `boot` with temp roots.

## Outcome

See the task doc.
