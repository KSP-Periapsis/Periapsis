# Plan 1535: comet geysers and near dust (and the asteroid stub's other leftovers)

**Fixes:** the leftovers of `docs/plans/backlog/asteroid-comet-vessels.md` (owner: pre-approved, no stop for approval). Install values `[C]`, readings of a key's comment `[P]`, the rest `[H]`.

## What the stub said, and what was true

| Item in the stub | State found | Done here |
|---|---|---|
| Drill heat and rate `[H]` | Already done by plan 1385 (the rock drill is the surface drill's step: B x c x T x m, heat from the shared core). The stub and `docs/41` section 9 were stale | `docs/41` section 9 gains the row; the constants stay `[H]` (`Q-25-coreheat`, no reading of a running drill) |
| Telescope's toggle, per-body spawn groups | Already done by plan 1465 | stub no longer lists them |
| Geysers and near dust (`geyser*`, `nearDust*`) | Not done | this plan |
| Pack and unpack range overrides | No effect by design (a comet never unpacks) | stays in the stub |
| `Q-ast-spawn` open design | Needs the owner's readings | stays in the stub |

## Install data (`CometDefs.cfg`, `COMET_MANAGER`) `[C]`

`minGeyserRadiusRatio` 0.1, `maxGeyserRadiusRatio` 5, `geysersRatioDistribution` (the straight line), `geyserVisibleDistance` 150,000 (from the comet centre), `geyserSizeRadiusMultiplier` 0.025 (size = radius x it), `nearDustVisibleRadiusMultiplier` 10 (radii), `minNearDustEmitterRadiusRatio` 0.14, `maxNearDustEmitterRadiusRatio` 2, and the curves `geyserVFXSizeFromDistance` and `nearDustVFXSizeFromDistance` (13 Unity keys each, over the star distance divided by the comet's effect start distance, as `vfxSizeFromDistance`). Not given: a geyser's length, its look, the dust's motion, how the count rounds.

## Design

1. `CometDetail` (sim, pure): the two curves (the Hermite step of `CometVfx` shared), counts (radius x a seed-drawn ratio in the file's range, floored, at least 1), `GeyserSize`, `GeyserScale` / `NearDustScale` (curve x the existing gravity and air fades), `GeysersVisible` (within 150 km of the centre), `NearDustVisibility` (0 beyond ten radii, smooth over the outer half `[H]`), and the emitters (`Geyser(i)`, `Dust(i)`: direction, distance, a variation share, all from the comet's seed, the same every time).
2. `CometNodes` (Godot): per comet, one mesh of crossed quads for the geysers (foot at 0.9 radius, length 20 sizes times a seed share `[H]`, rebuilt only when the strength moves a 0.05 step) and one `Points` mesh for the dust, both additive and unlit, in the nucleus's own frame (`AsteroidNodes.TurnOf`). Drawn from the first frame the camera is in range, ahead of the coma's whole-effect fade (that hides everything within 0.02 coma radii, which is every close-up: the coma is millions of metres across). A comet out of range costs a distance and a hide.
3. The strength follows the star distance, so both vanish at the effect start distance, as the coma does.

## Tests and harness

- `CometTests`: the install file's keys and both curves at their own keys (install tier); counts inside the file's ranges for 200 seeds, emitters repeat and are unit directions, dust inside 1.15 to 10 radii; visibility limits (150 km, ten radii), scale zero at the start distance and falling with distance, fade and size.
- `-harness comets` step `detail`: the first comet (30,000 km away) draws none; a second put 600 m off draws the sim's count of plumes (338) and motes (16), strengths 0.166 and 0.128 at one home distance. By numbers, no screenshot of it.

## Left

The look is `[H]` (no reading of the original's particles); the counts, ranges and curves are the install's. Plume motion (a puffing animation) and a dust drift are not drawn.
