# 013-close-up-factor.md — See the craft when you zoom in

**Status: implemented.** Closed after Editor verification of Factor 1 close-up,
`M` map lerp, 1/6000 floor, and the follow-on visual fixes (craft icons,
exaggeration taper, texture meridian, pad height vs mesh longitude). Next
product plan is `014-close-range-terrain.md`.

## Goal

Scroll in on a focused craft until the real part mesh is a readable object — painted,
lit, and in proportion to the nearby body — instead of a black dust speck. Scroll out
and Factor falls smoothly to **1/6000**, which is the original's distant / map scale
(`14` §7.16): the planet is a real disc, the craft is a findable speck (S5). `M`
jumps to that same orbit view and back, the key plan 010 reserved for map. One
scene, one camera. No second universe. This is plan 010 §S6, now its own plan,
because the formula 010 left behind would not actually make a 2 m part readable.

## Problem

### What you see

Focus the pad craft, scroll all the way in. The mesh goes solid black (or vanishes into
the near plane). The planet next to it is fine. Mid-zoom the craft is a cyan
placeholder-sized blob because S5 exaggeration is doing its job; the failure is only
the last metre of zoom, which is exactly the view you fly from.

Confirmed again during plan 011 Editor testing and named in 011 Future Enhancements #5
and 012 Future Enhancements #5. Not a regression those plans introduced.

### Why (numbers, not vibes)

Unity only ever sees `float32((world64 − origin64) × Factor)`. `WorldScale.Factor` is a
public static, initialised to `1e-6` and **never written at runtime**
(`unity/Assets/Periapsis/Scripts/DisplayScale.cs`). Every length in the solar-system
view goes through it: body radii, vessel poses, the pad, orbit samples, camera
min-zoom, craft near-clip.

A 2 m part at that Factor is **0.000002 Unity units**. float32 can *store* that number.
What it cannot do is light it: normals, shadow acne, and the standard shader all fall
apart at near-zero scale. That is the black mesh. The camera's craft-focus near clip is
`max(distance × 0.05, 0.5 × Factor)` (`SolarSystemCamera.ApplyTransform`) — at Factor
`1e-6` that floor is `5e-7`, so the vessel also sits on the near plane.

64-bit sim state does not help. Plan 010 already said this: 64-bit stops at the
sim→render door.

### Why S5 exaggeration is the wrong tool

`VesselDisplay.DisplayScaleUniform` (plan 010 S5) gives the focused craft a screen-size
*floor* and culls it at System LOD. That answers “find the ship next to the planet.”
It scales **only the craft** (and the pad, which copies the same shape). The planet
stays at true × Factor.

If we pushed S5 until a 2 m mesh was ~1 display unit while Factor stayed `1e-6`, the
home body (radius 600 km → 0.6 display units) would sit next to a 1-unit rocket. That
is the house-next-to-a-marble bug S4 exists to forbid. Exaggeration and close-up scale
are different jobs: one makes a distant object findable, the other makes a nearby
object real.

### Why Surface mode is the wrong tool

Plan 007 already has a `Factor = 1` pipeline (`SurfaceModeController`): press `G`,
disable `SolarSystemCamera`, hide every solar-system object, spawn a walking capsule
on a second quadsphere. That is a mode switch for *on foot*. Flight close-up has to
stay on the solar-system camera so you can scroll from “whole system” to “this
command pod” without changing worlds. Reusing Surface would also hide the planet you
are flying relative to.

### Why 010's own S6 formula is incomplete

010 S6 / the S6 task block said:

> when zoom is in the near-vessel band: `Factor = clamp(budget / span, 1e-6, 1)`,
> cull bodies outside the local span.

If `span` is the nearby body's radius (the only local length that actually threatens
float32), `budget / 600e3` at a 2 000-unit budget is Factor `≈ 0.003`. A 2 m part
becomes **0.006 display units** — still a speck, still black. Fitting the planet
into a display budget and making a part readable are opposite constraints. The
planet being 300 000 display units across is *fine*; Unity can draw that sphere.
What is not fine is drawing Duna at 7e9 m × 0.5 Factor.

