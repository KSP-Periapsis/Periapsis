# 127-plane-drag-breakdown.md — Where a plane's drag comes from

**Status:** DONE (2026-10-10). Instrument built; no defect found. The breakdown is recorded; the drag follows the
shipped cubes and curves.
**Branch:** `127-plane-drag-breakdown`
**Investigates:** known-bugs plane entry (plan 126 data point).

## Goal

Find out why the stock `Mallard` in level flight reads 136 kN of drag against 50 kN of lift at 118 m/s (an effective
drag area of ~22 m²). Either fix a defect that inflates it, or record exactly which parts and terms make it up, so the
049 scale question has a measured breakdown.

## Problem

Plan 126 measured the drag with stability assist off and every surface neutral. A plane's drag area should be a few
m². Before blaming the global scale (049), rule out defects in the per-part path:
- a part presenting its broad face to the flow (a frame or axis error);
- occlusion not applied between stacked fuselage parts;
- a wing's cube drag counted on top of its lifting-surface induced drag in a way the model does not intend;
- a deployed or deflection cube override stuck on;
- intakes, gear or other parts with oversized cubes.

## Solution

1. **Instrument (sim).** `VesselAeroSampler.Sample` can return a per-part breakdown (opt-in, no allocation when off):
   for each part, cube drag (N), the face pair that dominates and its exposed area after occlusion, lifting-surface
   lift and induced drag (N), and body lift (0, off). Expose it through the session for the harness.
2. **Harness.** `DragBreakdown(int top = 15)` lists the top parts by drag, with totals per category: cube drag,
   induced drag, lift.
3. **Diagnose live** on the `Mallard` (and the `Aeris 4A` for comparison), level at 120 m/s with assist off. Check
   the dominant parts against their geometry: a fuselage should show its end-on face, a wing its thin edge.
4. **Fix** any defect found, with a test that pins it. If none is found, record the breakdown in known-bugs and the
   049 entry.

## Verification

- A sim test: the breakdown sums to the totals.
- Live: the breakdown tables, before and after any fix; drag and lift at the same condition.

## Outcome

- **Instrument.**
  - `VesselAeroSampler.Sample` gains an opt-in `VesselAeroBreakdown`: per part, cube drag and drag area, the dominant
    face with its area after and before occlusion, the projected windward area, lift, induced drag and body lift.
    Results are identical with and without the sink (tested), and nothing is allocated when off.
  - The session keeps it while `CaptureDragBreakdown` is on.
  - Harness: `SetDragBreakdown`, `DragBreakdown`, `AngleOfAttack`.
  - `dotnet test`: Data 715, Sim 1971.
- **Live, stock Mallard,** level at 3 km and 120 m/s, assist off, gear down. AoA 0.00° at placement and 0.42° after
  0.1 s.
  - Cube drag 110 kN: drag area Σ A·Cd·facing 42.3 m², × `dragMultiplier` 8 × `dragCubeMultiplier` 0.1 ×
    `DRAG_MULTIPLIER` 0.5 = 16.9 m² effective.
  - Lift 36.6 kN; induced drag 18 N.
  - The two main wings make 16.8 kN each; the two deployed medium gears 8.7 kN each; then the cargo ramp and bays,
    the cockpit, the fins and the control surfaces.
- **Per-face check of `airlinerMainWing`** against its shipped cube (X 4.031, Y 4.736, Z 29.19 m²; size 11.33 × 7.82 ×
  0.92 m):

  | Face | Calculation | Area |
  |---|---|---|
  | Leading edge (Y) | 4.74 × Cd 0.51 × DRAG_TIP 1.08 | ≈ 2.6 m² |
  | Trailing edge | 4.74 × 0.34 × DRAG_TAIL 1.0 | ≈ 1.6 m² |
  | Skin of the two broad faces | 2 × 29.19 × 0.95 × DRAG_SURFACE 0.02 | ≈ 1.1 m² |
  | Planform at ~4° and the rest | | → 6.44 m² sampled |

  The projected 6.79 m² is the leading edge plus the planform at ~4°. A first reading of it as a 13° planform was
  wrong (corrected here).
- **Conclusion.** No frame, occlusion or override defect. The drag is what the shipped cubes and `Physics.cfg` curves
  give under the 048 combination rule. The open question stays the 049 scale question, now with this breakdown.
  Noted: the gear was down; in normal flight it is retracted.
