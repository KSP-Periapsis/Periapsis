# 234-flight-end-report.md — Flight-end report when the craft is destroyed or loses its command parts

**Status:** DONE (2026-10-14). A paused report window ("Craft destroyed" / "Command lost") with the flight's peaks and revert / space-centre / continue buttons.
**Branch:** `234-flight-end-report`
**Owner request (2026-10-14):** as in the reference: when the controlled craft is destroyed or its command part is
lost, the game pauses and shows a report with the flight's statistics (max speed, duration, …) and the ways out.

## Goal

Losing the craft, or the part you fly it from, ends the flight clearly: the sim pauses, a window says what happened
and shows the flight's numbers, and the player picks revert to launch, revert to the hangar, return to the space centre,
or continue watching.

## Problem

Today a total crash shows one line, "Vessel destroyed. Esc: revert to launch or return to the space centre"
(`DemoFreePlayHost`, ~1311). It does not pause and has no statistics. Losing only the cockpit (the owner's
`Aeris 4A` overheat, 2026-10-14) shows nothing: the craft keeps tumbling without control. Nothing records the flight's
peaks.

## Solution

1. **Sim: flight record.** `DemoFreePlaySession` keeps a `FlightRecord` for the primary vessel since launch:
   - start UT and duration
   - max surface speed and max Mach
   - max altitude
   - max dynamic pressure (kPa) and max g (felt)
   - ground distance from the launch site (great-circle) at the end and at most
   - parts at launch against parts now
   - the end cause, if any: total destruction (impact or overheat message, already built for the line above), or "lost
     command" (the vessel still exists but has no part with command capability, using the predicate behind
     `HasControlAuthority` / the command-part check)

   Updated once per step and cheap. It resets on launch and revert, and is not saved in flight saves.
2. **Sim: end event.** `FlightEnded` (a cause plus the record snapshot) is raised once, the first step either condition
   becomes true. It does not fire again until the next launch or revert. Docking, EVA (switching to a person) and
   switching vessels are not "lost command".
3. **Unity: report window.** Built with UiKit/UiTheme, on a layer above the HUD and below the pause menu.
   - The window: title ("Craft destroyed" / "Command lost"), the cause line, then the statistics as label/value rows,
     with units in the HUD's style.
   - Buttons, through the same actions the pause menu uses: "Revert to launch" (runway/pad by site),
     "Revert to SPH/VAB", "Return to Space Center", "Continue".
   - While it is open the sim is paused the way the pause menu pauses it; "Continue" closes it and resumes.
   - The old one-line message stays as the line inside the window, not as a separate toast.
4. **Harness.**
   - `DescribeFlightRecord()`: the live record.
   - `FlightReportState()`: whether it is open, its title and its rows.
   - `ClickFlightReportButton(name)`: press a report button.
   - `ForceFlightEnd(cause)`: test only; raises the event without destroying anything.
   - Lines in `TESTING.md`.

## Verification

| Case | Expected |
|---|---|
| Unit: record peaks over a scripted step sequence | max speed, altitude, Q and duration are right |
| Unit: event fires once on total crash; once on command loss; never on EVA, dock or vessel switch | |
| Live: `Aeris 4A`, destroy the cockpit by overheat (`SetPartTemperature` above its limit) | window "Command lost", sim paused, rows plausible |
| Live: crash into the ground | "Craft destroyed" with impact speed |
| Live: each button | Continue resumes; Revert to launch reloads at the runway; Return to Space Center goes to the hub |
| `dotnet test`, Unity console | green, 0 errors |

## Outcome

Implemented by Sonnet; a review fix ignores felt-g on teleport steps, where the position jump is more than 10 m beyond what
the mean velocity explains. Before the fix, a harness placement read 2,042 g. Live (`Aeris 4A`, 2026-10-14):
- **Cockpit overheated** (`SetPartTemperature`): "Command lost", sim paused, 34 of 40 parts.
- **Ground crash:** "Craft destroyed — Impact at 156.2 m/s"; max acceleration 993 g, which is the impact itself.
- **Continue** closes the window and resumes.
- **Revert to runway** lands the plane back on the runway, and the record restarts (a new end is accepted).
- **Not tried live:** "Revert to SPH" and "Return to Space Center". They call the same actions as the pause menu.

`dotnet test`: Data 811, Sim 2367 (7 new). The window uses UiKit's dialog styling (screenshot checked).
