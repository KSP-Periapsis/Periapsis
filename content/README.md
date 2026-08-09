# Periapsis demo content

**Synthetic first-party fixtures** for Headless and unit tests.  
**Not** stock Kerbol system numbers and **not** extracted from game assets.

| File | Purpose |
|---|---|
| `demo-bodies.cfg` | `BODY` nodes (Periapsis schema) |
| `demo-parts.cfg` | `PART` defs + staged `RESOURCE` on fuel tank |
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
| `demo.fuelTank` | 4.0 | two `LiquidFuel` tanks (see stages) |

### Stages on tanks

| Tank order | Stage | Amount | Meaning |
|---|---|---|---|
| 1st | **1** | 30 | Upper / current stage at spawn |
| 2nd | **0** | 50 | Lower stage |

Total units still **80** → propellant mass **0.4** at density 0.005 → wet **5.9**.

`stage` is a local bookkeeping index for `ResourceFlowMode.StagePriority` and `Staging.ActivateStage` (not a full stock staging graph). Headless spawns demo craft with **`CurrentStage = 1`** by default (`--stage`).

Dry mass sum = **5.5**.

## Craft (`demo-craft.craft`)

- Ship name: `Demo Probe`
- Two PART instances with `pos` offsets and mutual `link` lines
- Inventory tanks built from part-definition `RESOURCE` blocks at spawn

## Resources (`demo-resources.cfg`)

| Name | Density (kg/unit) |
|---|---|
| `LiquidFuel` | 0.005 |

## Headless thruster + dual mode

Fixed synthetic constants in Headless (not stock engines):

| Parameter | Value |
|---|---|
| Propellant | `LiquidFuel` |
| Isp | 250 s |
| ṁ | 0.02 kg/s |
| Direction | prograde (velocity) when firing |
| Default flowMode | `AllVessel` (list order) |
| StagePriority | `--flow-mode StagePriority` drains stage-1 first at `CurrentStage=1` |

```powershell
# burn then coast → handoff to rails (stderr: mode: physics → mode: rails)
dotnet run --project tools/Headless -- --steps 30 --dt 1 --physics --burn-seconds 5

# stay in physics (no handoff)
dotnet run --project tools/Headless -- --steps 10 --dt 1 --physics --burn-seconds 3 --no-handoff

# StagePriority drain
dotnet run --project tools/Headless -- --steps 10 --dt 1 --physics --burn-seconds 3 --flow-mode StagePriority

# low-altitude atmosphere + drag (body 2 atm fields; synthetic Cd=0.2, A=0.001 m²)
dotnet run --project tools/Headless -- --steps 15 --dt 1 --physics --no-handoff --atmosphere --alt 15000 --burn-seconds 0
```

`--atmosphere` errors if the selected body has no `atmRho0` / `atmScaleHeight` / `atmTop`. Above `atmTop` density is 0 (vacuum-like).

Mode transitions are printed on **stderr** as `mode: physics` / `mode: rails`.

## Loading

Headless tries, in order:

1. Explicit `--bodies` / `--craft` / `--parts` / `--resources` paths when passed  
2. `content/<file>` under current directory  
3. `content/<file>` resolved from the Headless assembly (repo layout when run from build output)

Default: if demo craft + parts are found, Headless spawns the craft; otherwise a massless probe. Use `--probe` to force the probe.

## Legal

No game data is redistributed here. Paths to a player install are never hardcoded.
