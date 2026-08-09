# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** save write-back + undock — **accepted** (`STATUS.md`; 65 data + 156 sim green).

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Thermal model is **synthetic engineering** — do not claim stock heating fidelity (`docs/09` thermal section is config-shaped; this brief uses simple closed-form rates).
7. Keep **all existing tests green**.
8. Prefer small commits.

---

## Already done

World/dock/undock/save partial, craft pipeline, atmosphere+drag, full orbital stack.  
This brief adds **simple heating/cooling** on the physics path.

### Read

1. `docs/09-simulation-core.md` §2.5–§2.7 (atmosphere exists; thermal principles — use only as *motivation*, implement the simple model below)  
2. Existing `ExponentialAtmosphere`, `PhysicsIntegrator` / `FlightSession` / `PoweredPhysics`

---

## Primary task — simple thermal state

### 1) Thermal properties **[required]**

```text
ThermalProfile
  HeatCapacity     // J/K  (or J/(kg·K) * mass — pick one, document)
  RadiatingArea    // m²
  Emissivity       // 0–1
  MaxTemperature   // K; failure threshold
  Absorptivity?    // optional, default = emissivity
```

```text
ThermalState
  Temperature      // K
  IsFailed         // true if T exceeded Max at any step (sticky)
```

### 2) Heat rates (synthetic) **[required]**

Over a step, net power (W):

\[
\begin{align}
P_{\mathrm{conv}} &= k_{\mathrm{conv}} \,\rho \,\|v\|^3 \cdot A_{\mathrm{ref}} \\
P_{\mathrm{rad}} &= -\varepsilon \,\sigma \, A_{\mathrm{rad}} \, T^4 \\
P_{\mathrm{solar}} &= 0 \quad \text{(omit unless stretch)}
\end{align}
\]

- \(\sigma = 5.670374419\times10^{-8}\) W·m⁻²·K⁻⁴  
- \(k_{\mathrm{conv}}\): design constant (document default used in tests)  
- \(\rho\) from atmosphere sample at altitude; 0 in vacuum  
- \(v\): body-relative speed (same as drag)  
- \(A_{\mathrm{ref}}\): use aero reference area or thermal radiating area — document  

Temperature update (explicit Euler is OK):

\[
T \leftarrow T + \frac{(P_{\mathrm{conv}}+P_{\mathrm{rad}})\,\Delta t}{C}
\]

Clamp \(T \ge T_{\min}\) (e.g. 3 K or 4 K space floor — document).  
If \(T > T_{\max}\), set `IsFailed = true` (do not require destroying the vessel).

### 3) Wire into physics **[required]**

- Optional thermal on `PhysicsStep` / session advance (when atmosphere or always with rad in vacuum).  
- Drag/thrust unchanged.  
- Handoff: overheating does not block rails unless you document otherwise (prefer **no block**).

**Tests:**

1. Vacuum, hot T: temperature decreases (radiation).  
2. Dense air, high speed: temperature increases vs same state in vacuum over equal time.  
3. Extreme \(k_{\mathrm{conv}}\) or speed: reaches `IsFailed`.  
4. Low speed / vacuum: no false fail in short smoke.  
5. All prior tests green.

### 4) Docs

`sim/README.md`: formulae, constants, not stock.

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

---

## Stretch (at most one)

**A.** Simple solar heating term \(P = \alpha A S\) with synthetic solar constant when “sun-facing” flag true.  
**B.** CLI sfs-vessel count.  
**C.** Export `sit` from `OrbitSituation` on write-back.

---

## Out of scope

- Stock `Physics.cfg` thermal integration / shock temperature tables  
- Ablator resource consume  
- Multi-part thermal conduction graph  
- Shader `_TemperatureColor` binding (presentation later)  
- Unity  
- Residual `.mu`  

---

## When finished

Update **`STATUS.md`**. Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only.
git log -1 --oneline
```