So the rule is: **Factor is set so the focused craft is readable. Distant bodies are
culled. The nearby body is allowed to be huge.**

### The pop nobody called out

`SolarSystemCamera.distance` is in **display units**, not metres. Overlay converts
with `distance / Factor`. `MinDistance` on a craft is `5 × Factor`. Scroll multiplies
`distance` by a fraction.

If you raise Factor from `1e-6` to `0.5` and leave `distance = 28`, the camera just
teleported from 28 000 km to 56 m. Any S6 that writes Factor without storing zoom in
sim metres will pop. 010's task block did name “zoom stored as float64 sim metres”;
that is not optional, it is the whole seam.

### Far clip

`cameraFarClipPlane` is a fixed 500 000. At Factor `0.5` the home body's far side from
the pad is `1.2e6 × 0.5 = 600 000` display units — the back of the planet clips.
Far clip has to grow with `nearbyRadius × Factor`. The sun body is already a
directional light (plan 004); do not try to place the sun mesh at close-up Factor.

### The original already solved this — we have not read their number

This is not a new problem. The original engine is the same Unity float32 box, with
the same solar-system-sized leftovers. They did not draw the craft and the outer
planets in one transform scale. They shipped **two GameObjects per body**:

- a close / surface object (`m_Layer == 15`, PQS — `14` §7.6 / §7.11)
- a distant-view object (`m_Layer == 10`, “scaled space” — `14` §7.12)

Same body name, low-poly sphere, own material and textures. `docs/10` §2.2 already
recorded the idea as a presentation transform, not a second physics world. Someone
picked a compression a long time ago and lived with it for a decade. That is
worth measuring before we treat `1e-6` as inherited wisdom. Plan 001 chose that
floor so the *whole system* fits in float32; it was never claimed to be their
number.

**The measurement is already queued** as standing-plan item 26 / `14` §8 item 18,
and it is a data cross-check, not a play session and not community lore:

1. Each layer-10 `GameObject` has a `Transform`. Layout is decoded (`14` §7.9);
   `docs/analysis-tools/assetprobe/Transform.cs` already reads `m_LocalScale`.
2. Each body's real radius is decoded on a different component (`15` §4).
3. For all 16 non-star bodies §7.12 located: `ratio = |m_LocalScale| / radius`.
4. Same objects, `m_LocalPosition` versus that body's semi-major axis (`15` §7):
   is *position* compressed by the same constant as *size*?

| If we see… | It means… | What 013 does with it |
|---|---|---|
| One constant *K* across all 16 scales | Linear world compression. Their distant Factor is *K* (or `1/N` if the mesh is a unit sphere — say so in the table). | **Our Factor floor becomes that constant**, not `1e-6`. |
| Same *K* on positions as on scales | They shrank the whole sky uniformly. | Floor as above. Confirms “one multiplier” for the distant layer. |
| Scale ratio constant, positions not | Size is compressed; placement is something else. | Floor from the scale ratio. Write the position scheme down; do not invent a second Factor to chase it. |
| Ratio varies with body size | They mixed compression with a screen-size / small-body boost — the same job as our S5. | Keep a linear floor; do not copy per-body fudge into Factor. S5 already does that job. |
| `m_LocalScale` identical on every body | Unit spheres; size lives on the mesh or another field. | Find the actual size field before touching the floor. |

**Clean-room.** Produce the 16-row table from the two datasets this repo already
knows how to parse. Do not take a wiki figure as the answer. After the table
exists, a published number may be used the same way `15` / `16` / `17` did: as a
check against a measurement we made, never as the measurement.

**What this does not change.** Their two-object split is evidence the problem is
real, not a recipe for a second camera. Option C stays rejected for *flight*:
010's one scene still stands. Read their cleverness as two *numbers* we already
want:

- **Ceiling = 1** — their close / surface layer is metres. Surface mode and a
  readable craft already assume this.
