# Periapsis

Clean-room engine codebase. **Original code only.** Player-supplied install for game data.  
Specifications live in `docs/` (and are maintained upstream in the monorepo’s `format-docs/` for RE work).

## Git

This directory is its **own git repository** (`main`), separate from any parent workshop folder.

- History should contain only clean-room code and specs — never game binaries or decompiled sources.
- Clone/push this repo alone when sharing implementation work.
- Spec authors may still edit `format-docs/` elsewhere; refresh `docs/` here when starting a new implementer brief.

## Layout

```
Periapsis/
  data/           # Format loaders (Periapsis.Data) — config, textures, .mu
  tools/Validate/ # Corpus validator CLI
  tools/Headless/ # Rails session tick host (no Unity)
  tests/          # Unit tests
  docs/           # Format & architecture specs (clean-room inputs)
  allowlists/     # Known residuals (e.g. one .mu file)
  sim/            # Sim core: frames, two-body Kepler, physics, resources/staging, docking, save/load, world
  unity/          # Unity 6 presentation host (terrain, part rendering, walking character, demo free-play)
```

The `unity/` folder is a Unity 6 project that loads the sim as precompiled
plugins. See [`unity/README.md`](unity/README.md) for setup. First-run path
picker (U3) lets users select a reference install; demo-only fallback always
available. Real stock parts load with real geometry, textures, and materials
(U4/U5, `PartsViewer` scene); real per-body terrain (quadsphere + elevation
maps + colour/water shading) and an on-foot walking character under real
gravity are implemented in `FreePlay` (see `docs/plans/006`–`009`).

This tree is the **product**. Do not implement against decompiled or reconstructed game sources.

## Requirements

- .NET 8 SDK  
- A legally owned game install (path passed at runtime; never committed)

## Build & test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 10 --dt 1
# default: demo bodies + demo craft when content/ files are present
dotnet run --project tools/Headless -- --steps 5 --dt 1 --craft content/demo-craft.craft --parts content/demo-parts.cfg --bodies content/demo-bodies.cfg --body 2 --alt 200000
# vacuum physics burn then dual-mode handoff to rails
dotnet run --project tools/Headless -- --steps 30 --dt 1 --physics --burn-seconds 5
dotnet run --project tools/Headless -- --steps 10 --dt 1 --physics --burn-seconds 3 --flow-mode StagePriority
# atmosphere + drag inside demo body scale height
dotnet run --project tools/Headless -- --steps 15 --dt 1 --physics --no-handoff --atmosphere --alt 15000 --burn-seconds 0
# thruster from demo.engine MODULE; stage drop at UT=5
dotnet run --project tools/Headless -- --steps 15 --dt 1 --physics --no-handoff --burn-seconds 10 --flow-mode StagePriority --activate-stage-at 5
# rails impulsive Δv (orbital local P/N/R, m/s); SMA rises after burn
dotnet run --project tools/Headless -- --steps 15 --dt 1 --dv-prograde 80 --dv-at 2
# circular→circular Hohmann to altitude (m); rails-only
dotnet run --project tools/Headless -- --steps 10 --dt 1 --alt 200000 --hohmann-to-alt 400000
# two vessels on rails; sample range/phase; optional dock
dotnet run --project tools/Headless -- --steps 15 --dt 10 --alt 200000 --target-alt 200000 --target-phase-deg 45
dotnet run --project tools/Headless -- --steps 5 --dt 1 --alt 200000 --target-alt 200000 --target-phase-deg 0 --try-dock --dock-distance 1000
# partial FLIGHTSTATE save/load (not stock career .sfs)
dotnet run --project tools/Headless -- --steps 5 --dt 1 --save out/demo-flight.cfg
dotnet run --project tools/Headless -- --load out/demo-flight.cfg --steps 5 --dt 1
dotnet run --project tools/Headless -- --steps 3 --dt 1 --target-alt 200000 --target-phase-deg 15 --save out/two.cfg
# dock then undock (bookkeeping); SOI transitions print as "soi: UT=… body=A -> body=B"
dotnet run --project tools/Headless -- --steps 8 --dt 1 --alt 200000 --target-alt 200000 --target-phase-deg 0 --try-dock --dock-distance 1000 --try-undock --undock-at 4 --save out/after-undock.cfg
# synthetic thermal on physics path (temp= on samples)
dotnet run --project tools/Headless -- --steps 20 --dt 1 --physics --no-handoff --atmosphere --alt 15000 --thermal --burn-seconds 0
# free-play surface/pad spawn (not a mission) + short loft
dotnet run --project tools/Headless -- --surface --steps 5 --dt 1
dotnet run --project tools/Headless -- --surface --physics --no-handoff --atmosphere --burn-seconds 20 --steps 25 --dt 1
# free-play rails time warp (operator control; not a mission timer)
dotnet run --project tools/Headless -- --steps 10 --dt 1 --warp 100
dotnet run --project tools/Headless -- --steps 5 --dt 1 --alt 200000 --target-alt 200000 --target-phase-deg 30 --warp 50
# free-play decouple → debris vessel (no prior dock; not mission undock)
dotnet run --project tools/Headless -- --steps 8 --dt 1 --decouple-at 2 --decouple-sep 15
# multi-body free-play: moon LEO / place near moon SOI (not a mission)
dotnet run --project tools/Headless -- --body 3 --alt 50000 --steps 10 --dt 1
dotnet run --project tools/Headless -- --near-body 3 --steps 5 --dt 1
# free-play status telemetry on stderr (start + end); suppress with --no-status
dotnet run --project tools/Headless -- --steps 5 --dt 1
# content roots (U1): demo-only default; optional reference install (read-only, no copy)
dotnet run --project tools/Headless -- --print-content-roots --steps 0
dotnet run --project tools/Headless -- --demo-only --steps 2 --dt 1
# dotnet run --project tools/Headless -- --install "C:\path\to\reference-install" --steps 1
```

## Demo content

Committed under `content/` (synthetic only — not stock):

- `content/demo-bodies.cfg` — Periapsis `BODY` catalogue for Headless / SOI tests  
- `content/demo-parts.cfg` — PART defs; staged tanks; `demo.engine` MODULE  
- `content/demo-craft.craft` — two-part craft with links + CoM offset  
- `content/demo-resources.cfg` — `RESOURCE_DEFINITION` LiquidFuel density 0.005  
- `content/README.md` — demo keys, thruster MODULE, stage-activate CLI  

## Validate against an install

```powershell
cd Periapsis
dotnet run --project tools/Validate -- --root "C:\Path\To\Install" --mode cfg
dotnet run --project tools/Validate -- --root "C:\Path\To\Install" --mode tex-ref
dotnet run --project tools/Validate -- --root "C:\Path\To\Install" --mode mu --allow-residual
dotnet run --project tools/Validate -- --root "C:\Path\To\Install" --mode mu-mesh --allow-residual
dotnet run --project tools/Validate -- --mode mu-obj --mu "path\to\model.mu" --out "out\obj"
```

Modes and exit codes: `docs/13-validation-harness.md`.

## Current implementer task

**No active `NEXT.md` brief right now** — the last one (U5 derived cache / texture loading) is done and
the file was removed; a new one hasn't been written yet. Until a new brief exists:
`docs/00-project-plan.md` has just been reconciled with the actual implementation state below (as of
2026-08-16) and its `## 7. Milestones` / `## 8. Risk register` / `## 10. Next actions` sections are a
reasonable orientation starting point; `STATUS.md`'s most recent entry has the last implementer report.

