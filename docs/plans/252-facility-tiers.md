# 252-facility-tiers.md — Space-centre facilities at the game's upgrade tier

**Status:** DONE (2026-10-15). Picked up from `backlog/facility-tiers`.

## Goal

Each game keeps its own space-centre tier (1-3, `docs/17`), and the site is built at that tier; the most recently played game's tier is warm.

## What changed

- `GameInfo.FacilityTier` (`game.json` key `facilityTier`), default 3, so games written before this read the tier they
  always showed; `ClampedFacilityTier` guards a hand-edited file.
- `SpaceCenterController` reads the active game's tier when it builds the site (`ActiveGameFacilityTier`); the
  serialized `facilityTier` is only the fallback with no game. `SetFacilityTier(tier)` saves the tier and rebuilds.
- The LoadingScene prewarms the tier of the **most recently played game** (3 with no game). Prewarming all three tiers
  was tried first and took the facility phase from 3.1-5.6 s (earlier runs) to 13.6 s, so it was dropped; another tier
  still builds, cold.
- `TryAttachSiteRoot` reads the game's tier before the pad-marker anchoring, so the site's height and the pad drawn come
  from the same tier (it read the serialized default first in the first draft).
- Harness `SetFacilityTier(tier)`; check with `DescribeSiteBuild()`.
- No in-game UI to change the tier yet: there is no career system to drive it. The harness and `game.json` are the
  controls.

## Verification (2026-10-15, Editor, harness)

| Check | Result |
|---|---|
| Default tier, warm | Tier 3: 19 warm / 0 cold, 2.3 s |
| `SetFacilityTier(1)` after prewarming all tiers | 19 warm / 0 cold, 0.77 s; small dirt pad drawn, clamps reach it |
| Fresh session with tier 1 saved | Pad marker offset y = 29.70 m (tier 3 run: 24.84 m): anchoring follows the game's tier |
| Prewarm, last game's tier only | 19/19 templates, 5.9 s (all tiers: 41/41, 13.6 s warm cache, 17.1 s first run) |
| Non-prewarmed tier (2) | 8 warm (connectors) / 11 cold, 5.2 s, all 19 nodes built |
| Tests | `GameInfoFacilityTierTests` 5/5 (old game.json reads 3, round trip, clamp); Sim 2,394/2,394, Data 817/817 |

The owner's Sandbox game was set back to tier 3 after the run. One Data test failed once in a full-solution run with the
Editor in play mode and passed on the re-run (817/817); not reproduced.
