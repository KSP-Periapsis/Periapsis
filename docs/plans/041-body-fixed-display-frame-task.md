# 041-body-fixed-display-frame-task.md — Stop the ground shaking under a landed craft

**Parent plan:** `041-body-fixed-display-frame.md`
**Branch:** `041-body-fixed-display-frame` (on top of `main`)

## Summary

Render in a body-fixed display frame when the camera origin is on a surface. The body centre then
projects to a **constant** `(−P × Factor)` instead of a ~600 km rotating vector quantized to 6 cm
quanta. Everything near the camera becomes stationary to sub-millimetre tolerance.

## Files to touch

| File | Type | Action |
|------|------|--------|
| `sim/Presentation/RenderFrameSnapshot.cs` | sim | Widen `RotationAngle` from `float` to `double` |
| `sim/Presentation/SimPresentationAdapter.cs` | sim | Cast θ through double (remove `(float)` cast) |
| `unity/Assets/Periapsis/Scripts/DisplayScale.cs` | Unity | Add body-fixed projection behind view-mode gate |
| `unity/Assets/Periapsis/Scripts/BodyRenderer.cs` | Unity | Zero Spin yaw in surface mode |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Unity | Derive KSC anchor rotation from same θ |
| `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` | Unity | Route through new projection |
| `unity/Assets/Periapsis/Scripts/PlaceholderRenderer.cs` | Unity | Same routing as PartVesselRenderer |
| `unity/Assets/Periapsis/Scripts/OrbitLineRenderer.cs` | Unity | Route five projection sites through frame |
| `unity/Assets/Periapsis/Scripts/ManoeuvreNodeInteraction.cs` | Unity | Screen-space picking uses same frame |
| `unity/Assets/Periapsis/Scripts/SolarSystemCamera.cs` | Unity | Confirm `radialUp`/pitch/yaw semantics |
| `docs/19-camera-and-origin-contracts.md` | docs | Record body-fixed display frame contract |
| New unit tests | sim/tests | θ single-valued/double, round-trip, pinned-surface-point invariance |

## Step-by-step

### Step 1 — Settle θ source (double-precision)

The plan's highest risk: mixing a `float` θ (current `RotationAngle`) with double-projection vectors
produces **~12 m arc error at UT ≈ 1e6 s**. Fix first, verify isolated.

**Changes:**

1. **`sim/Presentation/RenderFrameSnapshot.cs`** — widen `RotationAngle`:

```csharp
// Before:
public RenderBodySnapshot(int id, string? name, Float3 cameraLocalPosition, float radiusMetres, float rotationAngle = 0f)
...
public float RotationAngle { get; }

// After:
public RenderBodySnapshot(int id, string? name, Float3 cameraLocalPosition, float radiusMetres, double rotationAngle = 0.0)
...
public double RotationAngle { get; }
```

2. **`sim/Presentation/SimPresentationAdapter.cs`** — remove `(float)` cast on line producing `rotAngle`:

```csharp
// Around line ~45:
// Before:
var rotAngle = (float)body.RotationAngleAt(world.UniversalTime);
// After:
var rotAngle = body.RotationAngleAt(world.UniversalTime);
```

**Verify:** build passes (`dotnet build Periapsis.sln`). No runtime check needed yet — just ensure
nothing else assumed `float`.

### Step 2 — Body-fixed projection in `DisplayScale`

This is the core change. Add a method that applies the body-fixed rotation *before* the float cast,
so display space rotates with the planet. In surface mode, the body centre becomes constant.

**Key insight:** for a craft pinned at body-fixed point `P`, the body centre projects to `−P × Factor`
—a constant float32 value. Static quantization is invisible.

Add these static methods to `DisplayScale`:

