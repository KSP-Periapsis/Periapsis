# 614 - The hub's CPU time: measured, the 16 ms is not CPU

**Fixes:** the "Godot hub: the space centre's buildings keep the CPU at about 16 ms a frame" entry of `known-bugs.md` (deleted).

## Problem

Plan 345 read 16 ms a frame for the fresh hub and put it on the CPU (draw calls of the facilities, none batched).
Plan 505 could not reproduce it on the desktop; the figure was still open for the integrated-graphics laptop.

## Measurement

The integrated-graphics laptop (AMD Radeon(TM) Graphics, Vulkan, Forward+), Low preset, 1600x900,
`PERIAPSIS_FRAME_PROF=1 -harness tour -tour-bodies 0 -tour-quality 0 -tour-size 1600x900`, fresh hub, vertical sync disabled by the harness:

| | ms a frame |
|---|---|
| frame time (median, p95, worst) | 16.67 (a 60 Hz hold of the background window) |
| GPU | 8.3 |
| renderer CPU (`cpuRenderMs`) | 4.3 (883 draw calls, 964k primitives) |
| the hub's script work (`hub.pose` 0.94: terrain 0.33, camera 0.25, sky 0.17, relief 0.08; clock 0.06; the rest under 0.02) | 1.1 |

So the CPU needs about 5.4 ms, a third of the 16.67 ms; the frame is held by the window's 60 Hz cap, as plan 505 found on the desktop.
The "16 ms CPU" reading was the hold, not work: nothing left to cut below the draw-call count, and cutting calls would
need an atlas per building or hiding small objects (a visible change; plan 466 showed the buildings cost the GPU nothing).

## Outcome

No code change. The entry is deleted; the numbers are above. A hub that must go below 5 ms of CPU would start with the
883 draw calls (300 of them the facilities), which is a look decision, not a bug.
