# 263 task — Facility collision without a physics engine

Read `docs/plans/263-godot-facility-collision.md` first, then `AGENTS.md`, `godot/README.md`, `docs/23-axes-and-handedness.md`,
and plan 262's Outcome section. Branch `263-godot-facility-collision` is checked out. Stay inside this repo except for the tool paths below.

## Read for context

- `unity/Assets/Periapsis/Scripts/VesselCollisionProbe.cs` (all), `SpaceCenter/FacilityCollisionBuilder.cs`, `FacilityGroundSurface.cs`, `FacilityIdentity.cs`
- `sim/Presentation/DemoFreePlaySession.cs`: `FacilityCollisionReady`, `ReportFacilityContacts`, `ReportContactSurfaceHits`,
  `ReportRoofPlane`, `ReportHullSurfaceHits`, `ReportSupportingSurface`, `GetFacilityCollisionSpheres`, `ContactReadouts`,
  `HullPointsVesselFrame`, `DescribeSiteSurfaces`, `DescribeVesselRest`, the contact/wheel-load describe methods
- `data/Scene/SpaceCentreSiteFrame.cs`, `FacilitySiteSource.cs`, `FacilitySelection.cs` (plan 262)
- `godot/Scripts/SpaceCentreNodes.cs`, `FacilityTreeBuild.cs`, `MeshRayCast.cs`, `SiteCheck.cs`, `Boot.cs`, `Harness.cs`
- `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` (launch/runway helpers, `DriveRunway`)

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --path godot -- -install "C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program" -craft "<install>/Ships/VAB/Kerbal X.craft" -harness <scenario> -out <temp dir>`; runway: `-site runway` with `Ships/SPH/Aeris 4A.craft`.
- Unity offline compile: `AGENTS.md` recipe; Unity `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`; csproj in temp.
- Unity MCP via ToolSearch ("unity") for block 5 and the Unity parity numbers. If unreachable, say so.

## Blocks

0. **Baseline:** Godot `pad-idle`, `launch`, `site` JSON (runway variant too). Unity via MCP: Kerbal X pad and Aeris runway
   contact/wheel-load describe output after 2 s settled.
1. **Classification** in `data/Scene`; Unity builder uses it; Unity collider counts per facility unchanged (log before/after).
2. **Collision world** in `sim/Collision` (new folder, follow `sim/` conventions): triangles + oriented boxes, BVH, ray (with
   upward filter), sphere cast, closest point. Tests per the plan, including BVH-equals-brute-force on the real facility set
   (install-backed test pattern).
3. **Probe** in `sim/Collision`, moved verbatim from Unity (same tunables, same order, same guards). Session runs it after its
   step when a world is attached, and sets `FacilityCollisionReady`. Unit tests per the plan.
4. **Godot:** build the world from the site data at boot, attach it. Harness `contacts`: after 2 s settled, write the session's
   contact/wheel-load describe output and contact radius for Kerbal X on the pad and (separate run) Aeris 4A on the runway;
   then a 20 s full-throttle Aeris roll (lateral offset from centreline and heading at the end). Rerun `launch` and `site`.
5. **Unity shadow run:** harness method that builds the sim world in Unity's session and runs the sim probe beside PhysX
   without reporting, logging both per field for a few hundred frames, pad and runway. Report the differences.
6. **Finish:** `dotnet test Periapsis.sln`; `powershell -File unity/sync-plugins.ps1`; Unity offline compile; Godot build no new
   warnings; docs: README scenario table, roadmap step 2 marked done (link 261–263), plan Outcome with all numbers.

## Acceptance criteria

- [x] Probe algorithm and classification live in `sim/`/`data/`; Unity's PhysX probe unchanged in behaviour (collider counts per facility identical before and after; the probe only stores what it reported)
- [x] Cast tests against hand values; BVH = brute force on the real set (10,000 rays, 400 sweeps)
- [x] Godot: `FacilityCollisionReady` true; Kerbal X deck gap 0.1208 m and Aeris wheel gap -0.9694 m re-measured (still outside 0.1 m; the Aeris mesh needs suspension posing, step 3)
- [ ] Head parity: contact radius (0.3 mm) and main wheels (-0.5 %, after a 10 s settle) pass; the Aeris nose wheel is 1.0 to 1.6 kN apart (NOT within 2 %, 0.5 to 0.9 % of the weight); at the 2 s mark the mains are +2.2 % (NOT met); see Outcome
- [x] Unity shadow-run differences reported
- [x] Godot `launch` 30 s altitude 3895.4942 m vs Unity's 3895.4942 m
- [x] `dotnet test` green (Data 920, Sim 2479); plugins synced; Unity offline compile OK; Godot build clean (24 warnings, as before)
- [x] Docs updated

## Notes

- Unity C# 9; `sim/` no engine types; SPDX headers; one Godot class per file.
- Do not tick an unmet criterion; write the number instead.
- Do not commit. Report files, tests, numbers, screenshot paths, and every check not run.
