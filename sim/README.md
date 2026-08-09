# Periapsis.Sim

Headless simulation core. **Float64 authoritative state; no engine types** (ADR-001, ADR-002).

## In scope (this tree)

| Area | Namespace / types |
|---|---|
| Double vectors + float3 projection | `Math.Vec3`, `Math.Float3`, `Frames.CameraProjection` |
| Frame ids (project vocabulary) | `Frames.FrameId` |
| Classical orbital elements | `Orbit.OrbitalElements` |
| Two-body ellipse + hyperbola | `Orbit.TwoBody` |
| Synthetic body record + SOI select | `Bodies.BodyRecord`, `Bodies.SphereOfInfluence` |

## Conics

| Regime | Elements | Propagation |
|---|---|---|
| Ellipse | \(0 \le e < 1-\varepsilon\), \(a > 0\) | \(M = E - e\sin E\) |
| Hyperbola | \(e > 1+\varepsilon\), \(a < 0\) | \(M = e\sinh F - F\); \(v_\infty = \sqrt{-\mu/a}\) |
| Parabola | \(e \approx 1\) | **not supported** (rejected) |

Degenerate freezes (ellipse): near-circular \(\omega = 0\); near-equatorial \(\Omega = 0\).

## SOI domain (docs/09 §2.3)

- `BodyRecord`: `Id`, `Mu`, `SphereOfInfluenceRadius`, optional `ParentId` (null = system root).
- `SphereOfInfluence.SelectDominant`: at most one dominant; deepest body whose SOI contains the vessel; root always available as fallback.
- `TransitionToBody`: re-elementise about new \(\mu\); **inertial** \(r,v\) stay continuous (caller keeps them; relative state is a frame shift only).
- **No hysteresis** (docs mark `[H]`). No stock catalogue — synthetic bodies in tests only.
- Test fixture choice: child centre is a **fixed offset** in parent-inertial (no ephemeris).

## Out of scope (for now)

- Multi-moon deep trees / sibling SOI ties (stretch)  
- Atmosphere, aero, thermal, resources  
- Stock body \(\mu / R_{\mathrm{SOI}}\) from install  
- Unity or any presentation engine  

## Unit conventions

| Quantity | Internal | Save-shaped boundary (docs/09 §1.3) |
|---|---|---|
| Position / SMA | metres (float64); hyperbolic SMA **negative** | `SMA` metres |
| Velocity | m/s | — |
| Time / epoch | seconds | `EPH`, mission `UT` |
| Inclination, AoP (LPE), LAN | **radians** | **degrees** (`INC`, `LPE`, `LAN`) |
| Mean anomaly | **radians** (unbounded on hyperbola) | **radians** (`MNA`) |
| Body id | int | `REF` |

Use `OrbitalElements.FromSaveDegrees` / `ToSaveDegrees` at I/O. Maths APIs take radians.

Projection (docs/09 §1.1):

```text
ProjectToCameraLocal(world, origin) = float3(world - origin)
```

## Tests

Synthetic \(\mu\) / SOI only. **Not** stock game body constants.

```powershell
cd Periapsis
dotnet test Periapsis.sln
# or
dotnet test tests/Periapsis.Sim.Tests
```

No game install required.
