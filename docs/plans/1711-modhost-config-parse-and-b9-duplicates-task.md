# 1711 task: modhost config parse failures and B9 duplicate tank types

Plan: `1711-modhost-config-parse-and-b9-duplicates.md`.

## Blocks
- [x] Find the three unparsed files (`ConfigDatabase625Tests`, Modded copy test, output "failed:" lines) and why (brace depth per file, comments stripped).
- [x] Check the parser against the format spec (docs/01 §2 to §10): no rule for an open node at end of file; surplus `}` only. Parser unchanged.
- [x] Find the B9 "already exists" cause: the three names are the only unconditional cross-file duplicates; the DLL run prints exactly those three.
- [x] Boot names each unparsed file (`BootstrapData.UnparsedFileWarnings`), with a unit test.
- [x] B9 DLL test asserts the exact three names.
- [x] Quick tier: `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: three `Passed!` lines (Data 1349, ModHost 48, Sim 6178 + 1 skipped, 0 failed).
- [x] 0 new build warnings: `godot/Periapsis.Godot.csproj --no-incremental` 0 warnings (it builds sim); test logs show 0 `warning CS`.
- [x] Targeted: the B9 DLL test with the corpus (3 passed, names exactly LFO, LiquidFuel, Xenon); `ConfigDatabase625Tests` with the corpus (7 passed).
- [x] Build `godot/Periapsis.Godot.csproj`: succeeded.

## Runs
Install copy: `C:/tmp/ksp1711` (robocopy of the owner's `KSP-modtest`, 8.06 GB). Set `PERIAPSIS_KSP_INSTALL` and `PERIAPSIS_MOD_CORPUS` to it.
The B9 test needs `PERIAPSIS_MOD_CORPUS` (without it the test is Skipped, not passed). Its exceptions before this change: the same three lines.
A first quick-tier run with `PERIAPSIS_KSP_INSTALL` set to the copy failed 6 `ChuteWobble329Tests` on a missing `PartDatabase.cfg` (the copy has none, plan 1691's corpus note). Without the variable the same tests pass; the clean run is the one above.
