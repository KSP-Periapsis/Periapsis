# 098 task — the sun stays in the sky when the camera zooms in

Read `docs/plans/098-sun-near-clip.md`, `AGENTS.md` (C# 9 under `unity/`; "A clean console is not a compile check";
never a raw newline inside a string literal).

Read: `unity/Assets/Periapsis/Scripts/BodyRenderer.cs` around the `isStar` sky pull (~830-890);
`unity/Assets/Periapsis/Scripts/SolarSystemCamera.cs` (`orbitMetres`, `pitch`, `yaw`, `ApplyTransform`, how the
offset is built from `Quaternion.FromToRotation(Vector3.up, cameraUp) * Quaternion.Euler(pitch, yaw, 0)`);
`PeriapsisHarness.cs` `CaptureScreenshot` (style), `DescribeVesselRest` (how harness methods find the host).

## Block 1 — BodyRenderer

- Serialized `starNearClipRatio` (float, default 1e5, tooltip-style comment). In the star branch, the limit is the
  smaller of `farClip * 0.85f` and `nearClip * starNearClipRatio` (read the near clip from the same camera the far
  clip comes from; ignore the near term when there is no camera or it is not positive). Keep the existing shrink.
- Comment: one or two lines citing plan 098's measurement (near 0.75 / far 1.32e6 lost the star; near 2 kept it).

## Block 2 — harness

- `SunProbe(float orbitMetres, float yawOffsetDegrees = 25f)`: find the `SolarSystemCamera`, the star's GameObject
  (the body the `BodyRenderer` treats as the star; expose a small public accessor on `BodyRenderer` for the star's
  transform rather than finding it by name), the focused vessel's root and the site up (radial from the body
  centre through `KSC_Site`, as `PartJumpReport` does). Set `pitch`/`yaw` so the camera looks through the craft at the
  star: with `d` = direction craft→star expressed in the frame where `FromToRotation(Vector3.up, up)` is undone,
  `pitch = -asin(d.y)`, `yaw = atan2(d.x, d.z)`, then add `yawOffsetDegrees` to yaw. Set `orbitMetres`. Return the
  star's elevation above the horizon in degrees.
- `SunProbeReport()`: render the flight camera into a RenderTexture of the camera's own pixel size, read the pixel at
  the star's viewport point, and return near, far, star distance from the camera, the viewport point, and the pixel
  colour, plus "sun drawn" when the pixel's red > 0.8 and green > 0.6 (the star's colour reads (1.00, 0.84, 0.25)).
  Restore the camera's target texture.
- The two calls are separate because the camera applies pitch/yaw/zoom on its next frame.

Do not commit. Do not use the Unity Editor. Compile-check offline as AGENTS.md describes (the scratch csproj from plan
095 is at `<scratchpad>\unitycheck\unitycheck.csproj`;
reuse it). Report the error count.

## Acceptance

- [x] Star pull limited by near clip, serialized ratio
- [x] `SunProbe`/`SunProbeReport` exist; offline compile 0 errors
- [x] Live: sun drawn at 100, 15 and 5 m (reviewer)
