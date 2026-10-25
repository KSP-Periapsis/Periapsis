# Plan 641: version label on every screen and "Report bug" in the pause menu

**Branch:** `641-version-bug-report`

## Problem

The game is about to go public (owner, 2026-10-25). A tester's report needs the build it came from, and a bug needs the picture and the log, without the tester collecting them by hand.

## Design (owner-approved)

**Version.** Calendar versioning, `YYYY.MM.DD.N` (the HEAD commit's date; N the number of commits made that day, at least 1), then the short hash, `-dirty` after it for a tree with
uncommitted changes: `2026.10.25.3 (a1b2c3d)`. No game name. Made at build time from git (`eng/BuildVersion.targets`; a `build/` folder is gitignored; imported by `sim/` and `godot/`): `Exec` of `git log`, `rev-parse`,
`rev-list --count`, `status --porcelain` (cmd.exe and sh; the percent sign of `--format=%cs` is doubled on Windows only), written to `obj/<tfm>/BuildVersion.g.cs`
(`WriteOnlyWhenDifferent`). Every value is checked (date shape, hex hash, digits) so git missing, or no repository, gives `dev` and assembly version 0.0.0.0, never an error. The same file
carries `AssemblyVersion`, `AssemblyFileVersion` and `AssemblyInformationalVersion` (the SDK's own are switched off), and for `sim/` the constants `BuildInfo` reads
(`sim/Diagnostics/BuildVersion.cs`: `BuildVersion.Format` is the pure formatting and fallback, `BuildInfo.Display` the build's value).

**Where it shows.** `Ui/VersionLabel`, a canvas layer (101: above the loading screen at 90 and the frame counter at 100) owned by `BootFlow`, so one label serves every scene: start menu, loading
screen, space centre, SPH, VAB, flight, map, tracking station, pause menu. It sits at the very bottom-left, in the strip below the panels (they end 20 px above the edge), in the caption font minus
one, dim with an outline, no mouse input.

**Log header and harness.** `BootFlow._Ready` prints `[Periapsis.Godot] version <v> | <OS> | <GPU> | Godot <v>` as the log's first line. Every harness report goes through
`HarnessJson.Serialize`, which puts `"version"` first (27 call sites moved to it; a new scenario uses it too).

**Report bug.** A pause-menu entry (also in the space-centre menu), above Space Centre. `Boot.OpenPauseMenu` keeps the viewport image as it was before the menu opened. The button
(`BugReporter.Report`) saves `screenshot.png` and `log.txt` (the last 200 log lines, scrubbed, with a header of the facts) to `<parent of the saves root>/BugReports/<yyyyMMdd-HHmmss>/`,
opens that folder, and opens the browser on `<repo>/issues/new?title=...&body=...`: title `[Bug] <scene>: `, a body of version, scene, OS, GPU, quality preset, the headings What happened /
Steps to reproduce / Expected, and a log tail. The log comes from `LogRing`, an engine `Logger` that keeps the last 600 lines in memory (no reading of the engine's log file). The address
is capped at 6000 characters by dropping the oldest log lines first (`BugReport.BuildUrl`), each line cut to 160 characters. No token or login in the game: the browser's own session sends the issue.
`BugReport.ScrubPaths` replaces `C:\Users\<name>`, `/Users/<name>`, `/home/<name>` with `<home>` and the machine's home folder, user name and machine name with `<home>`/`<user>`, in the
saved log and the address alike. The repository is the `bugReportRepository` key of the Godot head's section of the settings file; default `https://github.com/onack/Periapsis` (the
`origin` remote is a github.com address, so no placeholder was needed). Any other host gives no issue page (the folder still opens) and a warning. A scripted run (`-harness`) opens nothing:
`ExternalOpen` records and logs the targets.

## Tests

- `BuildVersionTests` (`tests/Periapsis.Sim.Tests`, 31 cases): format with hash, dirty, padding, count below 1, fallback to `dev` for no or bad dates, the generated value's shape and that it names no game;
  repository address normalisation (user part, `.git`, slash, non-GitHub, http); URL encoding, the newest-lines-kept cap with 400 lines, tiny caps (log dropped, then head cut), multibyte text; path
  scrubbing for Windows (both slashes, JSON-escaped), macOS, Linux, personal strings, short strings left alone.
- `-harness version` (`Hub/VersionCheck.cs`): the label in each scene (text equals the build's, visible, inside the window, covering no button, label or readout, clipped scroll content
  excluded), its layer above the loading screen's, then Report bug pressed in flight: folder, screenshot, log with the version line, BugReports beside the saves root, a GitHub new-issue
  address under the cap with version, scene and headings and a log tail, no user name and no home folder in it, folder then address opened, menu left up. Writes `harness-version.json`
  and `version-*.png`.

## Outcome

`-harness version` at 1280 x 720, low quality: passed, 8 scenes, 0 covered elements (the first placement, 14 px up, was found covering the editor palette, the map's pill and the flight panel
and moved into the strip). Report address 5868 characters. Picture of the pause menu with the button and the label: see the task report.
