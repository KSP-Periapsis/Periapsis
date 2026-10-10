# 118-heat-shield-ablation.md — Heat shields burn ablator

**Status:** DONE (2026-10-10). Heat shields burn ablator ([H] zero-order Arrhenius rate), carry heat away at
6 MJ/kg and insulate the part behind while ablating; a shield can run dry. Char visuals and canopy heat limits deferred.
**Branch:** `118-heat-shield-ablation`
**Picks up:** backlog `heat-shields-and-ablation.md`, the ablation half. The canopy heat limits (chute keys) stay in
the stub.

## Goal

A heat shield spends its ablator during re-entry. While ablator remains it carries heat away and insulates the part
behind it; a shield that runs dry stops protecting. A shallow re-entry costs a fraction of the ablator; a steep one,
or a small shield, can burn through.

## Problem

Plan 070 heats every part (one lumped temperature per part, convection toward a recovery temperature, radiation,
conduction along the assembly tree, an overheat limit). A heat shield is only a part with a high `maxTemp` (3300 K):
- its `Ablator` resource never changes;
- it conducts heat into the pod like any other part.

`ModuleAblator` is not read.

Corpus census (plan 118, the reference install's `GameData`): **8 of 8** `ModuleAblator` blocks carry the same keys
and values.

| Key | Value |
|---|---|
| `ablativeResource` | `Ablator` |
| `lossExp` | −7500 |
| `lossConst` | 0.1 |
| `pyrolysisLossFactor` | 6000 |
| `reentryConductivity` | 0.01 |
| `ablationTempThresh` | 500 |
| `useChar` / `charModuleName` | `True` / `shieldChar` |

Ablator per part: 50 / 200 / 500 / 800 / 1800 units on the shields (0.625, 1.25, 1.875, 2.5, 3.75 m), and 20 on each
of the three KV pods (`maxTemp` 1400). `Ablator` has density 0.001 t per unit (1 kg) and `hsp` 400.

## Solution (engineering model, [H] throughout)

What the keys mean is not documented beyond their names and values. This is a designed model that reads them; every
use below is **[H]**, labelled in code, and tuned only by the acceptance cases.

1. **Data.** `AblatorData` parses `ModuleAblator` into: resource name, `lossExp`, `lossConst`, `pyrolysisLossFactor`,
   `reentryConductivity`, `ablationTempThresh`. Test: 8 entries with the census values.
2. **Rate.** Above `ablationTempThresh`, ablator is lost at an Arrhenius-shaped rate,
   `dm/dt = lossConst × exp(lossExp / T) × m_max`, clamped so the remaining mass never goes below 0 (per substep,
   `dm = min(m, rate × h)` with `rate` in kg/s). Here `m_max` is the part's full ablator mass (its tank's max amount ×
   density) and T is the shield's temperature. It is steeply temperature-dependent: the fraction of `m_max` lost per
   second is ≈ 0.0024 at 2000 K and ≈ 0.0082 at 3000 K. Below the threshold, nothing is lost. [H].
   The first cut used `× m` (the remaining mass). Live evidence showed that is first-order and never runs dry: with
   HeatShield1 at 100 of 200 units, repeated runs at 4200 m/s and −12° each used about 35 % of what was left
   (63 → 41.5 → 26.7 → 17.0 units), asymptotic. Scaling with `m_max` makes loss linear in time, so a shield held hot
   runs dry in about `m / (lossConst exp(lossExp/T) m_max)`.
3. **Cooling.** The mass lost carries heat away: `Q = pyrolysisLossFactor × 1000 J/kg × dm`, so 6 MJ/kg. This is
   removed from the shield's heat each step.
4. **Insulation.** While its ablator is above zero, the shield's conduction to its neighbours is scaled by
   `reentryConductivity` (0.01). At zero it conducts as any other part.
5. **Resource.** The loss drains the part's `Ablator` from the vessel inventory, so mass, the resource panel and the
   save all follow. Integrated in the thermal step, substepped as it already is.
6. **Readout.** The thermal readout line for a shield shows ablator left (amount / max).

Out of scope: char visuals (`useChar`); canopy heat limits; aerodynamic stability of an unshielded stack (070's other
entry).

## Verification

- Sim tests:
  - rate formula values at 1000, 2000 and 3000 K, and none below 500 K;
  - an energy check (heat removed = 6 MJ/kg × mass lost);
  - insulation (a hot shield with ablator heats its pod about 100x more slowly than without);
  - the drained resource changes vessel mass;
  - an empty shield conducts normally;
  - substep and warp stability.
- Live (`PlaceOnReentry` + `ReentryRun`), a capsule with `HeatShield1`, retrograde:
  - at 2300 m/s and −3° (070's case) it survives with ablator left; record the fraction used and the pod's peak
    against 070's 380 K;
  - a steeper, faster case uses more;
  - `HeatShield0` (50 units) on the same pod in a hard case can run dry and then let heat through.

## Outcome

- `AblatorData`: the corpus test finds 8 of 8 blocks with the census values. `PartThermalModel.StepAblating`
  implements the rate, the cooling (capped so it never cools the shield below the threshold), and insulation while
  ablating. The session drains the part's `Ablator` tank; vessel mass and the readout follow. Plain parts are
  bit-identical (asserted).
- `dotnet test`: Data 709, Sim 1884.
- **Correction during review.** The first implementation used a first-order rate (× remaining). Live, each hard pass
  burned about 35% of what was left (63 → 41.5 → 26.7 → 17.0 units), so a shield could never run dry. The rate is
  now zero-order (× maximum), §2.
- **Live, stock Science Jr staged to its 7-part capsule** (its `HeatShield1` carries 100 of 200 units), 70 km,
  retrograde. Compare plan 070: shield 2159 K, pod 380 K, without ablation.

  | Case | Ablator | Shield peak | Pod peak |
  |---|---|---|---|
  | 2300 m/s, −3° | 100 → 74.5 (25.5 % used) | 1811 K | 325 K |
  | 3200 m/s, −10° | 74.5 → 34.0 | 2260 K | 315 K (the exposed barometer overheats) |
  | 4200 m/s, −12° | 34.0 → 0, ran dry at 54 s | 2556 K | 349 K |
  | Same, already dry | 0 | 2995 K (91 %) | 380 K |

- Harness: `DescribeThermal` shows ablator on shield lines. `ReentryRun` prints ablator used per part and a
  "ran dry" event. Its "ran dry at t=0" line for a shield that starts empty is cosmetic.
