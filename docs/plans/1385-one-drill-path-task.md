# 1385 task: one drill path

Done by the author directly (owner pre-approved). Steps taken: shared harvester step gains source, flat charge, key and outcome; `AsteroidDrillSystem` reduced to the adapter; session builds rock runs and passes them through `ApplyCoreHeat` and the one step; `CoreHeatModel` takes a load (m) instead of a count; docs/25 §6.2, §10.1, §12.7 updated in place; tests updated and added. Acceptance: quick tier plus the drill, asteroid and core-heat tests (install-backed included) pass, no new warnings.