- **Floor = their distant *K*** — once measured. Dynamic Factor is how one
  camera walks between those two numbers without their second layer.

**Measured (Block 0, `14` §7.16).** Linear. Display radius is
`SphereCollider.radius × localScale`, and that product is **`m_Radius / 6000`**
on 13 of 17 bodies to three figures (the other four are authored tweaks, largest
+12%). Four small bodies use collider 100 instead of 1000; the product is the
same law. Scene positions are a diagram, not SMA/6000. Close layer (PQS,
`m_Layer == 15`) is `scale = 1`. They keep both numbers at once with **two
cameras** on `level9` (`Camera LocalSpace` + `Camera ScaledSpace` +
`GalaxyCamera`). 6000 is not a named key in `Physics.cfg`.

So their two numbers are exactly the ones 013 already wanted:

- Ceiling = **1** (local / surface / craft)
- Distant Factor = **1/6000 ≈ 1.667×10⁻⁴**

That distant number is **167× larger** than today's floor `1e-6`. Adopting it
as our single-camera floor would enlarge the current system view by that factor
and needs camera-default retuning. Keeping `1e-6` keeps today's framing and
treats 1/6000 as documentation, not a knob. **This is the one decision Block 0
leaves open — see Locked decision 3.**

## Options

| | Approach | Verdict |
|---|---|---|
| **A** | One scene, one camera, **dynamic Factor**. Store zoom in metres. Raise Factor only when a craft is focused and the camera is in the near-vessel band, so a ~2 m mesh is ~1 display unit. Cull bodies whose display offset would blow the span/far-clip budget; always keep the attractor. Grow far clip with the nearby body. | **Chosen.** Completes 010 S6 with the formula 010 got wrong. Preserves plan 001 (one linear multiplier, proportions sacred) and plan 010 (no second universe). |
| B | Second pipeline, Surface-style, `Factor = 1`, mode key to enter “flight close-up.” | Reject. Breaks continuous zoom. Duplicates Surface. Hides the planet. |
| C | Two cameras composited (scaled-space backdrop + 1:1 craft). | Reject for this plan. The original *did* keep two presentation objects per body (layer 10 vs 15); that is the clever split we are about to measure. Copying it as a second camera/scene is still 010's forbidden “second universe.” We take their two *numbers* (1 and *K*), not their two cameras. |
| D | Keep Factor at `1e-6`, locally scale only the craft (S5 cranked up). | Reject. Breaks S4 proportion. House next to marble. |
| E | Raise the static Factor globally and leave it there. | Reject. System view explodes (outer bodies at tens of millions of display units) or the close-up stays unreadable. Factor has to move with zoom. |

A hybrid “two Factors in one frame” (cluster at 0.5, distant bodies at `1e-6`) is just
A plus a second number that cannot share a space. Don't.

## Locked decisions

1. **Option A.** One `WorldScale.Factor`, still the only length multiplier in the
   solar-system view. It becomes a per-frame value, not a compile-time constant.
2. **Zoom lives in sim metres.** `SolarSystemCamera` stores `orbitMetres` (float64).
   Display `distance = orbitMetres × Factor` is derived every frame after Factor is
   known. Scroll and keyboard zoom multiply `orbitMetres`. `MinDistance` in metres
   is a craft floor (~5 m) or the body surface, never a display-unit fossil.
3. **Factor policy is “readable craft,” not “fit the planet.”**
   - Floor: **`1/6000`** (their distant / map Factor, `14` §7.16). Today's `1e-6`
     is retired; it was a plan-001 fit number, not a precision requirement.
   - Ceiling: **`1`** — flight close-up, same as their local-space camera and our
     Surface walk. A 2 m mesh is 2 display units. This is how you *fly*.
   - Blend is **craft-scale → planet-scale**, not a fixed 2 km. Log-lerp
     `orbitMetres` between a near end (~10–50 m, Inspector) and a far end of
     about **2 × nearby body radius** (whole planet in frame → floor). No nearby
     body: far end is a large constant. Body focus never raises Factor (planet
     close-up stays on the floor; quadsphere already handles that).
   - System view is ~167× larger than today's FreePlay. Retune camera defaults.
     Far clip grows, or the span cull hides what does not fit.
