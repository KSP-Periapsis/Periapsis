# 279 task — Cameras and flight input fixes

Read `docs/plans/279-godot-camera-input.md` first, then `AGENTS.md` (hard rule: never touch the owner's real saves/settings),
`godot/README.md`, `docs/23-axes-and-handedness.md`. Work only in this worktree's branch. Stay inside the repo except for the tool paths below.

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --resolution 1600x900 --path godot -- -install "C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program" [args] -saves <temp> -content-settings <temp> -game-settings <temp> -harness <scenario> -out <temp dir>`. If `godot/.nuget-local` is missing in this worktree, copy it from `<repo>/godot/.nuget-local`.
- Unity offline compile if Unity files change: `AGENTS.md` recipe; Unity `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`.
- Unity MCP is currently disconnected; do not depend on it.

## Blocks

1. Diagnose each of the six symptoms (cause with evidence) before fixing.
2. Shared rules for initial camera poses (runway/pad framing, hub view of the flag from the SW) in `sim/Presentation` or `data/Scene` with
   hand-value tests; Unity calls them only if behaviour is unchanged there (else leave Unity alone and say so).
3. Godot fixes: right-drag in hub and flight, camera starts, T/SAS, RCS indicator (and SAS indicator), Esc pause menu with sim pause.
4. Harness `camera`, `input` per the plan; regression scenarios; screenshots viewed.
5. Docs: plan Outcome with numbers, `godot/README.md` controls/harness rows.

## Acceptance criteria

- [ ] Each symptom: cause and fix with numbers
- [ ] `camera` and `input` pass (numbers); screenshots viewed
- [ ] Regression scenarios pass; `dotnet test` green
- [ ] Owner's real saves/settings untouched
- [ ] Docs updated

Do not commit. Report files, tests, numbers, screenshot paths, and every check not run.
