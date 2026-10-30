# 755: A symmetry group in a held branch survives the re-attach; the tracking station opens on the home body

**Status:** done (owner-reported and approved 2026-10-29).
**Fixes:** known-bugs entries "Editor: a symmetry group inside a branch is lost when the branch is picked up and attached again" and "Tracking station opens focused on an unknown object instead of the home body" (both deleted).

## Problem
1. Owner's steps: five small tanks under a large tank in one symmetry set (hovering one lights all five). Pick up the large tank (the branch comes along), put it down under another part: hovering or picking one small tank takes only that one.
2. With asteroids in the world, the tracking station opens focused on the first listed object (an asteroid) instead of the home body.

## Cause
1. `EditorPlacement.CommitSubtreeOnto` re-creates every descendant with `AttachAt`, so each gets a fresh entry id, and a group id names the old ids. Nothing formed the groups again among the new entries (`CommitSymmetryCopies` only groups the primary with the hand's copies, and the same-descendant layers across those copies).
2. `TrackingStationController.Enter` selected `_visible[0]` (and the refresh fallback after a vanished selection did the same). Plan 688's asteroids are rows, so the first row can be a rock.

## Change
- `CommitSubtreeOnto` forms again every group of the branch among the mapped ids (the old group's method kept when the draft still has it, else the tool's), after the links step. `CommitSymmetryCopies` skips, in its across-copies layer step, the descendants that already belong to a group inside the branch (each copy keeps its own).
- The station keeps the last focus of the session (`_lastKey` for a vessel still listed, `_lastBody` for a body, set in `Leave`); `Enter` opens on that, else on the home body (`FocusBody(PadBodyId)`). The fallback after a vanished selection is the home body too. Never the first listed object.

## Check
- `BranchSymmetryReattach755Tests`: the owner's steps (five tanks-in-a-set under a tank, pick up, commit again): fails before (no group), passes after; the method is kept; `AdoptSymmetryOf` of one member gives all five.
- Harness `-harness editor-fixes -sym633 reattach` (`EditorCheck.Reattach755.cs`): real clicks; a click on one of three small tanks takes all three before and after lifting the big tank and putting it down again.
- Harness `-harness tracking`: first open has no row selected and the home body focused; after Q (three asteroids present, home body the last focus) the station opens on the home body, no vessel focused (`openWithAsteroids` in the JSON). The step that needs a selection presses a row first.
