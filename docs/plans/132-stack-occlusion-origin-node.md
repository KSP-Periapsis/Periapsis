# 132-stack-occlusion-origin-node.md — A part whose stack node sits at its origin is not occluded

**Status:** DONE (2026-10-10). Stack contacts reduce the faces their attach nodes point along; the stock Ariane 5 no
longer tumbles.
**Branch:** `132-stack-occlusion-origin-node`
**Fixes:** known-bugs "The stock Ariane 5 tumbles at max Q under a prograde hold".

## Problem (measured live, plan 127/131 instruments)

Stock `Ariane 5` at 40 s of `AscentToOrbitReport(80000, 80, 12)` (332 m/s, sideslip 8.1°): total cube drag is
**1.15 MN** against 2.3 MN of thrust. The top contributors, from `DragBreakdown`:

| Part | Drag | Dominant face (exposed / raw) |
|---|---|---|
| `liquidEngine2-2.v2` (Poodle, 2.5 m) | **406 kN** | **+Y 4.85 / 4.85 m²** (96 %) |
| `Rockomax32.BW` (core top tank) | 277 kN | +Y 3.57 / 4.85 m² |
| `Rockomax16.BW` (upper tank) | | −Y 3.64 / 4.85 m² |

The stack, top down:
- `fairingSize2` (y 21.28);
- `Rockomax16.BW` (y 20.49);
- `fuelTankSmallFlat` (1.25 m);
- the Poodle (y 19.57), with `attN = top, fuelTankSmallFlat…, 0|0|0, 0|1|0`, so its top node is at its origin;
- `Decoupler.2` (y 16.79);
- `advSasModule`;
- the core.

The Rockomax16's bottom face is reduced by about the flat tank's face (1.21 m²), which is right. The **Poodle's top face
is not reduced at all**, though the same flat tank sits on it. The core top tank's +Y face is also only partly reduced
under the 2.5 m decoupler.

A 1.25 m spacer between 2.5 m parts leaves an annulus exposed on both neighbours under a per-contact-area rule. Whether
the flow should see the lower annulus (in the upper part's wake) is a separate question.

## Goal

Find why the Poodle's top contact gives no occlusion (suspect: a node at the part origin, or the contact face chosen
from part positions), and fix it. Then measure the Ariane's drag and stability again.

## Verification

- A sim test with the real catalogue and the `Ariane 5` craft (corpus-guarded): the Poodle's top face is reduced by its
  contact.
- Then the occlusion table for the whole stack (each contact pair: faces reduced, by how much), before and after.
- Live: `DragBreakdown` at 40 s; `AscentToOrbitReport` outcome. `Kerbal X` must be unchanged or better.

## Outcome

- **Cause.** `DragOcclusion.Compute` chose each contact's face from the direction between the two part origins. The
  Poodle's `top` node is at its origin (y 19.57) while the flat tank's origin is 0.18 m *below* it (y 19.39). The tank
  therefore counted as underneath: the Poodle's −Y face got the reduction (clamped, so wasted) and its +Y face none,
  and the tank got the mirror error. The craft's `attN` key could not be used instead: the stock and editor writers
  disagree on which part it names.
- **Fix.** `MatchStackNodes`, for stack contacts. It takes each part's stack nodes from its definition in world space;
  among node pairs with opposed directions (dot < −0.5) it picks the closest. Each part reduces the face its own node
  points along. Ties (synthetic fixtures with every node at the origin) and parts without definitions fall back to the
  old rule. The fairing-label and lifting-surface free-node checks still use the origin rule (same weakness, not these
  faces).
- **Tests.**
  - `StackOcclusion132Tests` (corpus Ariane): the Poodle's +Y face goes 0 → 1.21 m², the contact area; the flat tank
    is reduced on both ends.
  - Every other Ariane face is unchanged. No existing test moved.
  - `dotnet test`: Data 722, Sim 1998.
- **Live, Ariane 5** `AscentToOrbitReport(80000, 80, 12)`:

  | | Pitch at 41 / 51 / 61 s | Booster separation | Apoapsis 80 km |
  |---|---|---|---|
  | Before | 80.8° / 58.1° / 1.8° (crashed) | 10.5 km, 242 m/s | never |
  | After | 80.0° / 78.9° / 75.6° | 15.5 km, 503 m/s | at 106 s |

  Max Q 36.6 kPa. The circularisation on the 1.1 MN Mainsail core overshot to 580 × 62 km and the harness stopped it
  as runaway. That is the harness's steering heuristic, not physics.
- **Live, Kerbal X** 15° ascent: identical to before (orbit 70.1 × 110.8 km, Δv 3,594 m/s).
- **Remaining, by the per-contact-area rule.** A 1.25 m part between 2.5 m stages leaves an exposed annulus on both
  neighbours: the Ariane's core top tank under its 1.25 m stabiliser keeps 3.57 m² facing the flow. Whether the
  annulus in the upper part's wake should see the flow is open; not changed.
