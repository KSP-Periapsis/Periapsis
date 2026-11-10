# Plan 1604: language support, slice 8 (the last leftovers)

**Branch:** `1604-language-leftovers-3`. Task doc: `1604-language-leftovers-3-task.md`. Stub: `backlog/language-support.md` (removed by this plan when nothing is left). Continues plans 1600 and 1603. Owner (2026-11-10) asked for the known language leftovers to be fixed; no approval stop.

## Problem

After plan 1603 a player in a non-English language still read English in: the contract engine's refusals, notes and condition words (a test part's "needs: ..., now ...", a build contract's missing items, a survey waypoint's "km from the site", an orbit contract's "periapsis ok / off"), the strategy effect lines ("x % of the funds becomes reputation"), the Administration and Astronaut Complex composite lines ("In hand: ... funds", "next hire"), the crew role and status words (also in the recovery crew line), the survey telescope fallbacks, the KAL refusals, the part window (the status lines of a part in flight, the editor rows of servos, rotors, KAL, inventory, fairings, flags and crossfeed, the power lines), the launch site names, the scan map window's labels and tooltips, and a few tooltips of other windows (Close, the delta-v handles, the tech tree toolbar, the catalogue size filter, the KAL part and field choosers, the contract type filter). The `career-ui` harness checked English literals, so it failed in ru and de-de.

## Change

- `data/Strings`: 1981 to about 2280 keys (the `#PERI_l4_` block at the top of each language table), each in all seven languages (count-plural texts keep one key per English form; ru folds the count).
- Sim, through `OwnText` as plans 1600 and 1603: `ContractEngine` (`.cs`, `.Parameters.cs`, `.Config.cs`), `ContractGenerator.Variants`, `ContractArea`, `ContractTargets`, `StrategyDescriber` (`StrategyTexts.cs`), `AdministrationModel`, `AstronautComplexModel`, `CrewTraits.RoleWord` (new: the display word; `TraitName` stays English for install lookups), `PartWindowModel` (`.cs`, `.Editor.cs`, `.Servos.cs`, `.Inventory.cs`), `PartPowerLines`, `ParachuteSafety`, `SurfaceSites` (the site label is a key, `Label` reads it), the survey telescope fallbacks, the KAL and science-run refusals.
- Head: the scan map window, the part window tooltips, `UiKit` and the other Close buttons, the delta-v handle, tech tree toolbar, catalogue size filter, KAL window choosers and the Mission Control filter. The scan map no longer tests its status text for the English word "Saved" (it compared the whole text with the saved-text key).
- `career-ui`: the text assertions compare against `OwnText` keys (the words before the first value), not English literals.
- Left English on purpose: `DebugWindow`, harness-only output, the install's own texts, the values a loader or a contract expression must match (`ConfigContracts` kerbal status words, crew flight-log event names), the extra words that fill an install contract title (`orbital`, `surface`, `satellite`, the compound "and").
- English wording is unchanged; the English-comparing tests still hold.
