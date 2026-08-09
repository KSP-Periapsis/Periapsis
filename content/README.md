# Periapsis demo content

**Synthetic first-party fixtures** for Headless and unit tests.  
**Not** stock Kerbol system numbers and **not** extracted from game assets.

| File | Purpose |
|---|---|
| `demo-bodies.cfg` | `BODY` nodes (Periapsis schema) |
| `demo-parts.cfg` | Minimal `PART` definitions (name + mass) |
| `demo-craft.craft` | Two-part craft using those definitions |

## Bodies (`demo-bodies.cfg`)

| Id | Role | Notes |
|---|---|---|
| 1 | System root (star-like) | Large µ and SOI; no atmosphere |
| 2 | Primary planet | ~Kerbin-scale toy; optional exponential atmosphere params |
| 3 | Moon of 2 | Nested SOI for deepest-domain tests |

Atmosphere fields on body 2 are demo design values for aero/thermal smokes, not stock tables.

## Parts (`demo-parts.cfg`)

| Name | Mass (kg) | Role |
|---|---|---|
| `demo.probeCore` | 1.5 | Command-ish core |
| `demo.fuelTank` | 4.0 | Offset tank so assembly CoM ≠ origin |

Masses are SI-style kg for clean-room tests (not stock tonnes).

## Craft (`demo-craft.craft`)

- Ship name: `Demo Probe`
- Two PART instances with `pos` offsets and mutual `link` lines
- Dry mass = 5.5; CoM offset along +Y when assembled

## Loading

Headless tries, in order:

1. Explicit `--bodies` / `--craft` / `--parts` paths when passed  
2. `content/<file>` under current directory  
3. `content/<file>` resolved from the Headless assembly (repo layout when run from build output)

Default: if demo craft + parts are found, Headless spawns the craft; otherwise a massless probe. Use `--probe` to force the probe.

```powershell
dotnet run --project tools/Headless -- --steps 5 --dt 1
dotnet run --project tools/Headless -- --steps 5 --dt 1 --craft content/demo-craft.craft --parts content/demo-parts.cfg --bodies content/demo-bodies.cfg --body 2 --alt 200000
```

## Legal

No game data is redistributed here. Paths to a player install are never hardcoded.
