# 023b-stability-hold-modes.md — Stability assist hold targets

**Status: READY** (was NEEDS REVISION, was READY).
**Created:** 2026-09-01. **Revised:** 2026-09-03.
**Part of:** `docs/plans/023-flight-hud-and-orbital-ops.md` (read it first)
**Depends on:** 023a, 021d, 026 — all three implemented; 026 landed as `8aedb77`, so the
control-authority defect that blocked this part is fixed and measured.
**Blocked by:** `docs/plans/023f-navball-orientation-and-markers.md` — the navball's orientation and
its markers are broken, and this plan's acceptance depends on both being right. 023f first.

## Revision history

The plan was written on 2026-09-01 against a codebase that has since changed under it three times.
What each earlier premise said, and why it no longer holds, kept in place per
`how-to-implement-a-plan.md` rather than silently patched:

**1. "Build an error-to-rate cascade in a new `StabilityHold.cs`." — Superseded; the cascade
already exists.** It landed early inside 024's branch, because `T` was unusable without it.
`FlightControls.ControlTorque` takes a `holdAttitude` and runs the angle-outer / rate-inner cascade
this plan proposed to build (`docs/09-simulation-core.md` §1.4, the attitude-hold block). **This
part's remaining job is to supply a *different* hold attitude per mode, not to build a loop.** The
new `sim/Physics/StabilityHold.cs` is therefore a pure mode→quaternion resolver, not a controller.

**2. "Must not land before 026." — Satisfied.** The outer loop capped angular acceleration at a flat
0.125 rad/s² regardless of the craft's real torque, so every hold mode built on it would have felt
equally feeble and this plan's mode selector would have taken the blame for a defect elsewhere. 026
measured it, found a *third* constant the diagnosis had missed, and fixed all three.

**3. "Clicking a navball marker selects the hold." — Dropped.** Player correction from comparing
against the original: the selector is a column of **buttons left of the navball**, and `T` remains
nothing but the SAS master switch. The marker-click route is gone and its click-arbitration risk row
with it. No key or click binding is consumed, so the 023 key census is unaffected.

**4. "Everything except stability assist is deferred." — Reversed, 2026-09-03, on the player's
decision.** Taken literally that emptied this part: the only live mode would have been hold-current,
which `T` already does, so the deliverable would have been a button panel whose one working button
duplicated an existing key. It was also contradicted by the reason this part is interesting at all
(see "The seam this part stresses" below). The reversal is cheap because the vectors already exist:
`NavReference.Compute` returns `Prograde`, `Retrograde`, `Normal`, `AntiNormal`, `RadialOut` and
`RadialIn` as unit vectors every frame, and `FlightControls.LookRotation` already turns a
forward/up pair into a quaternion. **The six directional modes are live in this part.**
`Target` / `AntiTarget` / `Manoeuvre` stay reserved and inert — 023c and 023d have not supplied
those vectors yet.

**5. "The navball's prograde marker is one flag away, and the dots were clutter." — Wrong on both
counts; moved to 023f.** The player's account of what they had actually seen — the markers "were
flying far from the orb" — makes it a rendering defect, not a taste preference, and the flag is
nowhere near the whole of it. Reading a visual bug as clutter and hiding it behind a boolean is the
mistake worth leaving on the record here. Marker frame, marker geometry, the symbol set, the flag,
and a third fault found alongside them (the ball is viewed from the side, a plane's attitude, when a
rocket needs to look down onto the sky pole) are all 023f's, which now blocks this part.

## Goal

`T` still turns stability assist on and off. While it is on, the player picks *what* to hold from a
button column left of the navball: current attitude, prograde, retrograde, normal, anti-normal,
radial out, radial in. The vessel slews to that direction using the wheels, gimbal and RCS it
actually carries, and arrives with its nose on the matching navball marker.

