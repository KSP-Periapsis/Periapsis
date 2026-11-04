# Plan 1461: language support

**Source:** `backlog/language-support.md` (owner decisions 2026-11-02 and 2026-11-03, binding).

## Slices
1. **Game and mod text.** `LocalizationDictionary.ActiveLanguage` is the language block name of the install's stock
   `Squad/Localization/dictionary.cfg` (`DetectInstallLanguage`); `-language <code>` (`LanguageOverride`) or `PERIAPSIS_LANGUAGE` forces one for a
   check. Every former `"en-us"` call site (`Ambient`, the four `*Texts` classes, `PartNameResolver`, `ExperimentCatalogue`, `BiomeLookup`,
   `B9PartSwitch`, the session partials) reads it. The dictionary falls back per key to `en-us`, then the caller keeps the raw text.
2. **Our own string table.** Key shape `#PERI_<screen>_<name>`, English source in `data/Strings/en-us.cfg`; `UiText.Get(key)` with
   the same fallback. A census of literal UI strings sizes it; moved screen by screen.
3. **Translations** `zh-cn es-es ru de-de fr-fr pt-br` as `data/Strings/<code>.cfg`; a test that every language holds every key.
4. **Fonts** for Cyrillic and CJK in `UiTheme`, freely licensed, licence beside the files, named here. Saves keep invariant number and date formats.

## Checks
Harness screenshots of the main menu and a flight HUD in `ru` and `zh-cn` (`-language`).

## Outcome (2026-11-04)
- **Slice 1** (pushed): the language is the install's (`DetectInstallLanguage`); `-language <code>` or `PERIAPSIS_LANGUAGE` overrides it for a check; 9 former `"en-us"`
  call sites plus `GuiText` read `ActiveLanguage`; per-key fallback to `en-us` lives in the dictionary lookups, callers keep the raw text when nothing holds the key.
- **Slice 2:** `data/Strings/en-us.cfg` (embedded, keys `#PERI_...`, `OwnText.Get`). Census of literal English text: godot/Scripts (Harness excluded) 1,524 capitalised
  phrase literals, 868 unique; sim 2,608 (mostly exception, log and data-description text). **Moved: 66 keys** (start menu pages, pause menu, settings shell, flight data
  panel labels): about 8 % of the 868 unique godot phrases. The rest moves screen by screen in later plans; `OwnTextTests` fails on a key used in code and missing from
  the table, and on a table key nobody uses.
- **Slice 3:** the six translations, 66 keys each; `OwnTextTests.Every_language_holds_every_key` (keys and `<<n>>` markers equal to English). Machine-written by the agent, not reviewed by native speakers.
- **Slice 4:** no font file is shipped. The engine's built-in default font (Open Sans) covers Latin and Cyrillic and its built-in fallback face covers Chinese; checked with
  `-harness boot -language zh-cn|ru` and `-harness pad-idle -language zh-cn|ru` screenshots (all text rendered, no tofu). A language the built-ins cannot draw (Japanese
  kana forms, Korean) would need a committed font with its licence; none ships here. Saves already format numbers and dates invariant (`CultureInfo.InvariantCulture`).
