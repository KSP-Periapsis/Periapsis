# 529 - the inflatable heat shield: inflate and deflate in the editor, deflated by default

**Branch:** `529-inflatable-shield-retract`

Owner report 2026-10-23: the 10 m shield "is still not retractable"; later it launched inflated.

## Config (`InflatableHeatShield`, `ModuleAnimateGeneric`)

`isOneShot = false`, `endEventGUIName = Deflate Heat Shield`, but **`disableAfterPlaying = true`**: once played the module is disabled, so in flight the part inflates once and never deflates (as the original, plan 193). Flight behaviour is unchanged.

## Owner decisions (2026-10-23)

1. Whatever flight allows, the shield must be inflatable and deflatable in the **editor** (plan 521's open/closed row and the deploy preview). Launch state stays deflated unless the player sets otherwise.
2. The default (editor and launch) must be deflated, as the original. The model is stored inflated, so a craft with no saved `animTime` showed it inflated.

## Change

- `AnimateGenericDeploy.IsEditorOpenable` no longer excludes one-shot parts: the row and preview apply.
- `CraftDeployStates.ForLaunch`: a one-shot part with no saved `animTime` gets its closed-end state (`ClosedPositionOf`, 0 here), so flight draws it deflated.

## Tests

`InflatableShield529Tests` (install-backed): editor row, default deflated, "Closed at launch", `Extended` choice; a craft with no `animTime` launches Retracted. `ServiceBay521Tests` updated: only engines/grapples lack the row.

## Outcome

See the merge commit; flight one-shot behaviour is deliberately unchanged.
