# science-lab-bonuses.md - What the lab still lacks

**Status:** STUB (2026-10-31), left by plan 788 (`docs/plans/788-science-lab.md`).

- `SurfaceBonus = 0.1`, `ContextBonus = 0.25` and `homeworldMultiplier = 0.1` are read and unused: the data states neither what each multiplies nor how they combine (`docs/33` section 11 `[H]`). Needs an owner reading of the lab's rate landed, in orbit and at the home body (`Q-33-lab`).
- The lab's own `RESOURCE_PROCESS` draw is taken as additive to `powerRequirement` while researching (`[H]`); the trigger is unstated.
- A subject is accepted once per lab (`#autoLOC_239150`), and the 750 Mits `dataStorage` is the container's only limit; neither is enforced beyond the container rules.
- The window shows the lab's status line only through the existing info lines; a "sending" line for the lab's own transmission is not added.
