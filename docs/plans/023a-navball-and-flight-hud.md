# 023a-navball-and-flight-hud.md — Navball and player flight HUD

**Status: implemented.** `NavReference`, `FlightHudSnapshot`, `FlightStagingOverview`, `FlightHud`, `Navball` (+ `NavballAssets` and its loading-scene step), and the Space Center craft picker; spawn reads editor `istg`. Committed in `f46c9d9`, which also carries the pad-deck hold fix written up as Block 9 of the task doc. **Deferred verification:** the umbrella's unchanged-flight check is only part done — pad spawn and hub → launch are confirmed, `T` responds but its behaviour is not yet judged sound, and gravity turn, warp, staging, `V`/`M` and the full round trip are unexercised. `T` cannot be assessed properly until `024` (engine gimbal thrust vectoring) gives it the authority a powered ascent should have, and holding a heading is `023b`'s job, not this part's. See companion `023a-navball-and-flight-hud-task.md`.
**Created:** 2026-09-01
**Part of:** `docs/plans/023-flight-hud-and-orbital-ops.md` (read it first)
**Depends on:** 010, 013, 022

## Goal

While flying, the player has a navball, a compact instrument strip (attitude against the
active speed frame, altitude, speed, Ap/Pe, throttle, RCS / stability-assist / view-mode
lamps), a **stack of numbered stage blocks** that vanish when spent, and a **fuel bar**
that actually drains. The debug overlay is no longer the only way to know which way the
nose points or what `Space` will fire.

## Problem

`DebugOverlay` prints UT, throttle, warp, alt/asl, speed tagged by `EffectiveViewMode`, TWR,
and a single `stage N` integer. There is no attitude instrument and no stage stack. Spawn
hardcodes `currentStage: 1` even when the editor wrote a taller `istg` list, and
`DemoFreePlayHost` sets `UnlimitedPropellant = true`, so burns do not drain the inventory
`SimpleThruster` already knows how to drain. The HUD cannot show a fuel bar until that
flag is off and spawn reads the editor’s stages.

## Solution

**A sim-side snapshot, not widgets querying the session.** Each step,
`DemoFreePlaySession` (or a small helper it calls) builds an immutable `FlightHudSnapshot`:
radar and sea-level altitude, surface / orbit / target-relative speed (target speed is zero
until 023c sets a target), heading / pitch / roll in the active frame, throttle, stage, TWR,
Ap/Pe or escaping, warp is *not* in the snapshot (the host owns `timeScale` — the HUD reads
it from the host), RCS and stability-assist booleans, `EffectiveViewMode`, remaining
stage-block count, current-stage fuel fraction, and the unit vectors a
navball needs in the same frame: vessel forward/up, prograde, radial-out, orbit
normal, plus optional target and manoeuvre directions (null until 023c/023d).

**Navball is a 3D ball in an overlay camera** (or a RenderTexture on the Canvas), loaded
at runtime from the reference install — same player-supplied-asset gate as parts (`02` /
`03`, `PartLoader` / `TextureLoader`). Do not copy any of these files into the repo or a
release artifact (`00` §9).

**Location (quoted data, not prose).** Loose `GameData` files, already in formats this
repo parses — no new reverse-engineering:

- Directory: `GameData/Squad/Props/NavBall/`
- Mesh: `model.mu`. `prop.cfg` names the ball object `NavSphere` (`PROP { name = NavBall,
  MODULE { name = InternalNavBall, navBallName = NavSphere } }`).
- Ball textures: `model000.dds` … `model003.dds` (resolve through the existing `.mu` stem
  table / `TextureLoader`, same as any other part).
- Strip gauges in the same folder: `GaugeGee.dds`, `GaugeThrottle.dds`. Bind as HUD images
  driven by snapshot G and throttle if that is cheap; numbers stay authoritative. Do not
  reverse-engineer needle motion.
