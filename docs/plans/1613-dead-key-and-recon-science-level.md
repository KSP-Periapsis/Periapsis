# 1613: dead string key, and the mod science level of DMagic parts

**Status:** done. Owner pre-approved.

## Problem

1. `OwnTextTests.Every_key_the_code_asks_for_is_in_the_table` failed on main: `#PERI_hubc_resume_flight` was in the seven string tables, but nothing asks for it since plan 1608.
2. The DMagic port ignored a part's `totalScienceLevel`. Plan 1611 measured a recon scope in a 100 km orbit at 120 science from our port against 60 from the mod's own DLL.

## Change

1. The key is deleted from all seven `data/Strings/*.cfg`.
2. The mod's published code (`DMModuleScienceAnimate`, a field defaulting to 1) scales the data an experiment files by the level, and when the level is below 1 also caps the subject's cumulative science at level times its cap. `DMagicScienceModuleDefinition` now writes `periapsisResultScale` into the stock experiment node when the level is not 1; `ScienceExperimentModule.ResultScale` reads it (default 1) and `ScienceShareOf` multiplies the result by it. The key is generic (no mod name in the core). Parts that set it in the corpus: SmallRecon 0.5, SIGINT_Small 0.4 (LargeRecon, SIGINT, SIGINT_End: 1).
3. `[H]` gap: the cumulative cap (level x cap over several runs) is not applied; only each result is scaled.

## Outcome

- Before: the data test failed with `#PERI_hubc_resume_flight`; after: 18 of 18 `OwnTextTests` pass.
- New test `A_total_science_level_becomes_the_result_scale_of_the_stock_experiment` (0.5, 1 and absent). The in-orbit 60 against 120 reading was not re-measured here (no mod corpus run); the scaling is the factor 0.5 that plan 1611 found missing.
