# Plan 1595 task

Move the fixed phrases of `sim/Presentation/HudText` (speed tag and caption, situation line, view mode names, apsis and TWR lines, suicide-burn lines, launch-window lines, target readout, range line, ON/OFF, flight messages) and `HubFacilityRules` (facility names, editor notice) into `data/Strings` in all seven languages; `HudText.QuickloadedMessage` becomes a property and `LoadedMessage` replaces the literal in `Boot.Hub`.

Verify: `dotnet build Periapsis.sln` and `godot/Periapsis.Godot.csproj` (0 warnings), `OwnTextTests`, quick tier, `HudText*`, `FlightMessageText*`, `Hub*` tests, `-harness pad-idle -language zh-cn` and `-language ru` (no `missingKeysOnScreen`, no `missingGlyphsOnScreen`, screenshot read).

## Outcome

Keys 1426 to 1498 in each of the seven languages (prefix `hudt_`). Builds: `Periapsis.sln` (`--no-incremental`) and `godot/Periapsis.Godot.csproj` 0 warnings, 0 errors. Quick tier: Data 1327 passed, Sim 5953 passed (1 skipped), run with `PERIAPSIS_KSP_INSTALL` set so install-backed tests ran too (52 min on a loaded machine). `OwnTextTests` and `LanguageFallbackTests` 20 of 20 after the last string edit; the new zh-cn and ru "translated, not copied" test passes.

Harness: `-harness pad-idle -language zh-cn`, `ru` and `de-de` (low quality, `--max-fps 30`, fresh temp saves and settings): no `missingKeysOnScreen`, no `missingGlyphsOnScreen`; screenshots read. CJK and Cyrillic draw through the bundled fallback font. The first ru picture showed the speed caption ("СКОРОСТЬ ОТНОСИТЕЛЬНО ПОВЕРХНОСТИ") running into the speed value; the ru, de, es and pt captions were shortened to fit the width of the English one and de was re-photographed. Not re-photographed: es, fr, pt (strings fit by length against English).

Seen and left (stub): the stage list rows (`Stage 7`) and `VERTICAL VELOCITY` are still English; in ru the tool rail's "Карта сканирования" and "Данные сканирования" are wider than the rail (plan 1546's text, not changed here). Plural, three-form Russian counts are not touched by this slice. Translations are machine-written, not reviewed by native speakers.