**The two that carry the feature are hold-current and prograde.** Hold-current is what a craft flies
under all the way up; prograde is what follows the curve to orbit once the turn is started. The other
four are orbital tools — useful for setting up a burn, not for atmospheric flight — and the plan
spends its verification budget accordingly.

## Problem

**Observed.** Stability assist has exactly one behaviour: hold whatever attitude the craft had when
assist was engaged. To fly a gravity turn or set up a retrograde burn the player hand-flies onto the
direction and then trusts assist to keep it there — and any disturbance en route is corrected back
to a stale attitude, not to the direction they were aiming at.

**Root cause.** `DemoFreePlaySession.StepPowered` maintains a single `_holdAttitude` field
(`sim/Presentation/DemoFreePlaySession.cs`, the "Maintain what assist is holding" block). It is set
to the craft's *current* orientation while the player is steering and left alone otherwise, so it
can only ever mean "here". Nothing in the session can name a direction, nothing in
`FlightHudSnapshot` reports which direction is held, and there is no UI to choose one. The
controller seam that would consume such a direction — `ControlTorque`'s `holdAttitude` parameter —
has existed since 024 and is being handed a single, positional value.

**Why it matters.** This is the difference between assist as a stabiliser and assist as an
autopilot the player commands. It is also the last piece of 023a's navball that is decorative: the
markers show where prograde is, and the player still has to fly there by hand.

## Solution

### Mode is an enum on the session

`StabilityHoldMode` — `Current`, `Prograde`, `Retrograde`, `Normal`, `AntiNormal`, `RadialOut`,
`RadialIn`, plus reserved `Target`, `AntiTarget`, `Manoeuvre`. Default `Current`. `Off` is **not** a
mode: `T` stays the master switch, and while assist is off the mode is remembered but not flown.
Reserved modes behave exactly as `Current` until their vectors exist, so 023c/023d fill them in
without renaming anything.

### A pure resolver, not a controller

`sim/Physics/StabilityHold.cs` is one pure function: given a mode, a `NavReferenceFrame`, and
whether the orbital basis is defined, either produce the world-frame hold quaternion or decline.
It declines for `Current`, for the three reserved modes, and whenever the orbital basis is
undefined. The session then applies its existing hold-current bookkeeping in exactly the cases the
resolver declines, which keeps today's behaviour bit-identical on the default mode.

The quaternion comes from `FlightControls.LookRotation(forward, upHint)`, which already
orthonormalises, so the up hint need not be exactly perpendicular to the forward axis:

| Mode | Desired forward | Up hint | Why this hint |
|---|---|---|---|
| `Prograde` | `frame.Prograde` — **speed-frame, see below** | `frame.RadialOut` | Belly toward the body — the only hint with a meaning the player can see. Not exactly perpendicular on an eccentric orbit; `LookRotation` handles that |
| `Retrograde` | `frame.Retrograde` — speed-frame | `frame.RadialOut` | Same |
| `Normal` | `frame.Normal` | `frame.RadialOut` | Exactly perpendicular: normal is `r × v` normalised, so it is always orthogonal to radial |
| `AntiNormal` | `frame.AntiNormal` | `frame.RadialOut` | Same |
| `RadialOut` | `frame.RadialOut` | `frame.Normal` | Radial is the forward axis here, so the hint falls to the other exactly-orthogonal frame vector |
| `RadialIn` | `frame.RadialIn` | `frame.Normal` | Same |

Because the up hint is fully specified, these modes command **roll as well as pitch and yaw**. That
is intended — it is what the original does, and a hold that left roll free would not be a hold. It
is also the reason this part stresses the seam described below. The one case where roll must *not*
be commanded is a degenerate hint, covered two sections down.

### Prograde follows the speed frame — and so must the marker

**Corrected 2026-09-03, before implementation.** This section previously specified that the
resolver read `NavReferenceFrame` and nothing else, holding *orbital* prograde in every view mode,
and argued that agreeing with 023a's marker was worth more than matching the original's frame
semantics. That was wrong, and the player's stated use case is what shows it: **prograde hold is
for following the curve up to orbit.** During an ascent that is the only directional mode that
matters at all.

