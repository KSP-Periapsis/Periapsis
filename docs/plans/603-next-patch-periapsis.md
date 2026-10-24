# 603: the planned path's next patch shows its Pe and Ap

**Report (owner, 2026-10-24):** a node in low moon orbit whose burn escapes into the home body's sphere: the planned line near the home body had no Pe marker and was cut short before its Ap.

## Diagnosis

`ManoeuvrePlan.SampleSegment` and `Preview` treated every escape into the parent as an "interplanetary departure" and replaced the patch chain by `ComputeTransferArc`, a half-period arc drawn as `GhostTransfer`. That arc has no markers (Pe/Ap markers come only from the patch chain), so the home-body patch of a moon escape drew as a bare half-period line.

## Change

- `ManoeuvrePlan.LeavesIntoPlanetSphere`: when the parent has a parent of its own (a planet, not the star) and the patch chain holds the parent's patch, the segment keeps the chain (`GhostPatch` line to its periapsis, then `AddPatchChain` markers) instead of the transfer arc. A departure from a planet into the star's frame is unchanged.
- A patch whose periapsis is below the surface is labelled `Impact (Pe <altitude>)` instead of `Pe`; a periapsis inside the atmosphere keeps `Pe <altitude>`.
- Test: `NextPatchPeriapsis603Tests` scans escape burns from a 50 km moon orbit; every bound home-body patch has a `GhostPatch` line plus a Pe (or Impact) marker and an Ap marker.

## Outcome

Sim suite green (4939 tests, install-backed ones skipped). The scan shows home-body patches with Pe from 9,628 km down to 23 km (and impacts) each carrying their marker. Not run: a Godot harness screenshot.
