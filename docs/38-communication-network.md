# 38 - Communication network data: antennas, ground stations and the DSN

**Status:** antenna census and ground stations `[C]`; combination rule, defaults, DSN powers, and (plan 428, commnet steps 03 and 04) the link range and signal formulas and the occlusion margin `[H]` or not recorded (the owner items in sections 6 and 7). Plan 425 (steps 01 and 02), plan 428 (steps 03 and 04). Roadmap: [`plans/commnet/README.md`](plans/commnet/README.md).

**Provenance.** Every figure below was read from the install's bytes: the part configs (`ModuleDataTransmitter`) and the scene file's placed objects (`sharedassets9.assets`, `docs/17`). The install's own strings (station names) are read at run time and shown, never written into project text. Values the install does not hold are `[H]` and sit in one table (`CommNetTuning`), or are not recorded at all.

## 1. The antenna census `[C]`

Over every part directory the game loads (`Squad/Parts` 358 parts, `SquadExpansion/MakingHistory/Parts`, `SquadExpansion/Serenity/Parts`: 489 parts in all; the `zDeprecated` folder holds 7 more blocks and is never loaded). Test: `CommNetData425Tests` (Data).

| Item | Count | Of |
|---|---|---|
| `ModuleDataTransmitter` blocks | 42 | 489 parts |
| parts with such a block | 42 | 489 parts (no part has two) |
| `antennaType` INTERNAL / RELAY / DIRECT | 31 / 6 / 5 | 42 blocks; no other text |
| `requiredResource` | ElectricCharge | 42 of 42 |
| `packetResourceCost` (distinct values) | 12, 18, 20, 24 | 42 |
| `packetSize` (Mits) | 1, 2, 3, 4 | 42 |
| `antennaCombinable` stated | 11 (10 True, 1 False), none of them internal | 42 |
| `antennaCombinableExponent` stated | 1 (value 1) | 42 |
| `packetFloor`, `packetCeiling` stated | 31 each | 42 |
| `optimumRange` above 0 | 31 | 42 |
| `DeployFxModules` stated | 6 (the deployable antennas) | 42 |
| keys the reader does not consume | 0 | all keys and child nodes of the 42 blocks |

`antennaPower` (metres): every internal antenna 5,000; direct 500,000 (x2), 2,000,000,000, 15,000,000,000, 100,000,000,000; relay 5,000,000 (x2), 2,000,000,000 (x2), 15,000,000,000, 100,000,000,000.

Command parts: 30 parts carry `ModuleCommand`; 29 have an internal antenna and one (a probe) has a relay one, so **every command part has an antenna of its own** and no part is given a minimal one. Two non-command parts (a crew cabin, a service module) also carry an internal antenna. The six deployable antennas carry `ModuleDeployableAntenna` with an animation; the other relay and direct antennas (the surface antenna, the big relays) are always out.

## 2. What a vessel's antennas add up to `[H]` (VERIFY)

`AntennaCombination.Combine` (sim) holds the one rule, swappable:

1. Antennas of a type form a group; internal, direct and relay are separate groups (the install does not say how they interact; step 03 decides which group a link uses).
2. In a group the combinable antennas form a set with strongest power P and sum S; the set's power is P x (S / P)^e, e the strongest member's exponent (a plain sum for e = 1). A non-combinable antenna never adds and stands alone. The group's power is the best of the set and the single non-combinable ones.
3. A retracted deployable antenna works not at all; an antenna of a part that does not deploy always works.
4. A combinable flag or exponent the config does not state takes the tuning table's default: not combinable, exponent 1 (`CommNetTuning`, both `[H]`). The install states the flag on 11 of 42 blocks and the exponent on 1.

## 3. Ground stations `[C]` (positions), power not recorded

`GroundStationCatalogue` reads them from the scene file: five placed objects named as a dish, each with a stored latitude, longitude and altitude (`docs/17` section 4.3: all five at two-decimal coordinates, altitude 0, all on the home body) and a name string (`docs/17` section 2.3), paired with the name by the owning object's id; and the space centre object, whose `CommNetNode` child sits 20 m above its origin (`docs/17` section 2.2). So there are **6 stations**: the home and 5 remote ones. `GroundStationSet.FromInstall` places the home through the space centre's own frame (`SurfaceObjectFrames`), at a latitude and longitude 0.04 degrees from the pad constants, with the node's 20 m on top of the ground height (the datum when no sampler is given: the session passes none, so the home's height is the node's 20 m above the datum plus the object's own radial offset, 23.1 m in total; only the occlusion step reads it). A remote station keeps the stored altitude (0) `[H: above the datum or the ground is not stated; it matters only to occlusion]`.

Every station is a relay and is connected to home by definition. `GroundStation.InertialPosition(body, ut)` turns the body-fixed position by the body's rotation angle, the arithmetic the space centre uses (tests: a station returns after a rotation, keeps its radius, and its position is hand-solved at a sixth of a rotation).