- Alternates if that folder is absent: `GameData/Squad/Props/IVANavBall/` and
  `IVANavBallNoBase/`.
- **Not this part:** `Texture2D` `NavBallSpeedGaugeFrame` inside `sharedassets7.assets`
  (flight-HUD speed-gauge chrome, not the ball). Do not start a SerializedFile extractor
  for it.

**Load in the loading scene, cache like a part.** Boot already has a two-scene pipeline
(`006`, `LoadingScene` → `WorldScene`). Today that scene only preheats **body** textures;
parts still load later via `PartLoader` + `CacheManager`. HUD assets will eventually join
that same front-load. This part puts the navball on that path now rather than hitching
`WorldScene` on first flight:

- `LoadingSceneManager` loads `Props/NavBall/model.mu` (and sibling DDS) after body
  textures, reports a status line, and keeps a process-lifetime template (static holder,
  same idea as `BodyTextureLoader`’s cache — not a scene object).
- **Derived cache** is `CacheManager` (already wired on `ContentRootService`, used by
  `PartLoader`): mesh → `meshes/*.mesh.bin`; textures through `TextureLoader.LoadTextures`.
  DDS is **not** re-encoded to PNG (existing `TextureLoader` rule). Second boot is a cache
  hit. Cache lives under the user cache root, never in git.
- `Navball` in `WorldScene` only **instantiates** `NavSphere` from that template. If the
  player entered `WorldScene` from the Editor and skipped LoadingScene, load-on-first-use
  fills the same holder and cache so Play-from-scene still works.
- Do not also load the ball from `DemoFreePlayHost.Start`. One owner.

Missing folder / demo-only → untextured Unity sphere, log once, instrument still works.

This is the IVA/prop ball (mesh + DDS) and the two gauge maps. It is not a licence to load
original HUD prefabs or marker icons (`10` §4). Overlay prograde/radial markers stay
project-authored geometry.

The ball rotates so the horizon of the active frame sits on the ball’s equator: Surface →
local horizontal (radial-out is “up” on the ball), Orbit → orbital frame, Docking →
target-relative when a target exists, otherwise the same as Orbit. Markers for prograde /
retrograde, radial, normal. Heading, pitch, and roll are numbers next to the ball.

**Visual checks (user in the Editor, not a unit test):** (1) which of `model000`–`003`
lands as the sphere albedo after the `.mu` material bind — if the ball is the wrong map,
swap the bound texture; (2) rotate `NavSphere` until the painted horizon matches `V`
(sim `+Z` forward / `+Y` up vs the prop’s authored axes). Same class of fix as
`PartLoader`’s existing rotation overrides. Do not scan the corpus for this.

**Correction (023f):** The ball’s authored axes are poles-on-±Z, not the conventional ±Y.
An ad-hoc mesh-axis remap (Euler pitch) was applied to the ball transform during Block 7
(2026-09-03) to map the mesh into frame coordinates. However, the remap was tuned in
level-flight and showed the ball’s equator-front at zenith-nose, where a rocket spends most
of its ascent. This fault and the misdiagnosis it escaped (tuning in one attitude without
checking the other) are explained in the 023f plan’s problem statement. The remap value and
its evidence are now in `Navball.ballLocalCorrectionEulerDegrees`’s doc comment.

**Corrections (023f):** Direction markers had two issues:

1. **Wrong frame.** `PlaceMarker` received inertial directions (every vector on `NavReferenceFrame`
   is expressed inertially) and treated them as frame-local display coordinates. The markers
   were positioned with no frame conversion, so they floated off the ball’s surface as the orbit
   evolved, but did not move when the craft rotated. This was misdiagnosed as clutter and the
   flag was turned off. The fix: `NavReference.ToFrameLocal` was already written for exactly
   this task. Markers now convert, apply the same frame rotation the ball uses, and track the
   craft’s rotation correctly.

