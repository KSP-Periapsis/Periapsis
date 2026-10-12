# 199-facility-tier-backlog.md — The prewarm-tier entry is a missing feature

**Status:** DONE (2026-10-12). Docs only.
**Branch:** `199-facility-tier-backlog`
**Fixes:** known-bugs "Facility prewarm covers only the default tier" (moved to backlog `facility-tiers`).

The facility tier is fixed at 3 in code (`SpaceCenterController.facilityTier`), and no game state selects another, so in
play a non-default tier cannot occur. Since plan 183 every tier-3 entry is warm. What the entry described is part
of the missing tier feature, so per `AGENTS.md` it moves to the backlog with what is known.
