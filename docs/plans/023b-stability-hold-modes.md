# 023b-stability-hold-modes.md — Stability assist hold targets

**Status: NEEDS REVISION** (was READY). Several of its premises have changed since it was written — see
"Corrections, 2026-09-03" below. Do not delegate it as written.
**Created:** 2026-09-01
**Part of:** `docs/plans/023-flight-hud-and-orbital-ops.md` (read it first)
**Depends on:** 023a, 021d, **and 026 (`docs/plans/026-control-authority-saturation.md`)**

## Corrections, 2026-09-03

**1. The hold-current mode and the whole error-to-rate cascade already exist.** They landed early,
inside 024's branch, because `T` was unusable without them: `FlightControls.ControlTorque` now takes
a `holdAttitude` and runs the angle-outer / rate-inner cascade this plan proposed to build in a new
`StabilityHold.cs`. See `docs/09-simulation-core.md` §1.4.5. **023b's remaining job is therefore to
supply a *different* hold attitude per mode, not to build the loop.** The `sim/Physics/StabilityHold.cs`
row below is reduced to a desired-attitude function; there is no rate conversion left to write.

**2. This plan must not land before 026.** The controller's gains cap angular acceleration at a
fixed 0.125 rad/s² regardless of the craft's actual torque, so every hold mode built on top of them
would feel equally feeble and the mode selector would take the blame for a defect that is not in it.
026 measures and fixes that.

**3. The mode selector is a button panel, not keys or navball clicks.** Player correction, from
comparing against the original: the modes live on a column of buttons to the *left of the navball* —
stability assist, prograde/retrograde, normal/radial, target, manoeuvre — and `T` remains nothing
but the SAS on/off master switch. The plan text below proposes navball-marker clicks plus HUD
buttons and weighs a click-arbitration risk; **the marker-click route is dropped** and its risk row
with it. Nothing in this plan takes a key binding, so the 023 census is unaffected.

**4. Everything except stability assist is deferred.** Prograde/retrograde, normal/radial, target and
manoeuvre are explicitly "for later". Keep them as reserved enum values with the panel buttons
present-but-inert, exactly as this plan already does for target/manoeuvre.

**5. The navball's prograde marker is one flag away.** `Navball.showDirectionMarkers` was set false
on player request ("remove the dots") and all seven markers still build behind it. When the modes go
in, re-enable the marker set — the flag's own comment records that it is "a default, not a deletion",
for this.

**6. 023b depends on 026 because the present gains are feeble.** The outer hold loop and rate converter
presently cap angular acceleration at 0.125 rad/s² independent of the craft's actual torque
(`docs/09-simulation-core.md` §1.4.5, correction paragraph). Any hold mode built on top of those gains
would feel equally feeble, and the mode selector would take the blame for a defect that is not in it.
026 measures that defect and fixes the gains. The cascade this plan proposed to build — attitude error
to rate command — **already exists** and landed early inside 024's branch (`FlightControls.ControlTorque`
runs angle-outer / rate-inner whenever `holdAttitude` is set). 023b's job is therefore to supply a
*different* hold attitude per mode, not to build the loop.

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

**Selecting a mode.** *Superseded by correction 3 above: the selector is a button panel left of
the navball, and the marker-click route is dropped. The paragraph is kept because its ruling on
whether selecting a mode may silently enable assist still stands.*

Clicking a navball marker sets the corresponding hold and turns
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
| ~~Clicking the ball vs clicking the world~~ — dropped, see correction 3 | **Low, mostly already handled** | `SolarSystemCamera` orbits on **right**-drag and zooms on scroll, so left-click never contends; `SceneBuilder.EnsureEventSystem()` already puts an `EventSystem` + `InputSystemUIInputModule` in WorldScene. A `GraphicRaycaster` on the HUD canvas is enough — do not build a click-arbitration layer |
| Target / manoeuvre modes empty | Low | Reserved enum values, documented no-op |

## Future Enhancements

1. Hold to manoeuvre / target (023c, 023d).
2. Fine precision (Caps Lock) slower rates.
3. Hold a user-set heading/pitch instead of a named marker.
