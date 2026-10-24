# 615: a moon escape's home-body patch is drawn about the home body

**Bug (owner, 2026-10-24):** after a moon escape node, the planned home-body patch loops off to one side (Pe 4,827 km, not enclosing the home body) instead of returning round it.

**Cause:** plan 603 stopped using the exact home-body transfer arc for a moon escape and drew the chain patch instead. A patch is anchored with `PatchCentre(centre, current, next)`: the moon's place now plus the exit offset minus the patch's entry offset. That is only right if the moon is where it will be at the crossing; for an escape the moon has travelled hours round the home body, so the whole patch (line and Pe/Ap markers) was shifted by that travel. The orbit itself (elements, direction) was right.

**Fix:** `OrbitLines` anchors a patch about the parent of the body just left (the escape case) at that parent's own position, in both the planned (`SampleManoeuvres`) and the vessel's own (`SampleVesselPath`) paths.

**Test:** `NextPatchPeriapsis603Tests.A_moon_escape_home_patch_is_about_the_home_body_with_the_right_direction`, prograde and retrograde escapes: the Pe marker is the nearest point of the drawn line to the home body.
