# 1432-micronode-surface-attach.md — surface-mounting on the micronode

**Status:** DONE (2026-11-03).
**Branch:** `1432-micronode-surface-attach`

## Problem
The micronode `structuralMiniNode` has `attachRules = 1,0,1,0,0` (allowSrfAttach 0), so the editor refused every surface mount on it. Owner (2026-11-03): "I do not see why it should not be allowed."

## Solution
`EditorSurfaceAttach.SurfaceAcceptOverrides` (a named set holding `structuralMiniNode`) and `EditorSurfaceAttach.AcceptsSurfaceMounts(parent)`: the part's rule position 3, or the override. Both readers of that rule (`EditorSurfaceAttach.EvaluateMount`, and the symmetry-copy path in `EditorPlacement`) call it. [H] owner design choice improving on the original, recorded in the code comment. Install files and every other part's rules are untouched. The mesh pick is tried first in the harness; the part is only added to `OpenLatticeParts` if it misses.

## Tests
`MicronodeSurfaceAttachTests`. Harness `editor-attach` section 5 now includes the micronode as root (the radial part attaches with `ParentEntryId` == root).

## Size 1.5 Decoupler (owner report 2026-11-03)
`Size1p5_Strut_Decoupler` carries `ModuleDecouple` (so `PartStagingEligibility.IsDecouplerOrClamp` is true and plan 1280's box pick already applies) and `attachRules = 1,1,1,1,0` (position 3 set, so it accepts surface mounts). No code change needed; the part is a root in `editor-attach` section 5 (radial part aimed at it attaches to it: passes). Owner's failing case not reproduced aiming at the part's centre; if it persists, the aim point or a specific variant is the next thing to look at.
