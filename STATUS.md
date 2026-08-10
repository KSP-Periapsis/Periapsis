# STATUS — implementer report

**Brief:** `NEXT.md` (U2 thin Unity 6 host + sim adapter)
**Date:** 2026-08-10
**Prior:** U1 content root service (done)
**Sandbox free-play:** complete (F1–F5).
**This brief:** **U2 done** — Unity 6 project shell + sim presentation adapter + placeholder render.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `sim/Presentation/RenderFrameSnapshot.cs` | Camera-local render DTOs (body + vessel + frame) |
| `sim/Presentation/SimPresentationAdapter.cs` | Pure sim→render projection (ADR-001/002) |
| `sim/Presentation/DemoFreePlaySession.cs` | Thin rails free-play session for Unity/tests |
| `tests/Periapsis.Sim.Tests/PresentationAdapterTests.cs` | 5 adapter tests (bodies, near-origin, UT advance, bit-stable, radius) |
| `data/NetStandardPolyfills.cs` | `Guard` helper (netstandard2.1 compat) |
| `sim/NetStandardPolyfills.cs` | `Guard` helper (netstandard2.1 compat) |
| `unity/` | Unity 6 project (6000.0.35f1) |
| `unity/README.md` | Setup, scale policy, ADR-002 boundary |
| `unity/sync-plugins.ps1` / `.sh` | Build netstandard2.1 DLLs → Unity Plugins/ |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Bootstrap + tick loop |
| `unity/Assets/Periapsis/Scripts/PlaceholderRenderer.cs` | Sphere/cube placeholders from render frame |
| `unity/Assets/Periapsis/Scripts/CameraFollow.cs` | Orbit camera |
| `unity/Assets/Periapsis/Scripts/DebugOverlay.cs` | On-screen UT / body / vessel count |

### Changed

| Path | Change |
|---|---|
| `data/Periapsis.Data.csproj` | Multi-target `net8.0;netstandard2.1` (Unity plugins) |
| `sim/Periapsis.Sim.csproj` | Multi-target `net8.0;netstandard2.1` (Unity plugins) |
| `data/Patch/PatchEngine.cs` | `IReadOnlySet<string>` → `IEnumerable<string>` (netstandard2.1 compat) |
| `data/**/*.cs`, `sim/**/*.cs` | `ArgumentNullException.ThrowIfNull` → `Guard.ThrowIfNull` (netstandard2.1) |
| `UNITY.md` | U2 row marked **done**; checklist added |
| `README.md` | `unity/` layout entry + paragraph |

### Policies

- **ADR-002 preserved:** zero `UnityEngine` in `sim/` or `data/`.
- **Demo-only:** no reference-install load (U4), no path picker (U3).
- **Scale policy:** bodies use log-clamp display radius (documented in `unity/README.md`).
- **Camera origin:** follows primary vessel (flight near-vessel policy, docs/10 §1.1).

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
# plugins sync (no Unity Editor required)
powershell -File unity/sync-plugins.ps1
# Headless still green
dotnet run --project tools/Headless -- --demo-only --steps 2 --dt 1 --no-status
```

**Counts:** data 106 + sim 265 + presentation 5 = **376** (0 failed).

## 3. Doc gaps

| Topic | Note |
|---|---|
| Unity path picker UI | U3 |
| Stock PART/mu from install | U4 |
| Derived cache | U5 |

## 4. Skipped

None required. All required tasks (A–D) delivered.

## 5. Stop

U2 complete. Stop for a new `NEXT.md` (likely U3 path picker UI).
