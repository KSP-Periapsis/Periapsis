# Periapsis.Sim

Headless simulation core. **Float64 authoritative state; no engine types** (ADR-001, ADR-002).

## Layering

| Dependency | Why |
|---|---|
| `Periapsis.Data` | Config tree only (`ConfigParser` / `ConfigWriter` / types). No sim maths in `data`. |
| Engine / Unity | **None** — enforced by project references. |

## In scope

| Area | Namespace / types |
|---|---|
| Vectors + camera projection | `Math.*` (Vec3, Quat, Pose), `Frames.*` |
| Two-body ellipse + hyperbola | `Orbit.TwoBody` |
| Time to true anomaly | `Orbit.TrueAnomalyTiming` |
| Synthetic body + SOI | `Bodies.*` |
| Relative phase + relative state | `Orbit.RelativePhase` |
| Hohmann intercept phasing | `Orbit.HohmannPhase` |
| `ORBIT` node ↔ elements | `Config.OrbitConfigMap` |
| Resource def from config | `Config.ResourceDefinitionConfig` |
| Body catalogue from config | `Config.BodyCatalogueConfig` |
| On-rails vessel | `Vessel.RailsVessel` |
| Craft → circular rails spawn | `Vessel.CraftSpawn` (point mass only) |
| Craft assembly / CoM | `Craft.CraftAssembly` (rigid bookkeeping) |
| Flight save VESSEL extract | `Save.FlightSave` / `FlightVesselSnapshot` |
| Docking proximity | `Vessel.DockingProximity` (synthetic thresholds) |
| Multi-vessel world | `World.World` shared UT, dock capture |
| Step / multi-step / Δv / manoeuvre | `Vessel.RailsPropagator`, `ManoeuvreNode` |
| Preview manoeuvre | `RailsPropagator.PreviewManoeuvre` (same core as Execute) |
| Coplanar Hohmann | `Orbit.HohmannTransfer`, `Vessel.HohmannPlanner` |
| Point-mass physics (RK4) | `Physics.PhysicsState`, `PhysicsIntegrator` |
| Dual-mode session + handoff | `Physics.FlightSession`, `HandoffPolicy` |
| Resources + rocket thrust | `Resources.*`, `Physics.PoweredPhysics` |
| Atmosphere + drag | `Aero.*` (synthetic exponential; not stock) |
| Simple thermal | `Thermal.*` (synthetic heating/cooling) |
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

### Craft assembly + spawn (point-mass rails only)

`CraftAssembly.Build(craft, catalogue?)` — rigid snapshot from craft `pos`/`rot` (missing → origin / identity).  
CoM: mass-weighted over parts with positive catalogue mass; if none, average of positions.

`CraftSpawn.ToCircularOrbit(..., useAssemblyCom: false)` (default):

- Resolves craft instance ids via `GetPartName` → catalogue; **fails** if any type is missing (unless `allowMissingParts`).
- Dry mass from `CraftMassEstimate` → `ResourceInventory` (rails motion does not use mass).
- Single circular orbit: \(a = R + h\), \(e = 0\), dominant body = `body.Id`.

When `useAssemblyCom: true`, also builds assembly and records CoM; vessel remains one point-mass at radius \(R+h\).

**Not** multi-body joint flex / attachment snap. Quat craft order: **x,y,z,w**.

### Flight save VESSEL (partial)

`FlightSave.FindVessels(text|tree)` — finds `VESSEL` nodes (any depth under `GAME`/`FLIGHTSTATE`).  
Vessels **without** a parseable `ORBIT` child are **skipped**.  
Part names: PART `name` (save), else `part` with craft id strip.  
`FlightVesselSnapshot.ToRailsVessel(bodies)` — UT = ORBIT `EPH`.  
Not a full career `persistent.sfs` load.

### Docking proximity (synthetic)

`DockingProximity.Evaluate(...)` — `CanDock` iff distance ≤ maxD **and** rel speed ≤ maxV (inclusive).  
Thresholds are design constants, not stock.

### Multi-vessel world

`World` — shared `UniversalTime`, fixed body positions, list of `WorldVessel` (rails + optional inventory).

