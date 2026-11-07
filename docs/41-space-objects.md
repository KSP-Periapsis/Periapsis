# Space objects — asteroids and comets

**Status:** draft 2 (2026-11-02; draft 1 2026-10-27; corrections in §3.2, §3.3, new §3.5). What the shipped data says about asteroids and comets: the two part definitions,
the comet generation table, the spawn/discovery scenario nodes, the saved vessel form, the size classes, and the
player-facing modules (grabbing unit, asteroid/comet drill, samples, contracts). **Boundaries, stated plainly:**
(a) **no comet vessel is saved anywhere in the corpus** (0 of 269 space-object vessels), so the saved form of a comet
and every `ModuleComet*` persistent key is unknown; (b) the asteroid **spawn rate, orbit generator and size→mass rule
are not in any data file** — only their outputs (269 saved asteroids) and a handful of tuning keys; (c) the
procedural asteroid meshes named by `prefabBaseURL` are **not present as files** in `GameData`.
**Derived from:** reference install `GameData/` (`.cfg` and `.mission` files; whole tree searched for the strings in
§0) and all **75** `.sfs` files under `saves/`. Reference install Steam build `03190`.
**Deliberately not consulted:** the game's own code, its assemblies, any decompiled source, and the reconstruction.
Module and key names below are byte-matched literals; what a module *does* is labelled `[P]`/`[H]` unless a key's
own shipped comment or localised text states it.
**Tools:** `analysis-tools/spaceobjects/census.py` (scenarios, vessel keys, DISCOVERY, modules, orbits, repeat
sightings), `census_detail1.py` (per-file listing, expiry margin, spawn-timer margin), `census_detail2.py` (unique
objects, repeat-sighting comparison). Each takes the install root as its only argument.

Companion to `25` (resource harvesting — drills, ore), `36` (contracts), `01` (container format, `.sfs` structure), `09` (orbit elements in `ORBIT`), `15` (body data; the home
body's semi-major axis used for the ratios in §4.3) and the Periapsis backlog item *asteroid-comet-vessels*.

---

## 0. Where the data is

Search for `asteroid|comet|sentinel|spaceobject|discover|grapple|potato` (case-insensitive) over every `.cfg` in
`GameData`, excluding localisation:

| File | What it holds |
|---|---|
| `Squad/Parts/Misc/PotatoRoid/part.cfg` | the asteroid part (§1) |
| `Squad/Parts/Misc/PotatoComet/part.cfg` | the comet part (§1) |
| `Squad/Resources/CometDefs.cfg` | `SPACEOBJECTS_LIMITS`, `COMET_MANAGER`, 4 × `COMET_ORBIT_TYPE` (§2) |
| `Squad/Parts/Resources/MiniDrill/MiniDrill.cfg`, `RadialDrill/RadialDrill.cfg` | `ModuleAsteroidDrill` + `ModuleCometDrill` (§6.2) |
| `Squad/Parts/Utility/GrapplingDevice/part.cfg`, `smallClaw/smallClaw.cfg` (+ one deprecated copy) | `ModuleGrappleNode` (§6.1) |
| `Squad/Resources/ScienceDefs.cfg` | `asteroidSample`, 4 × `cometSample_*` (§6.3) |
| `Squad/Contracts/Contracts.cfg` | `ARM`, `Sentinel`, `CometDetection`, `CometSample`, station `*Asteroid*` keys (§6.4) |
| `SquadExpansion/MakingHistory/Nodes/CreateAsteroid.cfg`, `CreateComet.cfg` | mission-editor spawn nodes (§2.5) |
| `Squad/Missions/ESA-Rosetta/persistent.mission` | the only saved comet *parameters* in the corpus (§2.5) |

**Negative results [C]:** `PA_A`/`Procedural/PA` occurs in **0** `GameData` files (§3.4); `ModuleComet`,
`ModuleCometInfo`, `ModuleCometResource` occur in **0 of 75** saves; no `.cfg` defines a spawn interval, an
asteroid orbit range, or a size→mass table for asteroids.

---

## 1. The two part definitions [C]

`PotatoRoid` and `PotatoComet` are **identical except** for: `name`, `mesh` (`PotatoRoid.mu`/`PotatoComet.mu`, though
the folder ships only `Cube.mu` in each — the named mesh does not exist), `title` (asteroid: `#autoLOC_500643`; comet:
the unlocalised literal `A potato like comet`), `tags`, and the three module names (`ModuleAsteroid*` →
`ModuleComet*`). Shared values:

| Key | Value | Note |
|---|---|---|
| `mass` | `150` | placeholder — saved asteroids override it (§3.3) |
| `TechRequired` | `Unresearcheable` | never in the parts list |
| `cost`, `entryCost` | `0` | |
| `category` | `none` | |
| `vesselType` | `SpaceObject` | becomes the saved `VESSEL.type` (§3.1) |
| `attachRules` | `1,1,1,1,1` | |
| `maximum_drag`/`minimum_drag` | `0.2` | |
| `angularDrag` | `1` | |
| `crashTolerance` | `160` | |
| `breakingForce`/`breakingTorque` | `200` | |
| `maxTemp` | `2500` | |
| `explosionPotential` | `1.0` | |
| `skipColliderIgnores` | `True` | |
| `skinInternalConductionMult` | `100` | |
| `skinMassPerArea` | `100` | |

Modules (asteroid / comet names; keys identical):

| Module | Keys |
|---|---|
| `ModuleAsteroid` / `ModuleComet` | `density = 0.03`, `secondaryRate = 0.05` |
| `ModuleAsteroidInfo` / `ModuleCometInfo` | none |
| `ModuleAsteroidResource` / `ModuleCometResource` | `resourceName = Ore`, `lowRange = 80`, `highRange = 95`, `presenceChance = 100` |

- `density = 0.03` — `[H]` tonnes per cubic metre of the generated shape (the part `mass` is 150 regardless).
  §3.3 tests it against the saved masses and it does **not** fit cleanly.
- `secondaryRate` — meaning not stated anywhere `[H]`.
- The comet's resource is `Ore`, **the same as the asteroid's** `[C]` — the data defines no second comet resource.
  The `Matter` value in one save (§3.3) is a legacy asteroid, not a comet.
- `lowRange`/`highRange` 80/95 — `[P]` ore fraction in percent; every saved `displayAbundance` lies in
  0.84–0.89 (4 of 4 distinct objects that carry it, §3.3).

### 1.1 Drag cubes — the TypeA..TypeI table [C]

Both parts carry the **same** `DRAG_CUBE` with nine `cube` lines named `TypeA`…`TypeI` (byte-identical between the
two files except one tab-vs-spaces indent). Each line is 6 × (area, drag, depth) + centre + size (the file's own
comment gives the order). All six faces are equal within a line and the centre is `0,0,0`, so each class reduces to
four numbers:

| Class | area | drag | depth | size (x = y = z) |
|---|---|---|---|---|
| `TypeA` | 0.7536889 | 0.81894 | 1.4443138 | 2.5 |
| `TypeB` | 1.5073778 | 0.85224 | 1.834278526 | 6 |
| `TypeC` | 2.2610667 | 0.9909 | 2.123141286 | 13 |
| `TypeD` | 4.5221334 | 1.344 | 3.89964726 | 20.5 |
| `TypeE` | 7.529352111 | 2.238 | 4.3329414 | 35 |
| `TypeF` | 12.558959321148 | 3.732984 | 7.2273462552 | 58.38 |
| `TypeG` | 20.93159886858 | 6.22164 | 12.045577092 | 97.3 |
| `TypeH` | 34.875958978152 | 10.366416 | 20.0701845648 | 162.12 |
| `TypeI` | 58.12659829692 | 17.27736 | 33.450307608 | 270.2 |

Arithmetic on the table `[C]`: areas A–D are exact multiples 1 : 2 : 3 : 6 of `TypeA`; F/E, G/F, H/G, I/H are each
**1.667** in area, drag (×1.668 then 1.6667), depth and size alike — i.e. F–I were made by scaling E by 5/3 per step,
**linearly in area, not as the square of size**. Area therefore does not equal size² for any class (A: 0.75 vs 6.25).
The table is hand-authored, not derived from geometry `[P]`.

**Which line is used** is not stated in the data. `[P]` it is chosen by the saved size index (§3.2): index 0..8 ↔
`TypeA`..`TypeI`, because the saved index has exactly nine values (0–8, all nine occur) and the localised class
descriptions run A..I (§5). **Unknown:** whether the selected cube is rescaled to the generated mesh.

---

## 2. Spawn and generation settings

### 2.1 `SPACEOBJECTS_LIMITS` (`CometDefs.cfg`) [C]

| Key | Value | Shipped comment |
|---|---|---|
| `homeBodySpawnGroupMinLimit` | 3 | minimum untracked space objects around the home body |
| `homeBodySpawnGroupMaxLimit` | 10 | maximum untracked space objects around the home body |
| `perSentinelSpawnGroupMaxLimit` | 10 | maximum untracked space objects per active sentinel |

"Sentinel" is the infrared-telescope part's survey concept (its experiment `infraredTelescope` exists in
`ScienceDefs.cfg`); the part itself is not in the searched hits by that name `[P]`.

