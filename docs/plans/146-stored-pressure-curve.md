# 146-stored-pressure-curve.md — read the pressure profile from the data, not from a convention

**Status:** DONE (2026-10-10). Live re-check of plan 070/027 below; `ConvectiveScale` kept at 150.
**Branch:** `146-stored-pressure-curve`
**Closes:** known-bugs "Atmospheric density profile is too fat at altitude" (the profile; the re-tune is still open).
**Spec:** `docs/16-atmosphere-data.md` §5.5 (draft 3). **Observation:** `Q-16-pressure-model`, reframed to a
three-reading confirmation.

## Why

`StockAtmosphere` shipped a scale-height placeholder (`TopDensityFraction`, H ≈ 10,134 m for a 70 km atmosphere)
because "no pressure-against-altitude curve has been identified". One exists: the eighth `AnimationCurve` in every
atmosphere body's block (`16` §5.5). The question "isothermal or barometric?" was the wrong one — neither
reproduces the stored profile for 4 of 5 bodies, so it is read, not computed.

## Change

- `AtmosphereReader` walks curves 3…8 after curve 2 (fixed gaps 8, 8, 8, 8, 16, 64 bytes; every curve's
  `(2,2,4)` trailer checked) and exposes the eighth as `AtmosphereData.PressureCurve` (+ `PressureCurveKeyframes()`).
  It must start at altitude 0, increase strictly, end at `atmosphereDepth`, and be finite and non-negative, else it
  is `null` and the body keeps its other data.
- `StockBodyConfigGenerator` writes an `ATM_PRESSURE_CURVE` child node; `BodyCatalogueConfig` parses it. The node is
  optional: a catalogue generated before this plan keeps the old behaviour.
- `StockAtmosphere.Create(..., pressureCurveKPa)`: with a curve, `P(h)` is the Hermite-evaluated curve (kPa → Pa),
  zero at and above `atmosphereDepth`, clamped to its altitude-0 value below the datum; `ρ = P·M/(R·T(h))` with the
  decoded temperature. `SeaLevelPressure`/`SeaLevelDensity` follow the curve. `ScaleHeight` is still reported but
  drives nothing when a curve is present. Without a curve nothing changes.

## Outcome

- **Density, `Kerbin`** (kg/m³; stored vs the old placeholder): 0 km 1.225 vs 1.225; 5 km 0.642 vs 0.748;
  10 km 0.288 vs 0.457; 20 km 0.0400 vs 0.170; 34 km 0.00279 vs 0.0428; 50 km 0.00023 vs 0.0088.
  Near the ground the two agree; above 10 km the placeholder was the "fat" profile known-bugs describes.
- **Tests.** `dotnet test`: Data 731 (+7), Sim 2032 (+19), all green. New: `StockPressureCurveTests` (fixture is the
  `Kerbin` curve; keys exact, ideal-gas density, monotone over 0–70 km, top/below-datum, malformed curves rejected),
  corpus-backed reader tests (5 of 5 bodies, `Kerbin` table, scalar-vs-curve ratio with `Jool` at 10/3), two
  catalogue-parse tests, and the generate→parse round trip now asserts the 21-key curve survives.
- **One test scenario moved.** `CanopyHeatTests` `Session_StagedChute_AtReentrySpeed_WaitsArmed_…` and
  `…_ForcedByHandWhileWaiting_…` started at 20 km, 1400 m/s and expected the canopy to wait for a safe open. With the
  real profile the air at 20 km is 4× thinner, the canopy is safe at once, and they failed. Both now start at 13 km,
  which restores the regime the tests are about (fast and dense enough to burn the canopy). The expectation did not
  change; the placeholder had been supplying the density.

## Live re-check (PeriapsisHarness over MCP, 2026-10-10)

Capsule = `mk1pod_v2` + `HeatShield1` + `parachuteSingle` (scratch craft, relaunched before every case — a
destroyed part is not restored by `PlaceOnReentry`).

| Case | Before (plan 070, placeholder profile) | Now (stored curve) |
|---|---|---|
| Shield-first, 70 km, 2300 m/s | -3 deg: shield 2159 K (65 %) | -3 deg **skips out** (Pe ≈ 65 km, air too thin to capture). -8 deg: shield **2064 K (62.5 %)**, pod 31 %, 2.3 g, ablator 12 % used, heating starts ≈ 36 km |
| Nose-first (SAS holding prograde) | -3 deg: pod 87 %, rights itself at ≈ 60 s | -8 deg: **pod destroyed** (SAS holds the nose until the air is dense enough to matter, which is now also where it is hot). -5 deg skips out |
| `Kerbal X`, `AscentToOrbitReport()` defaults | starter craft peak 64 % | **orbit** 79.7 × 71.1 km, max Q 28 kPa, peak heating **29 %** |

**`ConvectiveScale` is kept at 150 [H].** The case it was tuned on (shield-first) moves 65 % → 62.5 %, inside
noise of the angle change. Ascent heating drops by half, which is what removing the fat profile should do. The
nose-first loss is a pilot holding the wrong attitude, not a tuning miss. The -3 deg case was only a reentry
because the placeholder had air at 65 km; re-entry tests use -8 deg now.

## Not done / next

- **Live confirmation** (`Q-16-pressure-model`): three pressure readings on `Kerbin` against the table in the queue.
  Until then the curve is `[P]`. Partly done: the reconstruction's pressure function was checked against the stored
  curve on 5 of 5 bodies (`OBS-2026-10-10`, `[P]` ceiling); the shipped game is still unchecked.
- `Jool`'s curve starts at 10/3 of its scalar (`16` §6 Q7). The curve wins here; revisit if the readings disagree.
- Curves 3 and 6 of the block (altitude-keyed 1 → 1.2 on `Kerbin`) are undecoded; one of them may be a drag or
  temperature modifier by altitude.
