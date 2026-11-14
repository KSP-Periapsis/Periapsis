# Plan 1655 task: orbit line laps

- [x] `OrbitLapRules` (sim): `ChooseLap`, `MaxDeviation`, `MetresPerPixel`, `ApplyGradient`/`SegmentFade`, `BrightnessAt`.
- [x] `OrbitLines`: duplicate later lap left out (cached deviation, zoom margin); gradient on each vessel and planned path; `OrbitLine.FadeStart`/`FadeEnd`.
- [x] `OrbitLineNodes`: vertex colours baked at build, fades in the ribbon signature.
- [x] `ManoeuvreEditor.TryFindOnLines`: candidates within the pick distance, `ChooseLap`.
- [x] `OrbitLapRulesTests`; quick tier; `-harness map` with `PERIAPSIS_MAP_PERF=1` against a baseline worktree.
