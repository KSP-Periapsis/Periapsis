# Contract lines: one visible check per condition

**Owner, 2026-10-31.** A contract line such as "Conduct temperature survey(s)" bundles several conditions in its text
(the experiment, the place, within a distance of the waypoint, below/above an altitude, landed/flying, a speed or time).
Each condition must be its own row with its own checkbox, ticked live as it holds, so the player can see which one is
still missing. Applies to every contract type (surveys, field research, science, station/base builds, ARM/Sentinel,
tourism, part tests, rescue), in Mission Control, the hub's contract list and the in-flight contracts window.

- Every altitude condition names its reference in the row: "above sea level" or "above terrain" (owner: contract
  altitudes are believed to be above sea level; confirm in the code and the original's contract configs, and say it).
- Sim: each parameter exposes its sub-conditions with a label and a met/not-met state for the active vessel
  (`MissionControlModel` lines), one source for all three views.
- Head: rows with checkboxes, indented under the line, in the career UI kit (`CareerFormat`, `UiTheme.Gain`/`Loss`).
- Harness `mission-control` checks by numbers that a survey line shows its conditions and that they tick as a craft
  meets them.
