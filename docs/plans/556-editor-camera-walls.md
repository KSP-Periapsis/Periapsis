# 556 - the editor camera stays inside the building

**Problem.** Owner, 2026-10-23: the editor camera goes through walls, floor and ceiling; at level 3 of the assembly building the craft and camera also came out outside the building.

**Diagnosis.** (1) Nothing limited the camera's position: only the target's height and the zoom distance. (2) `EditorInteriorLayout` centred the room on the middle of the renderer bounds. The build volume is under the interior origin in all six rooms, but at VAB level 3 outbuildings and a tank 80 m away stretched the bounds, so the offset was (-55, -2.9, 4.3) and the building stood 55 m off the build axis.

**Change.**
- `EditorInteriorLayout`: with a build volume the room is centred on the volume's X/Z (VAB level 3 offset -55 -> 0); the bounds' middle stays the fallback.
- `EditorInterior.BuildWalls`: a trimesh collider (layer `WallLayer`) from the room's shell meshes: not ground, decals or flat plates, and at least a quarter of the largest mesh's bounds volume. `ShellBounds` is their box.
- `EditorCamera`: the camera and the orbit target stay inside the shell's box (target 1 m, camera 0.35 m from a wall, above the floor); a sphere cast from the target along the view ray pulls the camera in before the shell's triangles; pans and height steps slide the target the same way (`PanBy`, `StepHeight`). While a wall holds the camera in it eases between positions (`WallEase`, both are inside the convex box, so is the path); free of walls the orbit is exact.
- Harness `-harness editor-camera` (`EditorCheck.Camera.cs`): 27 extreme targets x 3 zooms x 12 yaws x 5 pitches, 8 pan directions x 300 steps, and a yaw sweep, per building and level; the camera and pan target must stay inside the box, a frame step must not leap more than a tenth of the box diagonal.

## Outcome
`editor-camera` passes for VAB and SPH at levels 1, 2, 3 (5581 samples each, smallest wall gap 0.35 m = the margin); `EditorInteriorLayout` data tests 9 of 9. Level-3 VAB room offset (-55.4, -2.9, 4.3) -> (0, 1, 0)-ish (volume centre); pictures `editor-camera-vab-t3.png` (camera pulled in at a corner inside the building) and `editor-camera-sph-t3.png`.

Not done (reported to the coordinator, separate bugs seen in the pictures): the level-3 SPH walls are see-through; the level-3 VAB shows the ground plane inside the hall and the prop animation (elevator platforms / trucks) frame was not checked.
