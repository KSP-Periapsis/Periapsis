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
| Preview manoeuvre | `RailsPropagator.PreviewManoeuvre` (same core as Execute) |
| Coplanar Hohmann | `Orbit.HohmannTransfer`, `Vessel.HohmannPlanner` |
| Point-mass physics (RK4) | `Physics.PhysicsState`, `PhysicsIntegrator` |
| Dual-mode session + handoff | `Physics.FlightSession`, `HandoffPolicy` |
| Resources + rocket thrust | `Resources.*`, `Physics.PoweredPhysics` |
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
PreviewManoeuvre / ExecuteManoeuvre      → same physics; never mutates input vessel
HohmannTransfer.Plan(μ, r1, r2)          → Δv₁, Δv₂ (signed prograde), a_t, T_t
HohmannPlanner.Plan / Execute            → two nodes; burn1 at UT, burn2 at UT+T_t
```

### Hohmann (circular → circular, coplanar)

\[
a_t=(r_1+r_2)/2,\quad
v_{c,i}=\sqrt{\mu/r_i},\quad
v_{t,i}=\sqrt{\mu(2/r_i-1/a_t)}
\]
\[
\Delta v_1=v_{t,1}-v_{c,1},\quad
\Delta v_2=v_{c,2}-v_{t,2},\quad
T_t=\pi\sqrt{a_t^3/\mu}
\]

Positive Δv = prograde. Inward transfers produce negative (retrograde) components. Equal radii rejected.

## ORBIT wire format (docs/09 §1.3, docs/01 §12.5)

Order: `SMA`, `ECC`, `INC`, `LPE`, `LAN`, `MNA`, `EPH`, `REF`.  
INC/LPE/LAN degrees on the wire; MNA radians; internal angles radians.

## Situation labels

| Label | Rule |
|---|---|
| `BoundEllipse` | `a > 0` and `e < 1` |
| `Escaping` | `a < 0` or `e ≥ 1` |
| `Other` | fallback |

## Physics mode (RK4)

Point-mass single attractor (docs/09 §2.2 / §2.4):

\[
a_g = -\mu \frac{r}{\|r\|^3},\quad a = a_g + a_{\mathrm{extra}}
\]

- **Integrator:** fixed-step **RK4** (`PhysicsIntegrator.Step`).
- **State:** `r,v` relative to dominant body centre (same as rails/SOI).
- **Extra accel:** optional constant inertial `a_extra` (e.g. thrust test); default zero.
- **SOI:** re-selected each physics sub-step (fixed body positions OK).

### Dual mode + handoff (`FlightSession`)

| Mode | Advancement |
|---|---|
| Rails | `RailsPropagator.Propagate` / manoeuvres |
| Physics | RK4 loop |

**Synthetic handoff constants** (`HandoffPolicy` — **not** stock-claimed):

| Parameter | Default | Role |
|---|---|---|
| `PhysicsToRailsMaxExtraAccel` | \(10^{-6}\) m/s² | coasting if \(\|a_{\mathrm{extra}}\|\) ≤ this |
| `CoastStepsRequired` | 1 | consecutive coasting sub-steps before rails |
| `MinAltitudeForRails` | 0 m | require \(\|r\|-R\) above this when `BodyRecord.EquatorialRadius` set; skip if no R |

- **Rails → Physics:** `EnterPhysics()`, or auto when `Advance` sees non-zero `a_extra`.
- **Physics → Rails:** after coasting steps meeting policy, re-elementise continuous \(r,v\).

## Resources + thrust (local tank only)

Mass coupling (docs/09 §1.6):

\[
m = m_{\mathrm{dry}} + \sum_i \rho_i q_i,\quad m_{\mathrm{dry}} > 0
\]

- Density 0 resources do not add mass.
- **No** vessel-wide `flowMode` routing — first matching tank by name only.

Rocket thruster (SI design, **not** stock):

\[
F = I_{sp}\, g_0\, \dot m,\quad g_0 = 9.80665\,\mathrm{m/s^2}
\]

- \(\dot q = \dot m / \rho\) for \(\rho > 0\); \(\rho \le 0\) propellant rejected for mass thrusters.
- Acceleration \(a = (F/m)\,\hat u\) with **mass at start of burn segment**.
- Drain: forward Euler; if propellant runs out mid-step, **split**: fire until empty, then coast remainder.
- Direction: fixed inertial unit vector, or prograde (\(\hat v\)) at fire time.
- `PoweredPhysics.Step` / `FlightSession.AdvancePowered`; \(\mu = 0\) disables gravity (vacuum Δv tests).

## Out of scope

- Atmosphere, drag, multibody gravity  
- Stock `flowMode` graphs, cross-feed, staging  
- Stock body catalogue  
- Unity  

## Tests

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

Synthetic μ and SOI only. No game install required.
