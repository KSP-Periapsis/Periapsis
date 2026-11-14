# Plan 1677: solar panel shade against part shapes, with partial power

**Fixes:** owner report 2026-11-14: a panel reads "Blocked" when only a tiny part of it is covered.

## Problem

Owner's scene: the small monopropellant engine (O-10) on the end of a tank, a 1x6 panel on that tank's side, the sun along the tank's axis beyond the engine. The engine
hardly covers the panel, yet the panel read "Blocked by O-10" and made nothing. Plan 1577 cast one ray from the centre of the panel's drag box against every other part's drag
box (shrunk to 85 %). The O-10's drag box is 0.49 x 1.10 x 0.61 m; its drawn mesh is about 0.20 x 0.44 x 0.23 m, so the box stood over the panel's middle while the engine
does not. Reproduced with the install's parts both in a unit test and in the game (`-harness partwindow`, below).

## Design (orchestrator decision; owner: "depends on performance")

- `SolarPanelShade.BuildShapes`: each part is its **mesh hull** (`PartHullPoints`, the points plan 541 already loads for the ground contact; looked up through the shared
  `SupportPointCache.TryHullOf`): a 13-axis slab hull in the part's own frame (3 box axes, 6 edge diagonals, 4 corner diagonals; each slab the least and greatest extent of
  the mesh along it, read once per point array through a `ConditionalWeakTable`). A round tank is an octagonal prism around its skin, not a square box 0.26 m beyond it. A part
  with no hull keeps the plan 1577 drag box at 85 %.
- Rays: a 3 x 3 grid over the panel's own face (the two of its hull-box axes most across the sun, 80 % of the half extents). A ray is shaded by the first part it meets.
  `ShadeResult.Blocked` (panel id to the nearest part on the middle ray) when every ray is shaded, `ShadeResult.LitShare` (share of rays that see the sun) when some are,
  nothing when none are. **Owner design choice over the original**, which is all-or-nothing from one ray at the suncatcher transform: the orchestrator's brief said partial
  power if the cost stays small (it does, see Outcome).
- `ElectricalSystem.StepPool(..., panelLitShare)` multiplies a partly shaded panel's output by its share; the physics step, the rails sub-steps and the other-vessel
  catch-up (shapes built once per catch-up) pass it. `GetSolarPanelExposure` scales the part window's fraction the same way; "Blocked by" shows only for a fully blocked panel.
- A candidate pass first keeps only the parts whose bounding sphere comes within the grid's reach of the middle ray, so the 9 rays test a short list.

Known limits: the hull is the model's default pose (a deployable panel's stowed mesh, its extended blades are not part of its own shape and not shaded by its own blades);
the grid comes from the panel's hull box, not the suncatcher transform (the model transforms are still not read for this).

## Outcome

In game, `-harness partwindow` with `PERIAPSIS_PARTWINDOW_PART=solarPanels4`, `-site pad -sun-elevation 80`, a four-part craft (fuelTank, O-10 on the tank side 0.9 m
above a deployed 1x6 panel in the same column, probe core; the craft file is not committed):

| build | part window |
|---|---|
| `origin/main` | "Blocked by O-10 "Puff" MonoPropellant Fuel Engine" (0 EC/s) |
| this branch | "Sun: 66%, 1.09 EC/s"; `-harness physics-rate` reports `partlyShadedPanels: solarPanels4_3 0.78` |

`SolarPanelShadeInstallTests` (install parts, panels on four sides of the tank, mount turned 0 and 90 degrees): engine on the sunward end, all four panels 1.00 (drag boxes: also
clear); engine on the side over panel 0, drag boxes "blocked" (turn 0) or 0.33 (turn 90), hulls 0.78 and 0.67; a second tank standing over panel 0 still blocks it (share 0,
named), the panel on the far side stays 1.00.

Cost, 601-part bench craft (`tools/gen-big-craft.py`, 8 copies, 16 panels), `-harness physics-rate -rate-script idle`, `PERIAPSIS_FRAME_PROF=1 PERIAPSIS_QUALITY=0`, two runs each
alternating with an `origin/main` worktree, `ec.panel-shade` scope:

| build | mean ms/frame | worst frame | whole run | panels blocked / partly lit |
|---|---|---|---|---|
| `origin/main` | 0.0036, 0.0030 | 0.353, 0.287 ms | 20.5, 18.0 ms | 13 / - |
| this branch | 0.004, 0.006 | 0.581, 0.561 ms | 6.4, 10.5 ms | 10 / 2 (0.33 each) |

Unit bench (600 parts, 40 panels, `SolarPanelShadeTests`): one cast of every panel 0.21 to 0.26 ms before; after 0.27 to 0.48 ms with boxes and 0.73 to 1.35 ms with hulls (9 rays per
panel); the shape build 0.9 to 2.6 ms (box build before: 1.4 to 3.3 ms on the same shared machine, so its bound went from 2 to 4 ms; it runs once per part list). The cast runs at most
4 times a second and only when the sun moved on the craft.

Tests: `SolarPanelShadeTests` 10 (new: edge share 6/9 and pool output equal to share x open output, a wide hull blocks and names, a narrow one leaves the corners lit, a ray past
a round tank's 45-degree side passes where the box stopped it; cost with boxes and hulls), `SolarPanelShadeInstallTests` 1; `Electrical*`, `SupportPointCache*`, `SolarPanel*` pass
(59). Harness: the single-part `partwindow` script waits 240 frames for a tracking panel to settle and compares numbers by shape (a lit panel's readout drifts 66 % to 67 %
between window refreshes). Quick tier: two `Passed!` lines. 0 warnings (`sim`, `godot`).