### 2.2 `COMET_MANAGER` [C]

All values are in `CometDefs.cfg` with their own comments; distances are **ratios of the home body's semi-major
axis** per those comments.

| Group | Keys (value) |
|---|---|
| Spawn distance | `minSpawnDistance` 1.5, `maxSpawnDistance` 2.5 — where a comet first appears as untracked |
| Population | `maxCometsPerUntrackedObjects` curve: (10→1), (40→2), (80→3), (140→4), (250→5) comets for a given max-untracked count |
| Spawn chance | `spawnChance` curve over (current comets / max comets): 0→0.1, 0.1→0.1, 0.5→0.065, 1→0 |
| Effect start | `minVFXStartDistance` 1.9, `maxVFXStartDistance` 2.25, `vfxStartDistribution` linear 0→1 |
| Coma | `minComaSizeRatio` 300000, `maxComaSizeRatio` 1200000 (coma radius / nucleus radius), `comaSizeRatioDistribution` S-curve (0,0)(.25,.1)(.5,.5)(.75,.9)(1,1) |
| Tail | `maxTailWidthRatio` 1, `maxIonTailWidthRatio` 0.3 (of coma width), `tailWidthDistribution` flat 1; `minTailLengthRatio` 45, `maxTailLengthRatio` 105 (of coma radius), same S-curve |
| Size vs distance | `vfxSizeFromDistance`, `nearDustVFXSizeFromDistance`, `geyserVFXSizeFromDistance` — 12–13-key falling curves from 1 at 0 to 0 at 1 over the normalised distance to the effect-start distance |
| Geysers | `minGeyserRadiusRatio` 0.1, `maxGeyserRadiusRatio` 5 (per metre of nucleus radius), `geysersRatioDistribution` linear, `geyserVisibleDistance` 150000, `geyserSizeRadiusMultiplier` 0.025 |
| Near dust | `nearDustVisibleRadiusMultiplier` 10, `minNearDustEmitterRadiusRatio` 0.14, `maxNearDustEmitterRadiusRatio` 2 |
| Fade | `atmospherePressureForVFXFade` 0.05 (kPa; comment gives `1 − p / 0.05`), `atmospherePressureFadeDistributionForVFXFade` 7-key curve; `gravityAdditionForVFXFadeStart` 300, `gravityMultiplierForVFXFadeEnd` 100, `gravitySubtractionForVFXFadeEnd` 20 (comment gives the formula: fadeEnd = \|g\|·100 − 20, fadeStart = fadeEnd + 300, strength = (surface speed − fadeEnd)/(fadeStart − fadeEnd)) |
| Load ranges | `vesselRangeOrbitLoadOverride` 150000, `…UnloadOverride` 151000, `…PackOverride` 1100, `…UnpackOverride` 1000 |
| Break-up | `fragmentdynamicPressurekPa` 10, `minFragments` 3, `maxFragments` 5, `minFragmentClassStep` 1, `maxFragmentClassStep` 2, `fragmentInstanceOffset` 2.0, `fragmentAngleVariation` 22.5, `fragmentIgnoreCollisions` 20 (frames), `fragmentMin/MaxPressureModifier` 1.0/6.0, `fragmentMin/MaxSafeTime` 3.0/20.0 |
| Colours | `ionTailColors`: 6 `weightedColor` (RGBA + `chanceWeight` 25,15,15,10,5,5); `ionTailColorP67` one fixed RGBA; `dustTailColors`: 1 colour, weight 5 |

Notes: the "distribution" curves are documented in their own comments as weighting curves for randomisation
(a uniform random number pushed through the curve) `[P]`. `fragmentMin/MaxSafeTime`'s comment is a copy of the
pressure-modifier comment, so its meaning is `[H]` (a time window, by name). `weightedColor` blocks are separated by
`},` — a stray comma the container format must tolerate (`01`).

### 2.3 `COMET_ORBIT_TYPE` × 4 [C]

| `name` | `chanceWeight` | inclination | `peMin`–`peMax` | `apMin`–`apMax` / ecc | class range |
|---|---|---|---|---|---|
| `short` | 50 | 80 %: −15…15°, else 165…180° | 0.1–0.31 | ap 0.83–1.25 | E–F |
| `intermediate` | 40 | 80 %: −40…40°, else 40…180° | 0.068–0.31 | ap 1.25–3.12 | F–H |
| `long` | 9 | 80 %: −40…40°, else 40…180° | 0.1–0.31 | ap 4.16–21 | G–H |
| `interstellar` | 1 | 100 %: −180…180° | 0.2–0.31 | `useEccentricity = true`, ecc 1.01–1.4 | G–I |

