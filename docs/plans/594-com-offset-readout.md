# 594 - "CoM off thrust" readout in the editor

**Owner request 2026-10-24 (owner choice; the original has no such number):** balancing a craft by placing equipment is hard to judge by eye, so show how far the centre of mass is from the thrust.

## Design
- `EditorCentres.ThrustLineOffset(Centres)` (sim): the perpendicular distance in metres from the CoM to the line through the CoT along the thrust direction (`|(CoM - CoT) x dir|`); null with no engine or cancelling pushes. No angle (owner).
- `EditorToolStrip.SetThrustOffset`: a small panel under the tool strip reading "CoM off thrust 0.12 m". `VesselEditor.RefreshCentres` sets it, so it updates with every placement, move, fuel change or load, and shows it only while both the CoM and CoT markers are shown (null otherwise, and for an empty draft).
- The CoT used is the one the marker is drawn at (plan 448's nozzle centre), so the number matches what the player sees.

## Tests
- `EditorGaps309Tests.Plan594_thrust_line_offset_...`: the on-axis stack reads ~0; a CoM 0.5 m to the side reads 0.5 whatever the along-line gap; a 45 degree line reads sqrt(0.5); no engine reads null.
- Harness `-harness editor-plane` (`CheckCentres`): the readout text equals the sim offset while both markers are on.

## Outcome
Sim test passes; `dotnet build godot` clean. `-harness editor-plane`: passed, no failures; the Aeris 4A reads 0.0102 m (text "CoM off thrust 0,01 m", current culture's decimal separator). Picture: `editor-centres-plane.png`.
