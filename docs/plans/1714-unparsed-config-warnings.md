# 1714: name unparsed config files at boot

**Ported from:** plan 1711 (commit 89cfa42f on `experimental-native-modssupport`), the general part only. The B9 duplicate-tank test and the modhost files stay on that branch.

## Problem

A `.cfg` that fails to parse is left out of every catalogue at boot. The only trace was a count ("N failed to parse") in the info lines, so the file that broke was not named. A broken file is still not tolerated; it is now reported with its path and the parser's message.

## Change

- `BootstrapData.UnparsedFileWarnings(ConfigDatabase)`: one warning per failed file (`RelativePath: Error`), capped at 20 with a "N more" line, appended to the warnings of the part catalogue read.
- `tests/Periapsis.Sim.Tests/UnparsedConfigWarningsTests.cs`: a broken file (unclosed node) is named with the parser's message and a good file is not; a clean database gives no warning.

## Outcome

A broken `.cfg` at boot is now one warning naming its file and the parser message (capped at 20). Verified: 0 build warnings; the new tests pass; quick tier as recorded in the task doc.
