# electric-charge-part-two.md — Electric charge, what remains

**Status:** STUB, trimmed (2026-10-19). Plan 394 did the rest of the original item: constant draws and generators in the part window,
core heat for drills and ore processors, the electrical step's allocation, and a save and load check (see
`docs/plans/394-electric-charge-part-two.md`). Earlier plans: 076, 077, 082, 121, 195, 197, 208, 245, 332, 369, 370, 373. When one of
the items below is picked up, give it the next plan number and write a plan and task doc per `how-to-implement-a-plan.md`.

## Remaining

- **The lab.** `Large_Crewed_Lab` carries `ModuleScienceConverter` (`powerRequirement = 5`) and `ModuleScienceLab` with a nested
  `RESOURCE_PROCESS` drawing 10 EC/s (docs/22). The charge draw is simple; the part is only useful once the sim has science
  (`docs/plans/career/05-science-collection.md`), so it waits for that.
- **A seeded abundance field and a scanner.** Drills read a flat abundance from the install's distribution (docs/25 section 5); the
  original draws from a seeded field the install does not hold, and a scanner reveals it. Needs researcher readings of a drill's shown
  concentration at several places.
- **Core heat, the rest.** Heat passing from a core into its part's temperature, `TemperatureModifier`, `MaxCoolant`, and saving the
  core temperature (plan 394, docs/25 section 10: the time constants are `[H]`).
