# Solar System — Implementation Plan

**Status:** draft — scoped to a 3-body demo (Sun, Earth, Moon) at 1:10 visual scale.
Stock body catalogue extraction is explicitly out of scope (see docs/09 §1.2.1).

---

## 0. Goal

A visible, orbiting solar system: the Sun at the centre, Earth orbiting it, the Moon orbiting
Earth. Bodies move according to real Keplerian mechanics (the solver already exists in
`sim/Orbit/`). Bodies are rendered as textured spheres. The user can watch the system evolve
over time with time-warp controls.

**Scale policy:** `content/solar-system.cfg` bakes a 1:10 spatial scale directly into the
body data — radius, semi-major axis, SOI, and atmosphere heights are all real values ÷10.
μ is real ÷100 (not ÷10): Kepler's third law, T = 2π√(a³/μ), means shrinking `a` by 10×
while compressing time by √10 requires μ_new = μ_real/100 (see the derivation comment at
the top of `solar-system.cfg`). This is a genuine 1:10 model, not a presentation-only trick
— an earlier version of this file described the latter, but the data never actually matched
that description (only μ was touched; radius/sma/soi stayed at real, unscaled values).
Vessels remain 1:1 (camera-local, near origin) per existing policy.

Even at 1:10, Earth's orbit (1.496e10 m) is still far beyond what a float32 Unity transform
can render — object positions at that magnitude quantize to the point where a body's own
mesh vertices collapse into each other. `DisplayScale` (`unity/.../DisplayScale.cs`) applies
a further logarithmic distance compression at render time, shared identically between
`BodyRenderer` and `OrbitLineRenderer` so a body and its orbit line never drift apart.

---

## 1. Body Parameters (1:10 scale reference)

Real physical values alongside what's actually stored in `content/solar-system.cfg`
(radius/sma/SOI ÷10, μ ÷100 — see §0). SOI is the patched-conic radius
r_soi = a·(μ_body/μ_parent)^0.4; since every μ is scaled by the same /100 factor the mass
ratio is unchanged, so SOI scales exactly like `a` (÷10 from real).

| Body | Real μ (m³/s²) | cfg μ (m³/s²) | Real radius (m) | cfg radius (m) | Real SOI (m) | cfg SOI (m) |
|---|---|---|---|---|---|---|
| Sun | 1.327e20 | 1.327e18 | 6.957e8 | 6.957e7 | ~1e19 (root, arbitrary) | 1e17 |
| Earth | 3.986e14 | 3.986e12 | 6.371e6 | 6.371e5 | 9.216e8 | 9.216e7 |
| Moon | 4.905e12 | 4.905e10 | 1.737e6 | 1.737e5 | 6.626e7 | 6.626e6 |

Real orbit distances: Earth–Sun 1.496e11 m → cfg 1.496e10 m; Moon–Earth 3.844e8 m → cfg
3.844e7 m.

**Note:** even at the cfg's 1:10 scale, Earth's orbit is 1.5e10 Unity units — still far too
large for direct rendering. `DisplayScale`'s logarithmic distance compression (§0) is what
actually makes this renderable; it isn't optional polish, it's load-bearing.

### 1.1 Orbital elements for ephemerides

Classical elements for Earth around Sun and Moon around Earth. These define the body
ephemerides that replace the current static `BodyLayout.DemoLayout()`.

Values below are approximate J2000-era mean elements — sufficient for a visible demo, not
an ephemeris match.

**Earth around Sun:**

| Element | Symbol | Value | Unit |
|---|---|---|---|
| Semi-major axis | a | 1.496e11 | m |
| Eccentricity | e | 0.0167 | — |
| Inclination | i | 0.0 | deg (ecliptic reference) |
| Arg. of periapsis | ω | 102.9 | deg |
| Long. ascending node | Ω | 0.0 | deg |
| Mean anomaly at epoch | M₀ | 0.0 | rad (adjustable for visual) |

**Moon around Earth:**

| Element | Symbol | Value | Unit |
|---|---|---|---|
| Semi-major axis | a | 3.844e8 | m |
| Eccentricity | e | 0.0549 | — |
| Inclination | i | 5.145 | deg |
| Arg. of periapsis | ω | 318.2 | deg |
| Long. ascending node | Ω | 125.1 | deg |
| Mean anomaly at epoch | M₀ | 0.0 | rad |

### 1.2 Body rotation

| Body | Rotation period (s) | Initial phase θ₀ (rad) |
|---|---|---|
| Sun | 2.16e6 (~25 days) | 0 |
| Earth | 86164 (~23h 56m) | 0 |
| Moon | 2.36e6 (~27.3 days, tidally locked) | 0 |

