# 573 Editor toolbar icons, separate CoT toggle, loose parts ignored

Owner report 2026-10-23 (vessel editor): the CoM, CoL and Clear buttons showed no text or icon; CoT should be its own toggle with a direction arrow; the centres and readouts must not count ghost (loose) parts.

## Plan

- `EditorToolStrip`: Clear, CoM, CoT and CoL are icon buttons (project-authored SVG in `ToolIcons`, no atlas icon is known for them, nothing from the install) with a short label and a tooltip that starts with the button's name. CoM and CoT are separate toggles (`ShowCentreOfMass`, `ShowCentreOfThrust`; `ShowCentres` still sets both).
- CoT marker: the thrust centre of every engine on the craft (all engines, as the original's editor marker; not only the next stage), plus an arrow along the engines' summed part +Y (`EditorCentres.Centres.ThrustDirection`).
- `EditorCentres.Compute` and `EditorCentreOfLift.Compute` read `CopyConnectedToRoot()`; `EditorScene.NozzleThrustCentre` skips loose entries. Δv already used the connected copy.

## Tests

- `EditorGaps309Tests.Plan573_...`: thrust direction is part +Y; a heavy loose engine moves neither CoM nor CoT.
- `editor` harness (`EditorCheck.Gaps`): the four buttons have icon and named tooltip, CoT alone shows marker and arrow, a loose tank moves the CoM by 0.

## Outcome

See the report in the merge commit.
