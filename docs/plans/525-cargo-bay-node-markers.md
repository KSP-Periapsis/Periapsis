# Plan 525: a held service bay mated by its inner node and showed one green marker

**Source:** owner report 2026-10-23, after plan 521: a service / cargo bay shows only one green marker, the inside bottom one (bottom2).

## Diagnosis

Not the placed-part path (every free node of a placed bay is listed; plan 521 checked). The fault is the held part. `ServiceBay_*_v2` lists its nodes `top2, bottom2, top, bottom`; the outer top and the inner bottom both face up. `EditorPlacement.TryGetMatingNode` picks the held node most opposed to the parent's node with a strict `<`, so on a tie the first in config order won: bottom2. The held bay therefore mated by its inner node (5 cm off its outer one), and `ShowNodeMarkers` lit only that mating key green, the other three in the accent colour.

## Change

1. `TryGetMatingNode`: nodes whose direction ties take the outer one (farthest along its direction from the centre).
2. `EditorPlacement.MatesLikeAny`: a held stack node shows green when it is a mating node or faces the same way as one (the controller and `EditorCheck.Nodes` use it).
3. `tests/Periapsis.Sim.Tests/NodeMarkers525Tests.cs` (install-backed): both bays, a tank and a decoupler mate by the outer node both ways, and exactly the nodes facing the parent show green.

## Outcome

- 48 targeted tests pass (the new ones, `ServiceBay521`, editor placement and attach tests).
- The Godot `editor-nodes` harness was not extended to a bay; the held-marker logic is the shared function the test covers.
