# 265 task — Deploys, chutes, linked meshes, variants, lights and heat

Read `docs/plans/265-godot-part-state-animations.md` first, then `AGENTS.md`, `godot/README.md`, `docs/23-axes-and-handedness.md`,
and plan 264's Outcome. Branch `265-godot-part-state-animations` is checked out. Stay inside this repo except for the tool paths below.

## Read for context

- `unity/Assets/Periapsis/Scripts/DeployAnimationPresenter.cs`, `ChuteCanopyPresenter.cs`, `LinkedMeshPresenter.cs`,
  `PartLightPresenter.cs`, `PartHeatTint.cs`, `PartVesselRenderer.cs` (`ReposeChildren`, `ApplyPartVariantObjects`)
- `sim/Presentation/ClipPose.cs`, `ChuteCanopyPose.cs`, `PartPoseRules.cs`, `RenderFrameSnapshot.cs`; `data/Model/ModelAnimation`,
  `data/Parts/DeployAnimationData.cs`, `PartVariantsData.cs`, `LinkedMeshData.cs`, `ModuleLightData.cs`, `SolarPanelData.cs`
- `godot/Scripts/PartPoseNodes.cs`, `VesselNodes.cs`, `ModelBuilder.cs`, `GodotFrames.cs`, `Harness.cs`, `PartStateCheck.cs`

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --path godot -- -install "C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program" -craft <craft> -harness <scenario> -out <temp dir>` (`-site runway` for SPH craft; see `godot/README.md` for orbital spawn args, or add one to the harness).
- Unity offline compile: `AGENTS.md` recipe; Unity `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`; csproj in temp.
- Unity MCP via ToolSearch ("unity") for before/after readings. If unreachable, say so.

## Blocks

0. **Baseline:** Godot `launch`, `wheels`, `contacts`. Unity via MCP: a solar panel `Describe` deployed in orbit, gear deploy pose.
1. **Rules** (clip targets, sun tracking, linked mesh, variant visibility, heat tint) with hand-value tests per the plan; Unity
   presenters call them; offline compile after each.
2. **Godot deploy + chute**; fill `DeployPosedRest`; wheels compose with gear deploy.
3. **Godot linked meshes, variants, lights, heat tint.**
4. **Harness** scenarios `deploy`, `chute`, `linked`, `variants`, `heat` per the plan, each with numbers and a viewed screenshot.
   Pick stock craft that exercise each (state which). Rerun `wheels`, `contacts`, `launch`.
5. **Finish:** `dotnet test Periapsis.sln`; `powershell -File unity/sync-plugins.ps1`; Unity offline compile (+ MCP after-readings);
   Godot build no new warnings; README scenario table; roadmap step 3 marked done (link 264, 265); plan Outcome with numbers.

## Acceptance criteria

- [x] Each moved rule tested against hand values; Unity presenters call them; Unity readings unchanged for gear, panel clip targets, linked lines and the variant report; chute, heat and variant visibility not read in Unity (see Outcome)
- [x] Godot: gear deploy poses = clip end keys (error 0, 1.7e-6 deg); panel sun error 0.0 deg (floor 0.0 deg), and back to 0.0 deg from 55.9 deg off; canopy scale error 4.8e-16; linked line end 0.0000 m (limit 1 cm);
      13 of 13 variant objects correct; tint equals the hand ramp (error 0)
- [x] Wheels still pass plan 264's checks with deploy composed (gear gap -0.0765 m, steering and spin as before)
- [x] `dotnet test` green (Data 925, Sim 2505); plugins synced; Unity offline compile 0 errors; Godot build 24 warnings as before; Godot `launch` and `contacts` identical
- [x] Docs updated (godot/README.md, docs/plans/godot/README.md step 3, plan Outcome)

## Notes

- Unity C# 9; `sim/`/`data/` no engine types; SPDX headers; one Godot class per file.
- Do not tick an unmet criterion; write the number instead.
- Do not commit. Report files, tests, numbers, screenshot paths, and every check not run.
