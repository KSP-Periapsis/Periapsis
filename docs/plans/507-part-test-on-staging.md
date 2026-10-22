# 507: part test judged at activation; first launch not fired by the pad settle

**Fixes:** owner reports 2026-10-22 (part test of a structural pylon did not complete when staged landed on the pad; "launch our first vessel" fired on placing a vessel on the pad).

## Problem

1. A decoupler-type part (structural pylon) never enters the vessel's activated set, so the once-a-second check could not see it fire. Once the split made it debris, the polled check judged it against the debris (airborne for a moment): "needs: landed, now flying".
2. A craft placed on the pad settles from a few cm above the deck and was classified flying, so the Launch milestone fired at once.

## Change

- `ContractEngine.OnPartsActivated`: judges a part test at the moment of activation against the vessel the part was on (same `TestRefusal` the conditions panel and "Run test" use; the pad counts as landed through `SituationMeets`). The session calls it before the split on staging and on "decouple here" (`NoteDecouplersFiring`). Engine-type parts keep the polled path.
- The primary vessel reads as prelaunch while the pad-deck latch is set (cleared on lift-off), whatever the settle says, so no flying situation before a real launch. The runway has no deck latch, so a polled hold (`SiteHoldApplies`) keeps a spawned craft landed until it has touched down and left the ground again, or is more than 10 m above where it was first seen; a flight resumed in the air (first look more than 30 m above the site) is not held.

## Outcome

Tests (`Plan507_*` in `Contracts421Tests`, `ContractsSession421Tests`): decoupler test completes on the pad and not in the air; engine test on the pad still completes; a repinned craft is prelaunch and does not reach "Launch". Contracts tests: 131 passed. Full suite and harness not run.
