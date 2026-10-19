# 367-crew-freeze-real-task.md - task list

- [x] Worktree `367-crew-freeze-real` from `origin/main`
- [x] `PerfLog` (`-perf-log`, `PERIAPSIS_PERF_LOG`): stalls with phase scopes, background lines, events
- [x] The owner's flow as a script (`PERIAPSIS_CREWFLOW`), through the real boot flow
- [x] Baseline: Crew 7.5 s, EVA 14.4 s (hub path never started the prefetch or the warm-up; Debug decoders 10 x slower)
- [x] Prefetch from the menu and the boot, both sexes, idempotent; `Ready` starts it and never waits
- [x] Warm-up from the hub; tiles on launch; refill of the held figure
- [x] EVA: stand-in until the figure is built, then swapped in
- [x] Debug against Release measured; data layer compiled optimised
- [x] Harness regression: `eva -site pad -eva-script portraits` all steps pass
- [x] Docs: this plan, README, project plan
- [x] Targeted tests, then the full `dotnet test` once
- [x] Guarded squash merge
