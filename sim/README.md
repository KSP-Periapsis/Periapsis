# Periapsis.Sim

Headless simulation core. **Float64 authoritative state; no engine types** (ADR-001, ADR-002).

## Layering

| Dependency | Why |
|---|---|
| `Periapsis.Data` | **ORBIT config bridge only** (`ConfigParser` / `ConfigWriter` / tree types). |
| Engine / Unity | **None** — enforced by project references. |

## In scope

| Area | Namespace / types |
|---|---|
| Vectors + camera projection | `Math.*`, `Frames.*` |
| Two-body ellipse + hyperbola | `Orbit.TwoBody` |
| Synthetic body + SOI | `Bodies.*` |
| `ORBIT` node ↔ elements | `Config.OrbitConfigMap` |
| On-rails vessel | `Vessel.RailsVessel` |
| Step / multi-step / impulsive Δv | `Vessel.RailsPropagator` |
| Situation label | `Orbit.OrbitSituation`, `OrbitSituationClassifier` |

## Frame convention (rails + SOI + Δv)

Shared **parent-inertial** (or star-inertial with parent fixed at origin in tests):

- Body positions/velocities supplied by the caller (fixed maps are enough; no ephemeris required).
- Vessel **elements** are always relative to the **dominant** body centre.
- Inertial state = body state ⊕ relative two-body state.
- **Impulsive Δv is applied in this same inertial frame** (`v⁺ = v⁻ + Δv`, `r` unchanged). Vessel-local burn axes are out of scope without attitude.

## ORBIT wire format (docs/09 §1.3, docs/01 §12.5)

Order: `SMA`, `ECC`, `INC`, `LPE`, `LAN`, `MNA`, `EPH`, `REF`.

| Key | Wire unit | Internal |
|---|---|---|
| INC, LPE, LAN | degrees | radians |
| MNA | radians | radians |
| SMA | m (may be &lt; 0) | m |
| EPH | s | s |
| REF | int body id | dominant / elements body id |

## Rails APIs

```text
Step(vessel, bodies, positions, Δt)           → single sub-step
Propagate(vessel, bodies, positions, tEnd, maxStep)
  → sub-steps ≤ maxStep from UT to tEnd (same semantics as Step)
  → timeEnd == UT: no-op (same instance)
  → timeEnd < UT or maxStep ≤ 0: throw

ApplyImpulsiveDeltaV(vessel, bodies, positions, Δv_inertial)
  → r fixed, v += Δv; re-elementise + SOI select; UT unchanged
```

## Situation labels

| Label | Rule |
|---|---|
| `BoundEllipse` | `a > 0` and `e < 1` |
| `Escaping` | `a < 0` or `e ≥ 1` |
| `Other` | fallback (e.g. `a = 0`, NaN) |

No surface / atmosphere test (optional body radius not required). Not mapped to save `sit` tokens yet.

## Conics

| Regime | Notes |
|---|---|
| Ellipse | \(0 \le e < 1-\varepsilon\), \(a > 0\) |
| Hyperbola | \(e > 1+\varepsilon\), \(a < 0\); \(v_\infty = \sqrt{-\mu/a}\) |
| Parabola | rejected |

## Out of scope

- Stock body catalogue / install μ  
- Continuous thrust / physics integration  
- Atmosphere, resources, staging  
- Vessel-local manoeuvre axes / attitude  
- Unity  

## Tests

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

Synthetic μ and SOI only. No game install required.
