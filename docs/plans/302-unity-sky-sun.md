# 302 - Unity sun light and sky follow the snapshot's sun

**Status:** CODE DONE (2026-10-16); not measured in Unity (the MCP bridge was down).

**Fixes:** the known-bugs entry "Unity sky reads ~10 levels brighter than the shared rule; Unity's sun light read 88 degrees up for a 70 degree site sun".

## Goal

Unity's site sun elevation equals the shared rule's, and Unity's noon sky equals `AtmosphereRules` within 1-2 levels.

## Cause (from code)

- `BodyRenderer.UpdateSunLightDirection` aimed the light from `TryInertialSunDirection` (camera-origin inertial vector turned by `_displayThetaRadians`), not from the snapshot's `CameraLocalSunDirection` that Godot, the parts and the shared rules use.
- `RefreshAtmospheres` takes the shell's sun as `-light.forward`, so a wrong light is a wrong sky.
- Nothing behind the shell adds the offset. The shell is `Blend One One` and unlit; the skybox is black faces plus sparse stars (about 0.0004 mean); no scene camera sets a clear colour; ambient and fog are never read by the shell. The shader (`AtmosphereScatter.cginc`, `Atmosphere.shader`) matches the CPU twin and the Godot shader line for line, halo included.
- The measured signature (neutral, 9-11 at every height to 40 km, none above the air) is the **sun halo's wide lobe** (`0.15 * c^30 * 6`, zero outside the air) entering a view that is too near the sun. CPU twin (`SunLightRulesTests`, view 75 degrees up away from the sun, display 0..255):

| Sun elevation | 15 m sky | 15 m with halo | 40 km sky | 40 km with halo |
|---|---|---|---|---|
| 70 (rule) | 34,68,116 | 35,69,116 | 0,1,2 | 1,2,3 |
| 79 | 38,73,124 | 47,80,127 | 0,1,2 | 11,12,13 |
| 88 | 41,78,130 | 93,116,148 | 0,1,2 | 63,64,64 |

A light about 79 degrees up reproduces the measured +10 neutral. The measured "88" was against another up vector than the sky's, so the exact error is not pinned; hypothesis, not measured in Unity.

## Fix

- `sim/Presentation/SunLightRules.DirectionToSun(snapshotToSun, fallbackToSun, thetaRadians)`: snapshot first, else the inertial fallback, turned by the display angle (`BodyFixedFrame.FromInertial`), unit; `Elevation(up, toSun)`.
- `AtmosphereRules.SkyColour(camera, viewDir, sun, settings)` (the integral for any view direction; `ZenithBrightness` now calls it, behaviour unchanged).
- `BodyRenderer.TrySnapshotSunDirection` (primary vessel's snapshot, craft focus only) is tried before `TryInertialSunDirection`. The sky shell and the haze read the light, so they follow.

## Not done

Unity runtime: sun elevation at the pad and the noon sky RGB at 15 m / 40 km (`CaptureSky`). If a 70 degree light still leaves a gap, check `_displayThetaRadians` (set inside the body loop; `SurfaceFrameTheta` in `PartVesselRenderer` is the vessel's own).

## Outcome (2026-10-16)

`SunLightRulesTests` (6 new) hand-value and CPU-twin; Unity scripts compile offline (C# 9, plugins built from this worktree into a temp dir, 0 errors). Full suite: Data.Tests 1000 passed, Sim.Tests 2801 passed, 0 failed.
