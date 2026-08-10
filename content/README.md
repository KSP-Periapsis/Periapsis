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

### Free-play multi-body layout (static)

Headless loads the **full** hierarchy with fixed inertial centres (`BodyLayout.DemoLayout` — not stock ephemerides):

| Body | Centre (m, shared inertial) |
|---|---|
| 1 root | origin |
| 2 planet | `(12e6, 0, 0)` |
| 3 moon | planet + `(5e6, 0, 0)` |

Moon centre is inside planet SOI; planet centre is outside moon SOI. Free-play flags:

```powershell
dotnet run --project tools/Headless -- --body 3 --alt 50000 --steps 10 --dt 1
dotnet run --project tools/Headless -- --near-body 3 --steps 5 --dt 1
```

`--near-body 3` re-places primary on a circular free-play orbit about the moon (not a mission / guided intercept).

### Session status (telemetry only)

By default Headless prints a **status** block to **stderr** at start and end of a run (not a mission checklist):

```text
status:
  ut=… vessels=… mode=… warp=…
  body=… sit=…
  sma=… e=… alt=…
  mass=… prop=…
```

Use `--no-status` to suppress. Sample orbit lines remain on **stdout**.

## Parts (`demo-parts.cfg`)

| Name | Mass (kg) | Extra |
|---|---|---|
| `demo.probeCore` | 1.5 | `MODULE name=demo.engine` thruster |
| `demo.fuelTank` | 4.0 | two staged `LiquidFuel` tanks |

### `demo.engine` MODULE (first-party, not stock)

| Key | Meaning | Demo value |
|---|---|---|
| `name` | must be `demo.engine` | `demo.engine` |
| `resource` | propellant name | `LiquidFuel` |
| `isp` | specific impulse (s) | `250` |
| `massFlow` | ṁ (kg/s) | `0.025` (enough thrust-to-weight for free-play pad loft) |

Headless physics uses the **first** such module in craft PART order. If none, falls back to the same numbers with a stderr warning.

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

Thruster numbers come from `demo.engine` when present (direction: prograde while firing).

| Parameter | Source |
|---|---|
| Default flowMode | `AllVessel` (list order) |
| StagePriority | `--flow-mode StagePriority` drains stage-1 first at `CurrentStage=1` |
| Stage activate | `--activate-stage-at <UT>` once after the step that reaches UT (stderr: `stage: A -> B tanks=N`) |
| Stage dry drop | `--stage-dry-drop <kg>` optional (default 0) |

```powershell
# thruster from demo.engine MODULE; burn then handoff to rails
dotnet run --project tools/Headless -- --steps 20 --dt 1 --physics --burn-seconds 5

# activate stage at UT=5 (drops stage-1 tanks); prefer --no-handoff while staging mid-burn
dotnet run --project tools/Headless -- --steps 15 --dt 1 --physics --no-handoff --burn-seconds 10 --flow-mode StagePriority --activate-stage-at 5

# low-altitude atmosphere + drag (body 2 atm fields; synthetic Cd=0.2, A=0.001 m²)
dotnet run --project tools/Headless -- --steps 15 --dt 1 --physics --no-handoff --atmosphere --alt 15000 --burn-seconds 0

# rails impulsive Δv in orbital local frame (prograde / normal / radial-out), m/s
dotnet run --project tools/Headless -- --steps 15 --dt 1 --dv-prograde 80 --dv-at 2

# circular→circular Hohmann (altitude m above surface); rails-only
dotnet run --project tools/Headless -- --steps 10 --dt 1 --alt 200000 --hohmann-to-alt 400000

# second circular vessel (Target); phase is mean anomaly offset (deg)
dotnet run --project tools/Headless -- --steps 15 --dt 10 --alt 200000 --target-alt 200000 --target-phase-deg 45
dotnet run --project tools/Headless -- --steps 5 --dt 1 --alt 200000 --target-alt 200000 --target-phase-deg 0 --try-dock --dock-distance 1000

# partial FLIGHTSTATE save/load (synthetic Periapsis text — not a stock career .sfs)
dotnet run --project tools/Headless -- --steps 5 --dt 1 --save out/demo-flight.cfg
dotnet run --project tools/Headless -- --load out/demo-flight.cfg --steps 5 --dt 1

# dock then undock (bookkeeping split — not a decoupler impulse)
dotnet run --project tools/Headless -- --steps 8 --dt 1 --alt 200000 --target-alt 200000 --target-phase-deg 0 --try-dock --dock-distance 1000 --try-undock --undock-at 4 --save out/after-undock.cfg

# synthetic thermal (physics only; not stock curves)
dotnet run --project tools/Headless -- --steps 20 --dt 1 --physics --no-handoff --atmosphere --alt 15000 --thermal --burn-seconds 0

# free-play surface/pad spawn (not a mission/scenario)
dotnet run --project tools/Headless -- --surface --steps 5 --dt 1
dotnet run --project tools/Headless -- --surface --physics --no-handoff --atmosphere --burn-seconds 20 --steps 25 --dt 1

# free-play rails time warp (operator control — not a mission mechanic)
dotnet run --project tools/Headless -- --steps 10 --dt 1 --warp 100

# free-play decouple → new debris vessel (no prior dock required)
dotnet run --project tools/Headless -- --steps 8 --dt 1 --decouple-at 2 --decouple-sep 15
```

