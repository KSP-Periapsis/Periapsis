# 745 task - crew seat hover highlight

1. `EditorCrewWindow.PartHovered` event + hover hooks on seat buttons and group titles; clear on rebuild, pick open/close, close, toggle.
2. `VesselEditor`: subscribe, call `_scene.SetHighlight` with the one index or none.
3. `EditorCheck.Staging` crew checks: hover seat and group of two crewed parts, assert one highlighted index, assert clear on leaving.
4. Acceptance: `-harness editor-staging` passes; `dotnet test Periapsis.sln` two `Passed!` lines; godot builds.
