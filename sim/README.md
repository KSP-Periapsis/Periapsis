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
| Step / multi-step / Δv / manoeuvre | `Vessel.RailsPropagator`, `ManoeuvreNode` |
| Orbital local basis | `Orbit.OrbitalBasis` |
| Situation label | `Orbit.OrbitSituation` |

## Frame convention (rails + SOI + Δv)

Shared **parent-inertial** (or star-inertial with parent fixed at origin in tests):

- Body positions/velocities supplied by the caller (fixed maps are enough).
- Vessel **elements** are always relative to the **dominant** body centre.
- Inertial state = body state ⊕ relative two-body state.

### Orbital local basis (right-handed)

From relative \((r, v)\) about the attractor (`OrbitalBasis.FromState`):

| Axis | Definition |
|---|---|
| **Prograde** | \(\hat v = v/\|v\|\) |
| **Normal** | \(\widehat{r \times v}\) |
| **Radial** | \(\hat v \times \widehat{r \times v}\) i.e. **Prograde × Normal** |

Triad order **(Prograde, Normal, Radial)** is right-handed. For circular equatorial motion in the \(+xy\) plane, Normal \(\approx +\hat z\) and Radial is outward. Near-zero \(r\times v\) throws.

Local Δv maps as:

```text
Δv_inertial = dVp·Prograde + dVn·Normal + dVr·Radial
```

then the existing inertial burn path applies (\(r\) fixed, \(v^+ = v^- + \Delta v\), UT unchanged).

## Rails APIs

```text
Step / Propagate                         → time advance with SOI re-select
ApplyImpulsiveDeltaV(…, Δv_inertial)
ApplyImpulsiveDeltaVLocal(…, dVp, dVn, dVr)
ExecuteManoeuvre(…, ManoeuvreNode, maxStep)
  → Propagate to node.UT (error if node.UT < vessel.UT)
  → local impulsive burn; result UT == node.UT
```

## ORBIT wire format (docs/09 §1.3, docs/01 §12.5)

Order: `SMA`, `ECC`, `INC`, `LPE`, `LAN`, `MNA`, `EPH`, `REF`.  
INC/LPE/LAN degrees on the wire; MNA radians; internal angles radians.

## Situation labels

| Label | Rule |
|---|---|
| `BoundEllipse` | `a > 0` and `e < 1` |
| `Escaping` | `a < 0` or `e ≥ 1` |
| `Other` | fallback |

## Out of scope

- Transfer solvers / planners  
- Continuous thrust / physics integration  
- Atmosphere, resources, staging  
- Stock body catalogue  
- Unity  

## Tests

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

Synthetic μ and SOI only. No game install required.
