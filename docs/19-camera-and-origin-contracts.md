# Camera and Origin Contracts — Implementation Notes

**Status:** living document
**Created:** 2026-08-31 (plan 022a)
**Companion to:** `10-presentation-layer.md` §1.1 (camera origin policy), §2.2 (frame and precision
principles), §2.7 (presentation mode transitions)

> `10` states *what* the camera origin policy must be. This document records *how the Unity code
> actually implements it*, and the specific ways that implementation has been got wrong. It exists
> because camera positioning has now cost significant time in several plans, and every time the
> cause has been a violated invariant that nothing in the code states out loud.
>
> Read this before touching camera positioning, origin selection, or anything that places an object
> on a body's surface.

---

## 1. The three coordinate spaces

Confusing these is the single largest source of camera bugs in this project. There are three, and
conversions between them are lossy in ways that matter.

| Space | Units | Origin | Type | Where it lives |
|---|---|---|---|---|
| **Sim inertial** | metres, **Z-up** | the root body (the Sun) at exactly `(0,0,0)` | `Vec3` (float64) | `sim/` — `World.BodyPositions`, vessel state |
| **Body-fixed** | metres, **Z-up** | the body's own centre, co-rotating | `Vec3` (float64) | `Session.PadBodyFixedPosition`, `BodyFixedFrame` |
| **Unity display** | display units, **Y-up** | the camera origin (floating) | `Vector3` (float32) | everything under `SimHost` |

Two conversions apply, and **both** are needed when going from sim to display. Applying one and
forgetting the other is the classic failure:

1. **Axis swap** — sim is Z-up, Unity is Y-up: `new Vector3(v.X, v.Z, v.Y)`. Canonical
   implementations: `SurfaceModeController.SimToUnity`, `BodyRenderer.BodyFixedToMeshLocal`.
2. **Scale** — multiply by `WorldScale.Factor`. See `DisplayScale.SimToDisplay`.

> **Directions and orientations:** the axis swap is a *reflection*. The vessel root, built with
> `LookRotation`, is not, so the root's local frame is the body frame with X negated. Part poses are
> in the assembly frame, not the body frame. See `23-axes-and-handedness.md` before comparing any sim
> direction with something on screen.

### 1.1 `(0,0,0)` is not "nowhere"

The Sun is the root body and its true inertial position is **exactly** `(0,0,0)`. Therefore a
`Vec3` left at its default value is not a neutral placeholder — it is a specific, wrong location,
and a camera that lands there renders from inside the Sun. Any code path that fails to assign an
origin does not "leave the camera alone"; it silently teleports the camera to the Sun.

---

## 2. Invariants

These are load-bearing. Breaking one produces a camera that is somewhere unexpected, usually with
no error in the console.

### I1. `UpdateOrigin` assigns `CameraOriginInertial` on **every** return path

`SolarSystemCamera.UpdateOrigin` has several branches (interpolated snapshot, vessel focus, body
focus, fallback). Every one of them assigns `CameraOriginInertial` before returning, including the
fallback. A new early-return that skips the assignment inherits whatever was there before — in a
fresh session, `Vec3.Zero`, i.e. §1.1.

### I2. `InterpolatedOrigin` outranks `CameraOriginInertial`

`DemoFreePlayHost.Update` resolves the render origin as:

```
origin = DisplayScale.InterpolatedOrigin ?? solarCam.CameraOriginInertial
```

So `InitInterpolation`'s focus arguments **override** whatever the camera computed. Passing a
`focusBodyId` pins `InterpolatedOrigin` to that body's **centre** (`DisplayScale` — see the
`focusBodyId >= 0` branch). A mode whose origin is a point on the *surface* must therefore pass
`focusBodyId = -1` **and** `focusVesselIndex = -1`, or its carefully-computed origin is discarded
one call later. Both `-1` leaves `InterpolatedOrigin` null and lets the fallback through.

### I3. A body's radius is looked up **by id**, never by index

`World.Bodies` is an `IReadOnlyList<BodyRecord>`. Body ids are **not** list indices.
`Bodies[someBodyId]` compiles, returns a real `BodyRecord`, and is wrong. Search:

```
foreach (var b in world.Bodies) { if (b.Id != wantedId) continue; radius = b.EquatorialRadius ?? 0; break; }
```

`LaunchPad`, `BodyRenderer.TryPlaceOnSessionPad` and `DemoFreePlayHost.PlaceKscAnchor` all do it
this way. This mistake is especially nasty because a wrong radius produces a *plausible* position —
correct direction, wrong distance — which reads as a camera framing problem rather than a lookup bug.

### I4. Surface placement is body-fixed, never Unity world space

The origin floats and bodies rotate. An object placed at a fixed Unity world position drifts off
the planet within seconds. Place through `BodyRenderer.TryPlaceOnBody` /
`TryPlaceOnSessionPad`, or parent under the body mesh transform (§3).

