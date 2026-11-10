# Plan 1603 task

Translate the next leftovers (science-family flight messages, strategies, EVA hit, contract reward line, Mission Control parameter and condition rows, flight report, reputation trend, recovery caption, strategy engine, alarm clock) through `data/Strings` in all seven languages, English output unchanged; fix the editor symmetry bar's placement next to the staging column.

Verify: `dotnet build sim/Periapsis.Sim.csproj` and `godot/Periapsis.Godot.csproj` (0 new warnings), `OwnTextTests`, `LanguageFallbackTests`, Data and Sim quick tiers without `PERIAPSIS_KSP_INSTALL`, `-harness editor-toolbar` (ru, zh-cn, de-de, es-es, pt-br, en-us, at 1280x720 and 1920x1080), `career-ui` (Mission Control, flight report), `pad-idle`.

## Outcome

Keys 1689 to 1981 in each of the seven languages. Builds: `sim` and `godot/Periapsis.Godot.csproj` 0 warnings, 0 errors. Tests without `PERIAPSIS_KSP_INSTALL`: Data quick tier 1325 passed (before the last keys), OwnTextTests and LanguageFallbackTests 22 passed after all keys; Sim quick tier 5963 passed, 4 skipped.

Harness (low quality, `--max-fps 30`, fresh temp saves and settings): `editor-toolbar` passed in ru, de-de, es-es, pt-br and en-us at 1280x720, and de-de and pt-br at 1920x1080; pictures read: the symmetry bar is fully visible left of the staging column (right-aligned to it below 1600 px, centred in the free space above). `career-ui` in en-us passes (recovery rows still equal `RecoverySummary.Lines()`); in ru and de-de it fails only on its English text assertions (not new); pictures read for Mission Control, recovery summary and the flight toast. Not run: `pad-idle`, es-es and pt-br editor were 1280 only for es-es (no 1920), zh-cn.

Left: see the stub. The install's own contract texts stay English (the install has only an English dictionary). Translations are machine-written.
