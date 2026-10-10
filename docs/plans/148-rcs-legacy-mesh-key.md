# 148-rcs-legacy-mesh-key.md — RCS directions for parts that name their model with `mesh =`

**Status:** DONE (2026-10-10). Legacy `mesh` resolved, every same-named nozzle collected, push axis local -Y; pod/vernier axis left [H] in known-bugs.
**Branch:** `148-rcs-legacy-mesh-key`
**Fixes:** known-bugs "RCS nozzle geometry approximations", bullet 2 (legacy `mesh = x.mu`).

## Why

`RcsData.BuildByPartName` finds a part's model from `model =` on the PART node or in a `MODEL` child (plan 144).
Three RCS parts instead declare the legacy `mesh = <file>.mu`, which is relative to the directory of the config
file that declared the part (`docs/03` model-resolution rule; `PartLoader.ExtractModelPath` already applies it for
drawing). `PartDefinition` does not carry that directory, so the three resolve no nozzle directions and fly on the
omnidirectional fallback:

| Part | Config | `mesh` |
|---|---|---|
| `RCSBlock_v2` | `Squad/Parts/Utility/rcsBlockRV-105_v2/rcsBlockRV-105.cfg` | `rcsBlock105.mu` |
| `RCSblock_01_small` | same directory, `RCSblock_01_small.cfg` | `rcsBlock105.mu` |
| `RCSBlock` (deprecated) | `Squad/zDeprecated/Parts/Utility/rcsBlockRV-105_v1/rcsBlockRV-105.cfg` | `model.mu` |

Corpus: **48** `RCSBlock_` part instances in **11 of the stock craft** (`Kerbal 1`, `Kerbal 1-5`, `Kerbal 2`,
`Orbiter 1A`, `Learstar A1`, `Dynawing`, `Slim Shuttle`, `Aeris 4A`, `Crater Crawler`, `M3X Starliner`,
`M3X Transport VTOL`). Every one of those craft's RCS is omnidirectional today.

## Change

1. **`PartDefinition.ConfigDirectory`** (`string?`, null when the part was parsed from text). Set by
   `PartCatalogue.FromDirectory` to the directory of the `.cfg` file the PART node came from. No other behaviour
   change.
2. **`RcsData.BuildByPartName`**: when neither `model` key is present, read `mesh` from the PART node. If it is
   present and `ConfigDirectory` is known, the entry's model is `Path.Combine(ConfigDirectory, mesh)` (absolute;
   append `.mu` if it has no extension). `TryResolveDirections`/`TryResolvePositions` must accept an absolute model
   path (`Path.Combine(installRoot, "GameData", absolute)` already returns the absolute path — keep that, but make it
   explicit with `Path.IsPathRooted`). A `mesh` key with no `ConfigDirectory` stays unresolved (fallback, as today).
3. **Harness:** `PeriapsisHarness.DescribeRcsThrusters()` — one line per thruster of the primary vessel: index,
   CoM-relative position, thrust, and either the direction or `OMNI`; then a total "directional N of M". The live
   check needs it; none exists today.

## Tests

- Data: a text-parsed part with `mesh` and no directory stays unresolved; a part with `mesh` and a directory
  produces an absolute `ModelPath` ending in the file; corpus test (skips without the install): `RCSBlock_v2`,
  `RCSblock_01_small` and `RCSBlock` each resolve **4** directions (four nozzles on the RV-105 block — verify the
  count from the model, do not assume) and positions near the part origin; `linearRcs` unchanged.
- `ConfigDirectory` is set for every part from `FromDirectory` (corpus: all parts, count reported).

## Acceptance (live, PeriapsisHarness over MCP)

- `Kerbal 2` (or `Orbiter 1A`) on the pad: `DescribeRcsThrusters()` reports **0** OMNI thrusters (before: all OMNI).
- `RcsRotationDrift("roll", 5)` and `RcsRotationDrift("forward", 5)` in orbit on the same craft: report spin and
  translation remainder; record numbers. Rotation should produce a rate; translate should produce Δv along forward
  with a small rotation residual.

## Found on the way

Direction and position collection stopped at the **first** transform named by `thrusterTransformName`, so any
multi-nozzle model yielded one nozzle. Fixed: every same-named transform is visited depth-first in hierarchy order
(no search inside a match), directions and positions stay parallel. Corpus, all 8 RCS-module parts:

