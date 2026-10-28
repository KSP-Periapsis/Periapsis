# 706 Picked-up part keeps its wheel; asteroids do not complete the star's records

**Fixes:** the known-bugs entries "Editor: picking up a part drops its attached wheel" and "Career: launching from the home planet completes the star's orbit and explore milestones".

## Problem
Two owner reports, 2026-10-27.

## Causes
1. **Wheel dropped on pick-up.** A wheel mounted on the side of a part that has no `node_attach` of its own (a pod) is stored with the generic surface node's key (`EditorSurfaceAttach.EvaluateMount` makes that node up). Putting the picked-up branch down again (`EditorPlacement.CommitSubtreeOnto`) looked the key up in the parent's definition, found nothing, warned "could not re-attach" and left the child out. Fix: `TryGetNode` gives the generic surface node when the key is `node_attach` and the definition has none. `PickupWheel706Tests` (8 wheels and gears on a non-root pod) failed 8 of 8 before, passes after.
2. **Star records on every launch.** Plan 688's asteroids spawn on orbits about the star and are world vessels, so the contract observation (`ContractObservationOf`) reported them as vessels in orbit of the star: `Orbit:<star>` and `Flyby:<star>` were reached at the first contract tick, whatever the player did. They are nobody's vessels; the observation now leaves them out (`StarRecords706Tests`: an asteroid in the world no longer reaches either record; it did before). The player's own vessel outside the home body's sphere of influence in orbit of the star still reaches both.

## Not changed
Symmetry and mirroring behaviour.
