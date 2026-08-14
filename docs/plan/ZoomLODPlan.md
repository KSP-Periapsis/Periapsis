# Zoom Level of Detail (LOD) Plan

## Overview

A camera-distance-driven LOD system for solar system viewing. As the user zooms
in/out around a focused body, the renderer adjusts what is shown and how — from
a full system overview down to a close-up of a single body.

## Design Decisions

### LOD driver: camera distance in display space

The camera's `distance` field (Unity units from the focused body centre) is the
single LOD input. This is already the zoom control in `SolarSystemCamera`.
Thresholds are defined in display units so they are consistent with what the
player sees, not raw metres (which are compressed by `DisplayScale`).

When no body is focused (`focusBodyId < 0`, camera follows vessel), the tier
defaults to **System** — everything visible at normal scale. The user can Tab
to a body to activate tier-based LOD.

### Three tiers

| Tier | Condition | What is shown |
|---|---|---|
| **System** | distance > `soiThreshold`, or no body focused | All bodies visible at normal positions. Moon bodies hidden. Moon orbit lines hidden. Body orbit lines visible. |
| **SOI** | `closeThreshold` < distance ≤ `soiThreshold` | Focused body + its moons visible. Moon orbit lines visible. Focused body orbit line full alpha. Other body orbit lines dimmed. |
| **Close** | distance ≤ `closeThreshold` | Focused body enlarged. Moons hidden. All body orbit lines hidden. Vessel orbit lines unaffected. |

When focused on a root body (no moons, no parent), the tier system degrades
gracefully: only distance-based body scale changes apply, moon/parent logic is
skipped.

### Threshold values (display units)

Thresholds are relative to the focused body's display radius so they scale
naturally across bodies of different sizes:

- `closeThreshold` = **8× body display radius** — close enough that the body
  fills a meaningful portion of the screen.
- `soiThreshold` = **15× body display radius** — far enough that the body's
  moons and their orbits are comfortably visible, close enough that the
  transition feels natural when zooming.

Both are configurable via `[Header("LOD")]` fields on `BodyRenderer`.

### Transition: hard switch with hysteresis

No cross-fading or morph targets. Switch tiers at different thresholds depending
on zoom direction to prevent flicker at boundaries:

- Zooming in (distance decreasing): switch to a closer tier at 90% of the
  boundary threshold.
- Zooming out (distance increasing): switch to a farther tier at 110% of the
  boundary threshold.

This 10% dead zone is simple and effective. Zoom direction is derived by
comparing current `distance` to `_previousDistance` each frame.

When the focused body changes (`_previousFocusBodyId` changes), hysteresis
resets: the tier is computed directly from current distance vs new thresholds
(no dead zone), then normal hysteresis resumes on subsequent frames. This
avoids the old hysteresis state fighting the new body's thresholds.

### What varies per tier

Rather than swapping mesh assets (which don't exist and add art pipeline
complexity), LOD adjusts **visibility and scale**:

| Element | System | SOI | Close |
|---|---|---|---|
| Focused body sphere | Visible, enlarged (2×) | Visible, normal scale | Visible, enlarged (1.5×) |
| Moon bodies | Hidden | Visible, normal orbit scale | Hidden |
| Moon orbit lines | Hidden | Visible | Hidden |
| Focused body orbit line | Visible, full alpha | Visible, full alpha | Hidden |
| Other body orbit lines | Visible, full alpha | Dimmed (lower alpha) | Hidden |
| Vessel orbit lines | Unaffected | Unaffected | Unaffected |

### Moons at system view

At system tier, moons are hidden entirely. They stay at their normal positions
(no exaggeration) so they don't visually pop when transitioning between tiers.
This keeps the transition clean — moons simply fade out as the camera crosses
the SOI boundary, rather than jumping to a different position.

## Implementation

### Tier computation: pure static method (no execution-order coupling)

Both `BodyRenderer` and `OrbitLineRenderer` need the current tier. Rather than
having one depend on the other (which creates a fragile `LateUpdate` execution
order dependency), tier computation is a **pure static method** that both
call independently with the same inputs:

```csharp
public static LodTier ComputeTier(float cameraDistance, float bodyDisplayRadius,
    float closeMultiplier, float soiMultiplier)
```

Returns `System` when `bodyDisplayRadius <= 0` (no focused body). Both renderers
call this every frame and get identical results. `BodyRenderer` also exposes a
`CurrentLodTier` property for debugging/inspection, but nothing reads it for
correctness.

