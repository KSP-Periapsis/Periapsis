# 539 - A refused science action keeps its short label

**Owner report (2026-10-23):** on a second science part of the same type, when the vessel already holds that experiment's data on another part, the run button carries a long "You already have a ... from ... aboard" text that does not fit the button.

## Cause

`PartWindowActionRow.Text` was `Label + " (" + DisabledReason + ")"` for a disabled action. The duplicate-subject refusal (plan 418) is a sentence, so it became part of the button. Plan 535 already puts the reason in the tooltip.

## Change

- `PartWindowActionRow.Text` is the label alone; the reason is the tooltip (the button is greyed).
- `UiKit.ActionButton` also ends a label that is still too long with an ellipsis (`TextOverrunBehavior.TrimEllipsis`, beside `ClipText`), a general guard.
- Harness `partwindow` measures every action button of the pod window (text width against rect), checks that a model action's text is its label, and that a very long label is clipped without widening the button.

## Outcome

See the harness report `partwindow` (checks "pod alone: ...", plan 539).
