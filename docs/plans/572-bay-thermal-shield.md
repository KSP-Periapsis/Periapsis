# 572 — Parts inside a closed bay do not heat up

Owner report 2026-10-23: "Objects inside a service bay get destroyed by heat." A second item (same thermal step): a capsule
re-entering from 80 km circular reached about 95 % of its limit.

## Diagnosis

The exposure side was already right: `DemoFreePlaySession.BuildThermalSnapshot` calls `ApplyEnclosures` (closed fairings and closed
bays, `CargoBayAero.Apply`, door state from `DeployStates`), the same set the drag reads, and `VesselAeroSampler.TryPartExposure`
gives a shielded part no exposed area. What was missing is conduction: every parent link conducted at full strength, so a probe
inside a bay was heated through the bay's hot skin. `Physics.cfg` has `shieldedConductionFactor = 0.01` ("multiplier to conduction
when this part's shielded status does not match the connected part's"), which the model never read.

## Change

- `PhysicsConfig.ShieldedConductionFactor` (read from `Physics.cfg`, default 0.01).
- `BuildThermalSnapshot`: when a shielded set exists, the links handed to the model are the workspace's `ScaledLinks`, rewritten in
  place each step (no allocation once the list has grown): a link whose two ends differ in shielded status gets the factor. The
  set is the live one, so opening the doors restores full conduction and exposure at the next step.
- Test `BayThermalShield572Tests` (corpus): service bay with a probe core inside and one on the outer node at 35 km, 2,300 m/s.

## Outcome (bay)

Inner probe: exposed area 0, link conductance 1.6 W/K (was 160), peak 261 K; outer probe: exposed 0.405 m2, peak 470 K in the
10 s run. Opening vs closing is covered by `CargoBayShielding194Tests` (the set) and the same set feeds the thermal step.
Not done: `ApplyEnclosures` still makes a new `HashSet` per call while a bay or fairing is closed (pre-existing from plan 194/131,
also on the drag path); caching it by the deploy state is a follow-up for plan 500's allocation goal.

## Re-entry heating of a pod (measurement)

`PodReentry572Tests` (corpus, measurement): a lone Mk1 pod (`mk1pod.v2`) from 80 km circular (2,235 m/s at apoapsis, periapsis
~30 km), heat shield (bottom) into the flow, 0.1 s steps, to 1 km:

| Craft | Part | Peak | Limit | Fraction |
|---|---|---|---|---|
| pod alone | pod | 863 K | 1,200 K | 0.72 |
| pod + HeatShield1 | pod | 285 K | 1,200 K | 0.24 |
| pod + HeatShield1 | shield | 1,864 K | 3,300 K | 0.57 |

The owner's 95 % is not reproduced with the pod flying shield (or base) first; a different attitude or a steeper path would
differ (not measured).

Inputs compared with `Physics.cfg` (no values changed):

- The model's convective coefficient is `150 x density x speed` ([H], plan 070), times the difficulty `ReentryHeatScale` (1.0).
  The config's form is different: low Mach `newtonianConvectionFactorBase 8.14 x newtonianConvectionFactorTotal 4 x density^0.5 x
  speed`, high Mach `machConvectionFactor 7 x density^0.5 x speed^3`, blended over Mach 2..5 with exponent 3, then
  `turbulentConvection*` (x50 above pseudo-Reynolds 200) and an area that goes from wetted to cross-section between Mach 0.8 and
  1.5. The recovery temperature and its Mach blend already follow the config (plan 130).
- There is one lumped temperature per part. The config has a skin and an internal temperature with `skinSkinConductionFactor
  0.003`, `skinInternalConductionFactor 0.005`, `conductionFactor 120`; the limits are per part.
- Radiation: the model radiates `eps sigma A (T^4 - T_amb^4)` with ambient 280 K in space; the config has `radiationFactor 1`,
  `spaceTemperature 4`, solar flux.

These are structural deviations (a different convective law, no skin/internal split), not a wrong constant. Adopting the config's
law needs its unit convention (the config states the exponents and scalars but not the conversion to W), so it was not done
without a reference reading; no fudge factor was applied. Next step: a plan to take one shipped-game reading of a pod's skin
temperature at a known altitude and speed, then fit the unit of the config's law to it.

*Done in plan 578:* the config's law, a skin and an interior per part, fitted to the capsule reading (`OBS-2026-10-23`, reconstruction, `[P]`).
