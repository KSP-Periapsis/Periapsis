# Backlog: the alarm clock (stock, not a mod)

**Owner, 2026-11-02:** an alarm clock belongs in the game itself, not as support for the alarm-clock mod. Next in line for a free agent slot.

**The original has one.** Its saves carry a `SCENARIO` named `AlarmClockScenario` (scenes 5 to 8) in 45 of the install's shipped/test saves:
`UIUpdatePeriod`, `warpChangeTimeSafteyMultiplier` (sic, 1.2), `warpChangeIndicatorDuration` (3), an `ALARMS` node and a `SETTINGS` node
(`defaultRawTime` 300, `defaultManeuverMargin` 60, `soundName` Classic, `soundRepeats`). 6 alarms appear across the saves, with the keys `id`, `type`,
`title`, `description`, `ut`, `vesselId`, `triggered`, `actioned`, `eventOffset`, `marginEntry`, `maneuverUT`, `maneuverStartBurnUT`,
`useBurnTimeMargin`. A census of the `type` values and each type's own keys is the plan's first step.

**Required (owner, 2026-11-02):** an SOI change alarm (fires before the vessel leaves or enters a sphere of influence on its predicted path) and
manual alarms (the player sets a time, a title and optionally a vessel).

**Scope for the plan:** alarm types (raw time, manoeuvre node with margin and burn-time margin, and what else the census shows: SOI change,
apoapsis/periapsis, transfer window as the original offers); warp drops out before an alarm (the safety multiplier); the alarm sound; the alarm list
window on the tool rail (AGENTS.md: new toggles go in the right-hand menu) in flight, map and the tracking station; saving in our save as the
original's scenario keys.
