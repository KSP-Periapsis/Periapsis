# 198-cross-platform-paths.md — Windows-only paths and tools get their macOS/Linux counterparts

**Status:** DONE (2026-10-12). `.sh` twins for the four analysis tools; per-OS saves root; per-OS docs.
**Branch:** `198-cross-platform-paths`
**Fixes:** known-bugs "Windows-only code paths (ADR-015)" (all six rows).

## Goal

Under ADR-015, every remaining Windows-only spot from plan 188's audit has a macOS/Linux counterpart, and the docs
name the real path or command on each OS.

## Changes

1. **Analysis tools.** `docs/analysis-tools/census.ps1`, `mudump.ps1`, `muskel.ps1`, `muvocab.ps1` each get a POSIX `.sh`
   twin with the same arguments and output (bash; no PowerShell needed). The install path stays an argument
   (`AGENTS.md`: no hardcoded install path). If a `.ps1` relies on .NET calls bash cannot do, the twin runs the same
   logic through `dotnet` or `python3` where the repo already uses them, and says so in its header.
2. **Saves.** `GameSaveService` puts saves under each OS's application-data convention: Windows
   `%LOCALAPPDATA%\Periapsis\Saves`; macOS `~/Library/Application Support/Periapsis/Saves`; Linux
   `$XDG_DATA_HOME/Periapsis/Saves`, else `~/.local/share/Periapsis/Saves`. A path provider like the cache one
   (`UnityCachePathProvider` / README cache table). Windows is unchanged. The code docs say the same.
3. **Cache fallback.** `ContentRootService`'s `#else` fallback follows the same table as the README's cache rows (it
   is only reached on an unknown platform); comment why.
4. **Docs.** `README.md` gets a per-OS table for saves and the flight log (`persistentDataPath` per OS) next to the cache
   table. `README.md:43` and `docs/TESTING.md` give both `sync-plugins.ps1` and `.sh`. `BootArguments.cs` and
   `docs/TESTING.md` name the executable per OS (`Periapsis.exe`, `Periapsis.app/Contents/MacOS/Periapsis`,
   `./Periapsis.x86_64`).
5. Remove the known-bugs entry.

## Verification

- `.sh` twins: run each on this machine (Git Bash) against the configured install with the same arguments as the
  `.ps1`; output identical (diff) or the differences explained.
- Save path provider: unit-testable part in the Data/Sim layer if it lives there, otherwise netstandard2.1 compile of
  each `UNITY_STANDALONE_*` branch (`AGENTS.md`, plan 188 lesson). Windows Editor: saves still land in
  `%LOCALAPPDATA%\Periapsis\Saves` (live).

## Outcome

- `.sh` twins (`python3` inside, said in each header), diffed against the `.ps1` on this machine:
  - `muskel` is identical over 60 `.mu` files. `mudump` is identical over the same 60 files (about 555,000 lines)
    once PowerShell runs in the invariant culture; the `.ps1` prints the machine's decimal comma.
  - `muvocab` and `census` agree on all counts. They differ only in the order of equal-count rows and in
    which case spelling of a duplicate key is kept first (`Efficiency`/`efficiency`). The `.sh` also writes an empty
    `anomalies.txt` where PowerShell writes none.
- Saves: `sim/Save/SavesLocation.cs` (pure, `SavesLocationTests` 4 cases); `GameSaveService` picks the OS.
- Found at the gate: the delegate chose the OS by the build-target defines (`UNITY_STANDALONE_*`). In the Editor those
  follow the build target, not the host, so a Mac Editor with a Windows target would have used the Windows rule.
  Both `GameSaveService` and the older `UnityCachePathProvider` now test `UNITY_EDITOR_*` first. Live, Windows Editor:
  saves `%LOCALAPPDATA%\Periapsis\Saves` and cache `%LOCALAPPDATA%\Periapsis\Cache`, unchanged.
- Suite: Data 754, Sim 2196. Not run on macOS/Linux. The flight-log rows in the README are Unity's documented
  `persistentDataPath` defaults, not checked in a player there.
