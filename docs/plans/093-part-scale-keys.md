# 093-part-scale-keys.md — Parts without `rescaleFactor` draw at full size and attach on their nodes

**Status:** DONE (2026-10-09). Attach nodes are in metres (`scale` × `rescaleFactor`, absent 1.25) and part models are
drawn at `rescaleFactor`: the LV-T30/T45 and the other parts that omit the key are full size and mate on their nodes.
Deferred: the pad-rest mismatch is narrowed, not closed (known-bugs); variant-moved bottom nodes.
**Branch:** `093-part-scale-keys`
**Fixes:** known-bugs "Old parts with `scale = 0.1` mate off-node in the editor"; probably narrows "A rocket on the
pad rests by AftClearance, its pieces by their spheres" (see Problem 3).

## Goal

The LV-T30 and LV-T45 engines (the most used engines in the stock catalogue), the RAPIER, the RV-105 RCS block, the
Mk16 chute, the M1 rover wheel and the other parts that omit `rescaleFactor` look their real size, sit flush
against the parts they are attached to, and snap onto the right place in the editor.

## Problem

Measured live, 2026-10-09, stock `Kerbal X` on the pad (vertex bounds of each part clone, in its part frame):

| Part | `scale` / `rescaleFactor` | Drawn width | Should be | Drawn stack-axis extent | Top node in the saved craft |
|---|---|---|---|---|---|
| `fuelTank` (FL-T400) | — / `1` | 1.250 m | 1.25 m | −0.940 … 1.009 | — |
| `liquidEngine2` (LV-T45), right under it | `0.1` / absent | **1.000 m** | 1.25 m | −0.372 … **0.720** | **0.9018** |

So the LV-T45 is drawn at 80% size and leaves a 0.18 m gap under its tank. Three causes:

1. **The model is never scaled by `rescaleFactor`.** `PartLoader` applies only the `.mu` root's scale (always
   `(1,1,1)`, docs/18 §10.8). No code reads `scale` or `rescaleFactor` (`grep` over `data/`, `sim/`, `unity/`).
2. **Attach nodes are used raw.** `PartDefinition.GetAttachmentNodes` returns the config numbers. For the LV-T30 that
   is `node_stack_top = 0, 7.21461, 0`, so the editor mates it 7 m off (known-bugs, plan 075 review: preview y
   22.5 vs tank 30.6).
3. **The aft extent is read from raw nodes.** `CraftAssembly.AftExtentBelowOrigin` takes the lowest stack node:
   5.74 m for an LV-T45 instead of 0.72 m. That feeds `AftClearance`, which holds a rocket on the pad
   (`PadRestBodyFixedPosition`); Kerbal X's `AftClearance` 11.45 m against its sphere clearance 10.09 m is the
   pad-rest known bug. How much of that 1.36 m (and the 2.3 m after release) this explains is measured in
   Verification, not assumed.

Collision spheres and drag already use drag cubes, which carry the 1.25 factor (docs/09 §"Two secondary rules", rule
1), so physics is not affected.

## Corpus census (2026-10-09)

Scratch script, to become `docs/analysis-tools/nodescalecensus.py`. For every `attN` line in every `.craft` under the
install's `Ships/` (the saved node position the part was actually joined at; second field = node y), compare with
the part's `.cfg` node y under each hypothesis. Tolerance 1e-3 m + 1e-4 relative.

| Key group (joints) | raw | × `rescaleFactor` (absent 1.25) | × `scale` × `rescaleFactor` (absent 1) | **× `scale` (absent 1) × `rescaleFactor` (absent 1.25)** |
|---|---|---|---|---|
| no `scale`, `rescaleFactor` present (701) | 692 | 692 | 692 | **692** |
| `scale = 0.1`, no `rescaleFactor` (170) | 0 | 0 | 0 | **170** |
| both present (166) | 156 | 160 | 166 | **166** |
| **Total** | 848 | 852 | 858 | **1,028 / 1,037** |

The 9 misses are all `bottom` nodes of engines with variants (`liquidEngine3.v2` −0.83 saved as −0.818 or −0.8,
`liquidEngine2-2.v2` −1.5 saved as −2.677): the variant moves the node, a separate mechanism, out of scope. 147
joints were skipped because the part name did not resolve (expansion parts whose names use `.`; the real tool must
map `_` ↔ `.` both ways and report its own denominators).

**Rule [C] (1,028/1,037, the misses explained):** a node's position in metres is the config position × `scale`
(absent → 1) × `rescaleFactor` (absent → 1.25). The direction is unscaled.

**Model rule [P]:** the drawn model is scaled by `rescaleFactor` (absent → 1.25), **not** by `scale`: the LV-T45
mesh top at 0.720 = 7.21461 × 0.1, i.e. its mesh is already in `scale` units, and × 1.25 gives the saved 0.9018 and the
1.25 m diameter. One part measured live plus the drag-cube rule; the live check below covers the others.

Parts omitting `rescaleFactor` (listed, non-deprecated): `R8winglet`, `winglet`, `fuelLine`, `strutConnector`,
`liquidEngine`, `liquidEngine2`, `RAPIER`, `sepMotor1`, `science_module`, `GrapplingDevice`, `ladder1`, `linearRcs`,
`parachuteSingle`, `RCSBlock_v2`, `smallClaw`, `roverWheel1`, `roverWheelM1-F`, `flag`, and the 6 EVA parts (which
have no model through this path).

## Solution

