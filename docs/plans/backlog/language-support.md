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
