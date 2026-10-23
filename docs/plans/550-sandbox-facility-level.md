# 550 - sandbox facility level in the editor

Follow-up to plan 546. Outside a career the editor built the level-1 room (no vehicles). The original shows every facility at its top level in sandbox.

## Change
`VesselEditor.InteriorTier` takes the level from the session's `FacilityLevels.LevelOf` whenever the session has one (career: the building's level; sandbox/science: the game's stored tier, which defaults to the top level, 3 - the same rule the hub's buildings use). With no session it builds level 3. `PERIAPSIS_EDITOR_TIER` still overrides.

## Outcome
The hub and the limits already used `FacilityLevels` (fixed tier outside a career, default 3); the editor was the only place that fell back to level 1, now fixed in `VesselEditor.InteriorTier`. `-harness editor-ambient` takes `PERIAPSIS_AMBIENT_TIERS=0` for "force nothing": in the harness's sandbox game both buildings built tier 3 (asserted) with the level-3 figure counts and vehicles/truck loops, scenario passed (`editor-ambient-vab-t3-unforced.png`, `-sph-`). Full suite not run (head-only change).