- `AdvanceRails(Δt, maxStep)` — propagate every vessel to `UT+Δt`; vessel UTs match world UT.
- `FromFlightSave(text, bodies)` — load via `FlightSave`; skip unknown REF; UT = max EPH.
- `ToFlightStateTree` / `ToFlightSaveText` — **partial** `FLIGHTSTATE` write-back: `UT`, `VESSEL` { name, sit?, ORBIT (§12.5), PART names or placeholder }. Not full career `GAME`.
- `TryDock(i,j,maxD,maxV)` — on success: merge inventories, rebase B's parts into A's assembly at
  the facing ports (snap), remove B, shift A's origin to the combined CoM, **keep A's velocity**.
- `Undock(i, fractionMass, separationDistance)` — split inventory (dry + proportional tank amounts); B offset radially and re-elementised; A keeps state. Works without inventory.
- `TailSplit(i, tailCount, separationDistance)` — FreePlay staging: drop the last N parts as a `-debris` vessel. Both sides rebased so their first remaining part sits at local origin.
- `FindDockablePairs` — all `i<j` with `CanDock`.

`WorldVessel` carries `AssemblyParts` (per-part instance id, type name, pose) alongside `PartNames`. Split/merge operations partition and rebase the assembly parts. The assembly→vessel-body mapping (+Y stack → +Z nose, conjugation for orientations) lives in `CraftAssembly` (see `docs/09-simulation-core.md` §1.1.1).

Dock/undock are bookkeeping only (no soft ports / joint physics).

### Relative phase (coplanar circular)

Sign: \(\Delta\theta = \mathrm{wrap}_{(-\pi,\pi]}(\nu_{\mathrm{target}} - \nu_{\mathrm{chaser}})\).  
**Positive** = target **ahead** prograde. `RelativePhase.PhaseAngle` / `PhaseAngleFromStates` (non-coplanar throws).  
`RelativeState`: \(r_{\mathrm{rel}} = r_t - r_c\), \(v_{\mathrm{rel}} = v_t - v_c\).

### Hohmann lead angle (intercept timing)

Required lead at departure (μ cancels):

\[
\phi = \pi\bigl(1 - (a_t / r_2)^{3/2}\bigr),\quad a_t=(r_1+r_2)/2
\]

wrapped to \((-\pi,\pi]\). Positive = target ahead.  
`HohmannPhase.TimeToHohmannPhase` solves smallest \(\Delta t \ge 0\) with \(\nu_2(t)-\nu_1(t)\equiv\phi\) (already matched → 0), then existing `HohmannPlanner.Execute` may depart.

### SOI selection rule

Among bodies containing the vessel (root always): **deepest** tree depth; ties → **closest centre**; still tied → **smallest \(R_{\mathrm{SOI}}\)**, then lowest id.

## ORBIT wire format (docs/09 §1.3, docs/01 §12.5)

Order: `SMA`, `ECC`, `INC`, `LPE`, `LAN`, `MNA`, `EPH`, `REF`.  
INC/LPE/LAN degrees on the wire; MNA radians; internal angles radians.

## Config catalogues (Periapsis-owned schemas)

Parsers live in `sim/Config/*` and reuse `data` config trees. **Not** stock body-file fidelity.

### `RESOURCE_DEFINITION`

| Key | Role |
|---|---|
| `name` | required resource id |
| `density` | mass per resource unit (kg/unit SI in sim tests); default 0 if omitted |

Unknown pairs ignored. `ResourceDefinitionConfig.Parse` / `ParseAll`.

### `BODY`

| Key | Role |
|---|---|
| `id` | integer body id |
| `mu` | gravitational parameter (m³/s²) |
| `soi` | sphere of influence radius (m) |
| `radius` | optional equatorial R (m) |
| `parent` | parent id; `0` or absent → root |
| `atmRho0`, `atmScaleHeight`, `atmTop` | optional exponential atmosphere (all three + `radius`) |

`BodyCatalogueConfig.Parse` → `BodyCatalogue` (body map + optional atmosphere map).

### Time to true anomaly

`TrueAnomalyTiming.TimeToTrueAnomaly(elements, μ, ν_target)` — **ellipse only**.  
Returns next future Δt in `[0, T)`; already at target → **0** (not a full period).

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

- **Rails → Physics:** `EnterPhysics()`, or auto when `Advance` sees non-zero `a_extra`, or positive density under attached aero.
- **Physics → Rails:** after coasting steps meeting policy (total \(\|a_{\mathrm{thrust}}+a_{\mathrm{drag}}\|\)) and altitude gate, re-elementise continuous \(r,v\).

## Resources + thrust (local tank only)

Mass coupling (docs/09 §1.6):

