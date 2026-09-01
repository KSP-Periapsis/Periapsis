# 022-scene-flow-and-interaction.md — Space Center Hub and the Playable Loop (umbrella)

**Status: implemented.** Playable loop is in `WorldScene`: cold boot → hub → assembly building →
KSC pad launch → flight → return, and again. `DemoFreePlayHost` / `DemoFreePlaySession` type names
were kept. Follow-ons stay in Future Enhancements; `022b` still defers real terrain, hub-camera
altitude clamp, and a screen-size floor.
**Created:** 2026-08-30
**Depends on:** 007 (surface mode), 011 (launch pad liftoff), 017–018d (editor, staging, craft save/load), 021a–e (flight dynamics)

> This is the **umbrella document**: it holds the architecture and the decisions that all five parts
> share. It has no task doc of its own and nothing is implemented directly from it. Each part
> (`022a`–`022e`) has its own plan and task doc and cites this file instead of repeating it.

## Goal

The player starts standing at a space center on the home body's surface, sees the buildings that
matter, clicks the assembly building to design a craft, clicks the pad to launch it, flies it, and
comes back to the space center to do it again. Today each of those pieces works in isolation and
there is no place that joins them.

## Problem

**Observed symptom.** There is no hub. The game boots `LoadingScene` and drops straight into
`FreePlay` with a craft already parked on the pad
(`LoadingSceneManager.cs:119`, `DemoFreePlayHost.spawnOnPad = true`). The editor is reachable only
by opening `VesselEditor.unity` by hand. Launch is one-way: `EditorLaunchUI` writes the craft path
into `EditorLaunchHandoff` and loads `FreePlay` (`EditorLaunchUI.cs:120`), and nothing anywhere
loads `VesselEditor` back. There is no way to leave flight except quitting.

**Root cause.** No component owns "where the player is in the game". `DemoFreePlayHost.Start()`
builds a session and spawns a vessel unconditionally; `EditorLaunchHandoff` carries exactly one
value in exactly one direction; scene entry points each hardcode `"FreePlay"`.

**Why this matters.** Every system the last twenty plans built — catalogue, symmetry, staging,
craft writer, atmosphere, attitude dynamics — is reachable today only by an operator who knows
which scene to open. This plan is what turns them into a game.

## Solution

### The space center is a place in the world, not a menu

The world scene already models a real body-fixed surface site: `DemoFreePlaySession` resolves a pad
body and a body-fixed pad position, and `LaunchPad` rides the rotating planet by handing that
position to `BodyRenderer.TryPlaceOnSessionPad` (`LaunchPad.cs`, `BodyRenderer.cs:225`). The space
center is built the same way: a cluster of body-fixed structures around the pad site, sharing the
pad deck's screen-size floor and LOD-tier culling so the whole complex fades out at system zoom
exactly as the deck does. `022a` settled the mechanism — a single `kscAnchor` transform parented
under the body mesh, with structures as its children, so they inherit the body's rotation and every
origin shift for free. `19-camera-and-origin-contracts.md` §3 compares that against the per-frame
`TryPlaceOnBody` alternative and says when each applies.

This is deliberately **not** a flat ground plane with cubes at world (-50, 0, 0). Nothing in this
scene sits at Unity world coordinates: `DisplayScale`/`WorldScale` compress the system by
`Factor ≈ 1e-6` and the origin floats with the camera. A structure at a fixed Unity offset would
detach from the planet the moment the body rotated or the origin shifted.

### Space Center is a mode, and Surface mode is its precedent

Plan 007 already established the pattern this needs: `SurfaceModeController` is a second mode
inside the same scene that pins `WorldScale.Factor` to the close-up ceiling, chooses a fixed
body-fixed origin, disables `SolarSystemCamera` and swaps in its own camera rig
(`Surface/SurfaceModeController.cs`). Space Center mode is a sibling of that mode, not a new
architectural idea: same close-up factor, origin fixed at the pad site, its own orbit camera
framing the complex. Reuse Surface mode's ground mesh for the terrain under the complex rather than
generating a second one.