Keys: `inclination1Min/Max`, `inclination2Min`, **`inclination2MAx`** (capital A — a literal a loader must match),
`inclination1Chance`, `peMin/Max`, `apMin/Max`, `useEccentricity`, `eccentricityMin/Max`, `minCometClass`,
`maxCometClass` (letters), `chanceWeight`, `displayName`, `description`. `[P]` pe/ap are in the same
home-SMA ratio units as §2.2 (pe 0.068–0.31 and ap 0.83–21 only make sense as ratios). Comet classes run **E..I** only;
no comet is class A–D.

Each type has a matching experiment (§6.3); the `description` texts state the type's origin story only.

### 2.4 Scenario nodes in saves [C over 75 saves]

| `SCENARIO.name` | Files | Keys and their spread |
|---|---|---|
| `SentinelScenario` | 45 | `scene = 7, 8, 5` (45/45); `NextSpawnTime` — always **in the future**: `NextSpawnTime − UT` ranges **626 – 25,626 s** (45/45 positive) |
| `DiscoverableObjects` | 44 | `scene = 7, 8, 5` only — **no other key** |
| `ScenarioDiscoverableObjects` | 14 | `scene`; `lastSeed` (14/14; 0 in one, large 31-bit integers otherwise); `sizeCurve` with the same 4 keys in 14/14: (0,0,1.5,1.5)(0.3,0.45,0.875,0.875)(0.7,0.55,0.875,0.875)(1,1,1.5,1.5); `untrackedIDs`/`discoveredIDs` present and empty in 1 file, absent in 13 |

`ScenarioDiscoverableObjects` and `DiscoverableObjects` never co-occur with each other's role in a way the data
explains; `[P]` they are an older and a newer name for the same scenario (the 14 older-name files are the bundled
`scenarios/`/`training/` saves and one multiplayer save). `sizeCurve` is `[P]` a weighting curve mapping a uniform
random number to a 0–1 size, flat between 0.3 and 0.7 — which concentrates spawned sizes in the middle classes; §3.2's
distribution agrees qualitatively (C+D+E = 103 of 142).

**Not in any save or config:** the asteroid spawn interval (only the next-spawn time is saved), any per-difficulty or
per-body switch for asteroids, any comet-scenario node. Two training saves contain `TutorialAsteroid1/2` scenario
nodes (tutorial scripts, out of scope).

### 2.5 Mission-editor spawn nodes [C]

`CreateAsteroid`/`CreateComet` expose parameters `asteroid`/`comet`, `splashed`, `location`. The one saved instance
(`ESA-Rosetta/persistent.mission`, `ActionCreateComet`) shows the comet parameter set:
`cometName`, `cometSeed`, **`cometradius` = 90**, `cometType = intermediate`, `cometClass = G`, `locationChoice = orbit`,
an `ORBITDATA` (sun-referenced, `SMA` 38,668,386,304, `ECC` 0.7388, `INC` 7.04) and a `LANDEDDATA` alternative. This is
the **only comet in the corpus** and it is a spawn request, not a saved vessel. It confirms three things `[C]`: a comet
is identified by seed + type name + class letter; a class-G comet's nucleus radius is 90 m in this instance; type
names are the `COMET_ORBIT_TYPE.name` values.

---

## 3. Saved asteroid vessels

**269** `VESSEL` nodes with `type = SpaceObject` in **37 of 75** saves; **142** distinct `pid`s. All 269 have exactly
one `PART`, `name = PotatoRoid`; **0** are comets.

### 3.1 Vessel-level keys [C]

| Key | Distribution (of 269) |
|---|---|
| `name` | `Ast. XXX-nnn` form (three capitals, dash, three digits) 269/269 |
| `sit` | `ORBITING` 269 |
| `landed`/`splashed` | `False` 269 |
| `root` | `0` 269 |
| `prst` | `False` 269 |
| `lastUT` | `-1` 256; a real time 9; absent 4 |
| `vesselSpawning` | `True` 191, `False` 7, absent 71 |
| `ctrl` | `False` 268, absent 1 |
| `lct` | equals `DISCOVERY.lastObservedTime` in 258 of 259 where the latter is non-zero |

The `ORBIT` node is an ordinary `09`-style orbit. Repeat sightings: **29** objects appear in two or more saves at
different `UT`; in **29/29** both the orbit elements (including `EPH`, `MNA`) and the `DISCOVERY` node are
byte-identical across saves `[C]` — an unloaded asteroid's state is not re-written as time passes (its position is
computed from fixed elements). No pair in the corpus shows a state change (e.g. untracked → tracked).

### 3.2 `DISCOVERY` node [C]

| Key | Distribution (of 269) |
|---|---|
| `state` | `1` 257, `29` 3, `-1` 9 |
| `lastObservedTime` | a UT; `0` on 10 of 269 sightings: 9 with `state = -1`, 1 with `state = 1` (corrected 2026-11-02, below) |
| `lifetime` | finite (98,196 – 1,708,272 s) 231; `Infinity` 38 |
| `refTime` | `1728000` whenever `lifetime` is finite (231/231); `Infinity` otherwise (38/38) |
| `size` | 0..8, all nine occur (by sighting: 0:41, 1:16, 2:51, 3:40, 4:60, 5:11, 6:18, 7:23, 8:9; by distinct object: 18, 10, 44, 24, 35, 2, 3, 4, 2) |

Relations:

- `lifetime ≤ refTime` in 231/231 finite cases `[C]`. `refTime` 1,728,000 s is 80 six-hour days. `[P]` `lifetime`
  is the object's random lifespan drawn below a fixed ceiling `refTime`, counted from `lastObservedTime`.
- `lastObservedTime + lifetime − UT` is **positive in 231/231** (minimum 29,488 s, median 752,715 s) `[C]`: no save
  contains an object past its lifetime. `[P]` an untracked object is removed when the lifetime runs out; tracking
  resets the clock (consistent with `lct = lastObservedTime`).
- `Infinity` lifetime: 9 with `state = -1` (§3.3) and 29 with `state = 1` — all 29 in a single multiplayer save
  (`DarkMultiPlayer/persistent.sfs`, whose `lastSeed = 0`) `[C]`; treated as that mod's artefact.
- `state` `[H]` is a bit field: 1 = bit 0 only; 29 = bits 0, 2, 3, 4; −1 = all bits. All 3 `state = 29` objects are
  in bundled scenario/training saves set up for a rendezvous; the 9 `state = −1` objects all carry saved module
  state (§3.3), i.e. they have been loaded in flight. Which bit is "tracked", "visual range", "orbit known", "size
  known" etc. is **not in the data** — see Q-ast-spawn.

**Correction (2026-11-02): "`lastObservedTime` is `0` exactly when `state = -1`" is refuted.** `lastObservedTime` is `0` on 10 sightings: 9 with `state = -1`, and one bare sighting with `state = 1` (`Ast. HSJ-227` in `scenarios/Mun Rover.sfs`, no module node). The earlier reasoning looked at the sightings that carry modules, which happen to be the `-1` ones, and did not test the bare sightings against the rule. `[C]`.