### I5. Body mesh transforms do not exist until `BodyRenderer` has run

`BodyRenderer` is `[DefaultExecutionOrder(-10)]` and builds body transforms in its `LateUpdate`.
`TryGetBodyTransform` therefore **fails during `Start()`** — no `LateUpdate` has run yet. Anything
that needs a body transform must defer to a later frame and retry; it cannot be done in `Start`.
`DemoFreePlayHost.TryPlaceKscAnchorIfPending` is the reference pattern (succeeds on frame 3).

### I6. Mode state and camera state answer different questions

"Which mode is the game in" (`WorldState.CurrentMode`) and "has the camera been configured for that
mode" (`SolarSystemCamera.HubMode`) are not the same fact and must not guard each other. Setting
the mode in `Start` and then guarding camera setup on the mode means the setup never runs.

---

## 3. Two ways to place something on a surface, and when to use which

| | Per-frame placement | Parented to the body mesh |
|---|---|---|
| How | `BodyRenderer.TryPlaceOnBody` each `LateUpdate` | `transform.SetParent(bodyMeshTransform)`, once |
| Rotation | recomputed from the body's rotation angle every frame | inherited from the mesh for free |
| Origin shifts | recomputed every frame | inherited for free |
| Cost | per-object, per-frame | none after setup |
| Reference | `LaunchPad.LateUpdate` | `DemoFreePlayHost.PlaceKscAnchor` |

**Parenting is preferable for a static cluster** (buildings, markers, a whole site): one setup, no
per-frame maths, and no chance of a per-frame placement fighting some other component that also
writes the transform. Use per-frame placement for objects whose body-fixed position changes (a
landed vessel).

Both need the mesh-local convention: `BodyFixedToMeshLocal` returns a point on a **unit sphere of
radius 0.5**, which the mesh transform's scale (`2 × radius × Factor`) expands to display units. A
point on the surface therefore has mesh-local magnitude **exactly 0.5** — a useful assertion, and
the one that exposed I3 (observed 1.504 ⇒ radius wrong by 3×).

### 3.1 Deriving a surface normal

For a parented object, the mesh-local outward radial is simply `localPosition.normalized` — the
mesh is a sphere centred on its own origin. **Derive the normal from the already-converted
position**, never by converting the sim-space normal separately: two conversions are two chances to
forget the axis swap, and they then disagree. Assign it as `localRotation` (parent-relative), not
via `transform.up`, which is a **world-space** setter and ignores the parent's rotation.

---

## 4. Precision at `Factor = 1`

**`WorldScale.Factor` is 1 in the hub and in flight — always, not as the upper end of a blend.**
`SolarSystemCamera.cs:222-238` assigns `1f` on the hub branch and `_mapView ? MapDisplayFactor : 1f`
on the flight branch; `MapDisplayFactor` is `1e-6` and applies only to M-key map view, with a lerp
between the two while the view transitions. The vessel editor pins 1 as well
(`VesselEditorController.cs:142`). So one Unity unit is one metre everywhere a craft can touch
anything, and `Factor` is only ever *not* 1 in map view, where nothing is touched.

> **Correction, 2026-09-22 — this section previously read "close-up modes pin `WorldScale.Factor` to
> the `CloseUpFactor` ceiling (1)".** That is wrong and it is actively misleading: it implies `Factor`
> is the output of `CloseUpFactor.Compute`'s log-lerp between `1/6000` and `1`, and therefore that it
> sits below 1 whenever the camera is further out than `CloseUpFactor.NearMetresDefault` (20 m).
> `CloseUpFactor` no longer drives `WorldScale.Factor` at all — its surviving role is supplying orbit
> framing distances (`MapOrbitMetres`, `SolarSystemCamera.cs:875`). Plan 042 reasoned from the old
> sentence, concluded that facility colliders were sub-unit during flight, and built a whole design
> decision on it before measuring `Factor == 1.000000` with the camera 100 m from the craft. Recorded
> here rather than silently patched, because the type still exists, still computes that log-lerp, and
> will mislead the next reader the same way.

A body-centred mesh is enormous at this scale: a 600 km body has a mesh scale of 1,200,000 and its
surface sits 600,000 units from the mesh centre. An object parented at the surface has its world
position computed as `(mesh centre ≈ -600,000) + (local offset ≈ +600,000)`, and float32 precision
at magnitude 600,000 is about **6 cm**.

That is tolerable for a static, frozen scene and *not* tolerable for anything that must move
smoothly. `SurfaceModeController` avoids it entirely by choosing a fixed body-fixed origin and
placing its ground mesh **unparented** at `SimToUnity(-OriginBodyFixed)` — a second instance of the
`09` §1.1 projection contract at `Factor = 1`, rather than a child of a giant sphere. If a close-up
view shimmers once things start moving, this is the structural fix, not a tuning problem.

