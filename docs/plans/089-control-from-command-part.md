# 089-control-from-command-part.md — Planes thrust along their nose and steer like planes

**Status:** DONE (2026-10-09). Thrust comes from the engines' own axes; pitch/yaw/roll, SAS holds and the navball use a
control frame from the command part. Also fixed on the way: the live runway spawn flipped planes onto their backs.
Deferred: jet engines starve in seconds because intake air is not produced (known-bugs; plan 091).
**Branch:** `089-control-from-command-part`
**Fixes:** known-bugs "SPH planes thrust along their roof, not their nose".

## Goal

A plane built in the SPH can take off. At full throttle it accelerates down the runway instead of lifting
off vertically. Pitch, yaw and roll keys turn it about its own pitch, yaw and roll axes. The navball shows its
nose: level on the runway, heading down the strip. Rockets fly exactly as before.

## Problem

**Measured (plan 088 review, 2026-10-09):** `Aeris 4A` on the runway at full throttle rose 28 m in 4.5 s at 12 m/s
ground speed and crashed at 40.2 m/s.

**Cause.** Every flight path takes "forward" to be vessel **body +Z**:

- Thrust. `DemoFreePlaySession` passes `thrustDirectionOverride: att.Orientation.Rotate(UnitZ)` on the dynamics
  path and `_controls.Forward` (also body +Z) on the kinematic path. `PoweredPhysics.Step`/`StepWithAttitude` default to
  the same axis, and the gimbal deflection is applied about body +X (pitch) and body +Y (yaw).
- Control. `FlightControls.ControlTorque` reads the pilot's pitch/yaw/roll as body X/Y/Z, and the gimbal capacity
  formulas assume thrust along body Z.
- SAS directional holds (`StabilityHold.TryResolve`) point body +Z at prograde/target/node.
- The navball and HUD (`DemoFreePlaySession` ~1587-1615, `NavReference.Compute`) read body +Z as the nose and body +Y
  as the top.

Body +Z is assembly +Y (`CraftAssembly.AssemblyToBodyBasis`). That is a VAB rocket's stack axis, but an SPH plane's
**roof**. In the SPH the parts are rotated so that a cockpit's or an engine's own +Y points along assembly +Z.
Measured in 088: `Aeris 4A`'s nose is body −Y and its roof is body +Z.

So the plane pushes along its roof. On the keys, pitch happens to be right (both share body X), but yaw and roll are
swapped, and the navball shows the plane pointing straight up.

## Solution

Two separate ideas, because they are separate in the physics:

### 1. Thrust comes from the engines (milestone 1)

An engine pushes along its own part +Y, whatever the vessel's control frame is. Measured with the part pose: the
body-frame axis of a part is `(AssemblyToBodyBasis * LocalPose.Rotation).Rotate(UnitY)` (doc 23 §1.1, rule 2). For a
VAB engine with identity rotation that is exactly body +Z, so every rocket keeps its thrust direction bit for bit.

- Add a pure helper (e.g. on `ActiveEngines`) that returns the vessel's **thrust axis in the body frame**: the
  normalised, thrust-weighted sum of the active, live engines' axes (the same activated/limited thrust each engine
  contributes to `BuildThruster`). Return body +Z when there are no engines or the sum is degenerate (|sum| tiny,
  e.g. two engines pointing at each other).
- `DemoFreePlaySession` computes it whenever it builds the thruster/thruster groups (the vessel's part list or
  activated set changes), caches it, and passes `attitude.Rotate(thrustAxisBody)` as the thrust direction on both the
  dynamics and the kinematic path.
- Gimbal deflection: today pitch rotates about body +X and yaw about body +Y. Generalise to "rotate about the two axes
  perpendicular to the thrust axis": take them from the control frame (below) so a plane's gimbal pitch is about its
  wing axis and yaw about its roof. Until milestone 2 lands, the control frame is identity, which equals today.
- Decision: one combined thrust axis per vessel, not per-engine force application. Off-axis engines (angled radial
  engines) are averaged. Per-engine torque from thrust offset is out of scope (it is not modelled today either).

### 2. A control frame from the command part (milestone 2)

KSP-style "control from here". Each vessel has a **control part**: the first part in part order (root first) whose
definition has a `ModuleCommand`; else the root part. Its forward in the body frame is
`(AssemblyToBodyBasis * q).Rotate(UnitY)`.

The **control frame** is the rotation `K` (body-frame quaternion) that is the **shortest arc from body +Z to that
forward**. If forward is antiparallel to +Z, use 180° about body +X. For every VAB rocket with an upright pod, `K` is
identity (a pod turned about its own stack axis has the same forward, and the shortest arc ignores the twist), so
rockets are unchanged. For an SPH cockpit `K` is +90° about body X: control +Z (nose) → body −Y, control +Y (top) →
body +Z (roof).

`ControlAttitude = attitude · K`. Everything that means "where the pilot is pointing" uses it:

