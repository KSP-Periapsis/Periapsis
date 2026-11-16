# 1734 task: wheel twin steer and turnSense (items 1 and 4)

Read `docs/plans/1734-wheel-twin-steer-and-forward.md` first, then `AGENTS.md`.

Done: the rest-frame reflection of a flipped node under an animated parent (`PartPoseNodes.RestFrameUnder`, `GodotFrames.SelfTest` 10c with its negative control), the drawn steered-twin axle check (`spinAxleTiltMax`, `axleTiltWithin` in `PartStateCheck`), the per-wheel spin sense and ahead-axis heading, and `ContactReadout.ForwardVesselFrame`.

Open (items 2 and 3, code untouched): the control-frame drive direction for a pod on top (needs the owner's decision) and the lead-load traction cut in reverse (needs the owner's decision).
