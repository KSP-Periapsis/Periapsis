# 727 A craft with no command part has no control (and the crash stub)

**Fixes:** owner report 2026-10-28 "Flight: after the only cockpit explodes, Continue lets the player fly on" (the known-bugs entry, deleted: Part A is done below, its crash paragraph moved to the backlog stub `backlog/ground-crash-breakup.md`).

## Owner rules (2026-10-28)
When the last command part is lost the craft has no control: no attitude, throttle, staging or action input reaches it. The throttle goes to zero, so engines cut (our choice, an improvement on the original). The flight-over dialog's Continue only lets the player watch the debris fall or glide (the camera follows it); the player can still revert, go to the space centre or switch vessel.

## Part A: cause
The plan-121 control gate (`HasControlAuthority`, `ApplyControlAuthority`) judged only charge, not command:

1. **Held throttle.** When control was lost for want of a command part with charge left, `ApplyControlAuthority` zeroed pitch, yaw, roll, translation and staging but "held the throttle where it was": engines that were burning when the cockpit went kept burning (the owner's wreck still pushed). A wreck of the stock `Aeris 4A` (cockpit and 1000 EC of storage elsewhere) already refused the axis keys, which is why the loss was easy to miss in a still scene.
2. **Brake and wheel steering** were not part of the zeroing.
3. **Actions were not gated at all**: `TriggerActionGroup` (action groups, gear, lights, brakes, SAS group) asked only the CommNet `ControlRefusal`, and `PartActions.ExecuteAction` (part windows, the G key) asked nothing, so a wreck could still toggle gear, deploy chutes, fire a servo.
4. **A craft with no charge storage at all counted as "not judged" and kept full control** (`HasControlAuthority` returned true when the pool capacity was zero, before it looked for a command part). A wreck whose only storage was in the destroyed cockpit, or any craft built without batteries, was fully flyable.
5. The HUD said "No power", whatever the reason.
The dialog's Continue is innocent: `FlightReportView`'s Continue only closes the report (the session is not stepped while it is open, `Boot` loop) and nothing resets control state.

## Part A: change
- `DemoFreePlaySession.Power.cs`: `HasLostCommand` (a Craft with no command part and nobody aboard, judged by parts when the catalogue models command parts, the same rule as plan 626's `LacksCommandAndCrew`). `HasControlAuthority` returns false for it before the charge, clamp and unlimited-propellant checks (a person outside is unaffected). `ApplyControlAuthority` sets the held throttle to 0 for it and zeroes brake and wheel steering too; staging is refused with the new message `NoCommandNoControlMessage` ("No command part - no control", also the HUD reason).
- `DemoFreePlaySession.CommNetControl.cs`: `ControlRefusal` returns that message for a wreck, so action groups (and the manoeuvre burn) are refused. `PartActions.ExecuteAction` refuses every part action on the controlled wreck.
- `DemoFreePlaySession.Thermal.cs`: `OverheatCommandParts()` (test and harness seam, runs the real `ApplyOverheat`).
- The command-lost flight-over event (plan 234) already existed.

## Tests and harness
- `tests/Periapsis.Sim.Tests/WreckNoControl727Tests.cs`: pad launch, physics config, rotating body, stock fuel density; a craft with and without an EC battery: the cockpit is overheated, then every input is held; throttle, rates, translation, brake, wheel steer are zero, staging is refused, the action group and a part action are refused, the HUD reason and the command-lost event are right; and a craft that loses another part keeps control.
- `-harness wreck` (`godot/Scripts/WreckCheck.cs`, default craft Aeris 4A, `-site orbit` by default; also run with `-site runway`): throttle full, the cockpit overheated, the report opens, Continue, then every key (throttle, rates, translation, stage, brake, steer) is held through `FlightInput`: checks the throttle and commanded rates stay zero, the craft does not turn in vacuum, the HUD reason, one command-lost event. Without the fix the same run fails the "lost command" and HUD checks.

## Part B: not done here
A crash that breaks the craft apart needs a contact and joint model (diagnosis in `backlog/ground-crash-breakup.md`): the per-part tolerance cascade already exists, but a `Total` verdict keeps the vessel whole and a `Partial` split holds the pieces still, and there is no joint-break or contact response. Left as a stub.

## Acceptance
Both `dotnet test` result lines with full counts, `dotnet build godot`, `wreck` passing on orbit and runway.
