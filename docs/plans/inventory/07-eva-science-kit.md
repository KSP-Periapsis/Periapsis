# Inventory step 7: EVA science kit and the "EVA Science" button

**Status:** DONE (plan 451, 2026-10-21, see `../451-inventory-kits-pickup.md`). Roadmap: [`README.md`](README.md). Depends on step 5. Plan 438 left this button out: "the kit item and a kerbal inventory are not modelled".

## Goal

A person outside who carries an `evaScienceKit` gets an "EVA Science" button in the crew window that runs the `evaScience` experiment.

## What is known `[C]`

- Item `evaScienceKit`: mass 0.015, volume 5, `stackableQuantity = 4`, cost 150, `TechRequired = miniaturization`, entry cost 1500 (`Parts/Cargo/ScienceKit/evaScienceKit.cfg`).
- The kerbal's `ModuleScienceExperiment` `evaScience`: `requiresInventoryPart = True`, `requiresEVASituation = True`, `rerunnable = True`, `resettable = True`, `resettableOnEVA = False`, `resourceToReset = Supplies`, `resourceResetCost = 5`, `xmitDataScalar = 1`, `dataIsCollectable = True`, `hideUIwhenUnavailable = True`, `availableShielded = False`; actions "Perform EVA Science", "Discard EVA Science Report", "Review EVA Science Report".
- `ScienceDefs.cfg` `evaScience`: `baseValue = 25`, `scienceCap = 25`, `dataScale = 1`, `requireAtmosphere = False`, `requireNoAtmosphere = False`, `situationMask = 63`, `biomeMask = 0`; one default result text.
- The module's name `requiresInventoryPart` says an inventory part (the kit) is required; which part satisfies it and whether the kit is consumed: not in the bytes (`[H]`, observation 5 and 6). The `Supplies` cost of 5 on reset: not consumed on EVA (`resettableOnEVA = False` `[C]`).

## Design

- **Requirement.** The experiment is available when the person's inventory holds an item of the kit (the only part whose cfg names the experiment in its description `[H]`: found by the owner's observation); otherwise the button is disabled with the reason "needs an EVA science kit" (plan 438 pattern).
- **Run.** Reuses plan 438's `RunEvaExperiment` over the person's own `evaScience` module, with the science definitions of `docs/33` (`baseValue = 25`, cap 25 `[C]`). Careers and facility gating: same as other EVA experiments; nothing extra `[H]`.
- **Button.** One more entry in `CrewPanel` next to Plant flag, EVA report and Take surface sample.
- **Kit use.** Not consumed (`[H]`) until observation 5.
- **Discard and review actions** as the other experiments'.

## Checks

1. Without a kit: button disabled with the reason; with a kit in the inventory: enabled and a run yields a 25-capped result in a valid situation (hand-worked from `baseValue`/`scienceCap`).
2. Remove the kit in flight: the button disables at once.
3. `requiresEVASituation`: the button is not offered inside a vessel.
4. Regression: plan 438 buttons unchanged.

## Risks

- The consumption and the Supplies rule are guesses: kept in one function and labelled `[H]`.