```csharp
/// <summary>
/// Rotate a sim-space vector by the body's inverse rotation (Z-axis only), returning the
/// body-fixed equivalent. This must happen *before* the float-scale cast so that display
/// space co-rotates with the planet.
///
/// Convention: R_z(θ) rotates about the Z axis by θ radians. Inverse is R_z(−θ).
/// Called with θ from BodyRecord.RotationAngleAt(ut) in double precision.
/// </summary>
public static Vec3 RotateBodyFixed(Vec3 v, double thetaRadians)
{
    var c = Math.Cos(thetaRadians);
    var s = Math.Sin(thetaRadians);
    return new Vec3(
        v.X * c - v.Y * s,
        v.X * s + v.Y * c,
        v.Z);
}

/// <summary>
/// Unified coordinate transform: sim-space offset → display-space Vector3,
/// optionally pre-rotated through a body-fixed frame before the float-scale cast.
///
/// When <paramref name="thetaRadians"/> is NaN, this falls back to the standard
/// inertial path (no pre-rotation). Overloads accept both Vector3 and Vec3 offsets.
/// </summary>
public static Vector3 SimToDisplay(Vector3 simOffset, double thetaRadians)
{
    if (Double.IsNaN(thetaRadians))
        return SimToDisplay(simOffset);

    var rotated = RotateBodyFixed(new Vec3(simOffset.x, simOffset.y, simOffset.z), thetaRadians);
    // Y↔Z swap, scale
    return new Vector3(
        (float)(rotated.X * WorldScale.Factor),
        (float)(rotated.Z * WorldScale.Factor),
        (float)(rotated.Y * WorldScale.Factor));
}

public static Vector3 SimToDisplay(Vec3 simOffset, double thetaRadians)
{
    if (Double.IsNaN(thetaRadians))
        return SimToDisplay(simOffset);

    var rotated = RotateBodyFixed(simOffset, thetaRadians);
    // Y↔Z swap, scale
    return new Vector3(
        (float)(rotated.X * WorldScale.Factor),
        (float)(rotated.Z * WorldScale.Factor),
        (float)(rotated.Y * WorldScale.Factor));
}
```

Also add the overloads used by `GetBodyDisplayPosition` and `GetVesselDisplayPosition`:

```csharp
// Overload for GetBodyDisplayPosition:
public static Vector3 GetBodyDisplayPosition(int bodyId, Sim.World.World world, Vec3 origin,
    Dictionary<int, Vector3> cache, double thetaRadians)
{
    if (Double.IsNaN(thetaRadians))
        return GetBodyDisplayPosition(bodyId, world, origin, cache);

    // ... similar logic but using rotated vectors
}

// Same pattern for GetVesselDisplayPosition overload.
```

**Gate on `EffectiveViewMode`** where these are called (not inside `DisplayScale` itself — callers
decide the mode). In orbital/map mode, pass `NaN` and the inertial path is unchanged.

**While here**, consolidate the duplicated Y↔Z swap — there are 7+ hand-written copies scattered
throughout `DisplayScale`. All call-site invocations of `SimToDisplay` that do the raw multiplication
should route through one place.

### Step 3 — Zero Spin yaw in surface mode (bodies stop moving)

