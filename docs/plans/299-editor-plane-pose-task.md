# 299 task — A plane loaded into the hangar stands level

Read `docs/plans/299-editor-plane-pose.md`, `AGENTS.md`, `docs/23-axes-and-handedness.md`, plans 274-276 and 281.

## Blocks

1. Godot `editor-plane` scenario (`godot/Scripts/Editor/EditorCheck.Plane.cs`): `Ships/SPH/Aeris 4A.craft` into the hangar; report the fuselage pitch and each gear part's
   drawn bounds, visibility and view containment after load, a roll, a pitch (the draft's own `TryApplyLocalDelta`, what a ring drag stores) and a camera orbit.
2. Shared `EditorFacilityFrame`; loader and writer convert; `EditorFrames` uses the shared root.
3. Tests `EditorFacilityFrame299Tests` (fail without block 2).
4. Godot `editor`, `editor-gizmo`, `editor-staging`, `launch` (Aeris, runway); full `dotnet test Periapsis.sln` once.
5. known-bugs: delete the load-orientation text, keep the unreproduced Unity gear symptom.

## Checks

- Godot: `-harness editor-plane -install <install> -saves <temp> -content-settings <temp> -out <temp>`.
- Unity: offline compile only if Unity files change; none did.
