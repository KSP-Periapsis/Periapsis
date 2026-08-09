# STATUS — implementer report

**Brief:** `NEXT.md` (sim skeleton: frames + Kepler)  
**Date:** 2026-08-09  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — `dotnet test` 12 sim + 44 data green; next brief is hyperbolic + synthetic SOI.

## 1. What was implemented

### Projects

| Path | Role |
|---|---|
| `sim/Periapsis.Sim.csproj` | net8.0 class library; **no** engine packages; **no** `data/` reference |
| `tests/Periapsis.Sim.Tests/` | xUnit tests (synthetic μ only) |
| `Periapsis.sln` | both projects wired |
| `sim/README.md` | in/out of scope, unit conventions |
| Root `README.md` | layout/status rows updated |

### Code

| Path | Content |
|---|---|
| `sim/Math/Vec3.cs` | float64 3-vector |
| `sim/Math/Float3.cs` | float32 presentation vector |
| `sim/Frames/FrameId.cs` | StarInertial, BodyInertial, BodyFixed, VesselLocal, CameraLocal |
| `sim/Frames/CameraProjection.cs` | `ProjectToCameraLocal(world, origin) → float3` |
| `sim/Orbit/OrbitalElements.cs` | classical set + save-boundary ° helpers |
| `sim/Orbit/StateVector.cs` | `(r, v)` |
| `sim/Orbit/OrbitalMath.cs` | angle wrap, degenerate ε |
| `sim/Orbit/TwoBody.cs` | ellipse state ↔ elements, Kepler solve, on-rails propagate |

### Unit convention (internal)

- All angles in **radians** inside sim.
- Save-shaped boundary: INC/LPE/LAN **degrees**, MNA **radians** via `FromSaveDegrees` / `ToSaveDegrees` (`docs/09` §1.3).

### Tests (12)

- Camera projection: identity, subtract+cast, bit-identity, large-offset relative separation (~stretch C).
- Elements save-boundary units.
- Circular period + constant radius; peri/apo radii; state↔elements round-trip (rel \(10^{-9}\)); near-circular / near-equatorial freezes; quarter-period propagation.

## 2. How to run tests

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No game install required. Synthetic μ: \(3.986004418\times10^{14}\) m³/s² (textbook Earth-like; **not** stock).

## 3. Doc gaps hit

| Topic | Doc ref | Note |
|---|---|---|
| Stock body μ catalogue | `docs/09` §1.2 / Q1 | Still open; tests use synthetic only as directed. |
| Hyperbolic / parabolic path | `docs/09` §2.2 | Spec requires guards; **not implemented** this brief (ellipse only). |
| Precision budgets after projection | `docs/09` §1.1 | Marked **[H until test suite]**; one large-offset relative test added, formal budgets not locked. |
| Quaternion / rigid body | `docs/09` §2.1 | Not in this brief. |

No contradictions that blocked delivery; textbooks + §1.1 / §1.3 / §2.2 were sufficient.

## 4. Deliberately not done

- Patched conics / SOI  
- Hyperbolic state ↔ elements (stretch A)  
- `ORBIT` DTO from config tree (stretch B)  
- Atmosphere, aero, thermal, resources  
- Unity / presentation  
- Loading stock μ from install  
- Residual `.mu` fix  
- Anything under `docs/observations/`  

Primary acceptance is green; stopped after STATUS (stretch C partially covered by the large-offset projection test only).
