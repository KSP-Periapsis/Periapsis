# Transfer window: transfer to the current target

**Owner, 2026-10-31.** The transfer window (tool rail "Transfer") plans transfers to bodies picked in its own list. Add
a "Target" choice that plans the transfer to whatever is set as the target: a body, or a vessel (station, asteroid,
comet), using the target's orbit. Disabled with a short reason when there is no target or the target is the vessel's
own current body. Logic in sim (the transfer planner takes an orbit, not only a body), with tests by numbers
(transfer to a vessel in a higher orbit around the home body; to a moon set as target).
