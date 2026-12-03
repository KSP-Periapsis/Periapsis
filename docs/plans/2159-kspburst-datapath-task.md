# 2159 task: KSPBurst runs no compile, `Application.dataPath` is a real path

Plan: `2159-kspburst-datapath.md`. Branch `2159-kspburst-datapath`. Done in one pass (owner approved implementing).

## Steps

1. [x] `NativeModLoader.ToolchainAssemblies` (`KSPBurst`); `StartAddons` and `RunPostLoadHooks` skip it.
2. [x] `Application.dataPath` from `ModWriteOverlay.DataPath()` (`<root the mods see>/KSP_x64_Data`, forward slashes), wired in `GameHooks`.
3. [x] Tests: `ApplicationDataPathTests` (quick), `KspBurstToolchainTests` (corpus; fails without the set, passes with it).
4. [x] Delete the known-bugs entry; update the `000_KSPBurst` row; regenerate `docs/43-mod-compatibility.md`.

## Verification

Boot harness (`-harness boot`, standard 60-entry list, modded install read only, fresh `-saves` under `C:\tmp\2159-runs`):

| log line count | before | after |
|---|---|---|
| `[KSPBurst]` lines | 1 | 0 |
| `UriFormatException` | 1 | 0 |
| lines with `Exception` | 80 | 75 |
| `WARNING` lines | 92 | 90 |

Option (a) alone (real `dataPath`, addon still started) was also run: 4 `[KSPBurst]` warnings, the native `bcl.exe` was started and failed.
No file in the modded install is newer than the start of the "after" run.

Tests: quick tier plus the ModHost native tests with `PERIAPSIS_MOD_CORPUS`: Data 1395, Sim 6354, ModHost 672 passed, 0 failed.
`godot/` built with `--no-incremental`: 0 warnings, 0 errors.
