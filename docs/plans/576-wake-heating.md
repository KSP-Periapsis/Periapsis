# 576 — Parts in a wider part's wake are not heated by the flow

Owner report 2026-10-23: re-entry of a stack (top to bottom: Science Jr., Mk1 pod, service bay, heat shield with ablator), held
retrograde with SAS so the shield leads. The Science Jr. at the top should get little heating, but it overheats and explodes.

## Diagnosis (measured, `StackWake576Tests`, corpus)

The thermal step already uses the drag's occlusion (`DragOcclusion`, closed bays, deploy cubes). With the stack's attach links in
place and the flow exactly along the axis, the part behind the shield is covered (Science Jr. peak 0.235 of its limit, exposed 0.002 m2).
The overheating appears with an angle of attack: occlusion covers only the faces two attached parts touch, so a part's side faces get
their full area x cos(angle) whatever stands ahead of them. The Science Jr. is light (small heat capacity) and shows 0.30 m2 at 10 deg
(0.81 m2 at 25 deg), more than the pod's 0.23 m2, and reaches 0.91 / 0.99 of its limit. Plan 572's convective coefficient is not the
cause (the shield and pod are in range); no coefficient was changed.

## Change

- `sim/Thermal/WakeShadow.cs`: each part's silhouette along the flow is a disc of its unoccluded windward cube area; a part's exposed
  area is scaled by the share of its disc behind the disc of a part further upstream (the largest share over the upstream parts).
- `VesselAeroSampler.SampleExposureInto` gives the windward area (optional array) from the same cube pick as the exposure.
- `BuildThermalSnapshot` applies the shares to the exposed area while there is heating flow. The shares are cached in the workspace
  per body-frame part list and flow direction (recomputed after a 1 degree change): no allocation in a steady step (plan 500).
  Drag is unchanged.
- Limits: parts are discs about their origin (a long part's shadow is its mean silhouette); the O(n^2) pass runs only when the list or
  the direction changed.

## Outcome

Peak temperature as a fraction of the limit, stack at 80 km circular de-orbit, shield first (flow along the axis, then 10 and 25 degrees
off it):

| Part | 0 deg before | 0 deg after | 10 deg before | 10 deg after | 25 deg before | 25 deg after |
|---|---|---|---|---|---|---|
| Science Jr. | 0.235 | 0.233 | 0.907 | 0.348 | 0.990 | 0.700 |
| Mk1 pod | 0.234 | 0.233 | 0.404 | 0.252 | 0.563 | 0.316 |
| Service bay | 0.098 | 0.098 | 0.183 | 0.104 | 0.266 | 0.127 |
| Heat shield | 0.620 | 0.620 | 0.593 | 0.593 | 0.532 | 0.532 |

(Without attach links in the craft file no occlusion applies at all and the Science Jr. reaches 0.88 on the axis; a test craft needs
`attN` lines.) The Science Jr. at 25 degrees still reads 0.70: at that angle part of it is outside the shield's shadow, which is the
geometry's answer.
