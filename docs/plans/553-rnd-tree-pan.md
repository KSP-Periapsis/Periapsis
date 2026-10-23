# 553 R&D tech tree: gentler release glide, pan kept in view

**Report (owner, 2026-10-23):** in the R&D window a small flick on release throws the tree so it easily goes off-screen.

## Diagnosis
`TechTreeCanvas` glided on release by `velocity * 0.22 s` from any release faster than 200 px/s. The velocity is `Relative / dt` with dt floored at 1 ms, so one jittery mouse event gave thousands of px/s and a glide of hundreds of pixels. The pan clamp kept only 80 px of the tree in view, and `PanBy` was unclamped.

## Change
- `Fling(velocity)`: no glide under 700 px/s; speed capped at 1200 px/s; carry-over 0.06 s (at most about 72 px); the end point goes through `ClampPan`.
- `ClampPan` keeps at least max(120 px, 12 % of the view diagonal) of the tree in view (never more than 40 % of the smaller side). `PanBy` clamps too.
- The drag itself is unchanged (1:1 with the mouse).

## Check
`-harness tech` gained a step: a 30000 px/s fling moves the pan about 72 px and the glide has stopped within 0.5 s; a 300 px/s release does not glide; 20 flings plus a 100000 px pan stay inside the limits.

## Outcome
Run at 1152x648: fling start pan x 75.5, end x 3.5 (72 px, the cap), not animating after 0.5 s; the new checks passed. The one failure left in that run (zoom in reaches x2.45, below MaxZoom, at this small resolution) is older than this plan and unrelated.