**Where the implementation diverged, and what it cost.** `022a` did not disable `SolarSystemCamera`.
It threaded a `HubMode` flag through it instead, branching its factor computation, origin
resolution, transform application, clip planes and the host's interpolation pinning. Every one of
those branches was a defect before it was a feature — six in total, catalogued in
`19-camera-and-origin-contracts.md` §6. The result works and later parts build on it rather than
rewriting it. But the original instinct was the right one, and if hub camera behaviour needs
substantial change again, disabling `SolarSystemCamera` and genuinely mirroring Surface mode is the
cheaper path.

Modes in the world scene are therefore **SpaceCenter** and **Flight**. The assembly building is
*not* a third mode — it remains its own scene, as it is today.

### Why the editor stays a separate scene

`VesselEditor` carries its own camera (`EditorOrbitCamera`), catalogue, staging, symmetry,
placement, save/load and launch UI, and pins `WorldScale.Factor` to 1 with no planet and no rails.
Merging that into a scene that runs physics, floating origin and the solar-system camera rig would
be a large change with a large blast radius and no user-visible payoff — the assets are already
warm from `LoadingScene`, so a scene load between hub and editor is fast. The two scenes stay
separate and talk through a handoff.

### Two-way handoff

`EditorLaunchHandoff` is generalised from "one pending craft path" into a small consume-once
intent: **where the world scene should come up** (SpaceCenter or Flight) plus the craft path when
that intent is Flight. The existing behaviour is the Flight case, so `EditorLaunchUI`'s launch
button keeps working unchanged in spirit. Two new producers set it: the editor's *Return to Space
Center* button (SpaceCenter intent) and the boot path in `LoadingSceneManager`/`PathPickerUI`
(SpaceCenter intent, so the game boots into the hub instead of onto the pad).
`DemoFreePlayHost.Start()` consumes it and, for a SpaceCenter intent, skips the vessel spawn
entirely rather than spawning and hiding one.

### Alternatives considered

- **Single scene, camera switching for everything** (the first draft of this plan): rejected above —
  the editor merge is the expensive part and buys only the removal of an already-fast scene load.
- **A separate `SpaceCenter.unity` scene:** rejected because the space center is a real location on
  a rotating body with real terrain under it. Modelling it outside the world scene would mean a
  second, fake copy of the site, and would make "walk out of the assembly building and look up at
  your rocket on the pad" impossible later.

### Naming

`FreePlay` stopped being an accurate name once it owned the hub. The scene is `WorldScene`
(`SceneBuilder.BuildWorldScene`). `.unity` files are generated (`Periapsis → Build Scenes`); the
rename was the builder plus the four `LoadScene` call sites, not an asset rename. `DemoFreePlay*`
type names were left in place.

## The five parts

| Part | Title | Delivers | Visible result |
|------|-------|----------|----------------|
| `022a` | World entry intent and deferred spawn | `WorldState`, generalised handoff, session that can start with no vessel | None by design — foundation. Existing editor→launch path unchanged |
| `022b` | Space center site | `SpaceCenterController`, body-fixed structures, terrain, hub camera ground clamp | The complex exists and can be orbited; structures ride the rotating body |
| `022c` | Interactive markers | `InteractiveMarker`, `SpaceCenterUI`, marker→action wiring | Click the assembly building to enter the editor; click the pad to launch |
| `022d` | Round trips | Return buttons in the editor and in flight | The loop closes: hub → build → launch → fly → hub |
| `022e` | Boot flow, scene rename and polish | Boot into the hub, `FreePlay` → `WorldScene`, materials/sound/camera polish | The game starts at the space center and the whole loop is presentable |

