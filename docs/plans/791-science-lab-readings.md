# 791-science-lab-readings.md - The lab by the wiki's numbers

**Status:** DONE (2026-10-31). **Branch:** `789-science-lab-readings` (renumbered 791 on merge: 789 and 790 were taken in parallel).
**Fixes:** `docs/plans/backlog/science-lab-bonuses.md` (stub deleted; what is left is listed below).
Source of every value: https://wiki.kerbalspaceprogram.com/wiki/Mobile_Processing_Lab_MPL-LG-2 (owner-approved secondary source, read by the owner 2026-10-31), `[P]`.

## Change (where plan 788 differed)

- **Charge:** research draws a flat 5 EC/s whatever the crew, and none while the vessel is not loaded (here: not the flown vessel; research itself still runs for every vessel). Plan 788's 15 EC/s (`powerRequirement` + `RESOURCE_PROCESS`, `[H]`) is gone. A step that hits the 500 cap pays for the part worked.
- **Data in:** a result filed with the dialog's Lab button becomes `ceil(value x (1+0.1 surface) x (1+0.25 context) x (0.1 home))` data (`ScienceLabRules.DataFor`; 100 science: 138 landed at the Moon, 125 in its orbit). `value` is `ScienceValueEstimate.Base` (the result's full value in points).
- **Research:** per scientist level a share of the data left per day (0.108 % + 0.027 % per level; two add), so the data decays: `left x (1 - exp(-rate x time))`; 5 science per data used. A level-0 scientist counts (plan 686's "needs a star" is reversed; the lab only needs a scientist). Only results filed through the Lab button (`LabState.Researched`) are researched. A result under 0.01 data left counts as used up.
- **Limits:** 750 data (a result that does not fit whole is refused; a spent result takes no room), 500 science (the lab stops until the science is sent), one result per subject per lab (a second lab takes it if it has room).
- **Transmit:** whole science points only, minimum 1; the fraction stays in the lab.
- **Level Up Crew** (`ActionScienceLabLevelUp`): the crew experience system exists (plan 408), so the lab commits every person aboard's flight log to their career log now, as recovery does, with a scientist aboard and a link home (`IsConnectedHome`). Level-up messages as on recovery.
- Day length: six hours `[H]` (`ScienceLabRules.DaySeconds`; the page says "day").
- Persisted: the lab's record gained an optional fifth field (subjects filed); old saves read as none (and so research nothing; saves need not be compatible yet).

## Not done

- Filing a result that already sits in the lab's own container (stored by an EVA kerbal or on boarding) into research in place: it must be moved out and back through the Lab button.
- Storing: the one-result-per-vessel rule of plan 418 still holds for EVA stores and boarding; the wiki's "duplicates allowed" for the lab's container is not applied.
- The wiki's clean-experiments scientist condition (config's `crewsRequired` rule kept) and reset of docked craft.
- "Unloaded" is "not the flown vessel"; no separate loaded-range notion exists.

## Tests

`Science405LabTests` (the wiki's examples: 138 and 125; daily rates at 750 data for levels 0 to 5; 5 EC/s; filing, one subject per lab, 750 refusal, cap, whole-point transmit, Level Up Crew), `Science405Tests`, the quick tier, and `-harness science -science-script lab` (needs a craft with a cabin, the lab, a battery and an antenna).
