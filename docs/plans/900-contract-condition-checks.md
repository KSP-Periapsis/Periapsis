# Plan 900: every condition of a contract line is its own live check

**Owner, 2026-10-31** (backlog stub, now removed). A contract line bundles several conditions in its text; each is a row with its own checkbox, ticked live from the vessel flown.

## Design (no open questions)

- The conditions come from one source, `MissionControlModel.ParameterOf` (`MissionControlCondition(Text, Met)`), used by Mission Control's detail pane, the in-flight contracts window and the editor's panel. Plans 486, 756 and 790 already did part tests, orbits, station/outpost builds and ARM; this plan fills the rest.
- Every altitude row says its reference: all contract altitudes are above sea level (`VesselObservation.AltitudeMetres`, distance from the body centre less the equatorial radius), so rows read "below 12,000 m above sea level" (`MissionControlModel.AboveSeaLevel`).
- Survey waypoint rows: at the body, within the range of the site, the altitude band (ground, off the ground below a threshold, above a threshold), a person outside or crew aboard where needed, the biome (plan 486), the experiment (ticks with the parameter, when it has been run in place).
- Part test: part aboard (live), activate it (by staging; ticks with the parameter), beside the existing situation, altitude, speed, density rows.
- A visit with people aboard: people aboard (live) and the place (`ContractEngine.GoalPlaceMet`, the place half of `GoalMet`); a rescue: person aboard (live) and brought home; a tour's return: people aboard and brought home; field research: experiment and situation (tick with the parameter); a science count: the "different experiments" row.
- Single-condition parameters (a flag, a recovery) keep their own mark; a row would repeat the line.
- Mission Control's detail of an accepted contract now reads the flown vessel too, so its rows tick there as well.

## Outcome

- Sim tests (`ContractsPanel486Tests`): survey rows and live ticks by band, range and place; EVA and crew rows; a visit and a rescue split people from place; test-part rows.
- Harness `mission-control` (`BuildSurveyConditionSteps`): a survey with a waypoint under the craft and one 30 degrees away: the near one ticks body, range and ground band, the far one only body and band, no experiment row ticks.