---

## 5. Diagnostic recipe

Camera-position bugs are close to undebuggable by reading source: direction, orientation and origin
can each be individually correct while a single scale error puts the camera 1,200 km away. Every
such bug in this project has been closed by measurement, and the ones that took longest were the
ones where measurement was postponed.

Log the whole chain at once, with a greppable prefix, and read it from Unity's log
(`%LOCALAPPDATA%\Unity\Editor\Editor.log` on Windows):

1. `WorldScale.Factor`, current mode
2. the pad/site body id, its body-fixed position, its current inertial position, the body radius
   **as the placement code resolves it** (this is what catches I3)
3. all three candidate origins: `solarCam.CameraOriginInertial`,
   `DisplayScale.InterpolatedOrigin`, `LastFrame.CameraOriginInertial` (catches I2)
4. the body mesh transform's world position and `lossyScale`
5. the placed object's parent, `localPosition`, world position, `up`, `forward`
6. `Camera.main`'s position, forward, up, near and far clip
7. **the derived distances** — `|camera − object|` and `|camera − bodyCentre|`

Item 7 is the one that identifies the fault fastest. Compare `|camera − bodyCentre|` against the
body's display radius: if the ratio is not ≈1 plus your intended altitude, the placement is wrong
and nothing about the camera's own maths is worth examining yet.

---

## 6. Failure log

Five distinct defects in one code path (plan 022a hub camera), all found in a single session, all
producing "the camera is in the wrong place" with an empty console.

| # | Symptom | Cause | Invariant |
|---|---|---|---|
| 1 | Rendering from inside the Sun | hub branch of `UpdateOrigin` returned without assigning `CameraOriginInertial`; default `Vec3.Zero` is the Sun | I1, §1.1 |
| 2 | Camera aimed ~600 km into space | look-at target fed raw body-fixed metres — no `Factor`, no axis swap | §1 |
| 3 | Hub camera never configured at all | setup guarded on `WorldState.CurrentMode`, which `Start` had already set | I6 |
| 4 | Camera up stuck at world +Y | `PlaceKscAnchor` ran in `Start`, before any body mesh existed, and returned early before the rotation code | I5 |
| 5 | Ground 600 km from the origin, black screen | `InitInterpolation` pinned `InterpolatedOrigin` to the body **centre**, discarding the pad origin | I2 |
| 6 | Camera 1,200 km up, everything beyond far clip | `Bodies[PadBodyId]` indexed a **list** by body id → radius 200 km instead of 600 km → placement at 3× radius | I3 |

The pattern worth internalising: defects 1–5 were each real and each fixed, yet the screen stayed
black, because they were stacked in one path and defect 6 was a silent 3× scale error hiding behind
correct direction, correct orientation and correct origin. **Measure before the second fix**, not
after the fifth.

---

## 7. Body-fixed display frame (plan 041)

When `EffectiveViewMode` resolves to `Surface` or `Rover`, all position projection through
`DisplayScale` uses a **body-fixed display frame** instead of inertial. This is what stops the
ground from shimmering under a landed craft at `Factor == 1`.

### How it works

Every `(simOffset)` that passes through `DisplayScale` gets pre-rotated by `RotateBodyFixed(offset, θ)`
— which applies R_z(−θ), the inverse of the focused body's rotation — **before** the float-scale
cast. The result: display space co-rotates with the planet, so a surface-pinned position projects to
a constant `−P × Factor` whose float32 value never changes over time. Static quantization (≈6 cm
at magnitude 600 000) is invisible; time-varying quantization is not.

### Gate

Rotations are gated on `_host.Session.EffectiveViewMode`:

| Mode | Frame used | Visible entities |
|---|---|---|
| Surface / Rover | Body-fixed (R_z(−θ)) | Craft, ground mesh, runway, KSC site |
| Orbit / Docking / Auto→Orbit | Inertial (no rotation, θ = NaN) | Bodies, orbit lines, Pe/Ap, nodes |
| Map | Inertial | Same as orbit + all moons |

Transition between modes has hysteresis boundary (consistent with LOD/space-line gating); no
visible snap while climbing out.

### Call sites using θ-overload

All pass `NaN` when inactive (inertial fallback is unchanged):

- `DisplayScale.GetBodyDisplayPosition(id, world, origin, cache, thetaRadians)`
- `DisplayScale.GetVesselDisplayPosition(index, world, origin, cache, thetaRadians)`
- `DisplayScale.SimToDisplay(Vec3 offset, thetaRadians)`
- `DisplayScale.SimToDisplay(Vector3 offset, thetaRadians)`

Where θ comes from: `BodyRecord.RotationAngleAt(frame.UniversalTime)` in double precision.

