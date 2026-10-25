# Task 641: version label and Report bug

Done directly by the owner-approved session (no delegate). Acceptance list, all met:

- [x] `eng/BuildVersion.targets` gives `YYYY.MM.DD.N (hash[-dirty])`, `dev` without git, assembly versions; imported by `sim/` and `godot/`.
- [x] `BuildVersion`, `BuildInfo`, `BugReport` in `sim/Diagnostics/`; `BuildVersionTests` pass.
- [x] `VersionLabel` on every screen; no overlap (`-harness version`).
- [x] Log header line; `"version"` in every harness JSON (`HarnessJson`).
- [x] Pause-menu `Report bug`: folder with screenshot and log, folder opened, issue page with prefilled body, scrubbed, capped; scripted runs open nothing.
- [x] `bugReportRepository` setting with a default.
