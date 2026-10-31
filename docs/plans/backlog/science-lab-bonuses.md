# science-lab-bonuses.md - What the lab still lacks

**Status:** STUB (2026-10-31), left by plan 788 (`docs/plans/788-science-lab.md`). Readings now available: the owner
opened the community wiki page for the lab (https://wiki.kerbalspaceprogram.com/wiki/Mobile_Processing_Lab_MPL-LG-2,
read 2026-10-31); every value below from it is `[P]` with that URL.

## Readings `[P]` (wiki)

- **Data from an experiment:** `Data = ScienceValue * (1 + SurfaceBonus) * (1 + ContextBonus) * homeworldMultiplier`,
  rounded up. SurfaceBonus 0.1 when the lab is landed or splashed; ContextBonus 0.25 when the lab is in the SOI the
  experiment was taken in; homeworldMultiplier 0.1 when landed or splashed at the home body, else 1. ScienceValue is the
  result's full original value. Processing is instant and uses no charge (since 1.1). Example: 100 science at the moon's
  surface gives 138 data; in its orbit 125.
- **Research yield:** 5 science per data unit consumed. Science/day is proportional to the data left; per scientist
  level 0 to 5 the data used per day is 0.108 %, 0.135 %, 0.162 %, 0.189 %, 0.216 %, 0.243 % of the current data; two
  scientists add. Only scientists research.
- **Charge:** research costs a flat 5 EC/s regardless of crew; **no charge while the vessel is not loaded**. The config's
  10 EC/s "processing energy" no longer applies (processing is free). So plan 788's 15 EC/s draw is wrong: 5 EC/s, loaded only.
- **Limits:** 750 data; 500 stored science (research stops when full until transmitted); each unique experiment
  (subject) gives data once per lab; data refused if it does not fit whole; with several labs, data goes to one with room.
- **Transmit:** one Mit per science point, whole points only (minimum 1).
- **Clean experiments:** needs a kerbal in the lab (the page also says a scientist; take the scientist rule only if the
  config's crew requirement says so); resets Goo and Science Jr. type experiments on the craft and docked craft.
- **Storing:** an EVA kerbal can store results in the lab, duplicates allowed; boarding through a hatch stores them;
  results can be taken back by EVA.
- **Level Up Crew:** with a link home and a scientist aboard, crew aboard the vessel get their experience recognised as
  on recovery.

## Still to do

Apply the readings above where plan 788 differs (charge, data formula, the per-lab subject rule, 500 science cap,
store-on-board, level up crew), each value labelled `[P]` with the URL.