---

## 2. What Exists

| Component | Status | Location |
|---|---|---|
| Kepler solver (elliptic + hyperbolic) | ✅ Done | `sim/Orbit/KeplerSolver.cs` |
| Elements ↔ state conversion | ✅ Done | `sim/Orbit/OrbitalElements.cs` |
| On-rails propagation | ✅ Done | `sim/Vessel/RailsPropagator.cs` |
| SOI patched conics | ✅ Done | `sim/Bodies/SphereOfInfluence.cs` |
| BodyRecord (id, μ, SOI, parent, radius) | ✅ Done | `sim/Bodies/BodyRecord.cs` |
| Body catalogue config parser | ✅ Done | `sim/Config/BodyCatalogueConfig.cs` |
| Time warp | ✅ Done | `sim/Time/TimeWarp.cs` |
| Static body layout (fixed positions) | ✅ Done | `sim/Bodies/BodyLayout.cs` |
| Sim→render adapter | ✅ Done | `sim/Presentation/SimPresentationAdapter.cs` |
| Placeholder body rendering (coloured spheres) | ✅ Done | `unity/.../PlaceholderRenderer.cs` |
| Part model loading (.mu + textures) | ✅ Done | `unity/.../PartLoader.cs`, `MaterialBuilder.cs` |
| Texture loading (PNG/TGA) | ✅ Done | `unity/.../TextureLoader.cs` |

## 3. What Needs to Be Built

### 3.1 Body Ephemerides (sim layer)

**The core gap.** Bodies must orbit their parents instead of sitting at fixed positions.

**Changes:**

1. **Extend `BodyRecord`** with orbital elements (or a separate `BodyEphemeris` struct).
   The elements are the classical set: a, e, i, ω, Ω, M₀, epoch. Per docs/09 §1.2 these
   are required fields that were deferred.

2. **New `BodyPropagator`** (or extend `BodyLayout`): given a catalogue with ephemerides
   and a universal time, compute each body's inertial position by solving its Keplerian
   orbit around its parent. The Kepler solver already exists — this is a thin wrapper that
   walks the parent chain and composes positions.

3. **Replace `BodyLayout.DemoLayout()`** with ephemeris-driven positions. The static layout
   becomes a special case (or is removed).

4. **Extend `BodyCatalogueConfig`** to parse orbital element keys from `BODY` nodes:
   `sma`, `ecc`, `inc`, `lpe`, `lan`, `mna`, `epoch`. Angle units follow the same
   convention as vessel orbits (docs/09 §1.3): INC/LPE/LAN in degrees, MNA in radians.

5. **Extend `demo-bodies.cfg`** (or write a new `solar-system.cfg`) with real Sun/Earth/Moon
   parameters and orbital elements.

6. **Wire body positions into `World`** so `SimPresentationAdapter` picks up live positions
   each tick. The `World.BodyPositions` dictionary already exists — it just needs to be
   populated from ephemerides instead of the static layout.

**Files to create/modify:**
- `sim/Bodies/BodyEphemeris.cs` — new struct
- `sim/Bodies/BodyPropagator.cs` — new, uses `KeplerSolver`
- `sim/Bodies/BodyRecord.cs` — add optional ephemeris field
- `sim/Bodies/BodyLayout.cs` — replace or wrap with ephemeris-driven version
- `sim/Config/BodyCatalogueConfig.cs` — parse orbital element keys
- `sim/World/World.cs` — call `BodyPropagator` per tick
- `content/solar-system.cfg` — new config with Sun/Earth/Moon

**Tests:** unit tests for `BodyPropagator` — verify Earth position after 1/4 year is ~90°
around the Sun, Moon completes one orbit in ~27.3 days, SOI transitions still work.

### 3.2 Body Rotation (sim layer)

Small addition to support body-fixed frame.

**Changes:**

1. **Add `RotationPeriod` and `InitialPhase` to `BodyRecord`** (optional doubles, seconds
   and radians).

2. **Compute rotation angle** per body per tick: `θ(t) = θ₀ + 2π · (t - t₀) / T_rot`.

3. **Expose in `RenderBodySnapshot`** so the renderer can rotate the body mesh.

**Files to modify:**
- `sim/Bodies/BodyRecord.cs` — add fields
- `sim/Config/BodyCatalogueConfig.cs` — parse `rotPeriod`, `rotPhase`
- `sim/Presentation/RenderFrameSnapshot.cs` — add rotation angle to `RenderBodySnapshot`

### 3.3 Textured Body Rendering (Unity layer)

