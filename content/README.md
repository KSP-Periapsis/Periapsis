# Periapsis demo content

**Synthetic first-party fixtures** for Headless and unit tests.  
**Not** stock Kerbol system numbers and **not** extracted from game assets.

| File | Purpose |
|---|---|
| `demo-bodies.cfg` | `BODY` nodes (Periapsis schema) |

## Bodies (`demo-bodies.cfg`)

| Id | Role | Notes |
|---|---|---|
| 1 | System root (star-like) | Large µ and SOI; no atmosphere |
| 2 | Primary planet | ~Kerbin-scale toy; optional exponential atmosphere params |
| 3 | Moon of 2 | Nested SOI for deepest-domain tests |

Atmosphere fields on body 2 are demo design values for aero/thermal smokes, not stock tables.

## Loading

Headless tries, in order:

1. `--bodies <path>` if passed  
2. `content/demo-bodies.cfg` under current directory  
3. `content/demo-bodies.cfg` next to the Headless assembly (repo layout when run from build output)

## Legal

No game data is redistributed here. Paths to a player install are never hardcoded.
