# 371-node-on-board.md - A finished manoeuvre node does not come back on boarding

**Status:** IMPLEMENTED, merged (2026-10-19). Sim only; both heads share the rule (Unity frozen).

## The bug

Owner: in orbit in the Aeris 4A, a burn ran out of propellant and the node vanished; after going on EVA and boarding, a node was back on the plane, showing the dV of the burn they had already (partly) flown.

## Cause

A manoeuvre plan has two copies: the session's live `ManoeuvrePlan` while the vessel is controlled, and `WorldVessel.ManoeuvreNodes` on the world record. The live plan was written to the record only in `PrepareWorldForSave` (autosave, quicksave, pause save). `SwitchControlTo` (used by going outside, boarding, the tracking station, the vessel list) committed the flight state, attitude and throttle of the leaving vessel but **not its nodes**, and the incoming vessel's plan is restored from its record by `ApplyLoadedVesselState`. So any node edit, deletion or burn-down after the last save was lost on the switch, and the record's older copy (the node as saved before the burn) came back on boarding. Reproduced by tests 2 and 3 of `ManoeuvreNodeOwnership371Tests` (node removed after a save: came back; node added without a save: lost).

## Fix

`CommitManoeuvrePlanToWorld()` is the single writer of the plan onto the primary's record; `PrepareWorldForSave` and `SwitchControlTo` both call it (an empty plan writes null, so a deleted node is deleted from the record). One owner at a time: the live plan for the controlled vessel, the record for the others.

## Out of propellant

The owner's report said the node disappeared when the engines starved. The auto-remove rule (`TrackBurnExecution`) removes a node only when the dV accumulated from applied thrust leaves under 1 m/s; thrust stopping above that ends the burn and keeps the reduced node. A test with an engine that runs dry (5 km/s node, about 25 m/s of propellant) confirms the node stays with its remaining dV at every step, and survives a save round trip. Starvation alone does not remove a node in the sim; if the node had no more than 1 m/s left by the thrust counter (it counts thrust magnitude, not the part along the node's direction), it went by the ordinary rule. That counting rule is unchanged here; the visible bug was the stale record.

## Tests

`tests/Periapsis.Sim.Tests/ManoeuvreNodeOwnership371Tests.cs`: node kept exactly once through EVA and boarding; node removed after a save stays gone; edit after a save is what returns; save/load round trips with add and remove; out-of-propellant keeps the node.

## Follow-up: remaining dV counts only thrust along the burn

`TrackBurnExecution` now accumulates the projection of the thrust acceleration onto the node's captured burn direction (negative when pushing against it), not its magnitude. Thrust across the node does not burn it down, the node's components (and so the burn readout's remaining dV, which is the node's magnitude) scale from that remaining, and auto-removal happens only when the remaining dV along the node is under 1 m/s. Test: `Thrust_across_the_burn_direction_does_not_consume_the_node` (a normal node while the craft burns prograde keeps 5000 m/s); the out-of-propellant test now points the craft along the burn.
