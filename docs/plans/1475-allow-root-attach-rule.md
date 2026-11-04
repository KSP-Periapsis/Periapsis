# 1475 - allowRoot: some parts cannot be the first part

Owner request (2026-11-04, pre-approved): "not all parts can be root parts (or first part), and I think we are missing that rule from the editor."

## Evidence

`attachRules` has an optional eight-field form. The order is the game's `AttachRules` constructor and the public part.cfg documentation: `stack, srfAttach, allowStack, allowSrfAttach, allowCollision, allowDock, allowRotate, allowRoot`.

| Install | five fields | eight fields | eight fields with allowRoot = 0 |
|---|---|---|---|
| reference install (`GameData`, 571 parts with the key) | 565 | 6 | 6 |
| mod copy `KSP-modtest` (1505 parts with the key) | 1499 | 6 | 6 |

The six are the same in both (the mod copy adds no part with the key in another form): `Squad/Parts/Wheel/LandingGear/` `GearExtraLarge`, `GearFixed`, `GearFree`, `GearLarge`, `GearMedium`, `GearSmall`, all `attachRules = 1,1,1,1,1,0,0,0`. No config has a six- or seven-field form.

The original's own wording is in `Localization/dictionary.cfg`: `#autoLOC_124050 = Cannot be the first part on a vessel`. Ours is `#PERI_ed_cannot_be_the_first_part` (same English, translated in the other six languages).

## What changed

- `PartDefinition.AllowRoot` (data layer): the eighth field of `attachRules`; true when the key has fewer than eight fields, so every five-field part and a part with no key stay allowed. `PartDefinition.ParseAllowRoot(raw)` is the one parse. The existing five-element `AttachRules` array is unchanged.
- First part: `EditorPlacementController.Pick` (catalogue row) and `PickSubassembly` refuse a part with `AllowRoot == false` while the craft is empty. Nothing is placed or held; the editor's status line says why (`Refused` event, the same one the part-count limit uses).
- New root: `EditorAssemblyDraft.WhyNotRoot(entryId, definition)` and `ReRoot(newRootId, definition)` take the catalogue lookup and refuse such a part (the Re-root tool's status line shows the reason). Without a lookup the old behaviour stays (the draft alone does not know the catalogue), and `VesselEditor.ReRootOn` always passes it.
- Other ways the root could change: none. Picking up the root takes the whole craft, and a craft loaded from a file keeps its stored root (a file the original game saved cannot have a gear as root; one from elsewhere is not second-guessed).
- Text: one key in seven languages.

## allowDock and allowRotate (fields six and seven)

Not read, not enforced. Only the six gears carry 0 in them, and the install data does not say what a 0 should stop in the editor: the owner asked for the root rule only, and the editor already rotates and docks gears by node kind (plan 633's gear twins turn gears deliberately). Enforcing a guessed meaning could remove behaviour the owner has reviewed, so nothing is done until an owner observation gives the original's behaviour. If wanted later, `ParseAllowRoot` is the model for a sibling parse.

## Tests

- `tests/Periapsis.Data.Tests/AttachRulesAllowRootTests.cs`: the parse (five, seven, eight fields, spaces, `False`, empty, null) and a definition carrying it with the first five rules intact.
- `tests/Periapsis.Sim.Tests/EditorAllowRootTests.cs`: a gear under a pod is refused as new root with the catalogue, `ReRoot` does nothing, the pod stays root.
- Harness `editor-tools` (new step `AddToolsAllowRoot`): `GearFixed` picked from the catalogue on an empty craft is refused (no entry, nothing in hand, the status line carries the message, the stock part reads `AllowRoot == false`), then `Mark1Cockpit` still goes on as the first part.
