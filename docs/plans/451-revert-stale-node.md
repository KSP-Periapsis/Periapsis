# Plan 451: a stale part node after Revert to pad

**Found by:** plan 450. The harness `report` run once threw `ObjectDisposedException` in `VesselNodes.Update` (a stale part node) in the frame after
Revert to pad, with two Godot runs sharing the machine.

## Cause

Plan 450 guessed a timing race. It is not: `-harness report -craft "Ships/VAB/Kerbal X.craft"` (the craft matters; without one the flight has no parts and the
revert step fails for another reason) threw the same exception every run on this branch before the fix.

A handed-over stash (plan 362/401) records which of its parts another vessel took (`Taken`): a taken part is drawn under that vessel's root. `TryAdopt`
(a vessel takes a whole stash for its layout, as a revert of the same craft does) skipped the taken parts when moving nodes but then copied **every** node of
the stash into its own part lists, taken ones included. Those nodes belong to another vessel and are freed with it (`Release`, a vessel out of range), so
the next `Update` wrote the transform of a freed node. Separately, `Release` freed a root that still held the part nodes of a stash it owned.

## Fix

- `TryAdopt` does not adopt a stash that has taken parts or a freed node: the stash goes back in the store and the layout is built fresh, taking the
  stash's remaining parts one by one (`TryTakePart`).
- `TryTakePart` treats a freed node as not takeable.
- `VesselNodes.Release()` settles the stashes it owns (their nodes move to the stash's holders) before freeing the root, as `ClearChildren` does.

Other paths checked: revert to editor, terminate and the hub/tracking hand-offs end in `Invalidate`/`Clear`/`ReleaseAll` (`Clear` already settled, `ReleaseAll`
goes through `Release`); docking, undock and decouple are layout changes handled by the same `TryAdopt`/`TryTakePart` code.

## Outcome

`report` (Kerbal X) threw every run before; after: three runs, 0 failed steps. `docking` (Space Station Core, orbit) and `staging` (Kerbal X) pass.