The save files of the install carry `CommNetParams` (`enableGroundStations`, `DSNModifier`, `rangeModifier`, occlusion multipliers) and no station list; `enableGroundStations` and `DSNModifier` are game options for step 08 (`GroundStationSet.Active(includeRemote)` and the multiplier of `DsnPowerRules.StationPower` are their hooks).

## 4. The DSN power `[none]`

The tracking station's three levels each list a "Max DSN Power" stat (`docs/17` section 5.4); the number is in no file of the install and not on the wiki pages plan 423 used. The antenna tooltip texts say each antenna's range is shown "vs L1 DSN", "vs L2 DSN" and "vs L3 DSN", so the original has three powers. They are the limits table's `dsnPower` rows (`FacilityLimitsTable`, empty): a limits text line `TrackingStation 2 dsnPower <metres>` records one. Until then the readout says "not recorded". In a game without facility levels (sandbox, science) the top level applies `[H]` (step 08 may add an option).

## 5. The readout

The debug window (Alt+F12) has a *Communication* section: the active craft's antenna power by type (`direct 1 Mm (2 antennas, 2 combine) | relay 100 Gm (3 antennas, 3 combine) | internal 5 km`), each antenna (retracted ones marked), the DSN power at the tracking station's level and the stations. `DemoFreePlaySession.CommNetReadout` builds the lines; the harness `deploy-debug` reads them on the pad.

## 6. Owner observations needed `[VERIFY]`

1. The in-game combined range for 1, 2 and 3 identical antennas, and for a mixed set (settles the rule of section 2 and the default exponent).
2. Whether an antenna that states no `antennaCombinable` combines (the default).
3. The three DSN powers by tracking station level (the "vs L1/L2/L3 DSN" lines of an antenna's tooltip give them as ranges against each).
4. Whether the home space centre is itself a station with the same power as the remote ones, and the remote stations' power at each level.
5. Whether a remote station's altitude 0 is above the datum or the ground.
6. A bare probe core's range (the install gives every command part an antenna, so none is assumed).
7. The three groups' interplay: which group a vessel's link uses (plan 428 chose a rule, section 7 item 4; observations 8 to 12 below settle it).

## 7. The link graph and occlusion `[H]` (VERIFY), plan 428

Nothing in this section is in the install's bytes: the install holds antenna powers (section 1) and station places (section 3), and no range formula, signal curve or occlusion rule. Each rule is the roadmap's candidate, a small function in `LinkMath` or `CommNetwork`, a row in `CommNetTuning` where it has a constant, and every figure in the tests is arithmetic on it. `CommNetwork.Solve` is the pure function; `DemoFreePlaySession.CommNetNow` runs it at most once per game second (`CommNetUpdateSeconds`).

1. **Range:** `sqrt(Pa x Pb)` of the two ends' powers, zero if either has none.
2. **Signal:** linear `1 - d/range`, zero at and beyond the range (`strengthCurve` 1 selects `3x^2 - 2x^3`).
3. **Path strength:** the product of the links (`pathRule` 1: the weakest link); the best path from a vessel to any station, through relay-capable nodes only (a station, or a vessel with an active relay antenna).
4. **Who links:** at least one end a relay; two stations never; a vessel to a station uses its best combined power (internal, direct or relay group); between vessels a relay end uses its relay power and a non-relay end its best; a station uses its own power. So two vessels with only direct antennas never link, a direct vessel reaches a relay vessel, and an internal antenna matters only as part of the best power.
5. **Stations without a recorded DSN power** have none and link with nothing; no craft is connected and the readout says "no DSN power is recorded".
6. **Occlusion:** the segment between the ends is blocked by a body when its closest approach to the body's centre is below `radius + occlusionMarginMetres` (0 m); the sphere for a body an end stands near is shrunk to just under that end's distance from the centre, so a landed craft or a station sees the sky above its horizon and not round the limb. Terrain and atmosphere do not block. A pair's blocked state flips only after the new state held for two solves running.
7. **Report:** `Link: <vessel> -> <relay> -> <station>, 2 hops, signal 62%`, or `<vessel>: no connection (blocked by <body>)`; the other vessels and the counts of links and blocked pairs follow. The debug window's Communication section shows it (Alt+F12).

Tests: `CommNetwork428Tests` (the closed forms: half range gives a signal of 0.5, a chain of two half-range hops 0.25, a circular orbit sees a station on the equator for `acos(R/r)/pi` of the orbit).

**Owner observations needed** (add to section 6):

8. The displayed signal of a craft at a known distance and antenna power from a station (settles the formula and the curve), and at the range edge (does it drop to zero or to a small cut-off).
9. The signal of a craft that reaches a station through one relay (product, minimum or other).
10. Whether a direct antenna reaches a relay vessel, and whether two direct antennas on two craft link.
11. Whether an internal antenna can link a craft to a station or a relay at all, and with what range.
12. The occlusion margin: how far above the limb a craft loses a station; whether terrain or the atmosphere ever matters.
