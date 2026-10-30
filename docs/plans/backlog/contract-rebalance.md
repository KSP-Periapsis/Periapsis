# Backlog: contract reward rebalance

**Owner, 2026-10-29:** queued. Tourism already done the new way (plan 748). The review below (read-only, 2026-10-29) tabulates every type's reward against a rough craft cost and proposes formulas; the owner principles at its end are the rules. All values `[H]`, our own design, an improvement on the original.


Read-only review for the owner. Sources: `sim/Contracts/ContractGenerator*.cs`, `ContractTuning.cs`, `ContractEngine*.cs`, the install's `GameData/Squad/Contracts/Contracts.cfg`, the install's part configs (costs).
Labels: **[C]** read from code or install, **[H]** our rough estimate or proposal. Every cost figure is [H]. Every proposed formula is [H] (our own design).
Tourism (plan 748) is left out except as the style reference: `fare = body factor x (10,000 + 6,000 x tourists) x trip factor` (suborbital 0.6, flyby 0.7, orbit 1.0, landing 2.5).

## 1. How rewards are built today [C]

`reward = type base (Contracts.cfg) x prestige x body factor x type multipliers`, for funds, science and reputation alike (`ContractGenerator.Rewards`).

- **Prestige** (stars): 1.0 / 1.5 / 2.0 (`ContractTuning.PrestigeFunds`, a stand-in taken from the comet type's table).
- **Body factor** = the body's science "recovery" slot (slot 7 of docs/33 table 3.1): home 1, first moon 2, second moon 2.5, small inner moon 6, innermost planet 7, atmosphere planets 5, ice dwarf 10, gas-giant moons 8, small outer moons 8. Gas giant 6.
- **No factor for the kind of goal.** Orbit, landing, flyby, hop, pad: one body factor for all. This is the tourism bug, repeated in every type below.
- Funds paid: advance on accept + reward on completion. Numbers below are "advance + reward", before the difficulty setting (docs/36 section 6; I did not check the default difficulty multiplier).
- Contracts.cfg bases (advance / reward funds, science, reputation): flag 23,000 / 58,000, 0, 14; science 9,000 / 22,000, 3, 6; test 18,000 / 45,000, 6, 12 (failure 18,000); satellite 16,000 / 41,000, 0, 10 (home x2 funds, x0.5 science, x1.25 rep); rescue/recovery 26,000 / 66,000, 0, 15 (compound x1.5, [H]); survey 30,000 / 53,000 + 8,000 per waypoint, 0 + 3 per waypoint, 9 + 3 per waypoint; station 32,000 / 83,000, 0, 18; base 36,000 / 91,000, 0, 21; progression milestone 0 / 80,000, 8, 16 (home: 20% on reaching, 80% as the chain's explore offer).
- Types in the install that we do not generate: asteroid recovery, comet sample/detection, resource delivery, grand tour, sentinel, orbital/rover construction, vessel repair.

## 2. Rough cost to do the job, stock parts [H]

Part costs read from the install (`cost =`, full price incl. fuel): command pod 600, probe core 450, 400-unit tank 500, 800-unit tank 800, 1,100 to 1,200 first-stage engines, 390 vacuum-stage engine, 1,300 upper engine, 13,000 big engine, 422 parachute, 880 barometer, 900 thermometer, 800 goo experiment, 1,000 drill, 1,500 dish antenna, 7,500 large relay dish, docking port ~600.
Expendable cost (no recovery refund; a recovered stage lowers it). Planned minimal crafts, one-way unless stated:

| Job | Craft | Cost [H] |
|---|---|---|
| Home pad test / pad flag / pad science | pod or probe on the pad, recover | 1,000 |
| Home hop to space (suborbital) | probe + tank + engine + chute | 3,000 |
| Home survey near the space centre (12 km) | small plane or rover | 2,500 |
| Home orbit (probe) | 2-stage, 3 tanks, probe, panels, antenna | 8,000 |
| Home orbit, crewed, return | pod, chute, 2 stages | 10,000 |
| First moon flyby / orbit | home orbit + 1,000 to 1,200 m/s | 18,000 / 22,000 |
| First moon land, probe one-way | + lander, legs | 25,000 |
| First moon land and return, crew | big lander + ascent | 40,000 |
| Planet orbit (inner/atmosphere, 5 to 7) | big transfer stage, 3 stages | 45,000 |
| Planet landing, probe | + heat shield/chutes or legs | 70,000 |
| Planet landing and return, crew | | 150,000 |
| Far outer moon or ice dwarf orbit | 4 stages | 70,000 to 90,000 |
| Far outer landing and return, crew | | 250,000 |

Rule of thumb used below: cost grows about 1 : 2.5 : 5 : 10 for home orbit : first moon orbit : planet orbit : far orbit, which the body factor (1, 2, 5, 10) follows well. **The body factor is fine. What is missing is the goal factor** (pad, hop, flyby, orbit, landing, landing + return), which moves cost by 1 : 10 within one body.

## 3. Headline finding

I found **no type where cost exceeds reward** (expendable ratio never below ~2.5, a recovered craft far higher). The imbalance is in the *spread*: the same base pays pad and far-body orbit by body only, so cheap jobs are 30x to 80x their cost and hard jobs 3x to 6x.

Ratio below = (advance + completion) / cost [H].

## 4. Ranking, worst first

### 4.1 Survey (worst)

| Case | Pay today | Cost [H] | Ratio |
|---|---|---|---|
| Home, 1 waypoint, 1 star, near space centre | 30,000 + 61,000 = 91,000 | 2,500 | 36x |
| Home, 3 waypoints, 3 stars (loose) | 60,000 + 154,000 = 214,000 | 4,500 | 48x |
| First moon, 3 waypoints, 3 stars, 2 precise (x~2.3 avg) | 120,000 + ~340,000 = 460,000 | ~60,000 (3 hops of the lander) | 7.7x |
| Far ice dwarf, 3 precise waypoints, 3 stars | 600,000 + 154,000 x 10 x 3 = ~5.2 M | 250,000 | 21x |

Problem: an extra waypoint adds 8,000 to a 53,000 base (15%) but costs a whole extra trip; a precise waypoint multiplies the whole reward up to x3 and also adds a star (x1.33 more), so a far survey is the best-paying contract in the game by a large margin, and the pay scales with the star level rather than with distance driven.

Proposed [H]: `reward = body factor x (20,000 + 25,000 x waypoints) x distance factor`, distance factor per waypoint = 1.0 within 30 km of the launch site, rising linearly to 2.0 at 300 km (mean over the waypoints), stars decide the waypoint count only (no extra prestige multiplier, no star bonus for precise). Advance 30%. Examples: home, 1 wp, near: 45,000 (was 91,000; 18x); home 3 wp: 95,000; first moon, 3 wp, mean distance factor 1.5: 2 x 95,000 x 1.5 = 285,000 (was 460,000; 4.8x); far ice dwarf, 3 wp, 2.0: 10 x 95,000 x 2.0 = 1.9 M (was 5.2 M; 7.6x).

### 4.2 Test (part test)

| Case | Pay today | Cost [H] | Ratio |
|---|---|---|---|
| Home pad test, 1 star | 18,000 + 45,000 = 63,000 | 1,000 | 63x |
| Home, flying, 1 star | 63,000 | 3,000 | 21x |
| Home orbit, 1 star | 63,000 | 8,000 | 7.9x |
| First moon orbit, 2 stars | 18,000 x 3 + 45,000 x 3 = 189,000 | 22,000 | 8.6x |
| Far ice dwarf orbit, 3 stars | 18,000 x 20 + 45,000 x 20 = 1.26 M (failure fee 360,000) | 90,000 | 14x |

Problem: the situation of the test (pad, flying, suborbital, orbiting, landed, splashed) is not priced; a pad test pays the same as an orbit test at home. Also the failure fee is 40% of the pay, up to 360,000, larger than the part's cost.

Proposed [H]: `reward = body factor x 40,000 x situation factor`, situation factor: pad 0.15, flying 0.4, suborbital 0.6, orbiting 1.0, landed or splashed 1.5; stars add the repeat rule only (keep the three repeatability rules), x1 / x1.25 / x1.5; advance 40%, failure 25% of the pay. Examples: home pad 6,000 (6x); home flying 16,000 (5x); home orbit 40,000 (5x); first moon orbit, 2 stars 2 x 40,000 x 1.25 = 100,000 (4.5x); first moon landed 150,000 (4x to 6x).

### 4.3 Science (any result at a body)

| Case | Pay today | Cost [H] | Ratio |
|---|---|---|---|
| Home surface (pad) | 9,000 + 22,000 = 31,000 (+3 science) | 1,000 | 31x |
| Home space | 31,000 | 3,000 | 10x |
| First moon surface, 2 stars | 93,000 (+9 science) | 25,000 | 3.7x |
| Far ice dwarf surface, 3 stars | 9,000 x 20 + 22,000 x 20 = 620,000 (+60 science) | 120,000+ | 5x |

Problem: it completes on any one result in the scope (`OnScience(body, scope)` marks the parameter on any transmitted or recovered result, one thermometer is enough), scope is only space or surface, and the home surface is the pad.

Proposed [H]: require `R` results (stars 1 / 2 / 3), each of a different experiment. `reward = body factor x (14,000 + 8,000 x R) x scope factor`, scope factor: home surface 0.15, home space 0.5, other space 1.0, other surface 1.5. Examples: home pad R=1: 3,300; home space R=2: 15,000; first moon surface R=2: 2 x 30,000 x 1.5 = 90,000 (3.6x); far ice dwarf space R=3: 10 x 38,000 = 380,000 (4.2x). Science reward = 0.1 x science banked from the results (the experiments pay themselves).

### 4.4 Satellite

| Case | Pay today | Cost [H] | Ratio |
|---|---|---|---|
| Home orbit, 1 star (home x2 funds) | 32,000 + 82,000 = 114,000 | 8,000 | 14x |
| First moon orbit, 2 stars (factor 2, no home multiplier) | 16,000 x 3 + 41,000 x 3 = 171,000 | 22,000 | 7.8x |
| Home polar orbit | same as equatorial 114,000 | 10,000 | 11x |
| Far ice dwarf orbit, 3 stars | 16,000 x 20 + 41,000 x 20 = 1.14 M | 90,000 | 12.7x |

Problem: the home multiplier (x2) makes a home orbit pay the same as a first-moon orbit at the same star level (about 2.5x the cost); polar costs more dv at no extra pay; the install's synchronous / stationary / Molniya multipliers (x1.1 to x1.2) are never used because the generator only makes equatorial, polar and specific orbits.

Proposed [H]: `reward = body factor x 40,000 x orbit factor`, no home multiplier; orbit factor: equatorial 1.0, polar 1.3, specific 1.4, synchronous or stationary 1.8; stars add the extra-part request (+10,000 x factor per request). Examples: home equatorial 40,000 (5x), home polar 52,000, home stationary 72,000 (cost 12,000, 6x); first moon equatorial 80,000 (3.6x), far ice dwarf 400,000 (4.4x).

### 4.5 Progression milestones and the explore chain (one-time per step)

| Case | Pay today (total) | Cost [H] | Ratio |
|---|---|---|---|
| Launch (home, flying) | 80,000 | 1,000 | 80x |
| Reach space | 80,000 | 3,000 | 27x |
| Home orbit | 80,000 | 8,000 | 10x |
| First moon flyby / orbit / land | 160,000 each | 18,000 / 22,000 / 25,000 probe | 8.9x / 7.3x / 6.4x |
| Far ice dwarf flyby / orbit / land | 800,000 each | 80,000 / 90,000 / 120,000 | 10x / 8.9x / 6.7x |

Problem: launch, space and orbit pay the same 80,000, and flyby = orbit = landing at every body (a landing costs ~1.5x to 2.5x a flyby, a crewed return more). Only one-time, so it is a start-up grant rather than a farm, but the first three steps are 10x to 80x.

Proposed [H]: `reward = body factor x 50,000 x goal factor`, goal factor: launch 0.15, space 0.6, splashdown 0.5, flyby 0.7, orbit 1.0, landing 2.5. Examples: launch 7,500; space 30,000; home orbit 50,000 (6x); first moon flyby 70,000 (3.9x), orbit 100,000 (4.5x), landing 250,000 (10x probe, 6x crew); far ice dwarf flyby 350,000, orbit 500,000, landing 1.25 M (5x to 10x). Total payout across the whole chain stays about the same, shifted to landings.

### 4.6 Flag

| Case | Pay today | Cost [H] | Ratio |
|---|---|---|---|
| Home pad flag (once) | 23,000 + 58,000 = 81,000 | 1,000 to 1,500 | 54x to 80x |
| First moon, 2 stars minimum | 34,500 + 87,000 x ... = 69,000 + 174,000 = 243,000 | landing 25,000 to 40,000 (flag adds ~0) | 6x to 10x |
| Far ice dwarf, 2 to 3 stars | 20 x 81,000 = 1.6 M (3 stars) | 120,000 to 250,000 | 6x to 13x |

Problem: the flag needs a landing, which already pays the landing milestone, so the flag is a bonus on top; the home flag is nearly free but pays 81,000. Non-home flags are never 1 star (minimum 2).

Proposed [H]: `reward = body factor x 40,000 x place factor`, place factor: home 0.25, elsewhere 1.0 (the landing itself is paid by the milestone). Examples: home 10,000; first moon 80,000; far ice dwarf 400,000.

### 4.7 Rescue and part recovery

| Case | Pay today | Cost [H] | Ratio |
|---|---|---|---|
| Person in home orbit (1 star) | 26,000 + 66,000 = 92,000 | 12,000 (orbit + rendezvous + return) | 7.7x |
| Person in first moon orbit (2 stars) | 138,000 x 2 = 276,000 | 30,000 | 9x |
| Part on the first moon surface, 2 stars (land and return home) | 276,000 | 60,000 to 80,000 (landing + ascent + return) | 3.5x to 4.6x |
| Compound (person + part) in far orbit, 3 stars (x1.5) | 92,000 x 10 x 2 x 1.5 = 2.76 M | 90,000 + grapple 1,000 + rendezvous | ~25x |
| Part on far ice dwarf surface, 3 stars | 1.84 M | 250,000+ | 7x |

Problem: a landed recovery (land, ascend, return home) costs 2x to 3x an orbit rescue but pays the same; compound orbit pays x1.5 for the same trip plus one grab; the stars add x1.5 / x2 with no extra job.

Proposed [H]: `reward = body factor x 40,000 x goal factor`, goal factor: person in orbit 1.0, part in orbit 1.0, person or part on the surface 2.5 (ascent included), compound +0.5; stars set only the count of things to bring back (1, 2, 3 items: x (1 + 0.5 x (n - 1))). Examples: home orbit person 40,000 (3.3x); first moon orbit 80,000; first moon surface part 200,000 (3x); far orbit compound 10 x 40,000 x 1.5 = 600,000.

### 4.8 Station

| Case | Pay today | Cost [H] | Ratio |
|---|---|---|---|
| Home orbit, 2 crew, 1 capability, 1 star | 32,000 + 83,000 = 115,000 | 18,000 | 6.4x |
| Home orbit, 6 crew, 3 capabilities, 3 stars | 230,000 | 50,000 | 4.6x |
| First moon, 4 crew, 2 caps, 2 stars | 345,000 | 60,000 | 5.8x |
| Far ice dwarf, 6 crew, 3 caps, 3 stars | 2.3 M | 500,000 | 4.6x |

Problem: mild. Stars pay x1.5 / x2 while crew goes 2 / 4 / 6 and capabilities 1 / 2 / 3 (effort rises roughly 3x), and the optional part/resource request adds x1.15 or more at random.

Proposed [H]: `reward = body factor x (20,000 + 10,000 x crew + 8,000 x capabilities)`. Examples: home 2 crew 1 cap 48,000 (2.7x; leaves the first station cheap to attempt, raise to 30,000 + ... if it feels low); home 6 crew 3 caps 104,000 (2.1x); first moon 4 crew 2 caps: 2 x 76,000 = 152,000 (2.5x). **Ratio falls under 3x: if you want 5x, add a station-size base 40,000 (home 2/1: 68,000; 6/3: 124,000).** Keep this type low priority.

### 4.9 Base (outpost)

| Case | Pay today | Cost [H] | Ratio |
|---|---|---|---|
| First moon, 2 crew, 1 cap, 1 star | 36,000 x 2 + 91,000 x 2 = 254,000 | 60,000 | 4.2x |
| First moon, 6 crew, 3 caps, 3 stars | 508,000 | 150,000 | 3.4x |
| Far ice dwarf, 6 crew, 3 caps, 3 stars | 2.54 M | 600,000 | 4.2x |

Problem: none severe. Landing is not in the pricing, but the base factor already carries it. A base never at home is correct.

Proposed [H]: `reward = body factor x 2.5 x (20,000 + 6,000 x crew + 5,000 x capabilities)`. First moon 2 crew 1 cap: 2 x 2.5 x 37,000 = 185,000 (3x); 6 crew 3 caps: 2 x 2.5 x 71,000 = 355,000 (2.4x). Leave at today's value unless the station rule above changes; keep the relation base = 2.5 x station for the same crew.

## 5. Summary table

| Rank | Type | Worst case today | Fix |
|---|---|---|---|
| 1 | Survey | 5.2 M for ~250,000 (far, 3 precise, 3 stars); 36x at home; waypoint adds 15% | pay per waypoint x distance factor |
| 2 | Test | pad pays like orbit: 63,000 for ~1,000 (63x) | situation factor 0.15 to 1.5 |
| 3 | Science | 31,000 for a thermometer on the pad (31x), one result completes it | R results, scope factor |
| 4 | Satellite | home = first moon (114,000 for 8,000 vs 22,000); polar free | drop home x2, orbit factor |
| 5 | Milestones | launch 80,000 for ~1,000 (80x); flyby = orbit = land | goal factor |
| 6 | Flag | home flag 81,000 for ~1,000 | place factor |
| 7 | Rescue | landed recovery = orbit rescue; stars x2 with same job | goal factor, items count |
| 8 | Station, Base | 2.4x to 6x, roughly OK | optional |

Shared change that fixes most of it: add a **goal factor** (pad 0.15, hop 0.6, flyby 0.7, orbit 1.0, landing 2.5, as in tourism) next to the body factor in `ContractGenerator.Rewards`, and let stars set the *count* of things (waypoints, results, items, crew), not a free multiplier. The prestige tables (1 / 1.5 / 2) are a stand-in anyway (ContractTuning, [H]).

## 6. New type: field research (our own design, not in the original) [H]

Idea: "gather N science from biome B, in situation S, on body X", offered only for subjects the player has not collected yet, so contracts steer exploration.

**Subjects.** A subject = experiment x body x situation x biome (docs/33; the six situations landed, splashed, flying low/high, in space low/high; experiment masks `situationMask` and `biomeMask`; `requireAtmosphere`). The science archive (`BuildScienceArchive`) lists only subjects already met, so the generator cannot read its candidates from the archive rows. It enumerates them from the experiment definitions and body biome maps, then drops every subject the ledger (`ScienceLedger`) already holds a result for. The ledger is the "not collected" test.

**Picking targets (unexplored, reachable now).** A subject is a candidate when all hold:
1. its experiment's part is unlocked in the tech tree (and a crew member exists, for crew or EVA experiments);
2. body and situation reachable by the same test the tests/science types use (`SituationReachable`: orbit, flyby, land milestone reached; home needs only the "Space" milestone for space, none for pad);
3. building levels allow it: whatever the game already gates (EVA, flags, recovery) is read from the existing rules, nothing new is invented; biome must be one the vessel can get to (landed biomes need a landing at that body; at home, biomes beyond walking from the launch site count as travel);
4. no result for this subject in the ledger and none carried unbanked on a vessel at offer time.
Choose body weighted by (unexplored subject count) x (1 if the body was reached recently, 0.3 otherwise), situation and biome at random among that body's candidates, then up to R distinct experiments of the biome.

**Stars set the size.** R = the number of different experiments to bring: 1 star R=1, 2 stars R=2, 3 stars R=3 (never more than the subject has candidates; fewer candidates lowers the star level). N, the science to gain = 0.8 x the sum of the value estimates of the R cheapest of those subjects (`ScienceValueEstimate`: base x situation multiplier x body slot). N is shown in the text and is the completion goal, so the body's science multipliers already feed N; **funds therefore use R and the body factor, not N** (no double scaling).

**Reward (tourism style).** `funds = body factor x (10,000 + 6,000 x R) x situation factor`, situation factor: flying low 0.6, flying high 0.7, in space low 1.0 (orbit), in space high 0.9, splashed 1.5, landed 2.5 (home landed 0.8: the home biomes need travel, not a landing). Advance 40% of funds, failure funds 0, reputation `3 x R x sqrt(body factor)` rounded, no science bonus (the experiments pay their own science).

| Example | Funds | Cost [H] | Ratio |
|---|---|---|---|
| Home, flying high, R=1 (1 star) | 1 x 16,000 x 0.7 = 11,200 | plane, 3,000 | 3.7x |
| Home, landed in a far biome, R=1 | 12,800 | rover, 2,500 | 5x |
| First moon, in space low, R=2 (2 stars) | 2 x 22,000 x 1.0 = 44,000 | orbit probe, 22,000 | 2x (low, see note) |
| First moon, landed, R=2 | 2 x 22,000 x 2.5 = 110,000 | probe lander, 25,000 | 4.4x |
| Planet (factor 5), landed, R=3 (3 stars) | 5 x 28,000 x 2.5 = 350,000 | probe lander, 70,000 | 5x |
| Far ice dwarf, in space low, R=3 | 10 x 28,000 x 1.0 = 280,000 | orbit probe, 90,000 | 3.1x |

Note: orbit and flyby are cheap compared with the landing already paid by the milestone; the contract is on top of that and the science itself pays. If the low rows feel thin, raise the 10,000 base to 14,000.

**How many at once.** At most 2 offers of this type out of the ~10 in Mission Control (`MaxOffersPerType` is 3 now: set this type's cap to 2); never two for the same body+situation; at most one per star level; an offer is withdrawn when its subjects are collected by other means (all of them), or shrunk (R down, star down) when only some are. The type is silent while nothing is unexplored or no experiment part is unlocked. Expiry 30 days, deadline 200 days, no failure funds, declining costs nothing.

**Completion.** The contract tracks the ledger (not data held): from acceptance, every `Transmitted` or `Recovered` (or lab-recovered) event for a subject of the contract adds the amount actually credited (a transmission counts at its transmit scalar, a recovery at full value; diminishing returns apply as for any result). The contract completes when each of the R experiments has banked a result at that body, situation and biome *and* the banked sum reaches N. Because the subjects were uncollected at offer time, earlier data cannot satisfy it; collected-but-unbanked data counts when it is banked after acceptance. The engine hook already exists: `OnScienceForContracts` receives `ScienceEvent` with experiment id, body, situation and subject id, so the contract needs the biome (the event's subject id carries it) added to `OnScience`'s signature.

## 7. Open points [H]

- Costs assume expendable launches; with recovery refunds ratios rise (more of the mid-range is repaid).
- Numbers are before the difficulty funds multiplier; if the default is above 1 the ratios scale with it.
- The body factor is the recovery slot; if the owner prefers a different curve (for example 1 / 2 / 4 / 8) change it once in `ContractBodyInfo.RewardFactor`'s source, every type follows.

## Owner principles for the rebalance (2026-10-29)

- **No "science data from the surface of" the home body (owner, 2026-10-30).** The collect-science contract that asks for
  data from the surface of a body is too easy on the home body (a thermometer on the pad); do not offer it for the home
  body's surface. Other situations at home and other bodies' surfaces stay.

- **Survey waypoints must give science (owner, 2026-10-30).** Today a survey waypoint is placed at random and ignores
  what the player has collected, so its experiment often yields nothing. It need not favour new biomes, but each
  waypoint's request must leave science above zero: pick the place and the instrument(s) so at least one requested
  experiment's subject there (body, situation, biome) still has science left in the ledger; with several instruments
  in one request, prefer places where the set still pays. Fall back to random only when nothing pays.

- **Price time and risk, not only part cost.** A waypoint is reached by rocket (hard to hit the spot) or plane (slow to
  get there): a far waypoint pays for the hours, not the fuel. Far bodies carry the risk of too little delta-v or a
  staging mistake: their factor rewards the risk, not just the cost.
- **Push the player outward.** Home-body contracts are the grind that buys the parts; the money and reputation that
  matter are further away. Raise far rewards steeply, keep home rewards modest. (Owner: most players never leave the home
  body's sphere of influence on purpose.)
- **Price each body by its own difficulty, not by the install's recovery slot.** The slot groups bodies (several planets
  share one factor), but the fourth planet is easy (low gravity, an atmosphere for chutes) while the second planet's
  landing is easy and its return brutal. Proposal: a per-body difficulty computed from the body data in the sim, in three
  parts a contract picks by its goal: reach (transfer and capture delta-v from the home orbit), land (descent delta-v,
  less with an atmosphere usable for chutes), return (ascent delta-v from the surface, more with a thick atmosphere and
  high gravity). Each mapped to a reward factor that climbs steeply with delta-v (outward push above).
- **Rescue vs part recovery (owner play-test).** A person rescue inside the home body's sphere of influence is roughly
  balanced (the player also gains a crew member). Part recovery is a struggle for its pay: it needs a rendezvous, a grab
  or docking (or a claw), and a return with the extra mass, for no crew. Raise it clearly above rescue at the same
  place, with a landed-part factor on top.
- **Stations and bases are not "roughly fine" (owner).** Their requirements include stored fuel, and fuel is heavy: a
  station asking for thousands of units means a heavy lift or several docking flights. Price the requirements, not just
  the place: add a term per tonne of required resources (and per required capacity: crew seats, docking ports, lab,
  power), times the place's reach factor, so a fuel depot around a far moon pays far more than an empty can in home orbit.