- **Pilot input and the control law.** `FlightControls.ControlTorque` (and the translation path) run in the control
  frame: pass an `AttitudeState` with orientation `attitude · K` and angular velocity `K⁻¹ · ω`, gimbal mount lever
  arms and RCS thruster positions/directions rotated by `K⁻¹`, and `holdAttitude · K`. Rotate the outputs back to the
  body frame with `K` (torque and its components, residual translation force). Do this as one wrapper at the call
  sites (`FlightSession` ~706 and ~759, `DemoFreePlaySession` ~3014) rather than inside `ControlTorque`, so the
  control law itself does not change. Gimbal deflection angles come out in the control frame and are applied about
  control X/Y in `PoweredPhysics` (via `K`).
- **SAS directional holds.** `StabilityHold.TryResolve` receives the control orientation and returns a control-frame
  target `T`; the body-frame hold is `T · K⁻¹`. `MaintainHoldAttitude`'s hold-current bookkeeping stays in the body
  frame (a quaternion hold does not depend on which axis is "forward"), but it must be converted once at the
  `ControlTorque` wrapper, not twice.
- **Navball and HUD.** The navball snapshot (`VesselForwardInFrame`, `VesselUpInFrame`, heading/pitch/roll) and
  `NavReference.Compute`'s vessel forward use `ControlAttitude`. The vessel's **rendering** (`SimPresentationAdapter`
  forward/up for the vessel root) must **not** change: it draws the body frame.
- **Kinematic fallback.** `FlightControls.Forward/Up/Right` stay body axes (they are used for thrust and rendering);
  where they mean "pilot's forward" (search their callers), use the control attitude instead.

`K` is recomputed when the vessel's part list changes (staging, docking, undocking, EVA boarding) and is per vessel,
so switching control to another vessel picks up that vessel's `K`. Expose it on the session (`ControlFrame` or
similar) for the harness. Debris have no control and need none.

