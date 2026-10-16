# 281 task — The sim flies the craft as built

Read `docs/plans/281-craft-handedness.md` first, then `docs/23-axes-and-handedness.md` (all), plan 278's Outcome, the known-bugs entry
"The sim flies the mirror image of an asymmetric craft", `AGENTS.md` (hard rule: never touch the owner's real saves/settings). Branch
`281-craft-handedness` is checked out. Stay inside the repo except for the tool paths below.

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --resolution 1600x900 --path godot -- -install "C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program" [args] -saves <temp> -content-settings <temp> -game-settings <temp> -harness <scenario> -out <temp dir>`.
- Unity offline compile: `AGENTS.md` recipe; Unity `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`; csproj in temp. Run `unity/sync-plugins.ps1` after sim/data changes.
- Unity MCP via ToolSearch ("unity"). `PeriapsisHarness.UseSavesRoot(<temp>)` before launching; never `UseGame` an existing game. Play mode needs
  ~30–40 s of wall time before the world scene exists (retry; wait with a shell timeout, not sleep).

## Blocks

1. **Evidence:** the asymmetric cases (engine right, tank right, RCS right) as a sim test and a Godot/Unity harness scenario `asymmetric-physics`;
   build the craft with the shared editor rules (plan 274) so "right" is the editor's side; record current signs (expected wrong).
2. **Relabel at import** + inverse on save; craft round-trip tests (Unity scripted build `.craft` byte compare, Godot `editor`).
3. **Remove compensations** (display mirrors, `AssemblyOffsetToDrawnBody`) and re-derive control signs; every geometry consumer audited (list them in the Outcome with the test covering each).
4. **Regression** list from the plan, both heads; Unity smoke via MCP.
5. **Docs:** `docs/23` rewritten, known-bugs entry removed, plan Outcome with numbers.

## Acceptance criteria

- [ ] Asymmetric cases correct in sim and both heads (numbers), failing before
- [ ] Symmetric results unchanged (numbers)
- [ ] `.craft` round-trip unchanged in both heads
- [ ] Turn direction still right on screen in both heads (`turns`, Unity measurement)
- [ ] Regression list passes; `dotnet test` green; Unity offline compile OK
- [ ] Owner's real saves/settings untouched
- [ ] Docs updated

Do not commit. If the change turns out larger than one plan can carry safely, stop after Block 1 + a written design and report. Report files, tests, numbers, screenshot paths, and every check not run.
