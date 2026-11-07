# Plan 1539: language support, next slice (part action list, cache page, action groups, missing-key check)

**Branch:** `1539-language-support-next`. Task doc: `1539-language-support-next-task.md`. Stub: `backlog/language-support.md`.

## Problem

After plans 1461 to 1468 the part window's action list (`PartActions.cs`: every label and greyed-out reason, including plan 1534's "Jettison panels"), the Settings cache page and the editor's Action Groups panel were still hard-coded English, and nothing checked that a control on screen never shows a raw `#PERI_` key.

## Change

- `data/Strings`: 90 keys more (891 to 981 in each of the seven languages): `act_*` (part actions and reasons), `cache_*`, `ag_*`.
- `sim/Presentation/ActionText.cs`: the reason shared by about 60 call sites (`not controlled`, in `PartActions`, Crossfeed, Grapple, Kal, Modules, PartSwitch, Rotors, ScienceRun, ScienceTransmit, Servos, Transfer, Contracts) and the deploy and retract labels per deployable kind. Read per call; the one equality check on it (`PartActions` turning `not controlled` into `board the craft to use this` for a person outside) compares with the property.
- `PartActions.cs`, `SettingsCachePage.cs`, `EditorActionGroupsPanel.cs` read their text from the table (`Txt` alias).
- `godot/Scripts/Harness/Common/MissingKeyScan.cs`: walks a node tree for text, tooltip or placeholder that still shows a `#PERI_` key; `-harness settings-menu` (whole settings window) and `-harness settings` (cache page) fail on one.
- Tests: `ActionTextTests` (shared texts are table texts, every deployable has differing deploy and retract labels). The existing `OwnTextTests` already checks every key in every language, every `<<n>>` marker, and no dead key.

## Not done (stays in the stub)

The sim composites listed there as left after 1468 except the part action list, the rest of `Godot/Scripts` literals (a census still finds about 300 across `Ui`, `Boot`, `Hub`, `Tracking`, `Map` and `UpdateService`), `ActionGroups.Label` and other install-style name lists in `data/`, wheel-steering and servo/KAL/rotor/science action labels, and the font question for Chinese and Russian (Godot's default font allows system fallback; not verified on a machine without CJK fonts).

## Outcome

See the task doc.
