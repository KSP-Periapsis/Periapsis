# facility-tiers.md — Space-centre facilities at their upgrade tier

**Status:** STUB (2026-10-12, moved from known-bugs by plan 199).

## Goal

The space centre shows each facility at the tier the game says (tiers 1 to 3 exist in the data, `docs/17`), not always
tier 3. Entering it stays fast at every tier.

## Known so far

- `SpaceCenterController.facilityTier` is a serialized field fixed at 3 (`[Range(1, 3)]`). Nothing in a game or save
  sets it; its own doc calls save-driven tiers future work.
- The LoadingScene prewarm (`LoadingSceneManager.RunFacilityPrewarmPhase`) builds templates for tier 3 and every
  connector piece. Since plan 183 templates are cloned per build, so every entry is warm at tier 3 (19/19 nodes,
  ~0.65 s). A different tier would build those nodes cold, parsing `sharedassets9` on demand: plan 183 measured
  6.2 s cold for the whole site.
- A session that skips the LoadingScene (an in-Editor direct scene launch) is cold at any tier. That is a development
  path only.
- When tiers become per-game state: prewarm the tiers that game uses (or all three; measure the memory), and check with
  `PeriapsisHarness.DescribeSiteBuild()`.
