# 023f-navball-orientation-and-markers.md — Navball orientation, marker frame, and marker symbols

**Status: DONE** — in-Editor acceptance confirmed by the player, 2026-09-04.
**Created:** 2026-09-03
**Part of:** `docs/plans/023-flight-hud-and-orbital-ops.md` (read it first)
**Corrects:** `023a` (implemented, `f46c9d9`). **Blocks:** `023b`.

Split out of `023b` on 2026-09-03, when the player's description of what the instrument actually
looks like turned two of that plan's assumptions into defects. Separate part rather than a block
inside `023b` for one reason: **every fault here is verified by looking at the screen, and none of
them can be verified by a test.** Landing them in the same diff as a change to the attitude
controller would make it impossible to tell which change caused what — and iterating a symbol or an
axis by eye is much easier when nothing else in the frame is moving. `023b` depends on this part and
does not start until it is merged.

## Goal

The navball reads as a rocket instrument. Sitting on the pad the player looks **down onto the sky
pole** — the disc is sky, the painted horizon is a ring near the rim — and in level flight the
horizon runs across the middle. The direction markers sit **on the ball** as flat symbols: a circle
for prograde, a cross for retrograde, and two invented symbol families for the normal and radial
pairs. They move across the ball as the craft rotates, and the ones on the far side are hidden.

## Problem

Three independent faults, all in `unity/Assets/Periapsis/Scripts/Navball.cs`. All three were
reported by the player looking at the instrument; none was caught by a test, which is the pattern
this project's process document already records for everything Unity-side.

### 1. The ball is viewed from the side — a plane's instrument, not a rocket's

**Observed:** *"the navball itself is also misplaced as it is now, we're viewing it from the side,
that works if you are flying a plane, but a rocket we need to see it from top down."*