2. **Geometry.** The original markers were 3D Unity primitives (spheres and a cube) scaled to
   10% of the ball radius and positioned 8% beyond its surface. Under the overlay camera, these
   read as floating beads rather than painted symbols, and the ones on the far hemisphere were
   not occluded. The fix: flat billboarded quads at 1% beyond the surface, with procedurally
   generated symbol textures (circle, cross, triangles, diamonds), and depth-tested against the
   ball for correct occlusion.

**Instrument strip** is Canvas + TMP, same construction style as `SpaceCenterUI` /
`ThrustHUD`, built at runtime, registered from `SceneBuilder` onto SimHost. Bottom of the
screen, navball centre, numbers around it. Visible only in `WorldMode.Flight`. Hidden in
Space Center and when there is no primary vessel.

**`V` still cycles the view mode.** The HUD displays the effective mode; it does not rebind
the key. Speed on the strip uses the same tag the overlay uses today (`surface` / `orbit` /
`target`).

**`DebugOverlay` stays.** Do not delete it and do not move its numbers in this part — two
readouts for a while is acceptable. A later polish pass can strip the duplicates.

**Spawn reads the editor’s stages.** `DemoFreePlaySession` currently passes
`currentStage: 1` into `CraftSpawn`. Instead, take the max `istg` on the `.craft` (same
read as `EditorAssemblyDraftCraftLoader.ReconstructStages`) and seed
`ResourceInventory.CurrentStage` with that. Stamp each tank’s `ResourceTank.Stage` from
its owning part’s `istg` when the `RESOURCE` node has no `stage` key (today those tanks
default to `0`, so `ActivateStage` never jettisons fuel until the last tick). Do not keep
an `EditorAssemblyDraft` on the session.

**Stage stack is blocks, not a part list.** No names, no chips, no Unstaged, no drag.
Remaining slots are a vertical stack of numbered blocks **1, 2, 3…** with **1 at the
bottom = next `Space`**. After `Space`, that bottom block is gone and the stack shortens
(old 2 is now 1). Empty / probe-fallback: no stack.

**Fuel bar sits above the stack.** Fraction remaining of burnable propellant still on
the **current** stage (tanks with `Stage == CurrentStage`, the resource(s)
`SimpleThruster` already drains). `PoweredPhysics` / `ResourceInventory.Drain` are the
calculations; this part only displays them. **Turn off infinite fuel:**
`DemoFreePlayHost` must stop setting `Session.UnlimitedPropellant = true`. Tests that
want infinite fuel set the flag themselves. A burn in Play mode must lower the bar;
`Space` drops the spent block and the bar becomes the next stage’s tanks.

Do not invent a decouple just to hide spent meshes; the stack follows `CurrentStage`.

