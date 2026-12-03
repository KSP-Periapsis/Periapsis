# Plan 2019: the "Report bug" names the mods

**Status:** done on branch `2019-bug-report-mods` (uncommitted until the owner asks).

## Problem

The pause menu's Report bug (plan 641) said the version, scene, OS, GPU and quality, and sent the last 200 log lines. It did not say which mods
were active, whether the native mod host was on, which mods failed to load and why, or what the warnings and errors were. A report from a
modded game had to be asked for again.

## Change

- **Mods block (body and top of log.txt).** Whether the native mod host is on (it counts as on when the host has a provider), the GameData path
  (scrubbed), the mods in the load order the game used (`ModSelection.LoadOrder`, plan 2008), each with its folder, its name (the `.version`
  NAME, else the folder) and its version (the `.version` VERSION, else the host's first loaded assembly version), and a separate "skipped" list.
  Skipped: the DLLs the host refused, each with the reason (for example "it needs RemoteTech, which is not installed"), and the enabled mods
  that are not installed. The host records each DLL-level failure with its GameData folder (`NativeTypeFailure.Folder`).
- **Whole-log tally.** `LogRing` counts every WARNING and ERROR line since the process started (not only the 600 lines it keeps): the total and
  each distinct text with its count (up to 500 texts). The report scrubs the texts, merges equal ones and sorts by count.
- **Start of the log.** log.txt also keeps the first 40 lines the process logged (the version line, the start of the mod load), so a failure at
  boot is in the saved report even when the 200-line tail has moved past it.
- **Budgets.** The body's mods section is kept within 1 500 encoded characters and the warnings within 1 000, each with a "+N more (all in log.txt)"
  line. The address stays under `BugReport.MaxUrlLength` (the log tail is trimmed first, as before).
- **Scrubbing.** Every text passes `BugReport.ScrubPaths` (user folders, the user name, the machine name, GitHub tokens).

Pure parts (formatting, fitting to a budget, grouping, scrubbing) are in `sim/Diagnostics/BugReportMods.cs`; the host's read-only accessors are in
`modhost/Runtime/NativeModuleProvider.Report.cs`; the head wires it in `godot/Scripts/Ui/BugReporter.cs`. The report never loads a mod: it reads
what the host already holds.

## Known limits

- The host's failure list exists once the loader has been made (its first use: the flight's first part or addon). A report made before that
  says "Skipped: none" and the mods block still names the load order.
- The "+N more" trimming keeps the first rows in load order; the full lists are in log.txt.

## Verification

- `tests/Periapsis.Sim.Tests/BugReportModsTests.cs`: 12 tests (header and body formats, host off, scrubbing of a personal name, fitting to a
  budget, grouping and sorting, the problem header and section, and a full address with 60 mods and 300 warning kinds under `MaxUrlLength`).
- Quick tier: Data 1377 passed; Sim 6222 passed (1 skipped); ModHost.Native 444 passed (8 skipped).
- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Harness `-harness version` (flight, pause menu, Report bug, `ExternalOpen.Stub`, nothing opened) with `PERIAPSIS_MODHOST_NATIVE=1` and the
  standard 60-entry `-mods` list (modhost README): passed. The run wrote 58 loaded mods and 8 skipped; the body was 4 149 characters and the
  address 5 977 characters.

## Outcome

The report's body names the host state, the load order with names and versions, the skipped mods with reasons, and the grouped warnings and
errors of the whole run. log.txt holds the same in full, plus the start of the log. The harness run that exposed a pre-existing gap: the
`version` check looks for the engine's version line in the saved log, which with 60 mods had moved out of the 200-line tail; the start-of-log
block fixes that check.