**Root cause.** `RotateBallFromAttitude` composes the frame rotation with
`ballLocalCorrectionEulerDegrees`, a mesh-axis remap currently `(-90, 0, 0)`. That value was tuned
by eye on 2026-09-03 against an "upside down / brown face toward the viewer" symptom, and the field's
own doc comment records the lesson from the attempt before it ("guessing an axis is not a substitute
for looking at the thing"). It is one 90° pitch away from correct: the remap makes the ball's
*equator-front* face the camera when the nose points at zenith, where the ball's **pole** should.

**Why it matters.** A rocket spends its whole ascent pointing near zenith, so this is the attitude
the instrument is read in most, and in that attitude it currently shows the least useful face. It is
also why the fault survived: level flight looks fine, and level flight is what it was tuned in.

### 2. The markers are placed from the wrong frame

**Observed:** the markers *"were flying far from the orb"*, which is why
`showDirectionMarkers` was switched off. **The earlier reading of that request — loose dots that
cluttered the view — was a misdiagnosis**, and it is recorded as such both in the flag's comment and
in `023b`'s revision history. They were not clutter; they were in the wrong place.

**Root cause.** `PlaceMarker` receives `frame.Prograde` and treats it as a direction in the ball's
display space. Every vector on `NavReferenceFrame` — `Right` and `Up` and `Forward` included — is
expressed in the **inertial** frame. The display space is frame-local and then counter-rotated by
`Inverse(vesselInFrame)`. So each marker's angular position is an inertial direction read as a
display direction, which is unrelated to where that direction appears on the ball. Worse, the
markers are children of the non-rotating `_ballAnchor`, so **they do not move when the craft
rotates at all** — they drift only as the orbit evolves. A marker that ignores the craft's attitude
is not a marker.

The conversion needed already exists and went unused: `NavReference.ToFrameLocal`, whose doc comment
says it is for exactly this.

### 3. The markers are 3D balls hovering off the surface

**Root cause.** `CreateMarker` builds `PrimitiveType.Sphere` primitives (a `Cube` for vessel
forward) at 10 % of the ball radius, and `PlaceMarker` seats them at `ballRadius * 1.08` — 8 % of
the radius clear of the surface. Under the orthographic overlay camera that reads as solid beads
floating around the silhouette instead of symbols painted on the ball, and nothing occludes the ones
that should be on the far side.

## Solution

### Resolve the mesh-axis remap by pinning it in two attitudes at once

The remap is one rotation, and the reason the current value survived is that **a single view can be
satisfied by a wrong axis.** Two views 90° apart cannot:

| Attitude | What must be on screen |
|---|---|
| On the pad, nose at zenith | Sky fills the disc; the painted horizon is a ring at or near the rim; no ground visible in the middle |
| Level flight, nose on the horizon | The painted horizon runs straight across the middle of the disc |

Both must hold with one value. A third check pins what a pitch remap cannot fix: the painted ball's
cardinal markings must read **unmirrored** — if they are reversed, the fault is in the sim→Unity
axis conversion or the handedness of the `LookRotation` basis, not in the euler, and no value of the
euler will fix it. Record which of the two the answer turned out to be, in the field's doc comment,
next to the two attempts already recorded there.

Keep the remap a serialised field tuned in the Editor. It is a mesh-axis property of an asset loaded
from the player's install, not a project constant, and the honest place for it is a field with the
evidence beside it.

### Markers: same rotation as the ball, minus the fudge

Placement is the frame-local direction (`NavReference.ToFrameLocal` against the frame's own
`Right`/`Up`/`Forward`), converted with the existing `SimToUnityDir`, then rotated by the **same
`Inverse(vesselInFrame)` the ball uses** — and deliberately **not** by `ballLocalCorrectionEuler`.

That last exclusion is the seam this part has to get right, so it is worth stating plainly: the
correction euler is a *mesh* remap, describing how the install's ball asset happens to be built. The
markers are project-authored geometry with no such quirk. Parenting them under `_ballTransform`
would be the obvious shortcut and would silently apply the fudge to them, putting every marker 90°
off the painted feature it is supposed to sit beside — and because both would then be wrong
together in the pad view, it would look plausible. Markers stay children of `_ballAnchor` and carry
the frame rotation themselves.

### Marker geometry and the symbols

Flat quads, billboarded to face the navball camera, seated at about `1.01 × ballRadius` so the ball
occludes the far side, carrying **procedurally generated symbol textures** — drawn in code into
small `Texture2D`s, never an install icon (`docs/10` §4). Unlit, no shadows, colliders stripped, the
same as today.

Symbol set. The player's instruction was "a circle for prograde and X for retrograde, make up two
symbols for the other directions", read as two symbol *families* for the four remaining directions,
each with a direction and an anti-direction variant:

| Marker | Symbol | Tint (unchanged from 023a) |
|---|---|---|
| Prograde | Circle outline | bright green |
| Retrograde | Diagonal cross | pale green |
| Normal | Solid triangle, apex up | bright blue |
| Anti-normal | Solid triangle, apex down | dark blue |
| Radial out | Solid diamond | bright magenta |
| Radial in | Diamond outline | dark magenta |

Triangles for the out-of-plane pair, because apex-up and apex-down read themselves. Diamonds for the
radial pair, solid meaning away from the body. Each pair is also already separated by brightness in
023a's colour assignments, so shape and tint reinforce each other rather than either carrying the
distinction alone. Every symbol is one procedural draw to change if it does not read at size — which
is a judgement only the player can make, so the in-Editor table asks the question explicitly.

### The vessel-forward marker is deleted, not fixed

The ball is counter-rotated so the craft's nose is always at the centre of the visible face. A
marker for the nose is therefore permanently dead centre and carries no information — and a white
cube sitting in the middle of the instrument is very likely part of what looked wrong. The
conventional instrument puts a fixed nose reticle in **screen** space instead: a static project-
authored crosshair that does not move, drawn over the ball's centre. Cheap, and it makes the centre
legible as "where the nose is" rather than as an object on the ball.

`showDirectionMarkers` then defaults to true, and stays a field so it remains a one-flag revert.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `unity/Assets/Periapsis/Scripts/Navball.cs` | Modify | All three faults: the remap value and its recorded evidence, marker placement through `ToFrameLocal` + the frame rotation, procedural symbol quads with billboarding and occlusion, vessel-forward marker removed, screen-space nose reticle, flag default |
| `docs/plans/023a-navball-and-flight-hud.md` | Modify | Record all three as corrections in place, with the reason each earlier reading failed — the "dots are clutter" misdiagnosis especially |
| `docs/plans/023-flight-hud-and-orbital-ops.md` | Modify | Add 023f to the Parts table as a correction to 023a and a blocker for 023b |

No `sim/` change, so **no `sync-plugins.ps1` run is needed** for this part — the frame-local
conversion it calls (`NavReference.ToFrameLocal`) already exists in the shipped plugin.

## Implementation Order

1. Ball orientation. Settle the remap against both attitudes before touching a marker — every
   marker check downstream is meaningless until the painted ball is right.
2. Marker placement: `ToFrameLocal` + the frame rotation, still 3D primitives. Confirm they now
   track the craft's rotation and sit beside the right painted features. **This is the step where a
   frame error is still cheap to see**, before symbol geometry hides it.
3. Symbol quads, billboarding, occlusion, tints.
4. Delete the vessel-forward marker; add the screen-space reticle.
5. Flag default to true.
6. Docs: 023a corrections in place, umbrella Parts table.

## Verification

**There are no unit tests in this part.** Nothing here is testable headlessly: the faults are what
the instrument looks like, and this project's process document is explicit that every Unity-side
defect it has had was found by a human looking at the screen. Claiming a test would be worse than
having none. The whole acceptance bar is the table below, and it is the player's to run.

| Check | Correct answer, known independently |
|---|---|
| On the pad, assist on, engine off | Sky fills the disc, horizon is a ring near the rim. This is the fault as reported and the one that must be gone |
| Level flight (or point the nose at the horizon on the pad) | Horizon runs straight across the middle. **Both this and the row above must hold with one remap value** — either alone can be satisfied by a wrong axis |
| Painted cardinal markings | Unmirrored. If reversed, the fault is the axis conversion, not the euler — say so rather than tuning the euler around it |
| Roll the craft on the pad | The ball rolls the same way and the same amount; the horizon ring stays a ring |
| Pitch over slowly during ascent | The sky pole walks off centre continuously — no jump, no snap at any attitude |
| Markers, ascent | Each marker **moves across the ball as the craft rotates** and stays beside the painted feature it belongs to. The pre-fix behaviour is markers that ignore rotation entirely, so this is unmistakable |
| Prograde marker vs flight path in a gravity turn | Prograde sits where the craft is actually going. `V` between Surface and Orbit moves it, and after 023b lands the nose follows it — this row is the hinge the next part's verification hangs on |
| Retrograde, and each pair member | Exactly opposite its partner, on the far side of the ball, and **occluded** when it is |
| Symbols at real size | The player can tell all six apart at a glance. **If any does not read, say which — it is one procedural draw to change** |
| Ball centre | The nose reticle is there, does not move, and no marker is stuck under it |
| Hub → build → launch → return | No leaked markers, no duplicates, ball still hidden in Space Center |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| The remap turns out to be a handedness fault, not a pitch fault | Medium | The cardinal-markings row distinguishes them, and the plan says to report which rather than tuning the euler around a mirrored ball |
| Markers accidentally parented under `_ballTransform`, inheriting the mesh fudge | **High — this is the trap** | Called out in Solution and again in the task doc. Both would then be wrong together and look plausible in the pad view; the ascent row is what catches it |
| Procedural symbol textures look crude at small size | Low | The player judges it, one draw call to change, tints already distinguish pairs |
| Two invented symbol families are not self-explanatory | Low | The player asked for invented symbols and gets the veto; the in-Editor table asks the question directly rather than assuming |
| Deleting the vessel-forward marker removes something the player expected | Low | Replaced by the screen-space reticle in the position it was always drawn at |

## Future Enhancements

1. Target and manoeuvre markers (023c / 023d) — two more symbols in the same family and the same
   placement path.
2. Marker fade rather than hard occlusion at the silhouette edge.
3. A speed-frame label on the ball, so `V`'s effect is legible without watching a marker move.

---

## Fault 4, found 2026-09-04: the display showed the antipode of where the nose pointed

Reported as two separate symptoms — *"I see orange side up, while blue is the correct"* and *"all
icons are also inverted compared to the ones I am looking at when I press the button with icon"* —
which turned out to be one defect with a single cause.

**Mechanism.** `vesselInFrame` (from `Quaternion.LookRotation(forwardUnity, upUnity)`) maps **body**
axes to **frame** axes, so its inverse maps a frame direction into body axes — and body `+Z` is the
nose, which in this overlay points *away* from the camera. The camera sits at the anchor's parent
origin looking along `+Z` at a ball 10 units in front, so the near face of the ball is at `-Z`.
`Inverse(vesselInFrame)` alone therefore sent the direction the craft was pointing to the **far**
side, and showed the viewer the antipode of the nose.

**Measured, in a paused session, with prograde held and converged to 0.06 degrees** (wheels 57.9 N·m
on I = 14,026, so the nose was demonstrably on prograde and the prograde marker had to be the one
facing the viewer):

| anchor yaw | `MarkerPrograde` camZ | `MarkerRetrograde` camZ | verdict |
|---|---|---|---|
| 0 (as shipped) | 10.510 — far | 9.490 — **near** | wrong marker faces the viewer |
| 180 | 9.490 — **near** | 10.510 — far | correct |

Corroborated independently by the painted heading ribbon: **270 at the nose before the yaw, 90
after**, on an eastward orbit where prograde is due east.

**Both symptoms follow.** Nose-up shows the antipode, which is ground — hence "orange side up". And
the near-side marker was always the *opposite* one, so every glyph disagreed with the button that
selected it: the pale-green retrograde cross sat dead centre while prograde held.

**Fix, and where it lives.** A 180-degree **yaw** composed into a single `displayRotation` that the
ball and every marker share. Yaw and not pitch: `Ry(180)` maps `(0,0,1)` to `(0,0,-1)` while leaving
`+Y` alone, so the sky stays up; `Rx(180)` would fix the near/far error and invert the horizon with
it.

Deliberately **not** in `ballLocalCorrectionEulerDegrees`. That euler is a mesh-axis remap describing
how the install's own sphere happens to be built, and the markers must not receive it — a 180 stuffed
in there would have corrected the painted map and left every marker on the opposite hemisphere,
which is the same class of half-fix as the three previous attempts at that field. This is a property
of the *display convention*, so both consumers take it.

**Method note.** This was the fourth attempt at this instrument's orientation, and the first that
began by looking at it: capture the overlay camera, then read marker depths in camera space while
**paused**. The first A/B was run with the game still playing and was worthless — the craft moved
between captures, so the ball's heading changed for reasons unrelated to the experiment. Pausing
first is what made the comparison mean anything.

### Closed 2026-09-04 by the player's confirmation

*"I can confirm this fixed everything with the navball."*

That closes the last open item as well as the fault above. `MarkerNormal` and `MarkerAntiNormal` sit
at camZ 10.000 exactly — on the silhouette — so the 180-degree yaw settles their depth not at all and
only swaps their left/right, and which side the orbit normal belongs on is a handedness convention no
measurement here could decide. It needed a human comparing against the reference instrument, and the
answer came back correct.

**Status: this part is now verified in-Editor**, and the acceptance table below has been exercised by
the player rather than merely written down. What was checked across this and the preceding sessions:
the ball reads as a rocket instrument at both attitudes; markers sit on the surface rather than
floating; the six glyphs are distinguishable; each glyph matches the button that selects it; markers
travel across the ball as the orbit progresses; and the ball turns with the local horizon while a
fixed inertial attitude is held.
