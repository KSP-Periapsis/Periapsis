# 685: the resource scanners and the abundance overlay

**Status:** done (owner pre-approved 2026-10-27). Follows plan 684 (the seeded field) and `docs/25` §11.

## Problem

Plan 684 made ore abundance depend on position but left it invisible: a drill showed its number, nothing else did. The install has three scanner parts
(`SurveyScanner`, `OrbitalScanner`, `SurfaceScanner`) whose modules say what each reads and from where (`docs/25` §11.4) and an `Overlay.cfg` for a runtime map (§11.5).

## What the install says, and what is ours `[H]`

Install: the module keys (`ScanTime`, `MaxAbundanceAltitude` 500000 and 1000, `RequiresUnlock` true and false, `ResourceName`), `MapResolution = 256`, the survey text
`#autoLOC_6001056`. Ours: "polar" is within 10 degrees of 90, the survey band (atmosphere top, at least 10 km, up to 500 km, the largest scanner `MaxAbundanceAltitude`), a survey
completes when asked (`ScanTime` unused), the save keys, the colour ramp and opacity, one raster of 256 x 128 filtered by the GPU instead of `InterpolationLevel`/`CapPixels`. Details in `docs/25` §11.9.

## Changes

- `data/Parts/ResourceScannerData.cs`: `ModuleResourceScanner` and `ModuleOrbitalSurveyor` entries; `ResourceAbundanceTable.ResourceNames`.
- `sim/Resources/ResourceSurvey.cs`: `ResourceSurveyNodes` (the `SURVEY` children of the scenario node), `OrbitalSurveyRules`, `AbundanceOverlayMap` (raster, texel direction, colour ramp).
- `sim/Presentation/DemoFreePlaySession.Survey.cs`: `PerformSurvey`, `IsSurveyed`, `MarkSurveyed`, `GetAbundanceOverlay` (cached per body and resource), `GetScannerLines`
  (survey state, the surface scanner's local percent when landed, the narrow-band scanner's percent below within its altitude once surveyed), `AbundanceAtDirection`.
- `PartActions`: "Perform orbital survey" on a survey part; `PartWindowModel`: the scanner rows.
- `godot/Scripts/Map/MapView.Survey.cs`: an overlay sphere on each surveyed body's map sphere (texture made once per raster), a button that switches it and names the scale.
- `MapCheck.Survey.cs`: `PERIAPSIS_MAP_PHASE=survey` (`-harness map -site orbit`), fixture: polar orbit, body marked surveyed directly, fixed seed.

## Tests

`Survey685Tests` (11): module keys, the orbit rules with numbers, the action's refusals and success (equatorial, 600 km, 5 km, polar 200 km), a body with no ore, the survey in a save
round trip, an overlay texel equals the field at its direction (and none before a survey), the difficulty multiplier and the colour ramp, the surface and narrow-band readings. Harness `survey`: 88 texels
checked against the session's value (worst error 5e-9), only the surveyed body carries an overlay, the button's text and switch.

## Left

The original's survey progress and KerbNet window, and the biome accuracy text, are not modelled; the limits above are ours until readings exist.
