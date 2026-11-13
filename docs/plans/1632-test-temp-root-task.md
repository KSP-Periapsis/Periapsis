# Plan 1632 task: test temp root

- [x] `TestTemp` helper (base, per-run folder, exit delete, stale-run sweep, `TryDelete`).
- [x] Replace every `Path.GetTempPath()` in `tests/` with `TestTemp.Root` (313 sites, 230 files).
- [x] `TestTempTests` (root layout, best-effort delete, source scan guard).
- [x] AGENTS.md Build & test sentence.
- [x] Quick tier; check `C:\tmp\periapsis-tests` is empty after the run.

Old folders are not deleted by this plan. The owner can remove them with (PowerShell):
`Get-ChildItem $env:TEMP -Filter 'periapsis-*' | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue`
