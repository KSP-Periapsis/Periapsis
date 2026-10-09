# 105 task — a craft with gear or legs has a solid hull

Read `docs/plans/105-hull-ground-contact.md` (problem, measurements, design) and `AGENTS.md` ("Writing a flight
test": `physicsConfig`, `spawnOnPad`, real fuel mass; "Landed attitude needs a spinning body" when the test needs it;
the mass-units rules).

Read first: `sim/Physics/GroundContactDynamics.cs` (whole file: elements, plane caching, the bottom-out stop, friction,
`MaxStiffness`/`MaxDamping`/`MaxDepenetrationSpeed`), `sim/Physics/VesselCollisionShape.cs` (`BoxClearanceBelowCentre`,
plan 095: how a part's box is built and rotated), `sim/Presentation/DemoFreePlaySession.cs`: `RebuildContactElements`,
`SelectWheelParts` and where `_wheelParts` is set, `TryApplyGroundContact` (whole method: probe range, `rigidTouch`,
the landed dwell), `RigidClearanceBelowCom`, `IsGroundContactVessel`, `DescribeContacts`-style readouts. Tests to copy:
grep `tests/Periapsis.Sim.Tests` for `GroundContactDynamics.Step` (solver tests with a flat `PlaneGroundProbe`) and
for rover/leg session tests.

## Block 1 — solver

1. Support points helper (`VesselCollisionShape`): from parts + extents + excluded names, the 8 corners of each part's
   box (vessel body frame relative to the CoM, as `BoxClearanceBelowCentre` maps them), then for each of the 26
   directions (components in {-1,0,1}, not all 0, normalised) the corner with the largest dot product; de-duplicate
   (within 1 mm). Pure function, unit-tested.
2. `GroundContactDynamics.Step`: an optional `IReadOnlyList<Vec3>? hullPointsVesselFrame` and a `ContactElementState[]?
   hullStates` (same length). Per hull point, per outer step: if the point's height above the ground (estimated from
   the shared probe's cast) could be reached this step, cache the plane from a downward cast (down = −normalised
   `state.Position`, the ground frame being body-fixed and body-centred; start the cast `HullCastLiftMetres` = 0.5 above
   the point). Per substep: penetration = lift − hit distance (point below the plane); if positive, normal force =
   k·pen + c·closing, push-only, with k = `MaxStiffness(share, dt)` × `HullStiffnessFraction` (0.25) and c critical for
   that k (capped by `MaxDamping`), share = mass / max(1, number of hull points currently penetrating); cap the push
   like the bottom-out stop with `MaxDepenetrationSpeed`. Friction: the planted (leg) path with
   `HullFrictionCoefficient` = 0.5 [H]. Report `HullContactCount` and `PeakHullClosingSpeed` in `ContactSummary` (new
   fields with defaults so existing callers compile).
3. Solver tests (`HullContact105Tests.cs`): the three unit cases of the plan's Verification (rest height, tip onto side,
   10° slope), plus "no energy gain": the highest point after first contact never exceeds the drop height.
   Assert against geometry, not against the code's own constants.

Stop after Block 1, run `dotnet test Periapsis.sln`, report, and wait.

## Block 2 — session (after review)

1. Hull points built where contact elements are built, from the primary's assembly parts, excluding wheel/leg part
   names and `_launchClampPartNames`, cached with the elements and rebuilt when parts change.
2. Path selection: use the contact path whenever the primary has any wheel or leg part, deployed or not (hull points
   carry it with zero deployed elements). Check everything that assumes `elements.Length > 0`.
3. Probe range includes hull points (their distance from the CoM).
4. Replace `rigidTouch` with `summary.PeakHullClosingSpeed > HullImpactCheckSpeedMetresPerSecond` (1.0) (keep the hard
   bottom-out trigger). Hull contacts count towards `LoadedContactCount` for the landed dwell.
5. Harness `DescribeContacts`: add a line with hull point count, hull points in contact and the peak hull closing speed.
6. Session test: the plan's session case.
7. `dotnet test Periapsis.sln` green; `powershell -File unity/sync-plugins.ps1`; offline compile with the scratch csproj
   (`<scratchpad>\unitycheck\unitycheck.csproj`).

Do not commit. Do not open the Unity Editor.

## Acceptance

- [x] Support points helper + solver hull contact; solver tests pass
- [x] Session wiring; session test passes; `dotnet test` green
- [x] Offline compile 0 errors
- [x] Live checks (reviewer)
