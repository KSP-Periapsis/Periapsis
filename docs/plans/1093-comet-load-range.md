# Plan 1093: a comet's own load range

**What.** `CometDefs.cfg` overrides the vessel load ranges for comets: load 150 km, unload 151 km (pack 1.1 km and unpack 1 km do nothing here, a comet never leaves rails). A comet's nucleus is drawn from 150 km and stays drawn to 151 km (`CometRules.LoadRangeMetres`, `UnloadRangeMetres`, `DrawRange`; used by `AsteroidNodes`); a rock keeps its 100 km `[H]`. The install test compares the two keys with the file.

**Check.** `CometTests.A_comet_is_drawn_from_150_km_and_stays_to_151_km_while_a_rock_keeps_its_own_range`, the install-tier numbers test, harness `comets` and `asteroids` still pass.

**Left (stub):** geysers and near dust, weighted ion colours, comet contracts (contracts agent).
