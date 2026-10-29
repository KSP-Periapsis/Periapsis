# Plan 730: move the mod API to net8.0

**Owner, 2026-10-28:** queued; picked up 2026-10-29 from the backlog stub. Task doc: `730-mod-api-net8-task.md`.

## Problem

`api/Periapsis.Api.csproj` (the plugin surface, `docs/12` section 3) still targeted netstandard2.1. That target existed so
the Unity head could load it; plan 723 removed the Unity head. The only loader now is the mod host (`modhost/`, net8.0), so
plugins already run on .NET 8.

## Change

- `api/Periapsis.Api.csproj`: `TargetFramework` net8.0.
- The test plugins under `tests/Periapsis.Mods.*` already target net8.0 (nothing to change; checked by grep).
- No polyfills or netstandard workarounds exist in `api/` (grep: none).
- `AGENTS.md`: the pre-push line no longer says "every target (net8.0 and netstandard2.1)".
- Docs: no modding doc names netstandard2.1 as the plugin target (grep over `docs/*.md`, `modhost`, `api`); ADR-017's
  remaining mention is history.

## Done when

No `netstandard2.1` in any project file, the solution builds, the mod tests pass, `dotnet test Periapsis.sln` prints two
`Passed!` lines.

## Outcome

Retargeted `api/Periapsis.Api.csproj` to net8.0; it was the only netstandard2.1 project left (0 now). The solution and
`godot/` build clean; Data tests 1501/1501; Sim tests all pass (one profiler timing test,
`LargeCraft401Tests.FrameProfiler_logs_a_slow_frame...`, failed once under load and passes alone).
