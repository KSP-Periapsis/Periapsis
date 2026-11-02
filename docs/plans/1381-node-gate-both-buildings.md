# 1381: manoeuvre nodes need both the Tracking Station and Mission Control at level 2

**Status:** implemented. **Owner decision, 2026-11-02.**

## Problem

Plan 417 put the manoeuvre-node gate on the tracking station, plan 423 moved it to mission control's flight planning. The install's text names the tracking station. The owner chose both.

## Change

- `DemoFreePlaySession.ManeuverFacilityRefusal` now refuses unless the tracking station allows patched conics (level 2+) and mission control allows flight planning (level 2+). The message names both buildings and their current levels.
- Sandbox, science and a session with no levels stay ungated (`LimitsOf` answers "no limit").
- Decision recorded in `docs/17-ksc-facility-data.md` §5.5.

## Tests

`ManeuverNodeGateTests`: both at 2 allowed; either at 1 refused with both names; sandbox allowed. `Facilities417Tests` updated for the new message.