## Provenance

- Specs: derived from shipped data files / textbooks (`docs/CONTRIBUTING.md`).  
- Code: written from those specs (clean-room data layer + ongoing `sim/`).  
- **Off-limits for authors of this tree:** decompiled game code, reconstruction notes, and any parent monorepo paths used only for testing Activity B.

## Status

| Area | State |
|---|---|
| Config `.cfg`/`.craft`/`.sfs`/`.loadmeta` | Parse + write |
| Texture stem resolve | 1341/1341 stock |
| `.mu` structural reader | 701/702 byte-exact; 1 residual allowlisted |
| Sim frames + camera projection | float64 vectors; pure f32 project |
| Two-body ellipse + hyperbola | state ↔ elements, on-rails; synthetic μ |
| Synthetic SOI domain | BodyRecord + deepest-SOI select + re-elementise |
| ORBIT config bridge | `OrbitConfigMap` via `data` config types |
| Rails vessel step | single step + multi-step `Propagate` |
| Impulsive Δv | inertial + orbital-local (P/N/R) burns |
| Manoeuvre node | preview/execute; rails to UT then burn |
| Hohmann (circular) | plan Δv + two-node execute |
| Point-mass physics | RK4; dual-mode rails/physics handoff |
| Resources + thrust | local tanks; Isp·g0·ṁ rocket equation |
| Atmosphere + drag | synthetic exponential ρ; simple Cd·A drag |
| Staging + ascent smoke | multi-tank drain order; jettison mass; synthetic loft |
| Config catalogues | RESOURCE_DEFINITION + BODY snippets → sim records |
| Time to true anomaly | elliptical next-ν timing |
| Relative phase + Hohmann wait | lead angle; wait-then-transfer; sibling SOI ties |
| Craft document model | `.craft` header + PART structure (data layer) |
| Part catalogue + dry mass | PART defs; craft mass estimate; Validate craft/parts modes |
| Attachment nodes + craft spawn | node_stack parse; point-mass circular RailsVessel |
| Craft assembly + CoM | poses, mass-weighted CoM; wet mass estimate |
| Flight VESSEL + dock check | save extract; synthetic docking proximity |
| Multi-vessel world | shared UT advance; dock/undock; partial FLIGHTSTATE write |
| Simple thermal | synthetic conv+rad heating; sticky fail |
| Localization dictionary | autoLOC load; <<n>> format; no Lingoona |
| Config patch engine | Periapsis @PATCH set/insert/delete (not MM) |
| Mesh extract (neutral) | MuMeshExtractor → MeshData/MaterialData |
| Headless session | `tools/Headless` rails tick; demo craft spawn |
| Demo craft + parts | `content/demo-*.cfg|.craft` synthetic fixtures |
| PART RESOURCE → tanks | CraftResourceBuilder + wet spawn inventory |
| Resource flowMode | NoFlow / AllVessel / StagePriority (local subset) |
| Headless physics burn | `--physics --burn-seconds`; dual-mode → rails |
| Headless atmosphere | `--atmosphere` + demo body atm + synthetic Cd·A |
| Thruster from MODULE | `demo.engine` isp/massFlow/resource |
| Impulsive Δv (rails) | `--dv-prograde/normal/radial` + `--dv-at` |
| Hohmann transfer (rails) | `--hohmann-to-alt` circular→circular |
| Multi-vessel Headless | `--target-alt` + phase; range print; `--try-dock` |
| FLIGHTSTATE save/load | `--save` / `--load` partial (synthetic) |
| Undock (bookkeeping) | `--try-undock` after prior dock |
| SOI transition report | stderr when primary body id changes |
| Patch forbidsMod | skip `@PATCH` when forbidden mod present |
| Headless thermal | `--thermal` on physics (synthetic profile) |
| Free-play surface spawn | `--surface` pad (R+2 m, v≈0); sit=Landed |
| Rails time warp | `--warp` free-play (rails only; sim dt×rate) |
| Free-play decouple | `--decouple-at` debris split (no prior dock) |
| Multi-body free-play | demo layout; `--body 3`; `--near-body 3` |
| Session status | start/end telemetry (`--no-status` to suppress) |
| StagePriority demo | staged tanks; `--flow-mode StagePriority` |
| Staging bookkeeping | `Staging.ActivateStage`; `--activate-stage-at` |
| Patch needsMod | gated `@PATCH` skip when mod absent |
| Orbit situation | BoundEllipse / Escaping classifier |
| Headless craft path | demo craft spawn; wet mass print |
| Manoeuvre-node/Hohmann phasing | `HohmannPhase`/`TrueAnomalyTiming`/`RelativePhase` (rendezvous planning) |
| Real stock part loading | `PartLoader`→`MeshConverter` — real `.mu` geometry, `PartsViewer`/`FreePlay` scenes |
| Real part textures/materials | `TextureLoader` (PNG/TGA) + `MaterialBuilder` (`_MainTex`, magenta fallback for DDS) |
| Derived mesh/texture cache | `CacheManager`/`MeshCache`/`TextureCache`, SHA256-keyed, cleared on install-path change |
| Real per-body terrain | `Quadsphere` mesh generator + live regen on subdivision/exaggeration change (`docs/plans/006`) |
| Real per-body elevation | `data/Scene/` extracts stock elevation maps; Mitchell-Netravali bicubic sampling (`docs/plans/008`) |
| Terrain colour + water | Elevation-coloured ramp + procedural sea-level water shader, home body (`docs/plans/009`) |
| Walking surface character | `CharacterController` under real per-body gravity, ground collision (`docs/plans/007`) |
| Solar lighting | Correct shadows/sun direction per body (`docs/plans/004`) |
| Scaled-space normal maps | Distant-view body shading (`docs/plans/005`) |
| Loading scene | Async progress-bar load before `FreePlay` (`docs/plans/006-async-loading-scene`) |
| First-run install picker | `PathPickerUI` browse/validate/save/skip-to-demo-only (U3) |
| In-game settings | `SettingsUI` (ESC): install path + cache controls/stats (U3) |

**Tests:** 515 passing (195 `Periapsis.Data.Tests` + 320 `Periapsis.Sim.Tests`) as of 2026-08-16 — see
`STATUS.md` before trusting an older figure quoted elsewhere.

See **`STATUS.md`** for the latest implementer report.  
See **`SANDBOX.md`** for free-play sandbox (F1–F5 **complete**).  
See **`UNITY.md`** for Unity integration & content-root plan (install **read in place**; no wholesale copy).  
**U1 done:** engine-agnostic content roots live in `data/Content/` — resolve demo `content/`, optional reference install (validated via `GameData`), user settings under `%AppData%/Periapsis/content-root.json`. Headless: `--install`, `--demo-only`, `--print-content-roots` (see `data/README.md`).  
**Unity content-root/part/terrain track (U0–U5) is complete** — see `UNITY.md`'s status table. Presentation
work since then (terrain, lighting, walking character) is tracked in `docs/plans/004`–`009`, not `UNITY.md`.

## License

Apache-2.0. See [ADR-005](docs/07-architecture-decisions.md) for the rationale.
