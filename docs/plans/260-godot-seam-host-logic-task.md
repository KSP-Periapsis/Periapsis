# 260 task — Host logic out of DemoFreePlayHost

Read `docs/plans/260-godot-seam-host-logic.md` first, then `AGENTS.md` (especially the Unity compile-check sections),
`godot/README.md`, and the seam audit at the end of `docs/plans/258-godot-presentation-head-task.md`. Branch
`260-godot-seam-host-logic` is checked out. Stay inside this repo.

## Read for context

- `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs`: `Start` (resume branch, craft diag), `UseGameRosterForLaunch`,
  `LaunchManifestByPartId`, `SpawnVesselFromPath`, `TryResolveRunwaySpawn`, `RevertToPad`, `SpawnOrbital`,
  `ResolveDockingPairCraftPath`, `DescribeTorqueBalance`
- `sim/Presentation/FlightSessionBootstrap.cs` (runway resolution), `DemoFreePlaySession*.cs` (`TrySpawnCraftOnSurface`,
  `UseRosterForLaunch`, `ApplyLoadedVesselState`, `ElevationSampler`)
- `sim/World/World.cs` (`FromFlightSave`, `SetUniversalTime`), `sim/Crew/`, `sim/Save/`
- `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`, `godot/Scripts/Harness.cs`, `docs/23-axes-and-handedness.md`

## Tools

- Godot binary: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe`.
  Run: `<bin> --path godot -- -install "C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program" -craft "<install>/Ships/VAB/Kerbal X.craft" -harness <scenario> -out <dir in your temp>`.
- Unity offline compile: the recipe in `AGENTS.md` ("Compile-checking without the Editor"); Unity is
  `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`. Put the csproj in your temp dir, not the repo.
- Unity MCP (`Unity_RunCommand`, `PeriapsisHarness`) for live baselines if connected.

## Blocks

0. **Baseline.** Godot `pad-idle`, `launch` JSON. Unity via MCP if reachable: a pad launch, a runway launch, revert-to-launch
   on runway, a resume of a save (use existing harness methods; add small ones if needed). Record numbers in your report.
1. **Diagnostics** (`sim/Presentation`): craft summary text and torque-balance text builders; Unity logs them unchanged in
   content; Godot `Boot` logs the craft summary once.
2. **Orbital craft choice**: pure function + tests (four combinations, using temp files).
3. **Launch crew** (`sim/Crew`): manifest mapping and roster choice per plan; tests with a fixture save text.
4. **Site spawn**: session method spawning at pad or runway with the bootstrap's runway functions and the session's
   `ElevationSampler`; returns the site actually used. Test: runway position equals the bootstrap's for the same body.
   Repoint `SpawnVesselFromPath`; delete `TryResolveRunwaySpawn`.
5. **Resume** entry point; move the steps verbatim in order. Tests: UT equals saved UT, vessel count, roster, lit engines
   (use an existing save fixture under tests if one exists; otherwise build the text via the sim's own save writer).
   Repoint `Start`.
6. **Asymmetric craft**: pick a stock craft with an off-centre radial part (state which and why). Godot harness scenario
   `asymmetric` (pad, camera from a fixed known direction, screenshot + JSON with the part's screen x vs vessel centre's
   screen x and the part's body-frame position). Matching Unity harness capture if MCP is up. Pass = same side in both, and
   consistent with the body-frame sign per `docs/23`.
7. **Finish**: `dotnet test Periapsis.sln`; `powershell -File unity/sync-plugins.ps1`; offline Unity compile;
   `dotnet build godot/Periapsis.Godot.csproj` no new warnings; rerun all baselines; mark seam-audit rows moved (and the
   deferred ones with where they go); update roadmap step 1 in `docs/plans/godot/README.md` to done-with-deferrals.

## Acceptance criteria

- [x] Resume, runway respawn, crew manifest/roster, orbital craft choice and diagnostics no longer implemented in the host
- [x] Each moved rule has tests asserting independently-known values
- [x] Resume test: UT equals the save's UT
- [x] `dotnet test` green; plugins synced; Unity offline compile (C# 9) succeeds; Godot build clean
- [x] Godot baselines unchanged; Unity baselines unchanged if the MCP was reachable (else say not run)
- [x] Asymmetric scenario: screenshots + numeric side check from both heads (or Godot only, with Unity marked not run)
- [x] Positive check in Unity via `Unity_RunCommand` calling a new member, if MCP reachable
- [x] Docs updated

## Notes

- Unity scripts are C# 9; `sim/` has no engine types. SPDX header on new files. Keep log text identical where Unity logs.
- Grep changed Unity files for lines starting with a quote (broken string literals).
- Do not commit. Report files, test counts, baseline vs after numbers, and every check not run.
