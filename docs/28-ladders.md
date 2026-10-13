# Ladders -- the `Ladder` object tag, its collider chunks, telescopic ladders, and where the stock craft have them

**Status:** draft 1 (2026-10-13, plan 214 M1). Census of what the shipped models and configs say about climbable geometry.
The rules a simulation applies on top (reach, climb speed, transfer gap, what a jump does) are chosen in plan 214 and are `[H]`
there until a reference reading agrees; they are not specified here.
**Derived from:** the bytes of the **702** `.mu` models under `GameData` (all 702 extracted, 6,296 objects), the **516** part configs
under `GameData` (0 parse errors), `PartDatabase.cfg` (cube labels) and the **59** stock `.craft` files under `Ships/VAB` and
`Ships/SPH`, read by `tests/Periapsis.Data.Tests/LadderCensus214Tests.cs` (corpus path found by `KspCorpus`, never hardcoded). Rerun:
`dotnet test tests/Periapsis.Data.Tests --filter LadderCensus214Tests --logger "console;verbosity=detailed"`.
**Deliberately not consulted:** the game's own loader, assemblies and decompiled source. Everything below is file bytes and counts.
Tag, module and key names are data literals a loader must byte-match and appear in backticks only.

Companion to `02` §5.1 (the tag-24 string) and §8.8 (the chunk size table), `14` §7.21 (the same three primitive layouts as scene
components), `21` (part animation) and `23` (frames).

## 1. Denominators

| Thing | Count |
|---|---|
| `.mu` models extracted | **702** of 702 |
| Objects in them | 6,296 |
| Tag-24 strings | `Untagged` 6,012; `NoAttach` 112; `Icon_Hidden` 86; `Ladder` **36**; `Airlock` 33; `Drag_Hidden` 14; `Icon_Only` 3 |
| `Ladder`-tagged objects | **36** in **24** of 702 models |
| An independent byte scan (tag word `18 00 00 00`, string length 6, `Ladder`) | **36** in **24** models: the tree reader and the scan agree `[C]` |
| Parts whose model has ladder objects | **26** of 516 (3 of them, `kv1Pod` / `kv2Pod` / `kv3Pod`, share one model); 2 are under a deprecated folder |
| Ladder boxes across those parts | **38** (36 objects; the one model three parts share counts three times) |
| Parts with the `RetractableLadder` module | **2** of 516 (`telescopicLadder`, `telescopicLadderBay`) |
| Stock craft parsed | 59 of 59; **42** have at least one part with a ladder; ladder parts per craft: 0 x17, 1 x21, 2 x15, 3 x2, 4 x1, 5 x2, 6 x1 |

**Correction to `02` §5.1.** That table said `Ladder` x57 and gave a three-value vocabulary. Neither count can be reproduced: the
tree reader and an independent byte scan both find **36**, and the vocabulary has seven strings (above). The cause of the old
figures was not established. `02` §5.1 now carries the measured table.

## 2. The collider chunks `[C]`

Every `Ladder` object carries **exactly one** small collider chunk and nothing else geometric: no render mesh, no collision mesh (tag 25),
no tag-6 box, all 36 active, layer **21** on all 36. The chunk is one of three fixed-size kinds. Sizes include the tag word; the first
payload byte is `1` on all 36 ladder chunks (and `0` on 401 of the 496 other such chunks, `1` on 95), so it is a boolean that ladders always
set. Which Unity property it is (a trigger flag is the obvious candidate) is `[H]`.

| Tag | Size | Layout after the tag word | Ladder objects |
|---|---|---|---|
| 26 | 21 | byte, `radius`, centre xyz (floats): a **sphere** | 1 |
| 27 | 29 | byte, `radius`, `height` (floats), `direction` (int32), centre xyz: a **capsule** | 21 |
| 28 | 29 | byte, size xyz, centre xyz (floats): a **box** | 14 |

The three layouts are the ones `14` §7.21 found for the same primitives as scene components, minus that format's 28-byte component prefix.
Falsification run over **every** tag-26 to 28 chunk in the corpus, not only the ladders': **532** chunks; the sphere layout fits **63 of 63**
(finite, positive radius), the capsule layout **90 of 90** (finite, positive radius and height, direction in 0 to 2; directions 0 x9, 1 x58,
2 x23), the box layout **379 of 379** (finite, positive size). A wrong layout would put non-finite or negative values in these fields.

The model reader used to skip tag 24's string and these chunks. It now keeps the string and layer and the payload bytes on the object.

## 3. Geometry and the climb axis

A collider's numbers are in the object's local space. Carried to the part frame through the object's chain of position, rotation and scale (the
model root's own position dropped, its rotation and scale kept, then the part's model scale) and the model-to-body basis `(x, y, z)` to `(x, -z, y)`
(`23` §1, the same chain the RCS nozzle positions use), each is an oriented box.

