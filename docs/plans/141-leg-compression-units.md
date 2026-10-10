# 141-leg-compression-units.md — Landing-leg compression is drawn in the strut's own units

**Status:** DONE (2026-10-10). Renderer only. The strut moves by the sim's compression in vessel metres.
**Branch:** `141-leg-compression-units`
**Fixes:** known-bugs "Landing-leg visual compression exceeds the strut's stroke".

## Problem

Plan 074's live check: `landingLeg1-2` reported 0.53 m of compression of a 0.95 m suspension, against a deploy-clip
piston stroke of 0.49. It was read as the sim's suspension disagreeing with the model.

`PartVesselRenderer.ApplyWheelAnimation` set the strut's `localPosition` from the sim's compression, which is in
vessel metres, and capped it at the clip's stroke, which is in the strut parent's local units. On `landingLeg1-2` the
part's rescale (1.25) and the model's own `leg` scale (1.5) sit in between, so the parent is at 1.875×. The live
transform chain was SimHost 1, Vessel 1, part 1.25, `leg` 1.5, `pistonbase` 1.

## Fix

The compression is converted to the parent's units along the direction of travel before it is applied and capped
(`MetresPerLocalUnit`, measured against the vessel root).

## Outcome (live)

- **Units.** The stroke is 0.489 local units, which is **0.92 m** in the world, against the part's 0.95 m
  `suspensionDistance`. Sim and model agree; the earlier comparison mixed units.
- **Live, stock `Super-Heavy Lander`** on the runway with 4 legs deployed (`DescribeContacts`):
  - 50.8–51.9 mm of compression each, 4 of 4 loaded, total load 155.7 kN against a weight of 156.5 kN;
  - the piston sits at local z 0.511–0.512 against its deployed end at 0.540, so it is 0.028 local units in:
    **52 mm in the world**, the sim's value;
  - before the fix it would have moved 0.052 local units, 97 mm in the world.
- Wheels whose suspension transform has no deploy stroke move along local −Y with the same conversion.
- Not checked: those wheels live. Their parts may be scaled too, so the drawn compression changes the same way.
