# Plan 1667: Shift and the wheel glide along the craft

**Status:** done. **Branch:** `1667-editor-shift-scroll-smooth`. Follows plan 1651.

## Problem

Owner (main 5b88839e+): "shift+scroll is working, but it is kinda jumpy, make it smoother"; "it feels better in sph than vab"; "vab seems to bob camera more for each
notch, but sph can also be smoothed out more". `EditorCamera.StepAlongCraft` moved the orbit target the whole step (up to 5 m) in the frame of the notch. The editor's
zoom does not smooth either (a notch sets the distance at once), so there was nothing to reuse.

Why the assembly building bobbed: at the frame's orbit distance (about 300 m in the level-3 building) the room is smaller than the orbit, so a wall or the roof holds the
camera in, and `Pose` then eases the camera's *position* toward its place at `WallEase` (6 /s, plan 556) while `LookAt` aims at the *target* at once. A 5 m jump of the
target therefore tilted the view at once and the camera body caught up over about half a second: a tilt-and-settle per notch. In the hangar the end wall holds the camera
on the craft axis and the move is along the line of sight, so the jump showed as a small push in with no tilt. A second, smaller difference: the same metres cross about
1.8 times more of the picture vertically than horizontally (16:9 window).

## Change

- `StepAlongCraft` adds the step to a pending glide (`AlongPending`); the clamp to the craft's extent applies to the goal (where the target is heading), not to where it is.
- `AdvanceAlong(delta)` (called from `_Process` before `Pose`) moves the target `1 - e^(-15 delta)` of what is left: 95 % in 0.2 s at any frame rate; the last millimetre is
  taken at once; a move a wall or the hall cuts short ends the glide. Setting `Target` cancels a glide.
- `AxisStep` is scaled by how much of the picture the axis crosses (1 across the window's width, height/width along its height), so a vertical step is no larger on screen
  than a lengthwise one. At the frame's distance the 5 m ceiling still applies in both buildings.

## Verification

`-harness editor-camera` (`ShiftWheel`): a notch does not move the target in its own frame; three notches 4 and 3 frames apart at 30 Hz, stepped frame by frame
(`AdvanceAlong` + `Pose`); the camera's and target's places along the axis must never go back (no bob), the camera never passes where it settles, the glide has settled
after 1.2 s, the first frame moves a share (5 % to 60 %) of the step, and the three notches add up to three steps. The per-frame camera positions are in the JSON.

## Outcome

`-harness editor-camera` (level 3, both buildings; 0 failures, exit 0): step 5 m in both (the ceiling); the notch frame moved the target 0 m, the first frame 1.967 m,
three notches glided exactly 15 m; camera and target monotonic every frame, no overshoot, settled within 1.2 s. The assembly camera followed 13.95 m along the axis (its
own wall easing still closing the last metre, monotonically, after the target settled); the hangar camera stayed at its end wall (0 m) while the target moved along the line
of sight. Quick tier: Data 1342 passed, Sim 6089 passed (1 skipped); a first run beside the harness had 22 Sim failures from machine load and passed in full on rerun.
Godot project `--no-incremental`: 0 warnings. Not checked by hand: the feel against the original.
