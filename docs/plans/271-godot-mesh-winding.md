# 271-godot-mesh-winding.md — Imported meshes were inside-out in the Godot head

**Status:** DONE (2026-10-15). Reported by the owner: parts looked transparent in the Godot screenshots.

## Problem

Every `.mu` part and facility mesh in the Godot head rendered inside-out since plan 258: with back-face culling the near
walls were culled and the far inner walls showed, so tanks looked see-through and the pad deck showed its underside (dark).
Bisected: present at plan 262 (`a60d8ed`) and 264 (`d9a1c91`); `GodotFrames.MeshTriangle` is unchanged since 258.

**Why the earlier reasoning failed.** Plan 258 reversed triangle order on import "because the reflection reverses winding",
and its selftest checked that the right-handed cross of the converted triangle equals the reflected source normal. But Unity
and Godot both treat clockwise-seen-from-the-front as the front face, and the import reflection *is* the left- to
right-handed change, so it already keeps the visual winding. The test encoded the same wrong assumption (that the
right-handed cross of a front face points outward), so it passed. Boxy facilities look nearly the same inside-out, which hid it.

## Fix

- `GodotFrames.MeshTriangle` keeps the order. Selftest 6 rewritten: the kept order leaves the front face's cross on the inward
  side; the reversed order (the old rule) is the negative control.
- `docs/23` Godot import row and the `ModelBuilder` comments corrected.
- Experiment that showed it: the same pad shot with `CullMode.Front` rendered parts correctly; the fix restores `Back`.

## Outcome

- Godot `selftest` 41/41. `launch` unchanged (3895.4942 m, 264.8431 m/s). `pad-idle`, `gimbal`, `asymmetric`, `terrain`,
  `wheels`, `contacts` pass. `site` still fails only its known pad-deck gap (0.1208 m, plan 262).
- `partwindow`: 35/36. Title-bar drag moved (40, 25.1) for a (40, 30) drag. Resolved in plan 273's review: the run lacked the documented `--resolution 1600x900`;
  at 1152x648 the window clamps to the bottom edge (it failed the same way at plan 270). Not a winding effect.
- Screenshots: Kerbal X tanks solid and textured; pad deck and facilities lit from the right side.
