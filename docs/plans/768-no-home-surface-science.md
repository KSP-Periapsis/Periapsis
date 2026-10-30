# Plan 768: no collect-science contract for the home body's surface

**Fixes:** `backlog/contract-rebalance.md` bullet "No science data from the surface of the home body" (deleted).

**Decision (owner, 2026-10-30; our own design, an improvement on the original):** a thermometer on the pad completed it, so it is too easy. Home space science and other bodies' surfaces stay.

**Fix:** `ContractGenerator.MakeScience` adds the Surface option only for a non-home body whose landing is reached. Accepted contracts in saves are untouched.

**Check:** `ScienceHomeSurface768Tests` sweeps 300 seeds: no home-surface offer, home space and Moon surface still offered.
