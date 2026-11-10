# Backlog: language support (what is left)

The mechanism is built (plans 1461, 1466, 1467, 1468, 1539, 1546, 1557, 1595, 1600, 1603, 1604): the game language is the install's dictionary block, mods follow it with a per-key
fallback to their `en-us`, our own text is `data/Strings/<code>.cfg` in `en-us`, `zh-cn`, `es-es`, `ru`, `de-de`, `fr-fr`, `pt-br`, and the UI font covers CJK and Cyrillic.
`-language <code>` forces a language for a harness run; every harness report lists raw keys and missing glyphs on screen. Sim code reads `OwnText` directly (the data layer has no engine).

**Plan 1604 finished the list the earlier slices kept (contract engine texts, strategy effect lines, Administration and Astronaut Complex composites, crew role and status words, survey telescope fallbacks, KAL refusals, the part window, launch site names, the scan map window, the career bar, the science archive, the building info panel, the tech tree header). What is still English, all small:**
- Resource names in the part window and the stage resource rows (`ElectricCharge`, `SOLID FUEL`: `ResourceRows.Caption` builds them from the id; the install's own resource display names are the better source).
- Science situation and biome words in the science archive group titles (`ScienceSituation.Words()`, `BiomeWords`), the crew flight log's event names in the Astronaut Complex detail, and any other label that shows an enum's `ToString()`.
- The extra words that fill an install contract title (`orbital`, `surface`, `satellite`, the compound "and" in `ContractGenerator`), and the `Gains:`-style lead of an install strategy text.
- The install's own contract texts ("Available Contracts", briefings, strategy names) are English when the install has no dictionary for the language (not ours to translate).
- In the editor: the part count in `<category>` names a category from the install (not translated by us), and the harness-only strings.
- `DebugWindow` and harness-only output stay English on purpose.
A census of `"[A-Z][a-z]+ [a-z]` literals in `sim/Presentation`, `sim/Career`, `sim/Contracts` and `godot/Scripts/Ui` finds what is left; look at a harness picture in `ru` before trusting a census.

**Rules learned:** a text that starts or ends with a space is a trap (the table value is trimmed): write it without and let the caller add it. A count-plural text is folded into a count-neutral wording (Russian has three forms); where English output must not change, keep one key per English form (`one` and `n`). A key reused by English text must be checked for sense in each language. A `const` text that tests compare becomes a property. A key must appear as a literal `"#PERI_..."` in code (a key built from pieces is a "dead key" for `OwnTextTests`; use a `switch` of literals). Never move strings a loader must byte-match, install-provided `#autoLOC` text, or harness-only output. After a script rewrites a `.cfg`, the editor tools need the file read again before an edit. Code must not compare a displayed word (`row.Status == "Available"`) once the word is translated: compare the enum, or the same lookup. A harness check compares against an `OwnText` key (the words before the first value), never an English literal (`CareerUiCheck.Before`). Put new keys at the top of the language block, not at the end (another branch appends there).

**Not verified by a native speaker:** every translation is machine-written.
