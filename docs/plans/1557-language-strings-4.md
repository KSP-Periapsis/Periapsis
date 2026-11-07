# Plan 1557: language support, strings slice 4 (refusals, science dialog, EVA, repair, construction, navball, updater)

**Branch:** `1557-language-strings-4`. Task doc: `1557-language-strings-4-task.md`. Stub: `backlog/language-support.md`.

## Problem

After plan 1546 the player still saw English in the refusal texts of the science, EVA, repair, inventory and construction actions (`DemoFreePlaySession.ScienceRun` and the `Execute*` returns), the science dialog, the EVA action labels, the revert building name, the map's fallback names, the target menu, the navball marker names and hold tooltips, the flight buttons' tooltips, and the updater's result messages.

## Change

- `data/Strings`: 1183 to 1405 keys, each in all seven languages (prefixes `ref_`, `sci_`, `sd_` (science dialog), `sit_` (science situations), `eva_`, `rep_`, `sas_`, `crew_` (hire, dismiss, report), `inv_`, `con_` (construction), `nav_`, `ag_msg_`, `building_`, `tm_`, plus `act_`, `hud_`, `map_`, `upd_` additions).
- Compared texts are properties of `ActionText` (`TooFar`, `HoldsResult`, `ResetFirst`, `NeedsPersonOutside`, `NotEnoughRoom`, `NoData`, `NothingCarried`, `NotOutside`, `NoJetpack`, `NoChute`, `TooFastRelative`, `HatchObstructed`, `Unconscious`, `OnlyFromCrewed`); code that compared a literal (`CrewReport`, `CrewPanel`) and the tests that compared one now use them.
- `sim/Presentation`: `ScienceRun` (refusals, messages, dialog buttons, footer, value lines, info lines), `AsteroidSample` and `CrewReport` reasons, `Eva` (action labels, refusals, hatch message), `PartActions` execute returns, `Breakage` (repair refusals, kit line, message), `CrewExperience` (repack, SAS, hire and dismiss), `Grapple`, `Servos`, `Inventory`, `EvaConstructionGates` (labels, status, refusals), `ActionGroups` messages; `sim/Inventory/EditorInventory` (refusal words, summary); `sim/Science/ScienceSituation.Words`; `sim/Updates` (every check, download and install message); `HudText.NavMarkerName`.
- `godot/Scripts`: `Boot.Vessels.BuildingName`, `MapView` fallback names, focus name and caption, `MapView.Station`, `MapView.Target`, `TrackingStationController`, `TargetMenu`, `NavballSymbols` (marker names; hold tooltips are keys the consumer translates), `FlightReadouts` (RCS, brake, gear, lights and SAS tooltips; the Up hold tooltip showed its raw key before), `CrewPanel`.
- Counts folded into count-neutral wording (`repair kits needed: 2, carrying 1`, `Stored data, results: 3, 12 Mits`, `Duplicate results discarded: 2`).
- Checks: `OwnTextTests` gains a zh-cn and ru "translated, not copied" test for the plan's prefixes; the key, marker and dead-key checks cover the rest. Harness checks that compared an English label (target menu, `MessagesCheck`, map focus names) read the key.

## Not done (stays in the stub)

`DebugWindow` (developer window, Alt+F12; stays English), the `not a ...`/`invalid vessel`/`part not found` returns of `PartActions` and other debug seams, `Boot.Vessels` log lines, the rule texts of `sim/Science` (`ScienceModuleRules.BodyRefusal`, `ScienceUsage`, `ScienceLab`, `ScienceTransmit` refusals), `CrewTraits` level refusals, `EvaFacilityRefusal`, `HudText` messages (impact, `TargetReadout`), the `LastCrewEvent` lines (read only by the harness), and the sim texts listed after plan 1468.

## Outcome

See the task doc.