`--atmosphere` errors if the selected body has no `atmRho0` / `atmScaleHeight` / `atmTop`. Above `atmTop` density is 0 (vacuum-like).

### Free-play decouple (`--decouple-at`)

| Flag | Default | Meaning |
|---|---|---|
| `--decouple-at` | off | once when sim UT ≥ value, split primary |
| `--decouple-fraction` | **0.5** | mass fraction to the **new** vessel |
| `--decouple-sep` | **10** m | radial separation |

Uses `World.Decouple` (bookkeeping mass/orbit split; name suffix `-debris`). **No prior dock** required (unlike `--try-undock`). Does **not** call `Staging.ActivateStage` (use `--activate-stage-at` separately). Rails only. Free-play debris/stage — not a mission undock.

### Rails time warp (`--warp`)

| Item | Policy |
|---|---|
| Meaning | Sim Δt per Headless step = `dt × warp` |
| Default | **1** (unchanged) |
| Range | ≥ 1, ≤ 1e6 |
| Mode | **Rails only**; `--physics` with warp ≠ 1 → error |
| Samples | `warp=` when rate ≠ 1 |
| UT gates | `dv-at` / undock-at etc. use **sim UT**; coarse warp may jump past a gate in one step |

Free-play operator control only — not a mission timer.

### Surface / pad free-play (`--surface`)

| Item | Policy |
|---|---|
| Position | `R + 2 m` pad clearance on +X (toy pad, **non-rotating** body) |
| Velocity | ≈ 0 relative to body centre |
| `--alt` | Ignored for spawn radius when `--surface` is set |
| Default without flag | Circular orbit at `--alt` (unchanged) |
| Physics burn aim | **Radial-out** (“up”) while firing |
| Situation | `sit=Landed` when alt &lt; 50 m and speed &lt; 5 m/s |
| Incompatible | `--dv-*`, `--hohmann-to-alt`, `--target-alt`, `--load` |

This is a **spawn mode only** — not a mission or scenario.

### Thermal (`--thermal`)

Requires `--physics`. Synthetic profile (Headless constants):

| Parameter | Value |
|---|---|
| Heat capacity | 5×10⁴ J/K |
| Radiating area | 2 m² |
| Emissivity | 0.8 |
| Max temperature | 5000 K |
| Initial T | 300 K |

Sample lines include `temp=` (K). Overheat: sticky fail, stderr once `thermal: failed T=… max=…` (does not crash).

### Undock (bookkeeping)

