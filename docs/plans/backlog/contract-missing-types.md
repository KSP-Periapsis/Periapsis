# Backlog: contract types the original has and we do not generate, plus field research

**Owner, 2026-10-29:** queued ("put it in the queue to make missions for the lacking types").

The install's contract settings (`GameData/Squad/Contracts/Contracts.cfg`) define variants our generator never offers
(`sim/Contracts`, checked 2026-10-29: no matches for expansion or contextual offers):

- **Station expansion:** `ContextualChance = 75`, `ContextualAssets = 2` in the station block: up to a 75 % chance of an
  "expand your station" offer once the player has 2 stations around a body.
- **Base expansion:** the same pair in the outpost block, for outposts on a body.
- **Mobile outposts:** `TrivialMobileChance` / `SignificantMobileChance` (0 / 10 %, ...): a base that must be a rover.
- **Asteroid-embedded stations:** `TrivialAsteroidChance` / `SignificantAsteroidChance`: a station that must include a
  captured asteroid.

And one type that is not in the original (our own design, owner wish; the community "field research" packs did it):

- **Field research:** "gather N science from biome B in situation S on body X", offered only for subjects the player has
  not collected yet, so contracts steer progression. Draft (review of 2026-10-29): candidates are experiment x body x
  situation x biome for unlocked experiments and reachable places; stars 1/2/3 = 1/2/3 different experiments, N = 0.8 x
  their summed value; at most 2 offered, one per star level; transmit or recover both count (the biome must reach
  `OnScience`).

**Pricing:** follow the rebalance rules in [`contract-rebalance`](contract-rebalance.md) (per-body difficulty, goal
factors, pay for requirements such as stored fuel). **Done when:** each variant is generated with the install's chances,
completes on the right condition, and has tests; field research proposes only uncollected subjects.
