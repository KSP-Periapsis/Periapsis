# STATUS — implementer report

**Brief:** `NEXT.md` (preview manoeuvre + coplanar Hohmann)  
**Date:** 2026-08-09  
**Prior:** orbital local frame + manoeuvre node accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 66 sim + 44 data green; next brief is physics integration + rails handoff.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `sim/Orbit/HohmannTransfer.cs` | Textbook coplanar circular→circular Δv / a_t / T_t |
| `sim/Vessel/HohmannPlanner.cs` | Plan two nodes; execute via manoeuvre API |
| `tests/.../PreviewManoeuvreTests.cs` | no mutate; preview ≡ execute |
| `tests/.../HohmannTransferTests.cs` | fixture Δv, inward sign, full execute |

### Changed

| Path | Change |
|---|---|
| `sim/Vessel/RailsPropagator.cs` | `PreviewManoeuvre` + shared `ApplyManoeuvreCore` with Execute |
| `sim/README.md` | Hohmann formulae + preview API |
| `README.md` | status rows |

**Hohmann execute thresholds (tests):** final \(e < 10^{-3}\), \(|a - r_2|/r_2 < 10^{-3}\).

**Planner policy:** node1 at current UT; node2 at UT + \(T_t\); requires \(e \le 10^{-6}\); \(r_1 = a\).

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install. Synthetic μ only.

**Counts:** data 44 + sim 66 = **110**, all green.

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Phase / waiting for alignment | `docs/09` §2.10 | Hohmann here is instantaneous plan at current anomaly (no relative phase to a target body). |
| Non-circular departure | — | Planner rejects \(e > 10^{-6}\); no general elliptical Hohmann. |
| Bi-elliptic / Lambert | `docs/09` §2.10 | Out of scope / stretch. |
| Stock body catalogue | `docs/09` §1.2 | Still open. |

## 4. Skipped

- Stretch A (bi-elliptic comparison)  
- Stretch B (sibling moons)  
- Stretch C (time to true anomaly)  
- Continuous thrust, atmosphere, Unity, residual `.mu`  

Primary acceptance only.
