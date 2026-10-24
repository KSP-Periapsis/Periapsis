# Plan 612: editor attach sweeps (service bay top node, Poodle-class loose drop)

**Source:** two known-bugs entries (owner 2026-10-22; plans 521 and 514 could not reproduce them). Owner pre-approved this plan.

## What was tried

`tests/Periapsis.Sim.Tests/EditorAttachSweep612Tests.cs` (install-backed), through the shared placement rules with a screen projection (60 px/m):

1. Every cargo-bay part (18, all service bays), `node_stack_top` and `node_stack_bottom`, 4 bay rotations, every catalogue part with one or two stack nodes held on the node turned as a snap leaves it, at 0, 5, 15 cm off: the asked-for node is always the one offered (125,160 cases).
2. The Poodle-class engine and five other parts over a grid of cursor positions around a pod + tank craft, 4 held rotations: loose (no snap) at 97 % of positions for all of them.
3. Every engine committed loose, symmetry counts 1 to 4, 3 rotations: one part added, outside the craft.

## Found and fixed

The sweep's only failures were the Mk3 cargo ramp (`mk3CargoRamp`), whose `top` and `top2` nodes are at one point: a part held on `top` took `top2` (a float-width "inside" test and config order decided the tie). `EditorPlacement.FindStackCandidate`: "held inside the node" needs `SameNodePointMetres` of margin, and equal measures go to the outer node (farthest along its own direction from the centre, the plan 525 rule).

## Outcome

- Service bays and the Poodle: still not reproduced at sim level; known-bugs entries record exactly what was tried and ask for the owner's steps. Not tried: the live head.
- Editor, service-bay, stack and bay tests: 478 passed.
