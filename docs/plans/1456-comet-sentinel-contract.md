# Plan 1456: Sentinel's "passing near a body" filter and a comet sample contract that names its comet

**Fixes:** the two contract items left in `docs/plans/backlog/asteroid-comet-vessels.md` after plans 1120 and 1453 (owner: go ahead).

## Install data (`[C]`) and what it does not say

- The survey telescope (`SentinelModule`, `CamSat.cfg`) carries no numbers. Its texts say it maps "asteroids and comets passing near <body> orbit" (`#autoLOC_6002285`, `6002287`); the Sentinel contract texts say "Map N asteroids around <body>" (`6002304`).
- `Contracts.cfg` `Sentinel` has no near-body distance (`TrivialDeviation` 7, `SignificantDeviation` 5, `ExceptionalDeviation` 3 are "percent difference allowed for altitude and relevant angles", copy of the orbit contracts', not read).
- `CometSample`: funds, science, reputation and tier multipliers (already in, plan 1120). Text `8012043` names the comet (`Return a sample from Comet <<1>>`), `8012044` (`Reach <<1>> and take a sample`), `8012046`.

## Design

1. **Near a body `[H]`**: `SpaceObjectRules.PassesNear(a, e, bodyA)`: the distances from the star the object sweeps (periapsis to apoapsis; to infinity if open) meet 0.997 to 1.25 times the planet's semi-major axis, the band the spawner draws a group from (`[P]`, docs/41 section 3.4). Every asteroid the spawner makes passes near the home body.
2. `MappedObject.NearBodies` carries the planets an object passes near; the session fills it (`BodiesNearOrbitOf`). `OnObjectsMapped` counts an object for a mapping contract only when it passes near the contract's body (null list: counts, as before for fixtures).
3. The Sentinel contract names a planet some findable object passes near now (`ContractWorldInfo.ObjectBodies`, drawn last, so the other draws are unchanged), else the home body.
4. **Comet name `[H]`**: `ScienceData.Source` / `ScienceEvent.Source` (the object the sample was taken from; a tenth, optional field of the part state text, so older text still reads). `TakeAsteroidSample` sets it. `ContractParameter.CometName` (saved `cometName`) holds the comet the contract asks; `OnScience(..., source)` completes it only for that comet. A result with no source (older save) still counts by orbit type.

## Tests

`CometContractTests`: named comet completes only for that comet; source survives the state text (with `|` and `;` in the name); `PassesNear` bands; a mapping contract counts only objects near its body. `-harness asteroids` has a `passingNear` step.

## Left

The telescope's own on/off toggle and the body it maps (`6002281`, `6002285`, `6002286`); spawn groups around a telescope's body.