**`state` census, 2026-11-02 `[C]`.** By sighting: `1` on 257, `-1` on 9, `29` on 3. The same object can carry different states in different saves (`Ast. HSJ-227` is `1` in six sightings and `29` in one). **`state = -1` coincides with modules: 9 of 9** `-1` sightings carry the three modules. They are 3 distinct objects (`Ast. JXB-307` in 7 sightings, `Ast. UFH-220` and `GNR-022` once each), each with `lifetime` `Infinity` and `lastObservedTime` 0. The tenth module sighting (`Ast. HSJ-227`, `scenarios/Transmissions.sfs`) is `state` 29. Grabbing and drilling cannot be told apart in the data (a rock that has been drilled was also grabbed, and no save holds a rock before and after either). So `-1` as the "disturbed" marker that contracts require (§6.4) is **`[H]`**, the best candidate, pending the owner's save-diff test.

### 3.3 Part module state — only for asteroids that have been loaded [C]

**259** of 269 sightings carry **no `MODULE` node at all** (the earlier figure of 260 was not recounted; 259 is the census's count of `mass` 150 on `PotatoRoid` `PART`s, and 259 + 10 = 269) and `mass = 150` (the cfg value) — an object never loaded in
flight is just a name, orbit, `DISCOVERY` and a stub part. The other **10** sightings (**4** distinct objects) carry
all three modules:

| Object (save) | `size` | `prefabBaseURL` | `mass` = `currentMass` | `massThreshold` | threshold / mass | `displayAbundance` |
|---|---|---|---|---|---|---|
| `Ast. JXB-307` (7 `Hard-` saves) | 0 | `Procedural/PA_A` | 2.0468 | 0.40936 | 0.200 | 0.84 (`abundance` 0.84) |
| `Ast. GNR-022` (`J_Asteroid2`) | 2 | `Procedural/PA_B` | 10.451 | 1.1497 | 0.110 | 0.89 (`abundance` 1) |
| `Ast. UFH-220` (`ARM_Asteroid2`) | 2 | `Procedural/PA_B` | 30.884 | 4.3238 | 0.140 | 0.86 (`abundance` 1) |
| `Ast. HSJ-227` (`Transmissions`) | 4 | `Procedural/PA_E` | 1192.37 | 155.008 | 0.130 | 0.87 (`abundance` 1) |

**Correction (2026-11-02).** An earlier draft said five objects carry modules, and named a "fifth" as an earlier `GNR-022` sighting without modules. The count is four. That bare `GNR-022` sighting (`training/I_Asteroid1.sfs`, `state` 29) is one of the four objects' sightings, not a fifth object. Keys:
`ModuleAsteroid`: `seed`, `AsteroidName`, `prefabBaseURL`, plus standard `isEnabled`/`stagingEnabled`/`EVENTS`/
`ACTIONS`/`UPGRADESAPPLIED`; `ModuleAsteroidInfo`: `currentMass`, `massThreshold`; `ModuleAsteroidResource`:
`abundance`, `displayAbundance` (one legacy save has `resourceName = Matter`, `FlowMode` empty instead).

- `massThreshold = mass × (1 − displayAbundance)` holds **3 of 4** to the printed precision `[C]` (0.14, 0.13, 0.11).
  `[P]` it is the non-ore mass, below which drilling stops. The fourth (JXB-307: 0.20 vs 0.16) has
  `abundance = displayAbundance = 0.84`, consistent with an object whose original abundance was 0.80 (`lowRange`)
  and whose stored abundance was later rewritten `[H]`.
- `abundance = 1` with `displayAbundance` 0.86–0.89 in 3 of 4 `[H]`: `abundance` is a fraction of the initial
  amount remaining.
- **No `RESOURCE` node** on any asteroid (0/269) `[C]`: ore is not a stored tank — it is mass × abundance.
- **Mass is not a function of size class alone** `[C]`: two class-2 objects weigh 10.45 t and 30.88 t.
  Testing `mass = 0.03 × (4/3)πr³`: radii come out 2.5 m (class 0), 4.4 and 6.3 m (class 2), 21.2 m (class 4).
  Against the localised class radii (§5: A "a few metres", C 7–10 m, E ≥ 18 m) class 0 and 4 fit, class 2 does not
  (both fall in B's 4–7 m range). Density-times-sphere is therefore **refuted as an exact rule** and survives only as
  `[H]` "density × volume of an irregular generated mesh"; mass depends on the seed.
- `prefabBaseURL` letter ≠ size letter in general (class 2 → `PA_B`, class 4 → `PA_E`); `[H]` it selects one of
  several base shapes. **No file** named `PA_*` exists in `GameData` (0 hits) — the base shapes live in the engine's
  own assets, outside this spec.

### 3.4 Orbits of saved asteroids [C]

| Reference body (`REF`) | Count | `SMA` | `ECC` | `INC` (°) |
|---|---|---|---|---|
| `0` (the star) | 257 | 13.56 – 17.00 Gm (median 14.31) | 0.0037 – 0.200 (median 0.053) | 0.02 – 2.89 (median 0.79) |
| `1` (the home body) | 12 | −38.4 Mm – 46.4 Mm | 0.059 – 1.058 | 0.001 – 127.2 |

Against the home body's semi-major axis 13,599,840,256 m (`15`, orbit table), the star-orbiting asteroids lie at **0.997 – 1.250**
of it, eccentricity ≤ 0.2, inclination < 3° `[C]`. `[P]` freshly spawned asteroids are placed on orbits that bring
them near the home body (an encounter trajectory); the 12 home-referenced ones are the scripted/tutorial objects and
one captured (`Hard-`) asteroid, including one hyperbolic (ECC 1.058, negative SMA).

---

### 3.5 Candidate markers in the saved rock (2026-11-02)

- **`PART.connected` `[C]` values.** `connected = True` on the rock's one `PART` in 4 sightings: `training/C_Orbit101.sfs` (`Ast. HSJ-227`, `Ast. FXD-164`), `training/I_Asteroid1.sfs` and `training/J_Asteroid2.sfs` (`Ast. GNR-022`). Three of the four carry no modules and have a non-zero `lastObservedTime`, so the flag does not follow the disturbed state of §3.2 or the module state of §3.3. The rest of the 269 sightings carry no `connected` key. `[P]` for the meaning: a current attachment of the part at save time, not a history. A rock is a one-part vessel, so the flag can only say whether that part is attached.
- **`ModuleGrappleNode` `dockUId` `[C]` values.** In `training/J_Asteroid2.sfs` the grappling device's `dockUId` is `1920673597`, equal to the `uid` of the rock's `PART` in that save. The same `uid` is the rock's in `scenarios/ARM_Asteroid1.sfs` and `training/I_Asteroid1.sfs`, and `scenarios/ARM_Asteroid2.sfs` has `dockUId = 0`. `[P]` for the meaning: the `uid` is a constant of the scenario's template, shared by several scenario rocks, so it is not an identity of one object. Owner save-diff test pending: grab a rock, save, and see whether the device's `dockUId` changes to that rock's live `uid`.

## 4. Size classes summary

| Index | Letter | Drag-cube size | Asteroid sightings | Comet orbit types allowing it | Localised text (§5) |
|---|---|---|---|---|---|
| 0 | A | 2.5 | 41 | — | smallest, "a few meters across" |
| 1 | B | 6 | 16 | — | 4–7 m radius |
| 2 | C | 13 | 51 | — | 7–10 m radius |
| 3 | D | 20.5 | 40 | — | 12–18 m radius |
| 4 | E | 35 | 60 | short | ≥ 18 m radius |
| 5 | F | 58.38 | 11 | short, intermediate | up to 100 m |
| 6 | G | 97.3 | 18 | intermediate, long, interstellar | up to 200 m diameter |
| 7 | H | 162.12 | 23 | intermediate, long, interstellar | up to 250 m diameter |
| 8 | I | 270.2 | 9 | interstellar | up to 250 m diameter, limited time |

Index↔letter is `[P]` (nine values each, same order; no file pairs them explicitly). Drag-cube size is roughly the
upper class diameter for A–E `[P]` (2.5 / 6 / 13 / 20.5 / 35 vs. radii of a few / 7 / 10 / 18 / >18 m) — not exact.
The data gives **no mass or radius per class** beyond these texts and the one comet radius (G, 90 m, §2.5).
Asteroids exist in **all** classes A–I in saves, so F–I are not comet-only.

---

## 5. Player-facing text [C]

From `Squad/Localization/dictionary.cfg`:

- Size-class descriptions: `#autoLOC_184772/4/6/8/80` (A–E, radius ranges above), `#autoLOC_184782` ("non-standard
  size class"), `#autoLOC_6011130–33` (F–I).
- Tracking station: `#autoLOC_901019` Track, `#autoLOC_481620` / `#autoLOC_5050047` Stop Tracking (Object),
  `#autoLOC_6002224` Unknown Object, `#autoLOC_6002226–29` Unknown Speed / Altitude / Object Type / Mass,
  `#autoLOC_900650` / `#autoLOC_121438` Signal strength, `#autoLOC_900652` Size class:, `#autoLOC_6002242` Track
  Class, `#autoLOC_901012` Toggle Space Objects, `#autoLOC_463116` Discovered:. `[P]` an untracked object shows as an
  Unknown Object with signal strength and size class, and its speed/altitude/type/mass are hidden until tracked.
- Drill: `#autoLOC_258405` "No asteroid detected", `#autoLOC_258412` "Not directly attached to asteroid".
- Naming: `#autoLOC_230159` Asteroid Name, `#autoLOC_6006051` Comet Name (rename field); the tutorial text says a
  grabbed asteroid can be renamed.
- Science: `#autoLOC_259428` "Discovery science bonus".

---

## 6. What a player can do

### 6.1 Grab — `ModuleGrappleNode` [C]

Same keys on both stock grabbing units: `nodeTransformName = ArticulatedCap`, `deployAnimationController = 1`,
`nodeType = size1`, `captureRange = 0.1`, `captureMinFwdDot = 0.733`, `captureMaxRvel = 1`; arming is a
`ModuleAnimateGeneric` (Arm / Disarm). `[P]` capture needs contact within 0.1 m, alignment cos ≥ 0.733 (≈ 43°) and
relative speed ≤ 1 m/s; localised strings include Release Grapple. Grabbing makes the asteroid part of the vessel
(the captured `Hard-` asteroid stays a separate `SpaceObject` vessel in its save — `[H]` it was released before saving).

### 6.2 Drill — `ModuleAsteroidDrill` / `ModuleCometDrill` [C]

Both drills carry **both** modules with identical keys except the action names:

| Key | Small drill | Large radial drill |
|---|---|---|
| `DirectAttach` | false | false |
| `PowerConsumption` | 0.3 | 1.5 |
| `Efficiency` | 1 | 5 |
| `ImpactRange` | 1.5 | 5 |
| `ImpactTransform` | `ImpactTransform` | same |
| `AutoShutdown`, `GeneratesHeat` | true | true |
| specialist keys | `UseSpecialistBonus`, `UseSpecialistHeatBonus`, `SpecialistHeatFactor` 0.1, `SpecialistEfficiencyFactor` 0.2, `SpecialistBonusBase` 0.05, `ExperienceEffect = DrillSkill`, `EfficiencyBonus` 1 | same |
| `TemperatureModifier` | 0→10000, 250→5000, 500→2500, 750→250, 1000→0 | 0→10000, 250→7500, 500→5000, 750→500, 1000→0 |
| `ThermalEfficiency` | 0→0.1, 250→0.1, 500→1, 750→0.1, 1000→0 | (same shape) |

`DirectAttach = false` with the "Not directly attached" message `[P]`: the drill works when the asteroid is part of the
same vessel (via the grabbing unit), not only when touching it; `ImpactRange` is the reach of the drill's
`ImpactTransform` to the rock surface. The asteroid harvester has **no** `ResourceName` key — the resource comes
from the rock's `ModuleAsteroidResource` (`Ore`). Rate per unit time is not in the data.

### 6.3 Science [C]

| Experiment | `baseValue` | `scienceCap` | `situationMask` | `biomeMask` |
|---|---|---|---|---|
| `asteroidSample` | 60 | 70 | 63 | 7 |
| `cometSample_short` | 90 | 100 | 63 | 7 |
| `cometSample_intermediate` | 135 | 150 | 63 | 7 |
| `cometSample_long` | 270 | 300 | 63 | 7 |
| `cometSample_interstellar` | 900 | 1000 | 63 | 7 |

The comet sample is chosen by `COMET_ORBIT_TYPE.name` `[P]` (suffixes match the four type names). Which part or
action takes the sample (EVA) is not in these nodes.

### 6.4 Contracts [C]

`Contracts.cfg`: `ARM` (capture a Class *X* asteroid and orbit/land it at a body, or eject it; deadline 2982 days,
solar ejection 10/20 %), `Sentinel` (scan 5–11 / 10–16 / 15–21 asteroids by tier; class/inclination/eccentricity
variants; `MaximumAvailable` 3, `MaximumActive` 1), `CometDetection` (1 available, 1 active), `CometSample`
(deadline 7200 days), and station contracts with `AllowAsteroid`, `Trivial/Significant/ExceptionalAsteroidChance`
0/10/20 % and `AsteroidMultiplier` 1.2–1.3. Contract text requires an "undisturbed" (never grabbed) asteroid
(`#autoLOC_282744`, `282825`) — `[H]` one of the `DISCOVERY.state` bits or a module flag records disturbance (the `state = -1` of §3.2 is the candidate, kept `[H]` for reading the original's saves); no saved
key for it was found, and the original's marker is buggy (owner, 2026-11-02). Periapsis does not read it: see §10, the owner's own rule.

---

## 7. What is not in the data

1. Asteroid spawn **interval** and the rule that sets `NextSpawnTime` (only its 626–25,626 s look-ahead is observed).
2. The asteroid **orbit generator** (only its outputs, §3.4).
3. Size-index distribution as a rule (only `sizeCurve` and 142 samples).
4. **Size → mass/radius** for asteroids (refuted for sphere × density, §3.3), and the procedural meshes themselves.
5. Meaning of each `DISCOVERY.state` bit; when an untracked object is deleted (inferred `[P]` from lifetime only).
6. **Everything about saved comets:** `ModuleComet*` persistent keys, saved coma/tail/seed parameters, fragments.
7. Drill rate, grab joint behaviour, how mass decreases during drilling.
8. Difficulty switches: the only asteroid/comet keys inside any saved `PARAMETERS` node are contract-type enables
   (`CometDetectionContract = True` 22 files, `CometSampleContract = True` 22, a mod's `DMAsteroidSurveyContract`
   12) — **no spawn or population switch** in 75 saves `[C]`.

Owner observation for 1, 5, 6 and 7: `observations/QUEUE.md` **Q-ast-spawn**. Defaults for Periapsis where the data
is silent are owner design choices; the recommended defaults are the `[P]` readings above.

---

## 8. What Periapsis does with it (plan 688, 2026-10-27)

Not data: the implementation's choices, one place per value (`sim/SpaceObjects/SpaceObjectRules.cs`), so a reading that replaces a `[H]` changes one file.

| Used | Source |
|---|---|
| Untracked limits 3 to 10 around the home body | §2.1 `[C]` |
| Star orbit at 0.997 to 1.25 of the home SMA, ecc at most 0.2, inc under 3 degrees | §3.4 `[P]`; the draw inside is ours `[H]` (ecc and inc squared toward 0: the saved medians are 0.053 and 0.79 degrees, not the half of the range) |
| Size class by weights 18, 10, 44, 24, 35, 2, 3, 4, 2 | §3.2 `[P]`: the 142 distinct saved objects (not the `sizeCurve`, whose mapping is hidden) |
| `lifetime` between 98,196 s and `refTime` 1,728,000 s, clock from `lastObservedTime`; an untracked rock is removed when it runs out, a tracked one never is | §3.2 `[P]` |
| Next spawn a draw in 626 to 25,626 s | §2.4 `[C]` band, draw `[H]` |
| `DISCOVERY.state` 1 untracked, 29 tracked; tracking sets the clock to now | §3.2 `[H]` (the two values the saves use for the two situations) |
| Drag cube of class `n` is `Type` + letter `n` | §1.1 `[P]` |
| Radius per class 2.6, 5.5, 8.5, 15, 24, 50, 85, 115, 125 m; mass = `density 0.03 x sphere x fill`, fill 0.10 to 1.0 by seed | `[H]`: from the class texts of §5; fill spans the four loaded masses (0.13 to 0.93 of the sphere of their class's radius) |
| An unloaded rock keeps its stub and the shipped `mass 150`; a loaded one its saved `currentMass` | §3.3 `[C]` |
| The rock's shape: an icosphere (642 vertices) pushed to an ellipsoid and roughened from the seed | `[H]`: `PA_*` are not files (§3.3) |
| An untracked rock shows as "Unknown Object" with its size class; speed, altitude, object type and mass read unknown | §5 `[P]` |

**Two corrections and a finding.** `PartDatabase.cfg` rounds class H's size to 162.1 where the part's own `.cfg` says 162.12 (§1.1's table is the `.cfg`; the database is four figures). The install's `saves/` holds 89 `.sfs` files, not 75: the owner's own `default` (1 asteroid), `test` and `test2` (70 and 47) and the `Backup` folders came later, so §3's census of 269 asteroids in 75 saves is of the shipped ones; all 387 read and write back. **The install's own asteroid material** is two textures of `resources.assets`, `proceduralAsteroidDiffuse` (2048 and 1024 square) and `proceduralAsteroidNRM` (1024, Unity's DXT5nm packing); the `Asteroid_D`/`Asteroid_N` strings `grep` finds in `sharedassets0.assets` are the tail of a body-specific asteroid's textures (`<body>_Asteroid_D` and `_N`, 2048), not the procedural rock's. No mesh named `PotatoRoid` or `PA_*` ships as a file.

---

## 9. Grab, hold, drill, release (plan 697, 2026-10-27)

Not data: the implementation's choices (`sim/SpaceObjects/HeldAsteroid.cs`, `AsteroidDrillSystem.cs`, `SpaceObjectRules`).

| Used | Source |
|---|---|
| A rock is fixed for contact and has the shape it is drawn with: the convex hull of the seeded mesh at the class radius (plan 711; plan 697 used a sphere of the class radius, which was 22 percent of the radius off on average and 52 percent at most; the hull is 2 and 20 percent); the craft is pushed out of it | `[H]` (the shapes are not files, section 3.3) |
| A grabbing unit grabs a rock it touches: armed, facing cos at least 0.733, closing at most 1 m/s | section 6.1 `[P]`, the part's own `captureMinFwdDot` and `captureMaxRvel` |
| A held rock is a `PotatoRoid` part with `ModuleAsteroid`, `ModuleAsteroidInfo` (`currentMass`, `massThreshold`) and `ModuleAsteroidResource`; its mass is `currentMass`; a grabbed rock is tracked | section 3.3 `[C]` for the keys; the `periapsis*` keys on `ModuleAsteroid` are ours (class, id, discovery clock) |
| A never-loaded rock gets module state from the rules on its first grab: threshold = mass x (1 - ore share) | section 3.3 `[P]` (3 of 4 saved) |
| A release gives the rock back as an asteroid vessel on the orbit it was let go on | `[H]` |
| Drill: ore units a second = `Efficiency` x ore share; charge = `PowerConsumption` a second; the rock loses the ore's mass and the drill stops at `massThreshold` | rates `[H]` (section 7 item 7), stop `[P]` |
| **Plan 1385 (drill rate and heat):** the rock drill is the surface drill's step: ore a second = `Efficiency` x ore share x T x m (T the `ThermalEfficiency` curve at the part's core temperature, m the engineer factor), the charge flat, heat made by the shared core (`ModuleCoreHeat`, `TemperatureModifier`, scaled by m per drill module) | the shape is the owner's quote of the wiki `[P]`; the rate and heat constants are `[H]`, no reading of a running drill exists (Q-25-coreheat) |

---

## 10. Sample, survey and contracts (plan 790, 2026-10-31)

Not data: the implementation's choices. Install values `[C]`, the rest `[H]`.

| Used | Source |
|---|---|
| `asteroidSample`: 60 base, 70 cap, any situation, result texts by body and situation | section 6.3 `[C]` |
| No part carries it, so a person outside takes it with a button in the Crew window, within 3 m of a rock's surface (a free rock, or one a craft holds), into their own pack, filed as a result of the body and situation they are in; gated by the surface-sample facility level and the one-result-per-subject rule | `[H]` (`SpaceObjectRules.SampleReachMetres`) |
| A vessel with the `SentinelModule` part raises the untracked ceiling by 10 while its telescope maps a planet | `perSentinelSpawnGroupMaxLimit`, section 2.1 `[C]`. **Plan 1465 (10.1):** the telescope has its own switch, off by default ("Start Object Tracking" `#autoLOC_6002281`, "Stop Object Tracking" `6002286`, saved by vessel id), and maps only with a generator (`6002293`) and an antenna (`6002294`) aboard, on an orbit about the star (`6002295`) that passes near a planet's band (the planet nearest its orbit size; "Mapping <body>" `6002291`, "Misaligned with <body>" `6002292`, "Off" `6002289`, "Error" `6002290`); the texts carry no numbers, so the order of checks and the choice of planet are `[H]`. At the home body it raises the home group's ceiling; at another planet it makes a group of its own (ceiling 10 a telescope), one object per pass when the spawn time has come, drawn on that planet's band `[H]`. Unknown objects are found once any telescope maps (not limited to its planet, `[H]`) |
| A message when an unknown object becomes detectable (one for several); what is detectable at the first look after a load is known without one | `[H]` |
| `ARM`: classes A-C, C-E, D-G by stars; landing only at the home body (`HomeLandingChance` 20), else an orbit of a body reached; pay = base x (1 + 0.25 per class) x place; a rock already held at the accept does not count | chance and texts `[C]`, the rest `[H]`. Plan 1120: the solar ejection at the install's 10 / 20 % (two and three stars), done by a vessel holding the rock on an escape trajectory from the star, paid as a recovery to the home body x the install's 1.25 / 1 / 1.25 |
| `Sentinel`: `MinAsteroids`/`MaxAsteroids` per tier, `ScanTypeBaseMultiplier` 0.25 or class variant 0.3 (40 % of offers, classes A-E); counted when a survey telescope in space finds an object; at most 1 active, 3 available | `[C]`, class chance `[H]`. Plan 1120: the inclination and eccentricity variants ("greater than", multiplier 0.35 `[C]`, 20 % of offers `[H]`, a limit of 1/6, 1/3 or 1/2 of the spawner's ceilings by stars `[H]`); a comet found does not count for them. **Plan 1456: "passing near a body"** (`#autoLOC_6002285`, `6002287`: the telescope maps "asteroids and comets passing near <body> orbit"; the install gives no distance): the contract names a planet (one some findable object passes near, else the home body) and counts only objects that pass near it, meaning the distances from the star they sweep meet 0.997 to 1.25 times the planet's semi-major axis (the band the spawner draws a group from, `[P]`), `[H]`; every asteroid the spawner makes passes near the home body |
| `CometDetection` (plan 1120): find 1, 2 or 3 unknown comets (the install gives no number, `[H]`) with a survey telescope; pay = (advance + reward 44,000) x the tier's funds multiplier (1, 2, 3) `[C]` | texts and numbers `[C]`, the count `[H]` |
| `CometSample` (plan 1120): a sample of a comet the player knows of, transmitted or recovered; the contract names the comet (`Return a sample from Comet <<1>>`, `#autoLOC_8012043`) and a sample of that comet completes it (plan 1456: the sample result carries the name of the object it was taken from, our field `Source` in the part state text, `[H]`; a result with no name, from an older save, counts by orbit type); short = one star, intermediate = two, long and interstellar = three `[H]`; pay = 175,000 x the tier's multiplier (1, 1, 2) `[C]` | texts and numbers `[C]`, the rest `[H]` |
| **"Undisturbed" (plan 1384): an owner design choice, not the original's behaviour** (its `DISCOVERY.state = -1` candidate of §3.2, §3.5 and §6.4 stays `[H]` and is not read). A space object is undisturbed until a vessel grabs it, a drill takes ore from it, it is docked into a vessel, or its orbit is changed by anything other than rails propagation (it was under physics as part of a vessel that thrusted); then it is disturbed for good. Saved as the pair `periapsisDisturbed = True` on the object's `VESSEL` node (a held rock carries `periapsisDisturbedAtGrab` on its `ModuleAsteroid`); no key means undisturbed. In practice every one of the four needs the rock held, so a grab marks it and a release hands back a disturbed asteroid. A contract that asks for an undisturbed rock (ARM, the station-asteroid contracts) counts only a rock that was undisturbed when the vessel grabbed it (`HeldRock.WasUndisturbed`), and still not one already held at the accept | owner, 2026-11-02 |
| Station-asteroid contracts | plan 783 (a held rock in the vessel) |
| A station is asked to be enlarged only when it has a docking port | owner, 2026-10-31 |

---

## 11. Comets (plan 799, 2026-10-31)

Nothing about a comet is saved in the install (section 3: 0 of 269 space-object vessels), so the saved form is ours. Numbers of `CometDefs.cfg` are `[C]` (a test reads the file and compares), readings of a key's comment `[P]`, our choices `[H]`. The numbers live in `sim/SpaceObjects/CometRules.cs`.

**Saved form `[H]`.** A comet is the asteroid's `VESSEL` node (type `SpaceObject`, `sit ORBITING`, one `PART` named `PotatoComet`, a `DISCOVERY` node whose `size` is the class index 4 to 8 for E to I) plus one child:

```
COMET
{
    type = intermediate      // a COMET_ORBIT_TYPE name; the suffix of its experiment cometSample_<type>
    class = G                // E to I
    seed = 1234567           // 31-bit; the coma, tails and start distance are drawn from it, not saved
    radius = 90              // the nucleus, metres
}
```

A vessel without the child, or with an unknown type or class, is an asteroid. The vessel is named `Comet XXX-nnn` (the asteroid's `Ast.` form, three capitals and three digits). The node is kept whole, so keys this build does not read round-trip.

| What | Rule | Source |
|---|---|---|
| Orbit type | drawn by `chanceWeight`: short 50, intermediate 40, long 9, interstellar 1 | `[C]` |
| Orbit | periapsis `peMin..peMax` and apoapsis `apMin..apMax` as multiples of the home body's semi-major axis (interstellar: periapsis and eccentricity 1.01 to 1.4, a hyperbola); inclination from range 1 with chance `inclination1Chance`, else range 2; a negative inclination is its mirror with the node turned 180 degrees | ranges `[C]`, ratios `[P]`, the mirror `[H]` |
| Class | uniform inside the type's class range (short E-F, intermediate F-H, long G-H, interstellar G-I) | range `[C]`, uniform `[H]` |
| Radius | class G 90 m | `[C]` (the one saved comet request, section 2.5) |
| Radius | E 25, F 53, H 122, I 132 m (the asteroid classes scaled to G = 90) | `[H]` |
| Mass | the asteroid rule: density 0.03 t/m3 of the nucleus sphere times a fill share the seed gives | `[H]` |
| Where it first appears | 1.5 to 2.5 home distances from the star (`minSpawnDistance`, `maxSpawnDistance`), on the way in; just inside the apoapsis when the orbit does not reach that far (short: 0.83 to 1.25) | distances `[C]`, the rest `[H]` |
| How many, how often | a spawn is a comet with chance `spawnChance(comets / allowed)` (0 to 0.1: 0.1; 0.5: 0.065; 1: 0; linear between the keys), the allowance `maxCometsPerUntrackedObjects(ceiling of untracked objects)` floored (1 at the install's 10; a survey telescope's 10 more does not raise it to 2 before 40) | curves `[C]`, linear and floor `[P]`; the untracked comets count against the allowance `[H]` |
| Lifetime, tracking, expiry | as an asteroid's (section 8) | `[H]` |
| Tracking station | type word `comet` once tracked ("unknown object" before), row line `Class G comet, Sun orbit`, info lines `Orbit type`, radius, mass, orbit; Fly, Recover and Terminate refused with "a comet" | `[H]` |
| Break-up (plan 1091) | a held comet under at least `fragmentdynamicPressurekPa` (10) of dynamic pressure for a safe time (3 to 20 s, drawn from its seed) lets go and breaks into 3 to 5 pieces, each 1 to 2 classes smaller (below class E a piece is a rock of that class), 2 radii from the parent, leaving at 0.5 m/s within 22.5 degrees of radial; the pressure and counts are `[C]` keys, how they combine and the speed are `[H]` | `[H]` |
| Grab and drill | a comet is grabbed, held, drilled and released exactly as a rock is (plan 1090): the held part keeps a `COMET` child node (type, class, seed, radius) inside its `ModuleAsteroid`, a release gives the comet back; the drill rate is the rock's | `[H]` (the original's comet drill rate is unknown) |
| Sample | the person at a comet (within reach of its surface) takes `cometSample_<type>`: 90, 135, 270, 900 base for short, intermediate, long, interstellar, as `asteroidSample` is taken (section 10) | experiments `[C]` (suffix is the type name `[P]`), who takes it `[H]` |

**Effect `[C]` sizes, `[H]` look.** The effect of a comet starts at a distance from the star drawn per comet between `minVFXStartDistance` 1.9 and `maxVFXStartDistance` 2.25 home distances, and at the start distance its size is 0. Closer in its size is `vfxSizeFromDistance` (the file's Unity key curve, cubic Hermite) of the distance over the start distance (1 up to 0.085, 0.948 at 0.1, 0.182 at 0.3, 0.085 at 0.5). The coma radius is the nucleus radius times a ratio between `minComaSizeRatio` 300,000 and `maxComaSizeRatio` 1,200,000 pushed through the comment's S-curve, times that size; the tail is 45 to 105 coma radii long (same S-curve); the dust tail is as wide as the coma at the head, the ion tail 0.3 of that (`maxTailWidthRatio`, `maxIonTailWidthRatio`). Both tails point away from the star. The file defines one length for both, so the two tails share it `[H]`. A class G comet at 0.3 home distances (size 0.516) has a coma 28,000 to 111,000 km across and tails 630,000 to 5,850,000 km long, as its seed decides.

**Fades.** The file's comments give two formulas, taken as written `[C]`: by gravity, `strength = (speed - end) / (start - end)` with `end = |g| * 100 - 20` and `start = end + 300` (g at the comet, speed over the surface of the body it is at: a comet at rest on a moon shows nothing; in open space about the star it is 1), and by air, `1 - p / 0.05 kPa` pushed through the 7-key curve. Which body's air and whose speed the original means is not stated: here the gravity fade is the comet's own and the air fade is the viewer's (a person on the ground under an atmosphere sees no coma) `[H]`. The head also fades the coma and tails away as the camera comes inside the coma (under 0.02 of its radius gone, over 0.4 whole), so a craft beside the nucleus sees rock `[H]`.

**Drawn.** `AsteroidNodes` draws the nucleus within 100 km as it does a rock. `CometNodes` draws, for each comet whose effect is on, one additive billboard for the coma and two additive quads for the tails, three unlit nodes with a small shader each, nothing else, and a comet whose effect is off costs one distance and one fade a frame. The whole effect is scaled about the camera down to 300,000 km when farther (the picture is the same; the numbers stay inside a float). The colours are the file's (a cream dust tail, blue ion tail), the alpha ours.

**Geysers and near dust (plan 1535, `sim/SpaceObjects/CometDetail.cs`, `CometNodes`).** Numbers `[C]` from `CometDefs.cfg` (a test compares them): `minGeyserRadiusRatio` 0.1 and `maxGeyserRadiusRatio` 5 and `minNearDustEmitterRadiusRatio` 0.14 and `maxNearDustEmitterRadiusRatio` 2 (per metre of nucleus radius), `geyserVisibleDistance` 150,000 m from the centre, `geyserSizeRadiusMultiplier` 0.025 (a geyser's size is the radius times it), `nearDustVisibleRadiusMultiplier` 10 (the dust shows within ten radii), and the two size-from-distance curves (`geyserVFXSizeFromDistance`, `nearDustVFXSizeFromDistance`, the coma's cubic Hermite over the star distance, each its own keys). `[P]`: a count is the radius times a ratio drawn between the two (`geysersRatioDistribution` is the straight line, so uniform), at least one: a class G comet has 9 to 449 geysers and 12 to 179 dust motes. `[H]`: a geyser is two crossed quads from a foot at 0.9 radius along a direction the seed spreads over the sphere, 20 geyser sizes long at full strength (the file gives the size only) times a seed share 0.4 to 1, rebuilt when the strength moves a 0.05 step; the dust is one point a mote, 1.15 to 10 radii out (uniform in volume), fading in over the outer half of its range; both follow the coma's fades (gravity, air) and stay where the nucleus is turned (`RockShape.Turn`). Both are drawn when the camera is near (the coma's whole-effect fade, which hides everything under 0.02 coma radii, does not apply to them: a coma is millions of metres across).

**Not done (left in `docs/plans/backlog/asteroid-comet-vessels.md`):** break-up of a comet that is not held (none is ever in air), the `vesselRangeOrbitPack/UnpackOverride` ranges (a comet is on rails always; plan 1093 uses the load and unload overrides, 150 and 151 km, as the nucleus's draw range with a rock's 100 km kept). The ion tail colour is drawn per comet from the file's `ionTailColors` by weight `[H]` (plan 1453, `CometIonColors`). A comet captured into a body's sphere of influence is placed about the star (`CometStarFrame.AboutStar`, plan 1092): the tail points away from the star and the effect-start distance counts from it; the gravity fade stays the local body's.
