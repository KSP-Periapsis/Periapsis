# Backlog: what plan 783 left of the missing contract types and field research

**Owner, 2026-10-29:** queued ("put it in the queue to make missions for the lacking types"). Plan 783 generates station and outpost expansion, mobile outposts, asteroid stations and field research (`783-contract-types.md`, `docs/36` section 9.3.1). Still missing:

- **Expansion requests:** the install's `PART_REQUEST`, `RESOURCE_REQUEST` and `CREW_REQUEST` rows are not asked of an expansion (companion parameters match any vessel, not the named one; they need the named-vessel filter), and the seats and capabilities are an absolute target taken when the offer is made, not a baseline taken at acceptance.
- **Mobile outpost:** counts a vessel with a motorized-wheel part; the original wants a rover. A check that the outpost has moved or can drive is not made.
- **Asteroid station:** has no text of its own (the install's `#autoLOC_7001015` is only the word "Asteroid"); the line is ours.
- **Field research:** a line shows 0.8 of the subject's remaining science and is done by any result of that subject (a transmission at a loss counts); measuring the science gained is not done. Situations away from home are landed, flying (with air), space low and high; splashed only at home.
