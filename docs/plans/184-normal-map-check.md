# 184-normal-map-check.md — Do normal maps show surface detail?

**Status:** DONE (2026-10-12). Measured: they do. No code change.
**Branch:** `184-normal-map-check`
**Fixes:** known-bugs "Normal maps show no visible surface detail" (the symptom does not reproduce).

## Measurement (live, MCP, `Aeris 4A` on the runway, daylight)

A temporary camera 2.2 bounding radii from the largest normal-mapped renderer (`obj_ctrlSrf`) rendered the same frame
twice into a render texture: once as built, once with `_NORMALMAP` disabled on every material that had it. Then
the two renders were diffed per pixel.

- 7 materials in the scene have `_NORMALMAP` with a bound `_BumpMap` and `_BumpScale` 1 (`av8newtexture`, `ASAS`,
  `batterybank` on `model001_normal`; the docking ports, RCS tank, vernier).
- 3,567 of 655,360 pixels change by more than 12/765. The diff image shows the control surface's and the wing's
  panel lines and edges, the detail a normal map adds. The independent truth is the on/off comparison itself: with
  the keyword off the same pixels lose that detail.
- Most of the plane (cockpit, tanks) has no normal-mapped material at all, so it looks flat by data, not by defect.

An earlier attempt in this session compared two `CapturePart` shots. It was inconclusive because the framing moved
between the shots. The same-frame render above replaces it.

Not checked individually: the radiator panels named in the original report (`radPanel_N_NRM.dds`). They use the same
`MaterialBuilder` path, which plan 101 measured on the decoupler.
