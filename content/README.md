# Periapsis demo content

**Synthetic first-party fixtures** for Headless and unit tests.  
**Not** stock Kerbol system numbers and **not** extracted from game assets.

| File | Purpose |
|---|---|
| `demo-bodies.cfg` | `BODY` nodes (Periapsis schema) |
| `demo-parts.cfg` | `PART` defs + nested `RESOURCE` on fuel tank |
| `demo-craft.craft` | Two-part craft using those definitions |
| `demo-resources.cfg` | `RESOURCE_DEFINITION` (LiquidFuel density) |

## Bodies (`demo-bodies.cfg`)

| Id | Role | Notes |
|---|---|---|
| 1 | System root (star-like) | Large µ and SOI; no atmosphere |
| 2 | Primary planet | ~Kerbin-scale toy; optional exponential atmosphere params |
| 3 | Moon of 2 | Nested SOI for deepest-domain tests |

Atmosphere fields on body 2 are demo design values for aero/thermal smokes, not stock tables.

## Parts (`demo-parts.cfg`)

| Name | Mass (kg) | Resource |
|---|---|---|
| `demo.probeCore` | 1.5 | — |
| `demo.fuelTank` | 4.0 | `LiquidFuel` 80/80 |

Dry mass sum = **5.5**. With `LiquidFuel` density **0.005** → propellant mass **0.4**, wet **5.9**.

## Craft (`demo-craft.craft`)

- Ship name: `Demo Probe`
- Two PART instances with `pos` offsets and mutual `link` lines
- Inventory tanks built from part-definition `RESOURCE` blocks at spawn

## Resources (`demo-resources.cfg`)

| Name | Density (kg/unit) |
|---|---|
| `LiquidFuel` | 0.005 |

## Headless thruster (physics mode)

Fixed synthetic constants in Headless (not stock engines):

| Parameter | Value |
|---|---|
| Propellant | `LiquidFuel` |
| Isp | 250 s |
| ṁ | 0.02 kg/s |
| Direction | prograde (velocity) when firing |

```powershell
dotnet run --project tools/Headless -- --steps 20 --dt 1 --physics --burn-seconds 5
dotnet run --project tools/Headless -- --craft content/demo-craft.craft --parts content/demo-parts.cfg --bodies content/demo-bodies.cfg --body 2 --alt 200000 --physics --burn-seconds 5 --steps 20 --dt 1
```

## Loading

Headless tries, in order:

1. Explicit `--bodies` / `--craft` / `--parts` / `--resources` paths when passed  
2. `content/<file>` under current directory  
3. `content/<file>` resolved from the Headless assembly (repo layout when run from build output)

Default: if demo craft + parts are found, Headless spawns the craft; otherwise a massless probe. Use `--probe` to force the probe.

## Legal

No game data is redistributed here. Paths to a player install are never hardcoded.
