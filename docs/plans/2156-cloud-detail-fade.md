# 2156: cloud layer detail fade

**Status:** done (nothing to fix: the reported bug was a misreading).
**Fixes:** the known-bugs entry "Cloud layer detail texture is never drawn (found by plan 2094)", deleted.

## Problem

Plan 2094 wrote that the cloud shader's detail fade reads `length(VERTEX)` as "the shell's own radius", so the fade never triggers and the detail texture is never drawn.

## Finding

In a Godot spatial shader `VERTEX` in `fragment()` is the view-space position, so `length(VERTEX)` there is the distance from the camera in scene units. Only in `vertex()` is it the model-space position.
The cloud shader reads it in `fragment()`, times `metres_per_unit` and `detail_dist` (the config's `_DetailDist`, 2e-6 per metre on the home body), so the detail is gone at 1 / `_DetailDist` metres (500 km)
and applies fully at the camera. Plan 2094's "constant 1.2" was the old uniform, not the radius.

Check: a temporary debug line drew `clamp(length(VERTEX) * metres_per_unit * detail_dist, 0, 1)` as the cloud colour (`-harness atmosphere -site pad -sun-elevation 70 -mods BoulderCo,EnvironmentalVisualEnhancements`,
modded install, read only). The picture at 40 km looking down shows the factor varying across the layer (blue where the layer is near the camera, magenta toward the horizon), and at 5 km only the far horizon
is magenta. A fade on the shell's radius would be one flat colour. The debug line was removed; the shader's fade is unchanged.

## Outcome

No behaviour change. A comment in the shader says what `VERTEX` is there. The known-bugs entry is deleted and the compatibility row no longer says the detail is not drawn.
No per-frame cost added. No new test: the fade is a shader expression with no pure helper to test (the colour check above is the evidence).