| Flag | Default | Meaning |
|---|---|---|
| `--try-undock` | off | enable undock after a **prior dock this session** |
| `--undock-at` | 0 (UT s) | once when `UT ≥` value |
| `--undock-fraction` | **0.5** | mass fraction to the new vessel (`World.Undock`) |
| `--undock-sep` | **10** m | radial separation of undocked vessel |

Step order: **dock check, then undock-at**. Not a physics decoupler burn.  
stderr success: `undock: ok newIndex=… vessels=N`. Skip without prior dock: `undock: skipped (no prior dock this session)`.

SOI: when primary dominant body id changes, stderr once per transition: `soi: UT=… body=A -> body=B`. Sample lines include `body=`.

### Save / load (partial FLIGHTSTATE)

| Flag | Meaning |
|---|---|
| `--save <path>` | After the run, write `World.ToFlightSaveText()` (creates parent dirs). stderr: `save: … vessels=N`. |
| `--load <path>` | Resume vessels from that file; still uses demo/body catalogue for µ. Rails-only. |

**Not** a full stock career save. Safe synthetic text.  
`--load` exclusive with `--craft`, `--probe`, `--target-alt`, `--physics`. Bodies come from `--bodies` / `content/demo-bodies.cfg`.

### Multi-vessel (rails only)

| Flag | Unit | Meaning |
|---|---|---|
| `--target-alt` | m | spawn second circular vessel `Target` at this altitude |
| `--target-phase-deg` | deg | target **mean anomaly** offset vs primary at epoch (default 0) |
| `--try-dock` | flag | after each rails step, `World.TryDock(0,1,…)` |
| `--dock-distance` | m | max dock distance (default **1000**) |
| `--dock-max-rel-speed` | m/s | max relative speed (default **50**) |

Incompatible with `--physics`. Impulsive Δv / Hohmann still apply to the **primary** only; target coasts.  
Sample stdout lines include `range=` (m), `relSpeed=` (m/s), `phaseDeg=` when a target exists.  
stderr once at start: `vessels: 2 primary=… target=…`. Dock success: `dock: ok` (once).

### Hohmann transfer (rails only)

| Flag | Unit | Meaning |
|---|---|---|
| `--hohmann-to-alt` | m | target circular altitude above body surface (`r2 = R + alt`) |

Uses `HohmannPlanner` (two impulsive burns). Requires near-circular departure (`e ≤ 1e-6`). **Incompatible with `--physics`** and with non-zero `--dv-*`. Rejects target radius outside SOI or below surface.  
stderr: `hohmann: r1=… r2=… dv1=… dv2=… dt=…` then `orbit: UT=… sma=… e=… sit=…` (Δv in m/s, dt in s).

### Impulsive Δv (rails only)

| Flag | Unit | Meaning |
|---|---|---|
| `--dv-prograde` | m/s | signed Δv along prograde |
| `--dv-normal` | m/s | signed Δv along orbit normal |
| `--dv-radial` | m/s | signed Δv along radial-out |
| `--dv-at` | s (UT) | apply once when `UT >=` value (default 0 = session start) |

Uses `RailsPropagator.ApplyImpulsiveDeltaVLocal` (P/N/R orbital basis). **Incompatible with `--physics`** (exit 2 / throw). Zero components → no burn.  
stderr after apply: `dv: applied …` then `orbit: UT=… sma=… e=… sit=…`.

Mode transitions are printed on **stderr** as `mode: physics` / `mode: rails`.  
Stage activate is checked **after** each step when `UT >= --activate-stage-at` (once only).

## Loading

Headless tries, in order:

1. Explicit `--bodies` / `--craft` / `--parts` / `--resources` paths when passed  
2. `content/<file>` under current directory  
3. `content/<file>` resolved from the Headless assembly (repo layout when run from build output)

Default: if demo craft + parts are found, Headless spawns the craft; otherwise a massless probe. Use `--probe` to force the probe.

## Legal

No game data is redistributed here. Paths to a player install are never hardcoded.
