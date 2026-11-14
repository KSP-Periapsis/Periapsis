# Plan 1658: the Transfer tool offers a course correction when the path already nears the target

**Branch:** `1658-transfer-correction-node`. Owner request 2026-11-14, while playing: "If we are already close, like if we did a planetary burn and the burn is not perfect, planning a
transfer should just give a node to fine tune." The owner was 186,000 km from the innermost planet at closest approach, 16 days ahead; the planner offered a fresh transfer 350 days
out (32 with ASAP). Fine-tuning by hand reached 61,000 km and still no encounter: the planet's sphere is only about 9,650 km.

## Problem

The Transfer tool only plans fresh transfers (`HohmannPlanner.TryPlanToBody`): the next window, however near the craft already is. Nothing solves for an encounter from the path
the craft is on.

## Design `[H]` (the original has no such tool)

- **Detection** (`TransferCorrection.TryFindApproach`, `Offers`): the closest approach of the craft's coasting path to the body, two-body about their common parent
  (`InterplanetaryAim.ClosestApproach`, which now also returns the time), over the coming half orbit. Offered when it is within **5 percent of the body's orbital semi-major axis, or
  twice its sphere of influence, whichever is larger**, more than 3 minutes ahead, and before the fresh transfer's departure. Why: the miss a correction removes scales with the
  orbit, and its cost is about miss / coast time; 5 percent of the innermost planet's orbit is 263,000 km, which takes the owner's 186,000 km case, and a correction of that size over a
  couple of weeks costs a few hundred m/s against thousands for a fresh transfer from an orbit about the star. The sphere term covers moons, whose sphere is a large share of their orbit.
  Only when the craft orbits the body's parent (on the transfer, not still in the home body's sphere).
- **Burn place**: tried at 10, 20, 33, 40, 50 and 60 percent of the time to the closest approach; the cheapest that reaches an encounter wins. Measured on the owner's case
  (`TransferCorrectionTests`): 177.6, 185.5, 202.3, 215.4, 245.5, 297.1 m/s, so the earliest place wins; 10 percent (1.6 days there) is the earliest offered, so the player has
  time to set up the burn.
- **Solver**: a differential corrector on the burn's three components: the path after the burn must reach, at the arrival time, the point beside the body in the B-plane (on the side
  of the current miss, so the burn is smallest) at the aim offset; the arrival time is a golden-section search for the smallest burn. The offset is plan 1590's: `SafeEncounter.TrySolve`
  refines it until the encounter the map draws (`SafeEncounter.DrawnPeriapsis`) has the wanted periapsis (`SafeEncounter.WantedRadius`).
- **Session** (`DemoFreePlaySession.TransferCorrection.cs`): `TransferCorrectionOfferFor(body)` (kept 500 ms of wall clock per body, so the panel may ask every frame),
  `TransferPrefersCorrection` (on by default), `TryPlanTransferOrCorrection` (the fresh plan is solved too; if its departure is before the near miss it wins; else the correction node
  is added), used by the panel's list and the Target row. Solving runs once on the Plan press (20 to 50 ms measured), never per frame.
- **UI** (`TransferPanel`): a "Correct the current path" check box, shown only while there is an offer, with the near-miss line under it; off plans the fresh transfer as before.
  Four keys (`#PERI_sim_correct_*`) in the seven languages.

**Fixes:** none in `known-bugs.md`.

## Outcome

See the task doc.
