# Plan 1710: every deployable part blocks the sun from its deployed shape

**Follows:** plan 1707 (a deployed solar panel blocks other panels from its deployed hull). Plan 1707 left antennas, radiators, legs and bay doors on their stored hull and said so under "Not in this plan".

## Problem

A deployable part shades a solar panel from its stored hull. The stored hull is the model's folded pose, so:

- a deployed antenna or dish beside a panel casts no shade where it stands out, and a folded one blocks a place it is not;
- a landing leg or radiator extended into a panel's rays is not a blocker;
- a panel passing through its transition keeps the shape it had at the start, so it can read a shade that is wrong for most of the move.

## Design

- **One general path.** `PartHullPoints.BuildDeployed` runs at load over every catalogue part that has a deploy clip (`DeployAnimationData.TryParse`), not only the solar panels. Each part's hull is the model walked at its clip's end (`DeployedSurfacePose.Of`), the same walk as plan 1707. Parts with several MODEL blocks keep their stored hull, as before.
- **Shape by state.** `SolarPanelShade.UsesDeployedShape(state)` is true when `DeployState.FractionTowardExtended >= DeployedShapeFraction` (0.5). A fully extended part is true, a retracted one false, a part in motion switches at the halfway point of its transition: an extending part takes its deployed hull past half way, a retracting one keeps it until half way and then takes the folded one. It replaces the plan 1707 test "fully extended". `BuildShapes`, `DeployablePartIndices` and the cache's flag check all use it.
- **Once per transition.** The cache already compares each deployable part's shape flag at every update, before its interval check (`DeployedMoved`). The flag flips once when the part crosses the halfway point, so the shape table is rebuilt once per transition, not per step, and not on the 0.25 s interval.
- **Retracted panels (plan 1710 point b).** A retracted panel makes no power (`ElectricalSystem`: a deployable generator counts only when `IsExtended`), and the part window does not show a shade for a retracted or moving panel (`DemoFreePlaySession`, the `!retracted` guard). Its own rays therefore have no effect on anything the player sees. Rather than add a second, folded sun-catcher surface to the panel table (its own plumbing through `SolarPanelEntry` and `EcVariableGenerator` for no visible result), a retracted panel stays unpowered and unread, as the original does. Its folded hull is still a blocker for other parts (plan 1707).
- **Session.** The table is named `_deployedHulls` (it covers every deployable part now; the old `_panelDeployedHulls` name is removed).

## Not in this plan

- The sun-catching surface of a retracted panel (see above).
- A deployable with several MODEL blocks (its stored hull stays).
- Variants or B9 subtypes with their own mesh take the default part's deployed hull (plan 1707's known limit, unchanged).

## Outcome

- Unit tests (`SolarPanelShadeTests`): `Plan1710_a_deployed_antenna_blocks_a_panel_from_its_deployed_shape_and_a_folded_one_does_not` (an antenna, not a panel, blocks while extended, not while retracted or without a deployed hull); `Plan1710_the_shape_switches_at_the_halfway_point_of_a_transition` (extending 0.4 folded, 0.6 deployed; retracting 0.4 deployed, 0.6 folded; the cache measures once when the part crosses halfway, not on the steps in between).
- Install test (`SolarPanelShadeInstallTests`): `Plan1710_the_deployed_RA2_antenna_hull_lies_out_from_its_stored_hull` (stock `longAntenna`: its deployed hull lies more than 0.1 m from the stored one).
- `dotnet test --filter SolarPanelShade` (install set): 24 passed.
- Harness `solar-shade`, `-site orbit`: base craft (`four-1x6-ra2.craft`) 12 of 12 readings 1.00, no failures, as plan 1707. Cover craft (`four-1x6-ra2-cover.craft`): panel 0 reads 0.78 and 0.44 and panel 2 reads 0.89, all blocked by `fuelTank_7`, the same readings as plans 1703 and 1707. The harness exits 1 on that craft because it lists every shaded panel as a failure by design; the same readings were recorded before this change.

## Not verified

- A flight with a deployed antenna, leg or radiator in the sun (the synthetic and install tests only).
- The owner's craft.
- The frame cost of building a deployed hull for every deploy-clip part at load (not timed in a flight).
- Whether a stock part's stored pose is ever its deployed one (a part stored deployed with state retracted would take its stored hull, which is what its state says).
