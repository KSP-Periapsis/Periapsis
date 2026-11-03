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
