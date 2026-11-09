# Plan 1595: language support, slice 5 (flight readout, target and launch-window text, facility names)

**Branch:** `1595-language-support`. Task doc: `1595-language-support-task.md`. Stub: `backlog/language-support.md` (the open list moved into this plan's Outcome and a smaller stub).

## Where the feature stands

The owner's decisions of 2026-11-03 are built, by plans 1461 and after:

- **Game language** = the block name in the install's stock `GameData/Squad/Localization/dictionary.cfg` (`LocalizationDictionary.DetectInstallLanguage`, `SelectActiveLanguage`; the reference install holds `en-us` only). `-language <code>` and `PERIAPSIS_LANGUAGE` force one for a check.
- **Mods** follow it: every mod's `Localization` block of that language is merged into the dictionary, and a key a mod has only in `en-us` falls back per key to `en-us`, then to the raw text (`LanguageFallbackTests`).
- **Our own text** is `data/Strings/<code>.cfg` in the seven languages `en-us`, `zh-cn`, `es-es`, `ru`, `de-de`, `fr-fr`, `pt-br`, read through `OwnText.Get` with `en-us` behind it; `OwnTextTests` checks every language holds every key with the same `<<n>>` markers and that no key is dead.
- **Fonts:** the theme font plus the bundled CJK fallback (`godot/Data/Fonts`, plan 1546); `MissingKeyScan` writes `missingKeysOnScreen` and `missingGlyphsOnScreen` into every harness report.

So this plan has no new mechanism to build; it takes the next slice of the "still left" list.

## Problem

The flight HUD still showed English in the speed frame tag and caption (`srf`, `SURFACE VELOCITY`), the situation line (`Landed, Grasslands`, `Flying low over Shores`), the apsis line, `TWR`, the suicide-burn and landing readout, the target readout (`TARGET  Name`, `rel`, `closing`, `CLOSEST ... in`, `RANGE ... to go`), the launch-window readout beside a target (`LAUNCH IN`, `plane`, `phase`), the SAS/RCS `ON`/`OFF`, the flight messages (`Gear:`, `Impact`, `Crew lost`, `Quicksave failed`, `Quickloaded`, `Loaded`) and the space-centre facility names.

## Change

- `data/Strings`: 1426 to 1498 keys (prefix `hudt_`), each in all seven languages.
- `sim/Presentation/HudText`: every phrase above reads `OwnText`; numbers stay invariant-formatted and are passed as values; `QuickloadedMessage` became a property (was `const`) and `LoadedMessage` is new (`Boot.Hub` had a literal).
- `sim/Presentation/HubFacilityRules.DisplayName` and `EditorNotice` read keys.
- English wording is unchanged, so the existing English-comparing tests still hold.
- `OwnTextTests` gains a zh-cn and ru "translated, not copied" test for `#PERI_hudt_`.

## Not done (stays in the stub)

`DebugWindow` (developer window), rule texts of `sim/Science`, `CrewTraits`, `EvaFacilityRefusal`, `DemoFreePlaySession` flight messages built from several parts, `LaunchRefusal`, `LimitViolations.Text`, `ControlRules.Refusal`, `ManoeuvreEditing` text, stage labels, `MissionControlWindow` and `MissionControlModel` detail lines, the rest of `PartWindow`, `UiKit` leftovers, contract situation words. A census of `"[A-Z][a-z]+ [a-z]` literals in `sim/Presentation` and `godot/Scripts/Ui` sizes it. Translations are machine-written and not reviewed by native speakers.

## Outcome

See the task doc.