4. **Cull by display span, not by “is a moon.”** After Factor is known, a body whose
   `|(pos − origin) × Factor|` exceeds a span budget (far clip, or a slightly
   tighter named constant) is hidden. The focused craft's attractor is never culled.
   Unfocused crafts at System LOD still hide via S5.
5. **Far clip grows.** `far = max(today's 500 000, ~2.2 × nearbyRadius × Factor)`.
   Near clip stays “a fraction of display distance, floored by `0.5 m × Factor`.”
6. **S5 stays.** When Factor rises, true craft scale exceeds the screen-size floor
   and exaggeration becomes a no-op. Do not special-case it off.
7. **Surface mode is untouched.** Still a separate `Factor = 1` walk pipeline on `G`.
8. **One camera.** Two draw passes on that camera only if Editor verification shows
   the near mesh and the planet eating each other. Do not start with a second
   camera, a second scene, or a reversed-Z project.
9. **One writer.** Only the solar-system camera (via a small pure policy function)
   assigns `WorldScale.Factor`. Nobody else touches it.
10. **Policy function is testable without Unity.** The blend lives in
    `sim/Presentation` as a pure function of (`orbitMetres`, `hasCraftFocus`,
    knobs). `dotnet test` covers the numbers. Unity only applies the result.
11. **Doubles already own precision. Factor is a presentation size, not a
    precision knob.** Origin subtract and `× Factor` already run in float64
    (`DisplayScale.GetBodyDisplayPosition`). The float32 error in *metres* is
    `|offset| × 2⁻²³` — Factor cancels. The original's wobble is float32
    *world state* and a leaky local origin, neither of which we have. `1/6000`
    is large enough that a home-body disc is 100 Unity units (true scale, less
    S5). It is still far too small for a 2 m mesh (0.00033 units) — that is
    what the ceiling is for. Not “good enough to skip close-up Factor.” Good
    enough as the *distant* end of the same slider they split across two
    cameras.
12. **`M` is map / orbit view. `V` stays camera-up.** Plan 010 reserved `M` and
    later bound `V` to Surface / Orbit / Docking. Do not overload `V`.
    - Scroll is always live. Zooming out *is* the transition to 1/6000. Zooming
      in *is* the return to 1:1. No mode lock that traps you in map the way the
      original did — our one camera is a slider, not two worlds.
    - `M` is the express button: animate `orbitMetres` (and so Factor) over a
      short lerp (~0.4–0.8 s) to a canonical orbit framing — a few body radii
      around the focused body, or the craft's attractor if a craft is focused.
      `M` again animates back to the last pre-map `orbitMetres` (chase distance
      on the craft if we never saved one). Pitch/yaw are kept.
    - This is **not** the standing-plan map UI (manoeuvre nodes, patched-conic
      edit). Overlay can say `map` vs `flight`. Nodes are a later plan.

## Solution

### 1. Pure Factor function

A new type next to the existing presentation adapter. Inputs: orbit metres, whether
focus is a craft, nearby body radius, the floor/ceiling/band knobs. Output: Factor
in `[1/6000, 1]`. Log-lerp between craft-scale and ~2 × radius. Body focus →
floor. Tests: close-in craft → ceiling; craft zoomed past ~2 R → floor; body
focus at 20 m → floor; endpoints monotonic and clamped.

### 2. Camera owns metres and Factor

`SolarSystemCamera.LateUpdate` already runs at execution order −100, before
`BodyRenderer` (−10) and the vessel renderers. First thing in that update, after
input has changed `orbitMetres`:

- ask the policy function for this frame's Factor
- write `WorldScale.Factor`
- derive display `distance`
- then origin, transform, near/far clip as today