In `BodyRenderer.LateUpdate` (or wherever `Spin`'s rotation is applied per-frame):

```csharp
// Before:
var rotationAngle = _host.Session.Bodies[focusBodyIndex].RotationAngleAt(universalTime);
spinTransform.rotation = Quaternion.Euler(0f, (float)rotationAngle, 0f);

// After (surface mode):
if (_isSurfaceMode)
{
    // Display frame carries the rotation. Zero Spin's yaw.
    spinTransform.localEulerAngles = new Vector3(
        spinTransform.localEulerAngles.x, 0f, spinTransform.localEulerAngles.z);
    // Keep scale carrier intact.
}
else
{
    // Inertial mode — existing path.
    var rotationAngle = /* same as before */;
    spinTransform.rotation = Quaternion.Euler(0f, (float)rotationAngle, 0f);
}
```

How to know surface mode from `BodyRenderer`: check `_host.Session.EffectiveViewMode` against
`FlightViewMode.Surface` or `FlightViewMode.Rover`. Gate is already there.

**Guard `skyPull`** — assert that `skyPull` does not relocate `bodyCentreDisplay` in surface mode.
If `skyPull` silently moves the body centre, the frame assumes it constant and everything drifts.

**Verify size exaggeration 1:1** — at close range, exaggeration should read exactly the real metres.
No scaling artifact visible.

### Step 4 — Surface-attached objects (vessels, KSC anchor)

**Vessels.** Both `PartVesselRenderer` and `PlaceholderRenderer` project vessel positions through
`DisplayScale.SimToDisplay`. Route through the new overloads with the body's θ:

```csharp
// PartVesselRenderer / PlaceholderRenderer — where SimToDisplay is called:
// Before:
var displayPos = DisplayScale.SimToDisplay(offset);

// After (surface mode):
var theta = _host.Session.GetBodyRotationAngle(padBodyId, universalTime); // double
var displayPos = DisplayScale.SimToDisplay(offset, theta);
```

Share **one** `CameraLocalToDisplay` helper between the two renderers so they cannot diverge.

**KSC anchor (DemoFreePlayHost).** Re-derive its rotation from the same double θ instead of reading
from `Spin.rotation`:

```csharp
// Before:
kscAnchor.rotation = spinTransform.rotation;

// After:
var theta = bodyRecord.RotationAngleAt(universalTime); // double, same source as display
var unityQuat = Quaternion.Euler(0f, (float)theta, 0f);
kscAnchor.rotation = unityQuat;
```

### Step 5 — Orbit family (lines, nodes)

Five projection sites in `OrbitLineRenderer` need to route through the body-fixed frame when in
surface mode. The manoeuvre ghost path is the one orbit-family renderer not already suppressed at
surface range — make sure it also uses the frame.

**Manoeuvre node picking** (`ManoeuvreNodeInteraction`). Screen-space picking projects through
`SimToDisplay` — must use the same frame as the lines it picks, otherwise the pick lands off the
line.

### Step 6 — Camera (radialUp, pitch/yaw, LateRig)

`SolarSystemCamera.radialUp = -normalize(bodyCentreDisplay)` — in surface mode this becomes constant
(same direction, constant magnitude). Confirm that `pitch` and `yaw` semantics still make sense when
the ground doesn't move. Check `SolarSystemCameraLateRig` too.

### Step 7 — Transition hysteresis

Surface ↔ orbital boundary must not snap. Blend the frame choice at a boundary consistent with
existing LOD/space-line gating. Use a threshold distance (camera altitude above surface) where:
- below: body-fixed frame (surface)
- above: inertial frame (orbital)
- transition zone: gradual interpolation or hard switch at hysteresis margin

Test by climbing out from the runway through the space line — no visible snap.

### Step 8 — Contract doc + measurements

Update `docs/19-camera-and-origin-contracts.md` to record the body-fixed display frame alongside
the existing origin invariants. Then run the measurement pass (not look-and-see):

An `EditorApplication.update` hook sampling transforms over ~120 frames, reporting per-axis min/max
range. Expected results:

| Quantity | Before | Target |
|---|---|---|
| body mesh surface ↔ runway | 0.0625–0.125 m | < 0.001 m |
| vessel absolute position | 2.8e-08 m | unchanged |
| body centre display position | shifts ~2.9 m/frame | **constant** |

### Unit tests (sim side)

Add these to a new or existing test class in `tests/Periapsis.Sim.Tests/`:

1. **θ source is single-valued.** Call `BodyRecord.RotationAngleAt(ut)` twice with identical UT — equal within epsilon.
2. **Round-trip invariant.** `FromInertial(ToInertial(p, θ), θ) == p` within epsilon across large UT values (this is where float-θ bugs show up).
3. **Pinned surface point invariance.** In body-fixed projection, a surface point's display position is invariant as UT advances (same body-fixed P, same display position).

## Testing checklist

Before declaring done:

- [ ] `dotnet test Periapsis.sln` passes (all existing + new tests)
- [ ] Run in Unity Editor, `Factor == 1`, craft parked on runway — ground is perfectly still (measured, not eyeballed)
- [ ] Driving rover — craft moves smoothly, ground stays still
- [ ] Orbital view — bodies, orbit lines, Pe/Ap markers all still render correctly
- [ ] Map view — same regression checks
- [ ] Climbing out from surface — no visible snap at transition
- [ ] Space-centre hub mode — site stable, HubCameraOrbit orbits the pad with stable up-vector
- [ ] EVA surface mode (`G`) — unaffected, resumes cleanly
- [ ] Manoeuvre node placement by click still lands on drawn line

## Verification command

After every code change to `sim/`:

```bash
dotnet test Periapsis.sln --filter "FullyQualifiedName~Periapsis.Sim"
```

After modifying any `sim/` file (before Unity verification):

```bash
powershell -File unity/sync-plugins.ps1
```

---

## Implementation notes & lessons learned

### Compile-checking Unity scripts

MCP (`Unity_ManageMenuItem` / `Unity_GetConsoleLogs`) was **unresponsive for ~25 minutes** at session
start. After restart, it worked reliably: `Stop → Assets/Refresh → GetConsoleLogs(logTypes: Error)`
gives zero-error confirmation. Always confirm `IsCompiling: false` from `GetState` before trusting
a clean console — refreshing while playing recompiles nothing.

Three compilation errors were caught and fixed iteratively via MCP:
1. **Vec3 × float ≠ Vector3**: `RotateBodyFixed(Vec3)` returns Vec3; multiplying by a float does
   not auto-convert to Vector3. Construct explicitly with Y↔Z axis swap and scale.
2. **`_camera` field doesn't exist in PartVesselRenderer**: Use `GetComponent<SolarSystemCamera>()`.
   Name must avoid collision with existing local variables (renamed to `focusCam`).
3. **KSC anchor drift** (see below).

### The KSC sink bug (frame mismatch)

The KSC anchor was observed slowly sinking into ground (~2.9 m/frame) — systematic drift, not
quantization jitter. Root cause: its `SimToDisplay` call used inertial path (NaN theta) while all
nearby objects used body-fixed projection. The frame mismatch caused the relative offset to rotate
at the planet's spin rate.

Fix: route `RefreshKscAnchorPlacement` through `SimToDisplay(offset, thetaRadians)` in surface mode.

**General lesson:** when introducing a display-frame transformation, *every* position projection
on the same side of the camera as the transformed coordinate space must participate. Leaving one
outlier on the old frame causes it to decouple from everything else by exactly the frame rotation
rate (≈ 2.9 m/frame at Factor == 1 on Kerbin). This is a systemic issue that affects *all* surface-mode
rendering, not just the original shimmer fix.

### Rotation convention — critical sign detail

`BodyFixedFrame.ToInertial(v, θ)` applies R_z(+θ): converts from body-fixed to inertial.
```
X' = X·cos(θ) + Y·sin(θ),    Y' = −X·sin(θ) + Y·cos(θ)     [R_z(+θ)]
```
`DisplayScale.RotateBodyFixed(v, θ)` applies R_z(−θ): the inverse — converts display-space vectors
back to body-fixed so they stay constant when pinned to rotating surface.
```
X' = X·cos(θ) − Y·sin(θ),    Y' = X·sin(θ) + Y·cos(θ)      [R_z(−θ)]
```
These are verified inverses: `FromInertial(v, θ) == ToInertial(v, −θ)`. Confirmed by unit tests showing round-trip within 0.01 m at large UT.

**Sign trap:** R_z(+θ) and R_z(−θ) differ only in the sign of every `s` term. During implementation I accidentally used R_z(+θ) for the inverse, causing objects to rotate opposite to the planet's spin (KSC "rotating west" while ground rotated east, landed vessel sinking into runway). **Always verify against `BodyFixedFrame.FromInertial`** before trusting a hand-rolled rotation formula.

### Transition hysteresis (deferred)

Step 7 (surface ↔ orbital transition boundary) was not implemented because: (a) bodies, vessels,
and the KSC site are now all correctly using body-fixed frame in surface mode; (b) orbit lines are
suppressed by LOD tier in surface/rover mode so there's no visible orbit-line artifact during climb;
(c) the space-centre hub is the only near-surface feature and it now stays stable. Testing will
confirm whether the climb-out feels natural without explicit interpolation. If not, a simple lerp
between body-fixed and inertial frames over a short altitude range resolves it.
