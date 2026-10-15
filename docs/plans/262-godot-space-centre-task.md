# 262 task — The real space centre in the Godot head

Read `docs/plans/262-godot-space-centre.md` first, then `AGENTS.md`, `godot/README.md`, `docs/23-axes-and-handedness.md`.
Branch `262-godot-space-centre` is checked out. Stay inside this repo except for the tool paths below.

## Read for context

- `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs`: `PlaceKscAnchor`, `RefreshKscAnchorPlacement`, `SiteHeadingCorrectionDegrees`
- `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterController.cs`, `FacilityDataLoader.cs`, `FacilityModelBuilder.cs`,
  `FacilityMaterialBuilder.cs`, `FacilityTextureLoader.cs`
- `data/Scene/FacilityCatalogue.cs`, `FacilityModelExtractor.cs`, `FacilityTextureDecoder.cs`, `FacilitySpawnMarkers.cs`,
  `LaunchSiteDecalCatalog.cs`; `sim/Presentation/DemoFreePlaySession.cs` (`ResolveRunwayBodyFixedPosition`, pad spawn)
- `godot/Scripts/ModelBuilder.cs`, `TextureCache.cs`, `PadGround.cs`, `BodyNodes.cs`, `TerrainNodes.cs`, `Boot.cs`, `Harness.cs`
- `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` (patterns), memory-free: `AGENTS.md` sections on the harness and MCP

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --path godot -- -install "C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program" -craft "<install>/Ships/VAB/Kerbal X.craft" -harness <scenario> -out <temp dir>`; runway: `-site runway -craft "<install>/Ships/SPH/Aeris 4A.craft"` (check `godot/README.md` for exact args).
- Unity offline compile: `AGENTS.md` recipe; Unity at `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`; csproj in temp.
- Unity MCP via ToolSearch ("unity"): needed for block 2. If unreachable, say so plainly.

## Blocks

0. **Baseline:** Godot `pad-idle`, `launch`, `terrain` JSON.
1. **Site frame** (`data/Scene`): pose from geodetic east/north/up at the anchor; tests: runway direction heads 090°, up radial,
   orthonormal, anchor equals the pad position the sim uses.
2. **Unity agreement** (harness method + MCP run in play mode on the pad): Unity anchor origin and axes in body-fixed vs site
   frame. Report numbers. If off by more than 0.05 m / 0.1°, report and continue with Godot using the site frame; do not change Unity's pose.
3. **Facility selection** (`data/Scene`): pad-first order, tier choice, node → action table; tests; Unity controller repointed.
4. **Godot `SpaceCentreNodes`**: build chosen facilities (pad first, budgeted per frame), textures, reflection on import as
   `ModelBuilder` does, posed by the site frame and carried with the body spin. Remove `PadGround` when the pad is built;
   keep it as fallback.
5. **Harness:** `site` scenario: ray casts for (a) Kerbal X lowest point vs pad deck under it, (b) runway threshold from
   facility geometry vs `ResolveRunwayBodyFixedPosition`, (c) runway axis heading. Screenshots `site-pad.png` (VAB in view)
   and `site-runway.png` (Aeris 4A on the runway). Look at them before reporting.
6. **Finish:** `dotnet test Periapsis.sln`; `powershell -File unity/sync-plugins.ps1`; Unity offline compile; Godot build no
   new warnings; rerun baselines; README scenario table; roadmap step 2 progress.

## Acceptance criteria

- [x] Site frame derived from geodetic directions, with tests against independent values
- [x] Unity-vs-site-frame numbers reported (or MCP unreachable stated)
- [x] Facility order/tier/action rules only in `data/Scene`
- [ ] Godot shows facilities (done); deck gap < 0.1 m (NOT met: pad 0.1208 m, Aeris 0.927 m, see Outcome); runway threshold and heading agree with the sim (numbers)
- [x] Screenshots viewed and described
- [x] `dotnet test` green; plugins synced; Unity offline compile OK; Godot build clean; Godot `launch` unchanged
- [x] Docs updated

## Notes

- Unity C# 9; `data/` no engine types; SPDX headers; one Godot class per file.
- Do not commit. Report files, tests, numbers, screenshot paths, and every check not run.