### Where the code lives

All LOD logic stays in Unity-side classes that already handle rendering. All
four components live on the same GameObject (created by
`DemoFreePlayHost.EnsureRenderer()`), so cross-references via `GetComponent`
are trivial.

| Class | Change |
|---|---|
| `DisplayScale` | Move `bodyRadiusDisplayScale` and `minBodyDisplayRadius` here from `BodyRenderer` as constants (single source of truth for display compression). Add `ComputeDisplayRadius(float radiusMetres)` static method. |
| `BodyRenderer` | LOD tier enum + `ComputeTier` static method. Per-frame tier selection, per-body visibility/scale. `[Header("LOD")]` threshold multipliers. `CurrentLodTier` property (debug only). Remove private `ComputeDisplayRadius` and its fields (moved to `DisplayScale`). |
| `SolarSystemCamera` | Expose `FocusedBodyDisplayRadius` via `DisplayScale.ComputeDisplayRadius`. No new fields needed — reads body radius from world, uses `DisplayScale` constants. Already has `distance` and `focusBodyId`. |
| `OrbitLineRenderer` | Call `BodyRenderer.ComputeTier` independently. Read `focusBodyId` from `SolarSystemCamera`. Classify each orbit as "moon of focused" / "focused body itself" / "other" using `body.ParentId`. Adjust visibility/alpha per tier. |

### Orbit classification in OrbitLineRenderer

`OrbitLineRenderer` already iterates `world.Bodies` with access to `body.ParentId`.
Combined with `SolarSystemCamera.focusBodyId`, each orbit line is classified as:

- **Moon of focused body:** `body.ParentId == focusBodyId`
- **Focused body itself:** `body.Id == focusBodyId`
- **Other:** everything else

This drives per-tier visibility and alpha per the table above.

### Sim-side changes

**None.** The sim already provides all needed data through `RenderBodySnapshot`
(id, name, position, radius) and `World.Bodies` (parent/child relationships, SOI
radii). Camera distance is a presentation concern.

### Dead code cleanup

- `SphereOfInfluence.UpdateLOD()` — vessel-distance-based stub, not applicable.
  Remove or mark obsolete.
- `PartDefinition` LOD model slots (`OriginalModel`, etc.) and `GenericMesh` —
  belong to the parts system, not celestial body LOD. Leave as-is for future
  parts work.

### Implementation order

1. **Move display radius constants + `ComputeDisplayRadius` to `DisplayScale`** —
   move `bodyRadiusDisplayScale` and `minBodyDisplayRadius` from `BodyRenderer`
   to `DisplayScale` as constants. Add single-parameter `ComputeDisplayRadius`.
   `BodyRenderer` reads from `DisplayScale`. No behaviour change.
2. **Add LOD tier enum + `ComputeTier` static method** — on `BodyRenderer`.
   Pure function of distance, body display radius, and threshold multipliers.
3. **Add `FocusedBodyDisplayRadius` to `SolarSystemCamera`** — compute from the
   focused body's `RadiusMetres` via `DisplayScale.ComputeDisplayRadius`.
4. **Implement tier selection in `BodyRenderer.LateUpdate()`** — call
   `ComputeTier`, apply visibility/scale per tier. Track `_previousDistance`
   and `_previousFocusBodyId` for hysteresis. Handle root-body focus and
   no-focus mode.
5. **Wire `OrbitLineRenderer`** — call `ComputeTier` independently, read
   `focusBodyId`, classify orbits, adjust visibility/alpha.
6. **Clean up dead code** — remove or obsolete `SphereOfInfluence.UpdateLOD()`.

### Data flow

```
SolarSystemCamera.distance ──────────────┐
SolarSystemCamera.FocusedBodyDisplayRadius ┤
SolarSystemCamera.focusBodyId ─────────────┤
                                           ├── BodyRenderer.ComputeTier() [pure]
BodyRenderer thresholds (Inspector) ───────┤    → LodTier
                                           │
World.Bodies (parent/child, SOI) ──────────┼── BodyRenderer.LateUpdate()
                                           │    → per-body visibility/scale
                                           │
BodyRenderer.ComputeTier() [pure] ─────────┼── OrbitLineRenderer.LateUpdate()
SolarSystemCamera.focusBodyId ─────────────┤    → orbit classification
                                           │    → line visibility/alpha
```

## Tools and Technologies

- C# for core implementation.
- Unity for rendering (existing classes extended, no new frameworks).
- Inspector-configurable thresholds for tuning.
