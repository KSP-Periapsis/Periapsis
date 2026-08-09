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
| On-rails vessel + step | `Vessel.RailsVessel`, `Vessel.RailsPropagator` |

## Frame convention (rails + SOI)

Shared **parent-inertial** (or star-inertial with parent fixed at origin in tests):

- Body positions/velocities supplied by the caller each step.
- Vessel **elements** are always relative to the **dominant** body centre.
- Inertial state = body state ⊕ relative two-body state.
- Tests may hold the child at a **fixed offset** with zero velocity (no ephemeris).

## ORBIT wire format (docs/09 §1.3, docs/01 §12.5)

Order: `SMA`, `ECC`, `INC`, `LPE`, `LAN`, `MNA`, `EPH`, `REF`.

| Key | Wire unit | Internal |
|---|---|---|
| INC, LPE, LAN | degrees | radians |
| MNA | radians | radians |
| SMA | m (may be &lt; 0) | m |
| EPH | s | s |
| REF | int body id | dominant / elements body id |

## Rails step

```text
RailsPropagator.Step(vessel, bodies, bodyPositions, Δt [, bodyVelocities])
  → propagate about current μ
  → SelectDominant
  → re-elementise if needed (inertial r,v continuous)
  → vessel' at UT+Δt
```

Physics integration (forces, joints, aero) is out of scope.

## Conics

| Regime | Notes |
|---|---|
| Ellipse | \(0 \le e &lt; 1-\varepsilon\), \(a &gt; 0\) |
| Hyperbola | \(e &gt; 1+\varepsilon\), \(a &lt; 0\); \(v_\infty = \sqrt{-\mu/a}\) |
| Parabola | rejected |

## Out of scope

- Stock body catalogue / install μ  
- Multi-moon ephemerides  
- Atmosphere, resources, staging  
- Unity  

## Tests

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

Synthetic μ and SOI only. No game install required.
