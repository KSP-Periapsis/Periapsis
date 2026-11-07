# Backlog: language support

**Owner, 2026-11-02:** raised after plan 1388 found mod localization files in other languages (`ja.cfg`, `it-it.cfg`): "language support, something
we have not thought of".

**What exists.** `data/Localization/LocalizationDictionary` already holds several languages by code and resolves `#autoLOC_` keys per language, but
everything asks for `en-us` (`Ambient`, about 9 call sites name `"en-us"`). The reference install's `GameData/Squad/Localization/dictionary.cfg` holds
one language, `en-us` (the store install ships the language the player picked); mods ship many (`Localization/<code>.cfg`).

**Two halves.**
1. **Game and mod text in the player's language.** A language setting (default: the install's own language, i.e. what its dictionary holds; else
   `en-us`), every lookup through it, fallback per key to `en-us` and then to the raw text. Mods' other languages then work with no extra work.
2. **Our own interface text.** Periapsis's own strings (menus, windows, harness-visible labels) are hard-coded English. A string table of our own
   (same `#key` shape, our own key prefix) with English as the source, so translations can be added as data. Big but mechanical; a census of the
   literal strings in `godot/Scripts` sizes it.

**Also:** fonts for scripts outside Latin (Japanese, Chinese, Cyrillic) in the UI theme; number and date formats stay invariant in saves.

**Owner decisions, 2026-11-03.**
- **The language is the install's.** It is the language block name in the install's stock `GameData/Squad/Localization/dictionary.cfg` (the
  reference install holds only `en-us` and has no `settings.cfg`, so there is no setting to read). Steam downloads only the language the player picked.
- **Mods follow it.** Read each mod's block for that language, fall back per key to the mod's `en-us`, then to the raw text. The modded test copy
  has these blocks (mod files with one): `en-us` 25, `zh-cn` 22, `es-es` 19, `ru` 19, `de-de` 18, `fr-fr` 15, `pt-br` 13, `ja` 3, `it-it` 2.
- **Our own text ships in seven languages:** `en-us`, `zh-cn`, `es-es`, `ru`, `de-de`, `fr-fr`, `pt-br` (the top seven above), as our own files,
  picked by the same rule and falling back to `en-us`. Chinese and Russian need fonts with those scripts.