**No hold-mode picker, no IJKL, no nodes in this part.** The lamps for RCS and assist
reflect the existing booleans so 023b/023c have somewhere to light up.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Craft/CraftAssembly.cs` | Modify | Optional per-part `istg` on `CraftAssemblyPart`, filled from the craft at `Build` |
| `sim/Craft/CraftResourceBuilder.cs` | Modify | Tank `Stage` from part `istg` when `RESOURCE` has no `stage` key |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Seed `currentStage` from max `istg`; snapshot |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | Stop setting `UnlimitedPropellant = true` |
| `sim/Presentation/FlightStagingOverview.cs` | New | Remaining block count + current-stage fuel fraction |
| `sim/Presentation/FlightHudSnapshot.cs` | New | Pure per-frame HUD DTO, including stage count and fuel fraction |
| `sim/Presentation/NavReference.cs` | New | Frame triads + marker directions from vessel state |
| `tests/Periapsis.Sim.Tests/NavReferenceTests.cs` | New | Surface vs orbit frame; markers orthonormal |
| `tests/Periapsis.Sim.Tests/FlightHudSnapshotTests.cs` | New | Snapshot from a parked vs orbiting session |
| `tests/Periapsis.Sim.Tests/FlightStagingOverviewTests.cs` | New | Block count + current-stage fuel fraction |
| `unity/Assets/Periapsis/Scripts/FlightHud.cs` | New | Canvas strip + numbered stage blocks + fuel bar |
| `unity/Assets/Periapsis/Scripts/Navball.cs` | New | Overlay-camera instance from the preloaded template + markers |
| `unity/Assets/Periapsis/Scripts/NavballAssets.cs` | New | Process-lifetime template + `CacheManager` load; Editor fallback |
| `unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs` | Modify | Preload navball after body textures |
| `unity/Assets/Periapsis/Editor/SceneBuilder.cs` | Modify | Add FlightHud + Navball to SimHost in WorldScene |
| `docs/10-presentation-layer.md` | Modify | Note that the HUD snapshot exists (one sentence under §1.6) |

## Implementation Order

1. `NavReference` and tests (no Unity).
2. Max-`istg` spawn + tank `Stage` from part `istg` + `FlightStagingOverview` + tests.
   Host: `UnlimitedPropellant` off.
3. `FlightHudSnapshot` + session builder + tests (stage count + fuel fraction).
4. `unity/sync-plugins.ps1`.
5. `FlightHud` Canvas strip + numbered blocks + fuel bar.
6. `NavballAssets` + `CacheManager` load of `model.mu` / sibling DDS.
7. Hook that load into `LoadingSceneManager`; `Navball` only instantiates the template.
8. Overlay camera, horizon from `NavReference`, markers.
9. `SceneBuilder`. Tell the user to rebuild WorldScene **and** confirm LoadingScene still
   transitions.

## Verification

**Unit**
- On a circular equatorial orbit, orbit-frame prograde is velocity and radial-out is
  position, within a small angle.
- On the pad, surface-frame “up” is the body-fixed radial at the pad.
- Snapshot altitude matches the overlay’s radar/asl split; Ap/Pe matches `TryApsides`.
- A two-stage craft (`istg` 1 and 0): spawn `CurrentStage == 1`; two blocks; after
  `ActivateStage`, one block. A burn with `UnlimitedPropellant` false lowers current-stage
  tank amount.

**Functional (Unity, after scene rebuild)**
- Launch from the hub: HUD appears after leaving Space Center; hidden on the hub.
- Navball horizon matches `V` cycling Surface / Orbit.
- Numbers update while burning; they are not frozen at spawn.
- `R` / `T` lamps flip with the existing toggles.
- Stage stack is numbered blocks only (no part names); bottom is next `Space`; after
  staging the bottom block is gone. Fuel bar above the stack drops while throttled.
  `fuel inf` is gone from a normal FreePlay launch.
- User: ball albedo and horizon alignment look right (or one rotation/texture swap later).

**Regression**
- Overlay, warp, staging, pad spawn, 022 return-to-hub.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Overlay camera / layer fights the solar-system camera | Medium | Dedicated culling layer; navball camera draws only that layer, depth-clear, orthographic |
| `Props/NavBall` missing (demo-only) | Low | Untextured sphere; log once |
| LoadingScene does not yet load parts | Low | Navball is an extra named step there, not a full part-catalogue preload |
| Duplicate numbers vs DebugOverlay | Low | Accept for this part |
| Docking frame without a target | Low | Fall back to orbit frame; 023c fills the target vector |
| `ActivateStage` does not drop assembly parts | Low | Overview follows `CurrentStage`; spent row hides even if the mesh is still there |
| Probe fallback has no `istg` | Low | Empty stack, not a fake stage 0 |

## Future Enhancements

1. Strip DebugOverlay duplicates.
2. Click-marker hold selection (023b).
3. Target / manoeuvre markers (023c / 023d).
4. Drop spent parts from the assembly when a stage fires, so the stack and the mesh agree.
5. Move remaining GameData hitch-loads (parts, more HUD) into LoadingScene the same way.
