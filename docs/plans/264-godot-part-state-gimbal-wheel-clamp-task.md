# 264 task — Gimbals, wheels and launch clamps on screen

Read `docs/plans/264-godot-part-state-gimbal-wheel-clamp.md` first, then `AGENTS.md`, `godot/README.md`,
`docs/23-axes-and-handedness.md`. Branch `264-godot-part-state` is checked out. Stay inside this repo except for the tool paths below.

## Read for context

- `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs`: `ReposeChildren`, `ApplyGimbalAnimation`, `ApplyWheelAnimation`,
  `CaptureWheelRestPose`, rest caches, `RestKey`
- `unity/Assets/Periapsis/Scripts/LaunchClampPresenter.cs`, `DeployAnimationPresenter.cs` (`TryGetPosed` only)
- `data/Parts/EnginePartData.cs` (`TryParseGimbal`), `WheelPartData.cs`, `LaunchClampData.cs`; `sim/Presentation/ClipPose.cs`,
  `RenderFrameSnapshot.cs` (gimbal and wheel fields)
- `godot/Scripts/VesselNodes.cs`, `ModelBuilder.cs`, `GodotFrames.cs` (import reflection), `Harness.cs`, `AsymmetricCheck.cs`
- `sim/Collision/` (plan 263) and the terrain sampler for ground height under a clamp

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --path godot -- -install "C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program" -craft "<install>/Ships/VAB/Kerbal X.craft" -harness <scenario> -out <temp dir>`; runway: `-site runway` with `Ships/SPH/Aeris 4A.craft`.
- Unity offline compile: `AGENTS.md` recipe; Unity `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`; csproj in temp.
- Unity MCP via ToolSearch ("unity") for the Unity before/after transform readings. If unreachable, say so.

## Blocks

0. **Baseline:** Godot `pad-idle`, `launch`, `contacts` (runway). Unity via MCP: local rotation of one Kerbal X gimbal
   transform under a held pitch at full throttle, and of the Aeris nose-gear steering and a main wheel transform under held
   yaw while rolling.
1. **`PartPoseRules`** (gimbal, wheel) in `sim/Presentation`, Unity conventions verbatim; tests by hand. Unity repointed.
2. **`LaunchClampRule`**: ground height in, tower extension/clip time out; tests. Unity `LaunchClampPresenter` repointed (its
   raycast stays).
3. **Godot:** reflection helper in `GodotFrames` with the unit test from the plan; rest capture at build; per-frame posing in
   `VesselNodes` from the snapshot; deploy hook left as a no-op until 265.
4. **Godot clamps:** build clamp parts' towers and unfold them using ground height from the sim collision world (pad deck) or
   the terrain sampler.
5. **Harness:** `gimbal`, `wheels` scenarios and the clamp check in `pad-idle`, as the plan's Verification lists, each with a
   screenshot you have looked at. Rerun `asymmetric`.
6. **Finish:** `dotnet test Periapsis.sln`; `powershell -File unity/sync-plugins.ps1`; Unity offline compile (and MCP after-
   readings); Godot build no new warnings; README scenario table; roadmap step 3 progress; plan Outcome with numbers.

## Acceptance criteria

- [ ] Gimbal, wheel and clamp rules only in `sim/Presentation`; Unity gimbal readings unchanged (3.00 / 2.00 deg from rest before and after); Unity wheel readings: before only, no after run (not met; covered by unit tests and shared call), see the plan Outcome
- [x] Reflection helper test passes against an independently computed position (`selftest` 38 checks, 6 new)
- [x] `gimbal`: node angle = clamped snapshot deflection within 0.1° (3.0 deg, error 0.0000)
- [x] `wheels`: steer angle matches (23.56 deg, error 0.0000); spin consistent with distance (ratios 1.0007, 0.9999, 1.0033); gear lowest vertex -0.084 m from the runway (within 0.1 m; was -0.97)
- [x] Kerbal X clamps visible; feet 0.0055 to 0.0056 m above the drawn surface (3 clamps)
- [x] `dotnet test` green (Data 920, Sim 2492); plugins synced; Unity offline compile 0 errors; Godot build 24 warnings as before; Godot `launch` unchanged (3895.4942 m, 264.8431 m/s)
- [x] Docs updated (godot/README.md, roadmap step 3, plan Outcome)

## Notes

- Unity C# 9; `sim/` no engine types; SPDX headers; one Godot class per file.
- Do not tick an unmet criterion; write the number instead.
- Do not commit. Report files, tests, numbers, screenshot paths, and every check not run.
