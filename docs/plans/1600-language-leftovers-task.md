# Plan 1600 task

Translate the leftovers listed in the plan (editor chrome, stage rows, rail labels, sim refusals and flight messages) through `data/Strings` in all seven languages, English output unchanged.

Verify: `dotnet build Periapsis.sln` and `godot/Periapsis.Godot.csproj` (0 new warnings), `OwnTextTests`, `LanguageFallbackTests`, quick tier without `PERIAPSIS_KSP_INSTALL`, targeted facility, transfer, manoeuvre, staging and crew tests, `-harness editor-toolbar`, `pad-idle` and `map` with `-language ru` and `zh-cn` (screenshots read for English, raw keys, missing glyphs, overflow).

## Outcome

Keys 1498 to 1689 in each of the seven languages. Builds: `sim` and `godot/Periapsis.Godot.csproj` (`--no-incremental`) 0 warnings, 0 errors. Tests run without `PERIAPSIS_KSP_INSTALL`: Data quick tier 1325 passed (4 skipped, includes `OwnTextTests` with the new plan-1600 "translated, not copied" test and `LanguageFallbackTests`); Sim quick tier 2721 passed (3 skipped) before the last small edits, plus the targeted MissionControl, Facilit, EditorStaging, Transfer, Manoeuvre, ScienceRules and CrewTraits tests 398 passed (32 skipped = install-backed).

Harness (low quality, `--max-fps 30`, fresh temp saves and settings, 1280x720): `editor-toolbar` with ru, zh-cn and fr-fr (passed; pictures read), `pad-idle` with ru and zh-cn, `map` with ru; no `missingKeysOnScreen` or `missingGlyphsOnScreen` in any report. First ru editor picture showed the staging hint widening the staging column off screen and the symmetry bar and sort box growing; fixed by wrapping the hint and shortening the ru words (Радиал., Зеркало, Прив., Оси: лок., Симм., цена, ВЕРТ. СКОРОСТЬ). The ru scan labels are now "Скан-карта" and "Скан-данные" (es, pt and fr scan labels shortened the same way); they fit the rail in the ru pad-idle and map pictures. Flight stage rows ("Stage 7") and the warp bar (WARP, PHYS) also read keys now.

Left: see the stub (flight messages of the science families, MissionControl detail and condition lines, PartWindow rest, UiKit leftovers, KAL and alarm models). The symmetry bar's state text (`x1, snap 8`) is partly covered by the staging panel at 1280 px in every language, English included (not new). Translations are machine-written, not reviewed by native speakers. Not photographed: de-de, es-es, pt-br editor screens (strings checked by length against the ru and fr ones).
