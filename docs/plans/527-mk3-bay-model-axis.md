# Plan 527: the Mk3 cargo bays were drawn turned 90 degrees against their nodes

**Source:** owner report 2026-10-23: "the Mk3 cargo bay is missing its front and aft nodes", corrected to: the nodes are right, the drawn model is turned 90 degrees (all three lengths; the Mk2 bay is right).

## Diagnosis

The nodes are declared and offered correctly (stack nodes along Y). The model is the fault. `short.mu`, `medium.mu` and `long.mu` carry a root object rotated +90 degrees about X and a main child (`Base`, with both doors) rotated -90 degrees about X: the two cancel and the bay lies along Z, 90 degrees off its nodes (mesh box 3.31 x 3.75 x 10 for the long one). The Mk2 bays carry an identity root and the -90 once, on the child, and stand along Y. The config `MODEL` blocks have no `rotation` line (so plan 526's block reader is not involved). The original shows the bay upright, so only the child's turn applies: the root's is authoring-scene residue (as the root position already is, `docs/18`).

## Change

`MuMeshExtractor`: a root object with no mesh whose rotation turns the Y axis off Y and is undone by one of its children (child = inverse of root) is read with an identity rotation (`ObjectNode.WithRotation`). The corpus lists 31 `.mu` roots with a non-identity rotation (FX, overlay masks, props, engines, tanks, a strut); the three bays are the ones with a pitch/roll root whose child turns it back (the signature was designed from the bay hierarchies; the others were not each inspected for a cancelling child, and the 203 model/bay tests pass). Every consumer (render, mesh box, hinge, ladder/RCS readers) reads the corrected root.

Test `ModelAxis527Tests`: each Mk3 bay's mesh height along Y equals its node separation (2.5, 5, 10); every Mk2/Mk3 stack part (29) has a mesh Y extent within 0.5 m of its node separation.

## Outcome

- The three bays now measure 3.31 x 2.50/5.00/10.00 x 3.75; the 29 Mk2/Mk3 parts all pass the node-axis check (before: the three bays failed).
- Nodes: declared = offered for every Mk2/Mk3 bay and tank (no change needed).
