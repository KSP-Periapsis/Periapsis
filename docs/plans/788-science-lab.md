# 788-science-lab.md - The science lab: clean, research under warp, send

**Status:** DONE (2026-10-31). **Branch:** `786-science-lab` (the plan was renumbered 788 on merge: 786 was taken in parallel).
**Fixes:** the "The lab" item of `docs/plans/backlog/electric-charge-part-two.md` (removed from the stub).

## Starting point

Plans 405 and 686 had already built most of the lab (`Large_Crewed_Lab`: `ModuleScienceLab` + `ModuleScienceConverter`): a crewed, powered lab files data in
its container, works through it at `dataProcessingMultiplier x (scientistBonus x stars) / researchTime`, stores `scienceMultiplier` science per Mit up to
`scienceCap`, and hands the stored science to the ledger when the vessel is recovered. The stub's dependency (science exists) was already met. What was missing:

1. The lab's `RESOURCE_PROCESS` draw (10 EC/s) was read and unused; only `powerRequirement` (5) was paid.
2. The step paid for the whole time step even when the data ran out inside it: one long warp step charged for idle time.
3. No way to clean experiments (the lab's reset of every experiment aboard).
4. The stored science could not be sent; it was banked only on recovery.

## Change

- **Charge (`[H]`).** A researching lab draws `powerRequirement + RESOURCE_PROCESS` = 15 EC/s. The data says both numbers and the comment "EC/Sec to research" on the first; when the second applies is
  not stated (`docs/33` section 11), so it is taken as additive while researching. The step now pays for the time actually worked (`budget - work` over `budget`), so
  a warp step that finishes the data early (or reaches the cap) is charged for that part only. Labs advance with universal time for every vessel in the world, so research
  runs in the background and under warp (`Science405LabTests`, one 1000 s step at warp 1000).
- **Clean experiments** (`ActionScienceLabClean`, `CleanExperiments`): needs `crewsRequired` people in the lab and `canResetConnectedModules`; resets every experiment module aboard that is
  resettable (data thrown away, one-shot experiments ready again), whether or not it is rerunnable (the lab is what does the cleaning). `canResetNearbyModules` (an EVA reach) is not used.
- **Transmit lab science** (`ActionScienceLabTransmit`, `TransmitLabScience`): the stored science goes through the best antenna as one ordinary transmission job (source module `-2`),
  with the usual link and charge rules. `[H]`: one Mit per science point, sent at the full value (a researched datum is), refused while the lab researches, and a minimum of 1 science
  (`LabTransmitMinScience`; the install's "not enough useful findings" text says a minimum exists, not its value). The last packet empties the lab's store and banks a `LabRecovered`
  event for the whole amount (the ledger's lab-science kind; no new kind); running out of charge banks the part sent and leaves the rest. A lab sending its science will not start research.
- The part window shows both as rows under Start research (`PartAction`s, like the other science parts; the numbers go through the existing science text, no new career numbers).

Files: `sim/Presentation/DemoFreePlaySession.ScienceLab.cs` (new: clean, transmit), `.ScienceTransmit.cs` (charge, job branches), `.ScienceRun.cs` (actions),
`godot/Scripts/Harness/Science/ScienceCheck.Lab.cs` (`-science-script lab`, needs `-craft` with a pod and the lab).

## Not done (done by plan 791, `docs/plans/791-science-lab-readings.md`: the 15 EC/s draw below was `[H]` and wrong, the wiki says 5 EC/s while loaded)

`SurfaceBonus`, `ContextBonus` and `homeworldMultiplier` stay unread (the data does not say what they multiply); the one-subject-per-lab rule, the 750 Mits `dataStorage` limit in the
lab's container and the transmitting-lab status line in the window; the rate and the draw wait for owner readings (`Q-33-lab`).

## Tests

`Science405LabTests` (EC range moved to the 15 EC/s draw, a warp step, clean experiments, send and bank, refusals), the quick tier, and `-harness science -science-script lab`.
