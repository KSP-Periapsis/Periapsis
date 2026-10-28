# Plan 723: remove the Unity head from main

**Status:** DONE (2026-10-28)

Owner, 2026-10-28: "main only needs to support godot as we sit now, if someone wants to support unity later its their problem."
Unity was frozen by ADR-017 (2026-10-16). Its last state is kept on branch `unity` and tag `unity-final` (39edcd9b).

## Removed
- `unity/` (project, scripts, `sync-plugins.ps1`/`.sh`, plugins folder, bundled TextMesh Pro).
- netstandard2.1 target and the Polyfill package of `sim/` and `data/` (net8.0 only). The mod host is net8.0 and `api/` does not
  depend on `sim`/`data`, so mod plugin compatibility does not need that target. `api/Periapsis.Api.csproj` stays netstandard2.1
  (the documented plugin surface; unchanged).
- `tests/Periapsis.Data.Tests/AlwaysIncludedShadersTests.cs` (read `unity/ProjectSettings`); `unity` root dropped from `SourceHeaderTests`.
- `docs/TESTING.md` (all about driving the Unity Editor over MCP) and the `review-plan` skill (Unity MCP review loop).
- `.gitignore` Unity entries; NOTICE's TextMesh Pro / Liberation / EmojiOne paragraph (content only lived under `unity/`).
- AGENTS.md: the Unity rules and sections (C# 9, sync-plugins, runtime gotchas, compile checks, MCP, scene rule, shader rules).
- `finish-plan` skill: Unity sync and compile-check steps. README and docs/README layout lines.

## Kept (and why)
- `data/Shaders/` (per-user part-shader bundle builder, plan 216) and its tests: it is pure C# and does not need Unity to build,
  but its only consumer was the Unity head. Candidate for a later removal; not touched here.
- Everything about the original game's Unity file formats (`SerializedFile`, AssetBundle, `.assets`, docs 08/14/20/27 and the
  `data/Scene` readers): those are the game's data, not our head.
- `docs/plans/*` and `docs/observations/*` as history; `docs/10-presentation-layer.md` keeps its Unity wording as the
  head-agnostic requirements (it describes the original design target).
- Comments in `sim/` and `data/` that mention Unity as a convention source are behaviour-neutral and left alone.

ADR-017 gained a line recording the removal.