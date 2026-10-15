# 258-godot-presentation-head.md — Godot 4 as a second presentation head

**Status:** DONE (2026-10-15). Shipped: `FlightSessionBootstrap` shared by both heads, a `godot/` head on a
double-precision Godot 4.7.2 .NET build (flight scene, harness), ADR-016. Deferred: visual proof of the lateral side
(asymmetric craft), the follow-ups in `godot/README.md` (the Godot roadmap).

**Fixes:** none. Found and logged in `known-bugs.md`: the world clock stalls for the probe-fallback vessel; resume
from a pad quicksave drops the craft 0.46 m (both predate this plan).

## Outcome (2026-10-15)

| Check | Result |
|---|---|
| `dotnet test` | 821/821 data, 2400/2400 sim |
| Godot `-harness selftest` | 32 checks pass |
| Godot `pad-idle`, Kerbal X | altitude 13.7079 m → 13.7079 m over 10 s |
| Godot `launch`, Kerbal X | 3895.4942 m, 264.8431 m/s at 30 s, stage 7→6, parts 73→70, nose-up screenshot |
| Unity parity (`PeriapsisHarness.Plan258LaunchParity`, same steps and controls) | identical to four decimals on every field |
| Unity pad, runway (Aeris 4A), resume after bootstrap switch | all work; resume behaviour identical to main (main's Unity code run with this plan's edits stashed) |
| Asymmetric craft (one landing leg removed) | sim and Godot node positions agree on the side; **screenshots do not show the gap clearly, not proven visually** |

Caught at finish: the bootstrap set `PERIAPSIS_KSP_INSTALL` for the life of the process, which leaked into later
tests and failed `ControlFrame089Tests.Kinematic_fallback_rates_are_control_frame_rates_too` in one full-suite run
(the `CoastingHoldTests` trap). It is now set only for the bootstrap call and restored. Every read of it is inside
`DemoFreePlaySession.Create`, and the Unity parity run after the change gave the same numbers.

The gravity-angle field in the harness compares two quantities built from the same snapshot numbers, so its 0°
proves node placement only, not an independent frame fact.

## Goal

Periapsis can be launched in **Godot 4 (.NET)** as well as Unity, from the same `sim/` and `data/`
source, with the two heads living side by side in the repo. The first Godot milestone is a flight
scene: pick an install and a craft, see the home body and the vessel on the pad, throttle up, stage,
steer, and watch it fly with a minimal HUD. Unity stays the primary head; nothing about it changes
for players.

