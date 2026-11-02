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
