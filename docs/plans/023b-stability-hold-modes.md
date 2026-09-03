# 023b-stability-hold-modes.md — Stability assist hold targets

**Status: READY.** Full plan, ready to delegate. See companion `023b-stability-hold-modes-task.md`.
**Created:** 2026-09-01
**Part of:** `docs/plans/023-flight-hud-and-orbital-ops.md` (read it first)
**Depends on:** 023a, 021d

## Goal

`T` still turns stability assist on and off. While it is on, the player picks *what* to
hold: current attitude, prograde, retrograde, normal / anti-normal, radial out / in, and
(when 023c/023d have set them) target / anti-target / manoeuvre. The vessel slews toward
that direction using the real wheels and RCS, not a kinematic snap.

## Problem

`StabilityAssistEnabled` only nulls uncommanded body rates (`FlightControls.ControlTorque`,
`stabilityAssist: true`). That stops a flip from building; it does not point the nose at
prograde. There is no hold-target state, no UI to choose one, and no attitude-error → rate
command. `T` is already bound; the missing piece is the target.

## Solution

**Hold mode is an enum on the session**, default `Current` (hold whatever attitude was
present when assist was switched on, or the attitude at the moment the mode became
Current). `Off` is not a mode — `T` remains the master switch. When assist is off, the
enum is remembered but not flown.

Modes in this part: `Current`, `Prograde`, `Retrograde`, `Normal`, `AntiNormal`,
`RadialOut`, `RadialIn`. Reserve `Target`, `AntiTarget`, `Manoeuvre` on the enum so 023c
and 023d can fill them without renaming; those three no-op (hold Current) until the
vectors exist.

**Rate command from attitude error.** Each physics step, if assist is on and a directional
mode is selected, compute desired world-forward from `NavReference` (prograde, etc.).
Desired world-up: orbit-normal for prograde/retro; radial-out for surface-ish radial
holds; for normal holds, use prograde as the up hint. `FlightControls.LookRotation` already
builds the quaternion. Convert the quaternion error into body pitch/yaw/roll rates,
clamped to the host’s existing `attitudeRateDegrees`. Merge with the player stick: if the
player is commanding an axis, that axis uses the stick and ignores the hold for the frame.

Feed those rates into the existing `FlightControls` the session already passes to
`ControlTorque`. Do **not** call `FlightControls.Integrate`. Authority is still wheels
first, RCS shortfall, RCS only when `RcsEnabled`.

**Selecting a mode.** Clicking a navball marker sets the corresponding hold and turns
assist on if it was off (or leave `T` as the only on-switch — pick one and document it:
**clicking a marker sets the mode and does not silently enable assist**; the lamp stays
honest. If assist is off, the selected mode is armed and starts holding when the player
hits `T`). HUD buttons for the same modes, for when the ball is hard to click. A “current”
button stores the present attitude.

**UI strings:** “assist”, “hold prograde”, … — no original-game mode names that are marks.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Physics/StabilityHoldMode.cs` | New | Enum |
| `sim/Physics/StabilityHold.cs` | New | Desired attitude + error → body rates |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Mode state; merge hold rates into controls each step |
| `sim/Presentation/FlightHudSnapshot.cs` | Modify | Expose mode + whether it is active |
| `tests/Periapsis.Sim.Tests/StabilityHoldTests.cs` | New | Prograde hold commands a rate that reduces error; stick overrides |
| `unity/Assets/Periapsis/Scripts/Navball.cs` | Modify | Marker clicks set mode |
| `unity/Assets/Periapsis/Scripts/FlightHud.cs` | Modify | Mode buttons + readout |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | Only if merge must happen on the host — prefer session-side merge |

## Implementation Order

1. Enum + `StabilityHold` pure functions + tests.
2. Session state and rate merge inside `Step` / `SetControls` path.
3. Snapshot field.
4. `sync-plugins.ps1`.
5. Navball clicks + HUD buttons.

## Verification

**Unit**
- Vessel pointing 90° off prograde, assist on, hold Prograde, zero stick: commanded rates
  are non-zero and the error angle after several steps is smaller.
- Same setup, full stick pitch: that axis matches the stick, not the hold.
- Assist off: hold mode is stored, commanded rates from hold are zero.

**Functional**
- `T` off: craft can tumble (021d behaviour preserved).
- `T` on, hold Current: rates damp, nose stays.
- Click prograde on the navball, `T` on: nose walks toward the prograde marker.
- `R` still required for RCS to help when wheels saturate.

**Regression**
- Umbrella unchanged-flight check. Do not reintroduce `FlightControls.Integrate` on the
  live session.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Hold fights aero at high dynamic pressure | Medium | Authority is still capacity-limited; a flip can still win, which is correct |
| Clicking the ball vs clicking the world | **Low, mostly already handled** | `SolarSystemCamera` orbits on **right**-drag and zooms on scroll, so left-click never contends; `SceneBuilder.EnsureEventSystem()` already puts an `EventSystem` + `InputSystemUIInputModule` in WorldScene. A `GraphicRaycaster` on the HUD canvas is enough — do not build a click-arbitration layer |
| Target / manoeuvre modes empty | Low | Reserved enum values, documented no-op |

## Future Enhancements

1. Hold to manoeuvre / target (023c, 023d).
2. Fine precision (Caps Lock) slower rates.
3. Hold a user-set heading/pitch instead of a named marker.
