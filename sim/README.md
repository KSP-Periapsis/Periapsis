# Periapsis.Sim

Headless simulation core. **Float64 authoritative state; no engine types** (ADR-001, ADR-002).

## In scope (this tree)

| Area | Namespace / types |
|---|---|
| Double vectors + float3 projection | `Math.Vec3`, `Math.Float3`, `Frames.CameraProjection` |
| Frame ids (project vocabulary) | `Frames.FrameId` |
| Classical orbital elements | `Orbit.OrbitalElements` |
| Two-body ellipse: state ↔ elements, on-rails | `Orbit.TwoBody` |

## Out of scope (for now)

- Patched conics / SOI transitions  
- Hyperbolic / parabolic orbits  
- Atmosphere, aero, thermal, resources  
- Stock body catalogue / install loading  
- Unity or any presentation engine  

## Unit conventions

| Quantity | Internal | Save-shaped boundary (docs/09 §1.3) |
|---|---|---|
| Position / SMA | metres (float64) | `SMA` metres |
| Velocity | m/s | — |
| Time / epoch | seconds | `EPH`, mission `UT` |
| Inclination, AoP (LPE), LAN | **radians** | **degrees** (`INC`, `LPE`, `LAN`) |
| Mean anomaly | **radians** | **radians** (`MNA`) |
| Body id | int | `REF` |

Use `OrbitalElements.FromSaveDegrees` / `ToSaveDegrees` at I/O. Maths APIs take radians.

Projection (docs/09 §1.1):

```text
ProjectToCameraLocal(world, origin) = float3(world - origin)
```

## Tests

Synthetic μ only (e.g. Earth-like textbook \(3.986004418\times10^{14}\) m³/s²).  
**Not** claimed as stock game body constants.

```powershell
cd Periapsis
dotnet test Periapsis.sln
# or
dotnet test tests/Periapsis.Sim.Tests
```

No game install required.
