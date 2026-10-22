# Plan 518: the Poodle-class engine's single-bell plume is as wide as its bell

Owner report 2026-10-22: the plume of `liquidEngine2-2_v2` in its single-bell variant is narrower than the bell. Hypothesis: size or thrust transforms come from the other variant or the base model.

## Diagnosis

- The hypothesis did not hold. Plan 377 already builds the plume from the active variant (`PartVisibility.Apply` runs before `PlumeNodes.Capture`; `ActiveNozzles` drops the hidden variant's transforms), the census counts 2 plumes for the double bell and 1 for the single bell.
- Cause: the single bell's thrust transform sits at the bell's own lip (the node is 2.707 m along the axis, the bell's lowest vertices 2 to 8 cm above it). `ExhaustRules.TryMeasureBellExit` needed a vertex strictly below the transform, found none, and the plume took the thrust-based radius (0.335 m from 250 kN) against a bell mouth of 0.5 m. The double bell's transforms sit 6 cm above their lips, so they measured 0.5 m.
- Census before: `SingleBell` `measured: false`, `bellRadius 0.335`; `DoubleBell` `measured: true`, `bellRadius 0.5`.

## Change

`ExhaustRules.TryMeasureBellExit`: with no vertex below the transform, the lowest vertices within 0.15 m above it are the rim (window 0.1 m) when the bell flares there (the vertices 0.2 to 0.4 m further up are under 97 % of the mouth radius; a cylinder ending at the transform is not a bell). The plume starts at the transform. Gallery `PERIAPSIS_PLUME_GALLERY=poodle` (`-harness plumes`) shoots the engine in each variant; `VesselNodes.BuildEnginePartPosed` takes a variant.

## Outcome

- Census after: `SingleBell` `measured: true`, `bellRadius 0.5`, equal to `DoubleBell`'s. Whole-corpus census diff against before: only five engines (of 59 measured) changed, all from the fallback to a measured bell with a flared lip: Poodle single bell (0.335 to 0.5), `LiquidEngineKE-1` (0.779 to 0.903), `LiquidEngineLV-T91` (0.237 to 0.546), `LiquidEngineLV-TX87` (0.300 to 0.364), `LiquidEngineRK-7` (0.171 to 0.243). A first version without the flare test also changed ten small and cylindrical engines (a separation motor 0.09 to 0.28); the flare test removed them.
- Tests (`Plume518Tests`): a lip-at-transform bell is measured, a cylinder is not, the 20 install engines with variants are listed (output).
- Picture (normal quality, 1280x720, single bell firing): `<scratchpad>/o7/effects-poodle-single.png`; the plume's base fills the bell mouth.
- Not run: the full test suite, a flight with the single-bell Poodle, the editor's thrust-centre marker (unchanged code path).
