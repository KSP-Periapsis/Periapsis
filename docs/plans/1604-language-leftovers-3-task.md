# Plan 1604 task

Translate the last known leftovers (contract engine texts, strategy effect lines, Administration and Astronaut Complex composites, crew role and status words, survey telescope fallbacks, KAL refusals, the part window, launch site names, the scan map window and a few tooltips) through `data/Strings` in all seven languages, English output unchanged; make the `career-ui` harness's text assertions language-independent.

Verify: `dotnet build sim/Periapsis.Sim.csproj` and `godot/Periapsis.Godot.csproj` (0 new warnings), `OwnTextTests`, `LanguageFallbackTests`, Data and Sim quick tiers without `PERIAPSIS_KSP_INSTALL`, `-harness career-ui`, `editor-toolbar` and `pad-idle` in ru, zh-cn and es-es (es-es also at 1920x1080), read the pictures for English leftovers, raw keys, missing glyphs and overflow.

## Outcome

Keys 1981 to about 2380 in each of the seven languages (a `#PERI_l4_` block at the top of each table). Reading the ru, zh-cn and es-es pictures found more than the stub listed, and those were fixed too: the career bar's captions and tooltips, the Astronaut Complex window (title, section heads, Hire and Dismiss), the science archive window and its header, the building info panel (level, cost, Upgrade), the tech tree header, the crew panel and the part window's crew lines (trait, courage, stupidity, helmet, lamp, the level text), the parachute phase word. A regression the translation would have caused is fixed: the Astronaut Complex dimmed every row whose status was not the English word "Available".

Builds: `sim` and `godot/Periapsis.Godot.csproj` 0 warnings, 0 errors. Tests without `PERIAPSIS_KSP_INSTALL`: Data quick tier 1325 passed, 4 skipped; Sim quick tier 5974 passed, 4 skipped (run once before the last two small edits, the crew level text and the crew panel; a targeted run covered them afterwards); OwnTextTests and LanguageFallbackTests 22 passed.

Harness (low quality, `--max-fps 30`, `--audio-driver Dummy`, fresh temp saves and settings): `career-ui` passed in ru, zh-cn and en-us (its text checks now compare against `OwnText` keys); `editor-toolbar` passed in ru, zh-cn and es-es at 1280x720 and es-es at 1920x1080; `partwindow` in ru and zh-cn passed after the chute checks were made language-independent; `pad-idle` ran in ru, zh-cn and es-es. Pictures read for English leftovers, raw keys, missing glyphs and overflow: none of the first two; one overflow found and fixed (the ru "Transfer crew" button was 8 px too wide, the ru text is shorter now).

Left: see the stub (resource names, science situation and biome words, the words that fill an install contract title). The install's own contract texts stay as the install gives them. Translations are machine-written.
