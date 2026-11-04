# Plan 1465: the survey telescope's switch and the spawn groups around its planet

**Fixes:** the "telescope's own on/off toggle and per-body mapping" and "spawn groups around a telescope's body" items left in `docs/plans/backlog/asteroid-comet-vessels.md` after plans 688, 790, 1120 and 1456 (owner: pre-approved, no stop for approval). Install values `[C]`, everything else `[H]`.

## Install data (`[C]`) and what it does not say

- Texts (`dictionary.cfg`): `6002281` Start Object Tracking, `6002286` Stop Object Tracking, `6002285`/`6002287` "The <<1>> is now / no longer mapping asteroids and comets passing near <<2>> orbit", `6002288` Telescope, `6002289` Off, `6002290` Error, `6002291` Mapping <<1>>, `6002292` Misaligned with <<1>>, `6002293` cannot activate without a power generator, `6002294` without an antenna, `6002295` needs to be activated on a solar orbit.
- `CamSat.cfg` (`InfraredTelescope`): `SentinelModule` carries no number. `CometDefs.cfg` `perSentinelSpawnGroupMaxLimit` 10 "per active sentinel".
- Not given: the order of checks, how the mapped body is chosen, how a group is spawned and counted.

## Design

1. `SurveyTelescopeRules` (pure): the status from (on, power, antenna, solar orbit, aligned), in the order of the install's texts `[H]`; `MappedBody` = of the planets whose band the orbit passes near (`SpaceObjectRules.PassesNear`, plan 1456), the one nearest the telescope's own orbit size `[H]`; `GroupSpawnDue`.
2. Switch: `SPACEOBJECTS` node gets one `telescopeOn = <vessel id>` pair per switched-on telescope (ours); `SpaceObjectScenario.Write` keeps them. Off by default (the original needs the player to start it).
3. Session (`DemoFreePlaySession.SurveyTelescope.cs`): `SurveyTelescopeOf`, `SetSurveyTelescope`, the part action `SurveyTelescopeToggle` (label from 6002281/6002286, disabled with the install's refusal sentence), the part window line. Power and antenna are read from the whole vessel's parts through `ContractModules` (plan 426). Solar = the dominant body has no parent and the vessel is not landed.
4. `ActiveSurveyTelescopeCount` now counts only telescopes that are mapping; detection of unknown objects, the contracts and the ceiling follow it. Detection stays global once any telescope maps (a simplification, `[H]`); the mapping contracts already filter by the body (plan 1456).
5. Spawn pass: a mapping telescope at the home body raises the home ceiling by 10 as before; at another planet it makes a group (ceiling 10 per telescope) whose untracked objects are those passing near that planet and not near home. Each pass makes at most one object for a due group, drawn on that planet's band (`AsteroidGenerator.Generate` with the planet's axis); the spawn clock is shared with home.

## Tests and harness

`SurveyTelescopeTests` (status order, planet choice, switch, misalignment, refusals with the install's sentences, saved switch, a group at another planet), `UnknownObjectDetectionTests` and `AsteroidScienceTests` moved to a fixture with a star, planets and a switched-on telescope. `-harness asteroids` step `telescope` on the install's bodies.

## Left

Nothing of the two items. Still in the stub: drill heat and rate, geysers and near dust, the open `[H]` design of `SpaceObjectRules` (`Q-ast-spawn`). Detection is not limited to the mapped planet (4).
