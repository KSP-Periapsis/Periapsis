# 280 task — Close shadows, grass between buildings, part lights

Read `docs/plans/280-godot-shadows-grass-lights.md` first, then `AGENTS.md` (hard rule: never touch the owner's real saves/settings),
`godot/README.md`, plans 262/265/278 Outcomes. Branch `280-godot-shadows-grass-lights` is checked out. Stay inside the repo except for the tool paths below.

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --resolution 1600x900 --path godot -- -install "C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program" [args] -saves <temp> -content-settings <temp> -game-settings <temp> -harness <scenario> -out <temp dir>`.
- Unity offline compile if Unity files change: `AGENTS.md` recipe; Unity `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`.
- Unity MCP via ToolSearch ("unity") for reference captures (`PeriapsisHarness.CaptureGround`, `CaptureFacility`, `CapturePart`). Call
  `PeriapsisHarness.UseSavesRoot(<temp>)` before entering play/launching; never `UseGame` an existing game. Play mode needs ~30–40 s of
  wall time before the world scene exists; wait and retry rather than concluding it failed.

## Blocks

1. Diagnose each of the three symptoms with evidence (screenshots and numbers) before fixing.
2. Fix at the root; shared rules (ground blend properties/tiling, light material mapping) in `data/Scene` / `data/Parts` with hand-value tests;
   Unity calls them only if its output is unchanged (else leave Unity alone and say so).
3. Harness `shadows`, `grass`, `gearlights` per the plan; Unity reference captures; regression scenarios; screenshots viewed.
4. Docs: plan Outcome with numbers, `godot/README.md` rows, `known-bugs.md` for anything left.

## Acceptance criteria

- [ ] Each symptom: cause and fix with numbers (or not reproduced, with evidence)
- [ ] `shadows`, `grass`, `gearlights` pass; compared with Unity captures (or MCP unreachable stated)
- [ ] Regression scenarios pass; `dotnet test` green
- [ ] Owner's real saves/settings untouched
- [ ] Docs updated

Do not commit. Report files, tests, numbers, screenshot paths (viewed), and every check not run.
