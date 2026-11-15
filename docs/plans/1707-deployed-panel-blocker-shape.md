# Plan 1707: a deployed solar panel blocks other parts' rays from its deployed shape

**Fixes:** the open entry in `known-bugs.md` left by plan 1703 ("a deployed solar panel's own shape is its stored (folded) pose, in the shade of other parts").

## Problem

Plan 1703 cast a panel's own shade rays from its deployed sun-catching surface, but the panel's **shape**, which other parts' rays meet, was still the model file's stored pose. The stock
1x6 (`solarPanels4`) is stored folded against the tank. So a deployed panel blocked other panels where the folded panel sits, and a panel was not blocked by a part standing where its
deployed face is. Only the blocker side was wrong; the sun-catching surface was already right.

## Design

- **Deployed hull points** (`data/Parts/PartHullPoints.BuildDeployed`, `PartMeshBounds.ForEachVertexPosed`). The model's render meshes are walked the way `FromModel` walks them, with
  every node that `DeployedSurfacePose.Of` gives a pose for (the deploy clip at its end, keyed by path from the root) taken at that pose; other nodes keep their stored pose. The
  support points are the same `Points` pass as the stored hull. A part with several MODEL blocks keeps its stored hull.
- **Built once at load** for the solar panels only (`DemoFreePlaySession`, next to the sun-catching surfaces; the install root is the same one), held as `_panelDeployedHulls`.
- **Choice of shape** (`SolarPanelShade.BuildShapes`, new optional `deployStates` and `deployedHulls`): a part whose `DeployState` is `Extended` takes its deployed hull when it has
  one, else the stored hull. A retracted panel (and a leg, an antenna, anything with no deployed hull) is unchanged.
- **Cache** (`SolarPanelShadeCache.Update`): the parts with a deployed hull and their extended flags are kept at each shape build; a flag that differs from the state now
  rebuilds the shape table and measures at once (not on the 0.25 s interval). A panel settles into its deployed pose at the end of its 5 s transition, so this is one rebuild per
  deploy or retract, never per step. The cost per cache update is one lookup per deployable panel.
- The per-step update, the harness accessor (`PanelShadeRays`) and the catch-up path all pass the states and the table.

Chosen with the sun-catching surface's rule: a panel's own rays use its deployed surface whatever its state (plan 1703, unchanged here), and a blocker uses the shape of its state.

## Not in this plan

- Antennas, radiators and legs with a deploy clip keep the stored hull as a blocker. Only solar panels are asked for; the table is keyed by part key and nothing stops a later plan adding them.
- A panel that is mid-transition (`Extending`, `Retracting`) keeps the shape it had: the folded one until it reaches `Extended`, the deployed one until `Retracted`. The head draws the clip
  mid-way; a shape that followed the clip would rebuild every step of a 5 s transition.
- The box fallback (a part with no mesh hull) is still the stored box. A deployable with no mesh hull is not in the solar panel table in the install.
- The deployed table has the default key of each panel only. A panel variant or B9 subtype with its own mesh takes the default's deployed hull when it is extended (its stored hull is
  per variant). No stock solar panel in the install was checked for variants; a panel with one needs its own deployed entries.

## Outcome

- `Plan1707_the_deployed_1x6_hull_lies_out_from_its_stored_hull` (install): the stock 1x6's support points at the deployed end lie out from the stored ones by more than 0.5 m (numbers in the test output).
- `Plan1707_a_deployed_panel_shades_the_panel_behind_it_from_its_deployed_hull_and_a_folded_one_does_not` (synthetic): panel A extended shades panel B (blocker A); folded A, or no deployed hull, does not; A is never its own blocker; the cache re-measures at once when A settles and when it folds back.
- `dotnet test --filter SolarPanelShade`: 21 passed, including the install tests (`PERIAPSIS_KSP_INSTALL` set).
- Harness `solar-shade`, `-site orbit`, base craft (`four-1x6-ra2.craft`): twelve readings (3 sun directions x 4 panels) all 1.00, no failures.
- Harness, cover craft (`four-1x6-ra2-cover.craft`): panel 0 reads 0.78 and 0.44 (upper-right, far side), blocked by `fuelTank_7`, as plan 1703 recorded; panel 2 reads 0.89 by the same tank in the
  upper-right sun. The same readings come from the tree without this plan (run with the changes stashed), so the tank is the only blocker in both: no panel blocked a panel in the
  harness, which is the case the unit test covers.
- Quick tier: Data 1346 passed, Sim 6151 passed (1 skipped, pre-existing), two `Passed!` lines, no warnings. Build: `sim` and `godot` 0 warnings, 0 errors.

Not verified: the owner's craft (the RA-2 layout); a panel shading a panel in a real craft (only the synthetic test); a frame cost measured in a flight; whether the 26-sided slab hull over-states a thin
deployed plate's shadow on diagonal rays (the stored hull had the same model, plan 1677, so this is not new).
