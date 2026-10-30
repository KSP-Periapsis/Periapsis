# Plan 774: control surfaces attach to a wing's surface

**Report:** while checking plan 764 an agent could not get the stock elevon (`StandardCtrlSrf`) to surface-attach onto a wing by hovering in the editor.

**Finding:** it attaches. The rule (`EditorSurfaceAttach.EvaluateMount`) accepts all 15 stock control surfaces on all 37 stock parents that accept surface mounts and are wings (555 pairs, 0 refused: elevons carry attach rules `0,1,0,0,0`, i.e. surface-attachable, wings `0,1,0,1,1`). With real cursor motion and a click on the face of `structuralWing` and `deltaWing`, `StandardCtrlSrf`, `elevon2`, `wingShuttleElevon1` and `AdvancedCanard` all hover as a surface candidate on the wing and place, in both buildings, angle snap on and off, no symmetry, Radial 2x and Mirror 2x (96 of 96). No product change was needed; the earlier failure was the way the test hovered (a ray that missed the wing's thin face or hit another part), not a rule, collider, node-visibility or filter fault. Edge hovers are covered by `editor-fixes -elevon665`.

**Change:** the check and the test only.
1. `godot/Scripts/Editor/EditorCheck.Attach.cs`: `AddControlSurfaceAttach` in the `editor-attach` scenario.
2. `tests/Periapsis.Sim.Tests/ControlSurfaceSurfaceAttachTests.cs` (install tier).
