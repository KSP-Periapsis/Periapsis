# 259 task — Shared rules out of the Unity head

Read `docs/plans/259-godot-seam-shared-rules.md` for full context, then `AGENTS.md`, `godot/README.md`, and the seam
audit at the end of `docs/plans/258-godot-presentation-head-task.md`. Branch `259-godot-seam-shared-rules` is checked out.

## Read for context

- `unity/Assets/Periapsis/Scripts/PartLoader.cs` (`ExtractModelPath`, `FindPartNode`)
- `godot/Scripts/VesselNodes.cs` (`PartModelPath`)
- `unity/Assets/Periapsis/Scripts/BodyRenderer.cs` (`BodyTextureNames`), its readers in `LoadingSceneManager.cs`, `MenuBackdrop.cs`
- `godot/Scripts/BodyNodes.cs` (`BodyDiffuseNames`)
- `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` (`ApplyFlightInput`, warp handling), `godot/Scripts/FlightInput.cs`
- `sim/Presentation/FlightHudSnapshot.cs` and where it is built; `godot/Scripts/Hud.cs`
- `sim/Presentation/DemoFreePlaySession*.cs` (`StepPowered`), `docs/plans/known-bugs.md` "World clock stands still"
- `sim/Time/TimeWarp.cs`, existing tests under `tests/`

## Before you change anything

Record baseline numbers: run the Godot harness `-harness pad-idle` and `-harness launch` (see `godot/README.md`) and save
the JSON values (altitude, vertical speed, UT at end) in your report.

## Blocks

1. **Clock stall.** Failing test first (probe fallback via `FlightSessionBootstrap` with no craft path: world UT tracks
   primary physics UT within one step after 120 landed steps; also after an orbital/flying case and with stock Kerbal X if
   the install is available to tests the way other install-backed tests find it). Then fix `StepPowered`'s early branch.
2. **Model path resolver** in `data/Parts`. Same rule order as Unity. First diff Unity's and Godot's copies and list every
   behavioural difference in your report. Tests against the real install (pattern of existing install-backed tests): one part
   per branch, expected path written by hand from the folder listing; plus every stock part resolves to an existing file
   (report N of M). Repoint `PartLoader` (keep its log lines) and `VesselNodes`; delete `PartModelPath`.
3. **Body texture names** in `data/Scene`: diffuse + normal per body id. Repoint `BodyRenderer`, `LoadingSceneManager`,
   `MenuBackdrop`, `BodyNodes`; delete the copies.
4. **Flight input rules** in `sim/Presentation`: pure, no engine types. Input = a per-frame struct of booleans (held / pressed
   this frame) for throttle up/down/max/cut, pitch/yaw/roll ±, translate ±, warp faster/slower/reset, plus dt, previous
   throttle, current warp. Output = throttle, pitch/yaw/roll rates (rad/s), translate values, next warp (before the session
   clamp). Defaults 45°/s and 1/s, overridable. Unit tests with hand-computed values. Repoint `DemoFreePlayHost.ApplyFlightInput`
   (only the throttle/attitude/translate/warp part; crew, gear, dock, cheats, dev keys, harness translate overrides stay) and
   `FlightInput.cs`. Unity's harness translate override must still apply.
5. **Climb rate**: vertical speed (m/s, + up, surface-relative radial) on `FlightHudSnapshot`; test with an independent value;
   Godot `Hud.cs` uses it.
6. **Finish:** `dotnet test Periapsis.sln`; `powershell -File unity/sync-plugins.ps1`; `dotnet build godot/Periapsis.Godot.csproj`
   with no new warnings; rerun both Godot harness scenarios and compare to baseline. Update `known-bugs.md` (move the clock
   entry to fixed / remove per file convention), the seam audit table (mark moved rows), and the roadmap step-1 section in
   `docs/plans/godot/README.md` (link plans 259 and 260; 260 covers the rest).

## Acceptance criteria

- [x] No copy of model-path, body-texture or throttle/attitude/warp rules left in `godot/Scripts/` or in the Unity scripts
- [x] Clock test fails before the fix, passes after
- [x] Resolver: one test per branch with hand-written expected paths; all-stock-parts count reported N/M
- [x] Input rules tests use hand-computed values, not the formula
- [x] `dotnet test Periapsis.sln` green; plugins synced; Godot build clean
- [x] Godot harness pad-idle and launch match baseline (report both)
- [x] Docs updated

## Notes

- Unity scripts are C# 9. `sim/`/`data/` have no `UnityEngine`/`Godot` types.
- SPDX header on new files, matching existing ones. Godot scripts: one class per file.
- Do not commit. Stop and report: files changed, test counts, baseline vs after numbers, differences found between the copies.
- Unity Editor compile check: if the Unity MCP is not reachable, say so; do not claim it compiled.