Replace `PlaceholderRenderer`'s primitive spheres with proper textured bodies.

**Approach:**

1. **Body mesh:** use Unity's built-in sphere primitive (high-res, e.g. 128×64 segments)
   as the base mesh. This avoids needing to load body terrain models from game data for now.
   Terrain/displacement is a future milestone (docs/10 §1.3).

2. **Body textures:** load surface diffuse textures from the game install. Body textures
   live inside Unity `SerializedFile` assets under `KSP_x64_Data/` (docs/14):
   - `sharedassets2.assets` → scaled-space and ground textures (Kerbin, Mun, skybox)
   - `sharedassets9.assets` → Duna, Eve, Jool textures
   - `sharedassets0.assets` → scatter/detail textures per body

   This requires a `SerializedFile` Texture2D pixel reader — the container format is
   specified (docs/14 §2–§6) but pixel data extraction is not yet decoded (docs/14 §8).
   The `assetprobe` tool (docs/assetprobe/) can list texture names but not read pixels.

   **Fallback:** if the pixel reader is not ready, use procedural textures (solid colours
   with noise) for the initial demo. The Sun gets an emissive yellow-orange, Earth gets
   a blue-green, Moon gets grey.

3. **Body material:** create a simple unlit or lit material for bodies. The Sun should be
   emissive (unlit). Earth and Moon use a lit shader with the surface diffuse as `_MainTex`.
   Normal maps and specular are future polish.