Migrating the existing default `distance = 28` (display units at Factor `1e-6`)
means the first frame's `orbitMetres` is `28 / 1e-6 = 2.8e7` m if no craft is
focused — same view as today. Craft-focus min zoom becomes 5 m of orbit, not
`5e-6` display units.

### 3. Bodies that do not fit, leave

`BodyRenderer` already hides moons at System tier and swaps the focused body to a
quadsphere when close. Add a span cull: if a body's display position length exceeds
the budget, deactivate it. The attractor (`LodFocusBodyId`) is exempt. When Factor
falls back to `1/6000`, distant bodies that fit the span return with no extra
work — their display offsets shrink back under the budget.

Landed attach (`TryPlaceOnBody`) is already per-frame and uses a unit-sphere local
point × the body's current display scale. When Factor (and therefore body
`localScale`) changes, the craft stays on the same texel. Do not invent a second
attach path.

### 4. Everything else just reads Factor

`PartVesselRenderer`, `PlaceholderRenderer`, `LaunchPad`, `OrbitLineRenderer`,
`DisplayScale.GetBody/VesselDisplayPosition` already multiply by `WorldScale.Factor`
every frame. They do not need a new scale concept. Overlay's
`distance / Factor` becomes `orbitMetres` directly so the readout does not depend
on write order.

### 5. `M` animates to the floor framing

On `M`: if `orbitMetres` is still in the craft-scale half of the band, save it and
lerp to `k × nearbyRadius` (k ≈ 2–3, Inspector) over a fraction of a second.
If already in the planet-scale half, lerp back to the saved value (or ~20 m on
the focused craft). Scroll during the lerp cancels it and takes over. Overlay:
`flight` while Factor is near 1, `map` while Factor is near 1/6000.

### 6. Depth fallback (only if needed)

