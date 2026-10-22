# 511 task - EVA store data, duplicates discarded

1. Remove the boarding refusal for a carried duplicate in `FindBoardTarget`.
2. Discard duplicates in `MoveBoardingData` and `StoreCarriedData`; post a count message.
3. Update `Science418Tests` to the new rule.
4. Targeted tests: Science418, Science405, InventoryEditorFlight447. Done: 42 of 42.

Acceptance: boarding with a subject the pod already holds succeeds, the pod keeps one copy, the person carries none.