| Part | Thruster transform | Matches in model | Directions before | After |
|---|---|---|---|---|
| `RCSBlock_v2` | `RCSthruster` | 9 | 1 | 9 |
| `RCSblock_01_small` | `RCSthruster` | 9 | 1 | 9 |
| `RCSBlock` | `RCSthruster` | 4 | 1 | 4 |
| `MEMLander` | `thrustTransform` | 16 | 1 | 16 |
| `mk1-3pod` | `thrustTransform` | 8 | 1 | 8 |
| `linearRcs`, `vernierEngine`, `RCSLinearSmall` | `RCSthruster`/`RCSjet` | 1 | 1 | 1 |

All nozzle positions on the three RV-105 parts stay within 0.5 m of the part origin.

### Push axis (live check on `Kerbal 2` found half the nozzles wrong)

Two defects. (1) `CollectDirections` composed the matched node's rotation twice, unlike `WalkToTarget` (positions),
which composes it once. (2) The push axis was assumed to be local +Z. Data-only probe: for each multi-nozzle RCS part,
the world-frame image (same chain as the positions, once-composed) of each local axis against the nozzle's offset
from the centroid of that part's nozzle positions; cos < -0.7 = anti-parallel (pushes away from its side).
Local -Y wins cleanly; the other five axes never exceed 0 anti-parallel on the block parts.

| Part (nozzles) | -Y anti | +Y parallel | +X / -X anti | +Z / -Z anti |
|---|---|---|---|---|
| `RCSBlock_v2` (9) | 9 of 9 | 9 of 9 | 0 / 0 | 0 / 0 |
| `RCSblock_01_small` (9) | 9 of 9 | 9 of 9 | 0 / 0 | 0 / 0 |
| `RCSBlock` (4) | 4 of 4 | 4 of 4 | 0 / 0 | 0 / 0 |
| `MEMLander` (16, centroid) | 8 of 16 | 8 of 16 | 2 / 2 | 0 / 0 |
| `mk1-3pod` (8, centroid) | 0 of 8 | 0 of 8 | 1 / 1 | 2 / 4 |

The pods and lander are engines carrying a `ModuleRCSFX` (`thrustTransform`); no axis is clean there, so the rule is
validated for the block-type RCS parts only. `CollectDirections` now uses the once-composed chain and local -Y for all
parts; corpus test asserts cos < -0.7 for every block nozzle (offset from centroid >= 1 cm).

### Reference check: clusters for the pods, root position for the linear ports

Anti-parallel counts (cos < -0.7) over decidable nozzles (offset >= 1 cm); two further references on the parts the
centroid test could not decide. The root-position-excluded run changes the reference only; positions in the code still
include the root's own position.

| Part | Reference | Decidable | Winning axis (count) | -Y |
|---|---|---|---|---|
| `RCSBlock_v2`, `RCSblock_01_small`, `RCSBlock` | centroid | 9/9, 9/9, 4/4 | -Y (all) | yes |
| `RCSLinearSmall` | part origin (0.078 m) | 1/1 | -Y | yes |
| `MEMLander` | own cluster (single-linkage 0.25 m: 2 clusters of 4, 8 singletons) | 8/16 | -Y 8/8 | yes |
| `mk1-3pod` | own cluster (4 clusters of 2) | 8/8 | **+Y 8/8** (-Y 0/8) | **no** |
| `linearRcs` | origin, root position included (0.357 m) | 1/1 | +Z | no |
| `linearRcs` | origin, root position excluded (0.079 m) | 1/1 | -Y | yes |
| `vernierEngine` | origin, root position included (2.576 m) | 1/1 | -X | no |
| `vernierEngine` | origin, root position excluded (0.225 m) | 1/1 | **-Z** | **no** |

The vernier's 2.5 m is its model root's own position (z 1.274 model units) times the part's model scale. -Y is
contradicted decidably on `mk1-3pod` (opposite sign, +Y) and `vernierEngine` (-Z); no code change was made for this.

## Outcome

- Tests: Data 734 (+3 net), Sim 2032, green. Plugins synced; Unity compiles clean.
- **Live, `Kerbal 2`** (4× `RCSBlock`), `DescribeRcsThrusters()`: **24 of 24 directional** (before this plan: all omni).
  Each block's four nozzles push away from their own side (±tangential, ±Z) — before the -Y/rotation fix, both ±Z
  nozzles pushed tangentially.
- 100 km orbit, `RcsRotationDrift`: roll 5 s → 0.785 rad/s, translation leak 0.044 m/s; **forward translate 5 s from
  rest → 0.325 m/s, all forward, 0.000 rad/s rotation** (a symmetric layout should give exactly that).
- Decision: one rule, local **-Y** of every node carrying the thruster name. 31 of 31 decidable nozzles on 6 parts
  fit it; `mk1-3pod` (pairs, +Y 8/8) and `vernierEngine` (offset test ill-posed) do not — filed in known-bugs.
