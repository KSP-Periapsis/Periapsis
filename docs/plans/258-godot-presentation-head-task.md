# 258 — Godot presentation head: task

Read `docs/plans/258-godot-presentation-head.md` for full architectural context. Do not commit.

## Read first

- `AGENTS.md` (repo rules), `unity/README.md` (why scenes are generated, C# rules for Unity only)
- `docs/07-architecture-decisions.md` ADR-001, ADR-002, ADR-003, ADR-015
- `docs/19-camera-and-origin-contracts.md` (camera-local float32 snapshots)
- `docs/23-axes-and-handedness.md` — all of it. The Godot frame differs from Unity's; see plan "Background → Axes"
- `sim/Presentation/SimPresentationAdapter.cs`, `RenderFrameSnapshot.cs`, `FlightHudSnapshot.cs`, `DemoFreePlaySession.cs` (`Create`, `Step`)
- `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` (`Start` through session creation, ~L300–520, and the `Update` step loop ~L1200–1260)
- `unity/Assets/Periapsis/Scripts/ContentRootService.cs`, `BootArguments.cs`, `BodyHeightMapLoader.cs`, `InputBindings.cs`, `MeshConverter.cs`, `TextureLoader.cs`, `PartLoader.cs` (how `.mu` data becomes a Unity mesh; mirror its logic, not its engine types)
- `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` (scenario shape to match)

## Blocks

### Block 1 — Engine-free session bootstrap (do first, alone)

- New `sim/Presentation/FlightSessionBootstrap.cs`: everything `DemoFreePlayHost` does to go from
  install root + cache root + entry intent (craft path, site, body id, optional resume save) to a
  `DemoFreePlaySession`, plus the loaded part catalogue and localization the heads need afterwards.
  No `UnityEngine` types. If `BodyHeightMapLoader` holds non-Unity loading logic needed for the
  elevation sampler, move that part into `data/Scene/` and leave a thin Unity wrapper.
- `DemoFreePlayHost.cs`: replace the inline assembly with a call to the bootstrap. Keep log messages
  and fallbacks (runway → pad) behaviourally identical. C# 9 rules apply to this file.
- New `tests/Periapsis.Sim.Tests/FlightSessionBootstrapTests.cs`: with the repo's existing test
  fixtures (see how other session tests get content), assert pad spawn, runway spawn and orbital
  spawn produce the expected body, part count and spawn position. Assert against independently known
  values (craft file part count, runway constants in `DemoFreePlaySession`), not recomputed ones.
- Run `dotnet test`, then `unity/sync-plugins.ps1`.

### Block 2 — Godot project skeleton (after Block 1)

- `godot/project.godot`, `godot/Periapsis.Godot.csproj` (Godot.NET.Sdk 4.7.2 from the local NuGet
  feed produced by the double-precision engine build — see plan §3 "Engine build"; `nuget.config` in
  `godot/` points at the git-ignored relative folder `godot/.nuget-local/` the build script pushes
  the packages into — never a hardcoded user path, `net8.0`, `ProjectReference` to `../sim/Periapsis.Sim.csproj` and
  `../data/Periapsis.Data.csproj`), `godot/Periapsis.Godot.sln`, `godot/.gitignore` (`.godot/`, `bin/`, `obj/`).
- `godot/Main.tscn`: one root `Node3D` with the boot script. Nothing else in the scene file.
- `godot/Scripts/Boot.cs`: parse `-install`, `-craft`, `-site`, `-harness` (match `BootArguments`
  names), fall back to the settings file `ContentRootSettings` reads. Build the session with the
  bootstrap. Step it in `_Process` with the frame delta and time-warp factor the same way the Unity
  host does. Print UT once a second.
- Do **not** add the Godot project to `Periapsis.sln`.
- Done when: running the project with a valid install prints advancing UT and no exceptions.

### Block 3 — Coordinate conversion (after Block 2)

- `godot/Scripts/GodotFrames.cs`: sim direction/position → Godot `(x, z, −y)`; sim `Quat` → Godot
  `Quaternion` consistent with that rotation; Unity-authored `.mu` mesh data → Godot (negate X,
  reverse triangle winding, convert normals/tangents the same way). One place, documented with a
  pointer to `docs/23`.
- Self-checks run at boot under `-harness selftest`: a rotation by the converted quaternion matches
  converting the rotated vector; the converted mapping has determinant +1; the mesh conversion has
  determinant −1 and flips winding. Fail loudly.

### Block 4 — Renderers (after Block 3; parallel with Block 5)

- `BodyNodes.cs`: one `MeshInstance3D` sphere per `RenderBodySnapshot`, radius from the snapshot,
  rotation from `RotationAngle` about the converted polar axis, colour map via the body texture path
  Unity's `BodyTextureLoader` uses, untextured fallback.
- `VesselNodes.cs`: vessel root at the snapshot's camera-local position and attitude; one child per
  `RenderPartSnapshot` posed exactly as `docs/23` §1.1–1.2 prescribe (part poses are assembly frame →
  body frame via the adapter; check what the snapshot already contains before converting again).
  Meshes from `MuMeshExtractor`, cached per part name. Main texture via `TextureResolver`; load DDS
  and PNG through Godot's `Image` runtime loaders; untextured fallback with one log line per texture.
- `PadGround.cs`: flat quad under the launch site so the craft visibly rests on it.
- `SunLight.cs`: `DirectionalLight3D` along the snapshot sun direction.
- `OrbitCamera.cs`: orbits the vessel root; mouse drag rotates, wheel zooms.

### Block 5 — Input and HUD (after Block 3; parallel with Block 4)

- `FlightInput.cs`: default keys from `InputBindings` (throttle up/down/max/cut, stage, pitch/yaw/roll,
  SAS, warp up/down) mapped to the same session calls the Unity host makes. Only engine input
  handling here; if a mapping needs logic, record it in the seam audit instead of copying it.
- `Hud.cs`: a `Label` showing altitude, surface speed, vertical speed, throttle, current stage, UT
  and warp from `FlightHudSnapshot`.

### Block 6 — Harness (after Blocks 4 and 5)

- `-harness pad-idle` (10 s, no input) and `-harness launch` (full throttle, stage once, 30 s).
- Write `harness-<scenario>.json` (UT, altitude, vertical speed, stage, part count, mean/max frame
  time, camera-local gravity-vs-body-centre angle) and `harness-<scenario>.png`, to a path given by
  `-out` (default: user data dir). Then quit with exit code 0, or non-zero on exception.
- Add the matching `launch` scenario to `PeriapsisHarness.cs` if it does not exist, writing the same
  JSON fields, for the parity check.

### Block 7 — Docs (last)

- `docs/07-architecture-decisions.md`: ADR-016 as described in the plan §6.
- `docs/23-axes-and-handedness.md`: Godot display row in §1's table; the mesh-import reflection rule.
- `AGENTS.md`: short "Second head (Godot)" section per plan §6.
- `godot/README.md`: Godot version, opening, args, harness, axis rule. `.ps1` and `.sh` run examples (ADR-015).
- `docs/plans/backlog/README.md`: the plan's Future Enhancements 1–6 as entries.
- Append the **Seam audit** list to the end of this task doc: each Unity-side behaviour the Godot head
  had to copy that is not presentation, with file, one-line description and "move to sim/data" note.

## Acceptance criteria

- [x] `dotnet test Periapsis.sln` green; new bootstrap tests assert against independent values
- [x] `unity/sync-plugins.ps1` run; Unity compiles; pad, runway and resume launches unchanged (owner/Editor check)
- [x] `dotnet build godot/Periapsis.Godot.csproj` succeeds with no new warnings
- [x] `-harness selftest` passes
- [x] `-harness pad-idle`: vessel stays on the pad; altitude change < 0.5 m over 10 s; screenshot shows body, pad, vessel
- [x] `-harness launch`: vertical speed > 0 at 30 s; nose-up in screenshot; gravity angle < 1°
- [ ] Asymmetric craft: radial part on the same side in Godot and Unity screenshots from the same viewpoint (Godot half done in plan 260; Unity capture not run there)
- [x] No inside-out parts with back-face culling on (Kerbal X pad and launch screenshots)
- [x] Unity and Godot `launch` JSON agree on altitude and vertical speed at 30 s within one physics step
- [x] No `UnityEngine` or `Godot` types under `sim/` or `data/`
- [x] ADR-016, `docs/23`, `AGENTS.md`, `godot/README.md`, backlog updated; seam audit list present

## Notes

- Never claim a check passed without its JSON/screenshot existing; the reviewer will open them.
- Keep the Godot head small. If something needs more than the milestone table in the plan, stop and
  note it as a follow-up instead.
- Godot node scripts must be `partial` classes. One class per file, file name = class name.
- Paths through `Path.Combine`; no Windows-only APIs (ADR-015).
- SPDX header on every new file, as in existing sources.

## Seam audit (found while building the Godot head, 2026-10-15)

Game logic that sits in a Unity script and that the Godot head had to copy, or will need, because it is not
presentation. Each should move to `sim/`/`data/`; tracked in `godot/README.md` step 1.

| Where | What | Move to |
|---|---|---|
| `DemoFreePlayHost.TryResolveRunwaySpawn`, `SpawnVesselFromPath` | A second runway resolution path, duplicating `FlightSessionBootstrap` | Delete in favour of the bootstrap — **moved, plan 260** (`DemoFreePlaySession.TrySpawnCraftAtSite`; the host copy is deleted) |
| `DemoFreePlayHost.Start` (resume branch) | Loading vessels from a save, clearing and re-adding them, setting UT, `ApplyLoadedVesselState` | `sim/Save` or the bootstrap — **moved, plan 260** (`FlightResume.Apply`) |
| `DemoFreePlayHost.SpawnOrbital`, `ResolveDockingPairCraftPath`, `ExitHubCamera` | Spawn and hub decisions | `sim/Presentation` — craft choice **moved, plan 260** (`OrbitalSpawnCraft.Resolve`); `ExitHubCamera` is camera/scene and stays in Unity; the "resume of a save with no vessel enters the hub" test is one line left in `Start` |
| `DemoFreePlayHost.LaunchManifestByPartId`, `UseGameRosterForLaunch` | Crew manifest and roster rules | `sim/Crew` — **moved, plan 260** (`LaunchCrew`, `DemoFreePlaySession.UseGameRosterForLaunch`); the host keeps the file read |
| `DemoFreePlayHost.HandleCrewInput`, `AutosaveFlight`, `WorldState` writes, `EnterSpaceCenterMode` | App state and crew rules | `sim/Presentation` — **deferred**: `HandleCrewInput` to roadmap step 9 (EVA), `AutosaveFlight`/quicksave to step 6 (saves), `EnterSpaceCenterMode` stays (camera/scene) |
| `DemoFreePlayHost` (Start) | Craft mass/thrust/TWR and torque-balance diagnostics, flight log rows | `sim/Presentation` diagnostics — summary and torque text **moved, plan 260** (`SessionDiagnostics`); the CSV flight-log rows stay in Unity |
| `PartLoader.ExtractModelPath` → copied as `godot/Scripts/VesselNodes.PartModelPath` | Part model path resolution, `_v2` and single-`.mu` fallbacks | `data/Parts` — **moved, plan 259** (`PartModelPathResolver`) |
| `BodyRenderer.BodyTextureNames` → copied as `godot/Scripts/BodyNodes.BodyDiffuseNames` | Body colour-map name table | `data/Scene` — **moved, plan 259** (`BodyTextureNames`) |
| `DemoFreePlayHost.ApplyFlightInput` → copied into `godot/Scripts/FlightInput.cs` | Throttle ramp, attitude rate (45°/s), warp stepping | `sim/Presentation` flight-input rules — **moved, plan 259** (`FlightInputRules`); crew, gear, dock, cheats and dev keys stay for plan 260 |
| Pad contact height | Unity calibrates via surface co-rotation (`SurfaceFrameTheta`); the Godot head from the vessel's lowest point | Decide one rule in `sim/Presentation` — **deferred to roadmap step 2** (terrain and facilities) |

Not game logic, staying in Unity: `PlaceKscAnchor`, `SiteHeadingCorrectionDegrees`, KSC anchor rotation.
