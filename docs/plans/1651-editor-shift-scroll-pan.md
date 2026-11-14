# Plan 1651: Shift and the wheel move the editor camera along the craft

**Status:** done. **Branch:** `1651-editor-shift-scroll-pan`.

## Problem

Owner, 2026-11-14: "shift+scroll in editor should move the camera along the vessel, so vertical in vab and horizontal in sph". In the original game Shift and the
wheel move the editor camera along the craft's long axis; here Shift and the wheel only zoomed.

## Design

- `EditorCamera.CraftAxis`: the assembly frame's +Y in the Godot world (`EditorFrames.DirectionToGodot`): straight up in the assembly building, along the floor (Godot Z)
  in the hangar. `VesselEditor` sets it when the scene is made.
- `EditorCamera.StepAlongCraft`: one notch moves the orbit target a tenth of the orbit distance (0.25 to 5 m) along the axis, wheel up toward +axis. The target stays within
  the craft's extent along the axis (`CraftBox` = `EditorScene.CraftBounds`; a target already outside is not pulled back by a step away from it), then inside the hall and
  under the roof as every move is (`MoveTarget`).
- The Shift case comes before the zoom cases in `_UnhandledInput`, so it never also zooms. Plain wheel, Shift + right-drag pan, Page Up/Down are unchanged. The placement
  controller uses no wheel. The editor camera's mouse and Page Up/Down are not in the key bindings list (`KeyBindings`), so this binding is not either.

## Check

`-harness editor-camera` (`EditorCheck.Camera.cs`, `ShiftWheel`): per building, the axis is vertical (VAB) or along Z (SPH); Shift + wheel up/down moves the target along
+/- axis with no sideways part and no zoom; the plain wheel zooms in and leaves the target.

## Outcome

`-harness editor-camera` (level 3, both buildings; 0 failures, exit 0): the craft axis is (0, 1, 0) in the assembly building and (0, 0, 1) in the hangar; Shift + wheel
up moved the target +5.0 m along it and down -5.0 m (the step's 5 m ceiling at the mid-range distance), no sideways part, distance unchanged; the plain wheel zoomed
301 -> 270.9 m (assembly) and 200.5 -> 180.45 m (hangar) with the target still. Quick tier: Data 1342 passed, Sim 6089 passed (1 skipped). Godot project `--no-incremental`:
0 warnings. Not checked by hand: the feel of the step size against the original, and the clamp to the craft's extent (the harness's empty building has no craft box).
