# 277 task — Engine plumes, smoke and RCS in the Godot head

Read `docs/plans/277-godot-plumes-smoke.md` first, then plans 241 and 251–255 for the behaviour rules (`docs/plans/`; read the ones that
exist), `AGENTS.md` (hard rule: never touch the owner's real saves/settings), `godot/README.md`. Branch `277-godot-plumes-smoke` is
checked out. Stay inside this repo except for the tool paths below.

## Read for context

- `unity/Assets/Periapsis/Scripts/EngineExhaustEffect.cs`, `SmokeEffects.cs`, `RcsThrusterVisualizer.cs`, and where `PartVesselRenderer` drives them
- `sim/Presentation/RenderFrameSnapshot.cs` (engine, pressure, RCS fields), `PartPoseRules.cs`
- `godot/Scripts/PartPoseNodes.cs`, `VesselNodes.cs`, `GodotFrames.cs`, `Harness.cs`

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --resolution 1600x900 --path godot -- -install "C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program" -craft <craft> -saves <temp> -content-settings <temp> -harness <scenario> -out <temp dir>`.
- Unity offline compile: `AGENTS.md` recipe; Unity `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`; csproj in temp.
- Unity MCP via ToolSearch ("unity"). `PeriapsisHarness.UseSavesRoot(<temp>)` before any play-mode run; never `UseGame` an existing game.

## Blocks

0. **Baseline:** Godot `launch`, `ascent`. Unity (MCP): plume regime switch altitude and plume count on a Kerbal X launch (`DescribeSmoke` and plume describe helpers).
1. **Shared rules** (`ExhaustRules`, `SmokeRules`, `RcsPuffRules`) with hand-value tests; Unity effects repointed; offline compile; Unity readings unchanged.
2. **Godot** plumes per nozzle, smoke particles, RCS puffs.
3. **Harness** `plumes`, `smoke`, `rcs` per the plan; frame time; screenshots viewed.
4. **Finish:** `dotnet test Periapsis.sln`; `powershell -File unity/sync-plugins.ps1`; Unity offline compile; Godot build no new warnings;
   README; roadmap step 8 progress (278 stub for atmosphere/sky/shadows in the backlog); plan Outcome with numbers.

## Acceptance criteria

- [ ] Rules shared with hand tests (+20 tests): done. Unity readings unchanged: plume count at the pad (7 of 10), pressure and plume length at nine altitudes and the 0.3 atm altitude (7270.97 -> 7271.1 m) yes; the smoke puff count and the RCS puff set were not read comparably before the change, so the box stays open (see Outcome)
- [x] Plume count = firing nozzles (0 differences in 5,542 frames); regime switch altitude 7270.98 m against Unity's 7270.97 m; plume stops at the collision surface below (0 violations in 1,344 pad samples). The centre engine's pad plume differs from Unity's (known-bugs)
- [x] Smoke stops at pause (0 changes in 120 frames); RCS puffs on the right thrusters (0 set differences in 156 frames, net push (1, 0, -0.006) right and (0, 1, -0.006) up)
- [x] Frame time reported: `launch` 9.26 -> 8.03/8.01 ms mean, effects 0.08 + 0.24 ms
- [x] Owner's real saves/settings untouched (temp roots for every run, Saves folder mtime unchanged)
- [x] `dotnet test` green (965 and 2679); plugins synced; Unity offline compile OK; Godot build 24 warnings before and after; Godot `launch` and `ascent` sim results identical
- [x] Docs updated

## Notes

- Unity C# 9; `sim/` no engine types; SPDX headers; one Godot class per file.
- Do not tick an unmet criterion; write the number instead.
- Do not commit. Report files, tests, numbers, screenshot paths, and every check not run.
