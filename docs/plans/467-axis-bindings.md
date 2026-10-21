# 467-axis-bindings.md - Every saved part-field axis binding takes effect

**Status:** DONE (2026-10-21). Shared `sim/` rule (Unity frozen, ADR-017). **Branch:** `467-axis-bindings`. Follow-up to plan 465 (the KAL play head follows its axis).

## Goal

The generic `AXISGROUPS` bindings the install's crafts save work on any module field, not one case at a time: a rotor's rpm and torque on the throttle (Arrow-E), a blade's pitch on `TranslateZ` (seahawk), a hinge's target on `TranslateZ` (Val-Thopter).

## Census (`[C]`, 220 install crafts)

109 crafts hold an `AXISGROUPS` node: 2122 `axisGroup` lines, 2101 `None`. The 21 bound ones are in 6 crafts: `sequencePosition` 8 (`MainThrottle` 5, `Yaw` 2, `TranslateZ` 1), `deployAngle` on blades 8 (`TranslateZ`, the seahawk), `rpmLimit` 2 and `servoMotorLimit` 2 (`MainThrottle`, the Arrow-E's two rotors), `targetAngle` on a hinge 1 (`TranslateZ`, inverted, the Val-Thopter). `AxisBindings467Tests.Census_...` prints it.

## Solution

`sim/Robotics/AxisBindings.cs` reads the bound fields of a module (cached) and turns an axis value into a share of the field's range `[H]`. `DemoFreePlaySession.StepAxisBindings` (before `StepKals`) writes them as commands through `KalPlayback.Apply`: a position servo's target between its soft limits, a rotor's rpm target between 0 and its limit, the torque share, the speed. A blade's binding is kept in a record of its own in the servo states (made at spawn) and sets its rotor's pitch: the saved deploy angle at rest, the full range at the ends. A write happens when the axis moves and once at the start.

A bug found on the way: the install saves soft limits in brackets, `softMinMaxAngles = (-75, -15)`, which the codec did not parse, so the Val-Thopter's hinge ignored its limits and a binding put its target at 0 instead of -45. It now reads the brackets.

## Outcome

- Arrow-E (install-backed test): rotor rpm 230 at throttle 0.5 and 460 at 1 (the saved limit); closed, it coasts down.
- Seahawk: blade pitch share 0.167 at rest (10 of 60 degrees), +1 and -1 at the ends of `TranslateZ`.
- Val-Thopter: the hinge holds -45 at rest, -63 at `TranslateZ` +0.6 and -27 at -0.6.
- The Val-Thopter's pitch-up is not an axis effect: it pitches over the same way at all three. `-harness launch -site runway` does not lift it (1.2 m at 30 s, also on `origin/main`); the entry in `known-bugs.md` says what is known. Plan 465's "78 m" was not reproduced by that harness run.
- Not done: the editor does not keep a blade's binding when a craft is edited and saved (the blade has no record there).
