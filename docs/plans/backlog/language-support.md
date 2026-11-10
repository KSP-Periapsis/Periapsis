# Backlog: language support (what is left)

The mechanism is built (plans 1461, 1466, 1467, 1468, 1539, 1546, 1557, 1595, 1600): the game language is the install's dictionary block, mods follow it with a per-key
fallback to their `en-us`, our own text is `data/Strings/<code>.cfg` in `en-us`, `zh-cn`, `es-es`, `ru`, `de-de`, `fr-fr`, `pt-br`, and the UI font covers CJK and Cyrillic.
`-language <code>` forces a language for a harness run; every harness report lists raw keys and missing glyphs on screen. Sim code reads `OwnText` directly (the data layer has no engine).

**Still English (in rough order of how often a player meets it):**
- Flight messages of `DemoFreePlaySession` not yet moved: the science families (`ScienceTransmit`, `ScienceLab`, `ScienceRun` notes, `Scan`, `Survey`, `AsteroidGrab`, `AsteroidSample`), `Contracts` (reputation line), `Strategies`, `Debug`, `EvaHit`, and `ScienceModuleRules` body refusals.
- `MissionControlModel` detail and condition lines (the parameter rows: "Biome:", "Within ... of the site", "Crew aboard", asteroid and comet lines, `Site n of m`), contract situation words, `MissionControlWindow`.
- The rest of `PartWindow` and `PartWindowModel*` (servo, editor), `UiKit` leftovers, the KAL and alarm-clock models' composites, `FlightReportModel`, `ReputationTrend`, `RecoveryRules`, `StrategyEngine`, `SurfaceSites`, `ScanMapWindow`.
- In the editor: the part count in `<category>` names a category from the install (not translated by us), and the harness-only strings.
- `DebugWindow` and harness-only output stay English on purpose.
A census of `"[A-Z][a-z]+ [a-z]` literals in `sim/Presentation`, `sim/Career`, `sim/Contracts` and `godot/Scripts/Ui` sizes it (about 300 left in `sim/Presentation` and `sim/Contracts` together).

**Rules learned:** a text that starts or ends with a space is a trap (the table value is trimmed): write it without and let the caller add it. A count-plural text is folded into a count-neutral wording (Russian has three forms); where English output must not change, keep one key per English form (`one` and `n`). A key reused by English text must be checked for sense in each language. A `const` text that tests compare becomes a property. A key must appear as a literal `"#PERI_..."` in code (a key built from pieces is a "dead key" for `OwnTextTests`; use a `switch` of literals). Never move strings a loader must byte-match, install-provided `#autoLOC` text, or harness-only output. After a script rewrites a `.cfg`, the editor tools need the file read again before an edit.

**Not verified by a native speaker:** every translation is machine-written.
