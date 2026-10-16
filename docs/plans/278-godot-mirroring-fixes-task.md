# 278 task — Mirrored and inverted geometry, textures and controls

Read `docs/plans/278-godot-mirroring-fixes.md` first (the owner's report and the hypotheses), then `docs/plans/271-godot-mesh-winding.md`,
`docs/23-axes-and-handedness.md`, `godot/README.md` (Axes section), `AGENTS.md` (hard rule: never touch the owner's real saves/settings).
Branch `278-godot-mirroring-fixes` is checked out. Stay inside this repo except for the tool paths below.

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --resolution 1600x900 --path godot -- -install "C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program" [args] -saves <temp> -content-settings <temp> -game-settings <temp> -harness <scenario> -out <temp dir>`.
- Unity offline compile: `AGENTS.md` recipe; Unity `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`; csproj in temp.
- Unity MCP via ToolSearch ("unity") for reference captures (`PeriapsisHarness` capture helpers, e.g. `CaptureGround`). Call
  `PeriapsisHarness.UseSavesRoot(<temp>)` before any play-mode run; never `UseGame` an existing game. If the MCP is unreachable, say so
  and use the sim-only and census evidence; do not claim parity.

## Blocks

1. **Evidence first.** Census (H1, H2) with numbers; the turn-direction test in the sim (headless, `tests/`), then in each head (H3);
   reference captures from Unity and matching Godot shots for the four views (flag, Aeris ailerons, runway lights, pad centre).
   Write what each hypothesis showed into the plan's Outcome before fixing.
2. **Fix the confirmed causes at the root**, each with a test that fails before the fix (unit test or Godot `selftest` check or harness
   metric). If the sim's turn direction is wrong, fix it in `sim/` (affects Unity) and say so loudly.
3. **Parity harness** `mirror-parity`: the four views, Godot vs Unity, coarse correlation straight and mirrored; pass when straight wins
   clearly on every view. Keep it as a permanent scenario.
4. **Regression:** rerun `selftest`, `launch`, `wheels`, `contacts`, `asymmetric`, `deploy`, `editor`, `hub`, `site`; `dotnet test`;
   `unity/sync-plugins.ps1` if sim/data changed; Unity offline compile if Unity changed.
5. **Docs:** plan Outcome (each hypothesis: confirmed/refuted with the measurement), `godot/README.md` Axes rules updated, `docs/23`,
   `known-bugs.md` for anything left.

## Acceptance criteria

- [x] Each of the five reported symptoms: cause found and fixed (plan Outcome): yaw and wheel steering turned left in the sim, the Godot part poses were not mirrored once in X, facility textures had v flipped and PNG part textures did not; H1 refuted (16 of 3,841 part nodes negative, none a wing; renderer flips cull, measured)
- [ ] Turn-direction test passes in the sim and both heads: **sim 4 + 3 tests pass (heading 089.98 to 170.33 in 8 s; nose +0.0628; translate right +0.106), Godot head passes (`wheels` nose +78.38 degrees, hinge +23.56; `turns` +0.698, +3.86 m, +0.689); the Unity head was not run (MCP unreachable)**
- [ ] `mirror-parity` passes on all four views against Unity: **passes on its own oracles (flag 0.998, Aeris poses 1e-6 m over 40 parts, light pole 0.174 degrees, cull both shown); no Unity reference was available, so the comparison with Unity is not made** (`-parity-ref` is ready)
- [x] Every fix has a test that failed before it (sim: 3 of the 7 new tests; Godot: selftest check 15 and the PNG check, `wheels` turnSense, `turns`, `mirror-parity` `aeris-top` 13.649 m and `flag` 0.063)
- [x] Regression scenarios pass (`site` on the pad only with its known 0.1208 m gap, identical to the baseline); `dotnet test` Data 965 and Sim 2,686 both passed
- [x] Owner's real saves/settings untouched (every Godot run `-saves`, `-content-settings`, `-game-settings` under the scratchpad; no Unity run)
- [x] Docs updated (plan Outcome, `godot/README.md` Axes and harness table, `docs/23` §1.4 and rules 7 to 9, `known-bugs.md`, backlog stub, corrections in plans 068, 227, 262)

## Notes

- Unity C# 9; `sim/`/`data/` no engine types; SPDX headers; one Godot class per file.
- Fix roots, not instances: no per-part or per-object special cases.
- Do not tick an unmet criterion; write the number instead. Do not commit. Report files, tests, numbers, screenshot paths (viewed), and every check not run.
