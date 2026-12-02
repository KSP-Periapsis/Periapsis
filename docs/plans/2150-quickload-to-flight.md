# Plan 2150: a quicksave load opens the flight of its active vessel

**Branch:** `2150-quickload-to-flight`.

## Problem

Owner, 2026-12-02: loading a quicksave should go straight into flight with the saved active craft, as in the original game. Only Continue (the persistent save) lands in the space centre.

## Cause

Plan 1511 already sent a quicksave to flight, but `LoadDestination.Decide` checked "saved in the space centre" before the save point's name. A quicksave written while the hub was up (sidecar mode `SpaceCenter`, vessels kept behind the hub) therefore loaded into the hub.

## Outcome

- `LoadDestination.Decide` (`sim/Presentation`): no flyable vessel always goes to the space centre; otherwise a `quicksave` goes to flight whatever scene wrote it; autosaves and the persistent save, and any other save written in the space centre, still go to the space centre. Continue is unchanged. Every load path (start menu, pause menu, F9) goes through the same call in `Boot`.
- Tests (`LoadDestinationTests`): a quicksave written in the space centre enters flight; a quicksave with no flyable vessel falls back to the hub; the other rows of plan 1511 are unchanged.
- Harness: a quicksave made by `-harness quicksave` had its sidecar mode edited to `SpaceCenter`, then `-harness quickload -load-game <slug>` (loads the `quicksave` point as the load list does, then F9): `firstHub` false, `firstHasVessel` true, `f9Hub` false, passed. Screenshot `quickload-first.png`.