Right after liftoff the craft is moving at a few m/s while the body's surface carries it east at
roughly 175 m/s, so *inertial* velocity — and therefore `OrbitalBasis.Prograde` — points very
nearly east and horizontal. Holding it would pitch the rocket flat off the pad. Surface-relative
prograde points straight up at liftoff and tips over as the turn develops, which is the gravity
turn as flown. The two converge as orbital speed grows, so the error is worst exactly where the
mode is used.

So prograde and retrograde follow the **active speed frame**, as the original does:

| View (`V`) | Prograde is the direction of |
|---|---|
| Surface (and `Auto` resolved to Surface) | velocity relative to the rotating surface — body rotation subtracted |
| Orbit, Docking | inertial velocity relative to the body centre, as today |

**This is a correction to 023a's marker as much as to the hold, and both move together here.**
`NavReference.Compute` currently derives prograde from `OrbitalBasis` in *both* branches, so the
navball's prograde marker reads orbital even in Surface view — a divergence from the original that
nothing had yet had a reason to notice. Splitting the fix would guarantee the nose and the marker
disagreed, which is the one failure this plan's independent in-Editor check is built to catch.

Mechanically: `Compute` takes the body's rotation period as a new **optional** parameter and, in the
surface branch, subtracts `BodyFixedFrame.SurfaceVelocity` before taking the prograde direction —
the same call `BuildFlightHudSnapshot` already makes for the surface-speed readout. Optional so the
existing `NavReferenceTests` call sites keep compiling and keep asserting what they assert today
(no rotation period supplied → orbital prograde, unchanged).

Normal, anti-normal, radial out and radial in stay on the orbital basis in every view. They are
orbit-plane concepts, and the player's own framing — everything except stability assist and
prograde is "mostly for out of atmosphere in orbit" — is the reason not to invent surface-frame
analogues for them.

### Two degenerate cases, each declining for its own reason

**No orbital basis.** On the pad, on a purely radial trajectory, or at zero velocity, `OrbitalBasis`
is undefined and `NavReference.Compute` substitutes the surface frame's own axes for prograde and
normal — so `frame.Normal` there means "local up". Holding that would slew a parked craft, which
reads as a bug in the mode rather than in the fallback. `NavReference` already computes the
condition in a private `IsDegenerate`; **expose it as a public predicate** and have the resolver
decline the four orbital modes when it is true. Deliberately *not* done by adding a field to
`NavReferenceFrame`: that record is positional, so a new member touches every construction site and
shifts a struct layout the Unity plugin binds against, for no gain over a predicate the caller can
ask for. Prograde and retrograde decline on their own condition instead — speed-frame velocity
below a small threshold, which on the pad is "not moving" and is true in Orbit view too.

**No usable up hint.** During a vertical ascent, surface prograde is parallel to radial out — so
the up hint's cross product with the desired forward collapses and `LookRotation` falls back to an
arbitrary axis, meaning roll would be commanded to an arbitrary value and would jump as the craft
tips over. That would show up as a rocket spinning about its own axis on the pad, which is the sort
of defect this project has shipped before.

The resolver therefore takes the vessel's current orientation and, when the hint is within a small
angle of the forward axis, **substitutes the craft's current up** — i.e. it commands no roll change
and corrects pitch and yaw only. That is also the behaviour a pilot wants there: at liftoff the
rocket should not roll to satisfy a hint that has no meaning yet.

`FlightHudSnapshot` — whose members are init-only properties, so growing it is free — carries the
resolved state for the UI: the active mode, and whether the selected mode can produce a hold this
frame, so the panel can grey what is unavailable.

### Session wiring

Three rules, replacing the single "Maintain what assist is holding" block:

- Assist off → no hold attitude at all (unchanged).
- Assist on and the resolver declines → today's hold-current bookkeeping, unchanged: follow the
  craft while the player steers, stand still when they let go.