Parts are **strictly serial**: each depends on the one before it. `022a` must land and be verified
on its own before `022b` starts — it is the only part that touches `DemoFreePlayHost.Start()`, which
is long, load-bearing, and the single highest-risk edit in the plan.

## File Changes Summary

| File | Change | Part |
|------|--------|------|
| `unity/Assets/Periapsis/Scripts/WorldState.cs` | New | `022a` |
| `unity/Assets/Periapsis/Scripts/EditorLaunchHandoff.cs` | Modify | `022a` |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | `022a` (intent, deferred spawn, hub mode, KSC anchor) |
| `unity/Assets/Periapsis/Scripts/HubCameraOrbit.cs` | New | `022a`; ground clamp in `022b` |
| `unity/Assets/Periapsis/Scripts/SolarSystemCamera.cs` | Modify | `022a` (hub-mode origin and framing) |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterController.cs` | New | `022b`, extended in `022c` |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/InteractiveMarker.cs` | New | `022c` |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterUI.cs` | New | `022c` |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorLaunchUI.cs` | Modify | `022d` |
| `unity/Assets/Periapsis/Scripts/SettingsUI.cs` | Modify | `022d` |
| `unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs` | Modify | `022e` |
| `unity/Assets/Periapsis/Scripts/PathPickerUI.cs` | Modify | `022e` |
| `unity/Assets/Periapsis/Editor/SceneBuilder.cs` | Modify | `022b` (components), `022e` (rename, build settings) |

## Camera and origin contracts

Hub-mode camera work in this plan repeatedly broke on unstated invariants in the origin/scale
machinery. Those invariants, the two surface-placement mechanisms, the `Factor = 1` precision limit
and the diagnostic recipe are now written down in `docs/19-camera-and-origin-contracts.md`. **Read it
before touching camera positioning or surface placement in any part of this plan.** Its §6 lists the
six defects `022a` hit, which is the cheapest available summary of how this goes wrong.

## Shared verification

Each part carries its own acceptance criteria. Two checks recur and are worth stating once.

**The rotation check — the test that catches the wrong architecture.** Enter the hub and time-warp
the body through a fraction of a rotation: the complex, the pad deck and the terrain under them must
stay rigidly together. Any relative drift means a structure was placed in Unity world space instead
of body-fixed space. Required from `022b` onwards.

**The unchanged-flight check.** A craft launched from the editor must still reach the pad with
correct mass, staging and attitude dynamics (021a–e); Surface mode (G) must still enter and exit;
time warp, staging and the debug overlay must be unaffected in Flight mode. Required in every part.

## Risk / Trade-offs

| Concern | Impact | Mitigation | Part |
|---------|--------|-----------|------|
| Structures placed in world space instead of body-fixed | High | The rotation check is a required acceptance test, not a spot check | `022b` |
| `DemoFreePlayHost.Start()` is long and load-bearing; a spawn branch could break flight entry | High | `022a` lands alone, changes nothing user-visible, and is verified against the existing editor→launch path before any other part starts | `022a` |
| Returning from flight without a scene reload may leave session/vessel state behind | Medium | Tear-down goes through the same path the session uses to remove a vessel; run the loop twice and confirm no accumulation | `022d` |
| Close-up factor fights `SolarSystemCamera`'s zoom state on exit | Medium | Follow Surface mode's enter/exit sequencing exactly; it already solves this | `022b` |
| Scene rename touches boot paths | Low | Four call sites, all found by grep; drop the rename if it fights | `022e` |
| No audio assets exist and none may come from the reference install | Low | Synthesize simple clips at runtime | `022c`, `022e` |

## Future Enhancements

1. Runway marker and horizontal launch.
2. Tracking station marker → map view and vessel switching.
3. Astronaut complex; walk from the hub into Surface mode at the site.
4. Real building models in place of coloured primitives.
5. Camera fly-to animation on marker selection instead of an instant cut.
6. Multiple launch sites and save slots.
