# electric-charge-part-two.md — Electric charge, what remains

**Status:** STUB, trimmed (2026-10-27). Plans 394 and 687 did the rest of the original item: constant draws and generators in the part window,
core heat for drills, ore processors and the RTG with radiators and a saved core, the electrical step's allocation, and a save and load check (see
`docs/plans/394-electric-charge-part-two.md`, `docs/plans/687-core-heat.md`). Earlier plans: 076, 077, 082, 121, 195, 197, 208, 245, 332, 369, 370, 373. When one of
the items below is picked up, give it the next plan number and write a plan and task doc per `how-to-implement-a-plan.md`.

## Remaining

- **The lab.** `Large_Crewed_Lab` carries `ModuleScienceConverter` (`powerRequirement = 5`) and `ModuleScienceLab` with a nested
  `RESOURCE_PROCESS` drawing 10 EC/s (docs/22). The charge draw is simple; the part is only useful once the sim has science
  (`docs/plans/career/05-science-collection.md`), so it waits for that.