**Not in scope:** a "control from here" action to choose another part (future item); per-engine torque from thrust
offsets; fixing the body-frame X mirror (doc 23 §1.2).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Craft/ActiveEngines.cs` | Modify | Thrust axis in the body frame from the active engines |
| `sim/Craft/ControlFrame.cs` (new, or beside `CraftAssembly`) | New | Control part selection and `K` |
| `sim/Physics/PoweredPhysics.cs` | Modify | Gimbal deflection about the control frame's X/Y, not fixed body X/Y |
| `sim/Physics/FlightSession.cs` | Modify | Control-frame wrapper around `ControlTorque`/`TranslationForce`; carry `K` |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Cache thrust axis and `K` per vessel; thrust direction; holds; navball/HUD; `ControlTorque` call ~3014 |
| `sim/Presentation/NavReference.cs` | Modify only if its vessel forward is taken from body +Z internally | Navball forward from the control attitude |
| `tests/Periapsis.Sim.Tests/ControlFrame089Tests.cs` | New | Below |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `FlightAxesReport`, `TakeoffReport` |
| `docs/09-simulation-core.md` or `docs/23-axes-and-handedness.md` | Modify | Add the control frame to the frame table (doc 23 §1) |

## Implementation Order (one commit each)

1. **Thrust axis.** Helper + unit tests; wire into both session paths; gimbal deflection generalised (identity
   control frame). `dotnet test`.
2. **Control frame.** `K`, control-frame wrapper for the control law and translation, SAS holds, navball/HUD; tests.
   `dotnet test`.
3. **Harness and live checks.** `FlightAxesReport` (thrust axis body/world, control forward/up world, `K`, navball
   heading/pitch/roll), `TakeoffReport(seconds, throttle, pitchInputAfterSpeed)` (steps the sim, samples ground speed,
   height above runway, pitch, crashed). Sync plugins, live checks, docs.

## Verification

Unit tests (independent truths, not recomputed expressions):

- A VAB stack (pod + tank + engine, identity rotations): thrust axis = body +Z exactly; `K` = identity.
- An SPH-like craft (cockpit and engine rotated +90° about assembly X so their +Y is assembly +Z): thrust axis =
  body −Y; `K` maps body +Z to body −Y and body +Y to body +Z.
- A pod turned 90° about its own stack axis: `K` = identity (twist ignored).
- No command part: the root decides.
- Two opposed engines: falls back to body +Z (no NaN).
- Session, SPH-like craft spawned on the runway (088 path) with `physicsConfig`, full throttle, a few seconds: the
  velocity gained is along the nose (horizontal), and the height above the surface does not grow while on the
  ground. The same rocket fixture as before still climbs along body +Z with unchanged numbers.
- Session, SPH-like craft: a pure yaw input (`YawRate`) turns the nose about the roof axis (heading changes, roll
  stays ~0); a pure roll input turns it about the nose. The same for a rocket stays as today.
- SAS prograde hold on the SPH-like craft points the **nose** (body −Y) at prograde, not the roof.
- Navball snapshot on the runway plane: pitch ≈ 0°, heading ≈ strip heading; on the pad rocket: pitch ≈ 90° (as
  today).

Live (Unity, MCP; one craft per play session):

| Check | Before | Expected after |
|---|---|---|
| `Aeris 4A`, runway, stage, full throttle, 10 s (`TakeoffReport`) | rises 28 m, 12 m/s | stays on the gear, ground speed grows steadily, no crash |
| Same, pitch-up input once above ~50 m/s | — | lifts off and climbs, pitch positive |
| `FlightAxesReport` on the runway plane | navball pitch ~90° | pitch ~0°, heading = strip heading ±5° |
| Yaw then roll input on the plane, airborne | yaw rolls it | yaw changes heading; roll changes roll |
| `Kerbal X` on the pad (regression) | thrust along nose, navball pitch 90° | identical; `K` identity |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| A missed "body +Z means forward" reader keeps the old frame | Medium | Grep `Rotate(Vec3.UnitZ)` / `Forward` callers; the live yaw/roll/navball checks catch the visible ones |
| Gimbal sign error in the control frame | High | Test: on the SPH-like craft, pitch input with gimbal only produces pitch torque of the commanded sign |
| Converting the hold twice (body→control) | Medium | One wrapper converts; a test with SAS hold-current on the plane must hold still |
| A rocket whose root probe is mounted upside down gets reversed controls | Low | Matches the original game's behaviour; thrust is unaffected because it comes from the engines |
| Saved flights resume with the same attitude and a new `K` | Low | `K` is derived, not saved |

## Future Enhancements

1. A "control from here" part action (choose the control part).
2. Per-engine force application, so an off-axis engine also produces torque.
3. Reaction-wheel authority per control axis from the wheel part's own orientation.

## Outcome

**Tests:** Sim 1686/1686 (24 new in `ControlFrame089Tests`), Data 692/692. No existing test changed.

**Live (Unity, MCP), one craft per play session:**

| Check | Before | After |
|---|---|---|
| `Aeris 4A`, runway, normal live launch, 25 s | upside down (tilt 171-180°, 0/3 gear) | level, tilt 0.71°, 3/3 gear on `col_End09_Mesh` |
| `FlightAxesReport` on the runway plane | navball pitch ~90° | heading 90.0°, pitch 0.4°, roll 0.0°; `K` maps control +Z → body −Y |
| Stage, full throttle (`TakeoffReport`) | rose 28 m (088 review) | 13 m/s² along the strip, heading 90.0°, height constant at 1.60 m, 3/3 gear |
| Airborne axis response (`AxisResponseReport`, orbit, SAS off) | yaw rolled the plane | yaw → control (0, 0.517, 0) rad/s about the roof; roll → about the nose; pitch → about the wing |
| `Kerbal X` on the pad (regression) | — | `K` identity, thrust axis body +Z, navball pitch 90.0°, 11.45 m above the deck (unchanged) |
| `Prospector Rover`, `Drive(1, 0, false, 6)` (088: 45.8 m) | — | 45.3 m straight, max tilt 0.43°, 4/4 wheels; navball now level (pitch −0.1°) |
| Rover dropped 10 m onto the VAB roof (facility probe frame) | — | rests on the roof, 0.24 m clear, nothing broken |

**Not checked live: a full takeoff.** The Aeris 4A's jets stop after 3.5 s at 44.6 m/s with `IntakeAir` 0/4: nothing
produces intake air, so the engines burn the few units stored in the intakes and starve. Unlimited propellant does
not refill them. This is a missing feature, not part of this plan (known-bugs; plan 091).

**Found and fixed during the review (both pre-existing on `main`):**

1. **Planes flipped onto their backs in the live loop.** Measured on `main` too: level at spawn, tilt 179° 16 s later.
   Synchronous stepping (`SettleReport`, as 088 measured) never showed it. The host stepped the sim from the first frame
   after the scene load, while `SpaceCenterController` builds the facility colliders over several long frames. The plane
   dropped onto the bare terrain, then found itself 0.31 m inside the runway slab when its collider appeared, and the
   push-out threw it over. Shown by freezing time across the load (`Time.timeScale = 0`): from the same spawn, live
   frames then kept it level. Fix: `DemoFreePlayHost` holds a site launch (no `Session.Step`) until
   `FacilityCollisionReady`, capped at 20 s.
2. **The facility probe swept collision spheres in the wrong frame** (known-bugs, 2026-10-04).
   `VesselCollisionProbe` rotated `CollisionSphere.CentreBodyMetres`, which is assembly frame, straight by the
   attitude. For a plane that put the fuselage (assembly Z) vertical. It now converts with
   `CraftAssembly.AssemblyToBodyPosition` first, as every sim reader does. Fixing this alone did not stop the flip;
   item 1 did.