4. **Scale policy:** at 1:10 scale the numbers are still enormous (Sun radius = 70M Unity
   units). We need a **distance-adaptive scale**:
   - When the camera is near a body, render it at 1:10 (or 1:1 for very close approach).
   - When viewing the system from afar, compress distances so everything fits on screen.
   - This is a presentation-only transform (docs/10 §2.2: "scaled-space may use a separate
     scale factor; it is a presentation transform, not a second physics world").

   A practical first approach: logarithmic distance compression. The renderer maps
   camera-to-body distance through a log curve so both close-up and system views are
   visible. This is what the existing `bodyRadiusDisplayScale` + log clamp in
   `PlaceholderRenderer` already does in primitive form.

5. **Atmosphere glow:** simple additive rim shader for Earth's atmosphere. Can be a second
   pass on the body sphere or a slightly larger transparent sphere. Not required for first
   visible result.

**Files to create/modify:**
- `unity/.../BodyRenderer.cs` — new, replaces or extends `PlaceholderRenderer` for bodies
- `unity/.../BodyMaterialBuilder.cs` — new, creates body materials from loaded textures
- `unity/.../BodyTextureLocator.cs` — new, resolves body texture paths from install
- `unity/.../PlaceholderRenderer.cs` — remove body rendering (keep vessel placeholders)

### 3.4 Orbit Lines (Unity layer)

Draw orbital paths for bodies and vessels.

**Approach:**

1. **Body orbit lines:** for each body with ephemerides, sample the Keplerian orbit at N
   points (e.g. 128) and draw a `LineRenderer` in the parent body's frame. Update when the
   body's SOI parent changes (unlikely for stable demo but the code should handle it).

2. **Vessel orbit lines:** same approach using the vessel's orbital elements around its
   dominant body. The elements are already available from `RailsVessel`.

3. **Scale:** orbit lines must use the same distance-adaptive scale as bodies.

**Files to create:**
- `unity/.../OrbitLineRenderer.cs` — new, draws orbit paths from orbital elements

### 3.5 Camera System (Unity layer)

The current `CameraFollow` is a simple orbit cam locked to the vessel. For solar system
view we need:

1. **Free camera** that can move from surface level to system scale.
2. **Body focus:** click/select a body and centre the camera on it.
3. **Distance-adaptive near/far planes** and movement speed.
4. **Scale-aware rendering:** the camera's position is in real SI, but the rendered scene
   applies the 1:10 (or adaptive) scale. The camera-local projection in
   `SimPresentationAdapter` already subtracts the origin — the scale factor is an
   additional transform on top.

**Files to create/modify:**
- `unity/.../SolarSystemCamera.cs` — new, replaces `CameraFollow` for this demo
- `unity/.../CameraFollow.cs` — keep for vessel-close-up, but integrate with solar cam

### 3.6 Time Controls (Unity layer)

Time warp exists in `sim/Time/TimeWarp` but has no UI.

**Minimum viable:**
1. Play/pause button.
2. Time warp rate selector (1×, 10×, 100×, 1000×, 10000×, 100000×).
3. Display current UT and date.

**Files to create:**
- `unity/.../TimeControlUI.cs` — new, simple uGUI panel

---

## 4. Implementation Order

Each phase produces a visible, testable result.

### Phase A: Bodies orbit (sim only, no visual change yet)

1. Create `BodyEphemeris` struct with classical elements.
2. Add optional ephemeris to `BodyRecord`.
3. Write `BodyPropagator` — uses `KeplerSolver` to compute body positions from elements + UT.
4. Extend `BodyCatalogueConfig` to parse orbital element keys.
5. Write `content/solar-system.cfg` with Sun/Earth/Moon parameters.
6. Wire `BodyPropagator` into `World.Step()` so body positions update each tick.
7. Unit tests: Earth orbits Sun, Moon orbits Earth, positions are physically reasonable.

**Exit criterion:** headless sim produces correct orbiting positions for all 3 bodies over
time. Existing tests still pass.

### Phase B: Body rotation

1. Add `RotationPeriod` and `InitialPhase` to `BodyRecord`.
2. Parse from config.
3. Compute rotation angle per tick, expose in `RenderBodySnapshot`.

**Exit criterion:** `RenderBodySnapshot` carries a rotation angle for each body.

### Phase C: Textured body rendering

1. Identify body texture paths in the game install (investigation step — see §6).
2. Write `BodyRenderer` — textured spheres replacing placeholder bodies.
3. Implement distance-adaptive scale policy.
4. Sun is emissive/unlit; Earth and Moon are lit with surface diffuse.

**Exit criterion:** visible textured Sun, Earth, Moon on screen. Earth orbits the Sun,
Moon orbits Earth. Time-warpable.

### Phase D: Orbit lines + camera

1. Draw orbit path lines for bodies and vessels.
2. Implement free camera with body focus selection.
3. Distance-adaptive near/far planes.

**Exit criterion:** user can see the full system with orbit lines, zoom to Earth, watch
the Moon orbit.

### Phase E: Time controls + polish

1. Time warp UI (play/pause, rate selector).
2. Body name labels.
3. Basic atmosphere glow on Earth.

**Exit criterion:** a user can launch the scene, see a running solar system, control time,
and navigate the camera freely.

---

## 5. Scale Policy (detailed)

The simulation is always in real SI. The presentation applies transforms for rendering.

### Two-scale model

| Domain | Scale | Rationale |
|---|---|---|
| Vessel near a body | 1:1 (metre = Unity unit) | Existing policy; vessels are small |
| Solar system view | Adaptive / compressed | Sun–Earth distance is 1.5e11 m; cannot render 1:1 |

### Adaptive compression (first pass)

When camera-to-target distance exceeds a threshold, compress:

```
display_distance = reference_distance + log_scale * log10(real_distance / reference_distance)
```

Where `reference_distance` is the radius of the body the camera is focused on, and
`log_scale` is tuned so the next body's orbit fits on screen.

Body display radii are similarly compressed so they remain visible but not dominant:

```
display_radius = max(min_radius, log10(1 + real_radius * visual_scale) * k)
```

This is essentially what `PlaceholderRenderer` already does with its log clamp — it just
needs to be generalised and applied to the new textured body renderer.

### Camera origin policy

| Mode | Origin |
|---|---|
| Focused on body | body centre (inertial) |
| Focused on vessel | vessel position (inertial) |
| System view | barycentre or Sun centre |

The origin is subtracted before float32 projection (ADR-001). The adaptive scale is applied
after subtraction.

---

## 6. Open Questions

### 6.1 Body texture paths in the game install — RESOLVED

**Resolved by docs/14.** Body textures are **not** loose files in `GameData/`. They live
inside Unity `SerializedFile` assets under `KSP_x64_Data/`:

| File | External stream | Body texture content |
|---|---|---|
| `sharedassets2.assets` | `.resS`, 276 MB | **Primary planet-texture file.** Scaled-space views (`KerbinScaledSpace300/301`), Mun ground textures (`MunFloor [Diffuse] High/Medium`, `MunCliff [Diffuse]/[Normal]`, `MunBoulder`), skybox cubemap (`GalaxyTex_PositiveX/Y/Z/...`) |
| `sharedassets9.assets` | `.resS`, 1.3 GB + `.resource` 56 MB | Duna ground textures, Eve textures, Jool atmosphere gradient |
| `sharedassets0.assets` | `.resS` | Per-body scatter/detail textures (rocks, vegetation): `Kerbin_Giant_Quartz_E/D/S/N`, `Mun_Large_Crater_D/N`, `Duna_Stone_D/N` |

**Update:** pixel data extraction is no longer blocked — docs/14 §7.3–§7.4 now specify and
corpus-validate `Texture2D`'s field layout and the `.resS`/`.resource` read, at zero anomalies.
Implementing the reader/decoder and wiring it into `BodyRenderer` is real work, not a spec gap —
see `docs/plans/PLANETARY-DATA.md` Part 1 for the task breakdown (this doc's procedural-texture fallback,
item 2 below, is what's currently wired up while that work is pending).
1. A `SerializedFile` Texture2D reader (extends the `assetprobe` tool from docs/assetprobe/)
2. Fall back to procedural textures (solid colours, noise) for the initial demo — **current state**

### 6.2 Is 1:10 scale actually usable? — RESOLVED

No, not on its own. At 1:10 (see §1 for the corrected figures — an earlier version of this
section understated Earth's orbit distance by another 10× through the same µ-vs-distance
mixup that affected §0/§1):
- Sun radius: 6.957e7 Unity units
- Earth orbit distance: 1.496e10 Unity units
- Moon orbit distance: 3.844e7 Unity units
- Earth radius: 6.371e5 Unity units

These are still far too large for direct rendering — a body's own mesh vertices collapse
into a single point once its position magnitude swamps its size in float32. The adaptive
compression this section called "required" is now implemented: `DisplayScale.CompressDistance`
(`unity/.../DisplayScale.cs`) renders distances under 100 m 1:1 and compresses everything
beyond that logarithmically, shared identically by `BodyRenderer` and `OrbitLineRenderer`.
The 1:10 figure in `solar-system.cfg` is the simulation's actual spatial scale (so the
physics has sane proportions); `DisplayScale` is a separate, render-only transform on top
of it, applied fresh every frame from the real (well, 1:10) camera-local offset — not a
one-time bake.

### 6.3 Body models from game data

The user mentioned "models for them we can use extracted from the game data." The body
visual representation in the reference game uses:
- PQS (Procedural Quad Sphere) for terrain displacement
- Surface texture maps (diffuse, normal, specular)
- Ocean/cloud/atmosphere layers

For the demo, we can skip PQS/terrain and use Unity's built-in sphere mesh with surface
textures applied. The textures are the main visual identifier. If texture extraction from
the install works (same pipeline as part textures), this is straightforward.

If the body surface data is only available as PQS heightmaps in serialized assets, we can
use a smooth sphere with just the diffuse texture — still visually recognizable.

---

## 7. Config Schema Extension

New keys for `BODY` nodes (all optional; bodies without ephemerides remain static):

```
BODY
{
    id = 1
    mu = 1.327e20
    radius = 6.957e8
    soi = 1e18
    parent = 0

    // Orbital elements (absent for root body)
    sma = 0          // semi-major axis (m) — 0 or absent = root
    ecc = 0          // eccentricity
    inc = 0          // inclination (degrees)
    lpe = 0          // argument of periapsis (degrees)
    lan = 0          // longitude of ascending node (degrees)
    mna = 0          // mean anomaly at epoch (radians)
    epoch = 0        // epoch (seconds UT)

    // Rotation
    rotPeriod = 2.16e6    // rotation period (seconds)
    rotPhase = 0          // initial rotation phase (radians)
}
```

---

## 8. Dependencies

| Dependency | Status | Notes |
|---|---|---|
| Kepler solver | ✅ Available | `sim/Orbit/KeplerSolver.cs` |
| Orbital elements ↔ state | ✅ Available | `sim/Orbit/OrbitalElements.cs` |
| Config parser | ✅ Available | `data/Config/ConfigParser.cs` |
| Texture loader (PNG/TGA) | ✅ Available | `unity/.../TextureLoader.cs` |
| DDS texture loader | ❌ Missing | Most stock textures are DDS; needed if body textures are DDS |
| Body texture paths | ✅ Resolved (docs/14) | In `sharedassets2/9/0.assets` — need SerializedFile pixel reader |
| SerializedFile Texture2D reader | ❌ Missing | Container parsed (docs/14); pixel data extraction not yet decoded |
| Orbit line rendering | ❌ Missing | New Unity component |
| Adaptive camera | ❌ Missing | New Unity component |
| Time control UI | ❌ Missing | New Unity component |

---

## 9. Non-Goals

- Full stock body catalogue (15+ bodies) — deferred until body data extraction is solved
- Terrain / heightmap displacement — future milestone (docs/10 §1.3)
- Atmosphere visual effects beyond simple glow — future polish
- Map view with clickable bodies — future; camera focus is enough for demo
- Flight HUD / navball — separate milestone
- Vessel controls (throttle, staging) — separate milestone
- Save/load in Unity — separate milestone
- Stock shader implementation (27 shaders) — not needed for body rendering