- Assist on and the resolver produces a quaternion → **recompute it every step** from that step's
  frame, and do *not* apply the follow-while-steering rule. A directional hold is a moving target
  (prograde rotates as the craft coasts), and letting the stick re-seat it would turn the mode back
  into hold-current the first time the player nudged an axis.

Per-axis stick override needs no new code: `ControlTorque` already gives a commanded axis to the
player and leaves the other two to the hold. So steering in a directional mode fights the hold on
that axis for as long as the stick is held and returns to the direction when released — the
original's behaviour, and the reason the mode is not dropped on stick input.

**Setting the mode clears the stored hold attitude.** That gives two things for one rule: switching
*to* `Current` stores the attitude at the moment of the switch (so the "current" button reads as
"hold it right here"), and switching *away* leaves nothing stale to resurrect.

Authority is untouched: wheels then gimbal then RCS, RCS only when `R` is on, and
`FlightControls.Integrate` is still never called on the live path.

### The seam this part stresses, and why it needs its own test

026's braking-distance limit resolves the craft's three per-axis torque capacities onto the single
error axis by weighting each axis's capacity by the **square** of its component in the unit error
direction (`ControlTorque`, the `axisTorqueCapacity` block). Every test that currently covers that
line uses an isotropic craft — equal pitch/yaw/roll capacity — and a pure single-axis error, because
hold-current only ever produced small, near-single-axis errors.

The six directional modes command large mixed-axis slews with a fully specified roll, and a real
craft's roll capacity differs sharply from its pitch and yaw. That combination is what the
square-weighting exists to get right and what nothing has yet asked it to do. It gets explicit
tests, listed under Verification, asserted against per-axis capacities declared by the fixture
rather than against any expression the controller also computes.

### Selector panel

A button column left of the navball, built in code inside `FlightHud`'s existing canvas — which
already has a `GraphicRaycaster`, and `SceneBuilder.EnsureEventSystem()` already puts an
`EventSystem` in `WorldScene`, so no scene surgery and no click-arbitration layer.
`SolarSystemCamera` orbits on right-drag and zooms on scroll, so left-click never contends.

`VesselEditor/SymmetryToolbar` is the pattern to copy, not to reinvent: code-built strip,
`IdleTint`/`OnTint`, one `SetHighlight` per button, refreshed whenever state changes. Seven live
buttons plus three inert ones for the reserved modes. The active mode is highlighted; with assist
off the column dims but keeps the armed mode highlighted, so `T` reads as "fly what is already
selected".

