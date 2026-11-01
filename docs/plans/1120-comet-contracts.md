# Plan 1120: comet contracts, ARM's solar ejection, Sentinel's inclination and eccentricity variants

**Owner, 2026-11-01** (backlog `asteroid-comet-vessels`, the contract items it left; started without a separate go-ahead). Install values `[C]` (`Contracts.cfg` `ARM`, `Sentinel`, `CometDetection`, `CometSample`, the dictionary texts), the rest `[H]`. One slice; the remaining lines of the stub are not contracts (see the end).

## Design (no open questions)

- **Comet detection** (`MakeCometDetection`, `ParameterKind.MapComets`). Offered with a survey telescope unlocked. The install gives no count: 1, 2 or 3 new comets by stars `[H]`; pay is (`BaseAdvance` + `BaseReward`) x the tier's `FundsMultiplier` (1, 2, 3), science and reputation x the tier's. A comet found by a telescope in space counts (the engine takes `MappedObject`s: class, comet or not, inclination, eccentricity); asteroids do not count for it and comets no longer count for a Sentinel contract (they did, by size class alone). Texts `#autoLOC_6011146/7/8`, `8003398`.
- **Comet sample** (`MakeCometSample`, `ParameterKind.SampleComet`). Offered for a comet the player knows of (`ContractWorldInfo.Comets`: tracked or detectable, from the session). Stars by orbit type: short one, intermediate two, long and interstellar three. The science result carries no comet name, so any sample of a comet of the same orbit type (`cometSample_<type>`, transmitted or recovered, `OnScience`) completes it. Pay (advance + reward 175,000) x the tier's multiplier (1, 1, 2). Texts `8012043..49` (the three hints by type).
- **ARM solar ejection.** At the install's `SignificantSolarEjectionChance` 10 and `ExceptionalSolarEjectionChance` 20 (and `AllowSolarEjections`) the recovery asks to eject the rock: a vessel holding a rock of the class while escaping the star (`ContractEngine.EjectedMet`: the observation's body is the star and its situation is escaping). Pay is the recovery's to the home body x the install's `SolarEjectionMultiplier` (funds 1.25, science 1, reputation 1.25). Texts `278139`, `278175`, `278195`.
- **Sentinel variants.** After the class variant's 40 %, 20 % of offers ask for objects with an inclination or an eccentricity greater than a limit (half each); the limit is 1/6, 1/3 or 1/2 (by stars) of the spawner's ceilings (3 degrees, 0.2), so the draws that lean toward 0 still reach it. Multiplier `ScanTypeInclinationMultiplier`/`ScanTypeEccentricityMultiplier` 0.35 `[C]`. Texts `6002307`, `6002306`. Mission Control states the limit.
- **Harness.** `-harness asteroids` failed `ordersInRange` at random: the spawn pass sometimes makes a comet (class H or E here), whose orbit is outside the asteroid ranges. The check now applies the asteroid ranges to asteroids and only the comet classes (E to I) to comets. (The draw is seeded by the game's seed; the fix is in what is checked, not in the draw.)

## Tests

`CometContractTests` (detection stars, pay and counting; sample offers by type, pay and completion by the matching experiment only; variants' limits, pay and counting; ejection offers, pay, and completion only by a star escape), `AsteroidScienceTests` (variants in the Sentinel pay and text), the fixture catalogue gained the two comet blocks. Run with the install set: Contract, MissionControl, Asteroid and Comet filters, 332 passed, 0 skipped. `-harness asteroids` passes.

## Not done (stays in the stub)

"Undisturbed" beyond "not held at the accept" (no saved key records it); Sentinel's "passing near a body" filter (every rock is near the home body here); a comet sample that names the comet sampled.
