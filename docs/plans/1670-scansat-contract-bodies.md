# Plan 1670: SCANsat survey contracts are offered for every qualifying body, not only the next milestone's

**Branch:** `1670-scansat-contract-bodies`. Owner-reported gameplay bug, fix pre-approved: no approval stop.

## Problem

Owner (career with SCANsat): the SCANsat scanning contracts were offered only for the body of the current exploration milestone (first the hot inner planet, then, once "Explore <second planet>" appeared, only that planet), although the home planet, its moons and the inner planet had not been scanned.

## Diagnosis

SCANsat's pack (`SCANsat/Resources/Contracts/*.cfg`, group `ScanSatOfficial`) picks bodies with `DATA_EXPAND`: the Trivial type over the home planet and its moons (`homeBodies`), the Significant and Exceptional types over every other body with a surface, limited by an `Expression` requirement to the orbited bodies (Significant) or to the reached bodies plus `NextUnreachedBodies(2)` (Exceptional). The original makes one contract for every combination. Our generator had two biases that, together, turned this into "the milestone body":

1. `ConfigContractMaker.TryMake` tried the combinations counting on from a random start and took the first that passed. A combination after a long run of failing ones got most of the picks: SCAN_Exceptional with the moons and the inner planet reached (bodies of the fake system: Moho reached, Eve and Gilly next) gave Moho 25 of 30, Eve 3, Gilly 2. The next unreached planet follows the sun and the home system in the body list, so it is exactly that body.
2. `ContractEngine.BuildConfigPool` made one candidate per contract group, so the three SCANsat types shared one slot; with the prestige quota of plan 588 favouring Exceptional offers for most of each refresh, the Exceptional (milestone) candidate was the one that reached the list.

The progress lists themselves (`ReachedBodies`, `OrbitedBodies`, `NextUnreachedBodies`) were right.

## Change

- `ConfigContractMaker.CombinationOrder`: the combinations are tried in a random order (a shuffle of all of them, or 400 distinct random indices of a larger product), so every combination that can be made is equally likely.
- `BuildConfigPool`: one candidate per group **and prestige level** (`prestige` of the type's own node), the way the original's generator asks a pack for a contract of a given level.

## Outcome

- Probe on the mod corpus (fixture career: home orbit, both moons landed, inner planet flown by, every part unlocked, offers ticked every quarter day for 100 days), SCANsat offers on the list: before, Exceptional Moho 103, Eve 8, Gilly 6, Trivial home system 119; after, Moho 84, Eve 71, Gilly 73, Trivial Kerbin 65, Mun 62, Minmus 74.
- Tests (`ConfigContractBodyPickTests`, Slow tier, a pack written in SCANsat's shape): three milestone states (moons reached; inner planet reached; further planets reached) each keep every qualifying body (home system, earlier planets, next unreached) on offer for at least 5 % of the time; the far type picks Moho, Eve and Gilly each 15 to 50 times of 90.
- Install-backed `ConfigContractScansatOfferTests` and `ConfigContractSessionOfferTests` pass on the mod corpus; the corpus-count tests there differ only because that corpus is not the reference install.
- Quick tier: see the task doc. `dotnet build Periapsis.sln --no-incremental`: 0 warnings.
