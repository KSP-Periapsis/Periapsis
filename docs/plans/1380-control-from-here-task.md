# 1380 task - control from here and undock push

Done in one pass (implementation pre-approved).

- [x] `WorldVessel.ControlPartId`, `World.SetControlPart`, kept through dock and splits, loaded and saved as `ref`.
- [x] `ControlFrames.Compute/ResolveIndex` take the chosen id; session `ControlFrame` cache keyed by it; `ControlPartId` property.
- [x] `ActionControlFromHere` offered on command parts and docking ports, greyed on the active one.
- [x] `DecouplerEjection.UndockImpulseNewtonSeconds`; `World.DecouplerSplit` axis push; `SplitAtParts` passes both for an undock.
- [x] `ControlFromHereTests` (9).
- [x] Quick tier (Data 1104 passed, Sim 5138 passed), godot build 0 warnings, sim 0 warnings.
