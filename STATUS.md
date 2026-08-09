# STATUS — implementer report

**Brief:** `NEXT.md` (relative phase + intercept Hohmann + sibling SOI)  
**Date:** 2026-08-09  
**Prior:** config catalogues + time to true anomaly accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 124 sim + 44 data green; next brief is minimal `.craft` load.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `sim/Orbit/RelativePhase.cs` | phase angle sign; from-states; relative state |
| `sim/Orbit/HohmannPhase.cs` | lead angle φ; TimeToHohmannPhase |
| `tests/.../RelativePhaseTests.cs` | 0/±90°/180°; chord |
| `tests/.../HohmannPhaseTests.cs` | formula, wait 0/90°, execute |
| `tests/.../SiblingSoiTests.cs` | sibling overlap closest / smaller SOI |

### Changed

| Path | Change |
|---|---|
| `sim/Bodies/SphereOfInfluence.cs` | same-depth tie: closest centre, then smallest SOI |
| `sim/README.md` | phase sign, lead formula, SOI rule |
| `README.md` | status row |

### Policies

- Phase: \(\Delta\theta=\nu_t-\nu_c\) in (−π, π]; **+** = target ahead prograde.
- Lead: \(\phi=\pi(1-(a_t/r_2)^{3/2})\); already at phase → Δt = 0.
- SOI: deepest → closest centre → smallest \(R_{\mathrm{SOI}}\) → lowest id.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

**Counts:** data 44 + sim 124 = **168** (prior 110 + ~14 new).

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Full Lambert / non-coplanar rendezvous | `docs/09` §2.10 | Out of scope. |
| Stock ephemerides | — | Fixed body maps in tests. |

## 4. Skipped

- Stretch A (CLI resources)  
- Stretch B (tabular atmosphere)  
- Stretch C (hyperbolic time-to-ν)  

Primary acceptance only.