The point is not visual parity. It is to (a) prove ADR-002 ("an engine change ports a renderer, not a
game") with a working second renderer, (b) find every piece of game logic that has leaked into the
Unity layer, and (c) give us a host where the moddability story (`docs/12` §3–4, ADR-011) can be
tested on a modern .NET runtime with unloadable plugins — the reason the owner ranks this engine
highly.

## Background

- **The seam already exists.** `sim/Presentation/SimPresentationAdapter.cs` projects the world to
  engine-free snapshots (`RenderFrameSnapshot`, `RenderVesselSnapshot`, `RenderPartSnapshot`,
  `FlightHudSnapshot`, …). `DemoFreePlaySession` is the stepped game. `data/Model/MuMeshExtractor`
  and `data/Texture/TextureResolver` already parse models and textures without Unity.
- **But the Unity host does more than present.** `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs`
  (~2,700 lines) assembles the session itself: generates the stock body config text, loads the part
  catalogue, resource densities, drag cubes, physics config and localization, resolves runway spawn
  points, and builds the elevation sampler (`DemoFreePlayHost.cs` ~L330–480). A second head would
  have to duplicate all of that. That duplication is the main finding this plan acts on.
- **Runtime.** Godot 4 .NET runs on .NET 8, so the Godot project references `sim/` and `data/` as
  normal `ProjectReference`s and gets their `net8.0` builds. No plugin DLL copying, no C# 9 limit.
- **Axes.** `docs/23` §1.2: the sim inertial frame is right-handed, Z-up; Unity display is
  `(x, y, z) → (x, z, y)`, a **mirror**, which is the source of the X-flip rules there. Godot is
  right-handed, Y-up. The mapping `(x, y, z) → (x, z, −y)` is a **proper rotation** (determinant +1),
  so the Godot head needs no mirror for sim directions. However `.mu` meshes are authored in Unity's
  left-handed space, so model data **does** need one reflection (negate one axis and reverse triangle
  winding) on import. This is the highest-risk seam in the plan.

## Solution

### 1. A shared, engine-free session bootstrap

Extract the "build a `DemoFreePlaySession` from an install + entry intent" logic out of
`DemoFreePlayHost` into an engine-free class in `sim/Presentation/` (working name
`FlightSessionBootstrap`). Inputs: install root, cache root, craft path, launch site, body id, resume
save (optional). Output: the session plus the loaded catalogues the heads also need (part catalogue,
localization). The elevation sampler comes from `data/Scene/BodyElevationSampler` via an engine-free
loader; whatever `BodyHeightMapLoader` does in Unity today that is not Unity-specific moves with it.

The Unity host is switched to call it. This is the one change to existing behaviour in the plan and
it has to be regression-checked in the Editor (pad, runway, resume). Doing it now, rather than letting
Godot copy the code, is deliberate: two copies of spawn logic would drift within weeks.

Anything else found during implementation that is game logic living in a Unity script (spawn rules,
staging decisions, input → control mapping that is not engine input handling) is **listed**, not
moved — see "Seam audit" below.

### 2. The Godot project

A new top-level `godot/` directory, a sibling of `unity/`:

- `project.godot`, `Periapsis.Godot.csproj` (Godot.NET.Sdk, `net8.0`, references `sim/` and
  `data/`), one boot scene with a single root script. All other nodes are built in code, mirroring the
  Unity rule that scenes are generated, not hand-edited (`unity/README.md`).
- The Godot project is **not** added to `Periapsis.sln`, so `dotnet test` and the existing tooling
  never need the Godot SDK. It has its own solution file.
- Exact Godot version is recorded in `godot/README.md` and `project.godot`; upgrades are deliberate,
  same rule as ADR-003.
- Modern C# is allowed under `godot/` (it is not Unity). Code style otherwise follows the repo.

### 3. What the Godot head renders (milestone scope)

| Area | Milestone behaviour | Explicitly not in scope |
|---|---|---|
| Boot | Install path and craft from command-line args (same names as `BootArguments`: `-craft`, `-site`) plus a `-install` arg; fallback to the same settings file Unity's `ContentRootSettings` uses | Start menu, path picker UI |
| Bodies | Each body a sphere at its camera-local position and rotation, textured with its colour map where one loads | Terrain quadtree, height-mapped surface, atmosphere, scaled space tricks |
| Vessel | Parts from `.mu` via `MuMeshExtractor` → Godot `ArrayMesh`, poses from `RenderPartSnapshot`, main texture via `TextureResolver` (DDS/PNG), one standard material | Original shaders, emissives, part animations, variants, plumes, smoke |
| Ground | The pad as flat ground at the launch site so the craft visibly sits on it | Space-centre buildings |
| Camera | Orbit camera around the vessel root (mouse drag, wheel zoom) | Map view, free camera |
| Input | Throttle, stage, pitch/yaw/roll, SAS toggle, time warp — same default keys as `InputBindings` | Rebinding UI |
| HUD | One text panel from `FlightHudSnapshot`: altitude, speed, throttle, stage, UT | Navball, staging stack, part windows |
| Lighting | One directional light along the snapshot's sun direction | Shadows tuning |

Floating origin: the snapshots are already camera-local float32 (`docs/19`), so the Godot head
consumes them exactly as Unity does.

**Engine build (changed 2026-10-15, owner decision).** The head targets a **double-precision**
Godot build from the start, because that is the build we would actually ship; official binaries are
single-precision only. Godot 4.7.2-stable is built from source with `precision=double` and the .NET
module (llvm-mingw toolchain, no MSVC needed), its C# glue and `Godot.NET.Sdk` packages are generated
from that build into a local NuGet feed, and `godot/` references that feed. The milestone still
consumes the camera-local float32 snapshots unchanged; dropping the rebasing to use double positions
end to end is the follow-up experiment. Build steps live in `godot/README.md` and a `.ps1`/`.sh`
script pair (ADR-015).

### 4. Verification harness for the Godot head

Godot has no MCP bridge, so agents need another way to see results. Add a `-harness <scenario>` boot
argument: load the craft, run the scenario for N sim seconds, write a JSON report (UT, altitude,
vertical speed, stage, part count, frame time) and a PNG screenshot, then quit. Two scenarios:
`pad-idle` (10 s, nothing pressed) and `launch` (full throttle, stage, 30 s). The same scenarios
already exist conceptually in `PeriapsisHarness`; the JSON numbers from both heads must agree
because both run the same sim.

### 5. Seam audit

While implementing, keep a list in this plan's companion task doc of every Unity-side behaviour the
Godot head had to replicate that is not presentation (anything a headless run would also need).
Each entry gets a one-line "should move to sim/data" note. That list is a deliverable; acting on it
is future work.

### 6. Docs

- `docs/07-architecture-decisions.md`: **ADR-016 — Godot as a second, experimental presentation
  head**. Unity remains primary (ADR-003 unchanged). Records why: ADR-002 proof, moddability on .NET 8
  (ADR-011 options become cheaper), MIT licence. Records the axis finding above.
- `godot/README.md`: version, how to open, how to run with args, harness usage, axis rule.
- `AGENTS.md`: a short section — `godot/` uses modern C#, references sim/data directly (no sync
  step), axis rule differs from Unity's (cite `docs/23`), and a change under `sim/Presentation/` now
  has two consumers.