Placement has two things to miss. The ball's on-screen diameter is `0.74 × viewportRect.height` of
screen *height* (`Navball`'s own size note), so at 16:9 it spans roughly the middle 23 % of the
width — the column goes left of that and right of `FlightHud`'s stage stack, which occupies the
leftmost 80 px of a 1000 px instrument panel. Both are aspect-dependent, which is why the
in-Editor table below checks two aspect ratios rather than one.

**UI strings:** "assist", "hold prograde", "hold normal", … — project-authored, no original-game
mode names (`06`).

### The markers and the ball's orientation are broken — split out as 023f, which blocks this part

**Moved out 2026-09-03.** What follows was drafted as a block inside this plan and is now
`docs/plans/023f-navball-orientation-and-markers.md`, because the player's description of the
instrument turned up a third fault (the ball is viewed from the side, a plane's attitude, when a
rocket needs to look down onto the sky pole) and because **none of the three can be verified by a
test.** Landing them alongside a change to the attitude controller would make it impossible to say
which change caused what.

**This part does not start until 023f is merged.** The reason is not tidiness: this plan's headline
in-Editor check is "the nose lands on the prograde marker", and against markers in the wrong frame
that check proves nothing — a hold pointing somewhere unexpected would be indistinguishable from a
marker drawn somewhere unexpected. 023f also owns the `showDirectionMarkers` flag flip and the
symbol set (circle for prograde, cross for retrograde, triangles and diamonds for the normal and
radial pairs), so nothing about markers is this plan's business any more.

The summary of what 023f fixes, kept here only so this plan's dependency is legible:

- The ball is viewed from the side (a plane's attitude) when a rocket on the pad needs to look
  down onto the sky pole — a 90 degrees mesh-axis remap tuned in level flight only.
- Markers are placed from **inertial** vectors read as display-space directions, hung off the
  non-rotating anchor, so they never move when the craft rotates. This, not clutter, is why they
  were switched off.
- Markers are 3D beads floating 8 per cent clear of the surface rather than symbols on it.

See 023f for the diagnosis, the symbol set, and its in-Editor acceptance table.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Physics/StabilityHoldMode.cs` | New | The enum, including the three reserved values |
| `sim/Physics/StabilityHold.cs` | New | Pure mode + frame → hold quaternion resolver; declines for Current, reserved modes, and an undefined orbital basis |
| `sim/Presentation/NavReference.cs` | Modify | Speed-frame prograde in the surface branch (optional rotation-period parameter) — a correction to 023a's marker; expose the existing private degeneracy predicate publicly. No change to `NavReferenceFrame` |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Mode property whose setter clears the stored hold; resolve the hold attitude each step in `StepPowered`; report both in the snapshot |
| `sim/Presentation/FlightHudSnapshot.cs` | Modify | Active mode + whether a directional hold is available (init-only properties, so additive) |
| `tests/Periapsis.Sim.Tests/StabilityHoldTests.cs` | New | Resolver, mode semantics, degenerate decline, error reduction |
| `tests/Periapsis.Sim.Tests/ControlAuthorityTests.cs` | Modify | The anisotropic mixed-axis capacity-resolution tests — they belong beside 026's own properties, not in a new file |
| `unity/Assets/Periapsis/Scripts/FlightHud.cs` | Modify | The selector column and its highlight refresh |
| `docs/09-simulation-core.md` | Modify | Hold modes, the up-hint table, and the "targets are the navball's own vectors" decision, in §1.4 beside the attitude-hold block |
| `docs/plans/023-flight-hud-and-orbital-ops.md` | Modify | 023b row and the 2026-09-03 update paragraph |

## Implementation Order

1. Enum, resolver, and the public degeneracy predicate. Pure `sim/`, no consumers yet.
2. Session: mode property, per-step resolution, snapshot fields.
3. Tests — the resolver and mode tests in the new file, the anisotropic capacity tests appended to
   `ControlAuthorityTests`. Run the whole suite.
4. `unity/sync-plugins.ps1`. The new enum is invisible to every Unity script until this runs.
5. Selector panel in `FlightHud`. Markers and the ball are already correct — 023f merged first.
6. Docs: `09` §1.4 and the 023 umbrella.

## Verification

### Unit — modes and the resolver

| Property | Asserted against |
|---|---|
| Each of the six directional modes resolves to a hold whose forward axis equals the matching `NavReferenceFrame` vector | `NavReference.Compute`'s output — a different component, computed by a different code path |
| **Surface view at liftoff speed: prograde is the surface-relative velocity direction, and is more than 45° away from the inertial one** | The surface-relative velocity vector, built in the test from the body's rotation period — the property that makes the gravity turn work |
| Orbit view: prograde is the inertial velocity direction, unchanged from today | 023a's existing `NavReferenceTests` assertions, which must not move |
| The two frames converge as orbital speed grows (same check at orbital velocity, angle under 1°) | The ratio of surface speed to rotation speed |
| Vertical ascent (surface prograde parallel to radial out): the hold commands no roll change — its up axis matches the craft's current up | The craft's current up, independent of the hint |
| `Retrograde`'s hold forward is exactly antiparallel to `Prograde`'s; likewise radial and normal pairs | Sign, independent of both |
| A craft 90° off prograde, assist on, `Prograde`, zero stick, stepped: the angle between vessel forward and `frame.Prograde` decreases monotonically to under 1° | The marker vector, not a re-derivation of the hold |
| `Current`, the three reserved modes, and an undefined orbital basis all decline | Resolver returns no hold |
| On the pad (v = 0), every directional mode leaves attitude unchanged over 100 steps | Orientation equality to 1e-6 — the "does not slew north" property |
| Full pitch stick in `Prograde`: pitch rate is the stick's, yaw and roll still the hold's | The stick value |
| Assist off: no hold torque in any mode | Zero torque |
| Setting the mode to `Current` after drifting 30° holds the new attitude, not the old one | The attitude at the moment of the switch |

### Unit — the capacity-resolution seam (new, in `ControlAuthorityTests`)

| Property | Asserted against |
|---|---|
| Roll capacity does not leak into a pure-pitch slew: a craft with strong roll and weak pitch commands the *same* torque as one with the same weak pitch and zero roll | Equality between two runs — the square weights are 1 on the error axis and 0 off it |
| A 45° mixed pitch-and-roll error on an anisotropic craft settles under 1° in 60 s with no sign alternation in the last 30 s | The existing limit-cycle property, extended to a mixed axis |
| The weak axis does not overshoot on a mixed-axis slew | Signed error on that axis never crosses zero |
| ~~Resolved capacity for any error direction lies between the smallest and largest per-axis capacity~~ — **refuted as unwritable, 2026-09-03** | See below |

**Negative result on that last row.** It cannot be written against the public API, and the reason
generalises. `ControlTorque` exposes commanded *torque*; the square-weighted resolution governs the
commanded *rate*, one loop further in, and the per-axis clamp sits between them. That clamp is a
**cube, not a sphere**, so a craft with equal capacity `C` about all three axes genuinely produces
`C·√3` about its body diagonal — and that factor swamps the weighting in every observable:

- Torque magnitude, isotropic craft, 45° error: 2000 N·m about X against 3464 N·m about the
  diagonal. Exactly `C·√3`, and *correct*. An equality assertion here fails against correct code.
- Settle time, isotropic, weak (200 N·m) and heavy (20,000 kg·m²), 90° error: 445 steps about X
  against 398 about the diagonal. The diagonal arrives sooner because the clamp lets it accelerate
  at 346/20000 where the conservative resolution had promised only 200/20000.

The regime where the weighting *would* show — braking term binding while the inner loop still
tracks the commanded rate — **does not exist**. Braking binds only while capacity/inertia is below
about 0.1–0.4 (angle-dependent); the inner loop is unsaturated only above 17–100. Four to five
orders of magnitude apart at every error angle, because `DefaultResponseTimeSeconds` = 0.25 s is far
stiffer than anything the braking limit hands it.

Both surviving tests discriminate against a weighting that sums capacities or takes their minimum.
Neither distinguishes the squares from raw dot products; nothing reachable from outside does. Doing
so needs the resolution made observable on purpose — returning `alphaMax` on
`ControlTorqueResult` — which is a production change for a test's benefit and was not made
unprompted. **Recorded rather than papered over with a band tuned to whatever the code does today,
which is the tautology this row existed to replace.**

Regression: `ControlAuthorityTests`' five existing 026 properties, `DemoFreePlayRotationTests`, and
`FlightHudSnapshotTests` all stay green. `FlightControls.Integrate` is not reintroduced on the live
session. `AttitudeHoldTimeConstantSeconds` is **not** touched by this part — see Future
Enhancements 1.

### In-Editor — cannot be delegated

Every Unity-side defect this project has had was found by a human looking at the screen. The first
row is the one whose correct answer is known independently of the code under test, the way 025 used
gravity's direction.

The rows are in priority order, and the order comes from how the modes are actually used: in
atmosphere only hold-current and prograde matter, and everything else is an orbital tool. An
ascent that flies the curve correctly is worth more than any of the orbital checks.

| Check | Correct answer, known independently |
|---|---|
| **Ascent: launch, pitch over a few degrees, select prograde in Surface view, hands off** | The rocket **follows its own flight path up** — nose on the surface-prograde marker the whole way, no flat pitch-over off the pad, no roll about its own axis at liftoff. This is the mode's reason to exist; if it fails, nothing else in the table matters |
| On the pad, assist on, prograde selected | Nothing moves — not moving means no speed frame, so the mode declines rather than picking a direction |
| `V` between Surface and Orbit during a low ascent | The prograde marker **and** the nose both move together to the other frame. They must never disagree: the marker is drawn by `Navball` from frame-*local* coordinates and the hold is computed in the world frame, so agreement is evidence both conversions are right — and a frame error is uniform, so all seven markers share whatever convention this proves |
| Circular orbit, select prograde, let it settle | The nose lands on the navball's prograde marker; in orbit the two frames have converged, so Surface and Orbit view give the same answer |
| Radial out, then radial in | The nose flips exactly 180° |
| Normal, then anti-normal | Both are perpendicular to the orbit plane, opposite ends |
| On the pad, assist on, press each directional button | Nothing moves; all six directional buttons read as unavailable |
| Panel placement at 16:9 and at a narrow aspect (e.g. 4:3) | No overlap with the ball's circle or the stage stack at either |
| `T` off with a mode armed | Column dims, armed mode stays highlighted, craft can tumble |
| Scene loads: hub → build → launch → return | No leaked panel, no duplicate buttons, HUD still hidden in Space Center |
| 023 umbrella unchanged-flight check | Pad spawn, gravity turn, `T`/`R`, warp, staging, `V`/`M` all unaffected |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Commanding roll makes a craft with weak roll authority lag visibly in one axis while pitch and yaw arrive | Medium | Correct behaviour, and now tested: the mixed-axis capacity tests above exist precisely to prove the lag is capacity-bound rather than a resolution bug |
| Making prograde speed-frame changes 023a's marker, so a shipped behaviour moves | Medium | Deliberate and recorded in place as a correction; the optional parameter keeps every existing `NavReferenceTests` assertion valid, and the `V`-switch row in the in-Editor table is there to prove the marker and the nose moved together |
| Prograde flips direction as the player presses `V` mid-ascent | Low | Correct — it is the same instrument change the original makes, and the marker moves with it. The craft slews to the new frame under the same capacity limits as any other mode change |
| Hold fights aero at high dynamic pressure and loses | Low | Authority is capacity-limited; a flip can still win, which is correct |
| 023f slips, leaving this part unverifiable | Medium | The sim-side blocks (1–3) are independent of it and can land and be tested first; only the in-Editor table waits |
| Reserved `Target`/`AntiTarget`/`Manoeuvre` buttons are inert | Low | Present-but-disabled and documented; 023c/023d fill them without renaming |
| Panel placement is aspect-dependent | Low | Two aspect ratios in the in-Editor table rather than one |

## Future Enhancements

1. **Sharpen the hold's feel** — `AttitudeHoldTimeConstantSeconds` 1.0 s → roughly 0.6 s. The
   player flew 026 and confirmed it is controllable but "less jerky than the original — that is
   fine"; authority is now capacity-bound, and the remaining softness is this one outer-loop
   constant. Below about 0.5 s the separation from the 0.25 s inner loop gets thin and ringing is
   the risk. **Its own plan (027), immediately after this one**, with a before/after measurement
   and `ControlAuthorityTests.Attitude_hold_settles_without_a_limit_cycle` as its gate — expressly
   not folded in here.
2. Hold to target / anti-target (023c) and to a manoeuvre node (023d) — the reserved enum values.
3. Fine-precision (Caps Lock) slower slew rates.
4. Hold an arbitrary player-set heading and pitch rather than a named marker.
5. A pitch program for ascent — hold prograde flies whatever curve the player starts, but does not
   *choose* the curve. That is an autopilot and a separate decision.
