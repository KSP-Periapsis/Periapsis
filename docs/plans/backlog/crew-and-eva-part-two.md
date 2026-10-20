# crew-and-eva-part-two.md — Crew and EVA, part two (what remains)

**Status:** TRIMMED (2026-10-19). Plan 395 built the run key, the person's headlamp, the helmet with its safety rules and the roster's traits
shown. What is left below needs data the install does not hold, or is art.

## Remaining

- **Experience levels** are built by plan 408 (points and thresholds from an owner-approved wiki summary, `[P]`, `docs/35`); what is still open there is the
  per-level ability tables (advanced assist modes, converter, drill and repair effects) and the g blackout below.
- **(Historical, before plan 408) Experience levels and what they unlock.** Not buildable from the install's data: `Squad/Experience/Traits.cfg` lists the effects per trait and
  level (SAS tiers through `AutopilotSkill`, chute repacking through `EVAChuteSkill`, g tolerance through `GeeForceTolerance`, science
  multipliers), but no file says how flights turn into a level, and the saves carry no level (`KERBAL` has no `experienceLevel`; its `FLIGHT_LOG` and
  `CAREER_LOG` hold counts only). Choose an XP table only with the owner's say-so, as our own `[H]` rule.
- **G-load blackout.** `Physics.cfg` has `kerbalGOffset`, `kerbalGPower`, `kerbalGDecayPower` and `kerbalGClamp`, the saves `gExperienced` and `outDueToG`,
  and the traits a tolerance per level; the formula that joins them is not in the data (`CrewGLoad` already shows the load).
- **A proper person model and flag model** (the person is the install's prefab; the flag stays a primitive pole). Art task.
- **Interiors:** the `crew-iva-portraits` stub.
- Not wanted: grabbing arbitrary hull and an editor ladder setting (the original has neither; ladders are the part's own).
