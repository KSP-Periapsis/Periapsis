# STATUS — implementer report

**Brief:** `NEXT.md` (orbital local frame + manoeuvre node)  
**Date:** 2026-08-09  
**Prior:** multi-step rails + inertial Δv + situation accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 58 sim + 44 data green; next brief is manoeuvre preview + Hohmann.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `sim/Orbit/OrbitalBasis.cs` | Prograde / Normal / Radial; `ToInertial` |
| `sim/Vessel/ManoeuvreNode.cs` | UT + local Δv components |
| `tests/.../OrbitalBasisTests.cs` | units, orthogonality, equatorial fixture |
| `tests/.../LocalDeltaVAndManoeuvreTests.cs` | local burn ≡ inertial prograde; normal→i; execute node |

### Changed

| Path | Change |
|---|---|
| `sim/Vessel/RailsPropagator.cs` | `ApplyImpulsiveDeltaVLocal`, `ExecuteManoeuvre` |
| `sim/README.md` | basis handedness + manoeuvre API |
| `README.md` | status rows |

**Handedness:** Radial = Prograde × Normal (RH triad P,N,R). Degenerate \(r\times v\) throws.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

**Counts:** data 44 + sim 58 = **102**, all green.

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Manoeuvre node save format | `docs/09` §2.10 / saves | No stock manoeuvre serialisation mapped; pure in-memory record. |
| Vessel-local vs orbital-local | `docs/09` §2.10 | Spec mentions “local frame”; we implement **orbital** local (P/N/R), not part-attachment frame. |
| Planner / Lambert | `docs/09` §2.10 | Explicitly out of scope. |
| Stock body catalogue | `docs/09` §1.2 | Still open. |

## 4. Skipped

- Stretch A (`PreviewManoeuvre`)  
- Stretch B (sibling moons)  
- Stretch C (situation ↔ save tokens)  
- Continuous thrust, atmosphere, Unity, residual `.mu`  

Primary acceptance only.