\[
m = m_{\mathrm{dry}} + \sum_i \rho_i q_i,\quad m_{\mathrm{dry}} > 0
\]

- Density 0 resources do not add mass.
- Minimal local `flowMode` subset (`ResourceFlowMode`): **NoFlow** (tank never supplies), **AllVessel** (list order, default), **StagePriority** (prefer `Stage == CurrentStage`, then lower stages, then list order). Per-tank `NoFlow` always skips. Full stock graph remains open (docs/09 Q4).

Rocket thruster (SI design, **not** stock):

\[
F = I_{sp}\, g_0\, \dot m,\quad g_0 = 9.80665\,\mathrm{m/s^2}
\]

- \(\dot q = \dot m / \rho\) for \(\rho > 0\); \(\rho \le 0\) propellant rejected for mass thrusters.
- Acceleration \(a = (F/m)\,\hat u\) with **mass at start of burn segment**.
- Drain: forward Euler across tanks in list order; if propellant runs out mid-step, **split**: fire until empty, then coast remainder.
- Direction: fixed inertial unit vector, or prograde (\(\hat v\)) at fire time.
- `PoweredPhysics.Step` / `FlightSession.AdvancePowered`; \(\mu = 0\) disables gravity (vacuum Δv tests).

### Staging / jettison (bookkeeping only)

`ResourceInventory.Jettison(dryMassToDrop, tankIndicesToRemove)`:

- Decreases dry mass; removes listed tanks (and their remaining propellant mass).
- Remaining dry mass must stay **> 0**.
- **No** part graph, decoupler modules, or staging UI — mass/tank cut only (docs/09 §2.8 shape).

### Ascent smoke (synthetic composition)

`AscentSmokeTests` glues powered burn + exponential drag + multi-tank drain + optional booster jettison + rails handoff + one circularise Δv. Fixtures (μ, R, h_top, Isp, …) are documented in the test; not a stock launch.

## Atmosphere + drag (synthetic)

Exponential density (design model — **not** stock tables):

\[
\rho(h)=\rho_0 e^{-h/H}\ (0\le h < h_{\mathrm{top}}),\quad
\rho=0\ (h\ge h_{\mathrm{top}}),\quad
h=\|r\|-R
\]

- \(h < 0\): density clamped to \(\rho_0\).
- Requires body radius \(R > 0\) on the atmosphere record.

Drag (no lift, no cubes, **no co-rotation**):

\[
F_d=-\tfrac12\rho\|v_{\mathrm{rel}}\|^2 C_d A\,\hat v_{\mathrm{rel}},\quad
a_d=F_d/m,\quad
v_{\mathrm{rel}}=\text{velocity relative to body centre}
\]

Physics step total extra: \(a_{\mathrm{extra}}=a_{\mathrm{thrust}}+a_{\mathrm{drag}}\) (drag re-evaluated each RK4 stage).  
Above \(h_{\mathrm{top}}\), drag is zero so rails handoff can still apply when thruster is off.

## Simple thermal (synthetic)

Point-mass vessel heat capacity \(C\) in **J/K** (absolute). Net power (W):

\[
P_{\mathrm{conv}} = k_{\mathrm{conv}}\,\rho\,\|v\|^3 A_{\mathrm{ref}},\quad
P_{\mathrm{rad}} = -\varepsilon\,\sigma\,A_{\mathrm{rad}}\,T^4,\quad
\sigma = 5.670374419\times10^{-8}
\]

- Default \(k_{\mathrm{conv}} = 10^{-4}\) (design constant for tests — **not** stock).  
- \(\rho\) from exponential atmosphere; vacuum if none / above top.  
- \(A_{\mathrm{ref}}\): aero reference area when aero is attached, else radiating area.  
- Euler: \(T \leftarrow T + (P_{\mathrm{conv}}+P_{\mathrm{rad}})\Delta t / C\), clamp \(T \ge 3\,\mathrm{K}\).  
- \(T > T_{\max}\) → sticky `IsFailed` (does **not** block physics or rails handoff).  
- Solar term omitted. `PoweredPhysics.StepCoastThermal` advances motion + thermal.

## Out of scope

- Stock atmosphere curves / body catalogue  
- Lift, drag cubes, mach curves, heating  
- Wind / rotating atmosphere  
- Full stock `flowMode` stack/search graph, cross-feed  
- Unity  

## Tests

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

Synthetic μ and SOI only. No game install required.
