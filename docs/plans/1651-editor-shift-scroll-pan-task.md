# Plan 1651 task: Shift and the wheel move the editor camera along the craft

- [x] `godot/Scripts/Editor/EditorCamera.cs`: `CraftAxis`, `CraftBox`, `AxisStep`, `StepAlongCraft`; Shift + wheel case ahead of the zoom cases.
- [x] `godot/Scripts/Editor/VesselEditor.cs`: set the axis (assembly +Y through the building's frame) and the craft box when the scene is made.
- [x] `godot/Scripts/Harness/Editor/EditorCheck.Camera.cs`: `ShiftWheel` in `-harness editor-camera`, both buildings.
- [x] Quick tier, `--no-incremental` builds of the solution and the Godot project at 0 warnings.

## Outcome

`-harness editor-camera` (tier 3, both buildings): the axis is vertical in the assembly building and along Z in the hangar; Shift + wheel steps the target along it with no
sideways part and no zoom; the plain wheel still zooms. Not checked by hand: the feel of the step size (a tenth of the orbit distance, 0.25 to 5 m) against the original.
