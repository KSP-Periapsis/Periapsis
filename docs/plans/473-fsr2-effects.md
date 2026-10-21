# 473-fsr2-effects.md - FSR 2.2 on the views plan 471 skipped, the map's ghosting fix, and the 600-part frame cost (Godot head)

**Status:** DONE (2026-10-21). Branch `473-fsr2-effects`.
**Fixes:** nothing is removed from `known-bugs.md`.

## Problem

Plan 471 did not photograph the transparent and additive effects under FSR 2.2 (no motion vectors, no reactive mask in Godot's FSR 2.2), nor the map or orbit view. The owner also asked what FSR 2.2 costs with a many-part craft, where it matters.

## Harness (new)

- `PERIAPSIS_FX_SHOTS` (`godot/Scripts/FxShots.cs`) takes pictures of any flight scenario at scenario times: `t|shot|label`, `t|move|label` (the view turns 0.8 degrees a frame for 40 frames, then a picture; the map's yaw when the map is open), `t|key|M`, `t|cam|distance|pitch[/yaw]`, `t|mapcam|distance|pitchRadians`. Pictures: `-out/fx-<label>.png`.
- `PERIAPSIS_UPSCALER=0|1|2` and `PERIAPSIS_RENDER_SCALE=<0.5..1>` set the upscaler and render scale of a run (after the quality preset); `PERIAPSIS_HARNESS_SECONDS=<s>` sets how long a scenario runs.

## Pictures (Medium, 1152x648 window, 67 % for FSR 1 and FSR 2.2; native, FSR 1, FSR 2.2; still and turning)

| View | Result under FSR 2.2 |
|---|---|
| Orbit (100 km, craft with the dark limb of the planet) | no ghosting or trailing on the craft, the limb or the stars, still or turning |
| Map view, orbit ribbons, turning | **orbit ribbon broke into dashes and flickered** (still: smooth). Native and FSR 1: smooth |
| Launch (Kerbal X at 113 m/s, plume, smoke) | no trail behind the plume or the smoke puffs; the exhaust column and the craft are as sharp as FSR 1 |
| Water at the coast while the craft climbs and the camera turns | no smearing of the shoreline or the water; no ghost of the craft against the sea |

Not photographed: the atmosphere shell seen from space in daylight (the orbit used here is over the night side: the limb is dark), and the decals and haze at the pad at speed.

## Fix

The map's ribbons are thin, transparent lines moving on screen; FSR 2.2 has no history for them and rejects it every frame. Cheapest fix: while the map view is shown (`MapView.SetActive`), `DisplayApplier.TemporalSuspended` makes the window use FSR 1 at the same scale (and the multisampling the settings ask for); the flight view returns to FSR 2.2 when the map closes. Re-shot (`fxo4/fx-map-fsr2fix-moving.png`): the ribbon is continuous, as FSR 1.

## Frame cost with the 600-part craft (`CPU Test 600 v23_5.craft`, never committed)

Medium, 1152x648, one run per cell (a shared integrated GPU: only the ratios in one table mean anything; wall time is bound by the 600-part step on the CPU, not by the GPU). The craft does not leave the pad under full throttle (18 m, 0 m/s at 30 s), so "launch" is the pad with the engines commanded.

| | native | FSR 1 67 % | FSR 2.2 67 % |
|---|---|---|---|
| Pad, GPU ms | 8.23 (1.00) | 6.93 (0.84) | 9.84 (1.20) |
| Pad, wall ms (mean / p95) | 24.1 / 33.0 | 22.1 / 30.3 | 23.7 / 32.5 |
| Launch, GPU ms | 8.34 (1.00) | 6.87 (0.82) | 9.24 (1.11) |
| Launch, wall ms (mean / p95) | 21.7 / 28.7 | 21.4 / 28.1 | 22.3 / 30.0 |

With a 600-part craft the frame is CPU-bound: FSR 2.2's extra GPU cost (about 1 to 1.5 ms over native, 2.5 to 3 ms over FSR 1) does not show in the wall time (within the run-to-run spread); its gain here is the antialiasing and sharper picture, not speed. FSR 1 lowers the GPU time by about 16 % but the wall time by under 10 %.

## Tests

No rule changed (a display-only hook). Builds: sim net8.0 and netstandard2.1, godot.