**Progress, plan 1466 (2026-11-04).** `data/Strings` holds 200 keys (66 from 1461 plus 134), each in all seven languages. Moved: pause menu leftovers, editor top bar,
tool rail (all 12 tools), part window sections and buttons, settings General page, start menu mods/save points/overwrite/delete prompts and difficulty notes,
the flight HUD's vessel menu and refusal messages, the resources scope button, the overlays panel. A `Txt` alias (`using Txt = Periapsis.Data.Localization.OwnText;`) heads each converted file.
**Progress, plan 1467 (2026-11-04).** 200 to 563 keys, each in all seven languages. Done: `TrackingStationView` (own literals), `KalWindow`, `MissionControlWindow`, `AlarmClockWindow`,
`CrewPanel`, `SettingsGraphicsPage`, `SettingsControlsPage`, loading step labels (`Boot`, `Boot.Loading`, `BootFlow`), `PathPicker`, `VesselEditor` notes and dialogs, `KeyMap.Display`
(key words and `Num <n>`), `CataloguePanel`, `TechTreeWindow`, `AdministrationWindow`, `ScanMapWindow`, `HubView`, `Boot.Hub`, one `UiKit` tooltip.
**Progress, plan 1468 (2026-11-04).** 563 to **836 keys**, each in all seven languages. Done: player-facing text from `sim/` that is a fixed phrase (`RevertRule` labels, titles and confirm texts,
`TrackingStationModel` filters, type and class words, info-row captions, terminate/recover texts, removal line, game date; `VesselTypes.Label`, `VesselsToolModel` situation, kind, header and distance words,
`TrackingWaypointRules.Label`, `AlarmClock.TypeLabel`, `LaunchSiteMarkers`, the control-lost messages, the chute-destroyed and missing-parts titles, quicksave messages, the Transfer tool's option and note), the
`const` texts turned into properties (read per call, so a test that compares with the property still holds), `QuickSave` refusals, `BootFlow.Mods` and `ModChoiceDialog` (all lines; singular and plural folded into one
wording with the mod list as a value), `Boot.Vessels` dialogs, the `Boot.Hub` composites (opening, picker title and line, launching, could-not-launch, save exists), `VesselEditor` composites (limits line and pills,
locked and loaded warnings, drag description, re-root, overwrite, subassembly notes and dialogs), `ManoeuvrePanel`, `MessagesWindow`, `EditorStagingColumn`, `ResourceTransferWindow`, `RecoverySummaryWindow`, the
`PartWindows` transmit warning, `KalWindow` status, `AlarmClockWindow` node line, `ScanMapWindow` statistics, `TechTreeWindow` and `AdministrationWindow` detail lines, the settings name lists (`SettingsGraphicsPage.Words`
maps `data/Settings`' English names; the data lists stay English identifiers for the harness and bug report), and the Controls page's action names (a table-key map in `SettingsControlsPage`, the catalogue in `data/`
keeps English).
**Progress, plan 1539 (2026-11-07).** 891 to **981 keys**, each in all seven languages. Done: the part window's action list (`PartActions.cs`: every label and greyed-out reason, plan 1534's "Jettison panels"; the
shared `not controlled` reason of about 60 call sites in the other `DemoFreePlaySession.*` partials is `ActionText.NotControlled`, a property: compare with it, never with a literal), `SettingsCachePage`,
`EditorActionGroupsPanel` (its group names still come from `ActionGroups.Label` in `data/`, English). `MissingKeyScan` (harness) fails `-harness settings-menu` and `-harness settings` on any control that shows a raw `#PERI_`
key; new harness checks for other windows can call it. Plan 1517's part description hover needed nothing (the text is the install's localised description). **Still left:** wheel-steering, servo, KAL, rotor, science and
grapple action labels (their own partials), `ActionGroups.Label(s)`, the rest of the literals a census still finds in `godot/Scripts` (about 300: `Boot*`, `Hub/HubController`, `Tracking/TrackingStationController`,
`Map/*` menus, `ContractsWindow`, `CraftPicker`, `CrewTransferWindow`, `EditorCrewWindow`, `TransferPanel`, `VesselsPanel`, `Updates/UpdateService`), the sim texts listed after 1468 below, and the **fonts**: not done, not
verified (Godot's default font allows system fallback; check a Chinese and a Russian UI on a machine without those system fonts, then ship a font if the fallback shows boxes).
**Progress, plan 1546 (2026-11-07).** 981 to **1183 keys**, each in all seven languages. Done: the servo, rotor, KAL, grapple, science (menu labels), repair, run-test, take, repack, crew and resource transfer
action labels and the servo, rotor and KAL part-window lines; `ActionGroups.Label(s)` (`Format`, the original's text form, stays English); `HubController`, `TrackingStationController`, `ContractsWindow`, `CraftPicker`,
`CrewTransferWindow`, `EditorCrewWindow`, `TransferPanel`, `VesselsPanel`, `UpdateService`, the facility-level toast and resume messages in `Boot`, the `Map` overlay entries and the target, node and path menus, the
manoeuvre editor's refusals. **Fonts, answered:** Godot's default font (Open Sans) holds Cyrillic; Chinese is not in it, so `godot/Data/Fonts/DroidSansFallback.woff2` (Apache-2.0, `NOTICE`) is embedded and added by `UiFonts.Install`
as a fallback of the default font. `HarnessJson.Serialize` (the sink of every scenario's report) now scans the scene and writes `missingKeysOnScreen` and `missingGlyphsOnScreen` when it finds any: grep the reports of a harness
sweep for them (run with `-language zh-cn` and `-language ru`); `PERIAPSIS_NO_FALLBACK_FONT=1` is the negative control. **Still left:** the `*Refusal` texts and science dialog texts of `DemoFreePlaySession.ScienceRun`
(tests compare them), the `Execute*` error returns, `Eva*` action labels (plan 1545 owns the EVA and SAS files), `Boot.Vessels` `BuildingName` and debug seam messages, `MapView.Station` fallback names, `TargetMenu`,
`sim/Updates` result messages, `DebugWindow`, and the sim texts listed after 1468. A census by line (not by literal) finds far fewer than 300 in the files named above once comments and logs are excluded; recount before the next slice.
**Progress, plan 1557 (2026-11-07).** 1183 to **1405 keys**, each in all seven languages. Done: the refusal and science dialog texts of `DemoFreePlaySession.ScienceRun` (compared texts are `ActionText` properties: `TooFar`,
`HoldsResult`, `ResetFirst`, `NeedsPersonOutside`, `NotEnoughRoom`, `NoData`, `NothingCarried`, `NotOutside`, `NoJetpack`, `NoChute`, `TooFastRelative`, `HatchObstructed`, `Unconscious`, `OnlyFromCrewed`; never compare with a literal),
`ScienceSituation.Words`, the `Execute*` returns a player can reach (`PartActions`, repair and repack, hire and dismiss, grapple, servo, inventory and `EditorInventory` words, construction labels and refusals), the EVA action labels and
refusals, `Boot.Vessels.BuildingName`, the map's fallback names and caption, `TargetMenu`, the navball marker names and hold tooltips (a key in the table is translated by the consumer), the RCS, brake, gear, lights and SAS tooltips,
the action-group flight messages and every `sim/Updates` message. **Developer-facing, stays English:** `DebugWindow` (Alt+F12), the `not a ...`, `invalid vessel` and `part not found` seam returns, the logs.
**Still left:** the rule texts of `sim/Science` (`ScienceModuleRules.BodyRefusal`, `ScienceUsage`, `ScienceLab` and `ScienceTransmit` refusals), `CrewTraits` level refusals, `EvaFacilityRefusal`, `HudText` messages (impact, `TargetReadout`,
`NavMarkerName` frames are done), the `LastCrewEvent` lines (harness only), `ContractGenerator.Variants` and `ContractEngine.Parameters` situation words, and the sim texts listed after 1468 below.
**Still left after 1468 (unchanged from the 1467 list below unless named above):** the sim texts built from several parts (`DemoFreePlaySession` flight messages, launch and control refusals such as `LaunchRefusal`,
`LimitViolations.Text`, `ControlRules.Refusal`, `HubFacilityRules.DisplayName`, `ManoeuvreEditing` text, the stage labels), `MissionControlWindow` detail lines and `MissionControlModel` texts, the rest of
`PartWindow`, `UpdateService`, `UiKit` leftovers, `DebugWindow` (may stay English), the KAL and alarm-clock models' own composites, and `KeyMap`-style tables outside the Controls page. A census of
`"[A-Z][a-z]+ [a-z]` literals in `sim/Presentation` and `godot/Scripts/Ui` sizes it. Texts that are plural by count were folded into a count-neutral wording or two keys (`<<1>> vessel` / `<<1>> vessels`);
Russian has three forms, so a count-neutral wording is the rule there.
**Still left after 1467:** `VesselEditor` composites (part count and mass summary, cost and violation lines, locked and missing-part warnings, gizmo drag description, hangar status line,
`parts X of Y`), `TrackingStationView` texts fed from `sim/` (filter labels, `VesselTypes.Choices`, info lines, `TrackingWaypointRules.Label`), `KalWindow` status line and `(part gone)`,
`MissionControlWindow` detail lines (the `[x]` rows, deadlines), `AlarmClockWindow` node line and `AlarmClock.TypeLabel`, `ScanMapWindow` statistics line, `BootFlow.Mods` / `ModChoiceDialog`
(button names equal their captions; set the caption only), `Boot.Vessels` dialogs, `QuickSave` constants (`QuicksaveRefused`, `QuickloadRefused` are `const`: need a property),
`Boot.Hub` composites (`Launch from the <site>`, craft picker line, `RecoverText`), `PartWindow` leftovers (`- click to put one on the ground`), `PartWindows` window notes, `TechTreeWindow`
detail lines, `AdministrationWindow` detail lines, `ResourceTransferWindow`, `ManoeuvrePanel`, `MessagesWindow`, `EditorStagingColumn`, `RecoverySummaryWindow`, `UpdateService`,
`SettingsControlsPage` action names (from `InputActionCatalog` in `data/`), the part's `GraphicsQualityRules.Names`-style lists in `data/Settings`. A translation that reuses a key by
English text must be checked for sense in each language (`kal_in` and `al_in` are two keys: "In" meant a tangent in one and a time in the other); A text
that starts with a space is a trap (the table value may be trimmed): write it without and let the caller add the space (`Boot.Hub` does).
**Older list, before 1467 (about 650 of the 868 unique godot phrases, by file literal count):** `TrackingStationView` (110), `DebugWindow` (83, developer-facing, may stay English), `UiKit` (69),
`VesselEditor` (54), `Boot` (52), `KalWindow` (51), `MissionControlWindow` (48), `KeyMap` (47; action names), `AlarmClockWindow` (46), `CrewPanel` (45), `SettingsGraphicsPage` (41),
`CataloguePanel`, `TechTreeWindow`, `HubView`/`Boot.Hub`, `ScanMapWindow`, `AdministrationWindow`, the rest of `PartWindow`, `SettingsControlsPage`, `ResourceTransferWindow`,
`ManoeuvrePanel`, `MessagesWindow`, `EditorStagingColumn`, `RecoverySummaryWindow`, `UpdateService`. Texts produced in `sim/` (stage labels, `RevertRule`, flight messages,
exceptions and logs) are a separate pass: the sim has no UI string dependency yet, so it needs `OwnText` reachable from `sim/` (it lives in `data/`, which `sim/` references).
Never move: strings a loader must byte-match, install-provided `#autoLOC` text, harness-only output.