If the readable craft and the planet surface z-fight on the pad, draw the nearby
body and the craft in two passes on the same camera (010's own escape hatch).
Not in the first implementation slice.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `docs/14-planetary-scene-data.md` §8 item 18 | Modify | Record the 16-row scale/position table; close or rephrase the item. |
| `docs/00-project-plan.md` item 26 | Modify | Tick or rephrase once the table exists. |
| `docs/analysis-tools/assetprobe/` | Modify only if a one-shot dump is missing | `Transform.cs` already parses scale; prefer extending `scaledspacechain` over a new tool. |
| `sim/Presentation/CloseUpFactor.cs` | New | Pure Factor policy. Zero `UnityEngine`. |
| `tests/Periapsis.Sim.Tests/CloseUpFactorTests.cs` | New | Floor/ceiling/band/body-focus cases. |
| `unity/Assets/Periapsis/Scripts/DisplayScale.cs` | Modify | Comment: Factor is per-frame, still the only multiplier. No second Factor. |
| `unity/Assets/Periapsis/Scripts/SolarSystemCamera.cs` | Modify | Store `orbitMetres`; write Factor; derive `distance`; grow far clip; bind `M`; lerp to map framing. |
| `unity/Assets/Periapsis/Scripts/BodyRenderer.cs` | Modify | Span-cull non-attractor bodies when their display offset is too large. |
| `unity/Assets/Periapsis/Scripts/DebugOverlay.cs` | Modify | Camera-distance readout from `orbitMetres`, not `distance / Factor`. |

No change to Surface mode, `VesselDisplay` (S5), part loading, or sim physics.

## Implementation Order

1. **Read their scale.** **Done** — `14` §7.16. Floor is `1/6000`.
2. Policy function + tests. Floor `1/6000`, ceiling `1`, far end ≈ 2 R.
3. Camera: `orbitMetres`, Factor write, derived `distance`, far-clip growth.
4. Span cull + overlay (`flight` / `map` from Factor).
5. `M` lerp to canonical orbit framing and back. Scroll cancels the lerp.
6. Editor: pad close-up at 1:1; zoom out to 1/6000 planet; `M` both ways;
   `V` still cycles camera-up. Two-pass depth only if z-fight.

## Verification

### Research (before any Factor write)

- 16 rows, every non-star body §7.12 located. Columns: body (data-literal name),
  radius from `15` §4, `|m_LocalScale|`, scale/radius, `|m_LocalPosition|`, SMA
  from `15` §7, position/SMA.
- State in one sentence whether scale/radius is one constant, and whether
  position/SMA matches it.
- Floor default in the policy function matches that sentence.

### Unit (policy)

- Craft focus, `orbitMetres = 10` → Factor equals the ceiling (1).
- Craft focus, `orbitMetres` ≥ ~2 × nearby radius → Factor equals `1/6000`.
- Body focus, `orbitMetres = 10` → Factor still the floor.
- Inside the band, Factor is between floor and ceiling and increases as orbit metres drop.
- Output never leaves `[1/6000, 1]`.

### Manual (Editor)

1. **Pad close-up (flight).** Focus the pad craft, scroll in: real part mesh,
   painted, not black. Factor near 1. Overlay `alt` / `asl` still ~25 m / ~140 m.
2. **Smooth zoom to orbit view.** Scroll out: Factor falls continuously; at a
   couple of body radii the home body is a ~100-unit disc (1/6000) and the
   overlay says `map`. No pop.
3. **`M`.** From the pad, `M` lerps to that orbit framing. `M` again lerps back
   to the craft. Scroll during the lerp cancels it. `V` still cycles camera-up.
4. **In flight.** Chase at tens of metres: readable mesh (1:1). Zoom out or `M`:
   1/6000 planet. Time-warp and land (012) still work.
5. **Body focus.** Tab to the home body: Factor stays at the floor; quadsphere
   path still works.
6. **Surface `G`.** Walk mode still enters and exits. No Factor leak.
7. **No map UI.** No manoeuvre nodes, no new scene. Overlay label only.

### Regression

- `dotnet test Periapsis.sln` green (new policy tests + existing 012/011 session tests).
- `unity/sync-plugins.ps1` after `sim/` changes.
- Landed attach still rides the spinning mesh (012). Radial-out camera up still
  works on the pad.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Writing Factor every frame makes a forgotten reader pop or divide by the old value | Medium | One writer; derive display distance *after* the write; overlay reads metres |
| Far-clip growth lets a forgotten distant mesh into the frame at huge coordinates | Medium | Span cull first; far clip is a backstop |
| Log blend feels sluggish or sudden | Low | Inspector knobs on the band; tune in Play |
| Quadsphere at Factor ≈ 1 is a 600 000-unit mesh (32 subdivisions, ~km quads) | Low | Already accepted on the pad at tiny Factor (same facet size in *metres*); close-up will look as faceted as Surface mode already does. Terrain LOD is not this plan |
| Two-pass depth needed after all | Low | Explicit follow-up; do not build it speculatively |
| `distance` is public and other scripts read it | Medium | Keep the field as the derived display value so existing LOD (`ComputeTier(cameraDistance, bodyRadius, …)`) keeps working — both sides scale with Factor, ratios hold |

## Future Enhancements

1. Two-pass depth on the same camera if pad close-up z-fights.
2. Terrain LOD / higher quadsphere density so the dirt under a Factor-1 craft is
   not kilometre-sized facets — **now plan 014**.
3. 16-bit launch-site decals (`14` §7.14.6) — **now plan 014** (same plan as 2).
4. Ground-facility Unity meshes (standing-plan item 24) — the reason a readable
   pad view is worth having.
5. Editor close-up will want the same Factor policy (sketch 017); do not invent a
   third scale.

## Out of scope

- Surface mode changes.
- Multi-part craft meshes (sketch 015).
- Stock shaders (`10` §4.2).
- Second scene, sun-stationary sky.
- Full map UI (manoeuvre nodes, patched-conic edit). `M` is framing + Factor only.
- Changing plan 001's “one linear multiplier” rule.
- Changing S5's screen-size floor numbers.
