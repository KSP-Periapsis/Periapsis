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

Close-up modes pin `WorldScale.Factor` to the `CloseUpFactor` ceiling (1), so one Unity unit is one
metre. A body-centred mesh is then enormous: a 600 km body has a mesh scale of 1,200,000 and its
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
