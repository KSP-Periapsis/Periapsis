# 561-radial2x-asymmetric.md - a Radial 2x / Mirror twin is the exact mirror image of a part rolled any way

Owner report 2026-10-23 (after plan 560): a fuselage seen from behind with two asymmetric surface pairs placed with Radial 2x, a landing leg with a foot pod and a small arm-like boxy part. The twins pointed opposite ways along the fuselage (one up, one down) instead of being mirror images.

## Cause

Plan 540's twin is the reflected frame of the primary with one of the part's own axes negated, the same axis for every copy of a part (`EditorPlacement.MirrorNegatedAxis`: X or Z). That is right while the part's fore/aft feature lies on the other axis. A surface part can be rolled about its mount axis (quarter turns), which puts the negated axis along the fuselage: the reflection then also negates the fore/aft direction, and the twin is turned end for end. Position and mount axis were right; only the roll-dependent fore direction was wrong. The geometric fallback of plan 353 (never negate the fore or the mount axis) did not run, because the forced axis took the first branch.

## Change

- `EditorSymmetry.ReflectedRotation`, forced-axis branch: if the part's own negated axis is the one lying along the fuselage (|dot| above 0.5 with the parent's axis) or is the mount axis, the negated axis becomes the first of X, Z, Y that is neither. A part that is not rolled that way keeps plan 540's axis (stock-craft fit unchanged). The callers pass an unknown mount axis as a zero vector instead of a made-up X.
- Owner decision: per-facility default symmetry is now Radial in the SPH and Mirror in the VAB (`EditorAssemblyDraft.DefaultSymmetryMethod`); the editor check and tests follow.

- Owner decision, symmetry bar: Radial is the plane mirror, so only 1x and 2x exist there: the bar greys out 3x and up in Radial (tooltip), switching onto Radial drops a larger count to 2x (`ToolMethod` setter), and X / Shift+X (`CycleCount`) toggle 1x and 2x. MIRROR keeps all its counts (1, 2, 3, 4, 6, 8): 2x is `OppositeTwin`, 3x and up are the rotational rings about the vessel axis as before (`ImagesAbout`), and X / Shift+X cycle them. The harness stack and symmetry scenarios and the draft tests follow.

## Outcome

`EditorMirrorImage561Tests` sweeps every surface-mountable part of the install catalogue (VAB and SPH, Radial 2x and Mirror, four mount normals, rolls 0/90/180/270; 33,024 cases): every axis lying along the fuselage keeps its direction in the twin, and the mount axis goes to the reflected outward direction. Before the change 24 parts-by-roll groups failed the fore check (the landing legs, gear, adapters and others at a quarter-turn roll); now 0 of 33,024 fail. The stock-craft pair fit (`Stock_mirror_pairs_follow_the_negated_axis_rule`) now computes the bare rule itself, so it still measures plan 540's corpus fit (unchanged). Default-method tests swapped. `editor-symmetry` harness scenario passes. No outliers. No normal-quality screenshot of the fixed pair was taken (no scenario places a rolled leg; the sweep is the evidence).
