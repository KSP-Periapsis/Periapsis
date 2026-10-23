# 578 — Re-entry heating: the config's convective law, a skin and an interior, fitted to the capsule reading

**Target measurement:** `docs/observations/OBS-2026-10-23-capsule-reentry-reconstruction.md` and its CSV. **Reconstruction-sourced (its §0):
everything here that cites it is `[P]` at most.** Task doc: `578-reentry-heating-fit-task.md`. Follows 572 (it left the convective law
and the skin/interior split as structural gaps) and 576 (wake).

## Problem

Plan 572 measured a lone pod's re-entry and found two structural deviations from `Physics.cfg`: the convective coefficient was
`150 x density x speed` (plan 070's stand-in) where the config has a low-Mach and a high-Mach form, a blend, a turbulent multiplier and
an area switch; and a part had one lumped temperature where the config has a skin and an interior. The config gives the exponents and
scalars but not the conversion to watts, so the law was not adopted without a reading. The reading now exists (capsule, 0.94 t, 80 x 30 km
from apoapsis, retrograde hold, 10 Hz, per-part temperatures and fluxes).

## Change

- `sim/Thermal/ConvectionLaw.cs`: the config's law. `h = UnitScale x ((1-w) x 8.14 x 4 x rho^0.5 x (v/1000) + w x 7 x rho^0.5 x (v/1000)^3)`,
  `w = clamp((M-2)/3)^3`; turbulent multiplier 1 -> 50 on speed x density x Cd between 100 and 200; the convection area goes from the
  all-face area (Mach 0.8) to the exposed cross-section (Mach 1.5). Every key is read from `Physics.cfg` (`PhysicsConfig` gained them).
- **The one fitted constant:** `ConvectionLaw.DefaultUnitScale = 108` W m^-2 K^-1 per unit of the form with the speed in km/s, fitted to the
  reading's pod convective flux column. Why km/s: in m/s the same data gives 1e-7 for the high form and 0.13 for the low one, in km/s both
  come to about 100 (the reading's own vessel coefficient over the form: 100.2 for Mach 5.5 to 7.1, 127 to 130 below Mach 1), so one scale
  serves both forms. The flux column asks 8 % more than the coefficient column because its flux over coefficient and temperature
  difference is a 1.3 to 1.55 m^2 area against the 1.21 m^2 of exposure for the same attitude; the 8 % is that area, kept in the constant.
- `PartThermalModel`: a part with `SkinCapacity > 0` is two nodes. The skin (`800 J/K per m^2` of face area: the reading's skin thermal
  masses over radiating areas are 5.11/6.39 and 0.73/0.91 kJ/K/m^2, i.e. 1 kg/m^2 at 800 J/kg/K) takes the flow's convection and radiates;
  the interior (the part's mass x 800 x modifier) takes engine heat and the part-to-part conduction; between them a conductance
  `0.005 x 120 x skinInternalConductionMult x heatConductivity x area x 2750` W/K (config factors; the 2750 is the second fitted
  constant: the reading's pod flux over its skin-to-interior temperature difference is 685 W/K and constant to 1 % from 330 to 1,400 K of
  skin, the chute's 207 W/K). Both nodes are implicit, so no step overshoots. A part with no skin capacity is the lumped part it was.
- Limits split: the interior has `maxTemp`, the skin `skinMaxTemp` (each falling back to the other). A part is over when either is.
- Shields (parts with ablator) keep their one lumped temperature (plan 118's ablation is tuned for it); they take the new convective law.
- Session: the skin temperature lives in the thermal workspace and a by-id map (not saved: a loaded game starts every skin at its part's
  stored temperature; on rails it is reset to the interior). `PartThermalReadout` gained `SkinKelvin`/`SkinLimitKelvin` and its `Ratio` is
  the hotter of the two; `ThermalBudget` reports the skin, the skin's convective power and the skin-to-interior power.
- A chute with its canopy open has the canopy (its own temperature) in the flow: the packed part is not exposed. (With a skin of 800 J/K
  per m^2 the part would reach its limit in a fraction of a second, before the cloth, which has a heat capacity, burned.)
- A part wholly in a wake keeps `WakeShadow.LeakAreaSquareMetres` = 0.13 m^2 of flow area (fitted: the reading's chute, behind the
  pod, reached 907 K, which needs about 110 kW, about 0.1 m^2). An absolute area, not a share of the part: 11 % of the faces, or 35 % of the
  silhouette, made plan 576's science module overheat again. A part with no exposed area at all (a closed bay) stays at none.
- `fullConvectionAreaMin = 0.2` is read but not used (`FittedFullAreaMin = 0`): with 0.2 the pod's peak flux is 1.68 x the reading's.

## Not done / limits

- Part-to-part skin conduction (`skinSkinConductionFactor`) is not modelled: parts conduct through their interiors as before.
- The turbulent multiplier uses a stand-in drag coefficient of 0.5 (the cube coefficient is not handed to the thermal step) [H]; the
  reading shows no turbulent boost up to speed x density = 125 at Mach 0.46.
- The low-Mach side is 20 to 30 % under the reading's cooling flux at 15 km (the reading's low-Mach coefficient is 27 % above the form with
  the same unit; one scale was kept). The skin peaks 3 s after the flux peak, the reading's 10 s.
- Space radiates to the designed 280 K ambient (`PartThermalModel.SpaceAmbientKelvin`), not the config's 4 K; solar flux is not modelled.
- Canopy tests that opened a chute at 20 km and 2,000 m/s moved to 13 km and 1,800 m/s: the new law heats a canopy there about 9 times less.