### θ precision requirement

**Must be double.** If stored as `float`, at UT ≈ 1e6 s the ULP is ~2e-5 rad ≈ **12 m of arc**
at 600 km radius — worse than the original 6 cm jitter. Plan 041 widens `RenderBodySnapshot.RotationAngle`
from `float` to `double` and removes the `(float)` cast in `SimPresentationAdapter.Capture`.

### Spin coordination

In surface mode, `BodyRenderer.UpdateBody` zeroes `Spin.localEulerAngles.y` so the mesh doesn't
fight the display frame. Scale carrier and parent hierarchy remain intact — only Y rotation is zeroed.

The KSC anchor rotation (`DemoFreePlayHost.RefreshKscAnchorPlacement`) no longer reads from
`_kscAnchorBodySpin.rotation`; it derives its quaternion directly from the sim's double θ.

### Known non-changes (by design)

- **OrbitLineRenderer**: orbits are suppressed in surface/rover mode by the LOD tier gate, so
  the SimToDisplay calls inside it don't execute during surface view. They still use the inertial
  path — correct for map/orbit mode. When transitioning through the space line into orbital view,
  bodies switch from body-fixed back to inertial simultaneously.
- **ManoeuvreNodeInteraction**: screen-space picking uses the same SimToDisplay path as the ghost
  line it picks against. Consistency is maintained because both live in the same rendering regime.

### Diagnosis: KSC site drifting (sink-into-ground bug)

After initial implementation of the body-fixed frame, the KSC anchor was observed slowly sinking
into the ground (~2.9 m/frame). This was not quantization jitter — it was systematic drift caused
by a **frame mismatch**: the KSC position projection used the inertial path (`SimToDisplay(..., NaN)`)
while all nearby objects (bodies, vessels) used the body-fixed projection.

**Mathematical proof.** The display positions of two points A and B relative to each other are
`display(A) − display(B)`. If A is body-fixed but B is inertial, this difference rotates with
the planet at `≈ ω × R ≈ 175 m/s × Factor`, causing visible drift. Only when *both* use the same
frame does the difference become constant:

```
// Both body-fixed:
((−ToInertial(P_body, θ)) × F) − ((−ToInertial(P_ksc, θ)) × F)
= −(P_body − P_ksc)_bodyFixed × F = CONSTANT
```

The fix: route `RefreshKscAnchorPlacement`'s `SimToDisplay` call through the body-fixed frame
in surface/rover mode (non-NaN theta), matching every other near-surface object.

**Lesson:** when introducing a display-frame transformation, *every* caller on the relevant side
of the camera must participate. Leaving one outlier on the old frame causes it to decouple from
everything else by exactly the frame rotation rate.

### Rotation convention detail

`BodyFixedFrame.ToInertial(bodyFixed, θ)` applies R_z(+θ): converts from body-fixed to inertial.
The spin is **prograde** (anticlockwise seen from +Z/north), matching the real planet's rotation
direction (plan 059).
```
X' = X·cos(θ) − Y·sin(θ),    Y' = X·sin(θ) + Y·cos(θ)    [R_z(+θ)]
```
`DisplayScale.RotateBodyFixed(v, θ)` applies R_z(−θ): the inverse — converts display-space vectors
back to body-fixed so they stay constant when pinned to rotating surface.
```
X' = X·cos(θ) + Y·sin(θ),    Y' = −X·sin(θ) + Y·cos(θ)     [R_z(−θ)]
```
These are verified inverses: `FromInertial(vec, θ) == ToInertial(vec, −θ)`. Confirmed by unit tests showing round-trip within 0.01 m at large UT. **Sign trap:** R_z(+θ) and R_z(−θ) differ only in the sign of every `s` term. An implementation that accidentally uses the same sign for both causes objects to rotate opposite to the planet's spin (KSC rotating west while ground rotates east, landed vessel sinking into runway). Always verify against `BodyFixedFrame.FromInertial`.

**Navball handedness** (plan 059): `NavReference` builds `right = Forward × Up` (east = north × up),
so heading 90° is geographic east. The triad (right, up, forward) is left-handed:
`Cross(right, up) = −forward`. This is the same convention as the reference instrument.

**Correction, 2026-09-28:** the previous version of this section stated `ToInertial` was R_z(−θ)
(retrograde spin). The old code actually implemented R_z(−θ) as documented, but the navball's
`right = Up × Forward` produced geographic *west* as heading 90° — the world was a mirror image
of the real one. Plan 059 flipped `ToInertial` to R_z(+θ) (prograde), `SurfaceVelocity` to
ω = +2π/T ẑ, `RotateBodyFixed` to match the new inverse, and the navball triad to
`right = Forward × Up` (east). `CarryAttitude`'s co-rotation quaternion was flipped from −dθ to +dθ.
