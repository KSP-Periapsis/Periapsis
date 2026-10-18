# Career 13: the career UI in the hub and in flight

**Size:** M. **Depends on:** the steps shipped so far (final pass). **Ships:** the coherent top bar, the hub building overlays, the flight additions and the career flight report.

## Goal

Each step ships its own panels; this pass makes them one consistent whole: the funds, science and reputation bar, the hub's per-building info and notifications, the flight report with a career breakdown, and polishing of the debug and settings windows by mode.

## What exists to build on

All panels from steps 01-12, the UI kit and the existing hub and flight top bars (plans 266, 267, 273, 321), the flight end report (plan 234), the pause menu.

## Data to decode

Strings from the dictionary for the labels; icons for funds, science and reputation from the install's UI atlas if present.

## New shared sim rules

None beyond `CareerSummary`, a view model that aggregates what the bar shows (balances, active contract count, available contracts, a researchable node count, strategies active) and the **notification** rules ("new contracts available", "science enough to research a node").

## UI

- Top bar (hub, editor, flight, tracking station): funds, science, reputation with change deltas animating, shown by mode (science: science only; career: all three; sandbox: none).
- Hub: notification pips on buildings (Mission Control: new offers; R&D: affordable node; Administration: strategy available; Astronaut Complex: applicants) and building info tooltips with their level.
- Editor: cost, part and mass limits readouts and locked-part state, consolidated into one summary strip.
- Flight: the contract tracker, science dialog access, the cost-based "launch" and "revert" disabled by difficulty, a career flight report: funds spent and recovered, science banked, contracts progressed, reputation and crew changes.
- Settings: difficulty page reachable in game, read-only fields explained.
- Debug window: the cheat set by mode.

## Save format

None.

## Verification

Harness: a full loop run for each mode (new game, launch, fly, recover, check balances and notifications at every screen), screenshots at both window sizes, no overlapping or clipped panel; assert sandbox shows no career elements at all.

## Risks

Layout crowding in the top bar at 1280x720; a mode flag leak showing career elements in sandbox (test it).

## Owner observations needed

Review of the assembled look against the owner's expectation of the original.
