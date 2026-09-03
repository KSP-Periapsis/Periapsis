# 023a — Task: Navball and player flight HUD

Read `docs/plans/023a-navball-and-flight-hud.md` and the umbrella
`docs/plans/023-flight-hud-and-orbital-ops.md` before starting. Process:
`docs/plans/how-to-implement-a-plan.md`. **Stop before committing.**

**Unity scripts are C# 9.** No `with` on structs, no file-scoped namespaces, no `global using`,
no raw strings. Match `SpaceCenterUI.cs`: `#pragma warning disable CS8632`, block-scoped
namespace `Periapsis.UnityIntegration`, runtime-built Canvas + TMP.

**If you touch `sim/`, run `unity/sync-plugins.ps1` before considering this done.**

## Context files to read first

| File | Why |
|------|-----|
| `sim/Presentation/FlightViewMode.cs` | Speed-frame enum the navball must follow |
| `sim/Presentation/DemoFreePlaySession.cs` | `EffectiveViewMode`, `PrimaryUsesRadialCameraUp`, control/inventory accessors |
| `sim/Orbit/OrbitalBasis.cs` | Prograde / normal / radial |
| `sim/Frames/BodyFixedFrame.cs` | Surface north/east/radial |
| `sim/Presentation/PartCatalogue/PartStagingEligibility.cs` | Same primary-part filter as the VAB |
| `sim/Presentation/PartCatalogue/PartNameResolver.cs` | Chip titles |
| `sim/Craft/EditorAssemblyDraftCraftLoader.cs` `ReconstructStages` | How spawn should read `istg` |
| `sim/Resources/Staging.cs` | Countdown the stack follows |
| `unity/Assets/Periapsis/Scripts/DebugOverlay.cs` | What the HUD must show (do not delete this file) |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterUI.cs` | Canvas construction style |
| `unity/Assets/Periapsis/Scripts/WorldState.cs` | Hide HUD in Space Center |
| `unity/Assets/Periapsis/Editor/SceneBuilder.cs` | WorldScene SimHost components |
| `unity/Assets/Periapsis/Scripts/TextureLoader.cs` | Sibling DDS in `Props/NavBall/` |
| `unity/Assets/Periapsis/Scripts/PartLoader.cs` / `MeshConverter.cs` | Mesh extract + cache; the ball is a `PROP`, not a `PART` — do not call `LoadPart("NavBall")` |
| `unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs` | Where the preload step goes |
| `data/Cache/CacheManager.cs` | Derived mesh/texture cache root |
| `docs/02-mu-model-container.md`, `docs/03-texture-pipeline.md` | Formats already specified; path is a quoted data literal |
| `docs/10-presentation-layer.md` §4 | Original HUD prefabs stay excluded |

## Block 1 — NavReference

**File:** `sim/Presentation/NavReference.cs` (new)

- Pure functions: given body-relative position/velocity, body radius/rotation, vessel
  orientation, and `FlightViewMode`, return the display frame (right, up, forward on the
  ball) and marker unit vectors (prograde, retrograde, radial-out, radial-in, normal,
  anti-normal, vessel-forward).
- Surface: up = radial-out, forward = north-ish projected onto the local horizontal
  (document the north convention you use).
  **Correction, 2026-09-01:** an earlier draft of this line said "body-fixed +Y polar is
  already the project convention in `17`". That was wrong and would have produced a frame
  that silently disagreed with `BodyFixedFrame.ToSpherical` on every call.
  `docs/17-ksc-facility-data.md` §3.2 documents the *original game's raw stored-coordinate*
  convention (Activity A — a different axis system), **not** this project's sim frame.
  `sim/Frames/BodyFixedFrame.cs` states its own choice explicitly: **+Z is the polar axis**,
  equator in X-Y, longitude 0 on +X, consistent with sim being Z-up and with
  `TwoBody.ElementsFromState` taking inclination from `h.Z`. Use +Z. The distinction between
  "convention the corpus uses" and "convention this engine uses" is exactly the kind of thing
  that must not get laundered between the two activities.
- Orbit: `OrbitalBasis`.
- Docking: same as orbit in this part (target vector is reserved, nullable).
- Degenerate `r × v` (sitting on the pad): do not throw; fall back to surface.

**Acceptance:** tests in Block 4 pass; no Unity types.

## Block 2 — Spawn reads editor stages + overview numbers

**Files:** `sim/Craft/CraftAssembly.cs` (modify),
`sim/Craft/CraftResourceBuilder.cs` (modify),
`sim/Presentation/DemoFreePlaySession.cs` (modify),
`sim/Presentation/FlightStagingOverview.cs` (new),
`unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` (modify)

- `CraftAssemblyPart` optional `istg`. `Build` reads `istg` like
  `EditorAssemblyDraftCraftLoader.ReconstructStages`.
- Inventory: when a `RESOURCE` has no `stage` key, stamp `ResourceTank.Stage` from that
  part’s `istg`. Seed `CraftSpawn` `currentStage` from max `istg` (≥ 0), not the
  hardcoded `1`.
- `FlightStagingOverview`: remaining slot count (`CurrentStage + 1` when stages exist)
  and current-stage fuel fraction (sum `Amount`/`MaxAmount` of tanks with
  `Stage == CurrentStage` for the thruster’s resource names). No part names.
- `DemoFreePlayHost`: do **not** set `UnlimitedPropellant = true`. Leave the property
  default false.

**Acceptance:** tests in Block 4; a three-`istg` craft spawns at `CurrentStage == 2`.

## Block 3 — Snapshot + session

**Files:** `sim/Presentation/FlightHudSnapshot.cs` (new),
`sim/Presentation/DemoFreePlaySession.cs` (modify)

- Immutable snapshot: altitudes, speeds (surface and orbit; target-relative nullable),
  heading/pitch/roll degrees in the active frame, throttle, TWR, Ap/Pe or escaping,
  RCS and stability-assist flags, effective view mode, remaining stage-block count,
  current-stage fuel fraction, `NavReference` payload.
- Session method that builds it from the primary vessel. Safe when there is no vessel
  (return null). Empty staging stack when there is no assembly / no `istg` (probe
  fallback).
- Do not put `timeScale` in the snapshot.

**Acceptance:** a unit test can build a snapshot from `DemoFreePlaySession` on the pad and
in orbit without Unity.

## Block 4 — Tests

**Files:** `tests/Periapsis.Sim.Tests/NavReferenceTests.cs`,
`tests/Periapsis.Sim.Tests/FlightHudSnapshotTests.cs`,
`tests/Periapsis.Sim.Tests/FlightStagingOverviewTests.cs` (new)

- Circular orbit: orbit prograde aligns with velocity.
- Pad: surface up aligns with position radial.
- Snapshot Ap/Pe / alt are finite and match session helpers already used by the overlay.
- Two-stage craft: spawn `CurrentStage` is the max `istg`; two blocks; after
  `ActivateStage`, one block. Drain with `UnlimitedPropellant` false lowers current-stage
  tank amount.

`dotnet test Periapsis.sln`, then `unity/sync-plugins.ps1`.

## Block 5 — FlightHud

**File:** `unity/Assets/Periapsis/Scripts/FlightHud.cs` (new)

- Runtime Canvas + TMP, `ScaleWithScreenSize` 1280×720, **sorting order strictly between
  20 and 100** — above `SpaceCenterUI` (20) so it wins in Flight, but below `SettingsUI`
  (100) so the settings panel still covers it. Use **30**. The whole canvas is inactive in
  Space Center. (For reference, the editor scene already occupies 100–103.)
- Bind to `DemoFreePlayHost.Session` snapshot each `Update`.
- Show: alt / asl, speed + frame tag, Ap/Pe, throttle, TWR, RCS lamp, assist lamp,
  view-mode name, warp from the host.
- **Stage stack:** numbered blocks `1, 2, 3…` only — no part names. Bottom is `1` (next
  `Space`). After stage, that block is gone. **Fuel bar above the stack**, fill = snapshot
  fuel fraction. Rebuild when block count changes; fill can update every frame.
- No-op with no session / no vessel.

**Acceptance:** hub → Flight shows numbered blocks + fuel bar; hub hides them. Throttle
lowers the bar. `Space` removes the bottom block. No `fuel inf` on a normal launch.

## Block 6 — Navball assets, cache, loading scene

**Files:** `unity/Assets/Periapsis/Scripts/NavballAssets.cs` (new),
`unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs` (modify)

- Static / process-lifetime holder for the loaded ball template (and optional gauge
  textures). Survives `LoadingScene` → `WorldScene` the same way body textures do.
- Load from `InstallRoot` + `GameData/Squad/Props/NavBall/model.mu` via `MuReader` /
  `MeshConverter`, **not** `PartLoader.LoadPart` (this is a `PROP`). Object name
  `NavSphere`. Fallbacks: `IVANavBall/`, `IVANavBallNoBase/`.
- Pass `ContentRootService.CacheManager` so the mesh is stored under `meshes/` and
  textures go through `TextureLoader.LoadTextures`. Do not recode DDS to PNG (existing
  skip). Do not write anything under `unity/Assets/` or git.
- `LoadingSceneManager`: after body-texture apply, call this load, update the status
  string, then transition as today.
- Idempotent: a second call is a cache/holder hit.

**Acceptance:** cold boot with a cold cache shows a loading-scene step for the ball; a
second boot does not re-parse the `.mu` from GameData if the mesh cache hit works. No
GameData file in `git status`.

## Block 7 — Navball in the world scene

**File:** `unity/Assets/Periapsis/Scripts/Navball.cs` (new)

- Overlay camera + instance of `NavSphere` from `NavballAssets` + marker objects on a
  dedicated layer.
- If the holder is empty (Editor play of WorldScene, skipped LoadingScene), call the
  same load-on-first-use path so Play Mode still works.
- Missing folder → untextured Unity sphere, log once.
- Optional: `GaugeGee.dds` / `GaugeThrottle.dds` as HUD images; Gee gauge unbound unless
  snapshot G is real crew-G (do not drive it from pad `μ/r²`). Skip needle animation.
  Do **not** load `NavBallSpeedGaugeFrame` from `sharedassets7.assets`.
- Rotate `NavSphere` from `NavReference` so the painted horizon matches the active frame.
  If Play mode shows the wrong map or a tilted horizon, one texture-index / local-rotation
  tweak is expected — user visual check, not more scanning.
- Markers for prograde and radial at minimum; project meshes, not install icons.
- Heading / pitch / roll as TMP next to the ball (or on `FlightHud` — one owner).
- C# 9 only. Do not load the `.mu` from `DemoFreePlayHost.Start`.

**Acceptance:** with an install, the ball is textured and `V` cycles Surface/Orbit with
the speed tag. Entering WorldScene from LoadingScene does not hitch on first flight
frame for this mesh. Untextured fallback without an install.

## Block 8 — SceneBuilder

**File:** `unity/Assets/Periapsis/Editor/SceneBuilder.cs` (modify)

- Add `FlightHud` and `Navball` to the WorldScene SimHost, next to `DebugOverlay`.
- Do not edit `WorldScene.unity` by hand.

**Acceptance:** after the user runs `Periapsis/Build Scenes`, both components exist on
SimHost.

## Block 9 — Fix: pad-spawned craft sinks ~25 m below the launch pad (found in manual testing)

**Symptom, as reported:** launching from the Space Center hub (click the pad marker, pick a craft)
put the craft about 25 m *below* the pad deck. Pressing Launch in the assembly building put it on
the deck correctly. Same craft, same pad — only the route differed.

**What was actually happening.** The craft spawned in the right place and was demoted to the
terrain one or two frames later. The (temporary) pad-deck trace in `DemoFreePlayHost` caught the
transition:

```
DECK TRACE f=23652 [first] radius=600143.232 pad=600141.055 padRest=600143.232 delta=0.000 within=True restingOnPad=True
DECK TRACE f=23654 [RADIUS JUMP 600143.232 -> 600115.410] radius=600115.410 padRest=600143.232 delta=-27.822 within=False restingOnPad=False
```

600115.410 is `SurfaceQuery.ContactRadius` at the pad's lat/lon — the sampled ground. The pad point
sits `StockPadHeightAbovePlateauMetres` (24.835 m) above that plateau, plus the KSC site's 1 m slab,
so being pinned to the dirt reads as "25 m under the pad".

**Why it dropped.** While a craft is landed on the pad, `Step` still takes the full powered-physics
path (`IsLanded` routes to `StepPowered`), so between one `PinToPad` and the next the vessel
free-falls ½·g·Δt². `IsOnPadDeck` was a ±0.5 m window on radius alone:

| Δt | fall in one frame | inside the ±0.5 m window? |
|---|---|---|
| 1/60 s (60 Hz) | 0.0014 m | yes |
| 1/3 s (Unity's `Time.maximumDeltaTime`) | 0.545 m | **no** |

One hitched frame — which is exactly what loading a craft's meshes produces, and the picker route
loads them *after* the session is unfrozen — put the craft outside the window. `ApplySurfaceHold`
then took the `PinToRadius(contact)` branch, and the demotion was permanent: the terrain radius can
never re-enter a ±0.5 m window around the deck. The editor route survived on the 0.545-against-0.5
margin alone, not on any structural difference; it was never actually safe.

**Fix (`sim/Presentation/DemoFreePlaySession.cs`).**

- Deck occupancy is now latched state (`_standingOnPadDeck`), not per-frame geometry. Set on every
  pad placement (constructor, `RepinPrimaryToPad`, `TrySpawnCraftOnPad`); cleared on lift-off,
  crash, `SetPrimaryPhysics`, and `SpawnedOnPad = false`; re-decided from `IsInPadFootprint` at
  touchdown.
- It has to be state, and the first attempt proved it: a pure footprint test broke
  `Rails_warp_on_pad_does_not_kepler_orbit`. A landed craft's inertial position is only rewritten
  when `PinToPad` runs, so at test time its body-fixed position is always stale by one step of body
  rotation — 3 m at 60 Hz, but a quarter of the planet in one 5400 s warp step. No geometric test on
  that position can tell "still on the pad" from "somewhere else entirely".
- `IsInPadFootprint` measures great-circle offset at pad radius (`PadDeckFootprintRadiusMetres`,
  10 m) with a hemisphere guard — a perpendicular-component test reports ~0 at the antipode too.
- `TryContactRadius` returns the deck plane inside the footprint, so the pad is a surface a craft
  can land *on*. Without this, a hop back onto the pad was first pinned into the slab and only then
  snapped up by the landed branch.
- `leaveRadius` collapsed to `contact + PadDeckHoldToleranceMetres`, removing the fourth written-out
  copy of the `PadBodyFixedPosition + AftClearance` sum (the same duplication whose presentation
  copy caused the earlier aft-clearance defect — see `PadRestBodyFixedPosition`).
- The temporary `LogPadDeckDiagnostic` block in `DemoFreePlayHost` was removed once the fix was
  confirmed.

**Acceptance:** `tests/Periapsis.Sim.Tests/PadDeckHoldTests.cs` — the picker route with one 1/3 s
frame (fails at −46 m without the fix), 30 consecutive long frames, the 60 Hz path unchanged,
lift-off still leaving the deck, and a hop returning to the deck rather than the dirt. 812 sim +
265 data tests green. Confirmed live in the editor on the picker route: one `[first]` trace line
with `delta=0.000 restingOnPad=True` and no transition afterwards.

## Implementation notes

- Trademark-free UI strings: “surface”, “orbit”, “docking”, “assist”, “RCS”.
- Do not bind new keys. Staging stays `Space`.
- Do not change `ApplyFlightInput`.
- `DebugOverlay` untouched.
- Do not copy `EditorStagingUI` into the world scene.

## Done when

- [x] `dotnet test Periapsis.sln` green — 812 sim + 265 data
- [x] `unity/sync-plugins.ps1` run after sim changes
- [x] SceneBuilder registers the two scripts — `AddComponent<FlightHud>()` / `<Navball>()` on SimHost
- [~] Unchanged-flight check from the umbrella — **part done, deliberately closed here.** Pad
  spawn and hub → build → launch are confirmed (Block 9's fix was found and verified through that
  route). `T` toggles and the craft responds, but whether it responds *correctly* is not decided:
  with no engine gimbal, a pod's reaction wheels are most of the authority on a powered ascent, so
  the check cannot separate "assist is wrong" from "there is nothing to assist with". Gravity turn,
  warp, staging, `V`/`M` and the return leg are unexercised. Re-run this whole line after `024`.
- [x] Stop before commit — committed afterwards on explicit instruction (`f46c9d9`)

**Closing note.** 023a is marked finished with that one item open, on purpose rather than by
oversight: the remaining verification is blocked on `024-engine-gimbal-thrust-vectoring`, and
attitude *hold* — the other half of "keep the craft stable" — is `023b`'s scope. Anyone picking up
`023b` should re-read the open item above first; it is the acceptance evidence they will be
building on.