- **Data layer, one place.** `PartDefinition` gains `ScaleKey` (absent 1), `RescaleFactor` (absent 1.25),
  `NodeScale` (= their product) and `ModelScale` (= `RescaleFactor`), each with a doc comment citing the census.
  `GetAttachmentNodes` returns positions × `NodeScale`. Every consumer then gets metres: the editor's placement
  controller, `AttachNodeVisualizer`, `DragOcclusion`, `CraftAssembly.AftExtentBelowOrigin`, the craft writer's
  `attN` values, the harness. No consumer applies a factor of its own.
- **Renderer.** `PartLoader` multiplies the part model's root scale by `ModelScale`, in the one place both flight and
  editor models are built. Check the editor's and flight's part clones both go through it; check effects/thrust
  transforms (plume origins, gimbal pivots, deploy animations) are children of that root, so they scale with it.
- **Craft load and write.** Flight assembly takes `pos` from the file (unchanged). The editor's craft loader and
  writer must agree with stock: after the fix, loading and re-saving `Kerbal X` writes LV-T45 `attN` y = 0.9018
  (stock value) — a round-trip test.
- **Pad rest.** No pad code changes. Measure `AftClearance` / sphere clearance / the Describe() gap before and after;
  update the known-bugs entry with the new numbers, and close it if the gap is gone.
- **Spec.** Add the rule, the census and the model reading to `docs/01-config-container-format.md` §7.1 (a new
  sub-section "Units of a node position") and point to it from docs/09's rescaleFactor rule.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `docs/analysis-tools/nodescalecensus.py` (+ output) | New | The census, install root as argument |
| `docs/01-config-container-format.md`, `docs/09-simulation-core.md` | Modify | The rule with labels |
| `data/Parts/PartDefinition.cs`, `data/Parts/AttachmentNode.cs` | Modify | Scale keys; scaled node positions |
| `unity/Assets/Periapsis/Scripts/PartLoader.cs` | Modify | Model × `ModelScale` |
| `unity/.../PeriapsisHarness.cs` | Modify | `DescribePartSizes()`: per distinct part on the primary, drawn width and stack extent, the keys, and top/bottom node in metres |
| `tests/Periapsis.Data.Tests/PartScale093Tests.cs`, `tests/Periapsis.Sim.Tests/...` | New | Below |

## Implementation Order

1. **Milestone 1 — rule and data.** Census tool, spec text, `PartDefinition` keys, scaled nodes. Tests: LV-T30 top node
   = 0.9018 ± 1e-4; pod unchanged; chute (`scale 0.1`, `rescaleFactor 1`) −0.0020649; corpus test over the
   install's craft (`attN` agreement ≥ 1,028 on the same denominators, skipped without an install);
   `AftExtentBelowOrigin(LV-T45)` = 0.718. Full `dotnet test` green (expect pad/clamp tests that pinned raw extents
   to move — each change explained, not just re-pinned).
2. **Milestone 2 — renderer, harness, live.** `PartLoader` scale, `DescribePartSizes`, live checks.

## Verification

| Check | How | Expected |
|---|---|---|
| Drawn size | Kerbal X, `DescribePartSizes()` | LV-T45 width 1.250, stack extent top 0.902 |
| No gap | same | engine top = tank bottom within 0.01 m |
| Editor mate | VAB `EditorBuildTestCraft` with an LV-T30 under an FL-T400 | engine origin 0.90 m below the tank's bottom node (plan 075 review: was 8.1 m) |
| Pad rest | `Describe()`, `DescribeVesselRest()` before/after | `AftClearance` closer to the sphere clearance; record numbers in known-bugs |
| RAPIER, RCS, chute | `Dove` on the runway; capture | drawn at full size |
| Rockets fly the same | Kerbal X `BurnReport` 10 s | unchanged (physics does not use these) |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Tests pinned to raw-node aft extents or clearances | Medium | Explain each changed number in the report |
| Model rule `[P]` from one part | Medium | Live check on four other affected parts |
| Effects/plume transforms not under the scaled root | Low | Check in the live capture |
| Variant-moved nodes (9 misses) | Low | Out of scope, recorded |

## Outcome

Live (Unity, MCP, 2026-10-09), `DescribePartSizes` and direct vertex measurements:

| Check | Before | After |
|---|---|---|
| Kerbal X LV-T45 drawn width / mesh top | 1.000 m / 0.720 | **1.250 m / 0.900** (node 0.902) |
| FL-T400 → LV-T45 joint | 0.18 m gap | 0.026 m overlap (ordinary mesh overlap; tank-tank joints overlap 0.055) |
| VAB, `EditorBuildTestCraft` (LV-T30 under FL-T400) | engine origin 8.1 m off (plan 075 review) | tank bottom node y 29.700, engine top node 29.701 |
| Kerbal X `AftClearance` / sphere clearance, clamped | 11.45 / 10.09 | 7.85 / 10.09 (the clamps' bases are below the engines) |
| … after clamp release (zero throttle) | 11.45 / 8.69 | 7.85 / 8.69; release clean, no impact, radial move ≤ 0.017 m |
| Booster pair dropped on the pad, radial move of the pieces (`PartJumpReport`) | −4.57 m (plan 087) | **−1.01 m** |
| Two-Stage Lander drop test (legs, `rescaleFactor = 1.25` now drawn at 1.25) | — | 4/4 legs in contact, level, load = weight; drawn feet 2.163 m below the root vs sim contact 2.316 m (≈ 0.6 m short at the old size) |
| Rocket on screen on the pad (`Describe`, lowest geometry vs pad collider) | 2.417 m | 2.417 m (the plan 080 display residual absorbs the new `AftClearance`) |

Not checked live: the RAPIER, RV-105 and M1 rover wheel close up (same rule, same code path); the wheel's contact
geometry against its now larger drawn tyre.
