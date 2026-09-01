# 022b-space-center-site.md — The Space Center Site

**Status: implemented** (placeholder site). Apron disc + data-driven cubes parented under
`kscAnchor`, `FitWorldScale` every LateUpdate. **Deferred:** Surface-mode terrain mesh, hub-camera
altitude ground clamp, screen-size floor.
**Created:** 2026-08-30
**Part of:** `docs/plans/022-scene-flow-and-interaction.md` (read it first — architecture and shared decisions live there)
**Depends on:** `022a`, 007 (surface mode), 011 (launch pad liftoff)

## Goal

A space center exists on the home body's surface, next to the pad, and the player can look at it and
orbit around it. Nothing is clickable yet — this part is about the site being *in the right place*,
on ground that rotates with the planet.

## Problem

The world scene has exactly one surface structure, the pad deck, and one way to be close to the
ground, Surface mode. There is no complex, no camera framing a site, and no mode between "flying"
and "walking around".

## Solution

**Space Center is a mode, and `022a` already built the mode.** `DemoFreePlayHost.EnterSpaceCenterMode`
pins `WorldScale.Factor` to the close-up ceiling, freezes the session, sets the render origin to the
pad, and hands the camera to `HubCameraOrbit`. This plan adds the *site* — terrain and structures —
not the mode.

One deviation from the original design is worth recording, because it is the source of most of the
cost in `022a`. That draft said Space Center should mirror `SurfaceModeController`: disable
`SolarSystemCamera` outright and run an independent rig at `Factor = 1`. The implementation instead
threaded a `HubMode` flag through `SolarSystemCamera`, which now branches its factor computation,
origin resolution, transform application, clip planes, and the host's interpolation pinning. Each of
those branches was a separate defect before it was a working feature (see
`19-camera-and-origin-contracts.md` §6). It works now and this plan builds on it rather than
rewriting it — but if hub camera behaviour needs substantial change again, disabling
`SolarSystemCamera` and mirroring Surface mode is the cheaper path, and `§4` of that document gives
the precision argument for doing so.

**Structures are body-fixed, and this is the load-bearing detail of the whole plan.** **No
structure may be placed at a fixed Unity world position**: the origin floats and the body rotates,
so anything placed in world space drifts off the planet within seconds.

`022a` established the mechanism, and it is not the per-frame one this plan originally specified.
`DemoFreePlayHost.PlaceKscAnchor` creates a single `kscAnchor` transform, converts
`Session.PadBodyFixedPosition` through `BodyRenderer.BodyFixedToMeshLocal`, and **parents it under
the body mesh transform**. Position and rotation are then inherited from the mesh for free — the
complex rides the planet's spin and every origin shift with no per-frame maths and no chance of a
placement fighting another component that also writes the transform. Structures in this plan are
children of that anchor (`DemoFreePlayHost.KscTransform`), so they inherit the same guarantee and
need no placement code of their own.

Per-frame `BodyRenderer.TryPlaceOnBody` — the mechanism this plan first named, and what `LaunchPad`
uses for its deck — remains correct for objects whose body-fixed position *changes* (a landed
vessel). It is the wrong tool for a static cluster. See `19-camera-and-origin-contracts.md` §3 for
the comparison and §I4/§3.1 for the invariants either mechanism must satisfy.

The pad deck keeps its existing screen-size floor and `BodyRenderer.ComputeTier` culling; structures
under the anchor should cull on the same tier so the complex fades out at system zoom together with
the deck instead of becoming a cluster of dots in orbit.

**Terrain comes from Surface mode's ground mesh path**, not a second implementation. The complex
needs ground under it for the same reason the character does, and plan 007's mesh already exists,
already handles the two coexisting lat/lon conventions, and already raycasts rather than trusting
its own height estimate.

**The structure list is data, not code.** This part places the assembly building and the launch pad;
runway, tracking station and astronaut complex are later plans. The controller reads a list so those
arrive without touching it.

**Camera** is `022a`'s `HubCameraOrbit`: right-drag to rotate, scroll to zoom, reading its surface
frame from the anchor. It clamps *distance* but not *altitude*, so this plan adds the ground clamp
once real terrain exists. Entry remains the `022a` inspector toggle; the real boot flow lands in
`022e`.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterController.cs` | New | Owns the site's structures and terrain, as children of `022a`'s `kscAnchor` |
| `unity/Assets/Periapsis/Editor/SceneBuilder.cs` | Modify | Add the component to the SimHost GameObject beside `LaunchPad` and `SurfaceModeController` |

`022a` already delivers hub-mode entry/exit (`DemoFreePlayHost.EnterSpaceCenterMode`), the anchor
(`PlaceKscAnchor`, `KscTransform`) and the orbit camera (`HubCameraOrbit`), so this plan no longer
needs a `SpaceCenterCamera` of its own — it consumes what exists. Revisit only if the precision
limit in `19-camera-and-origin-contracts.md` §4 forces the Surface-mode-style rework.

## Implementation Order

1. `SpaceCenterController` skeleton, attaching to `022a`'s `KscTransform`. Empty site.
2. Terrain under the site via Surface mode's ground mesh path.
3. Structures: data-driven list, parented under the anchor, LOD-culled on the pad deck's tier.
4. Ground clamp on `HubCameraOrbit` (it currently clamps distance only, not altitude).
5. `SceneBuilder` wiring.

## Verification

**Functional**

| Step | Expected |
|------|----------|
| Enter Space Center mode via the `022a` toggle | Terrain, both structures, camera framing the site |
| Drag / scroll | Orbits and zooms smoothly; never descends below the ground mesh |
| Enter and exit repeatedly | No accumulated state; `WorldScale.Factor` and the solar camera restore cleanly each time |
| Zoom out to system scale | The complex culls on the same tier as the pad deck, not before or after |

**The rotation check (umbrella, "shared verification") — required here.** Time-warp the body through
a fraction of a rotation: complex, pad deck and terrain must stay rigidly together. Drift means a
structure was placed in Unity world space.

**Regression:** Surface mode (G) still enters and exits; flight entry from the editor is unaffected.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| A structure placed in world space instead of body-fixed | High | The rotation check is a required acceptance test. Parent structures under `KscTransform`; never assign a world position |
| Float32 precision at `Factor = 1` (~6 cm at 600 km from the mesh centre) | Medium | Tolerable while the hub is static; if it shimmers once anything moves, take the Surface-mode approach in `19-camera-and-origin-contracts.md` §4 rather than tuning |
| Close-up factor fights `SolarSystemCamera`'s zoom state on exit | Medium | `022a` handles entry; verify exit specifically, since nothing has exercised it yet |
| Reusing Surface mode's ground mesh drags in its subdivision cost (a one-off hitch on entry) | Medium | Accept for now; it is the same hitch Surface mode already has. Revisit only if hub entry feels slow |
| Structures at the pad site may intersect the pad deck | Low | Offsets are serialized; tune visually |
