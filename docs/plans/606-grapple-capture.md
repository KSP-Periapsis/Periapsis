# 606 - Grabbing units latch onto what they touch

**Status:** done (owner pre-approved, unattended). **Fixes:** the backlog stub `grapple-capture` (moved here; plan 531 added only the arm toggle). Follows plans 094 (docked names), 531 (arming) and 114 (part-box contact).

## Goal

An armed grabbing unit (`GrapplingDevice`, `smallClaw`: `ModuleGrappleNode`) that touches another vessel or the ground latches onto it. The part menu offers Release, Decouple node and Free pivot. A shielded unit never latches. The latched state saves and resumes.

## What the original gives (install data) and what is a guess

- The three capture numbers are read from the part config, not assumed: `captureRange = 0.1`, `captureMinFwdDot = 0.733`, `captureMaxRvel = 1` (both stock units, `GrappleCapture.SpecOf`, pinned by `Both_stock_grabbing_units_carry_the_numbers_the_rule_uses`). `GrappleSpec.Stock` repeats them only as the fallback for a unit that names none.
- `[H]` the unit's open axis is the part's +Y (a docking port's, and its mount node `node_stack_top` faces -Y). Not read from the model's `nodeTransformName` transform.
- `[H]` a contact of the two part boxes counts as inside `captureRange` (gap 0); the closing speed is the whole relative speed, tested before the contact is resolved.
- `[H]` the menu names (Release, Decouple node, Free pivot / Lock pivot) are the original's as remembered, not read from a file.
- `[H]` Free Pivot is a saved choice only. The latched pair is one rigid vessel in this simulation (as a docked pair is), so the choice has no mechanical effect yet; it is on the part, in the menu, and in the save, for when joints get compliance.

## Change

- `sim/Physics/GrappleCapture.cs`: `GrappleSpec`, `SpecOf`, `CanLatch` (armed, gap, facing, closing speed), `WorldOut`, `LatchCutId` (which part's parent edge a release cuts), `SurfaceMarker`.
- A latch on a **vessel** is a dock-style union: `World.TryDock(..., grappleHostPartId, grappleTargetPartId)` and `DockingMagnet.MergeTargetIntoHost` take the two touching parts by name, re-root the target's tree at its touching part under the host's, and re-pose nothing (a grapple holds the other vessel where it is). The joint is a tree edge, recorded as docked names of both parts (plan 094), so Release is the undock cut and each piece gets its name back.
- A latch on the **ground**: a landed vessel whose armed unit is the part resting on the ground (its lowest point within `captureRange` of the vessel's lowest point, facing the ground squarely, ground speed under the limit) writes `@surface` as the unit's docked-name record. While any unit holds the ground the vessel is pinned to the ground where it is (`ApplySurfaceHold`, ahead of the clamp, wheel and hull paths), at any throttle.
- `DemoFreePlaySession.Grapple.cs`: the contact hook (`NoteGrappleContact`, from the vessel-vessel box contact of `ResolveUnpackedCollisions`), the queued latch (`ProcessPendingGrapple`, end of the nearby-physics step), `TryGrappleSurface`, and the three actions `ActionGrappleRelease`, `ActionGrappleDecouple` (cuts the unit off its mount; a unit that came in as the captured side hangs under the part it holds, so there it is a release), `ActionGrappleFreePivot`. A release starts a 3 s cooldown so the touch it leaves does not latch again.
- Saved: the latch rides on the docked names (already saved, kept across splits and merges); Free Pivot is the new sparse map `WorldVessel.GrappleFreePivot` (`PERIAPSIS_GRAPPLE_FREE_PIVOT`, same plumbing as the wheel steering maps).
- Found on the way, fixed because it blocked the harness run: a dock (or grab) inside `MaintainNearbyPhysics` merged the other vessel's tanks into the primary's inventory, but the electrical step of the same `StepPowered` still held the pre-merge inventory and read tank indices of the merged parts list off it (`IndexOutOfRangeException` in `ApplyDeltaToInventory`, on any craft with an EC tank) and wrote it back over the merge. The step now takes the merged inventory (`_primaryInventoryMerged`).

## Tests

`GrappleCapture606Tests` (16): the numbers from config and from the install, the latch test's edges, the union at named parts without moving either, release naming both pieces, a claw on the captured side, save and load of a latch, the surface marker and Free Pivot, and the session flights: an armed claw that touches latches, a shielded one does not, one hit at 3 m/s bounces, the menu and Release (with the cooldown), Decouple and Free Pivot saved, the ground latch and its release, a shielded claw on the ground holds nothing.

## Harness

`-harness grapple -site orbit` (`VesselsCheck.Grapple.cs`): the scenario writes a three-part probe with a `GrapplingDevice` on its nose, spawns the docking pair (noses together), arms the controlled unit through the part action, brings the pair to 6 m closing at 0.4 m/s, waits for the latch, checks the save text carries the latch and Free Pivot, releases. One picture, `grapple-latched.png`. The numbers (closing speed, facing, the three capture limits, parts before and after) are in `harness-grapple.json`.

## Outcome

`GrappleCapture606Tests`: 16 of 16 passed (the install-backed one with `PERIAPSIS_KSP_INSTALL` set). `-harness grapple -site orbit` (low quality, silent, temp saves): every step ok. The pair spawned 39.9 m apart, the unit launched shielded (`armedAtLaunch=false`) and was armed through the part action (menu then reads Release (off), Decouple node, Free pivot, Disarm); the contact latched after 5.9 s at a closing speed of 0.4 m/s (limit 1) facing 1.000 (limit 0.733), 6 parts before and after, one vessel drawn with 6 part nodes and no other vessel; the save text carried `PERIAPSIS_DOCKED_NAMES` and `PERIAPSIS_GRAPPLE_FREE_PIVOT`; Release gave two vessels again, the other drawn, the unit still armed, 3.7 m apart.

Not verified: a ground latch in a flight harness (sim tests only: a craft standing on the pad on its claw), Free Pivot has no mechanical effect (`[H]`, above), no check against the shipped game's capture.