**The climb axis is the object's local Y `[P]`, not its longest side.** Capsule direction is Y on **21 of 21** ladder capsules. For the 14 boxes, local Y
is strictly the longest side on **12**, tied with another side on **1** (the inflatable airlock's 0.65 x 0.65 x 0.25) and not the longest on **1**
(the radial ladder: 0.55 x 0.45 x 0.33 before the node's 0.85 scale along X, so 0.47 against 0.45 after it). A longest-axis rule would turn two of 36
the wrong way. `[P]` because it fits every ladder and no reference reading of which way a climber moves was taken.

Node scales are not all 1: **5 of 36** ladder nodes are scaled, all five non-uniformly. The collider's size is scaled with the node.

The sphere is a single grab point (the bottom step of one cockpit's two-piece ladder): its box is a cube of its radius.

## 4. Ladders that touch `[H]`

Parts with more than one ladder box, and the smallest gap between an end of one box's axis and an end of another's (metres):

| Part | Boxes | Smallest end-to-end gap |
|---|---|---|
| `mk2Cockpit_Standard` | top part, bottom part (sphere) | **0.133** |
| `Mark2Cockpit` | top, bottom | **0.303** |
| `crewCabin` | 3 | 0.357, 0.376, 0.491 |
| `mk2Cockpit_Inline` | 2 | 1.086 |
| `mk2LanderCabin_v2` | 2 | 1.313 |
| `mk3CrewCabin` | 4 | 1.771 to 4.124 |
| `mk3Cockpit_Shuttle` | 3 | 2.021 to 3.617 |
| `Large_Crewed_Lab` | 2 | 3.0 |

Two parts are built as a two-piece ladder (names say top and bottom): the pairs at 0.133 and 0.303. Every other pair is at 0.357 m or more. A rule
that continues a climb onto a ladder whose end is within some gap therefore has a clean choice between 0.303 and 0.357: plan 214 uses **0.33 m**.

## 5. Telescopic ladders `[C]` unless marked

Both carry `MODULE { name = RetractableLadder }` with `ladderColliderName = ladderCollider`, `ladderRetractAnimationName = Retract` and
`ladderAnimationRootName` (`TelusBay`, `Telescopic ladder`). The collider object named is the model's `Ladder` object (a capsule along Y, half length
0.97 and 1.675 m). Neither part's `Retract` clip (6.63 s and 7.3 s, 140 and 240 curves) has a curve targeting the collider object: **the collider does
not move with the animation**, so the box in the file is the same retracted or extended, and whether it may be used is a state, not geometry.

**Which end of the clip is extended `[P]`.** The clip is named for retracting and the segment offsets shrink along it (the first nested segment's offset
along its axis is 0.441 at time 0 and 0.207 at the end, the next ones 0.256 to 0.037, 0.334 to 0.04, ...), so time 0 is the extended pose and the end is
retracted. A deploy fraction `f` toward extended therefore plays the clip at time `(1 - f) x duration`, the same mapping a wheel clip named for stowing
gets (`21` §3.3, deployed position 0).

**Saved state `[C]`.** A craft saves the module as `StateName = Extended | Retracted` (23 blocks in the stock craft: **Retracted x20, Extended x3**),
`isEnabled = True`, `stagingEnabled = True`. Both parts have `A` and `B` drag cubes; which is extended was not measured here.

## 6. Where the stock craft have them

Craft with at least one ladder part: 42 of 59. Part counts across them: `Mark2Cockpit` 11, `Mark1Cockpit` 8, `mk1pod_v2` 7, `ladder1` (the radial ladder) 6,
`telescopicLadder` 15, `telescopicLadderBay` 8, `mk1-3pod` 4, `mk3Cockpit_Shuttle` 4, `mk2CrewCabin` 4, `mk2Cockpit_Standard` 3, `mk3CrewCabin` 3,
`mk2LanderCabin_v2` 2, `crewCabin` 1, `landerCabinSmall` 1.

Height of each ladder's lower end above the lowest part box of its craft, craft sitting upright (a coarse estimate: the part's first drag cube as its
extent, the stack axis as up). Ladders within about a metre of the ground: the two `telescopicLadder` parts of the stock craft *Crater Crawler* (**0.1 m**, a
2 m ladder), the `telescopicLadderBay` of *Super-Heavy Lander* (**0.2 m**, 3.3 m tall), and the telescopic ladders under several plane cockpits
(-0.5 to 0.0 m). Everything else is on a pod or cabin well above reach from the ground (1 m and up).

## 7. What this does not settle

- Which Unity property the first payload byte is (§2).
- Which way a climber faces and how they move: nothing in the files says. Plan 214 stands them on the side they approached from, facing the box.
- Whether a retracted telescopic ladder's collider is simply disabled or absent: the file has the box either way (§5).
- The `A`/`B` drag cubes of the telescopic ladders against the animation (§5).