- `docs/23-axes-and-handedness.md`: add the Godot display frame row and the mesh-import reflection.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/FlightSessionBootstrap.cs` | New | Engine-free session assembly shared by both heads |
| `data/Scene/` (elevation-map loading) | New/Modify | Engine-free counterpart of what `BodyHeightMapLoader` loads, if any Unity-only code sits in that path |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | Call the bootstrap instead of assembling the session inline |
| `tests/Periapsis.Sim.Tests/FlightSessionBootstrapTests.cs` | New | Bootstrap produces the same session as the old inline path (part count, spawn position, body) |
| `godot/project.godot`, `godot/Periapsis.Godot.csproj`, `godot/Periapsis.Godot.sln` | New | The head itself |
| `godot/Main.tscn` + `godot/Scripts/*.cs` | New | Boot, session host, body/vessel/ground renderers, camera, input, HUD, harness |
| `godot/README.md` | New | How to run, version, axis rule |
| `godot/.gitignore` | New | `.godot/`, build outputs |
| `docs/07-architecture-decisions.md` | Modify | ADR-016 |
| `docs/23-axes-and-handedness.md` | Modify | Godot frame + mesh reflection |
| `AGENTS.md` | Modify | Rules for the second head |
| `docs/plans/backlog/README.md` | Modify | Follow-ups below |

## Implementation Order

1. **Bootstrap extraction** (sim/data + tests), then switch the Unity host to it, then
   `unity/sync-plugins.ps1`, then in-Editor regression (pad, runway, resume). Nothing Godot-side
   starts until this is green, because everything else depends on it.
2. **Godot project skeleton**: project files, csproj with references, boot script that parses args,
   builds the session via the bootstrap, steps it in `_Process` and prints UT to the console. Proves
   the toolchain with zero rendering.
3. **Coordinate conversion helpers** (sim → Godot directions/quaternions, `.mu` mesh reflection) with
   unit-style checks inside the Godot project.
4. **Renderers**: bodies, vessel parts, pad ground, light, camera.
5. **Input and HUD**.
6. **Harness mode** and the two scenarios.
7. **Docs**: ADR-016, `docs/23`, `AGENTS.md`, `godot/README.md`, backlog entries, seam audit list.

Blocks 4 and 5 can run in parallel after block 3.

## Verification

**Independent-truth checks (the seam tests).** Each has an answer known without the code:

| Check | Expected | Catches |
|---|---|---|
| Gravity direction: harness log of the vessel's camera-local down vs vector to body centre | Angle < 1° | Frame/sign errors in body placement |
| A craft with a known left/right asymmetry (single radial part on one side) viewed from behind in both heads | Part on the same side in both screenshots | The Unity-mesh reflection, missing or doubled |
| Triangle winding: parts render with back-face culling on | No inside-out parts | Winding not reversed with the reflection |
| Engine thrust in `launch` scenario | Vessel rises along its own +Y (nose), screenshot shows nose up | Quaternion conversion |
| Sun-lit side of the home body vs snapshot sun direction | Lit hemisphere faces the sun | Light direction mapping |

**Parity checks.** Run `launch` in the Godot harness and the equivalent Unity harness scenario with
the same craft: altitude and vertical speed at t = 30 s agree to within one physics step's worth.
They run the same sim, so a mismatch means the bootstrap or input path differs between heads.

**Regression (Unity).** Pad launch, runway launch and resume-from-save behave exactly as before the
bootstrap extraction. Full `dotnet test` suite green.

**Platforms (ADR-015).** Godot head runs on Windows (verified); macOS/Linux compile-checked and
listed as owner checks.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Mesh reflection wrong or applied twice | High | Asymmetric-craft screenshot check above; reflection lives in one helper with one test |
| Bootstrap extraction changes Unity behaviour | High | Equivalence tests + in-Editor pad/runway/resume check before any Godot work |
| Hidden game logic in other Unity scripts makes Godot behave differently | Medium | Harness parity check; seam audit list |
| Two heads double the cost of every presentation-facing sim change | Medium | Godot head stays minimal; ADR-016 says it may lag Unity; only `sim/Presentation` contract changes must keep it compiling |
| Godot C# API differences (no MCP, different debugging) slow agents | Medium | Harness JSON + screenshot loop from block 6; console logging |
| DDS formats Godot's runtime loader does not accept | Low | Fall back to untextured parts and log which; texture fidelity is out of scope |
| Godot.NET.Sdk version pinning / NuGet restore on fresh machines | Low | Pin SDK version in csproj, document in README |

## Future Enhancements

1. **Moddability spike on the Godot head**: load and unload a plugin DLL built against `Periapsis.Api`
   via a collectible `AssemblyLoadContext`; load a part model and a text shader from a mod folder at
   runtime. Feeds ADR-011.
2. On the double-precision build: drop camera-local float32 rebasing and measure jitter in orbit.
3. Terrain: port the quadtree renderer using the same `data/Scene` height data.
4. Act on the seam-audit list: move each item into `sim/`/`data/` so both heads share it.
5. Start menu, path picker and settings on Godot `Control` nodes.
6. Plumes and smoke on `GPUParticles3D`.
